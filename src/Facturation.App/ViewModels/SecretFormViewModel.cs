using System.Threading.Tasks;
using Facturation.App.Resources;

namespace Facturation.App.ViewModels;

/// <summary>
/// The form behind "change my password" and "forgotten password": a proof of who is there, and the new secret typed twice.
/// The view empties nothing by itself; the secrets live only as long as the form.
/// </summary>
public abstract class SecretFormViewModel : ViewModelBase
{
    private string _username = string.Empty;
    private string _proof = string.Empty;
    private string _newSecret = string.Empty;
    private string _repeated = string.Empty;
    private string _message;

    /// <summary>Creates the form.</summary>
    /// <param name="titleKey">The key of the title.</param>
    /// <param name="bodyKey">The key of the text under it.</param>
    /// <param name="proofKey">The key of the label of the proof: the current password, or the recovery code.</param>
    /// <param name="usernameKey">The key of the label of the name, or null when there is none to type.</param>
    protected SecretFormViewModel(string titleKey, string bodyKey, string proofKey, string usernameKey = null)
    {
        Title = Texts.Get(titleKey);
        Body = Texts.Get(bodyKey);
        ProofLabel = Texts.Get(proofKey);
        HasUsername = usernameKey != null;
        UsernameLabel = HasUsername ? Texts.Get(usernameKey) : string.Empty;
        SaveCommand = new AsyncRelayCommand(_ => SaveAsync(), _ => IsFilled);
        CancelCommand = new AsyncRelayCommand(_ => CancelAsync());
    }

    /// <summary>The title.</summary>
    public string Title { get; }

    /// <summary>The text under the title.</summary>
    public string Body { get; }

    /// <summary>The label of the proof.</summary>
    public string ProofLabel { get; }

    /// <summary>The label of the name.</summary>
    public string UsernameLabel { get; }

    /// <summary>True when a name can be typed.</summary>
    public bool HasUsername { get; }

    /// <summary>The name. It may stay empty: it can be forgotten like the password.</summary>
    public string Username
    {
        get => _username;
        set => Change(ref _username, value);
    }

    /// <summary>The current password, or the recovery code.</summary>
    public string Proof
    {
        get => _proof;
        set => Change(ref _proof, value);
    }

    /// <summary>The new password or PIN.</summary>
    public string NewSecret
    {
        get => _newSecret;
        set => Change(ref _newSecret, value);
    }

    /// <summary>The new password or PIN again.</summary>
    public string Repeated
    {
        get => _repeated;
        set => Change(ref _repeated, value);
    }

    /// <summary>What went wrong, or null.</summary>
    public string Message
    {
        get => _message;
        protected set => Set(ref _message, value);
    }

    /// <summary>The button that saves.</summary>
    public AsyncRelayCommand SaveCommand { get; }

    /// <summary>The button that gives up.</summary>
    public AsyncRelayCommand CancelCommand { get; }

    private bool IsFilled => Proof.Length > 0 && NewSecret.Length > 0 && Repeated.Length > 0;

    /// <summary>Sends the change and goes on, or sets the message.</summary>
    protected abstract Task SendAsync();

    /// <summary>Leaves the form.</summary>
    protected abstract Task CancelAsync();

    private Task SaveAsync()
    {
        if (NewSecret != Repeated)
        {
            Message = ErrorTexts.For("passwords_mismatch");
            return Task.CompletedTask;
        }

        Message = null;
        return SendAsync();
    }

    private void Change(ref string field, string value)
    {
        if (Set(ref field, value ?? string.Empty))
        {
            SaveCommand.Refresh();
        }
    }
}
