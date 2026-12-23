using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Facturation.App.Services.Client;
using Facturation.Contracts.Rpc;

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

    public Task<ClientResult<ProductsInfo>> ListProductsAsync() => Task.FromResult(ProductsResult);

    public ClientResult<CustomersInfo> CustomersResult { get; set; } = ClientResult<CustomersInfo>.Success(new CustomersInfo());

    public Task<ClientResult<CustomersInfo>> ListCustomersAsync() => Task.FromResult(CustomersResult);

    public Task<ClientResult<UsersInfo>> ListUsersAsync() => Task.FromResult(UsersResult);

    public Task<ClientResult<RecoveryCodeInfo>> GetRecoveryCodeAsync() => Task.FromResult(RecoveryResult);

    public Task<ClientResult> ConfirmRecoverySavedAsync()
    {
        ConfirmCalls++;
        return Task.FromResult(ConfirmResult);
    }
}
