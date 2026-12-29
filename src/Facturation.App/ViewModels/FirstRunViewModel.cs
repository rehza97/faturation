using System;
using System.Threading.Tasks;
using Facturation.App.Resources;
using Facturation.App.Services.Client;
using Facturation.Contracts.Rpc;

namespace Facturation.App.ViewModels;

/// <summary>
/// The first screen after the activation of a new installation: the shop's name and the owner's account. When it works the owner is signed in at once,
/// so the next thing they see is the recovery code. The service checks the names and the password rules; this screen only checks that
/// the two typed passwords match.
/// </summary>
public sealed class FirstRunViewModel : ViewModelBase
{
    private readonly IServiceClient _client;
    private readonly Func<SignInInfo, Task> _signedIn;
    private readonly Func<Task> _alreadySetUp;
    private string _shopName = string.Empty;
    private string _ownerUsername = string.Empty;
    private string _password = string.Empty;
    private string _passwordConfirm = string.Empty;
    private string _message;
    private bool _isSmallShop = true;

    /// <summary>Creates the screen.</summary>
    /// <param name="client">The link to the service.</param>
    /// <param name="signedIn">Called with the owner's session once the shop exists and the owner is signed in.</param>
    /// <param name="alreadySetUp">Called if the service says the shop already exists (for example another window finished first).</param>
    public FirstRunViewModel(IServiceClient client, Func<SignInInfo, Task> signedIn, Func<Task> alreadySetUp)
    {
        _client = client;
        _signedIn = signedIn;
        _alreadySetUp = alreadySetUp;
        CreateCommand = new AsyncRelayCommand(_ => CreateAsync(), _ => ShopName.Trim().Length > 0 && OwnerUsername.Trim().Length > 0 && Password.Length > 0);
    }

    /// <summary>Raised when the password boxes must be emptied.</summary>
    public event Action ClearSecretsRequested;

    /// <summary>The shop's name.</summary>
    public string ShopName
    {
        get => _shopName;
        set => Change(ref _shopName, value);
    }

    /// <summary>The owner's sign-in name.</summary>
    public string OwnerUsername
    {
        get => _ownerUsername;
        set => Change(ref _ownerUsername, value);
    }

    /// <summary>The owner's password, set by the view from its password box.</summary>
    public string Password
    {
        get => _password;
        set => Change(ref _password, value);
    }

    /// <summary>The password typed a second time.</summary>
    public string PasswordConfirm
    {
        get => _passwordConfirm;
        set => Change(ref _passwordConfirm, value);
    }

    /// <summary>True for a small shop with people passing by, false for one that works with delivery notes and invoices.</summary>
    public bool IsSmallShop
    {
        get => _isSmallShop;
        set => Set(ref _isSmallShop, value);
    }

    /// <summary>The message under the form, or null.</summary>
    public string Message
    {
        get => _message;
        private set => Set(ref _message, value);
    }

    /// <summary>The "Créer" button.</summary>
    public AsyncRelayCommand CreateCommand { get; }

    private void Change(ref string field, string value, [System.Runtime.CompilerServices.CallerMemberName] string name = null)
    {
        if (Set(ref field, value ?? string.Empty, name))
        {
            CreateCommand.Refresh();
        }
    }

    private async Task CreateAsync()
    {
        if (Password != PasswordConfirm)
        {
            Message = ErrorTexts.For("passwords_mismatch");
            return;
        }

        Message = Texts.Get("Working");
        var username = OwnerUsername.Trim();
        var created = await _client.FirstRunAsync(new FirstRunBody { ShopName = ShopName.Trim(), OwnerUsername = username, OwnerPassword = Password, IsSmallShop = IsSmallShop });
        if (!created.Ok)
        {
            if (created.ErrorCode == "already_set_up")
            {
                await _alreadySetUp();
                return;
            }

            Message = ErrorTexts.For(created);
            return;
        }

        var signedIn = await _client.SignInAsync(username, Password);
        Password = string.Empty;
        PasswordConfirm = string.Empty;
        ClearSecretsRequested?.Invoke();
        if (!signedIn.Ok)
        {
            Message = ErrorTexts.For(signedIn); // the shop exists; the person can sign in from the normal screen
            await _alreadySetUp();
            return;
        }

        Message = null;
        await _signedIn(signedIn.Value);
    }
}
