using System;
using System.Linq;
using System.Threading.Tasks;
using Facturation.App.Services.Client;
using Facturation.App.ViewModels;
using Facturation.Contracts.Rpc;
using Facturation.Platform.Ipc;
using Facturation.Tests.Support;
using Xunit;

namespace Facturation.Tests.App;

public class ProductsViewModelTests
{
    private readonly FakeServiceClient _client = new();

    private static ProductSummary P(string id, string label, string sku = null, string barcode = null, long price = 12050, long tax = 1900, bool tracked = true, bool active = true, long onHand = 0) =>
        new() { Id = id, Label = label, Sku = sku, Barcode = barcode, PriceMinor = price, TaxRateScaled = tax, StockTracked = tracked, Active = active, OnHandScaled = onHand };

    private ProductsViewModel New(string role = "Manager", params ProductSummary[] products)
    {
        _client.ProductsResult = ClientResult<ProductsInfo>.Success(new ProductsInfo { Products = products.ToList() });
        return new ProductsViewModel(_client, role, TimeSpan.Zero);
    }

    private static T Payload<T>(string json) => WireJson.Read<T>(json);

    [Fact]
    public async Task The_list_shows_price_tax_and_stock_in_french_and_warns_about_negative_stock()
    {
        var vm = New("Manager", P("1", "Lait", price: 125050, onHand: 2500), P("2", "Pain", onHand: -3000, tax: 550), P("3", "Livraison", tracked: false), P("4", "Vieux", active: false));
        await vm.LoadAsync();

        Assert.Equal(4, vm.Products.Count);
        Assert.Contains("1", vm.Products[0].PriceText);
        Assert.Contains("250,50", vm.Products[0].PriceText);
        Assert.Equal("19 %", vm.Products[0].TaxText);
        Assert.Equal("2,5", vm.Products[0].StockText);
        Assert.False(vm.Products[0].IsStockNegative);
        Assert.Equal("-3", vm.Products[1].StockText);
        Assert.True(vm.Products[1].IsStockNegative);
        Assert.Equal("Stock négatif", vm.Products[1].StockWarning);
        Assert.Equal("5,5 %", vm.Products[1].TaxText);
        Assert.Equal("Service", vm.Products[2].StockText);
        Assert.Equal("Désactivé", vm.Products[3].StatusText);
    }

    [Fact]
    public async Task Typing_in_the_search_box_asks_the_service_for_the_first_page_with_those_words()
    {
        var vm = New("Manager", P("1", "Lait"));
        await vm.LoadAsync();
        _client.ProductQueries.Clear();

        vm.Search = "6130";
        await vm.PendingSearch;

        var query = Assert.Single(_client.ProductQueries);
        Assert.Equal("6130", query.Search);
        Assert.Equal(0, query.Offset);
        Assert.Equal(100, query.Limit);
    }

    [Fact]
    public async Task Keystrokes_typed_within_the_delay_send_only_the_last_search()
    {
        _client.ProductsResult = ClientResult<ProductsInfo>.Success(new ProductsInfo());
        var vm = new ProductsViewModel(_client, "Manager", TimeSpan.FromMilliseconds(80));

        vm.Search = "l";
        var first = vm.PendingSearch;
        vm.Search = "la";
        vm.Search = "lait";
        await vm.PendingSearch;
        await first;

        Assert.Equal(new[] { "lait" }, _client.ProductQueries.Select(q => q.Search).ToArray());
    }

    [Fact]
    public async Task The_screen_shows_the_page_range_and_the_buttons_move_by_one_page_and_stop_at_the_ends()
    {
        var vm = New("Manager");
        _client.ProductsHandler = q =>
        {
            var rows = Enumerable.Range(q.Offset, Math.Min(q.Limit, 250 - q.Offset)).Select(i => P("id" + i, "Produit " + i)).ToList();
            return ClientResult<ProductsInfo>.Success(new ProductsInfo { Products = rows, Total = 250, Offset = q.Offset });
        };
        await vm.LoadAsync();

        Assert.Equal("1 à 100 sur 250", vm.PageText);
        Assert.False(vm.PreviousPageCommand.CanExecute(null));
        Assert.True(vm.NextPageCommand.CanExecute(null));

        await vm.NextPageCommand.ExecuteAsync();
        Assert.Equal("101 à 200 sur 250", vm.PageText);
        Assert.Equal("Produit 100", vm.Products[0].Label);
        await vm.NextPageCommand.ExecuteAsync();
        Assert.Equal("201 à 250 sur 250", vm.PageText);
        Assert.Equal(50, vm.Products.Count);
        Assert.False(vm.NextPageCommand.CanExecute(null));

        await vm.PreviousPageCommand.ExecuteAsync();
        Assert.Equal("101 à 200 sur 250", vm.PageText);

        vm.Search = "x";
        await vm.PendingSearch;
        Assert.Equal(0, _client.ProductQueries.Last().Offset); // a new search starts on the first page
    }

    [Fact]
    public async Task An_empty_result_says_so()
    {
        var vm = New("Manager");
        await vm.LoadAsync();
        Assert.Equal("Aucun produit pour le moment.", vm.PageText);
    }

    [Fact]
    public async Task The_product_being_edited_stays_selected_with_its_typed_text_when_the_search_moves_it_off_the_page()
    {
        var vm = New("Manager", P("1", "Lait", price: 12050));
        await vm.LoadAsync();
        vm.SelectedProduct = vm.Products[0];
        vm.Price = "99";
        _client.ProductsHandler = _ => ClientResult<ProductsInfo>.Success(new ProductsInfo { Products = { P("2", "Pain") }, Total = 1 });

        vm.Search = "pain";
        await vm.PendingSearch;
        vm.SelectedProduct = null; // what the list control does when the page changes

        Assert.Equal("1", vm.SelectedProduct.Id);
        Assert.True(vm.HasSelection);
        Assert.Equal("Modifier le produit", vm.FormTitle);
        Assert.Equal("99", vm.Price);
    }

    [Fact]
    public async Task After_a_save_the_saved_product_is_fetched_by_its_id_even_when_it_is_not_on_the_page()
    {
        var vm = New("Manager");
        await vm.LoadAsync();
        vm.Label = "Zèbre";
        vm.Price = "10";
        _client.CommandResults.Enqueue(ClientResult<CommandInfo>.Success(new CommandInfo { ResultRef = "z-id" }));
        _client.ProductsHandler = q => q.Id == "z-id"
            ? ClientResult<ProductsInfo>.Success(new ProductsInfo { Products = { P("z-id", "Zèbre", price: 1000) }, Total = 1 })
            : ClientResult<ProductsInfo>.Success(new ProductsInfo { Products = { P("a", "Autre") }, Total = 300 });

        await vm.SaveCommand.ExecuteAsync();

        Assert.Equal("z-id", vm.SelectedProduct.Id);
        Assert.Equal("Modifier le produit", vm.FormTitle);
        Assert.Equal("Autre", Assert.Single(vm.Products).Label);
        Assert.Contains(_client.ProductQueries, q => q.Id == "z-id");
    }

    [Fact]
    public async Task Selecting_a_product_fills_the_form_with_editable_text()
    {
        var vm = New("Manager", P("1", "Lait", "L1", "123", price: 125050, tax: 550, tracked: false, active: false));
        await vm.LoadAsync();

        vm.SelectedProduct = vm.Products[0];

        Assert.Equal("Lait", vm.Label);
        Assert.Equal("L1", vm.Sku);
        Assert.Equal("123", vm.Barcode);
        Assert.Equal("1250,50", vm.Price);
        Assert.Equal("5,5", vm.Tax);
        Assert.False(vm.Tracked);
        Assert.False(vm.Active);
        Assert.Equal("Modifier le produit", vm.FormTitle);

        vm.NewCommand.Execute(null);
        Assert.Equal(string.Empty, vm.Label);
        Assert.Equal("19", vm.Tax);
        Assert.True(vm.Tracked && vm.Active);
        Assert.Equal("Nouveau produit", vm.FormTitle);
        Assert.False(vm.HasSelection);
    }

    [Fact]
    public async Task Saving_a_new_product_sends_whole_numbers_and_no_id_then_reloads_and_selects_it()
    {
        var vm = New("Manager");
        await vm.LoadAsync();
        vm.Label = "  Lait 1L ";
        vm.Sku = "";
        vm.Barcode = " 6130 ";
        vm.Price = "1 250,5";
        vm.Tax = "19";
        _client.CommandResults.Enqueue(ClientResult<CommandInfo>.Success(new CommandInfo { ResultRef = "new-id" }));
        _client.ProductsResult = ClientResult<ProductsInfo>.Success(new ProductsInfo { Products = { P("new-id", "Lait 1L", barcode: "6130", price: 125050) } });

        await vm.SaveCommand.ExecuteAsync();

        var sent = _client.Commands.Single();
        Assert.Equal("SaveCatalogItem", sent.Name);
        var payload = Payload<SaveCatalogItemPayload>(sent.Payload);
        Assert.Null(payload.Id);
        Assert.Equal("Lait 1L", payload.Label);
        Assert.Null(payload.Sku);
        Assert.Equal("6130", payload.Barcode);
        Assert.Equal(125050, payload.PriceMinor);
        Assert.Equal(1900, payload.TaxRateScaled);
        Assert.True(payload.StockTracked && payload.Active);
        Assert.Equal("new-id", vm.SelectedProduct.Id);
        Assert.False(vm.MessageIsError);
        Assert.Contains("Lait 1L", vm.Message);
    }

    [Fact]
    public async Task Saving_an_existing_product_sends_its_id()
    {
        var vm = New("Owner", P("7", "Lait"));
        await vm.LoadAsync();
        vm.SelectedProduct = vm.Products[0];
        vm.Price = "99";

        await vm.SaveCommand.ExecuteAsync();

        var payload = Payload<SaveCatalogItemPayload>(_client.Commands.Single().Payload);
        Assert.Equal("7", payload.Id);
        Assert.Equal(9900, payload.PriceMinor);
    }

    [Theory]
    [InlineData("abc", "19", "prix valide")]
    [InlineData("", "19", "prix valide")]
    [InlineData("10", "abc", "TVA")]
    [InlineData("10", "150", "TVA")]
    public async Task Bad_numbers_are_caught_on_the_screen_and_nothing_is_sent(string price, string tax, string expected)
    {
        var vm = New();
        await vm.LoadAsync();
        vm.Label = "x";
        vm.Price = price;
        vm.Tax = tax == "150" ? "19,999" : tax;

        await vm.SaveCommand.ExecuteAsync();

        Assert.Contains(expected, vm.Message);
        Assert.True(vm.MessageIsError);
        Assert.Empty(_client.Commands);
    }

    [Theory]
    [InlineData("sku_taken", "code interne")]
    [InlineData("barcode_taken", "code-barres")]
    [InlineData("tracking_locked", "mouvements de stock")]
    [InlineData("invalid_label", "nom du produit")]
    [InlineData("permission_denied", "pas le droit")]
    public async Task Service_refusals_become_french_sentences_and_the_form_keeps_its_content(string code, string expected)
    {
        var vm = New();
        await vm.LoadAsync();
        vm.Label = "x";
        vm.Price = "10";
        _client.CommandResults.Enqueue(ClientResult<CommandInfo>.Failure(code));

        await vm.SaveCommand.ExecuteAsync();

        Assert.Contains(expected, vm.Message);
        Assert.Equal("x", vm.Label);
        Assert.False(vm.IsUnresolved);
    }

    [Fact]
    public async Task Receiving_sends_a_positive_quantity_and_shows_the_new_stock()
    {
        var vm = New("Manager", P("1", "Lait", onHand: 1000));
        await vm.LoadAsync();
        vm.SelectedProduct = vm.Products[0];
        vm.Quantity = "2,5";
        vm.Note = "bon 12";
        _client.CommandResults.Enqueue(ClientResult<CommandInfo>.Success(new CommandInfo { ResultRef = "3500" }));

        await vm.ReceiveCommand.ExecuteAsync();

        var sent = _client.Commands.Single();
        Assert.Equal("ReceiveStock", sent.Name);
        var payload = Payload<StockEntryPayload>(sent.Payload);
        Assert.Equal("1", payload.ItemId);
        Assert.Equal(2500, payload.QuantityScaled);
        Assert.Equal("bon 12", payload.Note);
        Assert.Contains("3,5", vm.Message);
        Assert.False(vm.MessageIsError);
    }

    [Fact]
    public async Task A_correction_may_be_negative_but_a_receipt_may_not()
    {
        var vm = New("Manager", P("1", "Lait"));
        await vm.LoadAsync();
        vm.SelectedProduct = vm.Products[0];
        vm.Quantity = "-2";
        vm.Note = "casse";

        await vm.ReceiveCommand.ExecuteAsync();
        Assert.Contains("quantité valide", vm.Message);
        Assert.Empty(_client.Commands);

        await vm.CorrectCommand.ExecuteAsync();
        var payload = Payload<StockEntryPayload>(_client.Commands.Single().Payload);
        Assert.Equal("AdjustStock", _client.Commands.Single().Name);
        Assert.Equal(-2000, payload.QuantityScaled);
        Assert.Equal("casse", payload.Note);
    }

    [Fact]
    public async Task The_stock_buttons_need_a_counted_product_and_a_quantity()
    {
        var vm = New("Manager", P("1", "Lait"), P("2", "Livraison", tracked: false));
        await vm.LoadAsync();
        Assert.False(vm.ReceiveCommand.CanExecute(null));

        vm.SelectedProduct = vm.Products[1]; // a service
        vm.Quantity = "1";
        Assert.False(vm.ReceiveCommand.CanExecute(null));

        vm.SelectedProduct = vm.Products[0];
        Assert.False(vm.ReceiveCommand.CanExecute(null), "quantity empty again after selecting");
        vm.Quantity = "1";
        Assert.True(vm.ReceiveCommand.CanExecute(null));
        Assert.True(vm.CorrectCommand.CanExecute(null));
    }

    [Fact]
    public async Task A_cashier_sees_the_list_but_every_edit_button_is_off_and_the_notice_is_shown()
    {
        var vm = New("Cashier", P("1", "Lait"));
        await vm.LoadAsync();
        vm.SelectedProduct = vm.Products[0];
        vm.Label = "changed";
        vm.Quantity = "1";

        Assert.False(vm.CanEdit);
        Assert.False(vm.IsFormEnabled);
        Assert.False(vm.SaveCommand.CanExecute(null));
        Assert.False(vm.ReceiveCommand.CanExecute(null));
        Assert.False(vm.CorrectCommand.CanExecute(null));
        Assert.Contains("consulter", vm.ReadOnlyNotice);
        Assert.Single(vm.Products);
    }

    [Fact]
    public async Task E121_E122_a_lost_answer_locks_the_forms_and_verify_resends_the_same_command_id()
    {
        var vm = New("Manager", P("1", "Lait"));
        await vm.LoadAsync();
        vm.SelectedProduct = vm.Products[0];
        vm.Quantity = "5";
        _client.CommandResults.Enqueue(ClientResult<CommandInfo>.Failure(ClientErrors.OutcomeUnknown));

        await vm.ReceiveCommand.ExecuteAsync();

        Assert.True(vm.IsUnresolved);
        Assert.False(vm.IsFormEnabled);
        Assert.Equal("Vérifier", vm.SaveButtonText);
        Assert.Contains("résultat est inconnu", vm.Message);

        await vm.SaveCommand.ExecuteAsync(); // "Vérifier" re-sends the stock entry, not a product save

        Assert.Equal(2, _client.Commands.Count);
        Assert.Equal(_client.Commands[0].Id, _client.Commands[1].Id);
        Assert.Equal("ReceiveStock", _client.Commands[1].Name);
        Assert.Equal(_client.Commands[0].Payload, _client.Commands[1].Payload);
        Assert.False(vm.IsUnresolved);
        Assert.Equal("Enregistrer", vm.SaveButtonText);
    }

    [Fact]
    public async Task A_double_click_on_save_sends_one_command()
    {
        var vm = New();
        await vm.LoadAsync();
        vm.Label = "x";
        vm.Price = "10";
        _client.HoldCommand = new TaskCompletionSource<bool>();

        var first = vm.SaveCommand.ExecuteAsync();
        Assert.False(vm.SaveCommand.CanExecute(null));
        await vm.SaveCommand.ExecuteAsync(); // the second click while the first runs does nothing
        _client.HoldCommand.SetResult(true);
        await first;

        Assert.Single(_client.Commands);
    }

    [Fact]
    public async Task The_selection_survives_a_reload_with_fresh_stock()
    {
        var vm = New("Manager", P("1", "Lait", onHand: 1000));
        await vm.LoadAsync();
        vm.SelectedProduct = vm.Products[0];
        _client.ProductsResult = ClientResult<ProductsInfo>.Success(new ProductsInfo { Products = { P("1", "Lait", onHand: 9000) } });

        await vm.LoadAsync();

        Assert.Equal("1", vm.SelectedProduct.Id);
        Assert.Equal("9", vm.SelectedProduct.StockText);
    }

    [Fact]
    public async Task A_failed_load_shows_the_reason()
    {
        var vm = New();
        _client.ProductsResult = ClientResult<ProductsInfo>.Failure(ClientErrors.ServiceUnreachable);
        await vm.LoadAsync();
        Assert.Contains("Rien n'a été modifié", vm.Message);
    }
}
