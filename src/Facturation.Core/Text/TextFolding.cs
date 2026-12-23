using System.Globalization;
using System.Text;

namespace Facturation.Core.Text;

/// <summary>
/// Makes text comparable for searching: lower case with accents removed, so typing "cafe" finds "Café" and "epicerie" finds "Épicerie".
/// The service registers this as the <c>fold</c> function inside the database so a search runs there, not on the screen.
/// </summary>
public static class TextFolding
{
    /// <summary>Returns the text in lower case without accents. Null becomes an empty text.</summary>
    public static string Fold(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var decomposed = text.Normalize(NormalizationForm.FormD);
        var result = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                result.Append(char.ToLowerInvariant(c));
            }
        }

        return result.ToString().Normalize(NormalizationForm.FormC);
    }
}
