using System.Globalization;
using System.Reflection;
using System.Resources;

namespace Facturation.App.Resources;

/// <summary>
/// The one way screens get user-visible text: <c>Texts.Get("Error.Unexpected.Title")</c>.
/// The text lives in <c>Resources/Strings/Strings.resx</c> (French). A missing key returns the key itself in brackets, so a typo is
/// visible on screen instead of crashing the shop.
/// </summary>
public static class Texts
{
    private static readonly ResourceManager Manager = new("Facturation.App.Resources.Strings.Strings", Assembly.GetExecutingAssembly());

    /// <summary>Returns the text for <paramref name="key"/>.</summary>
    public static string Get(string key) => Manager.GetString(key) ?? "[" + key + "]";

    /// <summary>Returns the text for <paramref name="key"/> with <c>{0}</c>, <c>{1}</c> filled in (for example a name or a number of minutes).</summary>
    public static string Format(string key, params object[] values) => string.Format(CultureInfo.CurrentCulture, Get(key), values);
}
