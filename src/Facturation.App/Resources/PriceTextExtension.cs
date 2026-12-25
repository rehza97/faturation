using System;
using System.Windows.Markup;
using Facturation.App.Views.Replica;

namespace Facturation.App.Resources;

/// <summary>
/// The name of a sale price in a screen file: <c>Text="{res:PriceText Sale2.ColPrice}"</c>. It says "HT", or "TTC" (the key with ".Ttc" behind it)
/// when the prices of the shop hold the VAT.
/// </summary>
[MarkupExtensionReturnType(typeof(string))]
public sealed class PriceTextExtension : MarkupExtension
{
    /// <summary>Creates the extension for <paramref name="key"/>.</summary>
    public PriceTextExtension(string key)
    {
        Key = key;
    }

    /// <summary>The resource key.</summary>
    public string Key { get; set; }

    /// <summary>The text for a key, as the prices of the shop are.</summary>
    /// <param name="key">The resource key.</param>
    public static string For(string key) => Texts.Get(ShopTaxes.PricesHoldVat ? key + ".Ttc" : key);

    /// <inheritdoc />
    public override object ProvideValue(IServiceProvider serviceProvider) => For(Key);
}
