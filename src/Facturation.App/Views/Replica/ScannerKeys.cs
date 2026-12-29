using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Facturation.App.Views.Replica;

/// <summary>
/// Listens to a barcode scanner in a whole window: wherever the cursor is, and whether the scanner ends a code with Enter, with Tab or with
/// nothing. A box the code was typed into by mistake gets its text back.
/// </summary>
internal sealed class ScannerKeys
{
    /// <summary>An Enter this soon after a code that was already taken still belongs to it, and must not add the article twice.</summary>
    private const int LateEnter = 400;

    private readonly ScanBurst _burst = new();
    private readonly DispatcherTimer _pause = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(3 * ScanBurst.LongestGap) };
    private readonly Action<string> _scanned;
    private Action _giveBack;
    private int _keyTime;
    private int? _takenAt;

    private ScannerKeys(Window window, Action<string> scanned)
    {
        _scanned = scanned;
        _pause.Tick += (_, _) => Take(_keyTime);
        window.PreviewKeyDown += OnKey;
        window.PreviewTextInput += OnText;
        window.Closed += (_, _) => _pause.Stop();
    }

    /// <summary>Starts listening until the window closes.</summary>
    /// <param name="window">The window.</param>
    /// <param name="scanned">Called with each code.</param>
    internal static void Listen(Window window, Action<string> scanned) => _ = new ScannerKeys(window, scanned);

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Tab)
        {
            if (_burst.IsScan)
            {
                e.Handled = true;
                Take(e.Timestamp);
            }
            else if (_takenAt is { } taken && unchecked(e.Timestamp - taken) <= LateEnter)
            {
                e.Handled = true;
                _takenAt = null;
            }

            _burst.Clear();
        }
        else if (e.IsRepeat)
        {
            _burst.Clear(); // a key held down also types fast
        }

        _keyTime = e.Timestamp;
    }

    private void OnText(object sender, TextCompositionEventArgs e)
    {
        if (e.Text.Length == 0 || char.IsControl(e.Text[0]))
        {
            return;
        }

        if (_burst.Add(e.Text, _keyTime))
        {
            _giveBack = Remember(e.OriginalSource as DependencyObject);
        }

        _takenAt = null;
        _pause.Stop();
        if (_burst.IsScan)
        {
            _pause.Start();
        }
    }

    private void Take(int time)
    {
        _pause.Stop();
        if (!_burst.IsScan)
        {
            return;
        }

        var code = _burst.Code;
        _burst.Clear();
        _takenAt = time;
        _giveBack?.Invoke();
        _giveBack = null;
        _scanned(code);
    }

    /// <summary>What to do to undo the typing: the text of a box, or the choice of a list of names.</summary>
    private static Action Remember(DependencyObject source)
    {
        for (var part = source; part is Visual; part = VisualTreeHelper.GetParent(part))
        {
            if (part is ComboBox list)
            {
                var (choice, words) = (list.SelectedItem, list.Text);
                return () =>
                {
                    list.SelectedItem = choice;
                    if (list.IsEditable)
                    {
                        list.Text = words;
                    }
                };
            }
        }

        if (source is TextBox box)
        {
            var before = box.Text;
            return () => box.Text = before;
        }

        return null;
    }
}
