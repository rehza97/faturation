using System;
using Facturation.Contracts.Settings;
using Facturation.Core;
using Facturation.Core.Commands;
using Facturation.Core.Security;
using Facturation.Data;
using Facturation.Data.Repositories;
using Facturation.Data.Unit;
using Facturation.Platform.Time;

namespace Facturation.Service.Security;

/// <summary>
/// The very first start of a new installation: creates the shop and its owner in ONE transaction (test E111).
/// It is not a pipeline command because nobody can be signed in yet. It works only while no shop exists, so it can never be used
/// later to add a second owner or to take over an installed shop.
/// </summary>
public sealed class FirstRunSetup
{
    /// <summary>A shop already exists; nothing was changed.</summary>
    public const string AlreadySetUp = "already_set_up";

    /// <summary>The shop name is empty.</summary>
    public const string ShopNameRequired = "shop_name_required";

    private readonly ShopDatabase _database;
    private readonly PasswordHasher _hasher;
    private readonly IClock _clock;
    private readonly CredentialPolicy _credentials;
    private readonly ShopRepository _shops = new();
    private readonly UserRepository _users = new();
    private readonly AuditRepository _audit = new();
    private readonly SettingsRepository _settings = new();
    private readonly InspectorAccount _inspector;

    /// <summary>Creates the setup service.</summary>
    /// <param name="database">The shop's database.</param>
    /// <param name="hasher">Makes the owner's password safe to store.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="settings">The security settings.</param>
    /// <param name="inspector">Makes the account of the tax inspector; without one it is made switched off.</param>
    public FirstRunSetup(ShopDatabase database, PasswordHasher hasher, IClock clock, SecuritySettings settings, InspectorAccount inspector = null)
    {
        _database = database;
        _hasher = hasher;
        _clock = clock;
        _credentials = new CredentialPolicy(settings);
        _inspector = inspector ?? new InspectorAccount(database, clock, null);
    }

    /// <summary>Raised when the shop was just created.</summary>
    public event Action Created;

    /// <summary>True while the installation has no shop yet, which is when the first-run screen must be shown.</summary>
    public bool IsNeeded()
    {
        using var unit = new UnitOfWork(_database, forReadingOnly: true);
        return _shops.FindShopId(unit) == null;
    }

    /// <summary>Creates the shop and its owner. Returns an error code and changes nothing when anything is wrong.</summary>
    /// <param name="shopName">The shop's name.</param>
    /// <param name="ownerUsername">The owner's sign-in name.</param>
    /// <param name="ownerPassword">The owner's password.</param>
    /// <param name="isSmallShop">True to start with the settings of a small shop.</param>
    public FirstRunResult Create(string shopName, string ownerUsername, string ownerPassword, bool isSmallShop = false)
    {
        if (!IsNeeded())
        {
            return FirstRunResult.Refused(AlreadySetUp); // checked first: a finished installation must never be probed with new names
        }

        var problem = string.IsNullOrWhiteSpace(shopName) ? ShopNameRequired
            : _credentials.CheckUsername(ownerUsername) ?? _credentials.Check(Role.Owner, ownerPassword);
        if (problem != null)
        {
            return FirstRunResult.Refused(problem);
        }

        var hash = _hasher.Hash(ownerPassword); // slow, so done before the write transaction starts
        var shopId = Guid.NewGuid();
        var ownerId = Guid.NewGuid();
        var now = _clock.UtcNow;

        using var unit = new UnitOfWork(_database);
        if (_shops.FindShopId(unit) != null)
        {
            return FirstRunResult.Refused(AlreadySetUp);
        }

        _shops.Insert(unit, shopId, shopName.Trim());
        _users.Insert(unit, new UserRecord { Id = ownerId, ShopId = shopId, Username = ownerUsername, PasswordHash = hash, Role = Role.Owner, Active = true }, now);
        _inspector.Add(unit, shopId, ownerId);
        if (isSmallShop)
        {
            var setup = Guid.NewGuid();
            foreach (var value in SmallShop.Values)
            {
                _settings.Save(unit, shopId, value.Key, value.Value, ownerId, setup, now);
            }
        }

        _audit.Append(unit, new AuditEntry(shopId, ownerId, "FirstRunSetup", "shop", shopId.ToString(), "succeeded", null, Guid.NewGuid()), now);
        unit.Commit();
        Created?.Invoke();
        return FirstRunResult.Success(shopId, ownerId);
    }
}
