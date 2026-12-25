using System;
using System.Threading.Tasks;
using Facturation.App.Resources;
using Facturation.App.Services.Client;
using Facturation.Contracts.Rpc;

namespace Facturation.App.ViewModels;

/// <summary>The owner's licence screen: where the licence stands, a key to type, and the way to move to another PC.</summary>
public sealed class LicenceViewModel : ViewModelBase
{
    private readonly IServiceClient _client;
    private readonly Func<Task> _changed;
    private LicenceInfo _info = new();
    private string _key = string.Empty;
    private string _serverAddress = string.Empty;
    private string _message;
    private string _done;
    private bool _isReleaseConfirmed;

    /// <summary>Creates the screen.</summary>
    /// <param name="client">The link to the service.</param>
    /// <param name="changed">Run after the licence was read again, so the main window follows.</param>
    public LicenceViewModel(IServiceClient client, Func<Task> changed)
    {
        _client = client;
        _changed = changed;
        ActivateCommand = new AsyncRelayCommand(_ => ActivateAsync(), _ => Key.Trim().Length > 0 && (!NeedsAddress || ServerAddress.Trim().Length > 0));
        CheckCommand = new AsyncRelayCommand(async _ => await TakeAsync(await _client.CheckLicenceAsync(), "Licence.Checked"));
        ReleaseCommand = new AsyncRelayCommand(async _ => await TakeAsync(await _client.ReleaseLicenceAsync(), "Licence.Released"), _ => IsReleaseConfirmed);
    }

    /// <summary>Where the licence stands, in one sentence.</summary>
    public string StateText => _info.Phase == null ? string.Empty : LicenceTexts.State(_info);

    /// <summary>The plan, its end and the last confirmation.</summary>
    public string DetailText => IsActivated
        ? Texts.Format("Licence.Detail", _info.PlanName, _info.EndsAt == null ? Texts.Get("Licence.NoEnd") : LicenceTexts.Day(_info.EndsAt), LicenceTexts.Day(_info.ConfirmedAt))
        : string.Empty;

    /// <summary>True when this PC is activated.</summary>
    public bool IsActivated => _info.IsActivated;

    /// <summary>True while the address of the server is not known and must be typed.</summary>
    public bool NeedsAddress => _info.Phase != null && _info.ServerAddress == null;

    /// <summary>The activation key.</summary>
    public string Key
    {
        get => _key;
        set
        {
            if (Set(ref _key, value ?? string.Empty))
            {
                ActivateCommand.Refresh();
            }
        }
    }

    /// <summary>The typed address of the server.</summary>
    public string ServerAddress
    {
        get => _serverAddress;
        set
        {
            if (Set(ref _serverAddress, value ?? string.Empty))
            {
                ActivateCommand.Refresh();
            }
        }
    }

    /// <summary>True once the owner ticked that this PC may be released.</summary>
    public bool IsReleaseConfirmed
    {
        get => _isReleaseConfirmed;
        set
        {
            if (Set(ref _isReleaseConfirmed, value))
            {
                ReleaseCommand.Refresh();
            }
        }
    }

    /// <summary>Why the last action failed, or null.</summary>
    public string Message
    {
        get => _message;
        private set => Set(ref _message, value);
    }

    /// <summary>What the last action achieved, or null.</summary>
    public string DoneText
    {
        get => _done;
        private set => Set(ref _done, value);
    }

    /// <summary>Activates this PC with the key.</summary>
    public AsyncRelayCommand ActivateCommand { get; }

    /// <summary>Asks the server now.</summary>
    public AsyncRelayCommand CheckCommand { get; }

    /// <summary>Gives the place of this PC back.</summary>
    public AsyncRelayCommand ReleaseCommand { get; }

    /// <summary>Reads the licence.</summary>
    public async Task LoadAsync() => await TakeAsync(await _client.GetLicenceAsync(), null);

    private async Task ActivateAsync()
    {
        var body = new ActivateLicenceBody { Key = Key.Trim(), ServerAddress = NeedsAddress ? ServerAddress.Trim() : null };
        var result = await _client.ActivateLicenceAsync(body);
        if (result.Ok)
        {
            Key = string.Empty;
        }

        await TakeAsync(result, "Licence.Done");
    }

    private async Task TakeAsync(ClientResult<LicenceInfo> result, string doneKey)
    {
        Message = result.Ok ? null : ErrorTexts.For(result);
        DoneText = result.Ok && doneKey != null ? Texts.Get(doneKey) : null;

        // A refusal can have changed the licence too: a suspended one is only known after asking.
        var now = result.Ok ? result : await _client.GetLicenceAsync();
        if (now.Ok)
        {
            _info = now.Value;
            IsReleaseConfirmed = false;
            Raise(nameof(StateText));
            Raise(nameof(DetailText));
            Raise(nameof(IsActivated));
            Raise(nameof(NeedsAddress));
            ActivateCommand.Refresh();
        }

        await _changed();
    }
}
