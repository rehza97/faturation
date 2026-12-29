using System;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Facturation.App.Resources;
using Facturation.App.Services;
using Facturation.App.ViewModels;
using Facturation.App.Views.Replica.Forms;
using Facturation.Contracts.Rpc;
using Facturation.Platform.Backup;

namespace Facturation.App.Views.Replica;

/// <summary>Outils > Data > Sauvegarder: when the last backup was made, where the copy goes, and the button that makes both.</summary>
internal sealed class BackupScreen : UserControl
{
    private readonly BackupDesk _desk;
    private readonly TextBlock _last = Value("Backup.Last");
    private readonly TextBlock _lastCopy = Value("Backup.LastCopy");
    private readonly TextBlock _lastOnline = Value("Backup.LastOnline");
    private readonly TextBlock _target = Value("Backup.Target");
    private readonly TextBlock _step = Value("Backup.Step");
    private readonly Button _run;
    private readonly Button _choose;
    private string _targetFile;

    /// <summary>Creates the screen.</summary>
    public BackupScreen(BackupDesk desk)
    {
        _desk = desk;
        _run = FormButtons.Create(Texts.Get("Backup.Run"), "Backup.Run", OnRun, 200);
        _run.IsDefault = true;
        _choose = FormButtons.Create(Texts.Get("Backup.Choose"), "Backup.Choose", OnChoose);
        ShowTarget(BackupDesk.ProposeTarget(ShopSettings.Text("ShopName"), DateTime.Now));
        var body = new StackPanel
        {
            Margin = new Thickness(24, 14, 24, 0),
            Children =
            {
                new TextBlock { Text = Texts.Get("Backup.Explain"), FontSize = 13, TextWrapping = TextWrapping.Wrap },
                Caption("Backup.Last"), _last,
                Caption("Backup.LastCopy"), _lastCopy,
                Caption("Backup.LastOnline"), _lastOnline,
                Caption("Backup.Target"),
                new DockPanel { Children = { Docked(_choose), _target } },
                _step,
            },
        };
        Content = WindowParts.Page(Texts.Get("Backup.Title"), "#1E6FF0", body,
            _run, FormButtons.Create(Texts.Get("Label.Fermer"), "Backup.Close", (_, _) => Window.GetWindow(this)?.Close()));
        Loaded += async (_, _) => await ReadAsync();
    }

    private static TextBlock Caption(string key) => new() { Text = Texts.Get(key), FontSize = 13, Foreground = Brushes.DimGray, Margin = new Thickness(0, 10, 0, 0) };

    private static TextBlock Value(string id)
    {
        var block = new TextBlock { FontSize = 15, FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetAutomationId(block, id);
        return block;
    }

    private static UIElement Docked(UIElement element)
    {
        DockPanel.SetDock(element, Dock.Right);
        return element;
    }

    private async System.Threading.Tasks.Task ReadAsync()
    {
        var info = await _desk.DescribeAsync();
        if (!info.Ok)
        {
            _step.Text = ErrorTexts.For(info);
            return;
        }

        _last.Text = MomentText(info.Value.Files.Count > 0 ? info.Value.Files[0].MadeAt : null);
        _lastCopy.Text = MomentText(info.Value.LastCopyAt);
        _lastOnline.Text = OnlineText(info.Value);
    }

    /// <summary>The date when there is one, and a word when the next one is not simply on its way.</summary>
    internal static string OnlineText(BackupsInfo info)
    {
        var state = info.OnlineState is null or OnlineBackupStates.Sent ? null : Texts.Get("Backup.Online." + info.OnlineState);
        return state == null ? MomentText(info.LastOnlineAt) : info.LastOnlineAt == null ? state : MomentText(info.LastOnlineAt) + "  (" + state + ")";
    }

    private static string MomentText(string text) =>
        BackupDesk.Moment(text) is { } moment ? ScreenDates.Day(moment) + "  " + ScreenDates.Hour(moment) : Texts.Get("Backup.Never");

    private void ShowTarget(string file)
    {
        _targetFile = file;
        _target.Text = file ?? Texts.Get("Backup.NoTarget");
        _target.Foreground = file == null ? Brushes.Firebrick : Brushes.Black;
    }

    private void OnChoose(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Filter = Texts.Get("Backup.Filter") + "|*" + BackupArchive.Extension,
            FileName = Path.GetFileName(_targetFile) ?? BackupDesk.NameFor(ShopSettings.Text("ShopName"), DateTime.Now),
        };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true)
        {
            ShowTarget(dialog.FileName);
        }
    }

    private async void OnRun(object sender, RoutedEventArgs e)
    {
        _run.IsEnabled = _choose.IsEnabled = false;
        var problem = await _desk.BackUpAsync(_targetFile, text => _step.Text = text);
        await ReadAsync();
        _step.Text = string.Empty;
        _run.IsEnabled = _choose.IsEnabled = true;
        if (Window.GetWindow(this) is { } window)
        {
            ScreenCatalog.Notify(window, problem ?? (_targetFile == null ? Texts.Get("Backup.DoneHere") : Texts.Format("Backup.Done", _targetFile)));
        }
    }
}
