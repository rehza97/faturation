using System;
using System.IO;
using System.IO.Pipes;
using System.Threading;
using System.Threading.Tasks;
using Facturation.Contracts.Rpc;
using Facturation.Contracts.Shop;
using Facturation.Platform.Ipc;

namespace Facturation.App.Services.Client;

/// <summary>
/// The real <see cref="IServiceClient"/>: talks to the service over the named pipe, one request at a time.
/// <list type="bullet">
/// <item>If the service cannot be reached, nothing was sent: the answer is <see cref="ClientErrors.ServiceUnreachable"/>.</item>
/// <item>If the connection breaks AFTER a request was sent, the client does not know whether it was saved. It reconnects and sends the
/// very same request text again, up to a few times; the service recognises the command id and answers from what it already saved.
/// If it never gets an answer the result is <see cref="ClientErrors.OutcomeUnknown"/> and the screen must not claim success or failure.</item>
/// <item>A request that gets no answer for a long time is given up on (the pipe is closed) rather than freezing the screen.</item>
/// </list>
/// </summary>
public sealed class PipeServiceClient : IServiceClient, IDisposable
{
    private readonly string _pipeName;
    private readonly TimeSpan[] _retryDelays;
    private readonly TimeSpan _answerTimeout;
    private readonly SemaphoreSlim _oneAtATime = new(1, 1);
    private NamedPipeClientStream _pipe;
    private string _token;
    private ConnectionState _state = ConnectionState.Connecting;

    /// <summary>Creates the client. Nothing connects until the first request.</summary>
    /// <param name="pipeName">The pipe to use (see <see cref="PipeNames"/>).</param>
    /// <param name="retryDelays">The waits between tries after a broken connection. Defaults to three tries: now, +0.3 s, +1 s.</param>
    /// <param name="answerTimeout">How long to wait for one answer. Defaults to 30 seconds.</param>
    public PipeServiceClient(string pipeName, TimeSpan[] retryDelays = null, TimeSpan? answerTimeout = null)
    {
        _pipeName = pipeName;
        _retryDelays = retryDelays ?? new[] { TimeSpan.FromMilliseconds(300), TimeSpan.FromSeconds(1) };
        _answerTimeout = answerTimeout ?? TimeSpan.FromSeconds(30);
    }

    /// <inheritdoc />
    public event Action StateChanged;

    /// <inheritdoc />
    public event Action<string> SessionLost;

    /// <inheritdoc />
    public ConnectionState State => _state;

    /// <inheritdoc />
    public Task<ClientResult<HelloInfo>> HelloAsync() => CallAsync<HelloInfo>(RpcOperations.Hello, null, useSession: false);

    /// <inheritdoc />
    public async Task<ClientResult> FirstRunAsync(FirstRunBody body) => await CallAsync(RpcOperations.FirstRun, body, useSession: false).ConfigureAwait(false);

    /// <inheritdoc />
    public Task<ClientResult<SignInNamesInfo>> ListSignInNamesAsync() => CallAsync<SignInNamesInfo>(RpcOperations.ListSignInNames, null, useSession: false);

    /// <inheritdoc />
    public async Task<ClientResult<SignInInfo>> SignInAsync(string username, string secret)
    {
        var result = await CallAsync<SignInInfo>(RpcOperations.SignIn, new SignInBody { Username = username, Secret = secret }, useSession: false);
        if (result.Ok)
        {
            _token = result.Value.Token;
        }

        return result;
    }

    /// <inheritdoc />
    public async Task SignOutAsync()
    {
        var token = _token;
        _token = null;
        if (token != null)
        {
            await CallAsync(RpcOperations.SignOut, null, useSession: true, tokenOverride: token);
        }
    }

    /// <inheritdoc />
    public Task<ClientResult<CommandInfo>> SendCommandAsync(Guid commandId, string name, string payload, string secret = null) =>
        CallAsync<CommandInfo>(RpcOperations.Command, new CommandBody { CommandId = commandId.ToString(), Name = name, Payload = payload, Secret = secret }, useSession: true, isChange: true);

    /// <inheritdoc />
    public Task<ClientResult<ProductsInfo>> ListProductsAsync(ListQuery query) => CallAsync<ProductsInfo>(RpcOperations.ListProducts, query, useSession: true);

    /// <inheritdoc />
    public Task<ClientResult<CustomersInfo>> ListCustomersAsync(ListQuery query) => CallAsync<CustomersInfo>(RpcOperations.ListCustomers, query, useSession: true);

    /// <inheritdoc />
    public Task<ClientResult<InvoicesInfo>> ListInvoicesAsync(ListQuery query) => CallAsync<InvoicesInfo>(RpcOperations.ListInvoices, query, useSession: true);

    /// <inheritdoc />
    public Task<ClientResult<InvoiceDetail>> GetInvoiceAsync(string id) =>
        CallAsync<InvoiceDetail>(RpcOperations.GetInvoice, new GetInvoiceQuery { Id = id }, useSession: true);

    /// <inheritdoc />
    public Task<ClientResult<InvoicePreview>> PreviewInvoiceAsync(IssueInvoicePayload basket) =>
        CallAsync<InvoicePreview>(RpcOperations.PreviewInvoice, basket, useSession: true);

    /// <inheritdoc />
    public Task<ClientResult<CashSessionInfo>> GetCashSessionAsync() => CallAsync<CashSessionInfo>(RpcOperations.GetCashSession, null, useSession: true);

    /// <inheritdoc />
    public Task<ClientResult<CustomerBalanceInfo>> GetCustomerBalanceAsync(string customerId) =>
        CallAsync<CustomerBalanceInfo>(RpcOperations.GetCustomerBalance, new GetCustomerBalanceQuery { Id = customerId }, useSession: true);

    /// <inheritdoc />
    public Task<ClientResult<SettingsInfo>> GetSettingsAsync() => CallAsync<SettingsInfo>(RpcOperations.GetSettings, null, useSession: true);

    /// <inheritdoc />
    public Task<ClientResult<ShopChanges>> GetShopChangesAsync(ShopChangesQuery query) => CallAsync<ShopChanges>(RpcOperations.GetShopChanges, query, useSession: true);

    /// <inheritdoc />
    public Task<ClientResult<PhotoContent>> GetPhotoAsync(string id) => CallAsync<PhotoContent>(RpcOperations.GetPhoto, new GetPhotoQuery { Id = id }, useSession: true);

    /// <inheritdoc />
    public Task<ClientResult<UsersInfo>> ListUsersAsync() => CallAsync<UsersInfo>(RpcOperations.ListUsers, null, useSession: true);

    /// <inheritdoc />
    public Task<ClientResult<RecoveryCodeInfo>> GetRecoveryCodeAsync() => CallAsync<RecoveryCodeInfo>(RpcOperations.GetRecoveryCode, null, useSession: true);

    /// <inheritdoc />
    public Task<ClientResult> ConfirmRecoverySavedAsync() => CallAsync(RpcOperations.ConfirmRecoverySaved, null, useSession: true);

    /// <inheritdoc />
    public Task<ClientResult<RecoveryCodeInfo>> RenewRecoveryCodeAsync(string secret) =>
        CallAsync<RecoveryCodeInfo>(RpcOperations.RenewRecoveryCode, new RenewRecoveryBody { Secret = secret }, useSession: true);

    /// <inheritdoc />
    public Task<ClientResult<OwnerResetInfo>> ResetOwnerSecretAsync(ResetOwnerSecretBody body) => CallAsync<OwnerResetInfo>(RpcOperations.ResetOwnerSecret, body, useSession: false);

    /// <inheritdoc />
    public Task<ClientResult<BackupsInfo>> GetBackupsAsync() => CallAsync<BackupsInfo>(RpcOperations.GetBackups, null, useSession: true);

    /// <inheritdoc />
    public Task<ClientResult<BackupTask>> StartBackupAsync() => CallAsync<BackupTask>(RpcOperations.StartBackup, null, useSession: true);

    /// <inheritdoc />
    public Task<ClientResult<BackupTask>> StartRestoreAsync(StartRestoreBody body) => CallAsync<BackupTask>(RpcOperations.StartRestore, body, useSession: true);

    /// <inheritdoc />
    public Task<ClientResult<BackupProgress>> GetBackupProgressAsync(BackupTask task) => CallAsync<BackupProgress>(RpcOperations.GetBackupProgress, task, useSession: false);

    /// <inheritdoc />
    public Task<ClientResult> BackupCopiedAsync() => CallAsync(RpcOperations.BackupCopied, null, useSession: true);

    /// <inheritdoc />
    public Task<ClientResult<LicenceInfo>> GetLicenceAsync() => CallAsync<LicenceInfo>(RpcOperations.GetLicence, null, useSession: true);

    /// <inheritdoc />
    public Task<ClientResult<LicenceInfo>> ActivateLicenceAsync(ActivateLicenceBody body) => CallAsync<LicenceInfo>(RpcOperations.ActivateLicence, body, useSession: true);

    /// <inheritdoc />
    public Task<ClientResult<LicenceInfo>> CheckLicenceAsync() => CallAsync<LicenceInfo>(RpcOperations.CheckLicence, null, useSession: true);

    /// <inheritdoc />
    public Task<ClientResult<LicenceInfo>> ReleaseLicenceAsync() => CallAsync<LicenceInfo>(RpcOperations.ReleaseLicence, null, useSession: true);

    /// <inheritdoc />
    public Task<ClientResult<UpdateInfo>> GetUpdateAsync() => CallAsync<UpdateInfo>(RpcOperations.GetUpdate, null, useSession: true);

    /// <inheritdoc />
    public Task<ClientResult<UpdateInfo>> CheckUpdateAsync() => CallAsync<UpdateInfo>(RpcOperations.CheckUpdate, null, useSession: true);

    /// <inheritdoc />
    public Task<ClientResult<UpdateInfo>> InstallUpdateAsync() => CallAsync<UpdateInfo>(RpcOperations.InstallUpdate, null, useSession: true);

    /// <inheritdoc />
    public void Dispose()
    {
        ClosePipe();
        _oneAtATime.Dispose();
    }

    private async Task<ClientResult<T>> CallAsync<T>(string operation, object body, bool useSession, bool isChange = false)
        where T : class
    {
        var result = await CallAsync(operation, body, useSession, isChange);
        if (!result.Ok)
        {
            return ClientResult<T>.Failure(result.ErrorCode, result.RetryAfterMinutes, result.RawBody);
        }

        return ClientResult<T>.Success(string.IsNullOrEmpty(result.RawBody) ? null : WireJson.Read<T>(result.RawBody));
    }

    private async Task<ClientResult> CallAsync(string operation, object body, bool useSession, bool isChange = false, string tokenOverride = null)
    {
        var request = WireJson.Write(new RpcRequest
        {
            RpcVersion = Facturation.Contracts.Rpc.RpcVersion.Current,
            Operation = operation,
            SessionToken = tokenOverride ?? (useSession ? _token : null),
            Body = body == null ? null : WireJson.Write(body),
        });

        await _oneAtATime.WaitAsync().ConfigureAwait(false);
        try
        {
            return await ExchangeWithRetriesAsync(request, isChange).ConfigureAwait(false);
        }
        finally
        {
            _oneAtATime.Release();
        }
    }

    /// <summary>Sends the SAME request text on every try, so a retried change keeps its command id and the service can recognise it.</summary>
    private async Task<ClientResult> ExchangeWithRetriesAsync(string request, bool isChange)
    {
        var sent = false; // true once some try may have reached the service
        for (var attempt = 0; ; attempt++)
        {
            var progress = new Progress();
            try
            {
                var answer = await ExchangeOnceAsync(request, progress).ConfigureAwait(false);
                SetState(ConnectionState.Connected);
                return ToResult(answer);
            }
            catch (Exception ex) when (ex is IOException || ex is TimeoutException || ex is ObjectDisposedException || ex is UnauthorizedAccessException)
            {
                ClosePipe();
                sent |= progress.Sent;
                if (attempt >= _retryDelays.Length)
                {
                    break;
                }

                if (isChange && sent)
                {
                    SetState(ConnectionState.OutcomeUnknown);
                }

                await Task.Delay(_retryDelays[attempt]).ConfigureAwait(false);
            }
        }

        if (isChange && sent)
        {
            SetState(ConnectionState.OutcomeUnknown);
            return ClientResult.Failure(ClientErrors.OutcomeUnknown);
        }

        SetState(ConnectionState.Disconnected);
        return ClientResult.Failure(ClientErrors.ServiceUnreachable);
    }

    private async Task<RpcResponse> ExchangeOnceAsync(string request, Progress progress)
    {
        var work = Task.Run(() =>
        {
            var pipe = _pipe;
            if (pipe == null || !pipe.IsConnected)
            {
                ClosePipe();
                var fresh = new NamedPipeClientStream(".", _pipeName, PipeDirection.InOut);
                try
                {
                    fresh.Connect(500); // a local pipe is there or it is not; do not make the cashier wait
                }
                catch
                {
                    fresh.Dispose();
                    throw;
                }

                _pipe = pipe = fresh;
            }

            progress.Sent = true; // from here on the service may have received it
            MessageFraming.Write(pipe, request);
            var text = MessageFraming.Read(pipe);
            if (text == null)
            {
                throw new IOException("The service closed the connection.");
            }

            return WireJson.Read<RpcResponse>(text);
        });

        var finished = await Task.WhenAny(work, Task.Delay(_answerTimeout)).ConfigureAwait(false);
        if (finished != work)
        {
            ClosePipe(); // makes the blocked read fail; the abandoned task then ends by itself
            _ = work.ContinueWith(t => t.Exception, TaskContinuationOptions.OnlyOnFaulted);
            throw new TimeoutException("The service did not answer in time.");
        }

        return await work.ConfigureAwait(false);
    }

    private ClientResult ToResult(RpcResponse response)
    {
        if (response.Ok)
        {
            return ClientResult.Success(response.Body);
        }

        if (response.ErrorCode == RpcErrors.SessionInvalid || response.ErrorCode == RpcErrors.SessionExpired || response.ErrorCode == RpcErrors.UserDisabled)
        {
            _token = null;
            SessionLost?.Invoke(response.ErrorCode);
        }

        return ClientResult.Failure(response.ErrorCode, response.RetryAfterMinutes, response.Body);
    }

    private void ClosePipe()
    {
        var pipe = _pipe;
        _pipe = null;
        pipe?.Dispose();
    }

    private void SetState(ConnectionState state)
    {
        if (_state != state)
        {
            _state = state;
            StateChanged?.Invoke();
        }
    }

    /// <summary>Remembers whether a try got as far as sending.</summary>
    private sealed class Progress
    {
        public bool Sent { get; set; }
    }
}
