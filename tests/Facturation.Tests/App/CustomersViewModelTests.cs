using System.Linq;
using System.Threading.Tasks;
using Facturation.App.Services.Client;
using Facturation.App.ViewModels;
using Facturation.Contracts.Rpc;
using Facturation.Platform.Ipc;
using Facturation.Tests.Support;
using Xunit;

namespace Facturation.Tests.App;

public class CustomersViewModelTests
{
    private readonly FakeServiceClient _client = new();

    private static CustomerSummary C(string id, string code, string name, string phone = null, string address = null, string notes = null, bool active = true) =>
        new() { Id = id, Code = code, Name = name, Phone = phone, Address = address, Notes = notes, Active = active };

    private CustomersViewModel New(string role = "Manager", params CustomerSummary[] customers)
    {
        _client.CustomersResult = ClientResult<CustomersInfo>.Success(new CustomersInfo { Customers = customers.ToList() });
        return new CustomersViewModel(_client, role);
    }

    private static T Payload<T>(string json) => WireJson.Read<T>(json);

    [Fact]
    public async Task The_list_shows_code_name_phone_and_a_switched_off_customer_stays_visible()
    {
        var vm = New("Manager", C("1", "C-0001", "Karim", "0550123456"), C("2", "C-0002", "Vieux client", active: false));
        await vm.LoadAsync();

        Assert.Equal(2, vm.Customers.Count);
        Assert.Equal("C-0001", vm.Customers[0].Code);
        Assert.Equal("0550123456", vm.Customers[0].Phone);
        Assert.Equal("Actif", vm.Customers[0].StatusText);
        Assert.Equal("Désactivé", vm.Customers[1].StatusText); // E12: still listed
    }

    [Fact]
    public async Task Search_matches_name_code_or_phone_ignoring_case()
    {
        var vm = New("Manager", C("1", "C-0001", "Karim Benali", "0550123456"), C("2", "VIP-9", "Zineb", "0661000000"));
        await vm.LoadAsync();

        vm.Search = "KARIM";
        Assert.Equal(new[] { "Karim Benali" }, vm.Customers.Select(c => c.Name).ToArray());
        vm.Search = "vip";
        Assert.Equal(new[] { "Zineb" }, vm.Customers.Select(c => c.Name).ToArray());
        vm.Search = "0661";
        Assert.Single(vm.Customers);
        vm.Search = "zzz";
        Assert.Empty(vm.Customers);
        vm.Search = " ";
        Assert.Equal(2, vm.Customers.Count);
    }

    [Fact]
    public async Task Selecting_fills_the_form_and_the_code_is_read_only_for_an_existing_customer()
    {
        var vm = New("Owner", C("1", "C-0001", "Karim", "0550123456", "Alger", "bon client", false));
        await vm.LoadAsync();
        vm.SelectedCustomer = vm.Customers[0];

        Assert.Equal("C-0001", vm.Code);
        Assert.Equal("Karim", vm.Name);
        Assert.Equal("0550123456", vm.Phone);
        Assert.Equal("Alger", vm.Address);
        Assert.Equal("bon client", vm.Notes);
        Assert.False(vm.Active);
        Assert.Equal("Fiche client", vm.FormTitle);
        Assert.True(vm.IsFormEditable);
        Assert.False(vm.IsCodeEditable);
        Assert.True(vm.IsActiveEditable);

        vm.NewCommand.Execute(null);
        Assert.Equal(string.Empty, vm.Name);
        Assert.Equal("Nouveau client", vm.FormTitle);
        Assert.True(vm.IsCodeEditable);
        Assert.False(vm.IsActiveEditable);
        Assert.True(vm.Active);
    }

    [Fact]
    public async Task Saving_a_new_customer_sends_trimmed_fields_with_blank_ones_as_null_then_selects_it()
    {
        var vm = New("Manager");
        await vm.LoadAsync();
        vm.Name = "  Karim ";
        vm.Code = "";
        vm.Phone = " 0550123456 ";
        vm.Address = "  ";
        vm.Notes = "bon payeur";
        _client.CommandResults.Enqueue(ClientResult<CommandInfo>.Success(new CommandInfo { ResultRef = "new-id" }));
        _client.CustomersResult = ClientResult<CustomersInfo>.Success(new CustomersInfo { Customers = { C("new-id", "C-0001", "Karim", "0550123456", notes: "bon payeur") } });

        await vm.SaveCommand.ExecuteAsync();

        var sent = _client.Commands.Single();
        Assert.Equal("CreateCustomer", sent.Name);
        var payload = Payload<CreateCustomerPayload>(sent.Payload);
        Assert.Equal("Karim", payload.Name);
        Assert.Null(payload.Code);
        Assert.Equal("0550123456", payload.Phone);
        Assert.Null(payload.Address);
        Assert.Equal("bon payeur", payload.Notes);
        Assert.Equal("new-id", vm.SelectedCustomer.Id);
        Assert.Contains("Karim", vm.Message);
        Assert.False(vm.MessageIsError);
    }

    [Fact]
    public async Task Saving_an_existing_customer_sends_an_update_with_its_id_and_the_active_flag()
    {
        var vm = New("Manager", C("7", "C-0007", "Karim"));
        await vm.LoadAsync();
        vm.SelectedCustomer = vm.Customers[0];
        vm.Name = "Karim B.";
        vm.Active = false;

        await vm.SaveCommand.ExecuteAsync();

        var sent = _client.Commands.Single();
        Assert.Equal("UpdateCustomer", sent.Name);
        var payload = Payload<UpdateCustomerPayload>(sent.Payload);
        Assert.Equal("7", payload.Id);
        Assert.Equal("Karim B.", payload.Name);
        Assert.False(payload.Active);
    }

    [Fact]
    public async Task A_cashier_can_add_a_customer_but_the_notes_are_not_sent_and_not_shown()
    {
        var vm = New("Cashier");
        await vm.LoadAsync();
        vm.Name = "Client du comptoir";
        vm.Notes = "should never be sent";

        Assert.False(vm.ShowNotes);
        Assert.True(vm.IsFormEditable);
        Assert.True(vm.SaveCommand.CanExecute(null));
        await vm.SaveCommand.ExecuteAsync();

        Assert.Null(Payload<CreateCustomerPayload>(_client.Commands.Single().Payload).Notes);
    }

    [Fact]
    public async Task A_cashier_selecting_an_existing_customer_sees_a_read_only_form_with_a_notice()
    {
        var vm = New("Cashier", C("1", "C-0001", "Karim", "0550123456"));
        await vm.LoadAsync();
        vm.SelectedCustomer = vm.Customers[0];
        vm.Name = "changed";

        Assert.Equal("Karim", vm.Customers[0].Name);
        Assert.False(vm.CanChangeExisting);
        Assert.False(vm.IsFormEditable);
        Assert.False(vm.SaveCommand.CanExecute(null));
        Assert.Contains("ajouter un nouveau client", vm.ReadOnlyNotice);

        vm.NewCommand.Execute(null);
        vm.Name = "Nouveau";
        Assert.True(vm.IsFormEditable);
        Assert.True(vm.SaveCommand.CanExecute(null));
    }

    [Theory]
    [InlineData("code_taken", "déjà utilisé")]
    [InlineData("invalid_name", "nom du client")]
    [InlineData("invalid_code", "code client")]
    [InlineData("invalid_phone", "téléphone valide")]
    [InlineData("customer_not_found", "n'existe pas")]
    [InlineData("permission_denied", "pas le droit")]
    public async Task Service_refusals_become_french_sentences_and_the_form_keeps_its_content(string code, string expected)
    {
        var vm = New("Manager");
        await vm.LoadAsync();
        vm.Name = "x";
        _client.CommandResults.Enqueue(ClientResult<CommandInfo>.Failure(code));

        await vm.SaveCommand.ExecuteAsync();

        Assert.Contains(expected, vm.Message);
        Assert.True(vm.MessageIsError);
        Assert.Equal("x", vm.Name);
        Assert.False(vm.IsUnresolved);
    }

    [Fact]
    public async Task The_save_button_needs_a_name()
    {
        var vm = New("Manager");
        await vm.LoadAsync();
        Assert.False(vm.SaveCommand.CanExecute(null));
        vm.Name = "  ";
        Assert.False(vm.SaveCommand.CanExecute(null));
        vm.Name = "a";
        Assert.True(vm.SaveCommand.CanExecute(null));
    }

    [Fact]
    public async Task E121_E122_a_lost_answer_locks_the_form_and_verify_resends_the_same_command_id()
    {
        var vm = New("Manager");
        await vm.LoadAsync();
        vm.Name = "Karim";
        _client.CommandResults.Enqueue(ClientResult<CommandInfo>.Failure(ClientErrors.OutcomeUnknown));

        await vm.SaveCommand.ExecuteAsync();

        Assert.True(vm.IsUnresolved);
        Assert.False(vm.IsFormEditable);
        Assert.Equal("Vérifier", vm.SaveButtonText);
        Assert.True(vm.SaveCommand.CanExecute(null));

        await vm.SaveCommand.ExecuteAsync();

        Assert.Equal(2, _client.Commands.Count);
        Assert.Equal(_client.Commands[0].Id, _client.Commands[1].Id);
        Assert.Equal(_client.Commands[0].Payload, _client.Commands[1].Payload);
        Assert.False(vm.IsUnresolved);
        Assert.Equal("Enregistrer", vm.SaveButtonText);
    }

    [Fact]
    public async Task A_double_click_on_save_sends_one_command()
    {
        var vm = New();
        await vm.LoadAsync();
        vm.Name = "x";
        _client.HoldCommand = new TaskCompletionSource<bool>();

        var first = vm.SaveCommand.ExecuteAsync();
        Assert.False(vm.SaveCommand.CanExecute(null));
        await vm.SaveCommand.ExecuteAsync();
        _client.HoldCommand.SetResult(true);
        await first;

        Assert.Single(_client.Commands);
    }

    [Fact]
    public async Task A_failed_load_shows_the_reason()
    {
        var vm = New();
        _client.CustomersResult = ClientResult<CustomersInfo>.Failure(ClientErrors.ServiceUnreachable);
        await vm.LoadAsync();
        Assert.Contains("Rien n'a été modifié", vm.Message);
    }
}
