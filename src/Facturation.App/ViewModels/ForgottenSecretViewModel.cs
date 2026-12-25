using System;
using System.Threading.Tasks;
using Facturation.App.Resources;
using Facturation.App.Services.Client;
using Facturation.Contracts.Rpc;

namespace Facturation.App.ViewModels;

/// <summary>
/// The way back for an owner who forgot the password: the recovery code from the paper and a new password. The own name
/// may be forgotten too: the service then gives it back. Anybody else asks the owner.
/// </summary>
public sealed class ForgottenSecretViewModel : SecretFormViewModel
{
    private readonly IServiceClient _client;
    private readonly Action<string, string> _back;

    /// <summary>Creates the form.</summary>
    /// <param name="client">The link to the service.</param>
    /// <param name="back">Goes back to the sign-in screen, with a text to show and the name to fill in, or nulls.</param>
    public ForgottenSecretViewModel(IServiceClient client, Action<string, string> back)
        : base("Forgot.Title", "Forgot.Body", "Forgot.Code", "Forgot.Username")
    {
        _client = client;
        _back = back;
    }

    /// <inheritdoc />
    protected override async Task SendAsync()
    {
        var result = await _client.ResetOwnerSecretAsync(new ResetOwnerSecretBody { RecoveryCode = Proof, Username = Username.Trim(), NewSecret = NewSecret });
        if (result.Ok)
        {
            _back(Texts.Format("Forgot.Done", result.Value.Username), result.Value.Username);
        }
        else
        {
            Message = ErrorTexts.For(result);
        }
    }

    /// <inheritdoc />
    protected override Task CancelAsync()
    {
        _back(null, null);
        return Task.CompletedTask;
    }
}
