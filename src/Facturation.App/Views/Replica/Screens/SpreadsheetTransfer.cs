using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Xml;
using Facturation.App.Resources;
using Facturation.App.Services;
using Facturation.App.Views.Replica.Documents;

namespace Facturation.App.Views.Replica.Screens;

/// <summary>Brings articles, clients and suppliers in from an Excel file, and sends them out. The columns are found by their titles.</summary>
internal static class SpreadsheetTransfer
{
    private static readonly string[] ArticleTitles = { "Code barre", "Référence", "Désignation", "Famille", "Prix d'achat", "Prix de vente", "Quantité" };
    private static readonly string[] PartyTitles = { "Code", "Nom", "Adresse", "Ville", "Tél", "RC", "NIF", "AI", "NIS", "Solde" };

    /// <summary>Asks what to bring in and from which file.</summary>
    internal static async void Import(Window owner)
    {
        var kind = ChoiceDialog.Ask(owner, Texts.Get("Label.ImporterDepuisExcel"), Texts.Get("Label.Articles"), Texts.Get("Label.Clients"), Texts.Get("Label.Fournisseurs"));
        var rows = kind < 0 ? null : ReadFile(owner, "Excel (*.xlsx)|*.xlsx");
        if (rows == null)
        {
            return;
        }

        var articles = kind == 0 ? ReadArticles(rows) : null;
        var parties = kind == 0 ? null : ReadParties(rows, kind == 1);
        if (articles == null && parties == null)
        {
            ScreenCatalog.Notify(owner, Texts.Format("Label.ColonnesAttenduesSurLaPremiereLigneP0", string.Join(", ", kind == 0 ? ArticleTitles : PartyTitles)));
            return;
        }

        var added = kind == 0
            ? await SaveInPartsAsync(owner, articles, part => ShopDesk.SaveAsync(part))
            : await SaveInPartsAsync(owner, parties, part => ShopDesk.SaveAsync(kind == 2, part));
        ScreenCatalog.Notify(owner, Texts.Format("Label.P0LigneSAjouteeSP1IgnoreeSVidesOuDejaPresentes", added, rows.Count - 1 - added));
    }

    /// <summary>Saves a long list a part at a time and stops at the first part that is refused.</summary>
    /// <returns>How many lines were saved.</returns>
    private static async Task<int> SaveInPartsAsync<T>(Window owner, IReadOnlyList<T> items, Func<T[], Task<ShopResult>> save)
    {
        var saved = 0;
        while (saved < items.Count)
        {
            var part = items.Skip(saved).Take(ShopDesk.RowsAtOnce).ToArray();
            if (await ShopDesk.RunAsync(owner, () => save(part)) == null)
            {
                break;
            }

            saved += part.Length;
        }

        return saved;
    }

    /// <summary>Asks what to send out and writes the file.</summary>
    internal static void Export(Window owner)
    {
        var kind = ChoiceDialog.Ask(owner, Texts.Get("Label.ExporterVersExcel"), Texts.Get("Label.Articles"), Texts.Get("Label.Clients"), Texts.Get("Label.Fournisseurs"));
        if (kind == 0)
        {
            SpreadsheetExport.Save(owner, Texts.Get("Label.Articles"), ArticleTitles, ShopArticle.All.Select(a => (IReadOnlyList<string>)new[]
            {
                a.Code, a.Reference, a.Name, a.Family, ScreenAmounts.Format(a.Cost), ScreenAmounts.Format(a.Price), ScreenAmounts.Quantity(a.Stock),
            }).ToList());
        }
        else if (kind > 0)
        {
            var parties = kind == 1 ? ShopParty.Clients.Where(p => p != ShopParty.Anonymous) : ShopParty.Suppliers.Where(p => p != ShopParty.OpeningStock);
            SpreadsheetExport.Save(owner, kind == 1 ? Texts.Get("Label.Clients") : Texts.Get("Label.Fournisseurs"), PartyTitles, parties.Select(p => (IReadOnlyList<string>)new[]
            {
                p.Code, p.Name, p.Address, p.City, p.Phone, p.TradeRegister, p.TaxNumber, p.TaxArticle, p.StatisticsNumber, ScreenAmounts.Format(p.Balance),
            }).ToList());
        }
    }

    /// <summary>The articles of a file that have a name and are not known yet.</summary>
    /// <param name="rows">The titles, then the lines.</param>
    /// <returns>The new articles, or null when the needed titles are missing.</returns>
    internal static IReadOnlyList<ShopArticle> ReadArticles(IReadOnlyList<IReadOnlyList<string>> rows)
    {
        var codes = new HashSet<string>(ShopArticle.All.Select(a => a.Code), StringComparer.OrdinalIgnoreCase);
        var references = new HashSet<string>(ShopArticle.All.Select(a => a.Reference), StringComparer.OrdinalIgnoreCase);
        return ReadRows(rows, "Désignation", cell => ToArticle(cell, codes, references));
    }

    /// <summary>The clients or suppliers of a file that have a name and are not known yet.</summary>
    /// <param name="rows">The titles, then the lines.</param>
    /// <param name="areClients">True for clients, false for suppliers.</param>
    /// <returns>The new people, or null when the needed titles are missing.</returns>
    internal static IReadOnlyList<ShopParty> ReadParties(IReadOnlyList<IReadOnlyList<string>> rows, bool areClients)
    {
        var known = areClients ? ShopParty.Clients : ShopParty.Suppliers;
        var names = new HashSet<string>(known.Select(p => p.Name), StringComparer.OrdinalIgnoreCase);
        var codes = new HashSet<string>(known.Select(p => p.Code), StringComparer.OrdinalIgnoreCase);
        return ReadRows(rows, "Nom", cell => ToParty(cell, areClients ? "CL" : "FR", names, codes));
    }

    private static IReadOnlyList<T> ReadRows<T>(IReadOnlyList<IReadOnlyList<string>> rows, string name, Func<Func<string, string>, T> read)
        where T : class
    {
        var titles = rows.Count == 0 ? new List<string>() : rows[0].Select(t => Known(Plain(t))).ToList();
        string Cell(IReadOnlyList<string> row, string title)
        {
            var column = titles.IndexOf(Plain(title));
            return column >= 0 && column < row.Count ? row[column].Trim() : string.Empty;
        }

        return titles.Contains(Plain(name))
            ? rows.Skip(1).Where(row => Cell(row, name).Length > 0).Select(row => read(title => Cell(row, title))).Where(item => item != null).ToList()
            : null;
    }

    /// <summary>Reads articles and quantities for a sale or a purchase: code or reference, then the quantity (one when missing).</summary>
    /// <param name="owner">The window to open over.</param>
    /// <param name="filter">The kinds of files offered.</param>
    /// <returns>The lines found, or null when nothing was chosen.</returns>
    internal static IReadOnlyList<KeyValuePair<ShopArticle, decimal>> AskLines(Window owner, string filter)
    {
        var rows = ReadFile(owner, filter);
        if (rows == null)
        {
            return null;
        }

        var lines = ToLines(rows);
        ScreenCatalog.Notify(owner, Texts.Format("Label.P0ArticleSReconnuSSurP1LigneS", lines.Count, rows.Count));
        return lines;
    }

    /// <summary>Keeps the rows whose first cell is a known code or reference.</summary>
    internal static IReadOnlyList<KeyValuePair<ShopArticle, decimal>> ToLines(IEnumerable<IReadOnlyList<string>> rows) => rows
        .Select(row => (Article: ShopArticle.Find(row.FirstOrDefault()), Quantity: row.Count > 1 ? ScreenAmounts.ParseOrZero(row[1]) : 1m))
        .Where(l => l.Article != null && l.Quantity > 0)
        .Select(l => new KeyValuePair<ShopArticle, decimal>(l.Article, l.Quantity))
        .ToList();

    private static IReadOnlyList<IReadOnlyList<string>> ReadFile(Window owner, string filter)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = filter };
        if (dialog.ShowDialog(owner) != true)
        {
            return null;
        }

        try
        {
            if (!dialog.FileName.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase))
            {
                return File.ReadAllLines(dialog.FileName).Where(l => l.Trim().Length > 0).Select(l => (IReadOnlyList<string>)l.Split(';', '\t', ',')).ToList();
            }

            using var stream = File.OpenRead(dialog.FileName);
            return SpreadsheetFile.Read(stream);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException or XmlException or InvalidOperationException or ArgumentException)
        {
            ScreenCatalog.Notify(owner, Texts.Get("Label.CeFichierNAPasPuEtreLuVerifiezQuIlEstFermeEtQueC"));
            return null;
        }
    }

    private static ShopArticle ToArticle(Func<string, string> cell, HashSet<string> codes, HashSet<string> references)
    {
        var code = cell("Code barre").Length > 0 ? cell("Code barre") : ArticleLists.NextCode(codes);
        var reference = cell("Référence").Length > 0 ? cell("Référence") : "REF-" + code;
        if (codes.Contains(code) || references.Contains(reference))
        {
            return null;
        }

        codes.Add(code);
        references.Add(reference);
        return new ShopArticle(
            code, reference, cell("Désignation"), cell("Famille"), ScreenAmounts.ParseOrZero(cell("Quantité")), ScreenAmounts.ParseOrZero(cell("Prix de vente")), ScreenAmounts.ParseOrZero(cell("Prix d'achat")));
    }

    private static ShopParty ToParty(Func<string, string> cell, string prefix, HashSet<string> names, HashSet<string> codes)
    {
        var (name, code) = (cell("Nom"), cell("Code").Length > 0 ? cell("Code") : PartyLists.NextCode(prefix, codes));
        if (names.Contains(name) || codes.Contains(code))
        {
            return null;
        }

        names.Add(name);
        codes.Add(code);
        var isBelowZero = cell("Solde").StartsWith("-", StringComparison.Ordinal);
        var balance = ScreenAmounts.ParseOrZero(cell("Solde").TrimStart('-'));
        return new ShopParty(name, 0m)
        {
            Code = code,
            OpeningBalance = isBelowZero ? -balance : balance,
            Address = cell("Adresse"),
            City = cell("Ville"),
            Phone = cell("Tél"),
            TradeRegister = cell("RC"),
            TaxNumber = cell("NIF"),
            TaxArticle = cell("AI"),
            StatisticsNumber = cell("NIS"),
        };
    }

    /// <summary>The titles of the lists on screen, so a list sent to Excel can come back in.</summary>
    private static string Known(string title) => title switch
    {
        "clients" or "client" or "fournisseurs" or "fournisseur" => "nom",
        "villes" => "ville",
        "ref" => "reference",
        "qte" => "quantite",
        "prixdachatm" or "prixdachatmoyen" => "prixdachat",
        "prixdeventeht" => "prixdevente",
        _ => title,
    };

    /// <summary>A title without accents, capitals, spaces or signs, so "Prix d'Achat" and "prix dachat" are the same.</summary>
    private static string Plain(string title) => new(title.Normalize(NormalizationForm.FormD).Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
}
