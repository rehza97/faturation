using System.Linq;
using System.Threading.Tasks;
using Facturation.Core;
using Facturation.Core.Security;
using Facturation.Service.Security;
using Facturation.Tests.Support;
using Microsoft.Data.Sqlite;
using Xunit;

namespace Facturation.Tests.Service;

/// <summary>E111: a fresh install gets exactly one shop and one working owner, and the setup can never be repeated.</summary>
public class FirstRunSetupTests
{
    private readonly SecurityHarness _h = new(setUp: false);

    [Fact]
    public void A_small_shop_starts_with_its_own_settings()
    {
        Assert.True(_h.FirstRun.Create("Epicerie Test", "boss", "owner-password-1", isSmallShop: true).Succeeded);
        Assert.Equal("NoteAfterSale=0,NotePrice=2,PrintTicket=0,ProofPhotos=0,SmallShop=1,TicketPreview=0", _h.Scalar("SELECT group_concat(name||'='||value) FROM (SELECT name, value FROM shop_setting ORDER BY name)"));
    }

    [Fact]
    public void E111_setup_creates_one_shop_and_one_owner_who_can_sign_in()
    {
        Assert.True(_h.FirstRun.IsNeeded());

        var created = 0;
        _h.FirstRun.Created += () => created++;

        var result = _h.FirstRun.Create("Epicerie Test", "boss", "owner-password-1");

        Assert.True(result.Succeeded);
        Assert.False(_h.FirstRun.IsNeeded());
        Assert.Equal(1, created);
        Assert.Equal(1, _h.Count("shop"));
        Assert.Equal(1, _h.Count("app_user WHERE role='Owner' AND active=1"));
        Assert.Equal(1, _h.Count("audit_event WHERE action='FirstRunSetup'"));
        Assert.True(_h.SignIn.SignIn("boss", "owner-password-1").Succeeded);
    }

    [Fact]
    public void A_second_setup_is_refused_and_changes_nothing()
    {
        _h.FirstRun.Create("Epicerie Test", "boss", "owner-password-1");

        Assert.Equal(0L, _h.Scalar("SELECT count(*) FROM shop_setting")); // the usual values need no row
        var again = _h.FirstRun.Create("Other Shop", "intruder", "intruder-password-1");

        Assert.Equal(FirstRunSetup.AlreadySetUp, again.ErrorCode);
        Assert.Equal(1, _h.Count("shop"));
        Assert.Equal(2, _h.Count("app_user")); // the owner and the inspector
        Assert.False(_h.SignIn.SignIn("intruder", "intruder-password-1").Succeeded);
    }

    [Theory]
    [InlineData("Shop", "boss", "short", CredentialPolicy.TooShort)]
    [InlineData("Shop", "b", "owner-password-1", CredentialPolicy.InvalidUsername)]
    [InlineData("Shop", "bad name", "owner-password-1", CredentialPolicy.InvalidUsername)]
    [InlineData("   ", "boss", "owner-password-1", FirstRunSetup.ShopNameRequired)]
    [InlineData(null, "boss", "owner-password-1", FirstRunSetup.ShopNameRequired)]
    public void A_weak_or_missing_answer_is_refused_and_nothing_is_created(string shop, string username, string password, string expected)
    {
        var result = _h.FirstRun.Create(shop, username, password);

        Assert.Equal(expected, result.ErrorCode);
        Assert.Equal(0, _h.Count("shop"));
        Assert.Equal(0, _h.Count("app_user"));
        Assert.True(_h.FirstRun.IsNeeded());
    }

    [Fact]
    public void Setup_is_all_or_nothing_if_saving_the_owner_fails_the_shop_is_not_kept()
    {
        using (var connection = _h.Database.Open())
        {
            using var command = connection.CreateCommand();
            command.CommandText = "DROP TABLE app_user";
            command.ExecuteNonQuery();
        }

        Assert.ThrowsAny<SqliteException>(() => _h.FirstRun.Create("Epicerie Test", "boss", "owner-password-1"));

        Assert.Equal(0, _h.Count("shop"));
    }

    [Fact]
    public async Task Two_setups_at_the_same_moment_create_only_one_shop()
    {
        var results = await Task.WhenAll(Enumerable.Range(0, 4).Select(i =>
            Task.Run(() => _h.FirstRun.Create("Shop " + i, "boss" + i, "owner-password-" + i))));

        Assert.Equal(1, results.Count(r => r.Succeeded));
        Assert.Equal(3, results.Count(r => r.ErrorCode == FirstRunSetup.AlreadySetUp));
        Assert.Equal(1, _h.Count("shop"));
        Assert.Equal(1, _h.Count("app_user WHERE role='" + Role.Owner + "'"));
    }
}
