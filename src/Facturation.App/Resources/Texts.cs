using System.Globalization;
using System.Linq;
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

    /// <summary>Who helps the shop: a name and a telephone, given when the program is built (installer/build.ps1), or empty.</summary>
    public static string SupportContact { get; } = Assembly.GetExecutingAssembly().GetCustomAttributes<AssemblyMetadataAttribute>()
        .FirstOrDefault(a => a.Key == "SupportContact")?.Value ?? string.Empty;

    /// <summary>Returns the text for <paramref name="key"/>.</summary>
    public static string Get(string key) => WithSupport(Manager.GetString(key) ?? "[" + key + "]", SupportContact);

    /// <summary>Puts who to call where a text says "[support]".</summary>
    internal static string WithSupport(string text, string contact) => text.Replace("[support]", contact.Length == 0 ? "le support" : "le support : " + contact);

    /// <summary>Returns the text for <paramref name="key"/> with <c>{0}</c>, <c>{1}</c> filled in (for example a name or a number of minutes).</summary>
    public static string Format(string key, params object[] values) => string.Format(CultureInfo.CurrentCulture, Get(key), values);
}
