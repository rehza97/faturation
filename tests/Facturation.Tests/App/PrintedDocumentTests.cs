using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Facturation.App.Views.Replica;
using Facturation.App.Views.Replica.Documents;
using Xunit;

namespace Facturation.Tests.App;

/// <summary>The printable documents: amount in words, pages, PDF file and Excel file.</summary>
[Collection("ShopBook")]
public sealed class PrintedDocumentTests
{
    [Theory]
    [InlineData("0", "zéro dinar")]
    [InlineData("1", "un dinar")]
    [InlineData("21", "vingt et un dinars")]
    [InlineData("71", "soixante et onze dinars")]
    [InlineData("80", "quatre-vingts dinars")]
    [InlineData("81", "quatre-vingt-un dinars")]
    [InlineData("91", "quatre-vingt-onze dinars")]
    [InlineData("99", "quatre-vingt-dix-neuf dinars")]
    [InlineData("200", "deux cents dinars")]
    [InlineData("201", "deux cent un dinars")]
    [InlineData("1080.50", "mille quatre-vingts dinars et cinquante centimes")]
    [InlineData("9615", "neuf mille six cent quinze dinars")]
    [InlineData("80000", "quatre-vingt mille dinars")]
    [InlineData("200000", "deux cent mille dinars")]
    [InlineData("1000000", "un million de dinars")]
    [InlineData("2300001.01", "deux millions trois cent mille un dinars et un centime")]
    [InlineData("1.999", "deux dinars")]
    public void An_amount_is_written_in_french_words(string amount, string expected) =>
        Assert.Equal(expected, AmountInWords.Write(decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture)));

    [Fact]
    public void A_long_document_takes_several_pages_and_a_ticket_takes_one() => OnScreenThread(() =>
    {
        var model = LongModel(120);

        Assert.InRange(DocumentPages.Build(model, PaperKind.A4).Count, 3, 5);
        Assert.True(DocumentPages.Build(model, PaperKind.A5).Count > DocumentPages.Build(model, PaperKind.A4).Count);
        Assert.Single(DocumentPages.Build(model, PaperKind.Ticket));
        Assert.All(DocumentPages.Build(model, PaperKind.A4), p => Assert.InRange(p.ActualHeight, 1122, 1123));
    });

    [Fact]
    public void Every_line_of_a_long_document_is_printed_once() => OnScreenThread(() =>
    {
        var texts = DocumentPages.Build(LongModel(120), PaperKind.A4).SelectMany(TextsOf).ToList();

        Assert.All(Enumerable.Range(1, 120), i => Assert.Single(texts, t => t == "Article " + i));
        Assert.Contains("Total du test", texts);
    });

    [Fact]
    public void The_pdf_file_has_one_page_object_per_page_and_correct_offsets() => OnScreenThread(() =>
    {
        var pages = DocumentPages.Build(LongModel(60), PaperKind.A4);
        using var stream = new MemoryStream();
        PdfFile.Write(stream, pages);
        var text = Encoding.GetEncoding("ISO-8859-1").GetString(stream.ToArray());

        Assert.StartsWith("%PDF-1.4", text);
        Assert.EndsWith("%%EOF\n", text);
        Assert.Equal(pages.Count, Regex.Matches(text, "/Type /Page ").Count);
        var table = text.Substring(int.Parse(Regex.Match(text, @"startxref\n(\d+)").Groups[1].Value));
        Assert.StartsWith("xref", table);
        var offsets = Regex.Matches(table, @"(\d{10}) 00000 n").Cast<Match>().Select(m => int.Parse(m.Groups[1].Value)).ToList();
        Assert.Equal(2 + pages.Count * 3, offsets.Count);
        for (var i = 0; i < offsets.Count; i++)
        {
            Assert.StartsWith(i + 1 + " 0 obj", text.Substring(offsets[i], 12));
        }
    });

    [Fact]
    public void Every_document_of_the_shop_can_be_laid_out_on_every_paper() => OnScreenThread(() =>
    {
        var article = new ShopArticle("6001", "REF-001", "Article", "F", 10m, 8000m, 5000m);
        var (client, supplier) = (new ShopParty("Client", 0m), new ShopParty("Fournisseur", 0m));
        var line = new[] { ShopBook.LineOf(article, 2m) };
        var sale = new TradeDocument(TradeKind.Sale, "1", client, line);
        var models = new List<PrintModel>
        {
            ShopDocuments.DeliveryNote(sale), ShopDocuments.Ticket(sale),
            ShopDocuments.Invoice(new SalesInvoice(new[] { new TradeDocument(TradeKind.Sale, "1", client, line) { InvoiceNumber = "1", Vat = 3040m, Stamp = 190m, Discount = 5m } })),
            ShopDocuments.SupplierReturn(new TradeDocument(TradeKind.SupplierReturn, "1", supplier, line), true),
            ShopDocuments.Voucher(new MoneyEntry { Kind = MoneyKind.ClientPayment, Party = client, Amount = 100m }),
            ShopDocuments.Expense(new ExpenseRecord { Type = "Loyer", Recipient = "Exemple", Amount = 100m, Mode = "Espèce" }),
        };
        models.AddRange(new[] { TradeKind.CustomerReturn, TradeKind.Purchase, TradeKind.Order, TradeKind.Quote }.Select(k => ShopDocuments.For(new TradeDocument(k, "1", client, line))));

        foreach (var model in models)
        {
            foreach (PaperKind paper in Enum.GetValues(typeof(PaperKind)))
            {
                Assert.NotEmpty(DocumentPages.Build(model, paper));
            }
        }
    });

    [Fact]
    public void An_excel_file_gives_back_what_was_written_with_amounts_as_numbers()
    {
        var rows = new List<IReadOnlyList<string>> { new[] { "00123", "Été & <hiver>", "-8 000.50", string.Empty, "25/12/2026" } };
        byte[] bytes;
        using (var stream = new MemoryStream())
        {
            SpreadsheetFile.Write(stream, new[] { "Code", "Nom", "Montant", "Vide", "Date" }, rows);
            bytes = stream.ToArray();
        }

        using var again = new MemoryStream(bytes);
        var read = SpreadsheetFile.Read(again);
        Assert.Equal(new[] { "Code", "Nom", "Montant", "Vide", "Date" }, read[0]);
        Assert.Equal(new[] { "00123", "Été & <hiver>", "-8000.50", string.Empty, "25/12/2026" }, read[1]);
    }

    private static PrintModel LongModel(int count) => new()
    {
        Title = "Essai",
        Columns = new[] { new PrintColumn("Nom", 3), new PrintColumn("Montant", 1) },
        Rows = Enumerable.Range(1, count).Select(i => (IReadOnlyList<string>)new[] { "Article " + i, "1.00" }).ToList(),
        Figures = new[] { new PrintFigure("Total du test", count + ".00", true) },
    };

    private static IEnumerable<string> TextsOf(System.Windows.DependencyObject element)
    {
        if (element is System.Windows.Controls.TextBlock text)
        {
            yield return text.Text;
        }

        for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(element); i++)
        {
            foreach (var inner in TextsOf(System.Windows.Media.VisualTreeHelper.GetChild(element, i)))
            {
                yield return inner;
            }
        }
    }

    /// <summary>Runs on a thread that is allowed to build screen elements, and passes any failure on.</summary>
    private static void OnScreenThread(Action test)
    {
        ExceptionDispatchInfo failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                test();
            }
            catch (Exception e)
            {
                failure = ExceptionDispatchInfo.Capture(e);
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        failure?.Throw();
    }
}
