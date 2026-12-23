namespace Facturation.Core.Domain.Catalog;

/// <summary>
/// What makes a product valid. Pure rules with no database and no screen, so the service and the tests use exactly the same checks.
/// Money is whole centimes; the tax rate is scaled by 100 (19 % is 1900).
/// </summary>
public static class CatalogRules
{
    /// <summary>The label is empty or longer than <see cref="MaxLabelLength"/>.</summary>
    public const string InvalidLabel = "invalid_label";

    /// <summary>The SKU is longer than <see cref="MaxCodeLength"/> or holds control characters.</summary>
    public const string InvalidSku = "invalid_sku";

    /// <summary>The barcode is longer than <see cref="MaxCodeLength"/> or holds control characters.</summary>
    public const string InvalidBarcode = "invalid_barcode";

    /// <summary>The price is negative or above <see cref="MaxPriceMinor"/>.</summary>
    public const string InvalidPrice = "invalid_price";

    /// <summary>The tax rate is negative or above 100 %.</summary>
    public const string InvalidTaxRate = "invalid_tax_rate";

    /// <summary>Longest product label.</summary>
    public const int MaxLabelLength = 120;

    /// <summary>Longest SKU or barcode.</summary>
    public const int MaxCodeLength = 64;

    /// <summary>Highest price: 1 000 000 000,00 DA in centimes. Far above any real price, far below the point where sums could overflow (test E15).</summary>
    public const long MaxPriceMinor = 100_000_000_000;

    /// <summary>The highest tax rate: 100 % scaled by 100.</summary>
    public const long MaxTaxRateScaled = 10_000;

    /// <summary>Returns the first problem with these product fields, or null when they are all valid. SKU and barcode may be null (not used).</summary>
    public static string Check(string label, string sku, string barcode, long priceMinor, long taxRateScaled)
    {
        if (string.IsNullOrWhiteSpace(label) || label.Trim().Length > MaxLabelLength || HasControlCharacters(label))
        {
            return InvalidLabel;
        }

        if (!IsValidCode(sku))
        {
            return InvalidSku;
        }

        if (!IsValidCode(barcode))
        {
            return InvalidBarcode;
        }

        if (priceMinor < 0 || priceMinor > MaxPriceMinor)
        {
            return InvalidPrice;
        }

        return taxRateScaled < 0 || taxRateScaled > MaxTaxRateScaled ? InvalidTaxRate : null;
    }

    /// <summary>A code (SKU or barcode) is valid when it is absent, or 1 to 64 characters without control characters.</summary>
    private static bool IsValidCode(string code)
    {
        return code == null || (code.Trim().Length >= 1 && code.Trim().Length <= MaxCodeLength && !HasControlCharacters(code));
    }

    private static bool HasControlCharacters(string text)
    {
        foreach (var c in text)
        {
            if (char.IsControl(c))
            {
                return true;
            }
        }

        return false;
    }
}
