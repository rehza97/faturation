using System;
using System.Collections.Generic;
using System.Linq;
using Facturation.Contracts.Rpc;
using Facturation.Contracts.Security;
using Facturation.Contracts.Shop;
using Facturation.Core;
using Facturation.Core.Commands;
using Facturation.Platform.Ipc;
using Facturation.Service.Handlers;
using Facturation.Service.Security;
using Facturation.Tests.Support;
using Xunit;

namespace Facturation.Tests.Service;

/// <summary>The account of the tax inspector: it is there by itself, sees everything and changes nothing (ADR 0034).</summary>
public sealed class InspectorTests : IDisposable
{
    private const string Password = "inspector-pass-1";

    private readonly ShopHarness _shop = new();

    private SecurityHarness Security => _shop.Security;

    public void Dispose() => _shop.Dispose();

    private InspectorAccount AccountWithPassword() => new(Security.Database, Security.Clock, Security.Hasher.Hash(Password));

    /// <summary>A shop as an earlier version left it.</summary>
    private void RemoveInspector() => Security.Scalar("DELETE FROM app_user WHERE role='Inspector'");

    private ActorContext SignIn(string name = InspectorAccount.UserName, string password = Password)
    {
        var signedIn = Security.SignIn.SignIn(name, password);
        Assert.True(signedIn.Succeeded, signedIn.ErrorCode);
        Assert.False(signedIn.MustChange);
        return Security.Sessions.ActorFor(signedIn.Token).Actor;
    }

    private ActorContext Inspector()
    {
        RemoveInspector();
        AccountWithPassword().AddToOlderShop();
        return SignIn();
    }

    [Fact]
    public void Every_command_is_refused_except_an_own_password()
    {
        var inspector = Inspector();
        Assert.True(Security.Pipeline.CommandNames.Count > 30);

        var allowed = Security.Pipeline.CommandNames.Where(name => Security.Run(inspector, name, "{}").ErrorCode != CommandErrors.PermissionDenied);

        Assert.Equal(new[] { ChangePasswordHandler.CommandName }, allowed);
    }

    [Fact]
    public void Rights_written_by_hand_open_nothing_and_hide_nothing()
    {
        var before = Inspector();
        Security.Scalar($"INSERT INTO user_right(user_id, right_key, allowed) VALUES('{before.Id}', 'Sell', 1), ('{before.Id}', 'PurchaseHistory', 0)");
        var after = SignIn();

        Assert.Equal(before.Rights.OrderBy(r => r), after.Rights.OrderBy(r => r));
        Assert.Equal(CommandErrors.PermissionDenied, Security.Run(after, "RecordDocument", "{}").ErrorCode);
        Assert.Equal(SaveUserRightsHandler.InvalidRight, _shop.Refuse(SaveUserRightsHandler.CommandName, new { userId = after.Id, rights = new[] { RightsCatalog.Stock }, refusedFamilies = Array.Empty<string>() }));
    }

    [Fact]
    public void It_receives_the_same_shop_as_the_owner()
    {
        var article = _shop.AddArticle();
        var (client, supplier) = (_shop.AddParty(), _shop.AddParty("Fournisseur 1", isSupplier: true));
        _shop.Do("RecordDocument", ShopHarness.Doc("Sale", client, article, 1000, paid: 100_000));
        _shop.Do("RecordDocument", ShopHarness.Doc("Purchase", supplier, article, 2000, number: "F-1"));
        var inspector = Inspector();

        var (seen, whole) = (_shop.Read(actor: inspector), _shop.Read());

        Assert.Equal(2, seen.Documents.Count);
        Assert.Contains(seen.Parties, p => p.IsSupplier);
        Assert.Contains(seen.Articles, a => a.CostMinor > 0);
        Assert.NotEmpty(seen.Activity);
        Assert.Equal(WireJson.Write(whole), WireJson.Write(seen));
    }

    [Fact]
    public void Each_of_its_sign_ins_is_in_the_activity_log_and_no_one_elses()
    {
        var inspector = Inspector();
        Security.AddUser("amine", Role.Cashier, "7391");
        SignIn("amine", "7391");
        SignIn();

        var lines = _shop.Read().Activity.Where(a => a.Theme == "Contrôle").ToList();
        Assert.Equal(3, lines.Count); // the account was added, then two sign-ins
        Assert.All(lines, l => Assert.Equal(InspectorAccount.UserName, l.UserName));
        Assert.Equal(Role.Inspector, inspector.Role);
    }

    [Fact]
    public void An_older_shop_gets_it_once_and_what_the_owner_does_with_it_stays()
    {
        var id = Inspector().Id;
        _shop.Do(DeactivateUserHandler.CommandName, new { userId = id });
        for (var start = 0; start < 10; start++)
        {
            AccountWithPassword().AddToOlderShop();
        }

        Assert.Equal(1, Security.Count("app_user WHERE role='Inspector' AND active=0"));
        Assert.Equal(1, Security.Count("app_user WHERE role='Inspector'"));
        Assert.Equal(SignInResult.AccountDisabled, Security.SignIn.SignIn(InspectorAccount.UserName, Password).ErrorCode);
    }

    [Fact]
    public void A_new_shop_has_it_open_with_the_password_of_the_build()
    {
        var other = new SecurityHarness(setUp: false);
        var account = new InspectorAccount(other.Database, other.Clock, other.Hasher.Hash(Password));
        account.AddToOlderShop(); // no shop yet: nothing to do
        Assert.Equal(0, other.Count("app_user"));

        var made = new FirstRunSetup(other.Database, other.Hasher, other.Clock, other.Settings, account).Create("Epicerie", "Controleur", "owner-password-1");

        Assert.True(made.Succeeded);
        var signedIn = other.SignIn.SignIn("controleur.etat", Password); // the owner took the usual name
        Assert.Equal(Role.Inspector, signedIn.Role);
        Assert.Equal(2, other.Count("app_user"));
    }

    [Fact]
    public void Without_a_password_in_the_build_it_is_closed_until_the_owner_opens_it()
    {
        Assert.Equal(1, Security.Count("app_user WHERE role='Inspector' AND active=0"));
        var id = (string)Security.Scalar("SELECT id FROM app_user WHERE role='Inspector'");

        _shop.Do(ReactivateUserHandler.CommandName, new { userId = id });
        Assert.All(new[] { "none", string.Empty, "controleur" }, wrong => Assert.Equal(SignInResult.InvalidCredentials, Security.SignIn.SignIn(InspectorAccount.UserName, wrong).ErrorCode));

        _shop.Do(ResetUserSecretHandler.CommandName, new { userId = id }, Password);
        Assert.True(Security.SignIn.SignIn(InspectorAccount.UserName, Password).MustChange);
    }

    [Fact]
    public void The_service_refuses_it_everything_that_is_the_owners()
    {
        using var rpc = new RpcHarness();
        rpc.Service.Scalar("DELETE FROM app_user WHERE role='Inspector'");
        new InspectorAccount(rpc.Service.Database, rpc.Service.Clock, rpc.Service.Hasher.Hash(Password)).AddToOlderShop();
        var token = rpc.SignInToken(InspectorAccount.UserName, Password);

        var closed = new[]
        {
            RpcOperations.ListUsers, RpcOperations.GetRecoveryCode, RpcOperations.ConfirmRecoverySaved, RpcOperations.RenewRecoveryCode, RpcOperations.GetBackups, RpcOperations.StartBackup,
            RpcOperations.BackupCopied, RpcOperations.StartRestore, RpcOperations.ActivateLicence, RpcOperations.CheckLicence, RpcOperations.ReleaseLicence, RpcOperations.GetUpdate,
            RpcOperations.CheckUpdate, RpcOperations.InstallUpdate,
        };
        Assert.All(closed, operation => Assert.Equal(RpcErrors.PermissionDenied, rpc.Raw(operation, new { }, token).ErrorCode));
        Assert.True(rpc.Raw(RpcOperations.GetShopChanges, new ShopChangesQuery { Cursors = new Dictionary<string, ShopCursor>() }, token).Ok);
        Assert.True(rpc.Raw(RpcOperations.ListInvoices, null, token).Ok);
    }
}
