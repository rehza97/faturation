using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Packaging;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Facturation.App.Views.Replica.Documents;

/// <summary>Reads and writes simple Excel files (.xlsx): one sheet, a line of titles, then the lines. Excel itself is not needed.</summary>
internal static class SpreadsheetFile
{
    private const string OfficeRelations = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private static readonly XNamespace Sheet = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private static readonly XNamespace Relations = OfficeRelations;

    /// <summary>Writes a table. A text such as "8 000.00" becomes a number that Excel can add up; codes and dates stay texts.</summary>
    internal static void Write(Stream stream, IReadOnlyList<string> headers, IEnumerable<IReadOnlyList<string>> rows)
    {
        using var package = Package.Open(stream, FileMode.Create, FileAccess.ReadWrite);
        var book = package.CreatePart(new Uri("/xl/workbook.xml", UriKind.Relative), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml");
        var sheet = package.CreatePart(new Uri("/xl/worksheets/sheet1.xml", UriKind.Relative), "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml");
        package.CreateRelationship(book.Uri, TargetMode.Internal, OfficeRelations + "/officeDocument");
        var link = book.CreateRelationship(sheet.Uri, TargetMode.Internal, OfficeRelations + "/worksheet");
        Save(book, new XElement(
            Sheet + "workbook",
            new XAttribute(XNamespace.Xmlns + "r", OfficeRelations),
            new XElement(Sheet + "sheets", new XElement(Sheet + "sheet", new XAttribute("name", "Liste"), new XAttribute("sheetId", 1), new XAttribute(Relations + "id", link.Id)))));
        var lines = new[] { headers }.Concat(rows).Select((row, i) => new XElement(Sheet + "row", new XAttribute("r", i + 1), row.Select((text, c) => Cell(text, c, i + 1, i == 0))));
        Save(sheet, new XElement(Sheet + "worksheet", new XElement(Sheet + "sheetData", lines)));
    }

    /// <summary>Reads the first sheet, titles included. Missing cells come back as empty texts.</summary>
    internal static IReadOnlyList<IReadOnlyList<string>> Read(Stream stream)
    {
        using var package = Package.Open(stream, FileMode.Open, FileAccess.Read);
        var book = package.GetPart(PackUriHelper.ResolvePartUri(new Uri("/", UriKind.Relative), package.GetRelationshipsByType(OfficeRelations + "/officeDocument").First().TargetUri));
        var first = Load(book).Descendants(Sheet + "sheet").First();
        var sheet = package.GetPart(PackUriHelper.ResolvePartUri(book.Uri, book.GetRelationship((string)first.Attribute(Relations + "id")).TargetUri));
        var shared = book.GetRelationshipsByType(OfficeRelations + "/sharedStrings")
            .SelectMany(r => Load(package.GetPart(PackUriHelper.ResolvePartUri(book.Uri, r.TargetUri))).Descendants(Sheet + "si"))
            .Select(si => string.Concat(si.Descendants(Sheet + "t").Select(t => t.Value))).ToList();
        return Load(sheet).Descendants(Sheet + "row").Select(row => ReadRow(row, shared)).ToList();
    }

    private static IReadOnlyList<string> ReadRow(XElement row, IReadOnlyList<string> shared)
    {
        var texts = new List<string>();
        foreach (var cell in row.Elements(Sheet + "c"))
        {
            var column = ColumnNumber((string)cell.Attribute("r"), texts.Count);
            while (texts.Count < column)
            {
                texts.Add(string.Empty);
            }

            var value = (string)cell.Element(Sheet + "v") ?? string.Empty;
            texts.Add((string)cell.Attribute("t") switch
            {
                "s" => shared[int.Parse(value, CultureInfo.InvariantCulture)],
                "inlineStr" => string.Concat(cell.Descendants(Sheet + "t").Select(t => t.Value)),
                _ => value,
            });
        }

        return texts;
    }

    private static XElement Cell(string text, int column, int row, bool isTitle)
    {
        var address = new XAttribute("r", ColumnName(column) + row.ToString(CultureInfo.InvariantCulture));
        return !isTitle && Regex.IsMatch(text, @"^-?\d{1,3}( \d{3})*\.\d{2}$")
            ? new XElement(Sheet + "c", address, new XElement(Sheet + "v", text.Replace(" ", string.Empty)))
            : new XElement(Sheet + "c", address, new XAttribute("t", "inlineStr"), new XElement(Sheet + "is", new XElement(Sheet + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), text)));
    }

    private static string ColumnName(int column) => (column >= 26 ? ColumnName(column / 26 - 1) : string.Empty) + (char)('A' + column % 26);

    private static int ColumnNumber(string address, int otherwise)
    {
        if (address == null)
        {
            return otherwise;
        }

        return address.TakeWhile(char.IsLetter).Aggregate(0, (number, letter) => number * 26 + letter - 'A' + 1) - 1;
    }

    private static XElement Load(PackagePart part)
    {
        using var stream = part.GetStream(FileMode.Open, FileAccess.Read);
        return XElement.Load(stream);
    }

    private static void Save(PackagePart part, XElement content)
    {
        using var writer = new StreamWriter(part.GetStream(FileMode.Create, FileAccess.Write), new UTF8Encoding(false));
        new XDocument(content).Save(writer);
    }
}
