using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Facturation.App.Resources;
using Facturation.App.Views.Replica.Documents;
using Facturation.App.Views.Replica.Screens;

namespace Facturation.App.Views.Replica;

/// <summary>
/// The new-sale screen, also used for a customer return. It holds four baskets, one per client being served.
/// A finished sale is saved by the service (see <see cref="ShopDesk"/>); the basket is emptied only once it is.
/// </summary>
public partial class NewSaleScreen : UserControl
{
    private const int BasketCount = 4;

    /// <summary>The share of the list width each column takes (list, reference, family, quantity, price).</summary>
    private static readonly double[] ColumnShares = { 0.436, 0.131, 0.199, 0.094, 0.131 };

    private readonly List<SaleLine>[] _baskets = Enumerable.Range(0, BasketCount).Select(_ => new List<SaleLine>()).ToArray();
    private readonly ShopParty[] _clients = Enumerable.Repeat(ShopParty.Anonymous, BasketCount).ToArray();
    private readonly decimal[] _discounts = new decimal[BasketCount];
    private readonly bool _isReturn;
    private readonly TradeDocument _oldNote;
    private int _current;

    /// <summary>Creates the sale screen.</summary>
    public NewSaleScreen()
        : this(false)
    {
    }

    /// <summary>Creates the screen as a sale, or as a customer return (same layout, other title, no discount or margin, negative quantities).</summary>
    /// <param name="isReturn">True for the customer-return mode.</param>
    /// <param name="noteNumber">The old delivery note the return comes from, or null for a free return.</param>
    public NewSaleScreen(bool isReturn, string noteNumber = null)
    {
        _isReturn = isReturn;
        _oldNote = ShopBook.Find(TradeKind.Sale, noteNumber);
        InitializeComponent();
        UserLine.Text = ShopBook.User;
        DiscountUnit.Content = ShopSettings.Text("Symbol");
        Articles.ItemsSource = ArticlesInOrder();
        ClientBox.ItemsSource = ShopParty.Clients;
        if (isReturn)
        {
            ShowAsReturn();
        }
        else
        {
            ShowNoteNumber();
        }

        Articles.SelectedIndex = 0;
        ClientBox.SelectedItem = _clients[_current];
        SaleDate.Text = DateTime.Now.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        ShowBasket(null);
        Loaded += OnLoaded;
    }

    private List<SaleLine> Lines => _baskets[_current];

    private ShopParty Client => _clients[_current];

    private decimal BasketTotal => Lines.Sum(l => l.Total);

    /// <summary>The total after the discount on the whole sale; a discount never goes below zero.</summary>
    private decimal NetTotal => _isReturn ? BasketTotal : BasketTotal - Discount;

    private decimal Discount => decimal.Round(Math.Min(_discounts[_current], Math.Max(0m, BasketTotal)), 2, MidpointRounding.AwayFromZero);

    private Window Host => Window.GetWindow(this);

    /// <summary>The catalogue in the order chosen in the settings.</summary>
    private static List<ShopArticle> ArticlesInOrder() => (ShopSettings.Number("SortSale") switch
    {
        1 => ShopArticle.All.OrderBy(a => a.Family).ThenBy(a => a.Name),
        2 => ShopArticle.All.OrderBy(a => a.Name),
        3 => ShopArticle.All.OrderBy(a => a.Location).ThenBy(a => a.Name),
        _ => ShopArticle.All.AsEnumerable(),
    }).ToList();

    /// <summary>Hides what a return does not use. From an old note, only that note's article and client can be used.</summary>
    private void ShowAsReturn()
    {
        TitleText.Text = Texts.Get("Return2.Title");
        DeliveryNo.Text = _oldNote?.Number ?? string.Empty;
        InvoiceNo.Text = string.Empty;
        foreach (UIElement item in HeaderCanvas.Children)
        {
            if (item is FrameworkElement { Tag: "saleOnly" })
            {
                item.Visibility = Visibility.Hidden;
            }
        }

        BasketChoices.IsEnabled = false;
        BasketChoices.Opacity = 0.3;
        CancelSale.IsEnabled = false;
        CancelSale.Opacity = 0.3;
        if (_oldNote != null)
        {
            Articles.ItemsSource = _oldNote.Lines.Where(l => l.Delivered).Select(l => l.Article).Distinct().ToList();
            _clients[0] = _oldNote.Party;
            ClientBox.IsEnabled = false;
            PickClient.IsEnabled = false;
        }
    }

    /// <summary>A sale screen already filled with the lines of a quote.</summary>
    internal static NewSaleScreen FromQuote(TradeDocument quote)
    {
        var screen = new NewSaleScreen();
        screen.ClientBox.SelectedItem = quote.Party;
        foreach (var line in quote.Lines)
        {
            screen.Lines.Add(new SaleLine(line.Article, false) { Quantity = line.Quantity, UnitPrice = line.Price });
        }

        screen.ShowBasket(null);
        return screen;
    }

    private void ShowNoteNumber()
    {
        DeliveryNo.Text = ShopBook.NextNumber(TradeKind.Sale);
        InvoiceNo.Text = ShopBook.NextInvoiceNumber();
    }

    /// <summary>Refills the basket table and the totals, and keeps <paramref name="selected"/> (or the last line) selected.</summary>
    private void ShowBasket(SaleLine selected)
    {
        for (var i = 0; i < Lines.Count; i++)
        {
            Lines[i].Number = i + 1;
        }

        Basket.ItemsSource = Lines.ToList();
        Basket.SelectedItem = selected ?? Lines.LastOrDefault();

        var visibility = Lines.Count > 0 ? Visibility.Visible : Visibility.Hidden;
        BasketArea.Visibility = visibility;
        CountArea.Visibility = visibility;
        ClientName.Visibility = visibility;
        Total.Visibility = visibility;
        DiscountArea.Visibility = _isReturn ? Visibility.Hidden : visibility;

        ArticleCount.Text = Lines.Sum(l => l.SignedQuantity).ToString("0.###", CultureInfo.InvariantCulture);
        Total.Text = ScreenAmounts.Format(NetTotal);
        var cost = Lines.Sum(l => l.SignedQuantity * l.Article.ProfitCost);
        var profit = NetTotal - cost;
        var margin = cost == 0 ? 0m : Math.Round(profit * 100m / cost, 2);
        ProfitDetail.Text = Texts.Format("Sale2.ProfitLine", ScreenAmounts.WithSymbol(profit), margin.ToString("0.##", CultureInfo.InvariantCulture));
    }

    /// <summary>Puts an article in the basket; an article that is already there gets one more.</summary>
    private void AddArticle(ShopArticle article)
    {
        var line = Lines.FirstOrDefault(l => l.Article == article);
        if (line == null)
        {
            line = new SaleLine(article, _isReturn) { UnitPrice = PriceOf(article), Delivered = _isReturn || Undelivered.IsChecked != true };
            Lines.Add(line);
        }
        else
        {
            line.Quantity++;
        }

        ShowBasket(line);
    }

    /// <summary>The price asked: the one of the old note in a return, otherwise the list price with the discount or margin typed at the top.</summary>
    private decimal PriceOf(ShopArticle article)
    {
        if (_oldNote != null)
        {
            return _oldNote.Lines.First(l => l.Article == article).Price;
        }

        var margin = ScreenAmounts.ParseOrZero(PercentMargin.Text);
        var price = margin > 0 ? article.Cost * (1m + margin / 100m) : article.NetPrice * (1m - Math.Min(100m, ScreenAmounts.ParseOrZero(PercentOff.Text)) / 100m);
        return decimal.Round(price, 2, MidpointRounding.AwayFromZero);
    }

    private void OnRateTyped(object sender, TextChangedEventArgs e)
    {
        if (!IsInitialized)
        {
            return;
        }

        foreach (var line in Lines)
        {
            line.UnitPrice = PriceOf(line.Article);
        }

        ShowBasket(Basket.SelectedItem as SaleLine);
    }

    private void OnDiscountUnit(object sender, RoutedEventArgs e) => DiscountUnit.Content = Equals(DiscountUnit.Content, "%") ? ShopSettings.Text("Symbol") : "%";

    private void OnDiscountOk(object sender, RoutedEventArgs e)
    {
        var typed = ScreenAmounts.ParseOrZero(DiscountBox.Text);
        _discounts[_current] = Equals(DiscountUnit.Content, "%") ? decimal.Round(BasketTotal * Math.Min(100m, typed) / 100m, 2, MidpointRounding.AwayFromZero) : typed;
        ShowBasket(Basket.SelectedItem as SaleLine);
    }

    private void ChooseBasket(int index)
    {
        _current = index;
        DiscountUnit.Content = ShopSettings.Text("Symbol");
        DiscountBox.Text = _discounts[index].ToString("0.##", CultureInfo.InvariantCulture);
        for (var i = 0; i < BasketChoices.Children.Count; i++)
        {
            ((CheckBox)BasketChoices.Children[i]).IsChecked = i == index;
        }

        ClientBox.SelectedItem = Client;
        ShowBasket(null);
    }

    private void EmptyBasket()
    {
        Lines.Clear();
        _discounts[_current] = 0m;
        DiscountBox.Text = "0";
        ClientBox.SelectedItem = _isReturn || ShopSettings.IsOn("KeepClient") ? Client : ShopParty.Anonymous;
        ShowBasket(null);
    }

    /// <summary>Keeps the five list columns in proportion to the window, so the layout holds at any width.</summary>
    private void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (Articles.View is not GridView view || view.Columns.Count != ColumnShares.Length)
        {
            return;
        }

        var usable = Math.Max(300, Articles.ActualWidth - 30);
        for (var i = 0; i < ColumnShares.Length; i++)
        {
            view.Columns[i].Width = usable * ColumnShares[i];
        }
    }

    /// <summary>Listens on the window, not on the screen: when the selected basket line disappears the focus falls back to the window, and the keys must still work.</summary>
    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnLoaded;
        Host.PreviewKeyDown += OnShortcut;
    }

    /// <summary>The keys written on the buttons. Space opens the till, except while typing in a box or choosing in a list of names.</summary>
    private void OnShortcut(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key is >= Key.F1 and <= Key.F4 && BasketChoices.IsEnabled)
        {
            ChooseBasket(key - Key.F1);
        }
        else if (key == Key.F6 && ClientBox.IsEnabled)
        {
            ClientBox.Focus();
        }
        else if (key == Key.F7)
        {
            CodeBox.Focus();
        }
        else if (key == Key.F8)
        {
            Basket.Focus();
        }
        else if (key == Key.F9 && CancelSale.IsEnabled)
        {
            CancelBasket();
        }
        else if (key == Key.F10)
        {
            Articles.Focus();
        }
        else if (key == Key.Space && e.OriginalSource is not (TextBox or ComboBox or ComboBoxItem or MenuItem or CheckBox))
        {
            OpenTill();
        }
        else
        {
            return;
        }

        e.Handled = true;
    }

    private void OnCodeKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || CodeBox.Text.Trim().Length == 0)
        {
            return;
        }

        var article = ShopArticle.Find(CodeBox.Text);
        var weight = 0m;
        if (article == null)
        {
            ScaleLabel.TryRead(CodeBox.Text.Trim(), out article, out weight);
        }

        CodeBox.SelectAll();
        if (article == null || !Articles.ItemsSource.Cast<ShopArticle>().Contains(article))
        {
            Beep("BeepUnknown");
            return;
        }

        var isKnown = Lines.Any(l => l.Article == article);
        if (isKnown)
        {
            Beep("BeepTwice");
        }

        AddArticle(article);
        if (weight > 0)
        {
            var line = Lines.First(l => l.Article == article);
            line.Quantity = isKnown ? line.Quantity - 1m + weight : weight;
            ShowBasket(line);
        }
        else
        {
            AskQuantity(article);
        }
    }

    private static void Beep(string setting)
    {
        if (ShopSettings.IsOn(setting))
        {
            System.Media.SystemSounds.Exclamation.Play();
        }
    }

    /// <summary>Opens the quantity and price window for the article just added, when the settings ask for it.</summary>
    private void AskQuantity(ShopArticle article)
    {
        if (ShopSettings.Is("QuantityMode", 0))
        {
            var line = Lines.First(l => l.Article == article);
            ScreenCatalog.Show(new LineEditorDialog(line), Host, 642, 400);
            ShowBasket(line);
        }
    }

    /// <summary>"Ajouter": asks before the first article; once a line exists it adds one to the selected line without asking.</summary>
    private void OnAddLine(object sender, RoutedEventArgs e)
    {
        if (Basket.SelectedItem is SaleLine line)
        {
            line.Quantity++;
            ShowBasket(line);
        }
        else if (Articles.SelectedItem is ShopArticle article
            && ScreenCatalog.Ask(Host, Texts.Format("Sale2.AskAdd", article.Name), yesIsDefault: false, warning: true))
        {
            AddArticle(article);
        }
    }

    private void OnArticleDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is FrameworkElement { DataContext: ShopArticle article })
        {
            AddArticle(article);
            AskQuantity(article);
        }
    }

    private void OnRemoveLine(object sender, RoutedEventArgs e)
    {
        if (Basket.SelectedItem is SaleLine line && ScreenCatalog.Ask(Host, Texts.Format("Sale2.AskRemove", line.Number, line.Article.Name)))
        {
            Lines.Remove(line);
            ShowBasket(null);
        }
    }

    private void OnLineDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is FrameworkElement { DataContext: SaleLine line }
            && ScreenCatalog.Show(new LineEditorDialog(line), Host, 642, 400).Changed)
        {
            ShowBasket(line);
        }
    }

    private void CancelBasket()
    {
        if (Lines.Count > 0 && ScreenCatalog.Ask(Host, Texts.Format("Sale2.AskCancel", _current + 1)))
        {
            EmptyBasket();
        }
    }

    private void OnCancelSale(object sender, RoutedEventArgs e) => CancelBasket();

    /// <summary>"Caisse": the drawer password when the basket is empty, the refund window in a return, the payment window otherwise.</summary>
    private void OpenTill()
    {
        if (Lines.Count == 0)
        {
            ScreenCatalog.Show(new DrawerPasswordDialog(), Host, 342, 112);
            return;
        }

        if (_isReturn)
        {
            FinishReturn();
        }
        else
        {
            FinishSale();
        }
    }

    private async void FinishReturn()
    {
        var tooMany = _oldNote == null ? null : Lines.FirstOrDefault(l => l.Quantity > StillReturnable(l.Article));
        if (tooMany != null)
        {
            ScreenCatalog.Notify(Host, Texts.Format("Label.CeBonNePermetPlusDeRetournerQueP0XP1", ScreenAmounts.Quantity(StillReturnable(tooMany.Article)), tooMany.Article.Name));
            return;
        }

        var back = new TradeDocument(TradeKind.CustomerReturn, null, Client, TradeLines())
        {
            SourceNumber = _oldNote?.Number,
            IsTaxIncluded = _oldNote?.IsTaxIncluded ?? false,
        };
        back.Discount = _oldNote == null ? 0m : ShopTaxes.Share(_oldNote.Discount, back.LinesTotal, _oldNote.LinesTotal);
        var refund = ScreenCatalog.Show(new RefundDialog(back, _oldNote), Host, 800, 590);
        if (!refund.Accepted)
        {
            return;
        }

        var saved = await ShopDesk.RunAsync(Host, () => ShopDesk.WithPhotosAsync(refund.Photos.Photos, ids => ShopDesk.RecordAsync(back, refund.WantsCreditNote, photoIds: ids)));
        if (saved != null)
        {
            EmptyBasket();
            var recorded = ShopBook.DocumentWith(saved);
            ShowPreview(refund.WantsCreditNote ? ShopDocuments.CreditNote(recorded) : ShopDocuments.For(recorded));
        }
    }

    /// <summary>What was sold on the old note, less what already came back.</summary>
    private decimal StillReturnable(ShopArticle article) =>
        _oldNote.Lines.Where(l => l.Article == article && l.Delivered).Sum(l => l.Quantity)
        - ShopBook.ReturnsOf(_oldNote).SelectMany(r => r.Lines).Where(l => l.Article == article).Sum(l => l.Quantity);

    private async void FinishSale()
    {
        var missing = ShopSettings.Is("BlockStock", 1) ? Lines.FirstOrDefault(l => l.Delivered && l.Quantity > l.Article.Stock) : null;
        if (missing != null)
        {
            ScreenCatalog.Notify(Host, Texts.Format("Label.QuantiteNonDisponibleP0EnStockP1", missing.Article.Name, ScreenAmounts.Quantity(missing.Article.Stock)));
            return;
        }

        var cut = ShopSettings.IsOn("CheckUnits") ? Lines.FirstOrDefault(l => l.Article.Unit == "U" && l.Quantity != decimal.Truncate(l.Quantity)) : null;
        if (cut != null)
        {
            ScreenCatalog.Notify(Host, Texts.Format("Sale2.WholeUnits", cut.Article.Name));
            return;
        }

        var loss = ShopSettings.IsOn("AlertNoProfit") ? Lines.FirstOrDefault(l => l.UnitPrice <= l.Article.ProfitCost) : null;
        if (loss != null && !ScreenCatalog.Ask(Host, Texts.Format("Sale2.NoProfit", loss.Article.Name), yesIsDefault: false, warning: true))
        {
            return;
        }

        var payment = ScreenCatalog.Show(new PaymentDialog(Lines.Select(l => new TaxedAmount(l.Total, l.Article.VatRate)).ToList(), Discount, Client), Host, 800, 600);
        if (!payment.Accepted)
        {
            return;
        }

        var asked = new TradeDocument(TradeKind.Sale, null, payment.Client, TradeLines()) { Discount = Discount, Date = SaleMoment() };
        payment.CopyTo(asked);
        var saved = await ShopDesk.RunAsync(Host, () => ShopDesk.RecordAsync(asked, payment.WantsInvoice, payment.CreditCode));
        if (saved == null)
        {
            return;
        }

        EmptyBasket();
        ShowNoteNumber();
        ShowPapers(ShopBook.DocumentWith(saved), payment);
    }

    private void ShowPapers(TradeDocument sale, PaymentDialog payment)
    {
        // First, because the client is waiting for it.
        if (payment.WantsTicket)
        {
            PrintTicket(ShopDocuments.Ticket(sale, payment.Received));
        }

        if (payment.WantsNote)
        {
            ShowPreview(ShopDocuments.DeliveryNote(sale), payment.Paper);
        }

        if (ShopSettings.IsOn("RemovalNote"))
        {
            ShowPreview(ShopDocuments.RemovalNote(sale), payment.Paper);
        }

        if (sale.InvoiceNumber != null)
        {
            ShowPreview(ShopDocuments.Invoice(new SalesInvoice(new[] { sale })), payment.Paper);
        }
    }

    private List<TradeLine> TradeLines() => Lines.Select(l => new TradeLine(l.Article, l.Quantity, l.UnitPrice, l.Article.ProfitCost, l.Delivered)).ToList();

    /// <summary>The day typed on the screen with the time of now; today when it cannot be read.</summary>
    private DateTime SaleMoment() =>
        DateTime.TryParseExact(SaleDate.Text.Trim(), "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day.Add(DateTime.Now.TimeOfDay) : DateTime.Now;

    /// <summary>
    /// The ticket is shown first, or goes straight to the printer, as the settings say. It is shown too when no printer is chosen or when the
    /// printer does not answer, so a ticket that was asked for is never lost without a word.
    /// </summary>
    private void PrintTicket(PrintModel ticket)
    {
        if (!ShopSettings.IsOn("TicketPreview") && DocumentPrinter.TryPrintTicket(ticket, out var problem))
        {
            if (problem == null)
            {
                return;
            }

            ScreenCatalog.Notify(Host, problem);
        }

        DocumentPreview.Show(Host, ticket);
    }

    private void ShowPreview(PrintModel model, PaperKind? paper = null)
    {
        if (ShopSettings.Is("PreviewAfter", 1))
        {
            model.Paper = paper ?? model.Paper;
            DocumentPreview.Show(Host, model);
        }
    }

    private void AddLines(IEnumerable<KeyValuePair<ShopArticle, decimal>> chosen)
    {
        foreach (var (article, quantity) in (chosen ?? Enumerable.Empty<KeyValuePair<ShopArticle, decimal>>()).Select(c => (c.Key, c.Value)))
        {
            if (_oldNote != null && !Articles.ItemsSource.Cast<ShopArticle>().Contains(article))
            {
                continue;
            }

            var isNew = Lines.All(l => l.Article != article);
            AddArticle(article);
            Lines.First(l => l.Article == article).Quantity += quantity - 1m;
            ShowBasket(isNew ? null : Lines.First(l => l.Article == article));
        }
    }

    private void OnFavourites(object sender, RoutedEventArgs e) => AddLines(ScreenCatalog.Show(new FavouritesScreen(), Host, 1200, 720).Result);

    /// <summary>Reads the articles and clients again, keeping the basket.</summary>
    private void OnRefresh(object sender, RoutedEventArgs e)
    {
        if (_oldNote == null)
        {
            Articles.ItemsSource = ArticlesInOrder();
        }

        ClientBox.Items.Refresh();
        OnClientChanged(sender, null);
        ShowBasket(Basket.SelectedItem as SaleLine);
    }

    private void OnTill(object sender, RoutedEventArgs e) => OpenTill();

    private void OnBasketChosen(object sender, RoutedEventArgs e) => ChooseBasket(BasketChoices.Children.IndexOf((UIElement)sender));

    private void OnClientChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ClientBox.SelectedItem is not ShopParty client)
        {
            return;
        }

        _clients[_current] = client;
        ClientName.Text = client.Name;
        BalanceText.Text = client.Balance > 0 ? Texts.Format("Sale2.PositiveBalance", ScreenAmounts.WithSymbol(client.Balance)) : string.Empty;
    }

    private void OnPickClient(object sender, RoutedEventArgs e)
    {
        var picked = ListTools.Pick<ShopParty>(Host, PartyLists.Clients());
        if (picked != null)
        {
            ClientBox.SelectedItem = picked;
        }
    }

    private void OnTwins(object sender, RoutedEventArgs e)
    {
        if (Lines.Count == 0)
        {
            ScreenCatalog.Notify(Host, Texts.Get("Sale2.BasketEmpty"));
            return;
        }

        ScreenCatalog.Open("Twins", Host);
    }

    private void OnClose(object sender, RoutedEventArgs e) => Host?.Close();

    private void OnCalculator(object sender, RoutedEventArgs e) => Process.Start("calc.exe");

    private void OnImportExcel(object sender, RoutedEventArgs e) => AddLines(SpreadsheetTransfer.AskLines(Host, "Excel (*.xlsx)|*.xlsx"));

    private void OnImportScanner(object sender, RoutedEventArgs e) => AddLines(SpreadsheetTransfer.AskLines(Host, "Texte (*.txt;*.csv)|*.txt;*.csv"));

    private void OnArrival(object sender, RoutedEventArgs e) => ScreenCatalog.Open("NewPurchase", Host);

    private void OnPriceDisplay(object sender, RoutedEventArgs e) => ScreenCatalog.Open("PriceDisplay", Host);
}
