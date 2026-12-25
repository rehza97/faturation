using System;
using System.Threading.Tasks;
using Facturation.App.Resources;
using Facturation.App.Services.Client;
using Facturation.Contracts.Rpc;

namespace Facturation.App.ViewModels;

/// <summary>The owner's update screen: what is new, one button to install, and how far it is. The program closes itself when the installer starts.</summary>
public sealed class UpdateViewModel : ViewModelBase
{
    private static readonly TimeSpan AskEvery = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan TimeToRead = TimeSpan.FromSeconds(4);

    private readonly IServiceClient _client;
    private readonly Func<TimeSpan, Task> _delay;
    private readonly Action _quit;
    private UpdateInfo _info = new() { Step = UpdateSteps.None };
    private string _message;

    /// <summary>Creates the screen.</summary>
    /// <param name="client">The link to the service.</param>
    /// <param name="delay">Waits between two questions. Tests pass an instant one.</param>
    /// <param name="quit">Closes the program.</param>
    public UpdateViewModel(IServiceClient client, Func<TimeSpan, Task> delay, Action quit)
    {
        _client = client;
        _delay = delay;
        _quit = quit;
        InstallCommand = new AsyncRelayCommand(_ => InstallAsync(), _ => _info.Step == UpdateSteps.Available);
        CheckCommand = new AsyncRelayCommand(async _ => Take(await _client.CheckUpdateAsync(), "Update.UpToDate"), _ => !IsRunning);
    }

    /// <summary>The version of this program.</summary>
    public string CurrentText => Texts.Format("Update.Current", _info.CurrentVersion);

    /// <summary>The new version, or that there is none.</summary>
    public string NewText => _info.NewVersion == null ? Texts.Get("Update.Nothing") : Texts.Format("Update.New", _info.NewVersion);

    /// <summary>What is new.</summary>
    public string Notes => _info.Notes;

    /// <summary>True when there is something to install.</summary>
    public bool HasUpdate => _info.NewVersion != null;

    /// <summary>True while it is being installed.</summary>
    public bool IsRunning => _info.Step is UpdateSteps.Downloading or UpdateSteps.BackingUp or UpdateSteps.Installing;

    /// <summary>How much is downloaded, 0 to 100.</summary>
    public int Percent => _info.Step == UpdateSteps.Downloading ? _info.Percent : IsRunning ? 100 : 0;

    /// <summary>What is going on or went wrong, or null.</summary>
    public string Message
    {
        get => _message;
        private set => Set(ref _message, value);
    }

    /// <summary>Installs the update.</summary>
    public AsyncRelayCommand InstallCommand { get; }

    /// <summary>Asks the server now.</summary>
    public AsyncRelayCommand CheckCommand { get; }

    /// <summary>Reads what is known.</summary>
    public async Task LoadAsync() => Take(await _client.GetUpdateAsync(), null);

    private async Task InstallAsync()
    {
        var result = await _client.InstallUpdateAsync();
        Take(result, null);
        while (result.Ok && IsRunning)
        {
            if (_info.Step == UpdateSteps.Installing)
            {
                await _delay(TimeToRead);
                _quit(); // the installer replaces the files of this program
                return;
            }

            await _delay(AskEvery);
            result = await _client.GetUpdateAsync();
            Take(result, null);
        }
    }

    private void Take(ClientResult<UpdateInfo> result, string nothingKey)
    {
        if (!result.Ok)
        {
            Message = ErrorTexts.For(result);
            return;
        }

        _info = result.Value;
        Message = IsRunning ? Texts.Format("Update.Step." + _info.Step, _info.Percent)
            : _info.ErrorCode != null ? ErrorTexts.For(_info.ErrorCode)
            : _info.NewVersion == null && nothingKey != null ? Texts.Get(nothingKey) : null;
        Raise(nameof(CurrentText));
        Raise(nameof(NewText));
        Raise(nameof(Notes));
        Raise(nameof(HasUpdate));
        Raise(nameof(IsRunning));
        Raise(nameof(Percent));
        InstallCommand.Refresh();
        CheckCommand.Refresh();
    }
}
