using System;
using System.Collections.Generic;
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
using Facturation.Contracts.Security;

namespace Facturation.App.Views.Replica.Screens;

/// <summary>
/// What each person may do: a tree of tick boxes by menu, and the article families the person may sell. Nothing changes until "Enregistrer".
/// The owner, who always has every right, and the inspector, whose rights are fixed, are not listed.
/// </summary>
internal sealed class RightsScreen : UserControl
{
    private readonly ComboBox _user = new() { Width = 300, Height = 28, MinHeight = 0, Padding = new Thickness(5, 0, 5, 0), VerticalContentAlignment = VerticalAlignment.Center, FontSize = 14, DisplayMemberPath = "Value" };
    private readonly TreeView _tree = new() { BorderThickness = new Thickness(1), Margin = new Thickness(18, 8, 18, 8) };
    private readonly TextBlock _message = new() { FontSize = 13, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
    private readonly Button _save;
    private readonly Dictionary<string, CheckBox> _rights = new(StringComparer.Ordinal);
    private readonly Dictionary<string, CheckBox> _families = new(StringComparer.Ordinal);
    private readonly Dictionary<TreeViewItem, CheckBox> _groups = new();
    private IReadOnlyList<UserSummary> _people = Array.Empty<UserSummary>();
    private readonly string _wantedId;
    private bool _isShowingGroups;

    /// <summary>Creates the screen.</summary>
    /// <param name="userId">The person to show first, or null for the first one.</param>
    public RightsScreen(string userId = null)
    {
        _wantedId = userId;
        _user.SelectionChanged += (_, _) => ShowTree();
        AutomationProperties.SetAutomationId(_user, "Rights.User");
        AutomationProperties.SetAutomationId(_tree, "Rights.Tree");
        AutomationProperties.SetAutomationId(_message, "Rights.Message");
        var top = new StackPanel
        {
            Margin = new Thickness(18, 6, 18, 0),
            Children =
            {
                new TextBlock { Text = Texts.Get("Label.DroitsDAcces"), FontSize = 34 },
                new StackPanel { Orientation = Orientation.Horizontal, Children = { new TextBlock { Text = Texts.Get("Label.Utilisateur2"), FontSize = 14, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) }, _user } },
                new TextBlock { Text = Texts.Get("Rights.Fixed"), FontSize = 13, Foreground = Brushes.DimGray, Margin = new Thickness(0, 6, 0, 0) },
            },
        };
        _save = FormButtons.Create(Texts.Get("Rights.Save"), "Rights.Save", (_, _) => Save());
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Children = { _save, FormButtons.Create(Texts.Get("Label.Fermer"), "Rights.Close", (_, _) => Window.GetWindow(this)?.Close()) } };
        DockPanel.SetDock(buttons, Dock.Right);
        var bottom = new DockPanel { Margin = new Thickness(18, 0, 8, 12), Children = { buttons, _message } };
        DockPanel.SetDock(top, Dock.Top);
        DockPanel.SetDock(bottom, Dock.Bottom);
        Content = new DockPanel { Background = Brushes.White, Children = { top, bottom, _tree } };
        Loaded += (_, _) => Load();
    }

    private UserSummary Person => _people.FirstOrDefault(p => p.Id == (_user.SelectedItem as KeyValuePair<string, string>?)?.Key);

    private async void Load()
    {
        var problem = Texts.Get("Shop.NotLoaded");
        if (RightsDesk.Current != null)
        {
            (_people, problem) = await RightsDesk.Current.ReadAsync();
        }

        _user.ItemsSource = _people.Select(p => new KeyValuePair<string, string>(p.Id, p.Username + " (" + RoleNames.For(p.Role) + ")")).ToList();
        _user.SelectedIndex = Math.Max(0, _people.ToList().FindIndex(p => p.Id == _wantedId));
        _save.IsEnabled = _people.Count > 0;
        Say(problem ?? (_people.Count == 0 ? Texts.Get("Rights.Nobody") : string.Empty), true);
    }

    private void Say(string text, bool isProblem)
    {
        _message.Text = text;
        _message.Foreground = isProblem ? Brushes.Firebrick : Brushes.DarkGreen;
    }

    private void ShowTree()
    {
        _tree.Items.Clear();
        _rights.Clear();
        _families.Clear();
        _groups.Clear();
        if (Person is not { } person)
        {
            return;
        }

        Say(string.Empty, false);
        foreach (var group in RightsCatalog.All.GroupBy(r => r.Group))
        {
            AddGroup("Right.Group." + group.Key, group.Select(r => (r.Key, Texts.Get("Right." + r.Key), person.Rights.Contains(r.Key))), _rights);
        }

        if (ShopBook.Families.Count > 0)
        {
            AddGroup("Right.Group.Families", ShopBook.Families.Select(f => (f, f, !person.Rights.Contains(RightsCatalog.RefusedFamily + f))), _families);
        }
    }

    private void AddGroup(string titleKey, IEnumerable<(string Key, string Text, bool IsTicked)> items, Dictionary<string, CheckBox> into)
    {
        var all = Box(Texts.Get(titleKey), titleKey, false);
        var node = new TreeViewItem { Header = all, IsExpanded = true };
        var boxes = new List<CheckBox>();
        foreach (var (key, text, isTicked) in items)
        {
            var box = Box(text, "Right." + key, isTicked);
            box.Checked += (_, _) => FollowNeeds(key, true);
            box.Unchecked += (_, _) => FollowNeeds(key, false);
            into[key] = box;
            boxes.Add(box);
            node.Items.Add(new TreeViewItem { Header = box });
        }

        all.Checked += (_, _) => TickAll(boxes, true);
        all.Unchecked += (_, _) => TickAll(boxes, false);
        _groups[node] = all;
        _tree.Items.Add(node);
        ShowGroups();
    }

    private void TickAll(List<CheckBox> boxes, bool isTicked)
    {
        if (!_isShowingGroups)
        {
            boxes.ForEach(b => b.IsChecked = isTicked);
        }
    }

    /// <summary>A right that needs another one brings it along; taking a right away takes away those that need it.</summary>
    private void FollowNeeds(string key, bool isGiven)
    {
        if (isGiven && RightsCatalog.All.FirstOrDefault(r => r.Key == key)?.Needs is { } needed)
        {
            _rights[needed].IsChecked = true; // its own event brings along what it needs in turn
        }

        foreach (var follower in RightsCatalog.All.Where(r => !isGiven && r.Needs == key))
        {
            _rights[follower.Key].IsChecked = false;
        }

        ShowGroups();
    }

    /// <summary>A group is ticked when everything in it is, and empty when nothing is.</summary>
    private void ShowGroups()
    {
        _isShowingGroups = true;
        foreach (var group in _groups)
        {
            var ticked = group.Key.Items.Cast<TreeViewItem>().Select(i => ((CheckBox)i.Header).IsChecked == true).ToList();
            group.Value.IsChecked = ticked.TrueForAll(t => t) ? true : ticked.Contains(true) ? null : false;
        }

        _isShowingGroups = false;
    }

    private async void Save()
    {
        if (Person is not { } person)
        {
            return;
        }

        _save.IsEnabled = _user.IsEnabled = _tree.IsEnabled = false;
        var rights = _rights.Where(r => r.Value.IsChecked == true).Select(r => r.Key).ToList();
        var refused = _families.Where(f => f.Value.IsChecked != true).Select(f => f.Key).ToList();
        var problem = await RightsDesk.Current.SaveAsync(person.Id, rights, refused);
        _save.IsEnabled = _user.IsEnabled = _tree.IsEnabled = true;
        if (problem == null)
        {
            person.Rights = rights.Concat(refused.Select(f => RightsCatalog.RefusedFamily + f)).ToList();
        }

        Say(problem ?? Texts.Format("Rights.Saved", person.Username), problem != null);
    }

    private static CheckBox Box(string text, string automationId, bool isTicked)
    {
        var box = new CheckBox { Content = new TextBlock { Text = text, FontSize = 14 }, IsChecked = isTicked, Margin = new Thickness(0, 1, 0, 1) };
        AutomationProperties.SetName(box, text);
        AutomationProperties.SetAutomationId(box, automationId);
        return box;
    }
}
