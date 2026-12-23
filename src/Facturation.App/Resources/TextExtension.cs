using System;
using System.Windows.Markup;

namespace Facturation.App.Resources;

/// <summary>
/// Lets a screen file ask for French text without writing any: <c>Text="{res:Text SignIn.Title}"</c>.
/// The words live only in <c>Strings.resx</c>; a test checks that every key used in a screen exists there.
/// </summary>
[MarkupExtensionReturnType(typeof(string))]
public sealed class TextExtension : MarkupExtension
{
    /// <summary>Creates the extension for <paramref name="key"/>.</summary>
    public TextExtension(string key)
    {
        Key = key;
    }

    /// <summary>The resource key.</summary>
    public string Key { get; set; }

    /// <inheritdoc />
    public override object ProvideValue(IServiceProvider serviceProvider) => Texts.Get(Key);
}
