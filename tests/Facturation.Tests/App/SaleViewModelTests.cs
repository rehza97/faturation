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

public class SaleViewModelTests
{
    private readonly FakeServiceClient _client = new();

    private static ProductSummary P(string id, string label, long price = 10_000, bool tracked = true, long onHand = 100_000) =>
        new() { Id = id, Label = label, Sku = "S-" + id, PriceMinor = price, TaxRateScaled = 1900, StockTracked = tracked, Active = true, OnHandScaled = onHand };

    private async Task<SaleViewModel> NewAsync(params ProductSummary[] products)
    {
        _client.ProductsHandler = query => ClientResult<ProductsInfo>.Success(new ProductsInfo
        {
            Products = products.Where(p => string.IsNullOrEmpty(query.Search) || p.Label.Contains(query.Search) || p.Sku == query.Search).ToList(),
        });
        var vm = new SaleViewModel(_client, TimeSpan.Zero);
        await vm.LoadAsync();
        return vm;
    }

    private static async Task AddAsync(SaleViewModel vm, int resultIndex)
    {
        vm.SelectedResult = vm.Results[resultIndex];
        vm.AddSelectedCommand.Execute(null);
        await vm.PendingPricing;
    }

    private static IssueInvoicePayload Sent(FakeServiceClient client) => WireJson.Read<IssueInvoicePayload>(client.Commands.Last().Payload);

    [Fact]
    public async Task Adding_a_product_puts_it_in_the_basket_and_the_total_comes_from_the_service()
    {
        var vm = await NewAsync(P("1", "Lait", 12_000));
        await AddAsync(vm, 0);

        var line = Assert.Single(vm.Basket);
        Assert.Equal("Lait", line.Label);
        Assert.Equal("1", line.QuantityText);
        Assert.Contains("120,00", line.TotalText);
        Assert.Contains("120,00", vm.TotalText);
        var asked = Assert.Single(_client.Previews);
        Assert.Equal(1_000, asked.Lines[0].QuantityScaled);
        Assert.Equal(12_000, asked.Lines[0].UnitPriceMinor);
    }

    [Fact]
    public async Task The_screen_shows_what_the_service_says_even_when_it_differs_from_a_naive_multiplication()
    {
        _client.PreviewHandler = basket => ClientResult<InvoicePreview>.Success(new InvoicePreview { TotalMinor = 12_345, LineTotalsMinor = { 12_345 } });
        var vm = await NewAsync(P("1", "Lait", 12_000));

        await AddAsync(vm, 0);

        Assert.Contains("123,45", vm.TotalText);
        Assert.Contains("123,45", vm.Basket[0].TotalText);
    }

    [Fact]
    public async Task Adding_the_same_product_again_adds_one_to_its_quantity()
    {
        var vm = await NewAsync(P("1", "Lait"));
        await AddAsync(vm, 0);
        await AddAsync(vm, 0);

        Assert.Equal("2", Assert.Single(vm.Basket).QuantityText);
    }

    [Fact]
    public async Task Editing_the_quantity_asks_the_service_again_and_a_bad_quantity_blocks_the_sale()
    {
        var vm = await NewAsync(P("1", "Lait", 10_000));
        await AddAsync(vm, 0);
        vm.PaymentAmount = "100";
        vm.AddPaymentCommand.Execute(null);

        vm.Basket[0].QuantityText = "2,5";
        await vm.PendingPricing;
        Assert.Equal(2_500, _client.Previews.Last().Lines[0].QuantityScaled);
        Assert.Contains("250,00", vm.TotalText);

        vm.Basket[0].QuantityText = "abc";
        await vm.PendingPricing;
        Assert.False(vm.Basket[0].IsQuantityValid);
        Assert.False(vm.IssueCommand.CanExecute(null));
        vm.Basket[0].QuantityText = "0";
        Assert.False(vm.Basket[0].IsQuantityValid);
    }

    [Fact]
    public async Task A_sale_that_takes_more_than_the_stock_shows_a_warning_but_is_allowed()
    {
        var vm = await NewAsync(P("1", "Lait", onHand: 2_000));
        await AddAsync(vm, 0);
        Assert.Equal(string.Empty, vm.Basket[0].StockWarning);

        vm.Basket[0].QuantityText = "3";
        await vm.PendingPricing;

        Assert.Equal("Stock insuffisant (la vente reste possible)", vm.Basket[0].StockWarning);
        vm.PaymentAmount = "300";
        vm.AddPaymentCommand.Execute(null);
        Assert.True(vm.IssueCommand.CanExecute(null));
    }

    [Fact]
    public async Task A_service_product_never_warns_about_stock()
    {
        var vm = await NewAsync(P("1", "Livraison", tracked: false, onHand: 0));
        await AddAsync(vm, 0);
        Assert.Equal(string.Empty, vm.Basket[0].StockWarning);
    }

    [Fact]
    public async Task Pressing_Enter_adds_the_product_when_the_search_finds_exactly_one_like_a_scanned_barcode()
    {
        var vm = await NewAsync(P("1", "Lait"), P("2", "Pain"));

        vm.ProductSearch = "S-2";
        await vm.PendingProductSearch;
        await ((AsyncRelayCommand)vm.EnterCommand).ExecuteAsync(null);

        Assert.Equal("Pain", Assert.Single(vm.Basket).Label);
        Assert.Equal(string.Empty, vm.ProductSearch);
    }

    [Fact]
    public async Task Pressing_Enter_adds_nothing_when_the_search_finds_several_or_none()
    {
        var vm = await NewAsync(P("1", "Lait"), P("2", "Lait ribot"));

        vm.ProductSearch = "Lait";
        await vm.PendingProductSearch;
        await ((AsyncRelayCommand)vm.EnterCommand).ExecuteAsync(null);
        vm.ProductSearch = "zzz";
        await vm.PendingProductSearch;
        await ((AsyncRelayCommand)vm.EnterCommand).ExecuteAsync(null);

        Assert.Empty(vm.Basket);
    }

    [Fact]
    public async Task Removing_a_line_prices_the_rest_again()
    {
        var vm = await NewAsync(P("1", "Lait", 10_000), P("2", "Pain", 5_000));
        await AddAsync(vm, 0);
        await AddAsync(vm, 1);
        Assert.Contains("150,00", vm.TotalText);

        vm.RemoveLineCommand.Execute(vm.Basket[0]);
        await vm.PendingPricing;

        Assert.Contains("50,00", vm.TotalText);
        Assert.Single(vm.Basket);
    }

    [Fact]
    public async Task Payments_add_up_and_the_remaining_amount_is_shown()
    {
        var vm = await NewAsync(P("1", "Lait", 10_000));
        await AddAsync(vm, 0);

        vm.PaymentAmount = "40";
        vm.AddPaymentCommand.Execute(null);

        Assert.Contains("40,00", vm.PaidText);
        Assert.Contains("60,00", vm.RemainingText);
        vm.PayRemainingCommand.Execute(null);
        Assert.Equal("60,00", vm.PaymentAmount);
        vm.SelectedMethod = vm.Methods.Single(m => m.Code == "Card");
        vm.AddPaymentCommand.Execute(null);
        Assert.Contains("0,00", vm.RemainingText);
        Assert.Equal(new[] { "Cash", "Card" }, vm.Payments.Select(p => p.Method).ToArray());

        vm.RemovePaymentCommand.Execute(vm.Payments[1]);
        Assert.Contains("60,00", vm.RemainingText);
    }

    [Fact]
    public async Task Cash_handed_over_above_the_amount_due_records_only_the_amount_due_and_shows_the_change()
    {
        var vm = await NewAsync(P("1", "Lait", 10_000));
        await AddAsync(vm, 0);

        vm.PaymentAmount = "150";
        vm.AddPaymentCommand.Execute(null);

        Assert.Equal(10_000, vm.Payments.Single().AmountMinor);
        Assert.Contains("50,00", vm.ChangeDueText);
        Assert.Contains("Monnaie", vm.ChangeDueText);
    }

    [Fact]
    public async Task A_card_payment_above_the_amount_due_is_kept_as_typed_so_the_service_refuses_it()
    {
        var vm = await NewAsync(P("1", "Lait", 10_000));
        await AddAsync(vm, 0);
        vm.SelectedMethod = vm.Methods.Single(m => m.Code == "Card");

        vm.PaymentAmount = "150";
        vm.AddPaymentCommand.Execute(null);

        Assert.Equal(15_000, vm.Payments.Single().AmountMinor);
        Assert.Equal(string.Empty, vm.ChangeDueText);
        Assert.False(vm.IssueCommand.CanExecute(null));
    }

    [Fact]
    public async Task An_anonymous_sale_cannot_be_issued_until_it_is_paid_in_full_but_a_named_customer_may_owe()
    {
        var vm = await NewAsync(P("1", "Lait", 10_000));
        _client.CustomersResult = ClientResult<CustomersInfo>.Success(new CustomersInfo { Customers = { new CustomerSummary { Id = "c1", Code = "C-0001", Name = "Karim", Active = true } } });
        await AddAsync(vm, 0);
        Assert.False(vm.IssueCommand.CanExecute(null));

        vm.CustomerSearch = "Kar";
        await vm.PendingCustomerSearch;
        vm.SelectedCustomerResult = vm.CustomerResults[0];

        Assert.True(vm.IssueCommand.CanExecute(null));
        Assert.Contains("Karim", vm.CustomerInfo);
        vm.AnonymousCommand.Execute(null);
        Assert.False(vm.IssueCommand.CanExecute(null));
    }

    [Fact]
    public async Task A_customer_who_already_owes_money_is_shown_with_what_they_owe()
    {
        var vm = await NewAsync(P("1", "Lait"));
        _client.CustomersResult = ClientResult<CustomersInfo>.Success(new CustomersInfo { Customers = { new CustomerSummary { Id = "c1", Code = "C-0001", Name = "Karim", Active = true } } });
        _client.BalanceResult = ClientResult<CustomerBalanceInfo>.Success(new CustomerBalanceInfo { BalanceMinor = 60_000 });
        vm.CustomerSearch = "K";
        await vm.PendingCustomerSearch;

        vm.SelectedCustomerResult = vm.CustomerResults[0];

        Assert.Contains("600,00", vm.CustomerInfo);
    }

    [Fact]
    public async Task Issuing_sends_one_command_with_every_line_payment_and_customer_then_empties_the_till_and_shows_the_number()
    {
        var vm = await NewAsync(P("1", "Lait", 10_000), P("2", "Pain", 5_000));
        _client.CustomersResult = ClientResult<CustomersInfo>.Success(new CustomersInfo { Customers = { new CustomerSummary { Id = "c1", Code = "C-0001", Name = "Karim", Active = true } } });
        _client.InvoiceHandler = id => ClientResult<InvoiceDetail>.Success(new InvoiceDetail { Invoice = new InvoiceSummary { Id = id, Number = "2026-000007", TotalMinor = 15_000 } });
        await AddAsync(vm, 0);
        await AddAsync(vm, 1);
        vm.CustomerSearch = "K";
        await vm.PendingCustomerSearch;
        vm.SelectedCustomerResult = vm.CustomerResults[0];
        vm.PaymentAmount = "100";
        vm.AddPaymentCommand.Execute(null);

        await vm.IssueCommand.ExecuteAsync(null);

        var command = Assert.Single(_client.Commands);
        Assert.Equal("IssueInvoice", command.Name);
        var sent = Sent(_client);
        Assert.Equal("c1", sent.CustomerId);
        Assert.Equal(new[] { "1", "2" }, sent.Lines.Select(l => l.ItemId).ToArray());
        Assert.Equal(new[] { 10_000L, 5_000L }, sent.Lines.Select(l => l.UnitPriceMinor).ToArray());
        var payment = Assert.Single(sent.Payments);
        Assert.Equal("Cash", payment.Method);
        Assert.Equal(10_000, payment.AmountMinor);
        Assert.Empty(vm.Basket);
        Assert.Empty(vm.Payments);
        Assert.Contains("2026-000007", vm.Message);
        Assert.False(vm.MessageIsError);
        Assert.Equal(command.Id, command.Id);
    }

    [Fact]
    public async Task A_refused_sale_keeps_the_basket_and_shows_the_reason_in_french()
    {
        var vm = await NewAsync(P("1", "Lait", 10_000));
        await AddAsync(vm, 0);
        vm.PaymentAmount = "100";
        vm.AddPaymentCommand.Execute(null);
        _client.CommandResults.Enqueue(ClientResult<CommandInfo>.Failure("no_open_session"));

        await vm.IssueCommand.ExecuteAsync(null);

        Assert.Single(vm.Basket);
        Assert.Single(vm.Payments);
        Assert.True(vm.MessageIsError);
        Assert.Contains("caisse", vm.Message.ToLowerInvariant());
        Assert.False(vm.IsUnresolved);
    }

    [Fact]
    public async Task A_price_that_changed_is_explained_in_french()
    {
        var vm = await NewAsync(P("1", "Lait", 10_000));
        await AddAsync(vm, 0);
        vm.PaymentAmount = "100";
        vm.AddPaymentCommand.Execute(null);
        _client.CommandResults.Enqueue(ClientResult<CommandInfo>.Failure("price_changed"));

        await vm.IssueCommand.ExecuteAsync(null);

        Assert.Contains("prix", vm.Message);
    }

    [Fact]
    public async Task A_lost_answer_locks_the_till_and_Verifier_sends_the_very_same_sale_with_the_same_id()
    {
        var vm = await NewAsync(P("1", "Lait", 10_000));
        await AddAsync(vm, 0);
        vm.PaymentAmount = "100";
        vm.AddPaymentCommand.Execute(null);
        _client.CommandResults.Enqueue(ClientResult<CommandInfo>.Failure(ClientErrors.OutcomeUnknown));

        await vm.IssueCommand.ExecuteAsync(null);

        Assert.True(vm.IsUnresolved);
        Assert.False(vm.IsFormEnabled);
        Assert.Equal("Vérifier", vm.IssueButtonText);
        Assert.False(vm.AddPaymentCommand.CanExecute(null));
        Assert.Contains("Vérifier", vm.Message);

        await vm.IssueCommand.ExecuteAsync(null);

        Assert.Equal(2, _client.Commands.Count);
        Assert.Equal(_client.Commands[0].Id, _client.Commands[1].Id);
        Assert.Equal(_client.Commands[0].Payload, _client.Commands[1].Payload);
        Assert.False(vm.IsUnresolved);
        Assert.Empty(vm.Basket);
    }

    [Fact]
    public async Task Pressing_Encaisser_twice_while_the_first_is_still_being_sent_sends_only_once()
    {
        var vm = await NewAsync(P("1", "Lait", 10_000));
        await AddAsync(vm, 0);
        vm.PaymentAmount = "100";
        vm.AddPaymentCommand.Execute(null);
        _client.HoldCommand = new TaskCompletionSource<bool>();

        var first = vm.IssueCommand.ExecuteAsync(null);
        Assert.False(vm.IssueCommand.CanExecute(null));
        _client.HoldCommand.SetResult(true);
        await first;

        Assert.Single(_client.Commands);
    }

    [Fact]
    public async Task The_drawer_state_is_shown_in_words()
    {
        _client.CashSessionResult = ClientResult<CashSessionInfo>.Success(new CashSessionInfo { IsOpen = false });
        var closed = await NewAsync(P("1", "Lait"));
        Assert.Contains("fermée", closed.DrawerText);

        _client.CashSessionResult = ClientResult<CashSessionInfo>.Success(new CashSessionInfo { IsOpen = true });
        var open = await NewAsync(P("1", "Lait"));
        Assert.Contains("ouverte", open.DrawerText);
    }

    [Fact]
    public async Task A_failed_price_check_blocks_the_sale_and_says_why()
    {
        _client.PreviewHandler = basket => ClientResult<InvoicePreview>.Failure("total_overflow");
        var vm = await NewAsync(P("1", "Lait"));

        await AddAsync(vm, 0);

        Assert.Contains("limite", vm.Message);
        Assert.False(vm.IssueCommand.CanExecute(null));
    }
}
