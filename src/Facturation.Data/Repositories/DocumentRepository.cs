using System;
using System.Collections.Generic;
using Facturation.Core.Text;
using Facturation.Data.Unit;
using Microsoft.Data.Sqlite;

namespace Facturation.Data.Repositories;

/// <summary>One line of an issued document, as sold. Frozen: later changes to the product never touch it.</summary>
public sealed class DocumentLineRecord
{
    /// <summary>Position on the document, from 1.</summary>
    public int LineNo { get; set; }

    /// <summary>The product that was sold.</summary>
    public Guid ItemId { get; set; }

    /// <summary>The product's name when it was sold.</summary>
    public string Label { get; set; }

    /// <summary>The product's SKU when it was sold, or null.</summary>
    public string Sku { get; set; }

    /// <summary>The quantity times 1000.</summary>
    public long QuantityScaled { get; set; }

    /// <summary>The tax-inclusive unit price in centimes.</summary>
    public long UnitPriceMinor { get; set; }

    /// <summary>The tax rate times 100.</summary>
    public long TaxRateScaled { get; set; }

    /// <summary>The tax contained in the line total.</summary>
    public long TaxMinor { get; set; }

    /// <summary>The line total, tax included.</summary>
    public long TotalMinor { get; set; }
}

/// <summary>One issued document (an invoice). Never changed after it is written.</summary>
public sealed class DocumentRecord
{
    /// <summary>Identifier.</summary>
    public Guid Id { get; set; }

    /// <summary>The shop.</summary>
    public Guid ShopId { get; set; }

    /// <summary>The kind, "Invoice" for now.</summary>
    public string Kind { get; set; }

    /// <summary>The series, the year for invoices ("2026").</summary>
    public string SeriesKey { get; set; }

    /// <summary>The number inside the series.</summary>
    public long Number { get; set; }

    /// <summary>The number as printed, for example "2026-000123".</summary>
    public string NumberText { get; set; }

    /// <summary>The named customer, or null for an anonymous sale.</summary>
    public Guid? CustomerId { get; set; }

    /// <summary>The customer's name when the invoice was issued, or null.</summary>
    public string BuyerName { get; set; }

    /// <summary>The customer's code when the invoice was issued, or null.</summary>
    public string BuyerCode { get; set; }

    /// <summary>The shop's legal name when the invoice was issued.</summary>
    public string SellerName { get; set; }

    /// <summary>The shop's local date of the sale, "yyyy-MM-dd".</summary>
    public string BusinessDate { get; set; }

    /// <summary>The moment it was issued.</summary>
    public DateTimeOffset IssuedAt { get; set; }

    /// <summary>Who issued it.</summary>
    public Guid IssuerId { get; set; }

    /// <summary>The total before tax.</summary>
    public long SubtotalMinor { get; set; }

    /// <summary>The tax contained in the total.</summary>
    public long TaxMinor { get; set; }

    /// <summary>What the customer pays, tax included.</summary>
    public long TotalMinor { get; set; }

    /// <summary>How much of the total has been paid (sum of the payment allocations); filled by the read methods.</summary>
    public long PaidMinor { get; set; }

    /// <summary>The lines (filled only by <see cref="DocumentRepository.FindWithLines"/> and used by <see cref="DocumentRepository.Insert"/>).</summary>
    public List<DocumentLineRecord> Lines { get; set; } = new();
}

/// <summary>Reads and writes issued documents and their lines. Both tables are append-only.</summary>
public sealed class DocumentRepository
{
    /// <summary>The kind of an ordinary sale invoice.</summary>
    public const string InvoiceKind = "Invoice";

    private const string Columns =
        "d.id, d.shop_id, d.kind, d.series_key, d.number, d.number_text, d.customer_id, d.buyer_name, d.buyer_code, d.seller_name, d.business_date, d.issued_at, d.issuer_id, d.subtotal_minor, d.tax_minor, d.total_minor, "
        + "IFNULL((SELECT SUM(a.amount_minor) FROM payment_allocation a WHERE a.document_id=d.id), 0)";

    /// <summary>Writes the document and all its lines.</summary>
    public void Insert(UnitOfWork unit, DocumentRecord document, Guid commandId)
    {
        using (var command = unit.CreateCommand(
            "INSERT INTO document(id, shop_id, kind, series_key, number, number_text, customer_id, buyer_name, buyer_code, seller_name, business_date, issued_at, issuer_id, subtotal_minor, tax_minor, total_minor, command_id) "
            + "VALUES(@id, @shop, @kind, @series, @number, @text, @customer, @buyer, @bcode, @seller, @date, @issued, @issuer, @sub, @tax, @total, @cmd)"))
        {
            command.Parameters.AddWithValue("@id", document.Id.ToString());
            command.Parameters.AddWithValue("@shop", document.ShopId.ToString());
            command.Parameters.AddWithValue("@kind", document.Kind);
            command.Parameters.AddWithValue("@series", document.SeriesKey);
            command.Parameters.AddWithValue("@number", document.Number);
            command.Parameters.AddWithValue("@text", document.NumberText);
            command.Parameters.AddWithValue("@customer", document.CustomerId.HasValue ? document.CustomerId.Value.ToString() : DBNull.Value);
            command.Parameters.AddWithValue("@buyer", (object)document.BuyerName ?? DBNull.Value);
            command.Parameters.AddWithValue("@bcode", (object)document.BuyerCode ?? DBNull.Value);
            command.Parameters.AddWithValue("@seller", document.SellerName);
            command.Parameters.AddWithValue("@date", document.BusinessDate);
            command.Parameters.AddWithValue("@issued", document.IssuedAt.ToString("o"));
            command.Parameters.AddWithValue("@issuer", document.IssuerId.ToString());
            command.Parameters.AddWithValue("@sub", document.SubtotalMinor);
            command.Parameters.AddWithValue("@tax", document.TaxMinor);
            command.Parameters.AddWithValue("@total", document.TotalMinor);
            command.Parameters.AddWithValue("@cmd", commandId.ToString());
            command.ExecuteNonQuery();
        }

        foreach (var line in document.Lines)
        {
            using var command = unit.CreateCommand(
                "INSERT INTO document_line(id, document_id, line_no, item_id, label, sku, quantity_scaled, unit_price_minor, tax_rate_scaled, tax_minor, total_minor) "
                + "VALUES(@id, @doc, @no, @item, @label, @sku, @qty, @price, @rate, @tax, @total)");
            command.Parameters.AddWithValue("@id", Guid.NewGuid().ToString());
            command.Parameters.AddWithValue("@doc", document.Id.ToString());
            command.Parameters.AddWithValue("@no", line.LineNo);
            command.Parameters.AddWithValue("@item", line.ItemId.ToString());
            command.Parameters.AddWithValue("@label", line.Label);
            command.Parameters.AddWithValue("@sku", (object)line.Sku ?? DBNull.Value);
            command.Parameters.AddWithValue("@qty", line.QuantityScaled);
            command.Parameters.AddWithValue("@price", line.UnitPriceMinor);
            command.Parameters.AddWithValue("@rate", line.TaxRateScaled);
            command.Parameters.AddWithValue("@tax", line.TaxMinor);
            command.Parameters.AddWithValue("@total", line.TotalMinor);
            command.ExecuteNonQuery();
        }
    }

    /// <summary>The shop's legal name, copied onto each invoice as the seller.</summary>
    public string SellerName(UnitOfWork unit, Guid shopId)
    {
        using var command = unit.CreateCommand("SELECT legal_name FROM shop WHERE id=@shop");
        command.Parameters.AddWithValue("@shop", shopId.ToString());
        return Convert.ToString(command.ExecuteScalar());
    }

    /// <summary>Finds a document with its lines, or null.</summary>
    public DocumentRecord FindWithLines(UnitOfWork unit, Guid id)
    {
        DocumentRecord document;
        using (var command = unit.CreateCommand("SELECT " + Columns + " FROM document d WHERE d.id=@id"))
        {
            command.Parameters.AddWithValue("@id", id.ToString());
            using var reader = command.ExecuteReader();
            document = reader.Read() ? Read(reader) : null;
        }

        if (document == null)
        {
            return null;
        }

        using var lines = unit.CreateCommand(
            "SELECT line_no, item_id, label, sku, quantity_scaled, unit_price_minor, tax_rate_scaled, tax_minor, total_minor FROM document_line WHERE document_id=@id ORDER BY line_no");
        lines.Parameters.AddWithValue("@id", id.ToString());
        using var lineReader = lines.ExecuteReader();
        while (lineReader.Read())
        {
            document.Lines.Add(new DocumentLineRecord
            {
                LineNo = (int)lineReader.GetInt64(0),
                ItemId = Guid.Parse(lineReader.GetString(1)),
                Label = lineReader.GetString(2),
                Sku = lineReader.IsDBNull(3) ? null : lineReader.GetString(3),
                QuantityScaled = lineReader.GetInt64(4),
                UnitPriceMinor = lineReader.GetInt64(5),
                TaxRateScaled = lineReader.GetInt64(6),
                TaxMinor = lineReader.GetInt64(7),
                TotalMinor = lineReader.GetInt64(8),
            });
        }

        return document;
    }

    /// <summary>
    /// One page of the shop's invoices, newest first (highest series, then highest number), optionally only those whose number or buyer name/code contains
    /// <paramref name="search"/> (ignoring case and accents). The second value is how many invoices match in all. Uses the (shop, kind, series, number) index for the order.
    /// </summary>
    public List<DocumentRecord> Page(UnitOfWork unit, Guid shopId, string search, int offset, int limit, out int total)
    {
        var words = TextFolding.Fold((search ?? string.Empty).Trim());
        var filter = words.Length == 0
            ? string.Empty
            : " AND (instr(fold(d.number_text),@q)>0 OR instr(fold(d.buyer_name),@q)>0 OR instr(fold(d.buyer_code),@q)>0)";
        using (var count = unit.CreateCommand("SELECT count(*) FROM document d WHERE d.shop_id=@shop" + filter))
        {
            count.Parameters.AddWithValue("@shop", shopId.ToString());
            if (words.Length > 0)
            {
                count.Parameters.AddWithValue("@q", words);
            }

            total = Convert.ToInt32(count.ExecuteScalar());
        }

        using var command = unit.CreateCommand(
            "SELECT " + Columns + " FROM document d WHERE d.shop_id=@shop" + filter + " ORDER BY d.series_key DESC, d.number DESC LIMIT @limit OFFSET @offset");
        command.Parameters.AddWithValue("@shop", shopId.ToString());
        if (words.Length > 0)
        {
            command.Parameters.AddWithValue("@q", words);
        }

        command.Parameters.AddWithValue("@limit", limit);
        command.Parameters.AddWithValue("@offset", offset);
        using var reader = command.ExecuteReader();
        var list = new List<DocumentRecord>();
        while (reader.Read())
        {
            list.Add(Read(reader));
        }

        return list;
    }

    private static DocumentRecord Read(SqliteDataReader reader) => new()
    {
        Id = Guid.Parse(reader.GetString(0)),
        ShopId = Guid.Parse(reader.GetString(1)),
        Kind = reader.GetString(2),
        SeriesKey = reader.GetString(3),
        Number = reader.GetInt64(4),
        NumberText = reader.GetString(5),
        CustomerId = reader.IsDBNull(6) ? null : Guid.Parse(reader.GetString(6)),
        BuyerName = reader.IsDBNull(7) ? null : reader.GetString(7),
        BuyerCode = reader.IsDBNull(8) ? null : reader.GetString(8),
        SellerName = reader.GetString(9),
        BusinessDate = reader.GetString(10),
        IssuedAt = DateTimeOffset.Parse(reader.GetString(11), System.Globalization.CultureInfo.InvariantCulture),
        IssuerId = Guid.Parse(reader.GetString(12)),
        SubtotalMinor = reader.GetInt64(13),
        TaxMinor = reader.GetInt64(14),
        TotalMinor = reader.GetInt64(15),
        PaidMinor = reader.GetInt64(16),
    };
}
