using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Facturation.App.ViewModels;

namespace Facturation.App.Views.Shared;

/// <summary>The sign-in form. The code-behind only connects the password box, which WPF does not let XAML bind.</summary>
public partial class SignInView : UserControl
{
    /// <summary>Creates the view.</summary>
    public SignInView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        Loaded += (_, _) => FocusFirstEmptyBox();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
        timer.Tick += (_, _) => ShowClock();
        Loaded += (_, _) =>
        {
            ShowClock();
            timer.Start();
        };
        Unloaded += (_, _) => timer.Stop();
    }

    /// <summary>The name is often there already; then only the password is missing.</summary>
    private void FocusFirstEmptyBox()
    {
        if (DataContext is SignInViewModel { Username.Length: > 0 })
        {
            SecretBox.Focus();
        }
        else
        {
            UsernameBox.Focus();
        }
    }

    /// <summary>The date and time at the bottom right, in French ("Jeudi  24/12/2026  01:20").</summary>
    private void ShowClock()
    {
        var now = DateTime.Now;
        var day = CultureInfo.GetCultureInfo("fr-FR").TextInfo.ToTitleCase(now.ToString("dddd", CultureInfo.GetCultureInfo("fr-FR")));
        ClockText.Text = day + "  " + now.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) + "  " + now.ToString("HH:mm", CultureInfo.InvariantCulture);
    }

    private void OnQuit(object sender, RoutedEventArgs e) => Window.GetWindow(this)?.Close();

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is SignInViewModel model)
        {
            model.ClearSecretRequested += () => SecretBox.Clear();
        }
    }

    /// <summary>After a name is chosen in the list, only the password is missing.</summary>
    private void OnNameChosen(object sender, EventArgs e)
    {
        if (UsernameBox.SelectedItem != null)
        {
            SecretBox.Focus();
        }
    }

    private void OnSecretChanged(object sender, RoutedEventArgs e)
    {
        if (DataContext is SignInViewModel model)
        {
            model.Secret = SecretBox.Password;
        }
    }
}
