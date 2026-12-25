using System;
using System.Threading.Tasks;
using Facturation.Contracts.Rpc;
using Facturation.Contracts.Shop;

namespace Facturation.App.Services.Client;

/// <summary>
/// Everything a screen can ask of the service. View-models only know this interface, so tests give them a fake and the real one
/// (<see cref="PipeServiceClient"/>) can change without touching any screen. Every method returns a result; none throws for a refusal or a lost connection.
/// </summary>
public interface IServiceClient
{
    /// <summary>Raised when <see cref="State"/> changes. May be raised on any thread.</summary>
    event Action StateChanged;

    /// <summary>Raised when the service says the session is gone (signed out elsewhere, idle too long, user deactivated, service restarted).</summary>
    event Action<string> SessionLost;

    /// <summary>The current state of the link.</summary>
    ConnectionState State { get; }

    /// <summary>Greets the service: versions, and whether first-run setup is needed.</summary>
    Task<ClientResult<HelloInfo>> HelloAsync();

    /// <summary>Creates the shop and its owner on a new installation.</summary>
    Task<ClientResult> FirstRunAsync(FirstRunBody body);

    /// <summary>Reads the names the sign-in screen offers.</summary>
    Task<ClientResult<SignInNamesInfo>> ListSignInNamesAsync();

    /// <summary>Signs in; the client remembers the session for the following requests.</summary>
    Task<ClientResult<SignInInfo>> SignInAsync(string username, string secret);

    /// <summary>Ends the session. Always forgets it locally, even if the service cannot be reached.</summary>
    Task SignOutAsync();

    /// <summary>
    /// Sends one change. <paramref name="commandId"/> is chosen by the caller when the person acts and must be passed UNCHANGED when the
    /// same action is retried after <see cref="ClientErrors.OutcomeUnknown"/>: the service then answers from what it already saved.
    /// </summary>
    Task<ClientResult<CommandInfo>> SendCommandAsync(Guid commandId, string name, string payload, string secret = null);

    /// <summary>Lists one page of the products matching the search, with their stock on hand (any signed-in role).</summary>
    Task<ClientResult<ProductsInfo>> ListProductsAsync(ListQuery query);

    /// <summary>Lists one page of the customers matching the search (any signed-in role; the private notes come back only for a manager or the owner).</summary>
    Task<ClientResult<CustomersInfo>> ListCustomersAsync(ListQuery query);

    /// <summary>Lists one page of invoices, newest first (any signed-in role).</summary>
    Task<ClientResult<InvoicesInfo>> ListInvoicesAsync(ListQuery query);

    /// <summary>Reads one invoice with its lines (any signed-in role).</summary>
    Task<ClientResult<InvoiceDetail>> GetInvoiceAsync(string id);

    /// <summary>Asks what a basket would come to. Nothing is saved (any signed-in role).</summary>
    Task<ClientResult<InvoicePreview>> PreviewInvoiceAsync(IssueInvoicePayload basket);

    /// <summary>Reads the open cash drawer session, if there is one (any signed-in role).</summary>
    Task<ClientResult<CashSessionInfo>> GetCashSessionAsync();

    /// <summary>Reads what a customer owes the shop (any signed-in role).</summary>
    Task<ClientResult<CustomerBalanceInfo>> GetCustomerBalanceAsync(string customerId);

    /// <summary>Reads the shop's saved settings (any signed-in role).</summary>
    Task<ClientResult<SettingsInfo>> GetSettingsAsync();

    /// <summary>Reads what changed in the shop since the given place (any signed-in role). Ask again with the returned place while there is more.</summary>
    Task<ClientResult<ShopChanges>> GetShopChangesAsync(ShopChangesQuery query);

    /// <summary>Reads one picture of returned or damaged goods (any signed-in role).</summary>
    Task<ClientResult<PhotoContent>> GetPhotoAsync(string id);

    /// <summary>Lists the shop's users (owner only).</summary>
    Task<ClientResult<UsersInfo>> ListUsersAsync();

    /// <summary>Reads the recovery code waiting to be written down (owner only).</summary>
    Task<ClientResult<RecoveryCodeInfo>> GetRecoveryCodeAsync();

    /// <summary>Tells the service the recovery code was written down (owner only).</summary>
    Task<ClientResult> ConfirmRecoverySavedAsync();

    /// <summary>Makes a new recovery code (owner only; the own password is typed again).</summary>
    Task<ClientResult<RecoveryCodeInfo>> RenewRecoveryCodeAsync(string secret);

    /// <summary>Gives an owner who forgot the password another one, with the recovery code. Needs no sign-in. The answer holds the owner's name.</summary>
    Task<ClientResult<OwnerResetInfo>> ResetOwnerSecretAsync(ResetOwnerSecretBody body);

    /// <summary>Reads the backups kept on this PC (owner only, or anyone before the shop exists).</summary>
    Task<ClientResult<BackupsInfo>> GetBackupsAsync();

    /// <summary>Starts a backup (owner only).</summary>
    Task<ClientResult<BackupTask>> StartBackupAsync();

    /// <summary>Starts to restore a backup (owner only, or anyone before the shop exists).</summary>
    Task<ClientResult<BackupTask>> StartRestoreAsync(StartRestoreBody body);

    /// <summary>Asks how far a backup or restore is.</summary>
    Task<ClientResult<BackupProgress>> GetBackupProgressAsync(BackupTask task);

    /// <summary>Tells the service that a backup was copied elsewhere (owner only).</summary>
    Task<ClientResult> BackupCopiedAsync();

    /// <summary>Reads the licence of this PC (any signed-in role).</summary>
    Task<ClientResult<LicenceInfo>> GetLicenceAsync();

    /// <summary>Activates this PC with a key (owner only).</summary>
    Task<ClientResult<LicenceInfo>> ActivateLicenceAsync(ActivateLicenceBody body);

    /// <summary>Has the server confirm the licence now (owner only).</summary>
    Task<ClientResult<LicenceInfo>> CheckLicenceAsync();

    /// <summary>Gives the place of this PC back (owner only).</summary>
    Task<ClientResult<LicenceInfo>> ReleaseLicenceAsync();

    /// <summary>Reads what is known about updates (owner only).</summary>
    Task<ClientResult<UpdateInfo>> GetUpdateAsync();

    /// <summary>Asks the server for an update now (owner only).</summary>
    Task<ClientResult<UpdateInfo>> CheckUpdateAsync();

    /// <summary>Starts to install the update that was found (owner only).</summary>
    Task<ClientResult<UpdateInfo>> InstallUpdateAsync();
}
