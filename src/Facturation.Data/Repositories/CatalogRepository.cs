using System;
using System.Collections.Generic;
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

    /// <summary>Finds a product by SKU, ignoring letter case, or null.</summary>
    public ProductRecord FindBySku(UnitOfWork unit, string sku)
    {
        using var command = unit.CreateCommand("SELECT " + Columns + " FROM catalog_item WHERE lower(sku)=lower(@code)");
        command.Parameters.AddWithValue("@code", sku);
        return ReadOne(command);
    }

    /// <summary>Finds a product by barcode, ignoring letter case, or null.</summary>
    public ProductRecord FindByBarcode(UnitOfWork unit, string barcode)
    {
        using var command = unit.CreateCommand("SELECT " + Columns + " FROM catalog_item WHERE lower(barcode)=lower(@code)");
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

    /// <summary>Every product by label, with its stock on hand (services show 0).</summary>
    public List<ProductRecord> ListWithStock(UnitOfWork unit)
    {
        using var command = unit.CreateCommand(
            "SELECT c.id, c.shop_id, c.label, c.sku, c.barcode, c.price_minor, c.tax_rate_scaled, c.stock_tracked, c.active, "
            + "IFNULL((SELECT SUM(b.quantity_scaled) FROM stock_balance b WHERE b.item_id=c.id AND b.condition='Available'), 0) "
            + "FROM catalog_item c ORDER BY lower(c.label), c.id");
        using var reader = command.ExecuteReader();
        var list = new List<ProductRecord>();
        while (reader.Read())
        {
            var product = Read(reader);
            product.OnHandScaled = reader.GetInt64(9);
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
