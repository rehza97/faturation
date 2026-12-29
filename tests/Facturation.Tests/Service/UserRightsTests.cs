using System;
using System.Collections.Generic;
using System.Linq;
using Facturation.Contracts.Security;
using Facturation.Contracts.Shop;
using Facturation.Core;
using Facturation.Core.Commands;
using Facturation.Data.Unit;
using Facturation.Platform.Ipc;
using Facturation.Service.Handlers;
using Facturation.Service.Security;
using Facturation.Service.Shop;
using Facturation.Tests.Support;
using Xunit;

namespace Facturation.Tests.Service;

/// <summary>What the owner gives or takes away, and that the service keeps to it whatever a screen sends.</summary>
public sealed class UserRightsTests : IDisposable
{
    private readonly ShopHarness _shop = new();

    private SecurityHarness Security => _shop.Security;

    public void Dispose() => _shop.Dispose();

    /// <summary>The person as the service sees them now, with the rights saved.</summary>
    private ActorContext Person(Guid id, string name, string secret)
    {
        var signedIn = Security.SignIn.SignIn(name, secret);
        Assert.True(signedIn.Succeeded, signedIn.ErrorCode);
        var session = Security.Sessions.ActorFor(signedIn.Token);
        Assert.Equal(id, session.Actor.Id);
        return session.Actor;
    }

    private ActorContext Cashier(string[] rights, params string[] refusedFamilies)
    {
        var id = Security.AddUser("amine", Role.Cashier, "7391");
        _shop.Do("SaveUserRights", new { userId = id, rights, refusedFamilies });
        return Person(id, "amine", "7391");
    }

    private CommandOutcome Run(ActorContext actor, string name, object payload) => Security.Run(actor, name, WireJson.Write(payload));

    private ShopChanges ReadAs(ActorContext actor)
    {
        using var unit = new UnitOfWork(Security.Database, forReadingOnly: true);
        return ShopReader.Read(unit, Security.ShopId, new ShopChangesQuery { Cursors = new Dictionary<string, ShopCursor>() }, actor);
    }

    [Fact]
    public void Rights_replace_the_ones_of_the_role_and_what_they_need_is_checked_by_the_service()
    {
        var article = _shop.AddArticle();
        var client = _shop.AddParty();
        var actor = Cashier(new[] { RightsCatalog.Quotes });

        Assert.Equal(CommandErrors.PermissionDenied, Run(actor, "RecordDocument", ShopHarness.Doc("Sale", client, article, 1000)).ErrorCode);
        Assert.True(Run(actor, "RecordDocument", ShopHarness.Doc("Quote", client, article, 1000)).Succeeded);
    }

    [Fact]
    public void A_discount_needs_its_right_but_the_list_price_does_not()
    {
        var article = _shop.AddArticle();
        var client = _shop.AddParty();
        var actor = Cashier(new[] { RightsCatalog.Sell });

        Assert.Equal(ShopErrors.DiscountRefused, Run(actor, "RecordDocument", ShopHarness.Doc("Sale", client, article, 1000, price: 799_999)).ErrorCode);
        Assert.True(Run(actor, "RecordDocument", ShopHarness.Doc("Sale", client, article, 1000)).Succeeded);
        _shop.AssertBooksBalance();
    }

    [Fact]
    public void A_refused_family_cannot_be_sold()
    {
        var article = _shop.AddArticle();
        var client = _shop.AddParty();
        var actor = Cashier(new[] { RightsCatalog.Sell }, "F1");

        Assert.Equal(ShopErrors.FamilyRefused, Run(actor, "RecordDocument", ShopHarness.Doc("Sale", client, article, 1000)).ErrorCode);
    }

    [Fact]
    public void Costs_and_the_activity_log_are_not_even_sent_to_somebody_without_the_right()
    {
        var article = _shop.AddArticle();
        var client = _shop.AddParty();
        _shop.Do("RecordDocument", ShopHarness.Doc("Sale", client, article, 1000));

        var seen = ReadAs(Cashier(new[] { RightsCatalog.Sell }));

        Assert.Equal(0, seen.Articles.Single().CostMinor);
        Assert.All(seen.Documents.SelectMany(d => d.Lines), l => Assert.Equal(0, l.CostMinor));
        Assert.Empty(seen.Activity);
        Assert.Equal(500_000, _shop.Article(article).CostMinor);
        Assert.NotEmpty(_shop.Read().Activity);
    }

    [Fact]
    public void Money_that_is_not_for_a_person_is_not_sent_to_them()
    {
        var (article, client, supplier) = (_shop.AddArticle(), _shop.AddParty(), _shop.AddParty("Grossiste", true, opening: 9_000));
        var account = _shop.Do("SaveAccount", new BankAccountRow { Bank = "B", Number = "1" });
        _shop.Do("MoveBank", new MoveBankPayload { AccountId = account, AmountMinor = 700, Date = "2026-12-25" });
        _shop.Do("RecordDocument", ShopHarness.Doc("Sale", client, article, 1000, paid: 800_000));
        _shop.Do("SaveExpense", new ExpenseRow { Date = "2026-12-25", Type = "Salaire", Recipient = "Nadia", AmountMinor = 4_000 });
        _shop.Do("RecordPayment", new RecordPaymentPayload { PartyId = supplier, AmountMinor = 2_000, Date = "2026-12-25" });

        var counts = ReadAs(Cashier(new[] { RightsCatalog.Sell, RightsCatalog.Till }));
        Assert.Empty(counts.BankLines);
        Assert.Empty(counts.Expenses);
        Assert.Single(counts.Accounts);
        Assert.Equal(0, counts.Parties.Single(p => p.IsSupplier).BalanceMinor);
        Assert.Equal(800_000 - 4_000 - 2_000, counts.Money.Sum(m => m.AmountMinor));
        Assert.All(counts.Money.Where(m => m.Kind != "Sale"), m => Assert.Equal((string.Empty, null), (m.Name, m.PartyId)));

        var sells = ReadAs(new ActorContext(Guid.NewGuid(), Role.Cashier, new[] { RightsCatalog.Sell }));
        Assert.Equal(800_000, sells.Money.Sum(m => m.AmountMinor));
        Assert.Equal(4, _shop.Read().Money.Count + _shop.Read().Expenses.Count);
    }

    [Fact]
    public void Somebody_who_cannot_see_costs_does_not_wipe_them_by_saving_an_article()
    {
        var id = _shop.AddArticle();
        var actor = Cashier(new[] { RightsCatalog.Articles, RightsCatalog.EditArticles });
        var row = ReadAs(actor).Articles.Single();
        row.Label = "Autre nom";

        Assert.True(Run(actor, "SaveArticles", new SaveArticlesPayload { Items = { row } }).Succeeded);

        Assert.Equal("Autre nom", _shop.Article(id).Label);
        Assert.Equal(500_000, _shop.Article(id).CostMinor);
    }

    [Fact]
    public void Only_the_owner_gives_rights_and_the_owner_cannot_be_reduced()
    {
        var manager = Security.AddUser("sara", Role.Manager, "manager-pass-1");
        var payload = new { userId = manager, rights = new[] { RightsCatalog.Backup }, refusedFamilies = new string[0] };

        foreach (var command in new[] { "SaveUserRights", "UnlockUser", "ReactivateUser", "ResetUserSecret" })
        {
            Assert.Equal(CommandErrors.PermissionDenied, Security.Run(new ActorContext(manager, Role.Manager), command, WireJson.Write(payload), "another-pass-1").ErrorCode);
        }

        Assert.Equal(SaveUserRightsHandler.InvalidRight, _shop.Refuse("SaveUserRights", new { userId = Security.OwnerId, rights = new string[0], refusedFamilies = new string[0] }));
        Assert.Equal(SaveUserRightsHandler.InvalidRight, _shop.Refuse("SaveUserRights", new { userId = manager, rights = new[] { "Everything" }, refusedFamilies = new string[0] }));
    }

    [Fact]
    public void A_locked_person_works_again_after_the_owner_unlocks()
    {
        var id = Security.AddUser("amine", Role.Cashier, "7391");
        for (var i = 0; i < 5; i++)
        {
            Security.SignIn.SignIn("amine", "0000");
        }

        Assert.Equal(SignInResult.AccountLocked, Security.SignIn.SignIn("amine", "7391").ErrorCode);
        _shop.Do("UnlockUser", new { userId = id });
        Assert.True(Security.SignIn.SignIn("amine", "7391").Succeeded);
    }

    [Fact]
    public void A_switched_off_person_can_be_switched_on_again()
    {
        var id = Security.AddUser("amine", Role.Cashier, "7391");
        _shop.Do("DeactivateUser", new { userId = id });
        Assert.Equal(SignInResult.AccountDisabled, Security.SignIn.SignIn("amine", "7391").ErrorCode);
        _shop.Do("ReactivateUser", new { userId = id });
        Assert.True(Security.SignIn.SignIn("amine", "7391").Succeeded);
    }

    [Fact]
    public void A_new_secret_from_the_owner_replaces_the_old_one_and_must_be_changed()
    {
        var id = Security.AddUser("amine", Role.Cashier, "7391");
        _shop.Do("ResetUserSecret", new { userId = id }, "8264");

        Assert.Equal(SignInResult.InvalidCredentials, Security.SignIn.SignIn("amine", "7391").ErrorCode);
        var signedIn = Security.SignIn.SignIn("amine", "8264");
        Assert.True(signedIn.MustChange);

        var actor = Security.Sessions.ActorFor(signedIn.Token).Actor;
        Assert.Equal(ChangePasswordHandler.SameSecret, Security.Run(actor, "ChangePassword", "{}", "{\"current\":\"8264\",\"new\":\"8264\"}").ErrorCode);
        Assert.True(Security.Run(actor, "ChangePassword", "{}", "{\"current\":\"8264\",\"new\":\"5937\"}").Succeeded);
        Assert.False(Security.SignIn.SignIn("amine", "5937").MustChange);
    }

    [Fact]
    public void The_owner_cannot_reset_the_own_password_without_the_old_one() =>
        Assert.Equal(CommandErrors.PermissionDenied, _shop.Refuse("ResetUserSecret", new { userId = Security.OwnerId }, "another-pass-1"));

    [Fact]
    public void Guessing_over_many_names_makes_everybody_wait_and_ends_by_itself()
    {
        for (var i = 0; i < Security.Settings.MostWrongOnThisPc; i++)
        {
            Assert.Equal(SignInResult.InvalidCredentials, Security.SignIn.SignIn("nobody" + i, "x").ErrorCode);
        }

        var refused = Security.SignIn.SignIn(SecurityHarness.OwnerName, SecurityHarness.OwnerPassword);
        Assert.Equal(SignInResult.TooManyAttempts, refused.ErrorCode);
        Assert.True(refused.RetryAfterMinutes >= 1);

        Security.Clock.Advance(Security.Settings.WrongOnThisPcWindow);
        Assert.True(Security.SignIn.SignIn(SecurityHarness.OwnerName, SecurityHarness.OwnerPassword).Succeeded);
    }

    [Fact]
    public void An_older_hash_is_made_stronger_at_the_next_sign_in()
    {
        var weak = new PasswordHasher(500).Hash(SecurityHarness.OwnerPassword);
        Security.Scalar("UPDATE app_user SET password_hash='" + weak + "' WHERE username='" + SecurityHarness.OwnerName + "'");

        Assert.True(Security.SignIn.SignIn(SecurityHarness.OwnerName, SecurityHarness.OwnerPassword).Succeeded);

        var stored = (string)Security.Scalar("SELECT password_hash FROM app_user WHERE username='" + SecurityHarness.OwnerName + "'");
        Assert.NotEqual(weak, stored);
        Assert.False(Security.Hasher.NeedsRehash(stored));
        Assert.True(Security.SignIn.SignIn(SecurityHarness.OwnerName, SecurityHarness.OwnerPassword).Succeeded);
    }
}
