using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using Facturation.App.Resources;
using Facturation.App.Views.Replica.Documents;
using Facturation.App.Views.Replica.Forms;

namespace Facturation.App.Views.Replica.Screens;

/// <summary>Writes or changes an order to a supplier or a quote for a client. Neither moves stock or money.</summary>
public partial class IntentScreen : UserControl
{
    private readonly TradeKind _kind;
    private readonly TradeDocument _old;
    private readonly List<IntentLine> _lines = new();

    /// <summary>Creates the editor.</summary>
    /// <param name="kind">An order or a quote.</param>
    /// <param name="old">The document to change, or null for a new one.</param>
    internal IntentScreen(TradeKind kind, TradeDocument old)
    {
        _kind = kind;
        _old = old;
        InitializeComponent();
        var number = old?.Number ?? ShopBook.NextNumber(kind);
        TitleText.Text = Texts.Format(IsOrder ? "Label.CommandeP0" : "Label.FactureProformaP0", number);
        PartyLabel.Text = IsOrder ? Texts.Get("Label.Fournisseur") : Texts.Get("Label.Client");
        PartyBox.ItemsSource = IsOrder ? ShopParty.Suppliers.Where(s => s != ShopParty.OpeningStock).ToList() : ShopParty.Clients;
        PartyBox.SelectedItem = old?.Party;
        DateText.Text = ScreenDates.Day(old?.Date ?? DateTime.Now);
        RemarkBox.Text = old?.Remark ?? string.Empty;
        WithVat.IsChecked = old?.Vat > 0;
        WithVat.IsEnabled = IsOrder || !ShopTaxes.PricesHoldVat || old?.Vat > 0; // VAT is not added to prices that hold it
        LinePriceColumn.Header = PriceCaption;
        PriceColumn.Header = IsOrder ? Texts.Get("Label.DernierPrixDAchat") : Texts.Get("Label.PrixDeVente");
        PriceColumn.DisplayMemberBinding = new Binding(IsOrder ? nameof(ShopArticle.LastCost) : nameof(ShopArticle.PriceText));
        Articles.ItemsSource = ShopArticle.All.OrderBy(a => a.Name).ToList();
        Articles.SelectedIndex = 0;
        _lines.AddRange((old?.Lines ?? Array.Empty<TradeLine>()).Select(l => new IntentLine(l.Article, l.Quantity, IsOrder ? l.Cost : l.Price)));
        ShowLines(null);
        Loaded += OnLoaded;
    }

    /// <summary>The document saved, or null when the window was closed without saving.</summary>
    internal TradeDocument Result { get; private set; }

    private bool IsOrder => _kind == TradeKind.Order;

    private string PriceCaption => IsOrder ? Texts.Get("Label.PrixUHT") : PriceTextExtension.For("Label.PrixUHT");

    private Window Host => Window.GetWindow(this);

    private decimal Net => _lines.Sum(l => l.Total);

    private decimal Vat => WithVat.IsChecked == true ? ShopTaxes.Vat(_lines.Select(l => new TaxedAmount(l.Total, l.Article.VatRate))) : 0m;

    private void ShowLines(IntentLine selected)
    {
        Lines.ItemsSource = _lines.ToList();
        Lines.SelectedItem = selected ?? _lines.LastOrDefault();
        TotalText.Text = ShopDocuments.Dinars(Net + Vat);
    }

    private void Add(ShopArticle article)
    {
        if (article == null)
        {
            return;
        }

        var line = _lines.FirstOrDefault(l => l.Article == article);
        if (line == null)
        {
            line = new IntentLine(article, 1m, IsOrder ? article.LastCost : article.NetPrice);
            _lines.Add(line);
        }
        else
        {
            line.Quantity++;
        }

        ShowLines(line);
    }

    private void EditLine(IntentLine line)
    {
        if (line == null)
        {
            return;
        }

        var values = FormDialog.Ask(
            Host,
            line.Name,
            new[] { FormField.Number("Quantity", Texts.Get("Label.Quantite"), line.Quantity).Required(), FormField.Number("Price", PriceCaption, line.Price).Required() },
            2,
            460,
            230,
            v => v.Number("Quantity") <= 0 ? Texts.Get("Label.LaQuantiteDoitEtrePlusGrandeQueZero") : null);
        if (values != null)
        {
            line.Quantity = values.Number("Quantity");
            line.Price = values.Number("Price");
            ShowLines(line);
        }
    }

    private void OnAdd(object sender, RoutedEventArgs e) => Add(Articles.SelectedItem as ShopArticle);

    private void OnArticleDoubleClick(object sender, MouseButtonEventArgs e) => Add((e.OriginalSource as FrameworkElement)?.DataContext as ShopArticle);

    private void OnCodeKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            AddByCode();
        }
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnLoaded;
        ScannerKeys.Listen(Host, code =>
        {
            CodeBox.Text = code;
            CodeBox.Focus();
            AddByCode();
        });
    }

    private void AddByCode()
    {
        Add(ShopArticle.Find(CodeBox.Text));
        CodeBox.SelectAll();
    }

    private void OnEdit(object sender, RoutedEventArgs e) => EditLine(Lines.SelectedItem as IntentLine);

    private void OnLineDoubleClick(object sender, MouseButtonEventArgs e) => EditLine((e.OriginalSource as FrameworkElement)?.DataContext as IntentLine);

    private void OnRemove(object sender, RoutedEventArgs e)
    {
        if (Lines.SelectedItem is IntentLine line)
        {
            _lines.Remove(line);
            ShowLines(null);
        }
    }

    private void OnVatChanged(object sender, RoutedEventArgs e) => ShowLines(Lines.SelectedItem as IntentLine);

    private async void OnSave(object sender, RoutedEventArgs e)
    {
        if (PartyBox.SelectedItem is not ShopParty party)
        {
            ScreenCatalog.Notify(Host, IsOrder ? Texts.Get("Label.ChoisissezUnFournisseur") : Texts.Get("Label.ChoisissezUnClient"));
            return;
        }

        if (_lines.Count == 0)
        {
            ScreenCatalog.Notify(Host, Texts.Get("Label.AjoutezAuMoinsUnArticle"));
            return;
        }

        var lines = _lines.Select(l => IsOrder ? new TradeLine(l.Article, l.Quantity, l.Article.NetPrice, l.Price) : new TradeLine(l.Article, l.Quantity, l.Price, l.Article.Cost));
        var made = new TradeDocument(_kind, null, party, lines) { Id = _old?.Id, Date = _old?.Date ?? DateTime.Now, Vat = Vat, Remark = RemarkBox.Text.Trim() };
        var saved = await ShopDesk.RunAsync(Host, () => ShopDesk.RecordAsync(made));
        if (saved == null)
        {
            return;
        }

        Result = ShopBook.DocumentWith(saved);
        Host?.Close();
    }

    private void OnClose(object sender, RoutedEventArgs e) => Host?.Close();

    /// <summary>A line while it is being written.</summary>
    private sealed class IntentLine
    {
        /// <summary>Creates a line.</summary>
        public IntentLine(ShopArticle article, decimal quantity, decimal price)
        {
            Article = article;
            Quantity = quantity;
            Price = price;
        }

        /// <summary>The article.</summary>
        public ShopArticle Article { get; }

        /// <summary>The quantity.</summary>
        public decimal Quantity { get; set; }

        /// <summary>The price of one unit.</summary>
        public decimal Price { get; set; }

        /// <summary>The total of the line.</summary>
        public decimal Total => ShopTaxes.Line(Quantity, Price);

        /// <summary>The article's name.</summary>
        public string Name => Article.Name;

        /// <summary>The article's reference.</summary>
        public string Reference => Article.Reference;

        /// <summary>The quantity as shown.</summary>
        public string QuantityText => ScreenAmounts.Quantity(Quantity);

        /// <summary>The price as shown.</summary>
        public string PriceText => ScreenAmounts.Format(Price);

        /// <summary>The total as shown.</summary>
        public string TotalText => ScreenAmounts.Format(Total);
    }
}
