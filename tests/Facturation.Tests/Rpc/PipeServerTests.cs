using System;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading.Tasks;
using Facturation.Contracts.Rpc;
using Facturation.Core;
using Facturation.Platform.Ipc;
using Facturation.Service.Handlers;
using Facturation.Tests.Support;
using Xunit;

namespace Facturation.Tests.Rpc;

/// <summary>Everything here goes through a REAL named pipe to a real dispatcher, pipeline and encrypted database.</summary>
public class PipeServerTests : IDisposable
{
    private readonly RpcHarness _h = new();

    public void Dispose() => _h.Dispose();

    private static CommandBody NewUser(string name, string role, string secret, Guid? id = null) => new()
    {
        CommandId = (id ?? Guid.NewGuid()).ToString(),
        Name = CreateUserHandler.CommandName,
        Payload = "{\"username\":\"" + name + "\",\"role\":\"" + role + "\"}",
        Secret = secret,
    };

    [Fact]
    public void Hello_needs_no_sign_in_and_reports_versions_and_that_the_shop_is_set_up()
    {
        var response = _h.Raw(RpcOperations.Hello);

        Assert.True(response.Ok);
        var info = WireJson.Read<HelloInfo>(response.Body);
        Assert.Equal(RpcVersion.Current, info.RpcVersion);
        Assert.Equal(RpcVersion.MinimumClient, info.MinimumClientVersion);
        Assert.True(info.SchemaVersion >= 3);
        Assert.False(info.FirstRunNeeded);
    }

    [Fact]
    public void A_new_installation_does_nothing_before_it_is_activated()
    {
        using var fresh = new RpcHarness(setUp: false, activate: false);
        var firstRun = new FirstRunBody { ShopName = "Epicerie", OwnerUsername = "boss", OwnerPassword = "a-good-password" };
        Assert.True(WireJson.Read<HelloInfo>(fresh.Raw(RpcOperations.Hello).Body).ActivationNeeded);
        Assert.Equal(LicenceErrors.NotActivated, fresh.Raw(RpcOperations.FirstRun, firstRun).ErrorCode);
        Assert.Equal(LicenceErrors.NotActivated, fresh.Raw(RpcOperations.StartRestore, new StartRestoreBody { FileName = "x" }).ErrorCode);
        Assert.Null(WireJson.Read<LicenceInfo>(fresh.Raw(RpcOperations.GetLicence).Body).ServerAddress);

        var wrong = fresh.Raw(RpcOperations.ActivateLicence, new ActivateLicenceBody { Key = "wrong", ServerAddress = FakeCloud.Address });
        Assert.Equal(LicenceErrors.KeyInvalid, wrong.ErrorCode);
        Assert.True(WireJson.Read<HelloInfo>(fresh.Raw(RpcOperations.Hello).Body).ActivationNeeded);

        Assert.True(fresh.Raw(RpcOperations.ActivateLicence, new ActivateLicenceBody { Key = FakeCloud.Key, ServerAddress = FakeCloud.Address }).Ok);
        Assert.False(WireJson.Read<HelloInfo>(fresh.Raw(RpcOperations.Hello).Body).ActivationNeeded);
        Assert.True(fresh.Raw(RpcOperations.FirstRun, firstRun).Ok);

        // From here on the licence belongs to the owner.
        Assert.Equal(RpcErrors.SessionInvalid, fresh.Raw(RpcOperations.GetLicence).ErrorCode);
        Assert.Equal(RpcErrors.SessionInvalid, fresh.Raw(RpcOperations.ActivateLicence, new ActivateLicenceBody { Key = FakeCloud.Key }).ErrorCode);
    }

    [Fact]
    public void A_shop_that_exists_is_not_locked_when_it_has_no_licence() =>
        Assert.False(WireJson.Read<HelloInfo>(_h.Raw(RpcOperations.Hello).Body).ActivationNeeded);

    [Fact]
    public void E111_a_fresh_installation_asks_for_first_run_then_signs_in_and_works()
    {
        using var fresh = new RpcHarness(setUp: false);
        Assert.True(WireJson.Read<HelloInfo>(fresh.Raw(RpcOperations.Hello).Body).FirstRunNeeded);

        var setUp = fresh.Raw(RpcOperations.FirstRun, new FirstRunBody { ShopName = "Epicerie", OwnerUsername = "boss", OwnerPassword = "a-good-password" });
        Assert.True(setUp.Ok);
        Assert.False(WireJson.Read<HelloInfo>(fresh.Raw(RpcOperations.Hello).Body).FirstRunNeeded);

        var again = fresh.Raw(RpcOperations.FirstRun, new FirstRunBody { ShopName = "Autre", OwnerUsername = "x", OwnerPassword = "another-password" });
        Assert.False(again.Ok);
        Assert.Equal(RpcErrors.AlreadySetUp, again.ErrorCode);

        var signIn = fresh.Raw(RpcOperations.SignIn, new SignInBody { Username = "boss", Secret = "a-good-password" });
        var info = WireJson.Read<SignInInfo>(signIn.Body);
        Assert.Equal("Owner", info.Role);
        Assert.True(info.RecoveryCodePending);

        var create = fresh.Raw(RpcOperations.Command, NewUser("amine", "Cashier", "4829"), info.Token);
        Assert.True(create.Ok, create.ErrorCode);
    }

    [Fact]
    public void Sign_in_over_the_pipe_returns_a_session_and_a_wrong_secret_is_refused_with_a_code()
    {
        var wrong = _h.Raw(RpcOperations.SignIn, new SignInBody { Username = SecurityHarness.OwnerName, Secret = "nope" });
        Assert.False(wrong.Ok);
        Assert.Equal(RpcErrors.InvalidCredentials, wrong.ErrorCode);
        Assert.Null(wrong.Body);

        var ok = _h.Raw(RpcOperations.SignIn, new SignInBody { Username = SecurityHarness.OwnerName, Secret = SecurityHarness.OwnerPassword });
        var info = WireJson.Read<SignInInfo>(ok.Body);
        Assert.False(string.IsNullOrEmpty(info.Token));
        Assert.Equal(SecurityHarness.OwnerName, info.Username);
    }

    [Fact]
    public void Lockout_minutes_travel_to_the_screen()
    {
        for (var i = 0; i < 5; i++)
        {
            _h.Raw(RpcOperations.SignIn, new SignInBody { Username = SecurityHarness.OwnerName, Secret = "wrong" + i });
        }

        var locked = _h.Raw(RpcOperations.SignIn, new SignInBody { Username = SecurityHarness.OwnerName, Secret = SecurityHarness.OwnerPassword });
        Assert.Equal(RpcErrors.AccountLocked, locked.ErrorCode);
        Assert.True(locked.RetryAfterMinutes >= 1);
    }

    [Fact]
    public void A_command_works_end_to_end_and_the_same_id_again_is_a_replay_with_one_effect()
    {
        var token = _h.SignInToken(SecurityHarness.OwnerName, SecurityHarness.OwnerPassword);
        var id = Guid.NewGuid();

        var first = _h.Raw(RpcOperations.Command, NewUser("amine", "Cashier", "4829", id), token);
        var second = _h.Raw(RpcOperations.Command, NewUser("amine", "Cashier", "4829", id), token);

        Assert.True(first.Ok);
        Assert.False(WireJson.Read<CommandInfo>(first.Body).IsReplay);
        Assert.True(WireJson.Read<CommandInfo>(second.Body).IsReplay);
        Assert.Equal(WireJson.Read<CommandInfo>(first.Body).ResultRef, WireJson.Read<CommandInfo>(second.Body).ResultRef);
        Assert.Equal(1, _h.Service.Count("app_user WHERE username='amine'"));
    }

    [Fact]
    public void A_command_without_a_session_or_with_a_made_up_one_is_refused()
    {
        var none = _h.Raw(RpcOperations.Command, NewUser("a1", "Cashier", "4829"));
        var fake = _h.Raw(RpcOperations.Command, NewUser("a1", "Cashier", "4829"), "not-a-real-token");

        Assert.Equal(RpcErrors.SessionInvalid, none.ErrorCode);
        Assert.Equal(RpcErrors.SessionInvalid, fake.ErrorCode);
        Assert.Equal(0, _h.Service.Count("app_user WHERE username='a1'"));
    }

    [Fact]
    public void E03_a_cashier_asking_for_an_owner_command_is_refused_and_the_refusal_is_audited()
    {
        _h.Service.AddUser("amine", Role.Cashier, "4829");
        var token = _h.SignInToken("amine", "4829");

        var refused = _h.Raw(RpcOperations.Command, NewUser("sneaky", "Owner", "owner-pass-99"), token);

        Assert.Equal(RpcErrors.PermissionDenied, refused.ErrorCode);
        Assert.Equal(0, _h.Service.Count("app_user WHERE username='sneaky'"));
        Assert.Equal(1, _h.Service.Count("audit_event WHERE outcome='rejected' AND action='" + CreateUserHandler.CommandName + "'"));
    }

    [Fact]
    public void E03_a_cashier_asking_for_an_owner_only_operation_is_refused_and_audited()
    {
        _h.Service.AddUser("amine", Role.Cashier, "4829");
        var token = _h.SignInToken("amine", "4829");

        foreach (var operation in new[] { RpcOperations.ListUsers, RpcOperations.GetRecoveryCode, RpcOperations.ConfirmRecoverySaved })
        {
            var response = _h.Raw(operation, token: token);
            Assert.Equal(RpcErrors.PermissionDenied, response.ErrorCode);
        }

        Assert.Equal(3, _h.Service.Count("audit_event WHERE outcome='rejected' AND target_type='rpc'"));
        Assert.True(_h.Keys.HasPendingRecoveryCode, "a cashier must not be able to confirm the recovery code");
    }

    [Fact]
    public void The_message_has_no_role_field_so_a_screen_cannot_claim_one()
    {
        var names = typeof(RpcRequest).GetProperties().Select(p => p.Name).ToList();
        Assert.DoesNotContain(names, n => n.IndexOf("role", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("actor", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("user", StringComparison.OrdinalIgnoreCase) >= 0);

        // Even if a hostile screen adds the fields by hand, they are ignored: the cashier stays a cashier.
        _h.Service.AddUser("amine", Role.Cashier, "4829");
        var token = _h.SignInToken("amine", "4829");
        using var client = _h.Connect();
        var forged = "{\"RpcVersion\":1,\"Operation\":\"Command\",\"SessionToken\":\"" + token + "\",\"Role\":\"Owner\",\"ActorId\":\"" + _h.Service.OwnerId + "\","
                     + "\"Body\":" + System.Text.Json.JsonSerializer.Serialize(WireJson.Write(NewUser("sneaky", "Owner", "owner-pass-99"))) + "}";
        MessageFraming.Write(client, forged);
        var response = WireJson.Read<RpcResponse>(MessageFraming.Read(client));
        Assert.Equal(RpcErrors.PermissionDenied, response.ErrorCode);
    }

    [Fact]
    public void Owner_can_list_users_and_read_then_confirm_the_recovery_code()
    {
        _h.Service.AddUser("amine", Role.Cashier, "4829");
        var token = _h.SignInToken(SecurityHarness.OwnerName, SecurityHarness.OwnerPassword);

        var users = WireJson.Read<UsersInfo>(_h.Raw(RpcOperations.ListUsers, token: token).Body).Users;
        Assert.Equal(new[] { "amine", "boss", "controleur" }, users.Select(u => u.Username).ToArray());
        Assert.All(users, u => Assert.Equal(u.Role != "Inspector", u.Active));

        var code = WireJson.Read<RecoveryCodeInfo>(_h.Raw(RpcOperations.GetRecoveryCode, token: token).Body).Code;
        Assert.True(RecoveryCodeLooksValid(code));

        Assert.True(_h.Raw(RpcOperations.ConfirmRecoverySaved, token: token).Ok);
        Assert.False(_h.Keys.HasPendingRecoveryCode);
        Assert.Equal(RpcErrors.NoRecoveryCodePending, _h.Raw(RpcOperations.GetRecoveryCode, token: token).ErrorCode);
        Assert.Equal(2, _h.Service.Count("audit_event WHERE target_type='rpc' AND outcome='succeeded'"));
    }

    private static bool RecoveryCodeLooksValid(string code) => !string.IsNullOrWhiteSpace(code) && code.Length > 20;

    [Fact]
    public void Sign_out_ends_the_session()
    {
        var token = _h.SignInToken(SecurityHarness.OwnerName, SecurityHarness.OwnerPassword);
        Assert.True(_h.Raw(RpcOperations.SignOut, token: token).Ok);
        Assert.Equal(RpcErrors.SessionInvalid, _h.Raw(RpcOperations.ListUsers, token: token).ErrorCode);
    }

    [Fact]
    public void E63_E128_a_screen_that_is_too_old_or_too_new_is_refused_with_the_versions_to_show()
    {
        foreach (var version in new[] { 0, RpcVersion.MinimumClient - 1, RpcVersion.Current + 1, 999 })
        {
            var response = _h.Raw(RpcOperations.Hello, version: version);
            Assert.Equal(RpcErrors.ClientIncompatible, response.ErrorCode);
            Assert.Equal(RpcVersion.MinimumClient, WireJson.Read<HelloInfo>(response.Body).MinimumClientVersion);
        }

        Assert.Equal(RpcErrors.ClientIncompatible, _h.Raw(RpcOperations.Command, NewUser("a1", "Cashier", "4829"), "x", version: 0).ErrorCode);
    }

    [Fact]
    public void Unknown_operations_and_bad_bodies_are_refused_and_the_server_keeps_serving()
    {
        Assert.Equal(RpcErrors.UnknownOperation, _h.Raw("DropAllTables").ErrorCode);
        Assert.Equal(RpcErrors.UnknownOperation, _h.Raw("hello").ErrorCode);
        Assert.Equal(RpcErrors.BadRequest, _h.Raw(RpcOperations.SignIn).ErrorCode);
        Assert.Equal(RpcErrors.BadRequest, _h.Raw(RpcOperations.FirstRun).ErrorCode);

        var token = _h.SignInToken(SecurityHarness.OwnerName, SecurityHarness.OwnerPassword);
        Assert.Equal(RpcErrors.BadRequest, _h.Raw(RpcOperations.Command, new CommandBody { CommandId = "not-a-guid", Name = "CreateUser" }, token).ErrorCode);
        Assert.Equal(RpcErrors.BadRequest, _h.Raw(RpcOperations.Command, new CommandBody { CommandId = Guid.NewGuid().ToString(), Name = "" }, token).ErrorCode);

        using var client = _h.Connect();
        foreach (var garbage in new[] { "not json at all", "[]", "{\"Operation\":5}", "{}", "null" })
        {
            MessageFraming.Write(client, garbage);
            Assert.Equal(RpcErrors.BadRequest, WireJson.Read<RpcResponse>(MessageFraming.Read(client)).ErrorCode);
        }

        Assert.True(RpcHarness.Send(client, RpcOperations.Hello).Ok, "the same connection still works after garbage");
    }

    [Fact]
    public void An_oversized_or_cut_message_drops_that_connection_only()
    {
        using (var client = _h.Connect())
        {
            client.Write(BitConverter.GetBytes(MessageFraming.MaxMessageBytes + 1), 0, 4);
            client.Flush();
            Assert.Null(TryRead(client));
        }

        using (var client = _h.Connect())
        {
            var half = new byte[6];
            BitConverter.GetBytes(100).CopyTo(half, 0);
            client.Write(half, 0, half.Length);
            client.Flush();
        } // closes in the middle of a message

        Assert.True(_h.Raw(RpcOperations.Hello).Ok);
    }

    private static string TryRead(Stream stream)
    {
        try
        {
            return MessageFraming.Read(stream);
        }
        catch (IOException)
        {
            return null;
        }
    }

    [Fact]
    public void The_server_never_logs_pipe_trouble_during_normal_use()
    {
        for (var i = 0; i < 10; i++)
        {
            Assert.True(_h.Raw(RpcOperations.Hello).Ok);
        }

        Assert.DoesNotContain(_h.Log.Lines, l => l.StartsWith("WARN") || l.StartsWith("ERROR"));
    }

    [Fact]
    public async Task Twenty_screens_at_once_each_get_their_own_correct_answer()
    {
        var token = _h.SignInToken(SecurityHarness.OwnerName, SecurityHarness.OwnerPassword);

        var tasks = Enumerable.Range(0, 20).Select(i => Task.Run(() =>
        {
            var response = _h.Raw(RpcOperations.Command, NewUser("user" + i, "Cashier", "4829"), token);
            return response.Ok;
        })).ToArray();

        Assert.All(await Task.WhenAll(tasks), ok => Assert.True(ok));
        Assert.Equal(20, _h.Service.Count("app_user WHERE username LIKE 'user%'"));
    }

    [Fact]
    public void A_screen_that_disappears_mid_request_does_not_stop_the_server()
    {
        for (var i = 0; i < 5; i++)
        {
            using var client = _h.Connect();
            MessageFraming.Write(client, WireJson.Write(new RpcRequest { RpcVersion = 1, Operation = RpcOperations.Hello }));
        } // closed without reading the answer

        Assert.True(_h.Raw(RpcOperations.Hello).Ok);
    }

    [Fact]
    public void Stopping_the_server_closes_open_connections_and_the_pipe()
    {
        var client = _h.Connect();
        Assert.True(RpcHarness.Send(client, RpcOperations.Hello).Ok);

        _h.Server.Stop();

        Assert.Throws<IOException>(() => RpcHarness.Send(client, RpcOperations.Hello));
        client.Dispose();
        using var late = new NamedPipeClientStream(".", _h.PipeName, PipeDirection.InOut);
        Assert.Throws<TimeoutException>(() => late.Connect(300));
    }

    [Fact]
    public void E04_the_pipe_refuses_the_network_and_has_no_everyone_entry()
    {
        using var client = _h.Connect();
        var security = client.GetAccessControl();
        var rules = security.GetAccessRules(true, false, typeof(SecurityIdentifier)).Cast<PipeAccessRule>().ToList();

        var network = new SecurityIdentifier(WellKnownSidType.NetworkSid, null);
        var everyone = new SecurityIdentifier(WellKnownSidType.WorldSid, null);
        Assert.Contains(rules, r => r.IdentityReference.Equals(network) && r.AccessControlType == AccessControlType.Deny);
        Assert.DoesNotContain(rules, r => r.IdentityReference.Equals(everyone));
        Assert.Contains(rules, r => r.IdentityReference.Equals(new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null)) && r.AccessControlType == AccessControlType.Allow);
        Assert.Contains(rules, r => r.IdentityReference.Equals(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null)));
    }

    [Fact]
    public void Typed_secrets_never_end_up_in_the_audit_receipts_or_error_reports()
    {
        var token = _h.SignInToken(SecurityHarness.OwnerName, SecurityHarness.OwnerPassword);
        _h.Raw(RpcOperations.Command, NewUser("amine", "Cashier", "pin-secret-4829"), token);
        _h.Raw(RpcOperations.SignIn, new SignInBody { Username = "amine", Secret = "wrong-secret-xyz" });

        var stored = _h.Service.AllStoredText();
        Assert.DoesNotContain("pin-secret-4829", stored);
        Assert.DoesNotContain("wrong-secret-xyz", stored);
        Assert.DoesNotContain(SecurityHarness.OwnerPassword, stored);
    }

    [Fact]
    public void Error_codes_in_the_contract_match_the_codes_the_service_really_uses()
    {
        Assert.Equal(Facturation.Service.Security.SessionLookup.Invalid, RpcErrors.SessionInvalid);
        Assert.Equal(Facturation.Service.Security.SessionLookup.Expired, RpcErrors.SessionExpired);
        Assert.Equal(Facturation.Service.Security.SessionLookup.UserDisabled, RpcErrors.UserDisabled);
        Assert.Equal(Facturation.Core.Commands.CommandErrors.PermissionDenied, RpcErrors.PermissionDenied);
        Assert.Equal(Facturation.Core.Commands.CommandErrors.CommandIdReused, RpcErrors.CommandIdReused);
        Assert.Equal(Facturation.Core.Commands.CommandErrors.InternalError, RpcErrors.InternalError);
        Assert.Equal(Facturation.Service.Security.SignInResult.InvalidCredentials, RpcErrors.InvalidCredentials);
        Assert.Equal(Facturation.Service.Security.SignInResult.AccountLocked, RpcErrors.AccountLocked);
        Assert.Equal(Facturation.Service.Security.SignInResult.AccountDisabled, RpcErrors.AccountDisabled);
    }
}

/// <summary>Products and stock over the real pipe.</summary>
public class ProductsOverPipeTests : IDisposable
{
    private readonly RpcHarness _h = new();

    public void Dispose() => _h.Dispose();

    private static CommandBody Body(string name, object payload) => new() { CommandId = Guid.NewGuid().ToString(), Name = name, Payload = WireJson.Write(payload) };

    [Fact]
    public void Listing_products_needs_a_session()
    {
        Assert.Equal(RpcErrors.SessionInvalid, _h.Raw(RpcOperations.ListProducts).ErrorCode);
        Assert.Equal(RpcErrors.SessionInvalid, _h.Raw(RpcOperations.ListProducts, token: "fake").ErrorCode);
    }

    [Fact]
    public void A_manager_saves_receives_and_corrects_and_every_role_can_list_with_the_stock()
    {
        _h.Service.AddUser("manon", Role.Manager, "manager-pass-1");
        _h.Service.AddUser("amine", Role.Cashier, "4829");
        var manager = _h.SignInToken("manon", "manager-pass-1");

        var saved = _h.Raw(RpcOperations.Command, Body("SaveCatalogItem", new SaveCatalogItemPayload { Label = "Lait", Sku = "L1", PriceMinor = 12050, TaxRateScaled = 1900, StockTracked = true, Active = true }), manager);
        Assert.True(saved.Ok, saved.ErrorCode);
        var id = WireJson.Read<CommandInfo>(saved.Body).ResultRef;
        Assert.True(_h.Raw(RpcOperations.Command, Body("ReceiveStock", new StockEntryPayload { ItemId = id, QuantityScaled = 10_000, Note = "bon 1" }), manager).Ok);
        Assert.True(_h.Raw(RpcOperations.Command, Body("AdjustStock", new StockEntryPayload { ItemId = id, QuantityScaled = -2_500, Note = "casse" }), manager).Ok);

        foreach (var token in new[] { manager, _h.SignInToken("amine", "4829") })
        {
            var list = WireJson.Read<ProductsInfo>(_h.Raw(RpcOperations.ListProducts, token: token).Body).Products;
            var milk = Assert.Single(list);
            Assert.Equal(id, milk.Id);
            Assert.Equal("Lait", milk.Label);
            Assert.Equal(12050, milk.PriceMinor);
            Assert.Equal(1900, milk.TaxRateScaled);
            Assert.Equal(7_500, milk.OnHandScaled);
            Assert.True(milk.Active && milk.StockTracked);
        }
    }

    [Fact]
    public void E03_a_cashier_asking_to_change_the_catalogue_over_the_pipe_is_refused_and_audited()
    {
        _h.Service.AddUser("amine", Role.Cashier, "4829");
        var cashier = _h.SignInToken("amine", "4829");

        var refused = _h.Raw(RpcOperations.Command, Body("SaveCatalogItem", new SaveCatalogItemPayload { Label = "X", Active = true, StockTracked = true }), cashier);

        Assert.Equal(RpcErrors.PermissionDenied, refused.ErrorCode);
        Assert.Equal(0, _h.Service.Count("catalog_item"));
        Assert.Equal(1, _h.Service.Count("audit_event WHERE outcome='rejected' AND action='SaveCatalogItem'"));
    }
}

/// <summary>Customers over the real pipe.</summary>
public class CustomersOverPipeTests : IDisposable
{
    private readonly RpcHarness _h = new();

    public void Dispose() => _h.Dispose();

    private static CommandBody Body(string name, object payload) => new() { CommandId = Guid.NewGuid().ToString(), Name = name, Payload = WireJson.Write(payload) };

    [Fact]
    public void Listing_customers_needs_a_session()
    {
        Assert.Equal(RpcErrors.SessionInvalid, _h.Raw(RpcOperations.ListCustomers).ErrorCode);
        Assert.Equal(RpcErrors.SessionInvalid, _h.Raw(RpcOperations.ListCustomers, token: "fake").ErrorCode);
    }

    [Fact]
    public void A_cashier_creates_and_lists_but_never_receives_the_private_notes_on_the_wire_while_a_manager_does()
    {
        _h.Service.AddUser("manon", Role.Manager, "manager-pass-1");
        _h.Service.AddUser("amine", Role.Cashier, "4829");
        var cashier = _h.SignInToken("amine", "4829");
        var manager = _h.SignInToken("manon", "manager-pass-1");

        var created = _h.Raw(RpcOperations.Command, Body("CreateCustomer", new CreateCustomerPayload { Name = "Karim", Phone = "0550123456", Address = "Alger", Notes = "SECRET-NOTE-42" }), cashier);
        Assert.True(created.Ok, created.ErrorCode);
        var id = WireJson.Read<CommandInfo>(created.Body).ResultRef;

        var cashierAnswer = _h.Raw(RpcOperations.ListCustomers, token: cashier);
        Assert.DoesNotContain("SECRET-NOTE-42", cashierAnswer.Body);
        var cashierList = WireJson.Read<CustomersInfo>(cashierAnswer.Body).Customers;
        var seen = Assert.Single(cashierList);
        Assert.Equal(id, seen.Id);
        Assert.Equal("C-0001", seen.Code);
        Assert.Equal("Alger", seen.Address);
        Assert.Null(seen.Notes);

        var managerList = WireJson.Read<CustomersInfo>(_h.Raw(RpcOperations.ListCustomers, token: manager).Body).Customers;
        Assert.Equal("SECRET-NOTE-42", Assert.Single(managerList).Notes);
        var ownerList = WireJson.Read<CustomersInfo>(_h.Raw(RpcOperations.ListCustomers, token: _h.SignInToken("boss", "owner-password-1")).Body).Customers;
        Assert.Equal("SECRET-NOTE-42", Assert.Single(ownerList).Notes);
    }

    [Fact]
    public void E03_a_cashier_updating_a_customer_over_the_pipe_is_refused_and_audited()
    {
        _h.Service.AddUser("amine", Role.Cashier, "4829");
        var cashier = _h.SignInToken("amine", "4829");
        var id = WireJson.Read<CommandInfo>(_h.Raw(RpcOperations.Command, Body("CreateCustomer", new CreateCustomerPayload { Name = "Karim" }), cashier).Body).ResultRef;

        var refused = _h.Raw(RpcOperations.Command, Body("UpdateCustomer", new UpdateCustomerPayload { Id = id, Name = "Changé", Active = false }), cashier);

        Assert.Equal(RpcErrors.PermissionDenied, refused.ErrorCode);
        Assert.Equal(1, _h.Service.Count("customer WHERE display_name='Karim' AND active=1"));
        Assert.Equal(1, _h.Service.Count("audit_event WHERE outcome='rejected' AND action='UpdateCustomer'"));
    }
}

/// <summary>Paging and search of the lists over the real pipe (ADR 0016).</summary>
public class ListPagingOverPipeTests : IDisposable
{
    private readonly RpcHarness _h = new();

    public void Dispose() => _h.Dispose();

    private static CommandBody Body(string name, object payload) => new() { CommandId = Guid.NewGuid().ToString(), Name = name, Payload = WireJson.Write(payload) };

    private string Owner() => _h.SignInToken("boss", "owner-password-1");

    private string AddProduct(string token, string label, string barcode = null)
    {
        var made = _h.Raw(RpcOperations.Command, Body("SaveCatalogItem", new SaveCatalogItemPayload { Label = label, Barcode = barcode, PriceMinor = 1000, TaxRateScaled = 1900, StockTracked = true, Active = true }), token);
        Assert.True(made.Ok, made.ErrorCode);
        return WireJson.Read<CommandInfo>(made.Body).ResultRef;
    }

    [Fact]
    public void A_page_has_at_most_the_asked_rows_reports_the_total_and_never_more_than_the_maximum()
    {
        var token = Owner();
        for (var i = 0; i < 7; i++)
        {
            AddProduct(token, "Produit " + i);
        }

        var first = WireJson.Read<ProductsInfo>(_h.Raw(RpcOperations.ListProducts, new ListQuery { Limit = 3 }, token).Body);
        Assert.Equal(3, first.Products.Count);
        Assert.Equal(7, first.Total);
        Assert.Equal(0, first.Offset);

        var last = WireJson.Read<ProductsInfo>(_h.Raw(RpcOperations.ListProducts, new ListQuery { Limit = 3, Offset = 6 }, token).Body);
        Assert.Equal("Produit 6", Assert.Single(last.Products).Label);
        Assert.Equal(6, last.Offset);

        var huge = WireJson.Read<ProductsInfo>(_h.Raw(RpcOperations.ListProducts, new ListQuery { Limit = 1_000_000 }, token).Body);
        Assert.Equal(7, huge.Products.Count); // cut to the maximum (200), and there are only 7

        var none = WireJson.Read<ProductsInfo>(_h.Raw(RpcOperations.ListProducts, null, token).Body);
        Assert.Equal(7, none.Products.Count); // no body = first page with the default size
    }

    [Fact]
    public void The_service_searches_ignoring_case_and_accents_and_can_return_one_row_by_id()
    {
        var token = Owner();
        var cafe = AddProduct(token, "Café noir", "6130000000011");
        AddProduct(token, "Thé vert");

        foreach (var words in new[] { "CAFE", "café", "6130000", " noir " })
        {
            var found = WireJson.Read<ProductsInfo>(_h.Raw(RpcOperations.ListProducts, new ListQuery { Search = words }, token).Body);
            Assert.Equal(cafe, Assert.Single(found.Products).Id);
            Assert.Equal(1, found.Total);
        }

        var one = WireJson.Read<ProductsInfo>(_h.Raw(RpcOperations.ListProducts, new ListQuery { Id = cafe, Search = "ignored" }, token).Body);
        Assert.Equal("Café noir", Assert.Single(one.Products).Label);
        var missing = WireJson.Read<ProductsInfo>(_h.Raw(RpcOperations.ListProducts, new ListQuery { Id = Guid.NewGuid().ToString() }, token).Body);
        Assert.Empty(missing.Products);
        Assert.Empty(WireJson.Read<ProductsInfo>(_h.Raw(RpcOperations.ListProducts, new ListQuery { Id = "junk" }, token).Body).Products);
    }

    [Fact]
    public void Bad_page_requests_are_refused_not_crashed()
    {
        var token = Owner();
        Assert.Equal(RpcErrors.BadRequest, _h.Raw(RpcOperations.ListProducts, new ListQuery { Offset = -1 }, token).ErrorCode);
        Assert.Equal(RpcErrors.BadRequest, _h.Raw(RpcOperations.ListProducts, new ListQuery { Limit = -5 }, token).ErrorCode);
        Assert.Equal(RpcErrors.BadRequest, _h.Raw(RpcOperations.ListProducts, new ListQuery { Search = new string('x', 101) }, token).ErrorCode);
        Assert.Equal(RpcErrors.BadRequest, _h.Raw(RpcOperations.ListCustomers, new ListQuery { Offset = -1 }, token).ErrorCode);
        Assert.True(_h.Raw(RpcOperations.ListProducts, new ListQuery { Search = "%'; DROP TABLE catalog_item; --" }, token).Ok);
        Assert.True(_h.Raw(RpcOperations.ListProducts, null, token).Ok, "the table is still there");
    }

    [Fact]
    public void Customers_page_and_search_and_the_cashier_still_never_gets_notes()
    {
        _h.Service.AddUser("amine", Role.Cashier, "4829");
        var cashier = _h.SignInToken("amine", "4829");
        for (var i = 0; i < 5; i++)
        {
            var made = _h.Raw(RpcOperations.Command, Body("CreateCustomer", new CreateCustomerPayload { Name = "Hélène " + i, Notes = "SECRET-" + i, Phone = "0550" + (123450 + i) }), cashier);
            Assert.True(made.Ok, made.ErrorCode);
        }

        var page = _h.Raw(RpcOperations.ListCustomers, new ListQuery { Limit = 2, Offset = 2 }, cashier);
        var info = WireJson.Read<CustomersInfo>(page.Body);
        Assert.Equal(2, info.Customers.Count);
        Assert.Equal(5, info.Total);
        Assert.DoesNotContain("SECRET", page.Body);

        var search = WireJson.Read<CustomersInfo>(_h.Raw(RpcOperations.ListCustomers, new ListQuery { Search = "HELENE 3" }, cashier).Body);
        Assert.Equal("Hélène 3", Assert.Single(search.Customers).Name);
        var byPhone = WireJson.Read<CustomersInfo>(_h.Raw(RpcOperations.ListCustomers, new ListQuery { Search = "0550123454" }, cashier).Body);
        Assert.Single(byPhone.Customers);
    }
}


public class InvoiceReadsOverPipeTests : IDisposable
{
    private readonly RpcHarness _h = new();

    public void Dispose() => _h.Dispose();

    private static CommandBody Body(string name, object payload) => new() { CommandId = Guid.NewGuid().ToString(), Name = name, Payload = WireJson.Write(payload) };

    private string Owner() => _h.SignInToken("boss", "owner-password-1");

    private string Run(string token, string name, object payload)
    {
        var outcome = _h.Raw(RpcOperations.Command, Body(name, payload), token);
        Assert.True(outcome.Ok, outcome.ErrorCode);
        return WireJson.Read<CommandInfo>(outcome.Body).ResultRef;
    }

    private string Sell(string token, string customer, string item, long qty, long price, long paid, string method = "Card") =>
        Run(token, "IssueInvoice", new IssueInvoicePayload
        {
            CustomerId = customer,
            Lines = { new IssueInvoiceLine { ItemId = item, QuantityScaled = qty, UnitPriceMinor = price } },
            Payments = paid > 0 ? new System.Collections.Generic.List<IssueInvoicePayment> { new() { Method = method, AmountMinor = paid } } : new(),
        });

    [Fact]
    public void Invoices_are_listed_newest_first_with_paging_search_and_the_paid_amount()
    {
        var token = Owner();
        var item = Run(token, "SaveCatalogItem", new SaveCatalogItemPayload { Label = "Lait", PriceMinor = 1_000, TaxRateScaled = 0, StockTracked = false, Active = true });
        var karim = Run(token, "CreateCustomer", new CreateCustomerPayload { Name = "Hélène Benali" });
        for (var i = 0; i < 5; i++)
        {
            Sell(token, null, item, 1_000, 1_000, 1_000);
        }

        var credit = Sell(token, karim, item, 1_000, 1_000, 400);

        var page = WireJson.Read<InvoicesInfo>(_h.Raw(RpcOperations.ListInvoices, new ListQuery { Limit = 4 }, token).Body);
        Assert.Equal(6, page.Total);
        Assert.Equal(4, page.Invoices.Count);
        Assert.Equal("2026-000006", page.Invoices[0].Number);
        Assert.Equal(credit, page.Invoices[0].Id);
        Assert.Equal(400, page.Invoices[0].PaidMinor);
        Assert.Equal(1_000, page.Invoices[0].TotalMinor);
        Assert.Equal("2026-000003", page.Invoices[3].Number);

        var search = WireJson.Read<InvoicesInfo>(_h.Raw(RpcOperations.ListInvoices, new ListQuery { Search = "helene" }, token).Body);
        Assert.Equal("Hélène Benali", Assert.Single(search.Invoices).BuyerName);
        Assert.Equal(1, search.Total);
        var byNumber = WireJson.Read<InvoicesInfo>(_h.Raw(RpcOperations.ListInvoices, new ListQuery { Search = "000002" }, token).Body);
        Assert.Equal("2026-000002", Assert.Single(byNumber.Invoices).Number);
        var past = WireJson.Read<InvoicesInfo>(_h.Raw(RpcOperations.ListInvoices, new ListQuery { Offset = 50 }, token).Body);
        Assert.Empty(past.Invoices);
        Assert.Equal(6, past.Total);
    }

    [Fact]
    public void One_invoice_comes_back_with_its_lines_and_the_customer_balance_is_readable()
    {
        var token = Owner();
        var item = Run(token, "SaveCatalogItem", new SaveCatalogItemPayload { Label = "Lait", Sku = "L1", PriceMinor = 1_000, TaxRateScaled = 1900, StockTracked = false, Active = true });
        var karim = Run(token, "CreateCustomer", new CreateCustomerPayload { Name = "Karim" });
        var id = Sell(token, karim, item, 2_000, 1_000, 500);

        var detail = WireJson.Read<InvoiceDetail>(_h.Raw(RpcOperations.GetInvoice, new GetInvoiceQuery { Id = id }, token).Body);
        Assert.Equal("2026-000001", detail.Invoice.Number);
        Assert.Equal("Epicerie Test", detail.SellerName);
        var line = Assert.Single(detail.Lines);
        Assert.Equal("Lait", line.Label);
        Assert.Equal(2_000, line.QuantityScaled);
        Assert.Equal(2_000, detail.Invoice.TotalMinor);
        Assert.Equal(detail.Invoice.TotalMinor, detail.SubtotalMinor + detail.TaxMinor);

        Assert.Equal(1_500, WireJson.Read<CustomerBalanceInfo>(_h.Raw(RpcOperations.GetCustomerBalance, new GetCustomerBalanceQuery { Id = karim }, token).Body).BalanceMinor);
        Assert.Equal(RpcErrors.NotFound, _h.Raw(RpcOperations.GetInvoice, new GetInvoiceQuery { Id = Guid.NewGuid().ToString() }, token).ErrorCode);
        Assert.Equal(RpcErrors.BadRequest, _h.Raw(RpcOperations.GetInvoice, new GetInvoiceQuery { Id = "x" }, token).ErrorCode);
        Assert.Equal(RpcErrors.BadRequest, _h.Raw(RpcOperations.GetCustomerBalance, null, token).ErrorCode);
    }

    [Fact]
    public void The_drawer_session_shows_as_closed_then_open_with_the_cash_received()
    {
        var token = Owner();
        Assert.False(WireJson.Read<CashSessionInfo>(_h.Raw(RpcOperations.GetCashSession, null, token).Body).IsOpen);

        Run(token, "OpenCashSession", new OpenCashSessionPayload { FloatMinor = 5_000 });
        var item = Run(token, "SaveCatalogItem", new SaveCatalogItemPayload { Label = "Lait", PriceMinor = 1_000, TaxRateScaled = 0, StockTracked = false, Active = true });
        Sell(token, null, item, 1_000, 1_000, 1_000, "Cash");

        var session = WireJson.Read<CashSessionInfo>(_h.Raw(RpcOperations.GetCashSession, null, token).Body);
        Assert.True(session.IsOpen);
        Assert.Equal(5_000, session.OpeningFloatMinor);
        Assert.Equal(1_000, session.CashReceivedMinor);
    }

    [Fact]
    public void Settings_travel_both_ways_with_the_largest_logo_and_a_cashier_can_read_them()
    {
        var owner = Owner();
        Assert.Equal("Epicerie Test", Assert.Single(WireJson.Read<SettingsInfo>(_h.Raw(RpcOperations.GetSettings, null, owner).Body).Values).Value);
        var logo = new string('A', Facturation.Contracts.Settings.SettingsCatalog.LongestLogo);
        Run(owner, "SaveSettings", new SaveSettingsPayload { Values = { new SettingValue { Name = "ShopLogo", Value = logo }, new SettingValue { Name = "Vat", Value = "9" } } });

        _h.Service.AddUser("amine", Facturation.Core.Role.Cashier, "4829");
        var values = WireJson.Read<SettingsInfo>(_h.Raw(RpcOperations.GetSettings, null, _h.SignInToken("amine", "4829")).Body).Values;
        Assert.Equal(logo, values.Single(v => v.Name == "ShopLogo").Value);
        Assert.Equal("9", values.Single(v => v.Name == "Vat").Value);
        Assert.Equal(RpcErrors.SessionInvalid, _h.Raw(RpcOperations.GetSettings, null, null).ErrorCode);
    }

    [Fact]
    public void Every_invoice_read_needs_a_session_and_a_bad_query_is_refused()
    {
        foreach (var operation in new[] { RpcOperations.ListInvoices, RpcOperations.GetInvoice, RpcOperations.GetCashSession, RpcOperations.GetCustomerBalance })
        {
            Assert.Equal(RpcErrors.SessionInvalid, _h.Raw(operation, null, null).ErrorCode);
        }

        var token = Owner();
        Assert.Equal(RpcErrors.BadRequest, _h.Raw(RpcOperations.ListInvoices, new ListQuery { Offset = -1 }, token).ErrorCode);
        Assert.Equal(RpcErrors.BadRequest, _h.Raw(RpcOperations.ListInvoices, new ListQuery { Search = new string('x', 101) }, token).ErrorCode);
        Assert.True(_h.Raw(RpcOperations.ListInvoices, new ListQuery { Search = "'; DROP TABLE document; --" }, token).Ok);
    }

    [Fact]
    public void A_cashier_can_sell_and_read_invoices_but_not_open_the_drawer()
    {
        var owner = Owner();
        _h.Service.AddUser("amine", Facturation.Core.Role.Cashier, "4829");
        var cashier = _h.SignInToken("amine", "4829");
        var item = Run(owner, "SaveCatalogItem", new SaveCatalogItemPayload { Label = "Lait", PriceMinor = 1_000, TaxRateScaled = 0, StockTracked = false, Active = true });

        Sell(cashier, null, item, 1_000, 1_000, 1_000);

        Assert.Equal(1, WireJson.Read<InvoicesInfo>(_h.Raw(RpcOperations.ListInvoices, null, cashier).Body).Total);
        var open = _h.Raw(RpcOperations.Command, Body("OpenCashSession", new OpenCashSessionPayload { FloatMinor = 0 }), cashier);
        Assert.False(open.Ok);
        Assert.Equal(RpcErrors.PermissionDenied, open.ErrorCode);
    }

    [Fact]
    public void A_page_of_200_invoices_is_far_below_the_message_limit()
    {
        var token = Owner();
        var item = Run(token, "SaveCatalogItem", new SaveCatalogItemPayload { Label = "Lait", PriceMinor = 1_000, TaxRateScaled = 0, StockTracked = false, Active = true });
        var karim = Run(token, "CreateCustomer", new CreateCustomerPayload { Name = new string('K', 100) });
        for (var i = 0; i < 200; i++)
        {
            Sell(token, karim, item, 1_000, 1_000, 1_000);
        }

        var response = _h.Raw(RpcOperations.ListInvoices, new ListQuery { Limit = 200 }, token);
        Assert.Equal(200, WireJson.Read<InvoicesInfo>(response.Body).Invoices.Count);
        Assert.True(response.Body.Length < 200_000, "page size was " + response.Body.Length);
    }
}
