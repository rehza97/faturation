using System;
using System.Collections.Generic;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Facturation.App.Views.Replica;
using Xunit;

namespace Facturation.Tests.App;

/// <summary>A scan is taken wherever the cursor is, once, and what a person types is left alone.</summary>
public sealed class ScannerTests
{
    private const string Code = "6130001000017";

    [Theory]
    [InlineData(5, Code, true)]
    [InlineData(ScanBurst.LongestGap, "6001", true)]
    [InlineData(5, "600", false)]
    [InlineData(ScanBurst.LongestGap + 1, Code, false)]
    public void Only_a_whole_code_typed_fast_is_a_scan(int gap, string signs, bool expected)
    {
        var burst = new ScanBurst();
        var time = int.MaxValue - 10; // the clock of Windows starts again below zero
        foreach (var sign in signs)
        {
            burst.Add(sign.ToString(), time);
            time = unchecked(time + gap);
        }

        Assert.Equal(expected, burst.IsScan);
    }

    [Theory]
    [InlineData(Key.Enter)]
    [InlineData(Key.Tab)]
    [InlineData(null)]
    public void A_scan_is_taken_once_and_the_box_gets_its_text_back(Key? end) => OnScreen((box, scans) =>
    {
        box.Text = "12";
        var time = Type(box, Code, 1000, 5);
        if (end is { } key)
        {
            Assert.True(Press(box, key, time));
        }

        Wait();
        Assert.True(Press(box, Key.Enter, time + 200)); // a late Enter does not add it again
        Assert.Equal(new[] { Code }, scans);
        Assert.Equal("12", box.Text);
    });

    [Fact]
    public void What_a_person_types_stays_and_two_scans_are_two() => OnScreen((box, scans) =>
    {
        var time = Type(box, "1500", 1000, 150);
        Assert.False(Press(box, Key.Enter, time));
        Wait();
        Assert.Empty(scans);
        Assert.Equal("1500", box.Text);

        for (var i = 0; i < 2; i++)
        {
            time = Type(box, Code, time + 1000, 5);
            Press(box, Key.Enter, time);
        }

        Assert.Equal(new[] { Code, Code }, scans);
    });

    private static int Type(TextBox box, string signs, int time, int gap)
    {
        foreach (var sign in signs)
        {
            Press(box, Key.D1, time);
            box.RaiseEvent(new TextCompositionEventArgs(Keyboard.PrimaryDevice, new TextComposition(InputManager.Current, box, sign.ToString())) { RoutedEvent = UIElement.PreviewTextInputEvent });
            box.Text += sign;
            time += gap;
        }

        return time;
    }

    private static bool Press(TextBox box, Key key, int time)
    {
        var press = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(box), time, key) { RoutedEvent = UIElement.PreviewKeyDownEvent };
        box.RaiseEvent(press);
        return press.Handled;
    }

    /// <summary>Longer than the pause after which a code without an end is taken.</summary>
    private static void Wait()
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer(DispatcherPriority.ApplicationIdle) { Interval = TimeSpan.FromMilliseconds(6 * ScanBurst.LongestGap) };
        timer.Tick += (_, _) => frame.Continue = false;
        timer.Start();
        Dispatcher.PushFrame(frame);
        timer.Stop();
    }

    private static void OnScreen(Action<TextBox, List<string>> test)
    {
        Exception problem = null;
        var thread = new Thread(() =>
        {
            try
            {
                var box = new TextBox();
                var window = new Window { Content = box, Left = -3000, Top = -3000, Width = 200, Height = 100, ShowInTaskbar = false, ShowActivated = false };
                var scans = new List<string>();
                ScannerKeys.Listen(window, scans.Add);
                window.Show();
                test(box, scans);
                window.Close();
            }
            catch (Exception ex)
            {
                problem = ex;
            }

            Dispatcher.CurrentDispatcher.InvokeShutdown();
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        Assert.True(problem == null, problem?.ToString());
    }
}
