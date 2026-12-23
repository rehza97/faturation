using System;
using System.Collections.Generic;
using System.Linq;
using Facturation.Core.Text;
using Facturation.Data.Unit;
using Microsoft.Data.Sqlite;

namespace Facturation.Data.Repositories;

/// <summary>Reads and writes products and services. Nothing is ever deleted: a product is switched off.</summary>
public sealed class CatalogRepository
{
    private const string Columns = "id, shop_id, label, sku, barcode, price_minor, tax_rate_scaled, stock_tracked, active";

    /// <summary>Finds a product by identifier, or null.</summary>
    public ProductRecord FindById(UnitOfWork unit, Guid id)
    {
        using var command = unit.CreateCommand("SELECT " + Columns + " FROM catalog_item WHERE id=@id");
        command.Parameters.AddWithValue("@id", id.ToString());
        return ReadOne(command);
    }

    /// <summary>
    /// Finds a product of the shop by SKU, ignoring letter case, or null. The shop and "sku IS NOT NULL" are part of the question so the
    /// database can use its index (without them it reads the whole table: 87 ms instead of 0.1 ms at 100 000 products).
    /// </summary>
    public ProductRecord FindBySku(UnitOfWork unit, Guid shopId, string sku)
    {
        using var command = unit.CreateCommand("SELECT " + Columns + " FROM catalog_item WHERE shop_id=@shop AND sku IS NOT NULL AND lower(sku)=lower(@code)");
        command.Parameters.AddWithValue("@shop", shopId.ToString());
        command.Parameters.AddWithValue("@code", sku);
        return ReadOne(command);
    }

    /// <summary>Finds a product of the shop by barcode, ignoring letter case, or null. Uses the index like <see cref="FindBySku"/>.</summary>
    public ProductRecord FindByBarcode(UnitOfWork unit, Guid shopId, string barcode)
    {
        using var command = unit.CreateCommand("SELECT " + Columns + " FROM catalog_item WHERE shop_id=@shop AND barcode IS NOT NULL AND lower(barcode)=lower(@code)");
        command.Parameters.AddWithValue("@shop", shopId.ToString());
        command.Parameters.AddWithValue("@code", barcode);
        return ReadOne(command);
    }

    /// <summary>Adds a product. The caller has already checked the codes are free.</summary>
    public void Insert(UnitOfWork unit, ProductRecord product, DateTimeOffset now)
    {
        using var command = unit.CreateCommand(
            "INSERT INTO catalog_item(id, shop_id, sku, barcode, label, stock_tracked, price_minor, tax_rate_scaled, active, created_at, updated_at) "
            + "VALUES(@id, @shop, @sku, @barcode, @label, @tracked, @price, @tax, @active, @now, @now)");
        Bind(command, product);
        command.Parameters.AddWithValue("@now", now.ToString("o"));
        command.ExecuteNonQuery();
    }

    /// <summary>Changes a product's details.</summary>
    public void Update(UnitOfWork unit, ProductRecord product, DateTimeOffset now)
    {
        using var command = unit.CreateCommand(
            "UPDATE catalog_item SET sku=@sku, barcode=@barcode, label=@label, stock_tracked=@tracked, price_minor=@price, tax_rate_scaled=@tax, active=@active, updated_at=@now WHERE id=@id");
        Bind(command, product);
        command.Parameters.AddWithValue("@now", now.ToString("o"));
        command.ExecuteNonQuery();
    }

    /// <summary>
    /// One page of the products whose name, SKU or barcode contains <paramref name="search"/> (ignoring case and accents; empty for all),
    /// in name order, with the stock on hand (services show 0). <paramref name="total"/> is how many products match in all.
    /// The stock is added only for the rows of the page.
    /// </summary>
    public List<ProductRecord> Page(UnitOfWork unit, string search, int offset, int limit, out int total)
    {
        var words = TextFolding.Fold((search ?? string.Empty).Trim());
        if (words.Length == 0)
        {
            // No search words: a plain count and the name index give the page without computing anything for every row.
            using (var count = unit.CreateCommand("SELECT count(*) FROM catalog_item"))
            {
                total = Convert.ToInt32(count.ExecuteScalar());
            }

            using var all = unit.CreateCommand(PageSql("SELECT *, 0 AS match_count FROM catalog_item ORDER BY lower(label), id LIMIT @limit OFFSET @offset"));
            all.Parameters.AddWithValue("@limit", limit);
            all.Parameters.AddWithValue("@offset", offset);
            return ReadWithStock(all, out _);
        }

        // With search words the table is read once: the same pass finds the matches, counts them and keeps the page.
        const string Where = "(instr(fold(label),@q)>0 OR instr(fold(sku),@q)>0 OR instr(fold(barcode),@q)>0)";
        List<ProductRecord> list;
        using (var command = unit.CreateCommand(PageSql(
            "SELECT *, count(*) OVER () AS match_count FROM catalog_item WHERE " + Where + " ORDER BY lower(label), id LIMIT @limit OFFSET @offset")))
        {
            command.Parameters.AddWithValue("@q", words);
            command.Parameters.AddWithValue("@limit", limit);
            command.Parameters.AddWithValue("@offset", offset);
            list = ReadWithStock(command, out total);
        }

        if (list.Count == 0 && offset > 0)
        {
            // A page past the last match carries no rows to read the count from.
            using var count = unit.CreateCommand("SELECT count(*) FROM catalog_item WHERE " + Where);
            count.Parameters.AddWithValue("@q", words);
            total = Convert.ToInt32(count.ExecuteScalar());
        }

        return list;
    }

    /// <summary>One product with its stock on hand, or null. Used to refresh a row after a change.</summary>
    public ProductRecord FindWithStock(UnitOfWork unit, Guid id)
    {
        using var command = unit.CreateCommand(PageSql("SELECT *, 0 AS match_count FROM catalog_item WHERE id=@id"));
        command.Parameters.AddWithValue("@id", id.ToString());
        return ReadWithStock(command, out _).FirstOrDefault();
    }

    /// <summary>Wraps an inner query (which already holds the LIMIT) so the stock total is worked out for the page rows only. Column 9 is the stock, column 10 the match count.</summary>
    private static string PageSql(string inner) =>
        "SELECT c.id, c.shop_id, c.label, c.sku, c.barcode, c.price_minor, c.tax_rate_scaled, c.stock_tracked, c.active, "
        + "IFNULL((SELECT SUM(b.quantity_scaled) FROM stock_balance b WHERE b.item_id=c.id AND b.condition='Available'), 0), c.match_count "
        + "FROM (" + inner + ") c ORDER BY lower(c.label), c.id";

    private static List<ProductRecord> ReadWithStock(SqliteCommand command, out int total)
    {
        total = 0;
        using var reader = command.ExecuteReader();
        var list = new List<ProductRecord>();
        while (reader.Read())
        {
            var product = Read(reader);
            product.OnHandScaled = reader.GetInt64(9);
            total = (int)reader.GetInt64(10);
            list.Add(product);
        }

        return list;
    }

    private static void Bind(SqliteCommand command, ProductRecord product)
    {
        command.Parameters.AddWithValue("@id", product.Id.ToString());
        command.Parameters.AddWithValue("@shop", product.ShopId.ToString());
        command.Parameters.AddWithValue("@sku", (object)product.Sku ?? DBNull.Value);
        command.Parameters.AddWithValue("@barcode", (object)product.Barcode ?? DBNull.Value);
        command.Parameters.AddWithValue("@label", product.Label);
        command.Parameters.AddWithValue("@tracked", product.StockTracked ? 1 : 0);
        command.Parameters.AddWithValue("@price", product.PriceMinor);
        command.Parameters.AddWithValue("@tax", product.TaxRateScaled);
        command.Parameters.AddWithValue("@active", product.Active ? 1 : 0);
    }

    private static ProductRecord ReadOne(SqliteCommand command)
    {
        using var reader = command.ExecuteReader();
        return reader.Read() ? Read(reader) : null;
    }

    private static ProductRecord Read(SqliteDataReader reader) => new()
    {
        Id = Guid.Parse(reader.GetString(0)),
        ShopId = Guid.Parse(reader.GetString(1)),
        Label = reader.GetString(2),
        Sku = reader.IsDBNull(3) ? null : reader.GetString(3),
        Barcode = reader.IsDBNull(4) ? null : reader.GetString(4),
        PriceMinor = reader.GetInt64(5),
        TaxRateScaled = reader.GetInt64(6),
        StockTracked = reader.GetInt64(7) != 0,
        Active = reader.GetInt64(8) != 0,
    };
}
