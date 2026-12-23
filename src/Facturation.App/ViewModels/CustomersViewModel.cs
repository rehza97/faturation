using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Facturation.App.Resources;
using Facturation.App.Services.Client;
using Facturation.Contracts.Rpc;
using Facturation.Platform.Ipc;

namespace Facturation.App.ViewModels;

/// <summary>
/// The customers screen: a searchable list and one form. Everyone signed in can look and ADD a customer (so a credit sale is not blocked at the till);
/// only a manager or the owner can change or switch off an existing one and read the private notes (the service enforces both: a cashier's list never
/// contains notes). Changes go through <see cref="SafeCommandSender"/>, so a lost answer locks the form and "Vérifier" re-sends the same change.
/// </summary>
public sealed class CustomersViewModel : ViewModelBase
{
    private readonly IServiceClient _client;
    private readonly SafeCommandSender _sender;
    private List<CustomerRow> _all = new();
    private CustomerRow _selected;
    private string _search = string.Empty;
    private string _code = string.Empty;
    private string _name = string.Empty;
    private string _phone = string.Empty;
    private string _address = string.Empty;
    private string _notes = string.Empty;
    private bool _active = true;
    private string _message;
    private bool _messageIsError = true;
    private bool _busy;
    private Func<Task> _resend;

    /// <summary>Creates the screen. <paramref name="role"/> is the signed-in person's role (Owner, Manager or Cashier).</summary>
    public CustomersViewModel(IServiceClient client, string role)
    {
        _client = client;
        _sender = new SafeCommandSender(client);
        CanChangeExisting = role == "Owner" || role == "Manager";
        NewCommand = new RelayCommand(_ => StartNew());
        SaveCommand = new AsyncRelayCommand(_ => SaveAsync(), _ => !_busy && (IsUnresolved || (IsFormEditable && Name.Trim().Length > 0)));
    }

    /// <summary>The customers shown (after the search filter).</summary>
    public ObservableCollection<CustomerRow> Customers { get; } = new();

    /// <summary>True for a manager or the owner: they may change existing customers and read the notes.</summary>
    public bool CanChangeExisting { get; }

    /// <summary>The explanation shown to a cashier.</summary>
    public string ReadOnlyNotice => CanChangeExisting ? string.Empty : Texts.Get("Customers.ReadOnly");

    /// <summary>The words typed in the search box. Matches the name, the code or the phone, ignoring letter case.</summary>
    public string Search
    {
        get => _search;
        set
        {
            if (Set(ref _search, value ?? string.Empty))
            {
                ApplyFilter();
            }
        }
    }

    /// <summary>The selected line, or null. Selecting fills the form with that customer.</summary>
    public CustomerRow SelectedCustomer
    {
        get => _selected;
        set
        {
            if (Set(ref _selected, value))
            {
                if (value != null)
                {
                    FillForm(value);
                }

                RefreshForm();
            }
        }
    }

    /// <summary>"Nouveau client" or "Fiche client".</summary>
    public string FormTitle => Texts.Get(_selected == null ? "Customers.FormTitleNew" : "Customers.FormTitleEdit");

    /// <summary>True when the form may be typed in: anyone for a NEW customer, only a manager or the owner for an existing one; never while a change is unresolved.</summary>
    public bool IsFormEditable => !IsUnresolved && (_selected == null || CanChangeExisting);

    /// <summary>True only for a new customer: the code of an existing one never changes.</summary>
    public bool IsCodeEditable => IsFormEditable && _selected == null;

    /// <summary>True only for an existing customer (a new one is always active).</summary>
    public bool IsActiveEditable => IsFormEditable && _selected != null;

    /// <summary>True for a manager or the owner: the notes field is not shown to a cashier.</summary>
    public bool ShowNotes => CanChangeExisting;

    /// <summary>The code being edited (empty for an automatic one).</summary>
    public string Code
    {
        get => _code;
        set => Change(ref _code, value);
    }

    /// <summary>The name being edited.</summary>
    public string Name
    {
        get => _name;
        set => Change(ref _name, value);
    }

    /// <summary>The phone number being edited.</summary>
    public string Phone
    {
        get => _phone;
        set => Change(ref _phone, value);
    }

    /// <summary>The address being edited.</summary>
    public string Address
    {
        get => _address;
        set => Change(ref _address, value);
    }

    /// <summary>The private notes being edited.</summary>
    public string Notes
    {
        get => _notes;
        set => Change(ref _notes, value);
    }

    /// <summary>False to switch the customer off.</summary>
    public bool Active
    {
        get => _active;
        set => Set(ref _active, value);
    }

    /// <summary>True while a change waits for its outcome; the form is then locked.</summary>
    public bool IsUnresolved => _sender.HasUnresolved;

    /// <summary>"Enregistrer", or "Vérifier" while a change is unresolved.</summary>
    public string SaveButtonText => Texts.Get(IsUnresolved ? "Customers.Verify" : "Customers.Save");

    /// <summary>The message under the form, or null.</summary>
    public string Message
    {
        get => _message;
        private set => Set(ref _message, value);
    }

    /// <summary>True when <see cref="Message"/> reports a problem (red); false for a confirmation (green).</summary>
    public bool MessageIsError => _messageIsError;

    /// <summary>The "Nouveau client" button.</summary>
    public RelayCommand NewCommand { get; }

    /// <summary>The "Enregistrer" (or "Vérifier") button.</summary>
    public AsyncRelayCommand SaveCommand { get; }

    /// <summary>Loads the list from the service and keeps the selection.</summary>
    public async Task LoadAsync()
    {
        var result = await _client.ListCustomersAsync();
        if (!result.Ok)
        {
            Say(ErrorTexts.For(result), true);
            return;
        }

        var selectedId = _selected?.Id;
        _all = result.Value.Customers.Select(c => new CustomerRow(c)).ToList();
        ApplyFilter();
        if (selectedId != null)
        {
            _selected = null; // force the setter to refill the form from fresh data
            SelectedCustomer = _all.FirstOrDefault(r => r.Id == selectedId);
        }
    }

    private void Change(ref string field, string value, [CallerMemberName] string name = null)
    {
        if (Set(ref field, value ?? string.Empty, name))
        {
            SaveCommand.Refresh();
        }
    }

    private void RefreshForm()
    {
        Raise(nameof(FormTitle));
        Raise(nameof(IsFormEditable));
        Raise(nameof(IsCodeEditable));
        Raise(nameof(IsActiveEditable));
        Raise(nameof(IsUnresolved));
        Raise(nameof(SaveButtonText));
        SaveCommand.Refresh();
    }

    private void ApplyFilter()
    {
        var words = Search.Trim();
        Customers.Clear();
        foreach (var row in _all.Where(r => words.Length == 0 || Matches(r, words)))
        {
            Customers.Add(row);
        }
    }

    private static bool Matches(CustomerRow row, string words)
    {
        const StringComparison Ignore = StringComparison.CurrentCultureIgnoreCase;
        return row.Name.IndexOf(words, Ignore) >= 0 || row.Code.IndexOf(words, Ignore) >= 0 || row.Phone.IndexOf(words, Ignore) >= 0;
    }

    private void FillForm(CustomerRow row)
    {
        var c = row.Customer;
        Code = c.Code;
        Name = c.Name;
        Phone = c.Phone ?? string.Empty;
        Address = c.Address ?? string.Empty;
        Notes = c.Notes ?? string.Empty;
        Active = c.Active;
    }

    private void StartNew()
    {
        SelectedCustomer = null;
        Code = string.Empty;
        Name = string.Empty;
        Phone = string.Empty;
        Address = string.Empty;
        Notes = string.Empty;
        Active = true;
        Message = null;
        RefreshForm();
    }

    private Task SaveAsync()
    {
        if (IsUnresolved)
        {
            return _resend();
        }

        var creating = _selected == null;
        var name = Name.Trim();
        var payload = creating
            ? WireJson.Write(new CreateCustomerPayload { Code = NullIfBlank(Code), Name = name, Phone = NullIfBlank(Phone), Address = NullIfBlank(Address), Notes = CanChangeExisting ? NullIfBlank(Notes) : null })
            : WireJson.Write(new UpdateCustomerPayload { Id = _selected.Id, Name = name, Phone = NullIfBlank(Phone), Address = NullIfBlank(Address), Notes = NullIfBlank(Notes), Active = Active });
        _resend = () => RunAsync(creating ? "CreateCustomer" : "UpdateCustomer", payload, name);
        return _resend();
    }

    private async Task RunAsync(string commandName, string payload, string customerName)
    {
        _busy = true;
        SaveCommand.Refresh();
        ClientResult<CommandInfo> result;
        try
        {
            result = await _sender.SendAsync(commandName, payload, null);
        }
        finally
        {
            _busy = false;
        }

        RefreshForm();
        if (!result.Ok)
        {
            Say(_sender.HasUnresolved ? ErrorTexts.For(ClientErrors.OutcomeUnknown) : ErrorTexts.For(result), true);
            return;
        }

        _resend = null;
        var savedId = result.Value.ResultRef;
        await LoadAsync();
        _selected = null;
        SelectedCustomer = _all.FirstOrDefault(r => r.Id == savedId);
        Say(Texts.Format("Customers.Saved", customerName), false);
    }

    private void Say(string text, bool isError)
    {
        _messageIsError = isError;
        Raise(nameof(MessageIsError));
        Message = text;
    }

    private static string NullIfBlank(string text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
