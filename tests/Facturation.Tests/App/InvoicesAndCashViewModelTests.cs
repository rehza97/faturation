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

public class InvoicesViewModelTests
{
    private readonly FakeServiceClient _client = new();

    private static InvoiceSummary Inv(string id, string number, long total, long paid, string buyer = null) =>
        new() { Id = id, Number = number, Date = "2026-12-23", TotalMinor = total, PaidMinor = paid, BuyerName = buyer };

    private InvoicesViewModel New(params InvoiceSummary[] invoices)
    {
        _client.InvoicesResult = ClientResult<InvoicesInfo>.Success(new InvoicesInfo { Invoices = invoices.ToList(), Total = invoices.Length });
        return new InvoicesViewModel(_client, TimeSpan.Zero);
    }

    [Fact]
    public async Task The_list_shows_number_buyer_total_and_whether_it_is_paid()
    {
        var vm = New(Inv("1", "2026-000003", 10_000, 10_000), Inv("2", "2026-000002", 10_000, 4_000, "Karim"), Inv("3", "2026-000001", 10_000, 0, "Amine"));
        await vm.LoadAsync();

        Assert.Equal(3, vm.Invoices.Count);
        Assert.Equal("Client anonyme (la vente doit être payée en totalité)", vm.Invoices[0].Buyer);
        Assert.Equal("Payée", vm.Invoices[0].StatusText);
        Assert.Equal("Partielle", vm.Invoices[1].StatusText);
        Assert.Contains("60,00", vm.Invoices[1].OwedText);
        Assert.Equal("Non payée", vm.Invoices[2].StatusText);
        Assert.Contains("100,00", vm.Invoices[2].TotalText);
        Assert.Equal("1 à 3 sur 3", vm.PageText);
    }

    [Fact]
    public async Task An_empty_shop_says_there_are_no_invoices()
    {
        var vm = New();
        await vm.LoadAsync();
        Assert.Equal("Aucune facture pour le moment.", vm.PageText);
    }

    [Fact]
    public async Task Typing_searches_in_the_service_from_the_first_page()
    {
        var vm = New(Inv("1", "2026-000001", 100, 100));
        await vm.LoadAsync();
        _client.InvoiceQueries.Clear();

        vm.Search = "karim";
        await vm.PendingSearch;

        var query = Assert.Single(_client.InvoiceQueries);
        Assert.Equal("karim", query.Search);
        Assert.Equal(0, query.Offset);
        Assert.Equal(100, query.Limit);
    }

    [Fact]
    public async Task Choosing_an_invoice_shows_its_lines_and_totals()
    {
        var vm = New(Inv("1", "2026-000001", 25_000, 5_000, "Karim"));
        _client.InvoiceHandler = id => ClientResult<InvoiceDetail>.Success(new InvoiceDetail
        {
            Invoice = Inv(id, "2026-000001", 25_000, 5_000, "Karim"),
            TaxMinor = 3_992,
            Lines = { new InvoiceLineInfo { Label = "Fromage", QuantityScaled = 2_500, UnitPriceMinor = 10_000, TaxRateScaled = 1900, TotalMinor = 25_000 } },
        });
        await vm.LoadAsync();

        vm.SelectedInvoice = vm.Invoices[0];
        await Task.Yield();

        Assert.Equal(new[] { "1" }, _client.InvoiceReads.ToArray());
        var line = Assert.Single(vm.Lines);
        Assert.Equal("Fromage", line.Label);
        Assert.Equal("2,5", line.QuantityText);
        Assert.Equal("19 %", line.TaxText);
        Assert.Contains("2026-000001", vm.DetailTitle);
        Assert.Contains("Karim", vm.DetailTitle);
        Assert.Contains("250,00", vm.DetailTotals);
        Assert.Contains("39,92", vm.DetailTotals);
        Assert.Contains("50,00", vm.DetailTotals);
    }

    [Fact]
    public async Task The_list_control_reporting_nothing_selected_on_a_page_change_is_ignored()
    {
        var vm = New(Inv("1", "2026-000001", 100, 100));
        await vm.LoadAsync();
        vm.SelectedInvoice = vm.Invoices[0];

        vm.SelectedInvoice = null;

        Assert.NotNull(vm.SelectedInvoice);
    }

    [Fact]
    public async Task Paging_asks_for_the_next_page_and_a_failure_is_shown_in_french()
    {
        _client.InvoicesResult = ClientResult<InvoicesInfo>.Success(new InvoicesInfo { Invoices = { Inv("1", "2026-000001", 100, 100) }, Total = 250 });
        var vm = new InvoicesViewModel(_client, TimeSpan.Zero);
        await vm.LoadAsync();
        Assert.True(vm.NextPageCommand.CanExecute(null));
        Assert.False(vm.PreviousPageCommand.CanExecute(null));

        await vm.NextPageCommand.ExecuteAsync(null);
        Assert.Equal(100, _client.InvoiceQueries.Last().Offset);

        _client.InvoicesResult = ClientResult<InvoicesInfo>.Failure("session_expired");
        await vm.LoadAsync();
        Assert.Contains("session", vm.Message);
    }
}

public class CashSessionViewModelTests
{
    private readonly FakeServiceClient _client = new();

    [Fact]
    public async Task A_closed_drawer_shows_the_form_to_a_manager_only()
    {
        var manager = new CashSessionViewModel(_client, "Manager");
        await manager.LoadAsync();
        var cashier = new CashSessionViewModel(_client, "Cashier");
        await cashier.LoadAsync();

        Assert.Equal("Caisse fermée", manager.Status);
        Assert.True(manager.ShowForm);
        Assert.False(cashier.ShowForm);
        Assert.Contains("gérant", cashier.ReadOnlyNotice);
        Assert.False(cashier.OpenCommand.CanExecute(null));
    }

    [Fact]
    public async Task An_open_drawer_shows_when_it_opened_the_float_and_the_cash_received_and_hides_the_form()
    {
        _client.CashSessionResult = ClientResult<CashSessionInfo>.Success(new CashSessionInfo
        {
            IsOpen = true, OpenedAt = new DateTimeOffset(2026, 12, 23, 8, 30, 0, TimeSpan.Zero).ToString("o"), OpeningFloatMinor = 500_000, CashReceivedMinor = 120_000,
        });
        var vm = new CashSessionViewModel(_client, "Owner");

        await vm.LoadAsync();

        Assert.Equal("Caisse ouverte", vm.Status);
        Assert.Contains("5", vm.Details);
        Assert.Contains("200,00", vm.Details);
        Assert.False(vm.ShowForm);
    }

    [Fact]
    public async Task Opening_sends_the_float_in_centimes_and_then_reloads_the_state()
    {
        var vm = new CashSessionViewModel(_client, "Manager");
        await vm.LoadAsync();
        vm.Float = "5 000,50";
        _client.CashSessionResult = ClientResult<CashSessionInfo>.Success(new CashSessionInfo { IsOpen = true, OpenedAt = DateTimeOffset.UtcNow.ToString("o"), OpeningFloatMinor = 500_050 });

        await vm.OpenCommand.ExecuteAsync(null);

        var command = Assert.Single(_client.Commands);
        Assert.Equal("OpenCashSession", command.Name);
        Assert.Equal(500_050, WireJson.Read<OpenCashSessionPayload>(command.Payload).FloatMinor);
        Assert.Equal("Caisse ouverte", vm.Status);
        Assert.Equal("Caisse ouverte.", vm.Message);
        Assert.False(vm.MessageIsError);
    }

    [Fact]
    public async Task A_bad_float_is_explained_without_sending_anything()
    {
        var vm = new CashSessionViewModel(_client, "Manager");
        await vm.LoadAsync();
        vm.Float = "abc";

        await vm.OpenCommand.ExecuteAsync(null);

        Assert.Empty(_client.Commands);
        Assert.True(vm.MessageIsError);
        Assert.Contains("fond de caisse", vm.Message);
    }

    [Fact]
    public async Task A_lost_answer_locks_the_form_and_Verifier_sends_the_same_command_again()
    {
        var vm = new CashSessionViewModel(_client, "Manager");
        await vm.LoadAsync();
        _client.CommandResults.Enqueue(ClientResult<CommandInfo>.Failure(ClientErrors.OutcomeUnknown));

        await vm.OpenCommand.ExecuteAsync(null);
        Assert.True(vm.IsUnresolved);
        Assert.Equal("Vérifier", vm.OpenButtonText);

        await vm.OpenCommand.ExecuteAsync(null);

        Assert.Equal(2, _client.Commands.Count);
        Assert.Equal(_client.Commands[0].Id, _client.Commands[1].Id);
        Assert.False(vm.IsUnresolved);
    }

    [Fact]
    public async Task A_refusal_is_shown_in_french()
    {
        var vm = new CashSessionViewModel(_client, "Manager");
        await vm.LoadAsync();
        _client.CommandResults.Enqueue(ClientResult<CommandInfo>.Failure("session_already_open"));

        await vm.OpenCommand.ExecuteAsync(null);

        Assert.Equal("Une caisse est déjà ouverte.", vm.Message);
        Assert.True(vm.MessageIsError);
    }
}
