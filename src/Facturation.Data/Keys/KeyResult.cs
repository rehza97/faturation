namespace Facturation.Data.Keys;

/// <summary>What <see cref="DatabaseKeyStore.LoadOrCreate"/> hands back.</summary>
public sealed class KeyResult
{
    /// <summary>Creates a result.</summary>
    public KeyResult(string key, string newRecoveryCode)
    {
        Key = key;
        NewRecoveryCode = newRecoveryCode;
    }

    /// <summary>The database key as text, ready for <see cref="ShopDatabase"/>. Never write it to a log or a report.</summary>
    public string Key { get; }

    /// <summary>The recovery code, only on the very first start (when the key was just created); otherwise null.</summary>
    public string NewRecoveryCode { get; }

    /// <summary>True when this call created the key (first start of a new shop).</summary>
    public bool WasCreated => NewRecoveryCode != null;
}
