using System.Windows;
using System.Windows.Controls;

namespace Facturation.App.Views.Shared;

/// <summary>
/// The frame every list screen uses: a white window floating over the dark home board, with a big title, a small period caption,
/// a row of icon buttons, filter groups, the table (the content) and a totals footer. The screens only fill the slots.
/// </summary>
public class ListWindow : ContentControl
{
    /// <summary>The thin menu line above the title (Fermer, Rafraîchir, Exporter); empty for none.</summary>
    public static readonly DependencyProperty TopBarProperty =
        DependencyProperty.Register(nameof(TopBar), typeof(object), typeof(ListWindow));

    /// <summary>The colour of the band behind the title (clear by default; some windows show a grey band).</summary>
    public static readonly DependencyProperty TitleBackgroundProperty =
        DependencyProperty.Register(nameof(TitleBackground), typeof(System.Windows.Media.Brush), typeof(ListWindow));

    /// <summary>The big title, for example "Dictionnaire d'articles".</summary>
    public static readonly DependencyProperty TitleProperty =
        DependencyProperty.Register(nameof(Title), typeof(string), typeof(ListWindow));

    /// <summary>The small caption next to the title, for example "Du jour"; empty for none.</summary>
    public static readonly DependencyProperty PeriodProperty =
        DependencyProperty.Register(nameof(Period), typeof(string), typeof(ListWindow));

    /// <summary>The icon buttons on the left (Ajouter, Supprimer, Modifier ...).</summary>
    public static readonly DependencyProperty ToolbarProperty =
        DependencyProperty.Register(nameof(Toolbar), typeof(object), typeof(ListWindow));

    /// <summary>The radio groups and search box placed between the two button groups.</summary>
    public static readonly DependencyProperty FiltersProperty =
        DependencyProperty.Register(nameof(Filters), typeof(object), typeof(ListWindow));

    /// <summary>The buttons on the right (Excel, Imprimer, Fermer).</summary>
    public static readonly DependencyProperty TrailingProperty =
        DependencyProperty.Register(nameof(Trailing), typeof(object), typeof(ListWindow));

    /// <summary>The line under the table: counts and totals.</summary>
    public static readonly DependencyProperty FooterProperty =
        DependencyProperty.Register(nameof(Footer), typeof(object), typeof(ListWindow));

    /// <summary>Raised when the person presses the Fermer button of the window; the shell answers by showing the home page.</summary>
    public static readonly RoutedEvent CloseRequestedEvent =
        EventManager.RegisterRoutedEvent(nameof(CloseRequested), RoutingStrategy.Bubble, typeof(RoutedEventHandler), typeof(ListWindow));

    static ListWindow()
    {
        DefaultStyleKeyProperty.OverrideMetadata(typeof(ListWindow), new FrameworkPropertyMetadata(typeof(ListWindow)));
    }

    /// <summary>Raised when Fermer is pressed.</summary>
    public event RoutedEventHandler CloseRequested
    {
        add => AddHandler(CloseRequestedEvent, value);
        remove => RemoveHandler(CloseRequestedEvent, value);
    }

    /// <summary>The colour of the band behind the title.</summary>
    public System.Windows.Media.Brush TitleBackground
    {
        get => (System.Windows.Media.Brush)GetValue(TitleBackgroundProperty);
        set => SetValue(TitleBackgroundProperty, value);
    }

    /// <summary>The thin menu line above the title.</summary>
    public object TopBar
    {
        get => GetValue(TopBarProperty);
        set => SetValue(TopBarProperty, value);
    }

    /// <summary>The big title.</summary>
    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    /// <summary>The small period caption.</summary>
    public string Period
    {
        get => (string)GetValue(PeriodProperty);
        set => SetValue(PeriodProperty, value);
    }

    /// <summary>The left icon buttons.</summary>
    public object Toolbar
    {
        get => GetValue(ToolbarProperty);
        set => SetValue(ToolbarProperty, value);
    }

    /// <summary>The filter groups.</summary>
    public object Filters
    {
        get => GetValue(FiltersProperty);
        set => SetValue(FiltersProperty, value);
    }

    /// <summary>The right icon buttons.</summary>
    public object Trailing
    {
        get => GetValue(TrailingProperty);
        set => SetValue(TrailingProperty, value);
    }

    /// <summary>The totals footer.</summary>
    public object Footer
    {
        get => GetValue(FooterProperty);
        set => SetValue(FooterProperty, value);
    }

    /// <summary>Asks the shell to close this window. Called by the Fermer button.</summary>
    public void RequestClose() => RaiseEvent(new RoutedEventArgs(CloseRequestedEvent, this));
}
