using System;
using System.Collections.ObjectModel;
using System.Collections.Generic;
using System.Threading.Tasks;
using Facturation.App.Resources;
using Facturation.App.Services.Client;
using Facturation.Platform.Ipc;

namespace Facturation.App.ViewModels;

/// <summary>One line in the users list.</summary>
public sealed class UserRow
{
    /// <summary>Creates a row.</summary>
    public UserRow(string id, string username, string role, bool active, bool isCurrentUser, AsyncRelayCommand deactivateCommand = null)
    {
        DeactivateCommand = deactivateCommand;
        Id = id;
        Username = isCurrentUser ? username + " " + Texts.Get("Users.You") : username;
        PlainUsername = username;
        RoleText = RoleNames.For(role);
        IsActive = active;
        StatusText = Texts.Get(active ? "Users.Active" : "Users.Inactive");
        CanDeactivate = active && !isCurrentUser;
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

    /// <summary>This row's "Désactiver" button. One command per row, so each button knows its own user without a command parameter.</summary>
    public AsyncRelayCommand DeactivateCommand { get; }

    /// <summary>True when the "Désactiver" button should work (not for yourself, not for someone already inactive).</summary>
    public bool CanDeactivate { get; }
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
/// The owner's screen for adding cashiers and managers and switching users off. Every change goes through <see cref="SafeCommandSender"/>:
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
    private bool _busy;

    /// <summary>Creates the screen. <paramref name="currentUserId"/> is the signed-in owner, who cannot deactivate themself.</summary>
    public UsersViewModel(IServiceClient client, string currentUserId)
    {
        _client = client;
        _sender = new SafeCommandSender(client);
        _currentUserId = currentUserId;
        RoleChoices = new[] { new RoleChoice("Cashier"), new RoleChoice("Manager") };
        _newRole = RoleChoices[0];
        AddCommand = new AsyncRelayCommand(_ => AddAsync(), _ => !_busy && (IsUnresolved || (NewUsername.Trim().Length > 0 && NewSecret.Length > 0)));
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
    public string SecretLabel => Texts.Get(NewRole.Value == "Cashier" ? "Users.NewSecret.Pin" : "Users.NewSecret.Password");

    /// <summary>True while a change is waiting for its outcome; the form is then locked.</summary>
    public bool IsUnresolved => _sender.HasUnresolved;

    /// <summary>True when the form may be edited.</summary>
    public bool IsFormEnabled => !IsUnresolved;

    /// <summary>"Ajouter", or "Vérifier" while a change is unresolved.</summary>
    public string AddButtonText => Texts.Get(IsUnresolved ? "Users.VerifyButton" : "Users.AddButton");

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
            var isMe = user.Id == _currentUserId;
            UserRow row = null;
            var deactivate = new AsyncRelayCommand(_ => DeactivateAsync(row), _ => !_busy && !IsUnresolved && row.CanDeactivate);
            row = new UserRow(user.Id, user.Username, user.Role, user.Active, isMe, deactivate);
            Users.Add(row);
        }
    }

    private Task AddAsync()
    {
        if (IsUnresolved)
        {
            return _resend();
        }

        var username = NewUsername.Trim();
        var role = NewRole.Value;
        var secret = NewSecret;
        var payload = WireJson.Write(new { username, role });
        _resend = () => RunAsync("CreateUser", payload, secret, Texts.Format("Users.Added", username), clearForm: true);
        return _resend();
    }

    private Task DeactivateAsync(UserRow row)
    {
        var payload = WireJson.Write(new { userId = row.Id });
        _resend = () => RunAsync("DeactivateUser", payload, null, Texts.Format("Users.Deactivated", row.PlainUsername), clearForm: false);
        return _resend();
    }

    private void RefreshCommands()
    {
        AddCommand.Refresh();
        foreach (var row in Users)
        {
            row.DeactivateCommand?.Refresh();
        }
    }

    private async Task RunAsync(string name, string payload, string secret, string successMessage, bool clearForm)
    {
        _busy = true;
        RefreshCommands(); // one change at a time: no other button works until this one has an answer
        ClientResult<Facturation.Contracts.Rpc.CommandInfo> result;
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
        Say(successMessage, false);
        if (clearForm)
        {
            NewUsername = string.Empty;
            NewSecret = string.Empty;
            ClearSecretRequested?.Invoke();
        }

        await LoadAsync();
    }
}
