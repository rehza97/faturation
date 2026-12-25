using System;

namespace Facturation.App.Views.Replica;

/// <summary>Turns dinars and quantities into the whole numbers the service stores, and back.</summary>
internal static class ShopUnits
{
    /// <summary>More than any amount the service accepts. A larger number typed by mistake is cut to this, so the service refuses it calmly.</summary>
    private const decimal Beyond = 1_000_000_000_000_000m;

    /// <summary>Dinars to centimes, or a percentage to hundredths. A third decimal is rounded.</summary>
    internal static long ToCentimes(decimal amount) => Whole(amount, 100m);

    /// <summary>A quantity to thousandths.</summary>
    internal static long ToThousandths(decimal quantity) => Whole(quantity, 1000m);

    /// <summary>Centimes to dinars, or hundredths to a percentage.</summary>
    internal static decimal FromCentimes(long minor) => minor / 100m;

    /// <summary>Thousandths to a quantity.</summary>
    internal static decimal FromThousandths(long scaled) => scaled / 1000m;

    private static long Whole(decimal value, decimal scale) =>
        (long)Math.Round(Math.Max(-Beyond, Math.Min(Beyond, value)) * scale, 0, MidpointRounding.AwayFromZero);
}
