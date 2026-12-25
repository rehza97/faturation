using System.Globalization;
using System.Linq;

namespace Facturation.App.Views.Replica;

/// <summary>
/// The barcode a shop scale prints: a key, the article's code and the weight in grams, and often one check digit at the end.
/// The key and the two lengths are settings.
/// </summary>
internal static class ScaleLabel
{
    /// <summary>Reads a scale barcode.</summary>
    /// <param name="code">The code scanned.</param>
    /// <param name="article">The article it names.</param>
    /// <param name="kilograms">The weight.</param>
    /// <returns>False when it is not a scale barcode, or names no article.</returns>
    internal static bool TryRead(string code, out ShopArticle article, out decimal kilograms)
    {
        article = null;
        kilograms = 0m;
        var key = ShopSettings.Text("ScaleKey");
        var (articleDigits, weightDigits) = ((int)ShopSettings.Number("ScaleArticleDigits"), (int)ShopSettings.Number("ScaleWeightDigits"));
        var length = key.Length + articleDigits + weightDigits;
        if (key.Length == 0 || code == null || !code.StartsWith(key, System.StringComparison.Ordinal) || code.Length < length || code.Length > length + 1
            || !code.Skip(key.Length).All(c => c is >= '0' and <= '9'))
        {
            return false;
        }

        var number = code.Substring(key.Length, articleDigits);
        article = ShopArticle.Find(number) ?? ShopArticle.Find(number.TrimStart('0'));
        kilograms = decimal.Parse(code.Substring(key.Length + articleDigits, weightDigits), NumberStyles.None, CultureInfo.InvariantCulture) / 1000m;
        return article != null && kilograms > 0;
    }
}
