namespace Facturation.Contracts.Rpc;

/// <summary>Everything a screen can ask the service to do. The service refuses any other name (a fixed list, not open-ended).</summary>
public static class RpcOperations
{
    /// <summary>Greeting: versions and whether the first-run setup is needed. Needs no sign-in.</summary>
    public const string Hello = "Hello";

    /// <summary>Creates the shop and its owner on a brand-new installation. Needs no sign-in, works once.</summary>
    public const string FirstRun = "FirstRun";

    /// <summary>The names the sign-in screen offers. Needs no sign-in: names are not secrets in a shop (ADR 0012). Answer: <see cref="SignInNamesInfo"/>.</summary>
    public const string ListSignInNames = "ListSignInNames";

    /// <summary>Checks a name and a password or PIN and starts a session.</summary>
    public const string SignIn = "SignIn";

    /// <summary>Ends the session.</summary>
    public const string SignOut = "SignOut";

    /// <summary>Runs one change to shop data (it goes through the safe-save gate).</summary>
    public const string Command = "Command";

    /// <summary>Lists the users. Owner only.</summary>
    public const string ListUsers = "ListUsers";

    /// <summary>Shows the recovery code that has not been confirmed as saved yet. Owner only.</summary>
    public const string GetRecoveryCode = "GetRecoveryCode";

    /// <summary>The owner confirms the recovery code was written down; the service forgets its stored copy. Owner only.</summary>
    public const string ConfirmRecoverySaved = "ConfirmRecoverySaved";

    /// <summary>Makes a new recovery code; the old one stays valid until the new one is confirmed as saved. Owner only. Body: <see cref="RenewRecoveryBody"/>. Answer: <see cref="RecoveryCodeInfo"/>.</summary>
    public const string RenewRecoveryCode = "RenewRecoveryCode";

    /// <summary>An owner who forgot the password chooses another one with the recovery code. Needs no sign-in. Body: <see cref="ResetOwnerSecretBody"/>. Answer: <see cref="OwnerResetInfo"/>.</summary>
    public const string ResetOwnerSecret = "ResetOwnerSecret";

    /// <summary>Lists the products with their stock on hand. Any signed-in role.</summary>
    public const string ListProducts = "ListProducts";

    /// <summary>Lists the customers. Any signed-in role; the private notes are filled only for a manager or the owner.</summary>
    public const string ListCustomers = "ListCustomers";

    /// <summary>One page of invoices, newest first. Body: <see cref="ListQuery"/>. Answer: <see cref="InvoicesInfo"/>.</summary>
    public const string ListInvoices = "ListInvoices";

    /// <summary>What a basket would come to, without saving anything. Body: <see cref="IssueInvoicePayload"/> (lines only). Answer: <see cref="InvoicePreview"/>.</summary>
    public const string PreviewInvoice = "PreviewInvoice";

    /// <summary>One invoice with its lines. Body: <see cref="GetInvoiceQuery"/>. Answer: <see cref="InvoiceDetail"/>.</summary>
    public const string GetInvoice = "GetInvoice";

    /// <summary>The open cash drawer session, if any. No body. Answer: <see cref="CashSessionInfo"/>.</summary>
    public const string GetCashSession = "GetCashSession";

    /// <summary>What a customer owes. Body: <see cref="GetCustomerBalanceQuery"/>. Answer: <see cref="CustomerBalanceInfo"/>.</summary>
    public const string GetCustomerBalance = "GetCustomerBalance";

    /// <summary>Reads what changed in the shop since the last time (any signed-in role).</summary>
    public const string GetShopChanges = "GetShopChanges";

    /// <summary>The picture of one photo of returned or damaged goods (any signed-in role). Body: <see cref="Shop.GetPhotoQuery"/>. Answer: <see cref="Shop.PhotoContent"/>.</summary>
    public const string GetPhoto = "GetPhoto";

    /// <summary>The shop's saved settings. Any signed-in role. No body. Answer: <see cref="SettingsInfo"/>.</summary>
    public const string GetSettings = "GetSettings";

    /// <summary>The backups kept on this PC. Owner only, or anyone while no shop exists yet. Answer: <see cref="BackupsInfo"/>.</summary>
    public const string GetBackups = "GetBackups";

    /// <summary>Starts a backup. Owner only. Answer: <see cref="BackupTask"/>.</summary>
    public const string StartBackup = "StartBackup";

    /// <summary>Says that a backup was copied to a USB key or another folder. Owner only.</summary>
    public const string BackupCopied = "BackupCopied";

    /// <summary>Starts to restore a backup. Owner only, or anyone while no shop exists yet. Body: <see cref="StartRestoreBody"/>. Answer: <see cref="BackupTask"/>.</summary>
    public const string StartRestore = "StartRestore";

    /// <summary>How far a backup or restore is. Needs no sign-in, because a restore ends every session; it tells nothing without the identifier. Body: <see cref="BackupTask"/>. Answer: <see cref="BackupProgress"/>.</summary>
    public const string GetBackupProgress = "GetBackupProgress";

    /// <summary>The licence of this PC. Any signed-in role. Answer: <see cref="LicenceInfo"/>.</summary>
    public const string GetLicence = "GetLicence";

    /// <summary>Activates this PC with a key. Owner only. Body: <see cref="ActivateLicenceBody"/>. Answer: <see cref="LicenceInfo"/>.</summary>
    public const string ActivateLicence = "ActivateLicence";

    /// <summary>Asks the server about the licence now. Owner only. Answer: <see cref="LicenceInfo"/>.</summary>
    public const string CheckLicence = "CheckLicence";

    /// <summary>Gives the place of this PC back, to activate another one. Owner only. Answer: <see cref="LicenceInfo"/>.</summary>
    public const string ReleaseLicence = "ReleaseLicence";

    /// <summary>What is known about updates. Owner only. Answer: <see cref="UpdateInfo"/>.</summary>
    public const string GetUpdate = "GetUpdate";

    /// <summary>Asks the server for an update now. Owner only. Answer: <see cref="UpdateInfo"/>.</summary>
    public const string CheckUpdate = "CheckUpdate";

    /// <summary>Installs the update that was found. Owner only. Answer: <see cref="UpdateInfo"/>.</summary>
    public const string InstallUpdate = "InstallUpdate";
}
