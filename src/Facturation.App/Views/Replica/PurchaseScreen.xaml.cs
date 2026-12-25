using System;
using System.Collections.Generic;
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
/// The lines of a new purchase. "Ajouter" opens the article dictionary; the article chosen there is typed in a strip that takes the toolbar's place.
/// "Fermer" leaves at once when there are no lines, otherwise it goes through the supplier payment and, if something stays unpaid, the due date.
/// The finished purchase is saved by the service (see <see cref="ShopDesk"/>); the screen closes only once it is.
/// </summary>
public partial class PurchaseScreen : UserControl
{
    private readonly List<PurchaseLine> _lines = new();
    private ShopArticle _article;
    private PurchaseLine _edited;

    /// <summary>Creates the screen with the values of the first step.</summary>
    /// <param name="supplier">The supplier.</param>
    /// <param name="date">The purchase date.</param>
    /// <param name="receiptNo">The receipt number.</param>
    /// <param name="invoiceNo">The supplier's invoice number, possibly empty.</param>
    public PurchaseScreen(ShopParty supplier, DateTime date, string receiptNo, string invoiceNo)
    {
        InitializeComponent();
        Supplier.ItemsSource = ShopParty.Suppliers;
        Supplier.SelectedItem = supplier;
        PurchaseDate.SelectedDate = date;
        ReceiptNo.Text = receiptNo;
        InvoiceNo.Text = invoiceNo;
    }

    private Window Host => Window.GetWindow(this);

    /// <summary>Refills the table in the chosen order, keeps <paramref name="selected"/> selected, and recomputes the totals.</summary>
    private void ShowLines(PurchaseLine selected)
    {
        for (var i = 0; i < _lines.Count; i++)
        {
            _lines[i].Number = i + 1;
        }

        Lines.ItemsSource = SortByName.IsChecked == true ? _lines.OrderBy(l => l.Article.Name, StringComparer.CurrentCulture).ToList() : _lines.ToList();
        Lines.SelectedItem = selected ?? _lines.LastOrDefault();
        Count.Text = _lines.Sum(l => l.Quantity).ToString("0.###", CultureInfo.InvariantCulture);
        TotalPrice.Text = ScreenAmounts.Format(_lines.Sum(l => l.Quantity * l.Price));
        TotalCost.Text = ScreenAmounts.Format(_lines.Sum(l => l.Total));
    }

    /// <summary>Opens the strip for a new line, or for <paramref name="edited"/> when a line is being changed.</summary>
    private void OpenEntry(ShopArticle article, PurchaseLine edited)
    {
        _article = article;
        _edited = edited;
        EntryName.Text = article.Name;
        EntryReference.Text = article.Reference;
        EntryFamily.Text = article.Family;
        EntryStock.Text = article.Stock.ToString(CultureInfo.InvariantCulture);
        EntryCost.Text = edited?.CostText ?? ScreenAmounts.Format(article.ProposedCost);
        EntryPrice.Text = edited?.PriceText ?? article.PriceText;
        EntryQuantity.Text = edited?.QuantityText ?? string.Empty;
        ShowEntry(true);
        EntryQuantity.Focus();
        EntryQuantity.SelectAll();
    }

    private void ShowEntry(bool open)
    {
        Entry.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        Tools.Visibility = open ? Visibility.Collapsed : Visibility.Visible;
    }

    private void OnEntryOk(object sender, RoutedEventArgs e)
    {
        if (!ScreenAmounts.TryParse(EntryQuantity.Text, out var quantity) || quantity == 0)
        {
            EntryQuantity.Focus();
            return;
        }

        if (!ScreenAmounts.TryParse(EntryCost.Text, out var cost))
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
            line = new PurchaseLine(_article, quantity, cost, price);
            _lines.Add(line);
        }
        else
        {
            line.Quantity = quantity;
            line.Cost = cost;
            line.Price = price;
        }

        ShowEntry(false);
        ShowLines(line);
    }

    private void OnEntryCancel(object sender, RoutedEventArgs e) => ShowEntry(false);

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
            ShowLines(null);
        }
    }

    private void OnSort(object sender, RoutedEventArgs e)
    {
        if (IsInitialized)
        {
            ShowLines(Lines.SelectedItem as PurchaseLine);
        }
    }

    private void OnSupplierChanged(object sender, SelectionChangedEventArgs e)
    {
        var debt = ((ShopParty)Supplier.SelectedItem).Balance;
        Debt.Text = debt > 0 ? Texts.Format("Purchase2.Debt", ScreenAmounts.WithSymbol(debt)) : string.Empty;
    }

    private async void OnFinish(object sender, RoutedEventArgs e)
    {
        if (_lines.Count > 0)
        {
            var payment = ScreenCatalog.Show(
                new SupplierPaymentDialog((ShopParty)Supplier.SelectedItem, ReceiptNo.Text, _lines.Select(l => new TaxedAmount(l.Total, l.Article.VatRate)).ToList()), Host, 557, 545);
            if (!payment.Accepted)
            {
                return;
            }

            var date = PurchaseDate.SelectedDate ?? DateTime.Today;
            var due = payment.Unpaid > 0 ? ScreenCatalog.Show(new DueDateDialog(date), Host, 482, 290) : null;
            if (due is { Accepted: false })
            {
                return;
            }

            if (!await StoreAsync(payment, date, due?.DueDate))
            {
                return;
            }
        }

        Host?.Close();
    }

    private async Task<bool> StoreAsync(SupplierPaymentDialog payment, DateTime date, DateTime? dueDate)
    {
        var purchase = new TradeDocument(
            TradeKind.Purchase, ReceiptNo.Text.Trim(), (ShopParty)Supplier.SelectedItem, _lines.Select(l => new TradeLine(l.Article, l.Quantity, l.Price, l.Cost)))
        {
            Date = date.Date.Add(DateTime.Now.TimeOfDay),
            DueDate = dueDate,
            InvoiceNumber = InvoiceNo.Text.Trim().Length == 0 ? null : InvoiceNo.Text.Trim(),
        };
        payment.CopyTo(purchase);
        var saved = await ShopDesk.RunAsync(Host, () => ShopDesk.RecordAsync(purchase));
        if (saved == null)
        {
            return false;
        }

        if (ScreenCatalog.Ask(Host, Texts.Get("Label.ImprimerLeBonDeReception"), yesIsDefault: false))
        {
            DocumentPreview.Show(Host, ShopDocuments.For(ShopBook.DocumentWith(saved)));
        }

        return true;
    }

    private void OnCalculator(object sender, RoutedEventArgs e) => Process.Start("calc.exe");

    private void OnImport(object sender, RoutedEventArgs e)
    {
        foreach (var line in SpreadsheetTransfer.AskLines(Host, "Excel (*.xlsx)|*.xlsx") ?? Array.Empty<KeyValuePair<ShopArticle, decimal>>())
        {
            _lines.Add(new PurchaseLine(line.Key, line.Value, line.Key.ProposedCost, line.Key.Price));
        }

        ShowLines(null);
    }
}
