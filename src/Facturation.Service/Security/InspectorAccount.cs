using System;
using System.Linq;
using System.Reflection;
using Facturation.Contracts.Shop;
using Facturation.Core;
using Facturation.Core.Commands;
using Facturation.Data;
using Facturation.Data.Repositories;
using Facturation.Data.Unit;
using Facturation.Platform.Time;
using Facturation.Service.Shop;

namespace Facturation.Service.Security;

/// <summary>
/// The account of a tax inspector, which every shop has: it sees everything and changes nothing (docs/adr/0034-an-account-that-only-looks.md).
/// It is made once. After that the owner may switch it off or give it another password, and the program never undoes that.
/// </summary>
public sealed class InspectorAccount
{
    /// <summary>The sign-in name, unless somebody of the shop already has it.</summary>
    public const string UserName = "controleur";

    /// <summary>What is stored in place of a password when the build holds none. No password matches it.</summary>
    private const string NoPassword = "none";

    private readonly ShopDatabase _database;
    private readonly IClock _clock;
    private readonly string _passwordHash;
    private readonly ShopRepository _shops = new();
    private readonly UserRepository _users = new();
    private readonly AuditRepository _audit = new();

    /// <summary>Creates the maker of the account.</summary>
    /// <param name="database">The shop's database.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="passwordHash">The first password as <see cref="PasswordHasher"/> stores it, or null: the account is then made switched off.</param>
    public InspectorAccount(ShopDatabase database, IClock clock, string passwordHash)
    {
        _database = database;
        _clock = clock;
        _passwordHash = passwordHash;
    }

    /// <summary>The hash of the first password this release was built with, or null (installer/build.ps1 -InspectorPassword).</summary>
    public static string HashOfThisBuild => typeof(InspectorAccount).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == "InspectorHash")?.Value;

    /// <summary>Gives the account to a shop that was made before the program had one. The activity log tells the owner.</summary>
    public void AddToOlderShop()
    {
        using var unit = new UnitOfWork(_database);
        if (_shops.FindShopId(unit) is { } shopId && _users.ListAll(unit).All(u => u.Role != Role.Inspector))
        {
            var name = Add(unit, shopId, null);
            Log(unit, shopId, name, "Compte de contrôle ajouté (lecture seule)", _clock.UtcNow);
            unit.Commit();
        }
    }

    /// <summary>Adds the account inside a transaction and returns its name.</summary>
    /// <param name="unit">The transaction.</param>
    /// <param name="shopId">The shop.</param>
    /// <param name="ownerId">The owner who makes the shop, or null.</param>
    internal string Add(UnitOfWork unit, Guid shopId, Guid? ownerId)
    {
        var now = _clock.UtcNow;
        var user = new UserRecord { Id = Guid.NewGuid(), ShopId = shopId, Username = FreeName(unit), PasswordHash = _passwordHash ?? NoPassword, Role = Role.Inspector };
        _users.Insert(unit, user, now);
        if (_passwordHash == null)
        {
            _users.SetActive(unit, user.Id, false, now);
        }

        _audit.Append(unit, new AuditEntry(shopId, ownerId, "AddInspector", "user", user.Id.ToString(), "succeeded", null, Guid.NewGuid()), now);
        return user.Username;
    }

    /// <summary>Writes in the activity log, which the owner reads, that the inspector signed in.</summary>
    internal static void LogSignIn(UnitOfWork unit, UserRecord user, DateTimeOffset now) => Log(unit, user.ShopId, user.Username, "Le contrôleur s'est connecté", now);

    private static void Log(UnitOfWork unit, Guid shopId, string userName, string what, DateTimeOffset now) => ShopTables.Activity.Insert(
        unit,
        shopId,
        new ActivityRow
        {
            Id = Guid.NewGuid().ToString(),
            ChangeNo = new ShopLedgerRepository().NextChange(unit, shopId),
            Date = ShopWriter.Moment(now.ToLocalTime().DateTime),
            UserName = userName,
            Theme = "Contrôle",
            What = what,
        },
        null);

    private string FreeName(UnitOfWork unit)
    {
        var name = UserName;
        for (var i = 1; _users.FindByUsername(unit, name) != null; i++)
        {
            name = UserName + ".etat" + (i == 1 ? string.Empty : i.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        return name;
    }
}
