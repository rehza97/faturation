using System;
using System.IO;
using System.Linq;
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

/// <summary>Outils > Data > Restaurer, and the first screen of a replacement PC: choose a backup of this PC or a file, and put the shop back as it was.</summary>
internal sealed class RestoreScreen : UserControl
{
    private readonly BackupDesk _desk;
    private readonly ListBox _list = new() { Height = 200, FontSize = 14 };
    private readonly TextBlock _chosen = new() { FontSize = 15, FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap, MinHeight = 22 };
    private readonly TextBlock _step = new() { FontSize = 15, FontWeight = FontWeights.Bold, Foreground = Brushes.Firebrick, Margin = new Thickness(0, 10, 0, 0) };
    private readonly TextBox _code = new() { FontSize = 14, Height = 30, MinHeight = 0, CharacterCasing = CharacterCasing.Upper };
    private readonly Button _restore;
    private readonly Button _fromFile;
    private BackupsInfo _info;
    private string _file;
    private BackupInfo _content;

    /// <summary>Creates the screen.</summary>
    public RestoreScreen(BackupDesk desk)
    {
        _desk = desk;
        AutomationProperties.SetAutomationId(_list, "Restore.List");
        AutomationProperties.SetAutomationId(_chosen, "Restore.Chosen");
        AutomationProperties.SetAutomationId(_code, "Restore.Code");
        AutomationProperties.SetAutomationId(_step, "Restore.Step");
        _list.SelectionChanged += (_, _) =>
        {
            if (_list.SelectedItem is ListBoxItem { Tag: string name })
            {
                Choose(Path.Combine(_info.Folder, name));
            }
        };
        _restore = FormButtons.Create(Texts.Get("Backup.Restore"), "Restore.Run", OnRestore, 130);
        _fromFile = FormButtons.Create(Texts.Get("Backup.FromFile"), "Restore.FromFile", OnFromFile, 200);
        _fromFile.HorizontalAlignment = HorizontalAlignment.Left;
        _fromFile.Margin = new Thickness(0, 8, 0, 0);
        var body = new StackPanel
        {
            Margin = new Thickness(24, 10, 24, 0),
            Children = { Caption("Backup.OnThisPc"), _list, _fromFile, Caption("Backup.Selected"), _chosen, Caption("Backup.Code"), _code, _step },
        };
        Content = WindowParts.Page(Texts.Get("Backup.RestoreTitle"), "#C62828", body,
            _restore, FormButtons.Create(Texts.Get("Label.Fermer"), "Restore.Close", (_, _) => Window.GetWindow(this)?.Close()));
        Loaded += async (_, _) => await ReadAsync();
    }

    /// <summary>True once the shop was replaced; the caller then goes back to the sign-in.</summary>
    internal bool IsRestored { get; private set; }

    private static TextBlock Caption(string key) => new() { Text = Texts.Get(key), FontSize = 13, Foreground = Brushes.DimGray, Margin = new Thickness(0, 8, 0, 3) };

    private static string When(string moment) => BackupDesk.Moment(moment) is { } m ? ScreenDates.Day(m) + "  " + ScreenDates.Hour(m) : moment;

    private async System.Threading.Tasks.Task ReadAsync()
    {
        var info = await _desk.DescribeAsync();
        _restore.IsEnabled = _fromFile.IsEnabled = info.Ok;
        if (!info.Ok)
        {
            _step.Text = ErrorTexts.For(info);
            return;
        }

        _info = info.Value;
        _list.ItemsSource = _info.Files.Select(f => new ListBoxItem
        {
            Tag = f.FileName,
            Content = $"{When(f.MadeAt)}     {Texts.Get("Backup.Kind." + f.Kind)}     {f.Bytes / 1048576.0:0.0} Mo",
        }).ToList();
    }

    private void Choose(string file)
    {
        BackupInfo content = null;
        try
        {
            content = BackupArchive.ReadInfo(file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Said below, like a file that is not a backup.
        }

        (_file, _content) = content == null ? (null, null) : (file, content);
        _chosen.Text = content == null ? ErrorTexts.For(BackupErrors.Unreadable) : Texts.Format("Backup.Describe", content.ShopName, When(content.MadeAt));
        _chosen.Foreground = content == null ? Brushes.Firebrick : Brushes.Black;
    }

    private void OnFromFile(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = Texts.Get("Backup.Filter") + "|*" + BackupArchive.Extension };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true)
        {
            _list.SelectedItem = null;
            Choose(dialog.FileName);
        }
    }

    private async void OnRestore(object sender, RoutedEventArgs e)
    {
        var window = Window.GetWindow(this);
        if (_file == null)
        {
            ScreenCatalog.Notify(window, Texts.Get("Backup.PickFirst"));
            return;
        }

        // Before the shop exists there is nothing to lose, so the question says what will be installed instead of what will be replaced.
        var question = SettingsStore.Current == null
            ? Texts.Format("Backup.ConfirmNew", _content.ShopName, When(_content.MadeAt))
            : Texts.Format("Backup.Confirm", When(_content.MadeAt));
        if (!ScreenCatalog.Ask(window, question, yesIsDefault: false, warning: true))
        {
            return;
        }

        _restore.IsEnabled = _fromFile.IsEnabled = _list.IsEnabled = false;
        _step.Text = Texts.Get("Backup.Restoring");
        var problem = await _desk.RestoreAsync(_file, _info, _code.Text);
        _step.Text = string.Empty;
        _restore.IsEnabled = _fromFile.IsEnabled = _list.IsEnabled = true;
        IsRestored = problem == null;
        ScreenCatalog.Notify(window, problem ?? Texts.Get("Backup.Restored"));
        if (IsRestored)
        {
            window.Close();
        }
    }
}
