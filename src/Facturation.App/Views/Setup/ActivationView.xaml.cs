using System.Windows.Controls;

namespace Facturation.App.Views.Setup;

/// <summary>Draws the activation screen; see <see cref="ViewModels.ActivationViewModel"/>.</summary>
public partial class ActivationView : UserControl
{
    /// <summary>Creates the view.</summary>
    public ActivationView()
    {
        InitializeComponent();
        Loaded += (_, _) => KeyBox.Focus();
    }
}
