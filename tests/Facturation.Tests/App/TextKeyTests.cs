using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Facturation.App.Resources;
using Facturation.App.Views.Replica;
using Facturation.Contracts.Rpc;
using Facturation.Contracts.Security;
using Facturation.Service.Shop;
using Xunit;

namespace Facturation.Tests.App;

/// <summary>Guards the rule "all user-visible text lives in Strings.resx": a missing key would show as [Key] on a real screen.</summary>
public class TextKeyTests
{
    private static string AppFolder()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Facturation.sln")))
        {
            dir = dir.Parent;
        }

        return Path.Combine(dir.FullName, "src", "Facturation.App");
    }

    private static string[] KeysDeclared() =>
        XDocument.Load(Path.Combine(AppFolder(), "Resources", "Strings", "Strings.resx")).Root.Elements("data").Select(e => (string)e.Attribute("name")).ToArray();

    [Fact]
    public void Every_key_used_in_code_or_screens_exists_in_the_resource_file()
    {
        var declared = KeysDeclared().ToHashSet();
        var used = Directory.GetFiles(AppFolder(), "*.*", SearchOption.AllDirectories)
            .Where(f => (f.EndsWith(".cs") || f.EndsWith(".xaml")) && !f.Contains("\\obj\\") && !f.Contains("\\bin\\"))
            .SelectMany(f => Regex.Matches(File.ReadAllText(f), "Texts\\.(?:Get|Format)\\(\"([A-Za-z0-9_.]*[A-Za-z0-9_])\"|\\{res:Text ([A-Za-z0-9_.]+)\\}")
                .Cast<Match>().Select(m => m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value))
            .Distinct().ToList();

        Assert.True(used.Count > 40, "the scan should find the keys; found " + used.Count);
        Assert.All(used, key => Assert.Contains(key, declared));
    }

    [Fact]
    public void Every_name_of_a_price_exists_before_tax_and_with_tax()
    {
        var declared = KeysDeclared().ToHashSet();
        var used = Directory.GetFiles(AppFolder(), "*.*", SearchOption.AllDirectories)
            .Where(f => (f.EndsWith(".cs") || f.EndsWith(".xaml")) && !f.Contains("\\obj\\") && !f.Contains("\\bin\\"))
            .SelectMany(f => Regex.Matches(File.ReadAllText(f), "PriceTextExtension\\.For\\(\"([A-Za-z0-9_.]+)\"|\"\\{res:PriceText ([A-Za-z0-9_.]+)\\}")
                .Cast<Match>().Select(m => m.Groups[1].Value + m.Groups[2].Value))
            .Distinct().ToList();

        Assert.True(used.Count >= 9, "found " + used.Count);
        Assert.All(used, key => Assert.True(declared.Contains(key) && declared.Contains(key + ".Ttc"), key));
    }

    [Fact]
    public void Every_error_a_person_can_meet_has_a_french_sentence()
    {
        var codes = new[]
        {
            RpcErrors.ClientIncompatible, RpcErrors.SessionInvalid, RpcErrors.SessionExpired, RpcErrors.UserDisabled, RpcErrors.InvalidCredentials,
            RpcErrors.AccountLocked, RpcErrors.AccountDisabled, RpcErrors.PermissionDenied, RpcErrors.AlreadySetUp, RpcErrors.TooManyAttempts, RpcErrors.RecoveryRefused, RpcErrors.OwnerNameNeeded, RpcErrors.SecretChangeNeeded, "same_secret", "invalid_right", "service_unreachable", "outcome_unknown",
            "shop_name_required", "invalid_username", "password_too_short", "pin_must_be_4_to_6_digits", "pin_too_easy", "passwords_mismatch",
            "username_taken", "invalid_role", "user_not_found", "last_owner",
            "invalid_lines", "total_overflow", "payment_invalid", "overpaid", "unpaid_needs_customer", "price_changed", "customer_inactive", "clock_rollback",
            "no_open_session", "session_already_open", "invalid_float", "not_found", "bad_request", "invalid_quantity", "invalid_price", "customer_not_found",
        }.Concat(new[] { typeof(ShopErrors), typeof(BackupErrors), typeof(LicenceErrors), typeof(UpdateErrors) }.SelectMany(t => t.GetFields()).Select(f => (string)f.GetValue(null)));
        var declared = KeysDeclared().ToHashSet();
        Assert.All(codes, code => Assert.Contains("Err." + code, declared));
    }

    [Fact]
    public void Every_line_of_the_activity_log_has_a_french_name()
    {
        var service = Path.Combine(AppFolder(), "..", "Facturation.Service");
        var themes = Directory.GetFiles(service, "*.cs", SearchOption.AllDirectories)
            .SelectMany(f => Regex.Matches(File.ReadAllText(f), "\\.Log\\((?:isNew \\? )?\"([A-Za-z]+)\"(?: : \"([A-Za-z]+)\")?").Cast<Match>())
            .SelectMany(m => new[] { m.Groups[1].Value, m.Groups[2].Value }).Where(t => t.Length > 0)
            .Concat(Enum.GetNames(typeof(TradeKind))).Concat(new[] { "UnlockUser", "ReactivateUser", "ResetUserSecret", "SaveUserRights" }).Concat(new[] { "Family", "FamilyRemoved", "ExpenseType", "ExpenseTypeRemoved" }).Distinct().ToList();

        Assert.True(themes.Count > 25, "the scan should find the themes; found " + themes.Count);
        Assert.All(themes, t => Assert.Contains("Act." + t, KeysDeclared()));
    }

    [Fact]
    public void Every_right_and_group_of_rights_has_a_french_name() =>
        Assert.All(RightsCatalog.All.SelectMany(r => new[] { "Right." + r.Key, "Right.Group." + r.Group }).Append("Right.Group.Families"), k => Assert.Contains(k, KeysDeclared()));

    [Fact]
    public void The_french_texts_keep_their_accents()
    {
        Assert.Equal("Propriétaire", Texts.Get("Role.Owner"));
        Assert.Equal("Désactiver", Texts.Get("Users.Deactivate"));
    }
}
