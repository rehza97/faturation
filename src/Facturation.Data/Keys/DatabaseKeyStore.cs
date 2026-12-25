using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace Facturation.Data.Keys;

/// <summary>
/// Keeps the database key. Three files live in the data folder:
/// <list type="bullet">
/// <item><c>db.key</c> - the key locked for this PC (DPAPI). Its presence means "this shop was set up".</item>
/// <item><c>recovery.wrap</c> - the same key locked with the recovery code, so another PC can take over.</item>
/// <item><c>recovery-pending.dat</c> - the recovery code, locked for this PC, until the owner confirms it was written down.</item>
/// <item><c>recovery-new.wrap</c> - the key locked with a new recovery code, until that code is confirmed; then it replaces <c>recovery.wrap</c>.</item>
/// </list>
/// Rule (test E02): if the database exists but its key cannot be read, we stop. We never create a new key or a new database over it.
/// </summary>
public sealed class DatabaseKeyStore
{
    private const string KeyFileName = "db.key";
    private const string WrapFileName = "recovery.wrap";
    private const string NewWrapFileName = "recovery-new.wrap";
    private const string PendingFileName = "recovery-pending.dat";

    private readonly string _keyFile;
    private readonly string _wrapFile;
    private readonly string _newWrapFile;
    private readonly string _pendingFile;
    private readonly string _databaseFile;
    private readonly IKeyProtector _protector;

    /// <summary>Uses the real Windows protection. <paramref name="dataFolder"/> holds the key files, <paramref name="databaseFile"/> is the shop database.</summary>
    public DatabaseKeyStore(string dataFolder, string databaseFile)
        : this(dataFolder, databaseFile, new DpapiKeyProtector())
    {
    }

    /// <summary>Same, with a chosen protector (tests pass one that imitates another PC).</summary>
    public DatabaseKeyStore(string dataFolder, string databaseFile, IKeyProtector protector)
    {
        _keyFile = Path.Combine(dataFolder, KeyFileName);
        _wrapFile = Path.Combine(dataFolder, WrapFileName);
        _newWrapFile = Path.Combine(dataFolder, NewWrapFileName);
        _pendingFile = Path.Combine(dataFolder, PendingFileName);
        _databaseFile = databaseFile;
        _protector = protector;
        Directory.CreateDirectory(dataFolder);
    }

    /// <summary>True while the owner has not yet confirmed that the recovery code was written down.</summary>
    public bool HasPendingRecoveryCode => File.Exists(_pendingFile);

    /// <summary>True while the waiting code is to take the place of an earlier one.</summary>
    public bool IsRenewingRecoveryCode => HasPendingRecoveryCode && File.Exists(_newWrapFile);

    /// <summary>
    /// Returns the key. On the very first start of a new shop it creates the key and the recovery code
    /// (<see cref="KeyResult.NewRecoveryCode"/> is then set, once). Throws <see cref="KeyUnavailableException"/> and changes nothing
    /// when the key cannot be read.
    /// </summary>
    public KeyResult LoadOrCreate()
    {
        if (File.Exists(_keyFile))
        {
            return new KeyResult(ReadKey(), null);
        }

        if (File.Exists(_databaseFile))
        {
            throw new KeyUnavailableException(
                "The shop database exists but its key file is missing. Nothing was changed. Restore the key with the recovery code.");
        }

        return CreateNewKey();
    }

    /// <summary>
    /// For a replacement PC: checks the typed recovery code against <c>recovery.wrap</c> and, if right, locks the key for this PC.
    /// A wrong or mistyped code throws <see cref="KeyUnavailableException"/> and writes nothing.
    /// </summary>
    public void RestoreFromRecoveryCode(string typedCode)
    {
        if (!RecoveryCode.TryParse(typedCode, out var secret))
        {
            throw new KeyUnavailableException("The recovery code is not valid. Check it for typing mistakes.");
        }

        if (!File.Exists(_wrapFile))
        {
            throw new KeyUnavailableException("The recovery file (recovery.wrap) was not found next to the database.");
        }

        WriteAtomically(_keyFile, _protector.Protect(Unlock(File.ReadAllBytes(_wrapFile), secret)));
    }

    /// <summary>The key locked with the recovery code. Every backup carries it, so the code alone opens the backup on another PC.</summary>
    public byte[] ReadLockedKey() => File.ReadAllBytes(_wrapFile);

    /// <summary>Opens the locked key of a backup with a typed recovery code. Nothing is written; a wrong code throws <see cref="KeyUnavailableException"/>.</summary>
    /// <returns>The key as text, ready for <see cref="ShopDatabase"/>.</returns>
    public static string UnlockKey(byte[] lockedKey, string typedCode) => RecoveryCode.TryParse(typedCode, out var secret)
        ? Convert.ToBase64String(Unlock(lockedKey, secret))
        : throw new KeyUnavailableException("The recovery code is not valid. Check it for typing mistakes.");

    /// <summary>True when a typed recovery code opens this shop.</summary>
    public bool IsRecoveryCode(string typedCode)
    {
        try
        {
            return File.Exists(_wrapFile) && UnlockKey(ReadLockedKey(), typedCode) == ReadKey();
        }
        catch (KeyUnavailableException)
        {
            return false;
        }
    }

    /// <summary>
    /// Makes a new recovery code for the same key. The old code stays the valid one until <see cref="ConfirmRecoveryCodeSaved"/>, so a crash
    /// or a closed window never leaves the shop with a code nobody wrote down. A code already waiting is given again.
    /// </summary>
    /// <returns>The code to write down.</returns>
    public string RenewRecoveryCode()
    {
        if (HasPendingRecoveryCode)
        {
            return ReadPendingRecoveryCode();
        }

        var secret = RecoveryCode.NewSecret();
        var code = RecoveryCode.Format(secret);
        WriteAtomically(_newWrapFile, RecoveryWrap.Wrap(Convert.FromBase64String(ReadKey()), secret));
        WriteAtomically(_pendingFile, _protector.Protect(Encoding.UTF8.GetBytes(code)));
        return code;
    }

    /// <summary>
    /// The owner has seen the code and confirms it is written down: a new code takes the place of the old one, and the stored copy is deleted.
    /// </summary>
    public void ConfirmRecoveryCodeSaved()
    {
        if (IsRenewingRecoveryCode)
        {
            WriteAtomically(_wrapFile, File.ReadAllBytes(_newWrapFile));
            File.Delete(_newWrapFile);
        }

        File.Delete(_pendingFile);
    }

    /// <summary>The recovery code still waiting to be shown to the owner, or null when there is none.</summary>
    public string ReadPendingRecoveryCode()
    {
        if (!File.Exists(_pendingFile))
        {
            return null;
        }

        try
        {
            return Encoding.UTF8.GetString(_protector.Unprotect(File.ReadAllBytes(_pendingFile)));
        }
        catch (CryptographicException ex)
        {
            throw new KeyUnavailableException("The pending recovery code cannot be read on this PC.", ex);
        }
    }

    private static byte[] Unlock(byte[] lockedKey, byte[] secret)
    {
        try
        {
            return RecoveryWrap.Unwrap(lockedKey, secret);
        }
        catch (CryptographicException ex)
        {
            throw new KeyUnavailableException("The recovery code does not match this database.", ex);
        }
    }

    private string ReadKey()
    {
        try
        {
            return Convert.ToBase64String(_protector.Unprotect(File.ReadAllBytes(_keyFile)));
        }
        catch (CryptographicException ex)
        {
            throw new KeyUnavailableException(
                "The key file cannot be read on this PC (damaged, or copied from another PC). Nothing was changed. Restore the key with the recovery code.", ex);
        }
    }

    private KeyResult CreateNewKey()
    {
        var key = new byte[32];
        using (var random = RandomNumberGenerator.Create())
        {
            random.GetBytes(key);
        }

        var secret = RecoveryCode.NewSecret();
        var code = RecoveryCode.Format(secret);

        // db.key is written last: its presence means "set up", so a crash half-way simply starts over.
        WriteAtomically(_wrapFile, RecoveryWrap.Wrap(key, secret));
        WriteAtomically(_pendingFile, _protector.Protect(Encoding.UTF8.GetBytes(code)));
        WriteAtomically(_keyFile, _protector.Protect(key));

        return new KeyResult(Convert.ToBase64String(key), code);
    }

    /// <summary>Writes to a temporary file then renames it, so a power cut never leaves a half-written key file.</summary>
    private static void WriteAtomically(string path, byte[] content)
    {
        var temporary = path + ".tmp";
        File.WriteAllBytes(temporary, content);
        if (File.Exists(path))
        {
            File.Replace(temporary, path, null);
        }
        else
        {
            File.Move(temporary, path);
        }
    }
}
