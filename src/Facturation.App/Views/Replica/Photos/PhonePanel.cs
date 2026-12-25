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
/// Joins a phone in two scans: the first code joins the small Wi-Fi of this PC, the second opens the page that takes the photos. The second code
/// comes by itself once the phone has joined. The network closes with the window.
/// </summary>
internal sealed class PhonePanel : UserControl
{
    private readonly IReadOnlyList<string> _articles;
    private readonly Func<int, byte[], PhotoAnswer> _take;
    private readonly TextBlock _step = Line(18, FontWeights.Bold, "Phone.Step");
    private readonly TextBlock _words = Line(14, FontWeights.Normal, "Phone.Words");
    private readonly TextBlock _warning = Line(13, FontWeights.Bold, "Phone.Warning");
    private readonly Image _code = new() { Width = 270, Height = 270, Margin = new Thickness(0, 4, 0, 4) };
    private readonly Button _open;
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
        _open = FormButtons.Create(Texts.Get("Phone.Open"), "Phone.Open", async (_, _) => await OpenAsync(), 290);
        _turn = FormButtons.Create(Texts.Get("Phone.Next"), "Phone.Next", (_, _) => ShowCode(!_showsPage), 290);
        _allow = FormButtons.Create(Texts.Get("Phone.Allow"), "Phone.Allow", async (_, _) => await AllowAsync(), 290);
        _warning.Foreground = Brushes.Firebrick;
        AutomationProperties.SetAutomationId(_code, "Phone.Code");
        _step.Text = Texts.Get("Phone.Offer");
        _words.Text = Texts.Get("Phone.OfferWords");
        _code.Visibility = _turn.Visibility = _allow.Visibility = Visibility.Collapsed;
        foreach (var button in new[] { _open, _turn, _allow })
        {
            button.Margin = new Thickness(0, 6, 0, 6);
            button.HorizontalAlignment = HorizontalAlignment.Left;
        }

        Content = new StackPanel { Width = 300, Children = { _warning, _allow, _step, _words, _code, _open, _turn } };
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

    private async Task OpenAsync()
    {
        _open.IsEnabled = false;
        _words.Text = Texts.Get("Phone.Opening");
        var link = await PhoneLink.OpenAsync(_articles, _take);
        if (_isClosed)
        {
            link?.Dispose();
            return;
        }

        if (link == null)
        {
            _words.Text = Texts.Get("Phone.NoNetwork");
            _open.IsEnabled = true;
            return;
        }

        _link = link;
        _open.Visibility = Visibility.Collapsed;
        link.PhoneJoined += () => Dispatcher.BeginInvoke(new Action(() => ShowCode(true)));
        link.PageOpened += () => Dispatcher.BeginInvoke(new Action(ShowJoined));
        ShowCode(link.JoinCode == null);
        await CheckFirewallAsync();
    }

    private void ShowCode(bool page)
    {
        _showsPage = page;
        _code.Source = QrPicture.Draw(page ? _link.Url : _link.JoinCode);
        _code.Visibility = Visibility.Visible;
        _step.Text = Texts.Get(page ? "Phone.PageStep" : "Phone.JoinStep");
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
