using System;
using Facturation.Contracts.Rpc;
using Facturation.Core;
using Facturation.Core.Commands;
using Facturation.Platform.Ipc;
using Facturation.Service.Handlers;
using Facturation.Tests.Support;
using Xunit;

namespace Facturation.Tests.Service;

public class CustomerCommandTests
{
    private readonly SecurityHarness _h = new();

    private static string Create(string name = "Karim", string code = null, string phone = null, string address = null, string notes = null) =>
        WireJson.Write(new CreateCustomerPayload { Name = name, Code = code, Phone = phone, Address = address, Notes = notes });

    private static string Update(string id, string name = "Karim", string phone = null, string address = null, string notes = null, bool active = true) =>
        WireJson.Write(new UpdateCustomerPayload { Id = id, Name = name, Phone = phone, Address = address, Notes = notes, Active = active });

    private CommandOutcome Make(string payload, ActorContext actor = null) => _h.Run(actor ?? _h.Owner, CreateCustomerHandler.CommandName, payload);

    private CommandOutcome Change(string payload, ActorContext actor = null) => _h.Run(actor ?? _h.Owner, UpdateCustomerHandler.CommandName, payload);

    private string AddCustomer(string name = "Karim", string code = null)
    {
        var outcome = Make(Create(name, code));
        Assert.True(outcome.Succeeded, outcome.ErrorCode);
        return outcome.ResultRef;
    }

    private ActorContext Manager() => new(_h.AddUser("manon", Role.Manager, "manager-pass-1"), Role.Manager);

    private ActorContext Cashier() => new(_h.AddUser("amine", Role.Cashier, "4829"), Role.Cashier);

    [Fact]
    public void Creating_saves_every_field_and_returns_the_id()
    {
        var outcome = Make(Create("  Karim B. ", "VIP-1", "0550 12 34 56", "12 rue X", "paie le vendredi"));

        Assert.True(outcome.Succeeded);
        Assert.Equal(1, _h.Count("customer WHERE id='" + outcome.ResultRef + "' AND customer_code='VIP-1' AND display_name='Karim B.' AND phone='0550 12 34 56' AND address='12 rue X' AND notes='paie le vendredi' AND active=1"));
    }

    [Fact]
    public void Without_a_code_the_next_automatic_one_is_used_and_a_typed_code_moves_the_counter_on()
    {
        AddCustomer("a");
        AddCustomer("b");
        AddCustomer("c", "c-0007");
        AddCustomer("d");
        AddCustomer("e", "FREE-TEXT");
        AddCustomer("f");

        Assert.Equal(1, _h.Count("customer WHERE customer_code='C-0001' AND display_name='a'"));
        Assert.Equal(1, _h.Count("customer WHERE customer_code='C-0002' AND display_name='b'"));
        Assert.Equal(1, _h.Count("customer WHERE customer_code='C-0008' AND display_name='d'"));
        Assert.Equal(1, _h.Count("customer WHERE customer_code='C-0009' AND display_name='f'"));
    }

    [Fact]
    public void The_automatic_code_comes_from_a_counter_so_creating_does_not_read_every_customer()
    {
        AddCustomer("a", "C-0050");
        using (var connection = _h.Database.Open())
        {
            using var command = connection.CreateCommand();
            command.CommandText = "UPDATE customer SET customer_code='ZZ' WHERE customer_code='C-0050'"; // the counter, not the table, decides the next number
            command.ExecuteNonQuery();
        }

        AddCustomer("b");

        Assert.Equal(1, _h.Count("customer WHERE customer_code='C-0051' AND display_name='b'"));
        Assert.Equal(52, Convert.ToInt32(_h.Scalar("SELECT next_number FROM number_series WHERE kind='customer'")));
    }

    [Fact]
    public void A_refused_create_does_not_use_up_a_number()
    {
        AddCustomer("a");
        Assert.Equal("invalid_phone", Make(Create("b", null, "x")).ErrorCode);
        AddCustomer("c");

        Assert.Equal(1, _h.Count("customer WHERE customer_code='C-0002' AND display_name='c'"));
    }

    [Fact]
    public void A_blank_code_phone_address_or_notes_means_not_given()
    {
        var id = Make(Create("x", "  ", " ", "", "  ")).ResultRef;
        Assert.Equal(1, _h.Count("customer WHERE id='" + id + "' AND customer_code='C-0001' AND phone IS NULL AND address IS NULL AND notes IS NULL"));
    }

    [Fact]
    public void A_code_already_used_is_refused_in_any_letter_case()
    {
        AddCustomer("a", "ABC");
        Assert.Equal(CreateCustomerHandler.CodeTaken, Make(Create("b", "abc")).ErrorCode);
        Assert.Equal(1, _h.Count("customer"));
    }

    [Theory]
    [InlineData("", null, null, "invalid_name")]
    [InlineData("ok", "bad code", null, "invalid_code")]
    [InlineData("ok", null, "12", "invalid_phone")]
    public void Invalid_fields_are_refused_with_the_rule_code_and_nothing_is_saved(string name, string code, string phone, string expected)
    {
        Assert.Equal(expected, Make(Create(name, code, phone)).ErrorCode);
        Assert.Equal(0, _h.Count("customer"));
    }

    [Fact]
    public void Update_changes_the_details_and_can_switch_off_and_on_but_never_the_code()
    {
        var id = AddCustomer("Karim");
        Assert.True(Change(Update(id, "Karim Benali", "0550123456", "Alger", "bon client", active: false)).Succeeded);
        Assert.Equal(1, _h.Count("customer WHERE id='" + id + "' AND display_name='Karim Benali' AND phone='0550123456' AND address='Alger' AND notes='bon client' AND active=0 AND customer_code='C-0001'"));

        Assert.True(Change(Update(id, "Karim Benali", active: true)).Succeeded);
        Assert.Equal(1, _h.Count("customer WHERE id='" + id + "' AND active=1 AND phone IS NULL"));
        Assert.Equal(1, _h.Count("customer"));
    }

    [Fact]
    public void Updating_an_unknown_customer_or_a_bad_field_is_refused()
    {
        var id = AddCustomer();
        Assert.Equal(UpdateCustomerHandler.CustomerNotFound, Change(Update(Guid.NewGuid().ToString())).ErrorCode);
        Assert.Equal(UpdateCustomerHandler.CustomerNotFound, Change(Update("not-a-guid")).ErrorCode);
        Assert.Equal("invalid_name", Change(Update(id, "")).ErrorCode);
        Assert.Equal("invalid_phone", Change(Update(id, "ok", "1")).ErrorCode);
        Assert.Equal(1, _h.Count("customer WHERE display_name='Karim'"));
    }

    [Fact]
    public void E122_the_same_command_id_twice_creates_one_customer_and_other_content_is_refused()
    {
        var commandId = Guid.NewGuid();
        var first = _h.Run(_h.Owner, CreateCustomerHandler.CommandName, Create("Karim"), id: commandId);
        var second = _h.Run(_h.Owner, CreateCustomerHandler.CommandName, Create("Karim"), id: commandId);

        Assert.True(first.Succeeded);
        Assert.True(second.IsReplay);
        Assert.Equal(first.ResultRef, second.ResultRef);
        Assert.Equal(1, _h.Count("customer"));
        Assert.Equal(CommandErrors.CommandIdReused, _h.Run(_h.Owner, CreateCustomerHandler.CommandName, Create("Autre"), id: commandId).ErrorCode);
    }

    [Fact]
    public void A_cashier_can_create_but_not_update_and_the_refusal_is_audited_while_a_manager_can_do_both()
    {
        var cashier = Cashier();
        var made = Make(Create("Client du comptoir"), cashier);
        Assert.True(made.Succeeded);

        Assert.Equal(CommandErrors.PermissionDenied, Change(Update(made.ResultRef, "Autre nom"), cashier).ErrorCode);
        Assert.Equal(1, _h.Count("audit_event WHERE outcome='rejected' AND actor_id='" + cashier.Id + "'"));
        Assert.Equal(1, _h.Count("customer WHERE display_name='Client du comptoir'"));

        var manager = Manager();
        Assert.True(Make(Create("par manager"), manager).Succeeded);
        Assert.True(Change(Update(made.ResultRef, "Nom corrigé"), manager).Succeeded);
        Assert.True(Change(Update(made.ResultRef, "Nom du patron"), _h.Owner).Succeeded);
    }

    [Fact]
    public void Broken_payloads_are_refused_without_an_error_report()
    {
        foreach (var name in new[] { CreateCustomerHandler.CommandName, UpdateCustomerHandler.CommandName })
        {
            foreach (var payload in new[] { "not json", "[]", "{}", "{\"name\":5}" })
            {
                Assert.Equal(CommandPayload.Invalid, _h.Run(_h.Owner, name, payload).ErrorCode);
            }
        }

        Assert.Equal(CommandPayload.Invalid, Change("{\"id\":\"x\",\"name\":\"a\",\"active\":\"yes\"}").ErrorCode);
        Assert.Empty(System.IO.Directory.Exists(_h.ReportFolder) ? System.IO.Directory.GetFiles(_h.ReportFolder) : new string[0]);
    }

    [Fact]
    public void The_audit_trail_names_the_commands_but_never_the_customer_data()
    {
        var id = AddCustomer("Nom Secret 777");
        Make(Create("Autre", null, "0661999888", "Rue Confidentielle", "note très privée"));
        Change(Update(id, "Nom Secret 777", "0770111222", "Adresse Privée", "autre note privée"));

        var stored = _h.AllStoredText();
        Assert.Contains("CreateCustomer", stored);
        Assert.Contains("UpdateCustomer", stored);
        foreach (var secret in new[] { "Nom Secret 777", "0661999888", "Rue Confidentielle", "note très privée", "0770111222", "Adresse Privée", "autre note privée" })
        {
            Assert.DoesNotContain(secret, stored);
        }
    }
}
