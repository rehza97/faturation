using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Facturation.App.Resources;
using Facturation.App.Services;
using Facturation.Contracts.Security;

namespace Facturation.App.Views.Replica;

/// <summary>
/// Edits one basket line. The percent box changes the price asked: a minus sign is a discount, a plus sign an increase.
/// Nothing is changed in the line until OK is pressed with a price and a quantity that can be read.
/// </summary>
public partial class LineEditorDialog : UserControl
{
    private readonly SaleLine _line;
    private bool _updating;

    /// <summary>Creates the editor for a line.</summary>
    /// <param name="line">The line to edit.</param>
    public LineEditorDialog(SaleLine line)
    {
        _line = line;
        InitializeComponent();
        ArticleName.Text = line.Article.Name;
        ListPrice.Text = Texts.Format("Line2.PerUnit", ScreenAmounts.WithSymbol(line.Article.Price));
        Costs.Text = Texts.Format("Line2.Costs", ScreenAmounts.WithSymbol(line.Article.Cost));
        Costs.Visibility = Access.May(RightsCatalog.SeeCosts) ? Visibility.Visible : Visibility.Hidden;
        SoldBox.IsEnabled = PercentBox.IsEnabled = line.IsReturn || Access.May(RightsCatalog.Discount);
        SoldBox.Text = line.PriceText;
        QuantityBox.Text = line.Quantity.ToString("0.###", CultureInfo.InvariantCulture);
        IsDelivered.IsChecked = line.Delivered;
        NotDelivered.IsChecked = !line.Delivered;
        Loaded += (_, _) => QuantityBox.Focus();
    }

    /// <summary>True once the line was changed with OK.</summary>
    public bool Changed { get; private set; }

    private static bool TryReadPercent(string text, out decimal percent) =>
        decimal.TryParse((text ?? string.Empty).Replace(',', '.'), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out percent);

    /// <summary>Changes one of the two linked boxes without the other reacting to it.</summary>
    private void SetQuietly(TextBox box, string text)
    {
        _updating = true;
        box.Text = text;
        _updating = false;
    }

    private void OnSoldChanged(object sender, TextChangedEventArgs e)
    {
        if (!_updating && _line.Article.Price > 0 && ScreenAmounts.TryParse(SoldBox.Text, out var sold))
        {
            SetQuietly(PercentBox, ((sold / _line.Article.Price - 1m) * 100m).ToString("0.00", CultureInfo.InvariantCulture));
        }
    }

    private void OnPercentChanged(object sender, TextChangedEventArgs e)
    {
        if (!_updating && TryReadPercent(PercentBox.Text, out var percent) && percent >= -100m)
        {
            SetQuietly(SoldBox, ScreenAmounts.Format(_line.Article.Price * (1m + percent / 100m)));
        }
    }

    private void StepPercent(decimal step)
    {
        if (!PercentBox.IsEnabled)
        {
            return;
        }

        TryReadPercent(PercentBox.Text, out var percent);
        PercentBox.Text = (percent + step).ToString("0.00", CultureInfo.InvariantCulture);
    }

    private void StepQuantity(decimal step)
    {
        var quantity = ScreenAmounts.ParseOrZero(QuantityBox.Text) + step;
        if (quantity > 0)
        {
            QuantityBox.Text = quantity.ToString("0.###", CultureInfo.InvariantCulture);
        }
    }

    private void OnPercentUp(object sender, RoutedEventArgs e) => StepPercent(1m);

    private void OnPercentDown(object sender, RoutedEventArgs e) => StepPercent(-1m);

    private void OnQuantityUp(object sender, RoutedEventArgs e) => StepQuantity(1m);

    private void OnQuantityDown(object sender, RoutedEventArgs e) => StepQuantity(-1m);

    private void OnQuantityFocused(object sender, KeyboardFocusChangedEventArgs e) => QuantityBox.SelectAll();

    private void OnOk(object sender, RoutedEventArgs e)
    {
        if (!ScreenAmounts.TryParse(QuantityBox.Text, out var quantity) || quantity == 0)
        {
            QuantityBox.Focus();
            return;
        }

        if (!ScreenAmounts.TryParse(SoldBox.Text, out var price))
        {
            SoldBox.Focus();
            return;
        }

        _line.Quantity = quantity;
        _line.UnitPrice = price;
        _line.Delivered = IsDelivered.IsChecked == true;
        Changed = true;
        Window.GetWindow(this)?.Close();
    }

    private void OnClose(object sender, RoutedEventArgs e) => Window.GetWindow(this)?.Close();
}
