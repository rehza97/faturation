using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Facturation.App.Services.Client;
using Facturation.Contracts.Rpc;
using Facturation.Contracts.Shop;

namespace Facturation.Tests.Support;

/// <summary>A scripted <see cref="IServiceClient"/> for testing screens without a service. Every call is recorded.</summary>
public sealed class FakeServiceClient : IServiceClient
{
    public ConnectionState State { get; set; } = ConnectionState.Connected;

    public event Action StateChanged;

    public event Action<string> SessionLost;

    public Queue<ClientResult<HelloInfo>> Hellos { get; } = new();

    public ClientResult<HelloInfo> DefaultHello { get; set; } = ClientResult<HelloInfo>.Success(new HelloInfo { RpcVersion = 1, MinimumClientVersion = 1, FirstRunNeeded = false });

    public ClientResult FirstRunResult { get; set; } = ClientResult.Success();

    public ClientResult<SignInInfo> SignInResult { get; set; } = ClientResult<SignInInfo>.Success(new SignInInfo { Token = "t", UserId = "u-owner", Username = "boss", Role = "Owner" });

    public Queue<ClientResult<CommandInfo>> CommandResults { get; } = new();

    public ClientResult<UsersInfo> UsersResult { get; set; } = ClientResult<UsersInfo>.Success(new UsersInfo());

    public ClientResult<RecoveryCodeInfo> RecoveryResult { get; set; } = ClientResult<RecoveryCodeInfo>.Success(new RecoveryCodeInfo { Code = "AAAA-BBBB" });

    public ClientResult ConfirmResult { get; set; } = ClientResult.Success();

    public TaskCompletionSource<bool> HoldSignIn { get; set; }

    public int HelloCalls { get; private set; }

    public int SignInCalls { get; private set; }

    public int SignOutCalls { get; private set; }

    public int ConfirmCalls { get; private set; }

    public List<string> SignInAttempts { get; } = new();

    public (string Username, string Password, string Shop)? FirstRunArgs { get; private set; }

    public List<(Guid Id, string Name, string Payload, string Secret)> Commands { get; } = new();

    public void RaiseSessionLost(string code) => SessionLost?.Invoke(code);

    public void ChangeState(ConnectionState state)
    {
        State = state;
        StateChanged?.Invoke();
    }

    public Task<ClientResult<HelloInfo>> HelloAsync()
    {
        HelloCalls++;
        return Task.FromResult(Hellos.Count > 0 ? Hellos.Dequeue() : DefaultHello);
    }

    public Task<ClientResult> FirstRunAsync(string shopName, string ownerUsername, string ownerPassword)
    {
        FirstRunArgs = (ownerUsername, ownerPassword, shopName);
        return Task.FromResult(FirstRunResult);
    }

    public async Task<ClientResult<SignInInfo>> SignInAsync(string username, string secret)
    {
        SignInCalls++;
        SignInAttempts.Add(username + "/" + secret);
        if (HoldSignIn != null)
        {
            await HoldSignIn.Task;
        }

        return SignInResult;
    }

    public Task SignOutAsync()
    {
        SignOutCalls++;
        return Task.CompletedTask;
    }

    public TaskCompletionSource<bool> HoldCommand { get; set; }

    public async Task<ClientResult<CommandInfo>> SendCommandAsync(Guid commandId, string name, string payload, string secret = null)
    {
        Commands.Add((commandId, name, payload, secret));
        if (HoldCommand != null)
        {
            await HoldCommand.Task;
        }

        return CommandResults.Count > 0 ? CommandResults.Dequeue() : ClientResult<CommandInfo>.Success(new CommandInfo { ResultRef = "r" });
    }

    public ClientResult<ProductsInfo> ProductsResult { get; set; } = ClientResult<ProductsInfo>.Success(new ProductsInfo());

    public List<ListQuery> ProductQueries { get; } = new();

    /// <summary>When set, answers each product query itself (to imitate the service's paging and search); otherwise <see cref="ProductsResult"/> is returned.</summary>
    public Func<ListQuery, ClientResult<ProductsInfo>> ProductsHandler { get; set; }

    public Task<ClientResult<ProductsInfo>> ListProductsAsync(ListQuery query)
    {
        ProductQueries.Add(query);
        return Task.FromResult(ProductsHandler != null ? ProductsHandler(query) : ProductsResult);
    }

    public ClientResult<CustomersInfo> CustomersResult { get; set; } = ClientResult<CustomersInfo>.Success(new CustomersInfo());

    public List<ListQuery> CustomerQueries { get; } = new();

    /// <summary>When set, answers each customer query itself; otherwise <see cref="CustomersResult"/> is returned.</summary>
    public Func<ListQuery, ClientResult<CustomersInfo>> CustomersHandler { get; set; }

    public Task<ClientResult<CustomersInfo>> ListCustomersAsync(ListQuery query)
    {
        CustomerQueries.Add(query);
        return Task.FromResult(CustomersHandler != null ? CustomersHandler(query) : CustomersResult);
    }

    public ClientResult<InvoicesInfo> InvoicesResult { get; set; } = ClientResult<InvoicesInfo>.Success(new InvoicesInfo());

    public List<ListQuery> InvoiceQueries { get; } = new();

    public Task<ClientResult<InvoicesInfo>> ListInvoicesAsync(ListQuery query)
    {
        InvoiceQueries.Add(query);
        return Task.FromResult(InvoicesResult);
    }

    public Func<string, ClientResult<InvoiceDetail>> InvoiceHandler { get; set; } = id => ClientResult<InvoiceDetail>.Failure("not_found");

    public List<string> InvoiceReads { get; } = new();

    public Task<ClientResult<InvoiceDetail>> GetInvoiceAsync(string id)
    {
        InvoiceReads.Add(id);
        return Task.FromResult(InvoiceHandler(id));
    }

    /// <summary>Answers each preview. By default adds up price x quantity / 1000 with no tax, which is enough for screen tests.</summary>
    public Func<IssueInvoicePayload, ClientResult<InvoicePreview>> PreviewHandler { get; set; } = basket =>
    {
        var lines = basket.Lines.ConvertAll(l => l.UnitPriceMinor * l.QuantityScaled / 1000);
        return ClientResult<InvoicePreview>.Success(new InvoicePreview { LineTotalsMinor = lines, TotalMinor = lines.Sum() });
    };

    public List<IssueInvoicePayload> Previews { get; } = new();

    public Task<ClientResult<InvoicePreview>> PreviewInvoiceAsync(IssueInvoicePayload basket)
    {
        Previews.Add(basket);
        return Task.FromResult(PreviewHandler(basket));
    }

    public ClientResult<CashSessionInfo> CashSessionResult { get; set; } = ClientResult<CashSessionInfo>.Success(new CashSessionInfo());

    public Task<ClientResult<CashSessionInfo>> GetCashSessionAsync() => Task.FromResult(CashSessionResult);

    public ClientResult<CustomerBalanceInfo> BalanceResult { get; set; } = ClientResult<CustomerBalanceInfo>.Success(new CustomerBalanceInfo());

    public Task<ClientResult<CustomerBalanceInfo>> GetCustomerBalanceAsync(string customerId) => Task.FromResult(BalanceResult);

    public ClientResult<SettingsInfo> SettingsResult { get; set; } = ClientResult<SettingsInfo>.Success(new SettingsInfo());

    public Task<ClientResult<SettingsInfo>> GetSettingsAsync() => Task.FromResult(SettingsResult);

    public Queue<ClientResult<ShopChanges>> ShopResults { get; } = new();

    public Task<ClientResult<ShopChanges>> GetShopChangesAsync(ShopChangesQuery query) =>
        Task.FromResult(ShopResults.Count > 0 ? ShopResults.Dequeue() : ClientResult<ShopChanges>.Success(new ShopChanges()));

    public Task<ClientResult<PhotoContent>> GetPhotoAsync(string id) => Task.FromResult(ClientResult<PhotoContent>.Success(new PhotoContent { Jpeg = string.Empty }));

    public Task<ClientResult<UsersInfo>> ListUsersAsync() => Task.FromResult(UsersResult);

    public Task<ClientResult<RecoveryCodeInfo>> GetRecoveryCodeAsync() => Task.FromResult(RecoveryResult);

    public Task<ClientResult> ConfirmRecoverySavedAsync()
    {
        ConfirmCalls++;
        return Task.FromResult(ConfirmResult);
    }

    public ClientResult<BackupsInfo> BackupsResult { get; set; } = ClientResult<BackupsInfo>.Success(new BackupsInfo());

    public Task<ClientResult<BackupsInfo>> GetBackupsAsync() => Task.FromResult(BackupsResult);

    public Task<ClientResult<BackupTask>> StartBackupAsync() => Task.FromResult(ClientResult<BackupTask>.Failure(BackupErrors.Running));

    public Task<ClientResult<BackupTask>> StartRestoreAsync(StartRestoreBody body) => Task.FromResult(ClientResult<BackupTask>.Failure(BackupErrors.Running));

    public Task<ClientResult<BackupProgress>> GetBackupProgressAsync(BackupTask task) => Task.FromResult(ClientResult<BackupProgress>.Failure("not_found"));

    public Task<ClientResult> BackupCopiedAsync() => Task.FromResult(ClientResult.Success());
}
