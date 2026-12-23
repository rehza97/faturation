using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using Facturation.App.Resources;
using Facturation.App.Services.Client;
using Facturation.Contracts.Rpc;
using Facturation.Platform.Formatting;
using Facturation.Platform.Ipc;

namespace Facturation.App.ViewModels;

/// <summary>
/// The till: search a product (or scan its barcode and press Enter), build the basket, pick a customer if the sale is not paid in full, take the payments
/// and press "Encaisser". Every amount shown comes from the service (<see cref="IServiceClient.PreviewInvoiceAsync"/>), so this screen does no tax arithmetic.
/// Issuing is ONE safe command: the whole sale happens completely or not at all, and a lost answer locks the screen until "Vérifier" re-sends the very same sale (tests E121 E122).
/// </summary>
public sealed class SaleViewModel : ViewModelBase
{
    private readonly IServiceClient _client;
    private readonly SafeCommandSender _sender;
    private readonly TimeSpan _searchDelay;
    private int _productVersion;
    private int _customerVersion;
    private int _previewVersion;
    private string _productSearch = string.Empty;
    private string _customerSearch = string.Empty;
    private ProductRow _selectedResult;
    private CustomerRow _customer;
    private string _customerInfo;
    private PaymentMethodChoice _method;
    private string _paymentAmount = string.Empty;
    private long _totalMinor;
    private string _drawerText = string.Empty;
    private string _changeDueText = string.Empty;
    private string _message;
    private bool _messageIsError = true;
    private bool _busy;
    private bool _pricesKnown = true;
    private Func<Task> _resend;

    /// <summary>Creates the till. <paramref name="searchDelay"/> is how long to wait after a keystroke before asking the service (default 250 ms; tests pass zero).</summary>
    public SaleViewModel(IServiceClient client, TimeSpan? searchDelay = null)
    {
        _client = client;
        _sender = new SafeCommandSender(client);
        _searchDelay = searchDelay ?? TimeSpan.FromMilliseconds(250);
        Methods = new ObservableCollection<PaymentMethodChoice>(new[] { "Cash", "Card", "Bank" }.Select(code => new PaymentMethodChoice(code)));
        _method = Methods[0];
        AddSelectedCommand = new RelayCommand(_ => AddProduct(_selectedResult?.Product), _ => !IsLocked && _selectedResult != null);
        EnterCommand = new AsyncRelayCommand(_ => AddIfSingleResultAsync(), _ => !IsLocked);
        RemoveLineCommand = new AsyncRelayCommand(line => RemoveLineAsync((BasketLine)line), _ => !IsLocked);
        AddPaymentCommand = new RelayCommand(_ => AddPayment(), _ => !IsLocked && PaymentAmount.Trim().Length > 0);
        PayRemainingCommand = new RelayCommand(_ => PaymentAmount = InputParser.FormatPlain(RemainingMinor, InputParser.MoneyDecimals), _ => !IsLocked && RemainingMinor > 0);
        RemovePaymentCommand = new RelayCommand(payment => RemovePayment((PaymentRow)payment), _ => !IsLocked);
        AnonymousCommand = new RelayCommand(_ => ChooseCustomer(null), _ => !IsLocked && _customer != null);
        IssueCommand = new AsyncRelayCommand(_ => IssueAsync(), _ => IsUnresolved || CanIssue());
        _customerInfo = Texts.Get("Sale.Anonymous");
    }

    /// <summary>The products found by the last search.</summary>
    public ObservableCollection<ProductRow> Results { get; } = new();

    /// <summary>What is being sold.</summary>
    public ObservableCollection<BasketLine> Basket { get; } = new();

    /// <summary>The customers found by the last customer search.</summary>
    public ObservableCollection<CustomerRow> CustomerResults { get; } = new();

    /// <summary>The payments taken so far.</summary>
    public ObservableCollection<PaymentRow> Payments { get; } = new();

    /// <summary>The ways to pay.</summary>
    public ObservableCollection<PaymentMethodChoice> Methods { get; }

    /// <summary>The words typed in the product search box (a scanned barcode lands here too).</summary>
    public string ProductSearch
    {
        get => _productSearch;
        set
        {
            if (Set(ref _productSearch, value ?? string.Empty))
            {
                PendingProductSearch = SearchProductsAsync(++_productVersion);
            }
        }
    }

    /// <summary>The product search in progress. Tests await it.</summary>
    public Task PendingProductSearch { get; private set; } = Task.CompletedTask;

    /// <summary>The words typed in the customer search box.</summary>
    public string CustomerSearch
    {
        get => _customerSearch;
        set
        {
            if (Set(ref _customerSearch, value ?? string.Empty))
            {
                PendingCustomerSearch = SearchCustomersAsync(++_customerVersion);
            }
        }
    }

    /// <summary>The pricing of the basket in progress (the service works out the amounts). Tests await it.</summary>
    public Task PendingPricing { get; private set; } = Task.CompletedTask;

    /// <summary>The customer search in progress. Tests await it.</summary>
    public Task PendingCustomerSearch { get; private set; } = Task.CompletedTask;

    /// <summary>The product line chosen in the results (double-click or "Ajouter" adds it).</summary>
    public ProductRow SelectedResult
    {
        get => _selectedResult;
        set
        {
            if (Set(ref _selectedResult, value))
            {
                AddSelectedCommand.Refresh();
            }
        }
    }

    /// <summary>The customer line chosen in the customer results; choosing one names the customer of this sale.</summary>
    public CustomerRow SelectedCustomerResult
    {
        get => _customer;
        set
        {
            if (value != null)
            {
                ChooseCustomer(value);
            }
        }
    }

    /// <summary>"Client anonyme", or "Karim (C-0001) – doit 600,00 DA".</summary>
    public string CustomerInfo
    {
        get => _customerInfo;
        private set => Set(ref _customerInfo, value);
    }

    /// <summary>The way of paying chosen for the next payment.</summary>
    public PaymentMethodChoice SelectedMethod
    {
        get => _method;
        set
        {
            if (value != null)
            {
                Set(ref _method, value);
            }
        }
    }

    /// <summary>The amount typed for the next payment ("500" or "500,50").</summary>
    public string PaymentAmount
    {
        get => _paymentAmount;
        set
        {
            if (Set(ref _paymentAmount, value ?? string.Empty))
            {
                AddPaymentCommand.Refresh();
            }
        }
    }

    /// <summary>The total of the basket, tax included, as "1 250,00 DA".</summary>
    public string TotalText => DinarFormatter.Format(_totalMinor);

    /// <summary>The part of the total already paid.</summary>
    public string PaidText => DinarFormatter.Format(PaidMinor);

    /// <summary>What is still to pay ("0,00 DA" when fully paid).</summary>
    public string RemainingText => DinarFormatter.Format(RemainingMinor);

    /// <summary>"Monnaie à rendre : 50,00 DA" after a cash payment larger than what was due, otherwise empty.</summary>
    public string ChangeDueText
    {
        get => _changeDueText;
        private set => Set(ref _changeDueText, value);
    }

    /// <summary>"Caisse ouverte" or "Caisse fermée : demandez à un gérant de l'ouvrir pour prendre des espèces".</summary>
    public string DrawerText
    {
        get => _drawerText;
        private set => Set(ref _drawerText, value);
    }

    /// <summary>True while a sale waits for its outcome.</summary>
    public bool IsUnresolved => _sender.HasUnresolved;

    /// <summary>True when the basket and payments may be edited (not while sending, not while a sale is unresolved).</summary>
    public bool IsFormEnabled => !IsLocked;

    /// <summary>"Encaisser", or "Vérifier" while the outcome is unknown.</summary>
    public string IssueButtonText => Texts.Get(IsUnresolved ? "Sale.Verify" : "Sale.Issue");

    /// <summary>The message under the till, or null.</summary>
    public string Message
    {
        get => _message;
        private set => Set(ref _message, value);
    }

    /// <summary>True when <see cref="Message"/> reports a problem (red); false for a confirmation (green).</summary>
    public bool MessageIsError => _messageIsError;

    /// <summary>The "Ajouter" button: adds the selected result to the basket.</summary>
    public RelayCommand AddSelectedCommand { get; }

    /// <summary>Pressing Enter in the product box: adds the product when the search found exactly one (a scanned barcode).</summary>
    public AsyncRelayCommand EnterCommand { get; }

    /// <summary>The "Retirer" button on a basket line.</summary>
    public AsyncRelayCommand RemoveLineCommand { get; }

    /// <summary>The "Ajouter le paiement" button.</summary>
    public RelayCommand AddPaymentCommand { get; }

    /// <summary>The "Tout le reste" button: puts the amount still due in the payment box.</summary>
    public RelayCommand PayRemainingCommand { get; }

    /// <summary>The "Retirer" button on a payment line.</summary>
    public RelayCommand RemovePaymentCommand { get; }

    /// <summary>The "Client anonyme" button.</summary>
    public RelayCommand AnonymousCommand { get; }

    /// <summary>The "Encaisser" (or "Vérifier") button.</summary>
    public AsyncRelayCommand IssueCommand { get; }

    private bool IsLocked => _busy || IsUnresolved;

    private long PaidMinor => Payments.Sum(p => p.AmountMinor);

    private long RemainingMinor => Math.Max(0, _totalMinor - PaidMinor);

    /// <summary>Loads the first products and the drawer state.</summary>
    public async Task LoadAsync()
    {
        await RefreshDrawerAsync();
        await SearchProductsAsync(++_productVersion);
    }

    private bool CanIssue() =>
        !IsLocked && Basket.Count > 0 && _pricesKnown && Basket.All(l => l.IsQuantityValid) && (RemainingMinor == 0 || _customer != null) && PaidMinor <= _totalMinor;

    private async Task RefreshDrawerAsync()
    {
        var session = await _client.GetCashSessionAsync();
        DrawerText = session.Ok && session.Value.IsOpen ? Texts.Get("Sale.DrawerOpen") : Texts.Get("Sale.DrawerClosed");
    }

    private async Task SearchProductsAsync(int version)
    {
        if (_searchDelay > TimeSpan.Zero)
        {
            await Task.Delay(_searchDelay);
        }

        if (version != _productVersion)
        {
            return;
        }

        var result = await _client.ListProductsAsync(new ListQuery { Search = ProductSearch, Limit = 30 });
        if (version != _productVersion || !result.Ok)
        {
            return;
        }

        Results.Clear();
        foreach (var product in result.Value.Products.Where(p => p.Active))
        {
            Results.Add(new ProductRow(product));
        }
    }

    private async Task SearchCustomersAsync(int version)
    {
        if (_searchDelay > TimeSpan.Zero)
        {
            await Task.Delay(_searchDelay);
        }

        if (version != _customerVersion)
        {
            return;
        }

        var result = await _client.ListCustomersAsync(new ListQuery { Search = CustomerSearch, Limit = 10 });
        if (version != _customerVersion || !result.Ok)
        {
            return;
        }

        CustomerResults.Clear();
        foreach (var customer in result.Value.Customers.Where(c => c.Active))
        {
            CustomerResults.Add(new CustomerRow(customer));
        }
    }

    private async Task AddIfSingleResultAsync()
    {
        await PendingProductSearch;
        if (Results.Count == 1)
        {
            AddProduct(Results[0].Product);
            ProductSearch = string.Empty;
        }
    }

    private void AddProduct(ProductSummary product)
    {
        if (product == null || IsLocked)
        {
            return;
        }

        var existing = Basket.FirstOrDefault(l => l.Product.Id == product.Id);
        if (existing != null && existing.IsQuantityValid)
        {
            existing.QuantityText = InputParser.FormatQuantity(existing.QuantityScaled + 1000);
            return;
        }

        Basket.Add(new BasketLine(product, line => PendingPricing = RepriceAsync()));
        PendingPricing = RepriceAsync();
    }

    private Task RemoveLineAsync(BasketLine line)
    {
        Basket.Remove(line);
        PendingPricing = RepriceAsync();
        return PendingPricing;
    }

    /// <summary>Asks the service what the basket comes to and shows its answer.</summary>
    private async Task RepriceAsync()
    {
        var version = ++_previewVersion;
        var lines = Basket.Where(l => l.IsQuantityValid).ToList();
        if (lines.Count == 0)
        {
            _totalMinor = 0;
            _pricesKnown = Basket.Count == 0;
            Basket.ToList().ForEach(l => l.ClearTotal());
            ShowAmounts();
            return;
        }

        var preview = await _client.PreviewInvoiceAsync(new IssueInvoicePayload
        {
            Lines = lines.Select(l => new IssueInvoiceLine { ItemId = l.Product.Id, QuantityScaled = l.QuantityScaled, UnitPriceMinor = l.Product.PriceMinor }).ToList(),
        });
        if (version != _previewVersion)
        {
            return; // a newer change of the basket is already being priced
        }

        if (!preview.Ok)
        {
            _pricesKnown = false;
            Basket.ToList().ForEach(l => l.ClearTotal());
            Say(ErrorTexts.For(preview), true);
        }
        else
        {
            _pricesKnown = Basket.All(l => l.IsQuantityValid);
            _totalMinor = preview.Value.TotalMinor;
            for (var i = 0; i < lines.Count; i++)
            {
                lines[i].ShowTotal(preview.Value.LineTotalsMinor[i]);
            }

            Message = null;
        }

        ShowAmounts();
    }

    private void ShowAmounts()
    {
        Raise(nameof(TotalText));
        Raise(nameof(PaidText));
        Raise(nameof(RemainingText));
        RefreshCommands();
    }

    private void AddPayment()
    {
        if (!InputParser.TryParseMoney(PaymentAmount, out var given) || given <= 0)
        {
            Say(ErrorTexts.For("payment_invalid"), true);
            return;
        }

        var due = RemainingMinor;
        var recorded = given;
        ChangeDueText = string.Empty;
        if (given > due && _method.Code == "Cash" && due > 0)
        {
            recorded = due; // the customer hands over more than is due: only the amount due is recorded, the rest is given back
            ChangeDueText = Texts.Format("Sale.ChangeDue", DinarFormatter.Format(given - due));
        }

        Payments.Add(new PaymentRow(_method.Code, recorded));
        PaymentAmount = string.Empty;
        Message = null;
        ShowAmounts();
    }

    private void RemovePayment(PaymentRow payment)
    {
        Payments.Remove(payment);
        ChangeDueText = string.Empty;
        ShowAmounts();
    }

    private void ChooseCustomer(CustomerRow customer)
    {
        _customer = customer;
        Raise(nameof(SelectedCustomerResult));
        CustomerInfo = customer == null ? Texts.Get("Sale.Anonymous") : Texts.Format("Sale.CustomerNamed", customer.Name, customer.Code);
        RefreshCommands();
        if (customer != null)
        {
            _ = ShowBalanceAsync(customer);
        }
    }

    private async Task ShowBalanceAsync(CustomerRow customer)
    {
        var balance = await _client.GetCustomerBalanceAsync(customer.Id);
        if (balance.Ok && _customer == customer && balance.Value.BalanceMinor != 0)
        {
            CustomerInfo = Texts.Format("Sale.CustomerOwes", customer.Name, customer.Code, DinarFormatter.Format(balance.Value.BalanceMinor));
        }
    }

    private Task IssueAsync()
    {
        if (IsUnresolved)
        {
            return _resend();
        }

        var payload = WireJson.Write(new IssueInvoicePayload
        {
            CustomerId = _customer?.Id,
            Lines = Basket.Select(l => new IssueInvoiceLine { ItemId = l.Product.Id, QuantityScaled = l.QuantityScaled, UnitPriceMinor = l.Product.PriceMinor }).ToList(),
            Payments = Payments.Select(p => new IssueInvoicePayment { Method = p.Method, AmountMinor = p.AmountMinor }).ToList(),
        });
        _resend = () => SendAsync(payload);
        return _resend();
    }

    private async Task SendAsync(string payload)
    {
        _busy = true;
        RefreshCommands();
        ClientResult<CommandInfo> result;
        try
        {
            result = await _sender.SendAsync("IssueInvoice", payload);
        }
        finally
        {
            _busy = false;
        }

        Raise(nameof(IsUnresolved));
        Raise(nameof(IsFormEnabled));
        Raise(nameof(IssueButtonText));
        RefreshCommands();
        if (!result.Ok)
        {
            Say(_sender.HasUnresolved ? ErrorTexts.For(ClientErrors.OutcomeUnknown) : ErrorTexts.For(result), true);
            return;
        }

        _resend = null;
        var invoice = await _client.GetInvoiceAsync(result.Value.ResultRef);
        var number = invoice.Ok ? invoice.Value.Invoice.Number : string.Empty;
        var total = invoice.Ok ? DinarFormatter.Format(invoice.Value.Invoice.TotalMinor) : TotalText;
        StartNewSale();
        Say(Texts.Format("Sale.Issued", number, total), false);
        await RefreshDrawerAsync();
        await SearchProductsAsync(++_productVersion); // stock on hand has changed
    }

    private void StartNewSale()
    {
        Basket.Clear();
        Payments.Clear();
        _totalMinor = 0;
        _pricesKnown = true;
        ChangeDueText = string.Empty;
        PaymentAmount = string.Empty;
        ChooseCustomer(null);
        ShowAmounts();
    }

    private void RefreshCommands()
    {
        Raise(nameof(IsFormEnabled));
        AddSelectedCommand.Refresh();
        EnterCommand.Refresh();
        RemoveLineCommand.Refresh();
        AddPaymentCommand.Refresh();
        PayRemainingCommand.Refresh();
        RemovePaymentCommand.Refresh();
        AnonymousCommand.Refresh();
        IssueCommand.Refresh();
    }

    private void Say(string text, bool isError)
    {
        _messageIsError = isError;
        Raise(nameof(MessageIsError));
        Message = text;
    }
}
