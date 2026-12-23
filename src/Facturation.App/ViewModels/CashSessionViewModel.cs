using System;
using System.Threading.Tasks;
using Facturation.App.Resources;
using Facturation.App.Services.Client;
using Facturation.Contracts.Rpc;
using Facturation.Platform.Formatting;
using Facturation.Platform.Ipc;

namespace Facturation.App.ViewModels;

/// <summary>
/// The cash drawer: shows whether a session is open, and lets a manager or the owner open one with a starting float.
/// Cash payments are refused by the service until a session is open. Closing and counting the drawer come in a later step.
/// </summary>
public sealed class CashSessionViewModel : ViewModelBase
{
    private readonly IServiceClient _client;
    private readonly SafeCommandSender _sender;
    private string _status = string.Empty;
    private string _details = string.Empty;
    private string _float = "0";
    private string _message;
    private bool _messageIsError = true;
    private bool _isOpen;
    private bool _busy;
    private Func<Task> _resend;

    /// <summary>Creates the screen. <paramref name="role"/> is the signed-in person's role.</summary>
    public CashSessionViewModel(IServiceClient client, string role)
    {
        _client = client;
        _sender = new SafeCommandSender(client);
        CanOpen = role == "Owner" || role == "Manager";
        OpenCommand = new AsyncRelayCommand(_ => OpenAsync(), _ => CanOpen && !_busy && (IsUnresolved || (!_isOpen && Float.Trim().Length > 0)));
    }

    /// <summary>True for a manager or the owner (the service enforces it too).</summary>
    public bool CanOpen { get; }

    /// <summary>The explanation shown to a cashier.</summary>
    public string ReadOnlyNotice => CanOpen ? string.Empty : Texts.Get("Cash.ReadOnly");

    /// <summary>"Caisse ouverte" or "Caisse fermée".</summary>
    public string Status
    {
        get => _status;
        private set => Set(ref _status, value);
    }

    /// <summary>"Ouverte à 08:30 avec un fond de 5 000,00 DA. Espèces reçues : 1 200,00 DA", or empty.</summary>
    public string Details
    {
        get => _details;
        private set => Set(ref _details, value);
    }

    /// <summary>The starting float as typed.</summary>
    public string Float
    {
        get => _float;
        set
        {
            if (Set(ref _float, value ?? string.Empty))
            {
                OpenCommand.Refresh();
            }
        }
    }

    /// <summary>True while a change waits for its outcome.</summary>
    public bool IsUnresolved => _sender.HasUnresolved;

    /// <summary>True when the open form is shown (a manager, no session open yet).</summary>
    public bool ShowForm => CanOpen && !_isOpen;

    /// <summary>"Ouvrir la caisse", or "Vérifier".</summary>
    public string OpenButtonText => Texts.Get(IsUnresolved ? "Cash.Verify" : "Cash.Open");

    /// <summary>The message under the form, or null.</summary>
    public string Message
    {
        get => _message;
        private set => Set(ref _message, value);
    }

    /// <summary>True when <see cref="Message"/> reports a problem (red).</summary>
    public bool MessageIsError => _messageIsError;

    /// <summary>The "Ouvrir la caisse" button.</summary>
    public AsyncRelayCommand OpenCommand { get; }

    /// <summary>Reads the drawer state from the service.</summary>
    public async Task LoadAsync()
    {
        var result = await _client.GetCashSessionAsync();
        if (!result.Ok)
        {
            Message = ErrorTexts.For(result);
            return;
        }

        _isOpen = result.Value.IsOpen;
        Status = Texts.Get(_isOpen ? "Cash.StatusOpen" : "Cash.StatusClosed");
        Details = _isOpen
            ? Texts.Format("Cash.Details", DateTimeOffset.Parse(result.Value.OpenedAt, System.Globalization.CultureInfo.InvariantCulture).ToLocalTime().ToString("HH:mm"),
                DinarFormatter.Format(result.Value.OpeningFloatMinor), DinarFormatter.Format(result.Value.CashReceivedMinor))
            : string.Empty;
        Raise(nameof(ShowForm));
        OpenCommand.Refresh();
    }

    private Task OpenAsync()
    {
        if (IsUnresolved)
        {
            return _resend();
        }

        if (!InputParser.TryParseMoney(Float, out var floatMinor))
        {
            Say(ErrorTexts.For("invalid_float"), true);
            return Task.CompletedTask;
        }

        var payload = WireJson.Write(new OpenCashSessionPayload { FloatMinor = floatMinor });
        _resend = () => SendAsync(payload);
        return _resend();
    }

    private async Task SendAsync(string payload)
    {
        _busy = true;
        OpenCommand.Refresh();
        ClientResult<CommandInfo> result;
        try
        {
            result = await _sender.SendAsync("OpenCashSession", payload);
        }
        finally
        {
            _busy = false;
        }

        Raise(nameof(IsUnresolved));
        Raise(nameof(OpenButtonText));
        if (!result.Ok)
        {
            Say(_sender.HasUnresolved ? ErrorTexts.For(ClientErrors.OutcomeUnknown) : ErrorTexts.For(result), true);
            OpenCommand.Refresh();
            return;
        }

        _resend = null;
        await LoadAsync();
        Say(Texts.Get("Cash.Opened"), false);
    }

    private void Say(string text, bool isError)
    {
        _messageIsError = isError;
        Raise(nameof(MessageIsError));
        Message = text;
    }
}
