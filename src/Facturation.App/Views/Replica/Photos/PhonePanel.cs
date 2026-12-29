using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Facturation.App.Resources;
using Facturation.App.Services.Phone;
using Facturation.App.Views.Replica.Forms;

namespace Facturation.App.Views.Replica.Photos;

/// <summary>
/// Joins a phone in one scan: the code is there as soon as the window opens, and it opens the page that takes the photos. A phone that is not on
/// the shop's network can use a small Wi-Fi of this PC instead: one code to join it, then the page. That network closes with the window.
/// </summary>
internal sealed class PhonePanel : UserControl
{
    private readonly IReadOnlyList<string> _articles;
    private readonly Func<int, byte[], PhotoAnswer> _take;
    private readonly TextBlock _step = Line(18, FontWeights.Bold, "Phone.Step");
    private readonly TextBlock _words = Line(14, FontWeights.Normal, "Phone.Words");
    private readonly TextBlock _warning = Line(13, FontWeights.Bold, "Phone.Warning");
    private readonly Image _code = new() { Width = 270, Height = 270, Margin = new Thickness(0, 4, 0, 4) };
    private readonly Button _retry;
    private readonly Button _other;
    private readonly Button _turn;
    private readonly Button _allow;
    private PhoneLink _link;
    private bool _isClosed;
    private bool _showsPage;

    /// <summary>Creates the panel.</summary>
    /// <param name="articles">The names of the articles.</param>
    /// <param name="take">Takes in a photo of the article at a place; called on any thread.</param>
    public PhonePanel(IReadOnlyList<string> articles, Func<int, byte[], PhotoAnswer> take)
    {
        _articles = articles;
        _take = take;
        _retry = FormButtons.Create(Texts.Get("Phone.Retry"), "Phone.Retry", async (_, _) => await OpenAsync(false), 290);
        _other = FormButtons.Create(Texts.Get("Phone.OwnWiFi"), "Phone.Other", async (_, _) => await OpenAsync(_link.JoinCode == null), 290);
        _turn = FormButtons.Create(Texts.Get("Phone.Next"), "Phone.Next", (_, _) => ShowCode(!_showsPage), 290);
        _allow = FormButtons.Create(Texts.Get("Phone.Allow"), "Phone.Allow", async (_, _) => await AllowAsync(), 290);
        _warning.Foreground = Brushes.Firebrick;
        AutomationProperties.SetAutomationId(_code, "Phone.Code");
        _step.Text = Texts.Get("Phone.Offer");
        _retry.Visibility = _other.Visibility = _code.Visibility = _turn.Visibility = _allow.Visibility = Visibility.Collapsed;
        foreach (var button in new[] { _retry, _other, _turn, _allow })
        {
            button.Margin = new Thickness(0, 6, 0, 6);
            button.HorizontalAlignment = HorizontalAlignment.Left;
        }

        Content = new StackPanel { Width = 300, Children = { _warning, _allow, _step, _words, _code, _turn, _other, _retry } };
        Loaded += OnLoaded;
    }

    /// <summary>Closes the network and the page.</summary>
    internal void Close()
    {
        _isClosed = true;
        _link?.Dispose();
    }

    private static TextBlock Line(double size, FontWeight weight, string id)
    {
        var line = new TextBlock { FontSize = size, FontWeight = weight, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) };
        AutomationProperties.SetAutomationId(line, id);
        return line;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnLoaded;
        await OpenAsync(false);
    }

    private async Task OpenAsync(bool withOwnWiFi)
    {
        _link?.Dispose();
        _link = null;
        _retry.Visibility = _other.Visibility = _turn.Visibility = _code.Visibility = Visibility.Collapsed;
        _step.Text = Texts.Get("Phone.Offer");
        _words.Text = Texts.Get("Phone.Opening");
        var link = await PhoneLink.OpenAsync(_articles, _take, withOwnWiFi);
        if (_isClosed)
        {
            link?.Dispose();
            return;
        }

        if (link == null)
        {
            _words.Text = Texts.Get("Phone.NoNetwork");
            _retry.Visibility = Visibility.Visible;
            return;
        }

        _link = link;
        link.PhoneJoined += () => Dispatcher.BeginInvoke(new Action(() => WhileOpen(link, () => ShowCode(true))));
        link.PageOpened += () => Dispatcher.BeginInvoke(new Action(() => WhileOpen(link, ShowJoined)));
        var isOwnWiFi = link.JoinCode != null;
        ((TextBlock)_other.Content).Text = Texts.Get(isOwnWiFi ? "Phone.ShopWiFi" : "Phone.OwnWiFi");
        _other.Visibility = isOwnWiFi && PhoneAddresses.OnShopNetwork() == null ? Visibility.Collapsed : Visibility.Visible;
        ShowCode(!isOwnWiFi);
        if (withOwnWiFi && !isOwnWiFi)
        {
            _words.Text = Texts.Get("Phone.NoOwnWiFi");
            _other.Visibility = Visibility.Collapsed;
        }

        await CheckFirewallAsync();
    }

    /// <summary>What a phone did on a network that was given up meanwhile no longer counts.</summary>
    private void WhileOpen(PhoneLink link, Action show)
    {
        if (link == _link)
        {
            show();
        }
    }

    private void ShowCode(bool page)
    {
        _showsPage = page;
        _code.Source = QrPicture.Draw(page ? _link.Url : _link.JoinCode);
        _code.Visibility = Visibility.Visible;
        _step.Text = Texts.Get(!page ? "Phone.JoinStep" : _link.JoinCode == null ? "Phone.OneStep" : "Phone.PageStep");
        _words.Text = !page ? Texts.Format("Phone.JoinWords", _link.NetworkName, _link.NetworkPassword)
            : _link.JoinCode == null ? Texts.Format("Phone.SameNetwork", _link.Url)
            : Texts.Format("Phone.PageWords", _link.Url);
        ((TextBlock)_turn.Content).Text = Texts.Get(page ? "Phone.Back" : "Phone.Next");
        _turn.Visibility = _link.JoinCode == null ? Visibility.Collapsed : Visibility.Visible;
    }

    private void ShowJoined()
    {
        _step.Text = Texts.Get("Phone.Joined");
        _words.Text = Texts.Get("Phone.JoinedWords");
    }

    /// <summary>Says it first when Windows would stop the phone: the codes are of no use until then.</summary>
    private async Task CheckFirewallAsync()
    {
        var isOpen = await PhoneFirewall.IsOpenAsync();
        _warning.Text = isOpen ? string.Empty : Texts.Get("Phone.Blocked");
        _allow.Visibility = isOpen ? Visibility.Collapsed : Visibility.Visible;
    }

    private async Task AllowAsync()
    {
        _allow.IsEnabled = false;
        await PhoneFirewall.OpenAsync();
        await CheckFirewallAsync();
        _allow.IsEnabled = true;
    }
}
