using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using Facturation.App.Resources;
using Facturation.App.Services.Client;
using Facturation.Contracts.Rpc;
using Facturation.Platform.Formatting;

namespace Facturation.App.ViewModels;

/// <summary>
/// The invoice history: newest first, searchable by number or customer, one page at a time. Selecting an invoice shows its lines as they were sold.
/// Read only: an issued invoice never changes (corrections will be credit notes, a later step).
/// </summary>
public sealed class InvoicesViewModel : ViewModelBase
{
    private readonly IServiceClient _client;
    private readonly TimeSpan _searchDelay;
    private readonly PageState _page = new();
    private InvoiceRow _selected;
    private string _search = string.Empty;
    private string _detailTitle = string.Empty;
    private string _detailTotals = string.Empty;
    private string _message;

    /// <summary>Creates the screen. <paramref name="searchDelay"/> is how long to wait after a keystroke (default 250 ms; tests pass zero).</summary>
    public InvoicesViewModel(IServiceClient client, TimeSpan? searchDelay = null)
    {
        _client = client;
        _searchDelay = searchDelay ?? TimeSpan.FromMilliseconds(250);
        PreviousPageCommand = new AsyncRelayCommand(_ => ChangePageAsync(next: false), _ => _page.HasPrevious);
        NextPageCommand = new AsyncRelayCommand(_ => ChangePageAsync(next: true), _ => _page.HasNext);
    }

    /// <summary>The invoices on the current page.</summary>
    public ObservableCollection<InvoiceRow> Invoices { get; } = new();

    /// <summary>The lines of the selected invoice.</summary>
    public ObservableCollection<InvoiceLineRow> Lines { get; } = new();

    /// <summary>The words typed in the search box (number or customer).</summary>
    public string Search
    {
        get => _search;
        set
        {
            if (Set(ref _search, value ?? string.Empty))
            {
                _page.Reset();
                var version = _page.Begin();
                PendingSearch = SearchAfterDelayAsync(version);
            }
        }
    }

    /// <summary>The search in progress. Tests await it.</summary>
    public Task PendingSearch { get; private set; } = Task.CompletedTask;

    /// <summary>"1 à 100 sur 4 321", or "Aucune facture".</summary>
    public string PageText => _page.Describe("Invoices.Empty", "Invoices.PageText");

    /// <summary>The "Précédent" button.</summary>
    public AsyncRelayCommand PreviousPageCommand { get; }

    /// <summary>The "Suivant" button.</summary>
    public AsyncRelayCommand NextPageCommand { get; }

    /// <summary>The selected line. Choosing one loads its lines. The list control reports "nothing selected" on every page change; that is ignored.</summary>
    public InvoiceRow SelectedInvoice
    {
        get => _selected;
        set
        {
            if (value != null && !ReferenceEquals(value, _selected))
            {
                _selected = value;
                Raise();
                _ = ShowDetailAsync(value);
            }
        }
    }

    /// <summary>"Facture 2026-000123 du 2026-12-23 – Karim", or empty.</summary>
    public string DetailTitle
    {
        get => _detailTitle;
        private set => Set(ref _detailTitle, value);
    }

    /// <summary>"Total 1 250,00 DA dont TVA 199,58 DA – payé 500,00 DA", or empty.</summary>
    public string DetailTotals
    {
        get => _detailTotals;
        private set => Set(ref _detailTotals, value);
    }

    /// <summary>A problem to show, or null.</summary>
    public string Message
    {
        get => _message;
        private set => Set(ref _message, value);
    }

    /// <summary>Loads the current page.</summary>
    public Task LoadAsync() => LoadPageAsync(_page.Begin());

    private async Task SearchAfterDelayAsync(int version)
    {
        if (_searchDelay > TimeSpan.Zero)
        {
            await Task.Delay(_searchDelay);
        }

        if (_page.IsCurrent(version))
        {
            await LoadPageAsync(version);
        }
    }

    private async Task LoadPageAsync(int version)
    {
        var result = await _client.ListInvoicesAsync(new ListQuery { Search = Search, Offset = _page.Offset, Limit = PageState.PageSize });
        if (!_page.IsCurrent(version))
        {
            return;
        }

        if (!result.Ok)
        {
            Message = ErrorTexts.For(result);
            return;
        }

        Message = null;
        _page.Received(result.Value.Total, result.Value.Offset);
        Invoices.Clear();
        foreach (var invoice in result.Value.Invoices)
        {
            Invoices.Add(new InvoiceRow(invoice));
        }

        var again = _selected == null ? null : Invoices.FirstOrDefault(r => r.Id == _selected.Id);
        if (again != null)
        {
            _selected = again;
            Raise(nameof(SelectedInvoice));
        }

        Raise(nameof(PageText));
        PreviousPageCommand.Refresh();
        NextPageCommand.Refresh();
    }

    private Task ChangePageAsync(bool next)
    {
        if (next)
        {
            _page.Next();
        }
        else
        {
            _page.Previous();
        }

        return LoadPageAsync(_page.Begin());
    }

    private async Task ShowDetailAsync(InvoiceRow row)
    {
        var result = await _client.GetInvoiceAsync(row.Id);
        if (!ReferenceEquals(row, _selected))
        {
            return; // another invoice was chosen meanwhile
        }

        if (!result.Ok)
        {
            Message = ErrorTexts.For(result);
            return;
        }

        var detail = result.Value;
        Lines.Clear();
        foreach (var line in detail.Lines)
        {
            Lines.Add(new InvoiceLineRow(line));
        }

        DetailTitle = Texts.Format("Invoices.DetailTitle", detail.Invoice.Number, detail.Invoice.Date, row.Buyer);
        DetailTotals = Texts.Format("Invoices.DetailTotals", DinarFormatter.Format(detail.Invoice.TotalMinor), DinarFormatter.Format(detail.TaxMinor), DinarFormatter.Format(detail.Invoice.PaidMinor));
    }
}
