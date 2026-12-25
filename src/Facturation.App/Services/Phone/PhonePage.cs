using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Facturation.App.Resources;

namespace Facturation.App.Services.Phone;

/// <summary>The web page shown on the phone. The file photos.html holds the page; "{{Key}}" in it is a text of the program.</summary>
internal static class PhonePage
{
    private const string Item = "<section data-item=\"{0}\"><h2>{1}</h2><div class=\"photos\"></div><p class=\"state\"></p><label>{2}<input type=\"file\" accept=\"image/*\" capture=\"environment\"></label></section>";

    /// <summary>The page with one part for each article.</summary>
    internal static string Write(IReadOnlyList<string> articles)
    {
        var items = string.Concat(articles.Select((name, i) => string.Format(System.Globalization.CultureInfo.InvariantCulture, Item, i, WebUtility.HtmlEncode(name), WebUtility.HtmlEncode(Texts.Get("Phone.Take")))));
        return Regex.Replace(Template(), "{{([A-Za-z.]+)}}", m => m.Groups[1].Value == "Items" ? items : WebUtility.HtmlEncode(Texts.Get(m.Groups[1].Value)));
    }

    /// <summary>The page before its texts are filled in.</summary>
    internal static string Template()
    {
        using var stream = typeof(PhonePage).Assembly.GetManifestResourceStream("phone-photos.html");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }
}
