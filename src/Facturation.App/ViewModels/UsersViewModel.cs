using System;
using System.Collections.ObjectModel;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Facturation.App.Resources;
using Facturation.App.Services.Client;
using Facturation.Contracts.Rpc;
using Facturation.Contracts.Security;
using Facturation.Platform.Ipc;

namespace Facturation.App.ViewModels;

/// <summary>One line in the users list.</summary>
public sealed class UserRow
{
    /// <summary>Creates a row.</summary>
    /// <param name="user">The person.</param>
    /// <param name="isCurrentUser">True for the person signed in, who cannot be switched off or given another secret here.</param>
    public UserRow(UserSummary user, bool isCurrentUser)
    {
        Id = user.Id;
        Role = user.Role;
        Username = isCurrentUser ? user.Username + " " + Texts.Get("Users.You") : user.Username;
        PlainUsername = user.Username;
        RoleText = RoleNames.For(user.Role);
        IsActive = user.Active;
        IsLocked = user.LockedMinutes > 0;
        IsOther = !isCurrentUser;
        StatusText = !user.Active ? Texts.Get("Users.Inactive")
            : IsLocked ? Texts.Format("Users.Locked", user.LockedMinutes)
            : Texts.Get(user.MustChangeSecret ? "Users.MustChange" : "Users.Active");
    }

    /// <summary>The user's identifier.</summary>
    public string Id { get; }

    /// <summary>The name as shown (with "(vous)" for the signed-in person).</summary>
    public string Username { get; }

    /// <summary>The bare name.</summary>
    public string PlainUsername { get; }

    /// <summary>The role in words.</summary>
    public string RoleText { get; }

    /// <summary>"Actif" or "Désactivé".</summary>
    public string StatusText { get; }

    /// <summary>True while the user can sign in.</summary>
    public bool IsActive { get; }

    /// <summary>The role as the service names it.</summary>
    public string Role { get; }

    /// <summary>True once the person was switched off.</summary>
    public bool IsInactive => !IsActive;

    /// <summary>True while too many wrong answers keep the person out.</summary>
    public bool IsLocked { get; }

    /// <summary>False for the person signed in.</summary>
    public bool IsOther { get; }

    /// <summary>True when the person can be switched off and given another secret here.</summary>
    public bool CanBeManaged => IsActive && IsOther;

    /// <summary>True when what the person may do can be chosen: the rights of an owner and of an inspector are fixed.</summary>
    public bool HasRights => IsActive && Role is not ("Owner" or RightsCatalog.InspectorRole);

    /// <summary>"Désactiver". One command per row, so each button knows its own user without a command parameter.</summary>
    public AsyncRelayCommand DeactivateCommand { get; internal set; }

    /// <summary>"Réactiver".</summary>
    public AsyncRelayCommand ReactivateCommand { get; internal set; }

    /// <summary>"Débloquer".</summary>
    public AsyncRelayCommand UnlockCommand { get; internal set; }

    /// <summary>"Mot de passe": opens the form for a new password or PIN.</summary>
    public AsyncRelayCommand ResetCommand { get; internal set; }

    internal IEnumerable<AsyncRelayCommand> Commands => new[] { DeactivateCommand, ReactivateCommand, UnlockCommand, ResetCommand };
}

/// <summary>A role the owner can pick for a new user.</summary>
public sealed class RoleChoice
{
    /// <summary>Creates a choice.</summary>
    public RoleChoice(string value)
    {
        Value = value;
        Label = RoleNames.For(value);
    }

    /// <summary>The value sent to the service.</summary>
    public string Value { get; }

    /// <summary>The French word shown.</summary>
    public string Label { get; }
}

/// <summary>
/// The owner's screen for the people of the shop: add, switch off and on, unlock, give a new password, and make a new recovery code. Every change goes through <see cref="SafeCommandSender"/>:
/// if an answer is lost the form locks and its button becomes "Vérifier", which re-sends the very same change so nothing is done twice.
/// </summary>
public sealed class UsersViewModel : ViewModelBase
{
    private readonly IServiceClient _client;
    private readonly SafeCommandSender _sender;
    private readonly string _currentUserId;
    private string _newUsername = string.Empty;
    private string _newSecret = string.Empty;
    private RoleChoice _newRole;
    private string _message;
    private Func<Task> _resend;
    private readonly Func<Task> _showRecoveryCode;
    private UserRow _resetOf;
    private bool _busy;

    /// <summary>Creates the screen.</summary>
    /// <param name="client">The link to the service.</param>
    /// <param name="currentUserId">The signed-in owner, who cannot deactivate themself.</param>
    /// <param name="showRecoveryCode">Shows a new recovery code to write down.</param>
    public UsersViewModel(IServiceClient client, string currentUserId, Func<Task> showRecoveryCode = null)
    {
        _showRecoveryCode = showRecoveryCode;
        _client = client;
        _sender = new SafeCommandSender(client);
        _currentUserId = currentUserId;
        RoleChoices = new[] { new RoleChoice("Cashier"), new RoleChoice("Manager") };
        _newRole = RoleChoices[0];
        AddCommand = new AsyncRelayCommand(_ => AddAsync(), _ => !_busy && (IsUnresolved || ((IsResetting || NewUsername.Trim().Length > 0) && NewSecret.Length > 0)));
        CancelResetCommand = new AsyncRelayCommand(_ => ChooseResetAsync(null), _ => !_busy && !IsUnresolved);
    }

    /// <summary>Raised when the secret box must be emptied.</summary>
    public event Action ClearSecretRequested;

    /// <summary>The users, by name.</summary>
    public ObservableCollection<UserRow> Users { get; } = new();

    /// <summary>The roles that can be chosen for a new user.</summary>
    public IReadOnlyList<RoleChoice> RoleChoices { get; }

    /// <summary>The new user's name.</summary>
    public string NewUsername
    {
        get => _newUsername;
        set
        {
            if (Set(ref _newUsername, value ?? string.Empty))
            {
                AddCommand.Refresh();
            }
        }
    }

    /// <summary>The new user's role.</summary>
    public RoleChoice NewRole
    {
        get => _newRole;
        set
        {
            if (Set(ref _newRole, value))
            {
                Raise(nameof(SecretLabel));
            }
        }
    }

    /// <summary>The new user's PIN or password, set by the view from its password box.</summary>
    public string NewSecret
    {
        get => _newSecret;
        set
        {
            if (Set(ref _newSecret, value ?? string.Empty))
            {
                AddCommand.Refresh();
            }
        }
    }

    /// <summary>"Code PIN…" for a cashier, "Mot de passe…" for a manager.</summary>
    public string SecretLabel => Texts.Get((_resetOf?.Role ?? NewRole.Value) == "Cashier" ? "Users.NewSecret.Pin" : "Users.NewSecret.Password");

    /// <summary>True while the form gives somebody a new password or PIN instead of adding a person.</summary>
    public bool IsResetting => _resetOf != null;

    /// <summary>True while the form adds a person.</summary>
    public bool IsAdding => !IsResetting;

    /// <summary>The title of the form.</summary>
    public string FormTitle => IsResetting ? Texts.Format("Users.ResetTitle", _resetOf.PlainUsername) : Texts.Get("Users.Add.Title");

    /// <summary>Goes back to adding a person.</summary>
    public AsyncRelayCommand CancelResetCommand { get; }

    /// <summary>True while a change is waiting for its outcome; the form is then locked.</summary>
    public bool IsUnresolved => _sender.HasUnresolved;

    /// <summary>True when the form may be edited.</summary>
    public bool IsFormEnabled => !IsUnresolved;

    /// <summary>"Ajouter", or "Vérifier" while a change is unresolved.</summary>
    public string AddButtonText => Texts.Get(IsUnresolved ? "Users.VerifyButton" : IsResetting ? "Users.ResetButton" : "Users.AddButton");

    /// <summary>The message under the form, or null.</summary>
    public string Message
    {
        get => _message;
        private set => Set(ref _message, value);
    }

    /// <summary>True when <see cref="Message"/> reports a problem (shown in red); false for a confirmation (shown in green).</summary>
    public bool MessageIsError { get; private set; } = true;

    private void Say(string text, bool isError)
    {
        MessageIsError = isError;
        Raise(nameof(MessageIsError));
        Message = text;
    }

    /// <summary>The add (or verify) button.</summary>
    public AsyncRelayCommand AddCommand { get; }

    /// <summary>Loads the list from the service.</summary>
    public async Task LoadAsync()
    {
        var result = await _client.ListUsersAsync();
        if (!result.Ok)
        {
            Say(ErrorTexts.For(result), true);
            return;
        }

        Users.Clear();
        foreach (var user in result.Value.Users)
        {
            var row = new UserRow(user, user.Id == _currentUserId);
            row.DeactivateCommand = Button(() => ActAsync("DeactivateUser", "Users.Deactivated", row), row.CanBeManaged);
            row.ReactivateCommand = Button(() => ActAsync("ReactivateUser", "Users.Reactivated", row), !row.IsActive);
            row.UnlockCommand = Button(() => ActAsync("UnlockUser", "Users.Unlocked", row), row.IsLocked);
            row.ResetCommand = Button(() => ChooseResetAsync(row), row.CanBeManaged);
            Users.Add(row);
        }
    }

    private Task AddAsync()
    {
        if (IsUnresolved)
        {
            return _resend();
        }

        if (_resetOf is { } person)
        {
            var (body, newSecret) = (WireJson.Write(new { userId = person.Id }), NewSecret);
            _resend = () => RunAsync("ResetUserSecret", body, newSecret, Texts.Format("Users.ResetDone", person.PlainUsername), clearForm: true);
            return _resend();
        }

        var username = NewUsername.Trim();
        var role = NewRole.Value;
        var secret = NewSecret;
        var payload = WireJson.Write(new { username, role });
        _resend = () => RunAsync("CreateUser", payload, secret, Texts.Format("Users.Added", username), clearForm: true);
        return _resend();
    }

    private AsyncRelayCommand Button(Func<Task> run, bool isAllowed) => new(_ => run(), _ => !_busy && !IsUnresolved && isAllowed);

    /// <summary>Sends a change about one person that needs nothing more than who it is.</summary>
    private Task ActAsync(string command, string doneKey, UserRow row)
    {
        _resend = () => RunAsync(command, WireJson.Write(new { userId = row.Id }), null, Texts.Format(doneKey, row.PlainUsername), clearForm: false);
        return _resend();
    }

    private Task ChooseResetAsync(UserRow row)
    {
        _resetOf = row;
        Message = null;
        ClearForm();
        foreach (var name in new[] { nameof(IsResetting), nameof(IsAdding), nameof(FormTitle), nameof(SecretLabel), nameof(AddButtonText) })
        {
            Raise(name);
        }

        AddCommand.Refresh();
        return Task.CompletedTask;
    }

    /// <summary>Makes a new recovery code and shows it. The old one stays valid until the owner confirms the new one is written down.</summary>
    /// <param name="ownSecret">The owner's password, typed again.</param>
    public async Task RenewRecoveryAsync(string ownSecret)
    {
        var result = await _client.RenewRecoveryCodeAsync(ownSecret);
        if (result.Ok)
        {
            await _showRecoveryCode();
        }
        else
        {
            Say(result.ErrorCode == RpcErrors.InvalidCredentials ? Texts.Get("Secret.WrongCurrent") : ErrorTexts.For(result), true);
        }
    }

    private void ClearForm()
    {
        NewUsername = string.Empty;
        NewSecret = string.Empty;
        ClearSecretRequested?.Invoke();
    }

    private void RefreshCommands()
    {
        AddCommand.Refresh();
        CancelResetCommand.Refresh();
        foreach (var command in Users.SelectMany(u => u.Commands))
        {
            command.Refresh();
        }
    }

    private async Task RunAsync(string name, string payload, string secret, string successMessage, bool clearForm)
    {
        _busy = true;
        RefreshCommands(); // one change at a time: no other button works until this one has an answer
        ClientResult<CommandInfo> result;
        try
        {
            result = await _sender.SendAsync(name, payload, secret);
        }
        finally
        {
            _busy = false;
        }

        Raise(nameof(IsUnresolved));
        Raise(nameof(IsFormEnabled));
        Raise(nameof(AddButtonText));
        RefreshCommands();

        if (!result.Ok)
        {
            Say(_sender.HasUnresolved ? ErrorTexts.For(ClientErrors.OutcomeUnknown) : ErrorTexts.For(result), true);
            return;
        }

        _resend = null;
        if (clearForm)
        {
            await ChooseResetAsync(null);
        }

        Say(successMessage, false);

        await LoadAsync();
    }
}
