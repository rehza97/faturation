using System;
using Facturation.App.Resources;
using Facturation.Contracts.Rpc;
using Facturation.Platform.Formatting;

namespace Facturation.App.ViewModels;

/// <summary>
/// One line of the basket on the sale screen: a product and the quantity being sold. The person edits the quantity as text;
/// the amount shown for the line always comes from the service (<see cref="ShowTotal"/>), never from this screen's own arithmetic.
/// </summary>
public sealed class BasketLine : ViewModelBase
{
    private readonly Action<BasketLine> _changed;
    private string _quantityText;
    private string _totalText = string.Empty;

    /// <summary>Creates a line for one unit of <paramref name="product"/>. <paramref name="changed"/> is called when the quantity is edited.</summary>
    public BasketLine(ProductSummary product, Action<BasketLine> changed)
    {
        Product = product;
        _changed = changed;
        _quantityText = InputParser.FormatQuantity(1000);
        QuantityScaled = 1000;
        IsQuantityValid = true;
    }

    /// <summary>The product being sold, as the catalogue showed it when it was added.</summary>
    public ProductSummary Product { get; }

    /// <summary>The name.</summary>
    public string Label => Product.Label;

    /// <summary>The tax-inclusive unit price as "120,00 DA".</summary>
    public string PriceText => DinarFormatter.Format(Product.PriceMinor);

    /// <summary>The quantity as typed ("2,5").</summary>
    public string QuantityText
    {
        get => _quantityText;
        set
        {
            if (Set(ref _quantityText, value ?? string.Empty))
            {
                IsQuantityValid = InputParser.TryParseQuantity(_quantityText, allowNegative: false, out var scaled) && scaled > 0;
                QuantityScaled = IsQuantityValid ? scaled : 0;
                Raise(nameof(IsQuantityValid));
                Raise(nameof(StockWarning));
                _changed(this);
            }
        }
    }

    /// <summary>The quantity times 1000, or 0 when the text is not a valid quantity.</summary>
    public long QuantityScaled { get; private set; }

    /// <summary>False while the quantity text cannot be read (the sale cannot be issued).</summary>
    public bool IsQuantityValid { get; private set; }

    /// <summary>The line total from the service, or empty until it is known.</summary>
    public string TotalText
    {
        get => _totalText;
        private set => Set(ref _totalText, value);
    }

    /// <summary>"Stock insuffisant" when this sale takes more than was on hand when the product was listed (the sale is still allowed).</summary>
    public string StockWarning =>
        Product.StockTracked && IsQuantityValid && QuantityScaled > Product.OnHandScaled ? Texts.Get("Sale.LowStock") : string.Empty;

    /// <summary>Shows the total the service worked out for this line.</summary>
    public void ShowTotal(long totalMinor) => TotalText = DinarFormatter.Format(totalMinor);

    /// <summary>Clears the total when the service could not work it out.</summary>
    public void ClearTotal() => TotalText = string.Empty;
}
