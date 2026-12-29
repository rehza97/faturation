using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Facturation.App.Resources;
using Facturation.App.Views.Replica.Documents;
using Facturation.App.Views.Replica.Screens;

namespace Facturation.App.Views.Replica;

/// <summary>
/// The lines of a purchase, new or reopened from the history. "Ajouter" opens the article dictionary; the article chosen there is typed in a strip
/// that takes the toolbar's place. "Fermer" leaves at once when a new purchase has no line, otherwise it goes through the supplier payment and, if
/// something stays unpaid, the due date. The purchase is saved by the service (see <see cref="ShopDesk"/>); the screen closes only once it is.
/// </summary>
public partial class PurchaseScreen : UserControl
{
    private readonly TradeDocument _old;
    private readonly List<PurchaseLine> _lines = new();
    private ShopArticle _article;
    private PurchaseLine _edited;
    private bool _holdsVat;
    private int _otherOrder = -1;
    private bool _hasUnsavedLines;

    /// <summary>Creates the screen with the values of the first step.</summary>
    /// <param name="supplier">The supplier.</param>
    /// <param name="date">The purchase date.</param>
    /// <param name="receiptNo">The receipt number.</param>
    /// <param name="invoiceNo">The supplier's invoice number, possibly empty.</param>
    public PurchaseScreen(ShopParty supplier, DateTime date, string receiptNo, string invoiceNo)
        : this(null, supplier, date, receiptNo, invoiceNo)
    {
    }

    /// <summary>Reopens a saved purchase. Its number and supplier stay as they are once goods of it went back.</summary>
    internal PurchaseScreen(TradeDocument old)
        : this(old, old.Party, old.Date, old.Number, old.InvoiceNumber ?? string.Empty)
    {
        Heading.Text = Texts.Get("Purchase2.EditTitle");
        var isFree = !ShopBook.ReturnsOf(old).Any();
        (Supplier.IsEnabled, SupplierPick.IsEnabled, ReceiptNo.IsReadOnly) = (isFree, isFree, !isFree);
        _lines.AddRange(old.Lines.Select(l => new PurchaseLine(l.Article, l.Quantity, l.Cost, l.Price) { VatRate = l.VatRate }));
        ShowLines(null);
    }

    private PurchaseScreen(TradeDocument old, ShopParty supplier, DateTime date, string receiptNo, string invoiceNo)
    {
        _old = old;
        InitializeComponent();
        Supplier.ItemsSource = ShopParty.Suppliers;
        Supplier.SelectedItem = supplier;
        PurchaseDate.SelectedDate = date.Date;
        ReceiptNo.Text = receiptNo;
        InvoiceNo.Text = invoiceNo;
        Loaded += (_, _) =>
        {
            ShopBook.Changed += OnShopChanged;
            Host.Closing += OnClosing;
            ScannerKeys.Listen(Host, OnScanned);
        };
        Unloaded += (_, _) => ShopBook.Changed -= OnShopChanged;
    }

    private Window Host => Window.GetWindow(this);

    private ShopParty ChosenSupplier => (ShopParty)Supplier.SelectedItem;

    private DateTime Day => PurchaseDate.SelectedDate ?? DateTime.Today;

    /// <summary>True when no other purchase has this number.</summary>
    /// <param name="number">The number typed.</param>
    /// <param name="old">The purchase being changed, or null.</param>
    internal static bool IsFreeNumber(string number, TradeDocument old = null) =>
        number.Trim().Length > 0 && (ShopBook.Find(TradeKind.Purchase, number) is not { } found || found == old);

    // ---- The table ----

    /// <summary>Refills the table in the chosen order, keeps <paramref name="selected"/> selected, and recomputes the totals of all the lines.</summary>
    private void ShowLines(PurchaseLine selected)
    {
        for (var i = 0; i < _lines.Count; i++)
        {
            _lines[i].Number = i + 1;
        }

        Lines.ItemsSource = Arrange().ToList();
        Lines.SelectedItem = selected ?? _lines.LastOrDefault();
        Count.Text = _lines.Sum(l => l.Quantity).ToString("0.###", CultureInfo.InvariantCulture);
        TotalPrice.Text = ScreenAmounts.Format(_lines.Sum(l => l.Quantity * l.Price));
        TotalCost.Text = ScreenAmounts.Format(_lines.Sum(l => l.Total));
    }

    private IEnumerable<PurchaseLine> Arrange()
    {
        if (OnlyNew.IsChecked == true)
        {
            var known = new HashSet<ShopArticle>(ShopBook.Of(TradeKind.Purchase).Where(d => !d.Cancelled && d != _old).SelectMany(d => d.Lines).Select(l => l.Article));
            return _lines.Where(l => !known.Contains(l.Article));
        }

        if (SortByName.IsChecked == true)
        {
            return _lines.OrderBy(l => l.Article.Name, StringComparer.CurrentCulture);
        }

        return SortByOther.IsChecked != true ? _lines : _otherOrder switch
        {
            0 => _lines.OrderBy(l => l.Article.Code, StringComparer.CurrentCulture),
            1 => _lines.OrderBy(l => l.Article.Reference, StringComparer.CurrentCulture),
            2 => _lines.OrderBy(l => l.Article.Family, StringComparer.CurrentCulture),
            3 => _lines.OrderByDescending(l => l.Article.IsFavourite),
            _ => _lines,
        };
    }

    private void OnSort(object sender, RoutedEventArgs e)
    {
        if (IsInitialized)
        {
            ShowLines(Lines.SelectedItem as PurchaseLine);
        }
    }

    private void OnOtherSort(object sender, RoutedEventArgs e)
    {
        var chosen = ChoiceDialog.Ask(Host, Texts.Get("Purchase2.SortBy"), Texts.Get("Label.CodeBarre"), Texts.Get("Label.Reference"), Texts.Get("Label.Famille"), Texts.Get("Purchase2.Favourites"));
        _otherOrder = chosen < 0 ? _otherOrder : chosen;
        ShowLines(Lines.SelectedItem as PurchaseLine);
    }

    // ---- The strip where one line is typed ----

    /// <summary>Opens the strip for a new line, or for <paramref name="edited"/> when a line is being changed.</summary>
    private void OpenEntry(ShopArticle article, PurchaseLine edited)
    {
        _article = article;
        _edited = edited;
        _holdsVat = false;
        CostNet.IsChecked = true;
        EntryDiscount.Clear();
        EntryMargin.Clear();
        ShowArticle();
        EntryVat.Text = Texts.Format("Purchase2.VatRate", ScreenAmounts.Quantity(EntryRate));
        EntryCost.Text = edited?.CostText ?? ScreenAmounts.Format(article.ProposedCost);
        EntryPrice.Text = edited?.PriceText ?? article.PriceText;
        EntryQuantity.Text = edited?.QuantityText ?? string.Empty;
        ShowEntry(true);
        EntryQuantity.Focus();
        EntryQuantity.SelectAll();
    }

    /// <summary>The VAT rate of the line: the one of the day of the purchase for an article that was already on it.</summary>
    private decimal EntryRate => _edited?.VatRate ?? _old?.Lines.FirstOrDefault(l => l.Article == _article)?.VatRate ?? _article.VatRate;

    /// <summary>The purchase price before tax that the strip stands for, or null when it cannot be read.</summary>
    private decimal? EntryNetCost
    {
        get
        {
            if (!ScreenAmounts.TryParse(EntryCost.Text, out var typed))
            {
                return null;
            }

            // Hidden centimes: a price left as it was shown stays the exact one.
            var isUntouched = _edited != null && !_holdsVat && EntryCost.Text == _edited.CostText;
            return PurchaseLine.NetCost(isUntouched ? _edited.Cost : typed, EntryRate, _holdsVat, ScreenAmounts.ParseOrZero(EntryDiscount.Text));
        }
    }

    private void ShowArticle()
    {
        EntryName.Text = _article.Name;
        EntryReference.Text = _article.Reference;
        EntryFamily.Text = _article.Family;
        EntryStock.Text = _article.Stock.ToString(CultureInfo.InvariantCulture);
    }

    private void ShowEntry(bool open)
    {
        Entry.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        Tools.Visibility = open ? Visibility.Collapsed : Visibility.Visible;
    }

    private void OnTaxChosen(object sender, RoutedEventArgs e)
    {
        // The first button is ticked while the window is still being built: the second one does not exist yet.
        if (!IsInitialized || _article == null || CostWithVat.IsChecked == _holdsVat)
        {
            return;
        }

        var holdsVat = !_holdsVat;

        if (ScreenAmounts.TryParse(EntryCost.Text, out var typed))
        {
            EntryCost.Text = ScreenAmounts.Format(holdsVat ? PurchaseLine.WithVat(typed, EntryRate) : PurchaseLine.NetCost(typed, EntryRate, true, 0m));
        }

        _holdsVat = holdsVat;
        ShowNetCost();
    }

    private void OnCostTyped(object sender, TextChangedEventArgs e) => ShowNetCost();

    /// <summary>Says the price before tax when it is not the one typed, and lets the sale price follow the margin.</summary>
    private void ShowNetCost()
    {
        if (!IsInitialized || _article == null)
        {
            return;
        }

        var net = EntryNetCost;
        EntryNet.Text = net != null && (_holdsVat || ScreenAmounts.ParseOrZero(EntryDiscount.Text) > 0) ? Texts.Format("Purchase2.NetCost", ScreenAmounts.Format(net.Value)) : string.Empty;
        if (net != null && ScreenAmounts.TryParse(EntryMargin.Text, out var margin))
        {
            EntryPrice.Text = ScreenAmounts.Format(PurchaseLine.PriceFor(net.Value, margin));
        }
    }

    private void OnEntryOk(object sender, RoutedEventArgs e)
    {
        if (!ScreenAmounts.TryParse(EntryQuantity.Text, out var quantity) || quantity == 0)
        {
            EntryQuantity.Focus();
            return;
        }

        if (EntryNetCost is not { } cost)
        {
            EntryCost.Focus();
            return;
        }

        if (!ScreenAmounts.TryParse(EntryPrice.Text, out var price))
        {
            EntryPrice.Focus();
            return;
        }

        var line = _edited;
        if (line == null)
        {
            line = new PurchaseLine(_article, quantity, cost, price) { VatRate = EntryRate };
            _lines.Add(line);
        }
        else
        {
            line.Quantity = quantity;
            line.Cost = cost;
            line.Price = EntryPrice.Text == line.PriceText ? line.Price : price;
        }

        _hasUnsavedLines = true;
        ShowEntry(false);
        ShowLines(line);
    }

    private void OnEntryCancel(object sender, RoutedEventArgs e) => ShowEntry(false);

    private void OnArticleSheet(object sender, RoutedEventArgs e) => ArticleLists.Edit(Host, _article);

    private void OnEarlierPurchases(object sender, RoutedEventArgs e) => ListTools.Open(Host, ArticleLists.ReceiptsOf(_article));

    // ---- The toolbar ----

    private void OnAdd(object sender, RoutedEventArgs e)
    {
        var picked = ListTools.Pick<ShopArticle>(Host, ArticleLists.Dictionary());
        if (picked != null)
        {
            OpenEntry(picked, null);
        }
    }

    private void OnBarcodeKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || ShopArticle.Find(Barcode.Text) is not { } article)
        {
            return;
        }

        e.Handled = true;
        Barcode.Clear();
        OpenEntry(article, null);
    }

    /// <summary>A scan opens the entry of its article, to type the quantity and the price. While an entry is open it does nothing, not even fill a box.</summary>
    private void OnScanned(string code)
    {
        if (Entry.Visibility == Visibility.Visible)
        {
            return;
        }

        if (ShopArticle.Find(code) is { } article)
        {
            Barcode.Clear();
            OpenEntry(article, null);
        }
        else
        {
            Barcode.Text = code;
            Barcode.Focus();
            Barcode.SelectAll();
        }
    }

    private void EditSelected()
    {
        if (Lines.SelectedItem is PurchaseLine line)
        {
            OpenEntry(line.Article, line);
        }
    }

    private void OnEdit(object sender, RoutedEventArgs e) => EditSelected();

    private void OnLineDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (Entry.Visibility != Visibility.Visible)
        {
            EditSelected();
        }
    }

    private void OnRemove(object sender, RoutedEventArgs e)
    {
        if (Lines.SelectedItem is PurchaseLine line && ScreenCatalog.Ask(Host, Texts.Format("Purchase2.AskRemove", line.Article.Name)))
        {
            _lines.Remove(line);
            _hasUnsavedLines = true;
            ShowLines(null);
        }
    }

    private void OnExcel(object sender, RoutedEventArgs e) => SpreadsheetExport.Save(
        Host,
        Texts.Get("Purchase2.DraftTitle"),
        new[] { "List.ColRef", "Sale2.BasketLabelDesignation", "Articles.ColFamily", "Purchase2.ColPrice", "Purchase2.ColCost", "Sale2.ColQty", "Purchase2.ColTotal" }.Select(Texts.Get).ToList(),
        Arrange().Select(l => (IReadOnlyList<string>)new[] { l.Article.Reference, l.Article.Name, l.Article.Family, l.PriceText, l.CostText, l.QuantityText, l.TotalText }).ToList());

    private void OnPrint(object sender, RoutedEventArgs e) =>
        DocumentPreview.Show(Host, ShopDocuments.PurchaseDraft(ChosenSupplier, ReceiptNo.Text, Day, Arrange().Select(ToTradeLine).ToList()));

    private void OnPickSupplier(object sender, RoutedEventArgs e) =>
        Supplier.SelectedItem = ListTools.Pick<ShopParty>(Host, PartyLists.Suppliers()) ?? Supplier.SelectedItem;

    private void OnSupplierChanged(object sender, SelectionChangedEventArgs e) => ShowDebt();

    private void ShowDebt()
    {
        var debt = ChosenSupplier?.Balance ?? 0m;
        Debt.Text = debt > 0 ? Texts.Format("Purchase2.Debt", ScreenAmounts.WithSymbol(debt)) : string.Empty;
    }

    private void OnShopChanged()
    {
        ShowDebt();
        if (_article != null)
        {
            ShowArticle();
        }
    }

    private void OnCalculator(object sender, RoutedEventArgs e) => Process.Start("calc.exe");

    private void OnImport(object sender, RoutedEventArgs e)
    {
        foreach (var line in SpreadsheetTransfer.AskLines(Host, "Excel (*.xlsx)|*.xlsx") ?? Array.Empty<KeyValuePair<ShopArticle, decimal>>())
        {
            _lines.Add(new PurchaseLine(line.Key, line.Value, line.Key.ProposedCost, line.Key.Price));
            _hasUnsavedLines = true;
        }

        ShowLines(null);
    }

    // ---- The end ----

    private async void OnFinish(object sender, RoutedEventArgs e)
    {
        if (_lines.Count == 0 && _old == null)
        {
            _hasUnsavedLines = false;
            Host.Close();
            return;
        }

        if (_lines.Count == 0 || !IsFreeNumber(ReceiptNo.Text, _old))
        {
            ScreenCatalog.Notify(Host, Texts.Get(_lines.Count == 0 ? "Purchase2.EditEmpty" : "Label.CeNumeroDeBonEstVideOuDejaUtilise"));
            return;
        }

        var lines = _lines.Select(l => new TaxedAmount(l.Total, l.VatRate)).ToList();
        var payment = ScreenCatalog.Show(new SupplierPaymentDialog(ChosenSupplier, ReceiptNo.Text.Trim(), InvoiceNo.Text.Trim(), lines, _old), Host, 557, 545);
        if (!payment.Accepted)
        {
            return;
        }

        var due = payment.Unpaid > 0 ? ScreenCatalog.Show(new DueDateDialog(Day, _old?.DueDate), Host, 482, 290) : null;
        if (due is not { Accepted: false } && await StoreAsync(payment, due?.DueDate))
        {
            _hasUnsavedLines = false;
            Host?.Close();
        }
    }

    private async Task<bool> StoreAsync(SupplierPaymentDialog payment, DateTime? dueDate)
    {
        var purchase = new TradeDocument(TradeKind.Purchase, ReceiptNo.Text.Trim(), ChosenSupplier, _lines.Select(ToTradeLine))
        {
            Id = _old?.Id,
            Date = _old != null && _old.Date.Date == Day.Date ? _old.Date : Day.Date.Add(DateTime.Now.TimeOfDay),
            DueDate = dueDate,
        };
        payment.CopyTo(purchase);
        if (!MoneyLists.MayTakeCash(Host, purchase.Paid, purchase.Mode, _old?.Mode == purchase.Mode ? _old.Paid : 0m))
        {
            return false;
        }

        var saved = await ShopDesk.RunAsync(Host, () => ShopDesk.RecordAsync(purchase));
        if (saved == null)
        {
            return false;
        }

        if (ScreenCatalog.Ask(Host, Texts.Get("Label.ImprimerLeBonDeReception"), yesIsDefault: false))
        {
            PurchaseLists.PrintReceipt(Host, ShopBook.DocumentWith(saved));
        }

        return true;
    }

    private static TradeLine ToTradeLine(PurchaseLine line) => new(line.Article, line.Quantity, line.Price, line.Cost);

    /// <summary>The window's cross and Escape leave without saving, so they ask first when lines would be lost.</summary>
    private void OnClosing(object sender, CancelEventArgs e) =>
        e.Cancel = _hasUnsavedLines && !ScreenCatalog.Ask(Host, Texts.Get("Purchase2.AskLeave"), yesIsDefault: false, warning: true);
}
