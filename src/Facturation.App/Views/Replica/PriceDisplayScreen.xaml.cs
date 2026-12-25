using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Facturation.App.Views.Replica;

/// <summary>The customer-facing price display: a code and Enter show the made-up article and its price. Esc closes it.</summary>
public partial class PriceDisplayScreen : UserControl
{
    /// <summary>Creates the screen.</summary>
    public PriceDisplayScreen()
    {
        InitializeComponent();
        Loaded += (_, _) => Code.Focus();
    }

    private void OnCodeKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter)
        {
            return;
        }

        var article = ShopArticle.Find(Code.Text);
        ArticleName.Text = article?.Name ?? string.Empty;
        Price.Text = article == null ? string.Empty : ScreenAmounts.WithSymbol(article.Price);
        Code.Clear();
    }

    private void OnClose(object sender, RoutedEventArgs e) => Window.GetWindow(this)?.Close();

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Window.GetWindow(this)?.Close();
        }
    }
}
