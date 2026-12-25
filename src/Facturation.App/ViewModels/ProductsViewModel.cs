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
/// The products and stock screen: a searchable list, a form to add or change the selected product, and two small forms to receive a
/// delivery or correct the stock of the selected product. Everyone signed in can look; only a manager or the owner can change
/// (the service enforces it; this screen just hides and disables the buttons). Every change goes through <see cref="SafeCommandSender"/>,
/// so a lost answer locks the forms and "Vérifier" re-sends the very same change (tests E121 E122).
/// </summary>
public sealed class ProductsViewModel : ViewModelBase
{
    private readonly IServiceClient _client;
    private readonly SafeCommandSender _sender;
    private readonly TimeSpan _searchDelay;
    private readonly PageState _page = new();
    private ProductRow _selected;
    private string _search = string.Empty;
    private string _label = string.Empty;
    private string _sku = string.Empty;
    private string _barcode = string.Empty;
    private string _price = string.Empty;
    private string _tax = "19";
    private bool _tracked = true;
    private bool _active = true;
    private string _quantity = string.Empty;
    private string _note = string.Empty;
    private string _message;
    private bool _messageIsError = true;
    private bool _busy;
    private bool _formOpen;
    private Func<Task> _resend;

    /// <summary>
    /// Creates the screen. <paramref name="role"/> is the signed-in person's role (Owner, Manager or Cashier).
    /// <paramref name="searchDelay"/> is how long to wait after a keystroke before asking the service (default 250 ms; tests pass zero).
    /// </summary>
    public ProductsViewModel(IServiceClient client, string role, TimeSpan? searchDelay = null)
    {
        _client = client;
        _searchDelay = searchDelay ?? TimeSpan.FromMilliseconds(250);
        PreviousPageCommand = new AsyncRelayCommand(_ => ChangePageAsync(next: false), _ => _page.HasPrevious);
        NextPageCommand = new AsyncRelayCommand(_ => ChangePageAsync(next: true), _ => _page.HasNext);
        _sender = new SafeCommandSender(client);
        CanEdit = role == "Owner" || role == "Manager";
        NewCommand = new RelayCommand(_ => StartNew());
        AddCommand = new RelayCommand(_ => { StartNew(); IsFormOpen = true; }, _ => CanEdit);
        EditCommand = new RelayCommand(_ => IsFormOpen = true, _ => CanEdit && _selected != null);
        CloseFormCommand = new RelayCommand(_ => IsFormOpen = false);
        SaveCommand = new AsyncRelayCommand(_ => SaveAsync(), _ => CanEdit && !_busy && (IsUnresolved || Label.Trim().Length > 0));
        ReceiveCommand = new AsyncRelayCommand(_ => StockAsync(receipt: true), _ => CanStock());
        CorrectCommand = new AsyncRelayCommand(_ => StockAsync(receipt: false), _ => CanStock());
    }

    /// <summary>The products on the current page (the service has already applied the search).</summary>
    public ObservableCollection<ProductRow> Products { get; } = new();

    /// <summary>True for a manager or the owner. Cashiers see the list only.</summary>
    public bool CanEdit { get; }

    /// <summary>The explanation shown to a cashier.</summary>
    public string ReadOnlyNotice => CanEdit ? string.Empty : Texts.Get("Products.ReadOnly");

    /// <summary>The words typed in the search box. The service looks in the name, the code and the barcode, ignoring letter case and accents.</summary>
    public string Search
    {
        get => _search;
        set
        {
            if (Set(ref _search, value ?? string.Empty))
            {
                _page.Reset();
                var version = _page.Begin();
                PendingSearch = SearchAfterDelayAsync(version);
            }
        }
    }

    /// <summary>The search in progress (waiting out the typing delay, or asking the service). Tests await it.</summary>
    public Task PendingSearch { get; private set; } = Task.CompletedTask;

    /// <summary>"1 à 100 sur 4 321", or "Aucun produit".</summary>
    public string PageText => _page.Describe("Products.Empty", "Products.PageText");

    /// <summary>The "Précédent" button.</summary>
    public AsyncRelayCommand PreviousPageCommand { get; }

    /// <summary>The "Suivant" button.</summary>
    public AsyncRelayCommand NextPageCommand { get; }

    /// <summary>
    /// The selected line. Choosing a line fills the form with that product. The list control reports "nothing selected" whenever the page changes;
    /// that is ignored on purpose, so the product being edited stays selected while the person searches or turns pages. "Nouveau produit" is the only way to clear it.
    /// </summary>
    public ProductRow SelectedProduct
    {
        get => _selected;
        set
        {
            if (value != null)
            {
                Select(value, refillForm: true);
            }
        }
    }

    /// <summary>True while a product is selected (the stock forms need one).</summary>
    public bool HasSelection => _selected != null;

    /// <summary>True while the product form window is open over the list.</summary>
    public bool IsFormOpen
    {
        get => _formOpen;
        private set => Set(ref _formOpen, value);
    }

    /// <summary>The "Ajouter" button: clears the form and opens it.</summary>
    public RelayCommand AddCommand { get; }

    /// <summary>The "Modifier" button: opens the form for the selected product.</summary>
    public RelayCommand EditCommand { get; }

    /// <summary>Closes the form window and goes back to the list.</summary>
    public RelayCommand CloseFormCommand { get; }

    /// <summary>"Nouveau produit" or "Modifier le produit".</summary>
    public string FormTitle => Texts.Get(_selected == null ? "Products.FormTitleNew" : "Products.FormTitleEdit");

    /// <summary>The product name being edited.</summary>
    public string Label
    {
        get => _label;
        set => Change(ref _label, value);
    }

    /// <summary>The internal code being edited.</summary>
    public string Sku
    {
        get => _sku;
        set => Change(ref _sku, value);
    }

    /// <summary>The barcode being edited.</summary>
    public string Barcode
    {
        get => _barcode;
        set => Change(ref _barcode, value);
    }

    /// <summary>The price as typed, for example "1 250,50".</summary>
    public string Price
    {
        get => _price;
        set => Change(ref _price, value);
    }

    /// <summary>The tax rate as typed, for example "19".</summary>
    public string Tax
    {
        get => _tax;
        set => Change(ref _tax, value);
    }

    /// <summary>False for a service.</summary>
    public bool Tracked
    {
        get => _tracked;
        set => Set(ref _tracked, value);
    }

    /// <summary>False to switch the product off.</summary>
    public bool Active
    {
        get => _active;
        set => Set(ref _active, value);
    }

    /// <summary>The stock quantity as typed (a minus sign removes stock in a correction).</summary>
    public string Quantity
    {
        get => _quantity;
        set => Change(ref _quantity, value);
    }

    /// <summary>The delivery note or the reason of a correction.</summary>
    public string Note
    {
        get => _note;
        set => Change(ref _note, value);
    }

    /// <summary>True while a change waits for its outcome; the forms are then locked.</summary>
    public bool IsUnresolved => _sender.HasUnresolved;

    /// <summary>True when the forms may be edited.</summary>
    public bool IsFormEnabled => CanEdit && !IsUnresolved;

    /// <summary>"Enregistrer", or "Vérifier" while a change is unresolved.</summary>
    public string SaveButtonText => Texts.Get(IsUnresolved ? "Products.Verify" : "Products.Save");

    /// <summary>The message under the forms, or null.</summary>
    public string Message
    {
        get => _message;
        private set => Set(ref _message, value);
    }

    /// <summary>True when <see cref="Message"/> reports a problem (red); false for a confirmation (green).</summary>
    public bool MessageIsError => _messageIsError;

    /// <summary>The "Nouveau produit" button.</summary>
    public RelayCommand NewCommand { get; }

    /// <summary>The "Enregistrer" (or "Vérifier") button.</summary>
    public AsyncRelayCommand SaveCommand { get; }

    /// <summary>The "Réceptionner" button.</summary>
    public AsyncRelayCommand ReceiveCommand { get; }

    /// <summary>The "Corriger" button.</summary>
    public AsyncRelayCommand CorrectCommand { get; }

    /// <summary>Loads the current page (for the current search words) from the service.</summary>
    public Task LoadAsync() => LoadPageAsync(_page.Begin());

    private async Task SearchAfterDelayAsync(int version)
    {
        if (_searchDelay > TimeSpan.Zero)
        {
            await Task.Delay(_searchDelay);
        }

        if (_page.IsCurrent(version))
        {
            await LoadPageAsync(version);
        }
    }

    private async Task LoadPageAsync(int version)
    {
        var result = await _client.ListProductsAsync(new ListQuery { Search = Search, Offset = _page.Offset, Limit = PageState.PageSize });
        if (!_page.IsCurrent(version))
        {
            return; // a newer search is already on its way; this answer is old
        }

        if (!result.Ok)
        {
            Say(ErrorTexts.For(result), true);
            return;
        }

        _page.Received(result.Value.Total, result.Value.Offset);
        Products.Clear();
        foreach (var product in result.Value.Products)
        {
            Products.Add(new ProductRow(product));
        }

        // Keep the person's selection (and what they typed). If it is on this page, point at the fresh row so it is highlighted.
        var again = _selected == null ? null : Products.FirstOrDefault(r => r.Id == _selected.Id);
        if (again != null)
        {
            Select(again, refillForm: false);
        }

        Raise(nameof(PageText));
        PreviousPageCommand.Refresh();
        NextPageCommand.Refresh();
    }

    private Task ChangePageAsync(bool next)
    {
        if (next)
        {
            _page.Next();
        }
        else
        {
            _page.Previous();
        }

        return LoadPageAsync(_page.Begin());
    }

    private void Select(ProductRow row, bool refillForm)
    {
        _selected = row;
        if (refillForm)
        {
            FillForm(row);
        }

        Raise(nameof(SelectedProduct));
        Raise(nameof(FormTitle));
        Raise(nameof(HasSelection));
        EditCommand.Refresh();
        RefreshCommands();
    }

    private bool CanStock() =>
        CanEdit && !_busy && (IsUnresolved || (_selected != null && _selected.Product.StockTracked && Quantity.Trim().Length > 0));

    private void Change(ref string field, string value, [System.Runtime.CompilerServices.CallerMemberName] string name = null)
    {
        if (Set(ref field, value ?? string.Empty, name))
        {
            RefreshCommands();
        }
    }

    private void FillForm(ProductRow row)
    {
        var p = row.Product;
        Label = p.Label;
        Sku = p.Sku ?? string.Empty;
        Barcode = p.Barcode ?? string.Empty;
        Price = InputParser.FormatPlain(p.PriceMinor, InputParser.MoneyDecimals);
        Tax = InputParser.FormatPercent(p.TaxRateScaled);
        Tracked = p.StockTracked;
        Active = p.Active;
        Quantity = string.Empty;
        Note = string.Empty;
    }

    private void StartNew()
    {
        _selected = null;
        Raise(nameof(SelectedProduct));
        Raise(nameof(FormTitle));
        Raise(nameof(HasSelection));
        Label = string.Empty;
        Sku = string.Empty;
        Barcode = string.Empty;
        Price = string.Empty;
        Tax = "19";
        Tracked = true;
        Active = true;
        Quantity = string.Empty;
        Note = string.Empty;
        Message = null;
        EditCommand.Refresh();
    }

    private Task SaveAsync()
    {
        if (IsUnresolved)
        {
            return _resend();
        }

        if (!InputParser.TryParseMoney(Price, out var priceMinor))
        {
            Say(ErrorTexts.For("invalid_price"), true);
            return Task.CompletedTask;
        }

        if (!InputParser.TryParsePercent(Tax, out var taxScaled))
        {
            Say(ErrorTexts.For("invalid_tax_rate"), true);
            return Task.CompletedTask;
        }

        var payload = WireJson.Write(new SaveCatalogItemPayload
        {
            Id = _selected?.Id,
            Label = Label.Trim(),
            Sku = NullIfBlank(Sku),
            Barcode = NullIfBlank(Barcode),
            PriceMinor = priceMinor,
            TaxRateScaled = taxScaled,
            StockTracked = Tracked,
            Active = Active,
        });
        var name = Label.Trim();
        _resend = () => RunAsync("SaveCatalogItem", payload, null, result => Texts.Format("Products.Saved", name), reselect: true);
        return _resend();
    }

    private Task StockAsync(bool receipt)
    {
        if (IsUnresolved)
        {
            return _resend();
        }

        if (!InputParser.TryParseQuantity(Quantity, allowNegative: !receipt, out var quantity))
        {
            Say(ErrorTexts.For("invalid_quantity"), true);
            return Task.CompletedTask;
        }

        var payload = WireJson.Write(new StockEntryPayload { ItemId = _selected.Id, QuantityScaled = quantity, Note = NullIfBlank(Note) });
        _resend = () => RunAsync(receipt ? "ReceiveStock" : "AdjustStock", payload, null, result => Texts.Format("Products.StockUpdated", ShowStock(result)), reselect: true);
        return _resend();
    }

    private static string ShowStock(string resultRef) =>
        long.TryParse(resultRef, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var scaled)
            ? InputParser.FormatQuantity(scaled)
            : resultRef;

    private async Task RunAsync(string name, string payload, string secret, Func<string, string> success, bool reselect)
    {
        _busy = true;
        RefreshCommands();
        ClientResult<CommandInfo> result;
        try
        {
            result = await _sender.SendAsync(name, payload, secret);
        }
        finally
        {
            _busy = false;
        }

        Raise(nameof(IsUnresolved));
        Raise(nameof(IsFormEnabled));
        Raise(nameof(SaveButtonText));
        RefreshCommands();
        if (!result.Ok)
        {
            Say(_sender.HasUnresolved ? ErrorTexts.For(ClientErrors.OutcomeUnknown) : ErrorTexts.For(result), true);
            return;
        }

        _resend = null;
        var savedId = name == "SaveCatalogItem" ? result.Value.ResultRef : _selected?.Id;
        if (reselect && savedId != null)
        {
            // The saved product may not be on the current page (a new name sorts anywhere): ask for that one row by its id.
            var fresh = await _client.ListProductsAsync(new ListQuery { Id = savedId });
            if (fresh.Ok && fresh.Value.Products.Count == 1)
            {
                Select(new ProductRow(fresh.Value.Products[0]), refillForm: true);
            }
        }

        await LoadAsync();
        Say(success(result.Value.ResultRef), false);
    }

    private void RefreshCommands()
    {
        SaveCommand.Refresh();
        ReceiveCommand.Refresh();
        CorrectCommand.Refresh();
    }

    private void Say(string text, bool isError)
    {
        _messageIsError = isError;
        Raise(nameof(MessageIsError));
        Message = text;
    }

    private static string NullIfBlank(string text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
