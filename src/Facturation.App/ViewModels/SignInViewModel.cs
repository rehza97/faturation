using System;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using Facturation.App.Resources;
using Facturation.App.Services.Client;
using Facturation.Contracts.Rpc;

namespace Facturation.App.ViewModels;

/// <summary>The sign-in screen: a name, typed or chosen in the list, and a password or PIN. The screen shows one calm message per failure and never says which half was wrong.</summary>
public sealed class SignInViewModel : ViewModelBase
{
    private readonly IServiceClient _client;
    private readonly Func<SignInInfo, Task> _signedIn;
    private string _username = string.Empty;
    private string _secret = string.Empty;
    private string _message;

    /// <summary>Creates the screen. <paramref name="signedIn"/> is called with the session when sign-in works.</summary>
    /// <param name="client">The link to the service.</param>
    /// <param name="signedIn">What happens next (the shell shows the next screen).</param>
    /// <param name="message">A first message to show, for example "your session expired".</param>
    /// <param name="forgotten">Opens the form for an owner who forgot the password; null leaves the link out of use.</param>
    /// <param name="username">The name already filled in, or null.</param>
    public SignInViewModel(IServiceClient client, Func<SignInInfo, Task> signedIn, string message = null, Action forgotten = null, string username = null)
    {
        _client = client;
        _signedIn = signedIn;
        _message = message;
        _username = username ?? string.Empty;
        SignInCommand = new AsyncRelayCommand(_ => SignInAsync(), _ => Username.Trim().Length > 0 && Secret.Length > 0);
        ForgottenCommand = new AsyncRelayCommand(
            _ =>
            {
                forgotten();
                return Task.CompletedTask;
            },
            _ => forgotten != null);
    }

    /// <summary>Raised after a failed attempt so the view can empty the password box.</summary>
    public event Action ClearSecretRequested;

    /// <summary>The names offered in the list. Empty until <see cref="LoadNamesAsync"/> has an answer.</summary>
    public ObservableCollection<string> Names { get; } = new();

    /// <summary>The user name, typed or chosen.</summary>
    public string Username
    {
        get => _username;
        set
        {
            if (Set(ref _username, value ?? string.Empty))
            {
                SignInCommand.Refresh();
            }
        }
    }

    /// <summary>The typed password or PIN. Set by the view from its password box; never stored anywhere but here, briefly.</summary>
    public string Secret
    {
        get => _secret;
        set
        {
            if (Set(ref _secret, value ?? string.Empty))
            {
                SignInCommand.Refresh();
            }
        }
    }

    /// <summary>The message under the form (an error, or a notice), or null.</summary>
    public string Message
    {
        get => _message;
        private set => Set(ref _message, value);
    }

    /// <summary>The button.</summary>
    public AsyncRelayCommand SignInCommand { get; }

    /// <summary>"Mot de passe oublié ?".</summary>
    public AsyncRelayCommand ForgottenCommand { get; }

    /// <summary>Fills the list of names. Without an answer the list stays empty and the name can still be typed.</summary>
    public async Task LoadNamesAsync()
    {
        var result = await _client.ListSignInNamesAsync();
        if (!result.Ok)
        {
            return;
        }

        Names.Clear();
        foreach (var name in result.Value.Names)
        {
            Names.Add(name);
        }
    }

    private async Task SignInAsync()
    {
        Message = Texts.Get("Working");
        var result = await _client.SignInAsync(Username.Trim(), Secret);
        Secret = string.Empty;
        ClearSecretRequested?.Invoke();
        if (!result.Ok)
        {
            Message = ErrorTexts.For(result);
            return;
        }

        Message = null;
        await _signedIn(result.Value);
    }
}
