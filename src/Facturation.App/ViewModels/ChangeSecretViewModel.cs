using System;
using System.Threading.Tasks;
using Facturation.App.Resources;
using Facturation.App.Services.Client;
using Facturation.Contracts.Rpc;
using Facturation.Platform.Ipc;

namespace Facturation.App.ViewModels;

/// <summary>
/// Somebody chooses another password or PIN for the own account: because they want to, or because the owner gave them one that must be replaced
/// before anything else.
/// </summary>
public sealed class ChangeSecretViewModel : SecretFormViewModel
{
    private readonly SafeCommandSender _sender;
    private readonly Func<Task> _done;
    private readonly Func<string, Task> _leave;

    /// <summary>Creates the form.</summary>
    /// <param name="client">The link to the service.</param>
    /// <param name="isForced">True when the owner chose the secret in use.</param>
    /// <param name="done">What comes after the change.</param>
    /// <param name="leave">What comes when it is given up. The text is set when the session ended, for example because of too many wrong answers.</param>
    public ChangeSecretViewModel(IServiceClient client, bool isForced, Func<Task> done, Func<string, Task> leave)
        : base("Secret.Title", isForced ? "Secret.Forced" : "Secret.Body", "Secret.Current")
    {
        _sender = new SafeCommandSender(client);
        _done = done;
        _leave = leave;
    }

    /// <inheritdoc />
    protected override async Task SendAsync()
    {
        var secret = WireJson.Write(new { current = Proof, @new = NewSecret });
        var result = await _sender.SendAsync("ChangePassword", "{}", secret);
        if (result.Ok)
        {
            await _done();
        }
        else if (result.ErrorCode is RpcErrors.AccountLocked or RpcErrors.SessionInvalid or RpcErrors.SessionExpired or RpcErrors.UserDisabled)
        {
            await _leave(ErrorTexts.For(result));
        }
        else
        {
            Message = result.ErrorCode == RpcErrors.InvalidCredentials ? Texts.Get("Secret.WrongCurrent") : ErrorTexts.For(result);
        }
    }

    /// <inheritdoc />
    protected override Task CancelAsync() => _leave(null);
}
