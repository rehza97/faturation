using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;

namespace Facturation.App.Views.Replica;

/// <summary>Asks until when the unpaid part of a sale or a purchase may wait.</summary>
public partial class DueDateDialog : UserControl
{
    private readonly DateTime _start;

    /// <summary>Creates the dialog; the first choice is one week.</summary>
    /// <param name="start">The day the delay starts.</param>
    /// <param name="agreed">The day agreed earlier, proposed first, or null.</param>
    public DueDateDialog(DateTime start, DateTime? agreed = null)
    {
        _start = start.Date;
        DueDate = _start.AddDays(7);
        InitializeComponent();
        CustomDate.SelectedDate = DueDate;
        ShowDate();
        if (agreed != null)
        {
            Custom.IsChecked = true;
            CustomDate.SelectedDate = agreed;
        }
    }

    /// <summary>The date chosen.</summary>
    public DateTime DueDate { get; private set; }

    /// <summary>True once the date was confirmed with OK.</summary>
    public bool Accepted { get; private set; }

    private void ShowDate() => UntilText.Text = DueDate.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    private void OnDelayChosen(object sender, RoutedEventArgs e)
    {
        if (!IsInitialized)
        {
            return;
        }

        var custom = Custom.IsChecked == true;
        CustomDate.Visibility = custom ? Visibility.Visible : Visibility.Hidden;
        if (custom)
        {
            CustomDate.SelectedDate = DueDate;
            return;
        }

        DueDate = Month1.IsChecked == true ? _start.AddMonths(1)
            : Month2.IsChecked == true ? _start.AddMonths(2)
            : Month3.IsChecked == true ? _start.AddMonths(3)
            : _start.AddDays(7);
        ShowDate();
    }

    private void OnCustomDateChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Custom.IsChecked == true && CustomDate.SelectedDate is { } date)
        {
            DueDate = date;
            ShowDate();
        }
    }

    private void OnOk(object sender, RoutedEventArgs e)
    {
        Accepted = true;
        Window.GetWindow(this)?.Close();
    }
}
