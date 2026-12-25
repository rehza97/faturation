using System;
using System.Threading.Tasks;
using Facturation.App.Resources;
using Facturation.App.Services.Client;

namespace Facturation.App.ViewModels;

/// <summary>
/// Shows the recovery code once and does not let the owner go further until they say they wrote it down. If the app is closed before
/// that, the service still holds the code and this screen appears again at the next owner sign-in.
/// </summary>
public sealed class RecoveryCodeViewModel : ViewModelBase
{
    private readonly IServiceClient _client;
    private readonly Func<Task> _done;
    private string _code = string.Empty;
    private string _note = string.Empty;
    private bool _confirmed;
    private string _message;

    /// <summary>Creates the screen. <paramref name="done"/> is called once the service has been told the code is saved.</summary>
    public RecoveryCodeViewModel(IServiceClient client, Func<Task> done)
    {
        _client = client;
        _done = done;
        ContinueCommand = new AsyncRelayCommand(_ => ContinueAsync(), _ => Confirmed && Code.Length > 0);
    }

    /// <summary>The code to write down. Empty until <see cref="LoadAsync"/> has fetched it.</summary>
    public string Code
    {
        get => _code;
        private set
        {
            if (Set(ref _code, value ?? string.Empty))
            {
                ContinueCommand.Refresh();
            }
        }
    }

    /// <summary>For a code that replaces another one: older backups still need the old one. Empty for the first code.</summary>
    public string Note
    {
        get => _note;
        private set => Set(ref _note, value);
    }

    /// <summary>The "I wrote it down" tick box.</summary>
    public bool Confirmed
    {
        get => _confirmed;
        set
        {
            if (Set(ref _confirmed, value))
            {
                ContinueCommand.Refresh();
            }
        }
    }

    /// <summary>A message when something went wrong, or null.</summary>
    public string Message
    {
        get => _message;
        private set => Set(ref _message, value);
    }

    /// <summary>The "Continuer" button: enabled only after the tick box.</summary>
    public AsyncRelayCommand ContinueCommand { get; }

    /// <summary>Fetches the code from the service.</summary>
    public async Task LoadAsync()
    {
        var result = await _client.GetRecoveryCodeAsync();
        if (result.Ok)
        {
            Code = result.Value.Code;
            Note = result.Value.IsRenewal ? Texts.Get("Recovery.OldBackups") : string.Empty;
        }
        else if (result.ErrorCode == "no_recovery_code_pending")
        {
            await _done(); // already confirmed (for example from another window): nothing to show
        }
        else
        {
            Message = ErrorTexts.For(result);
        }
    }

    private async Task ContinueAsync()
    {
        var result = await _client.ConfirmRecoverySavedAsync();
        if (!result.Ok)
        {
            Message = ErrorTexts.For(result);
            return;
        }

        Code = string.Empty; // the code leaves the screen's memory as soon as it is confirmed
        await _done();
    }
}
