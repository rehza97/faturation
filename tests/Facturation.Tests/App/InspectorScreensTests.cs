using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Facturation.App.Services;
using Facturation.App.Services.Client;
using Facturation.App.ViewModels;
using Facturation.App.Views.Replica;
using Facturation.App.Views.Replica.Lists;
using Facturation.App.Views.Replica.Screens;
using Facturation.Contracts.Rpc;
using Facturation.Contracts.Security;
using Facturation.Tests.Support;
using Xunit;
using static Facturation.Tests.Support.LiveShop;

namespace Facturation.Tests.App;

/// <summary>What a tax inspector finds on the screens: every list, and no button that changes something (ADR 0034).</summary>
[Collection("ShopBook")]
public sealed class InspectorScreensTests : IDisposable
{
    private static readonly string[] Changing =
    {
        "Add", "Edit", "Delete", "Cancel", "Remove", "Pay", "PayIn", "PayOut", "Settle", "CloseTill", "Reopen", "Return", "Invoice", "Group", "Deliver", "Reset", "Alert", "Sell", "In", "Out", "Families",
    };

    public void Dispose()
    {
        Access.Current = RightsCatalog.Of("Owner");
        Access.IsReadOnly = false;
    }

    private static void BecomeInspector()
    {
        Access.Current = RightsCatalog.Of(RightsCatalog.InspectorRole);
        Access.IsReadOnly = true;
    }

    /// <summary>Every list of the program that needs no record to open.</summary>
    private static List<RecordListDefinition> EveryList()
    {
        const BindingFlags Any = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        var article = new ShopArticle("1", "R1", "Article", "F", 1m, 100m, 50m);
        var made = new List<RecordListDefinition>
        {
            AccountLists.Statement(ShopParty.Anonymous, true), AccountLists.Statement(ShopParty.Anonymous, false), AccountLists.BarterStatement(ShopParty.Anonymous),
            IntentLists.For(TradeKind.Order), IntentLists.For(TradeKind.Quote), ArticleLists.PriceHistory(article), ArticleLists.ReceiptsOf(article), StockLists.Trace(article),
            SalesLists.LinesOf(new TradeDocument(TradeKind.Sale, "1", ShopParty.Anonymous, new[] { new TradeLine(article, 1m, 100m, 50m) })),
        };
        foreach (var method in typeof(SalesLists).Assembly.GetTypes().Where(t => t.Namespace == typeof(SalesLists).Namespace).SelectMany(t => t.GetMethods(Any)).Where(m => m.GetParameters().Length == 0 && !m.IsGenericMethod))
        {
            if (typeof(RecordListDefinition).IsAssignableFrom(method.ReturnType))
            {
                made.Add((RecordListDefinition)method.Invoke(null, null));
            }
            else if (method.ReturnType == typeof(RecordListDefinition[]))
            {
                made.AddRange((RecordListDefinition[])method.Invoke(null, null));
            }
        }

        return made;
    }

    [Fact]
    public void No_list_offers_a_button_that_changes_something()
    {
        var ownersButtons = EveryList().SelectMany(l => l.OfferedActions).Select(a => a.Key).ToList();
        BecomeInspector();
        var lists = EveryList();
        var offered = lists.SelectMany(l => l.OfferedActions.Select(a => a.Key)).Distinct().ToList();

        Assert.True(lists.Count > 40, lists.Count.ToString());
        Assert.All(new[] { "Add", "Edit", "Cancel", "CloseTill", "PayIn" }, key => Assert.Contains(key, ownersButtons));
        Assert.Empty(offered.Intersect(Changing));
        Assert.All(new[] { "Document", "Items", "Trace", "Statement", "History", "Photos", "Summary" }, key => Assert.Contains(key, offered));
        Assert.All(lists.Where(l => l.DefaultAction != null), l => Assert.True(l.DefaultAction.IsForReading));
        Assert.Equal("Account", PartyLists.Clients().DefaultAction.Key); // a double-click would open the form for others
    }

    [Fact]
    public async Task The_home_menu_shows_the_overview_and_no_window_that_records()
    {
        var client = new FakeServiceClient
        {
            SignInResult = ClientResult<SignInInfo>.Success(new SignInInfo
            {
                Token = "t", UserId = "u-9", Username = "controleur", Role = RightsCatalog.InspectorRole, Rights = RightsCatalog.Of(RightsCatalog.InspectorRole).ToList(),
            }),
        };
        var shell = new ShellViewModel(client, delay: _ => Task.CompletedTask);
        await shell.StartAsync();
        var screen = Assert.IsType<SignInViewModel>(shell.Content);
        (screen.Username, screen.Secret) = ("controleur", "inspector-pass-1");
        await screen.SignInCommand.ExecuteAsync();

        var home = Assert.IsType<HomeViewModel>(shell.Content);
        var lines = home.Groups.SelectMany(g => g.Entries).Where(e => e.ScreenKey != null).Select(e => e.ScreenKey).ToList();
        Assert.Contains("Overview", lines);
        Assert.Contains("PurchaseHistory", lines);
        Assert.Empty(lines.Intersect(new[] { "NewSale", "NewPurchase", "ReturnChoice" }));
        Assert.Contains("Contrôleur", home.RoleLine);
        Assert.True(shell.CanSeeActivity && shell.CanUseExcel);
        Assert.False(shell.CanManageUsers || shell.CanBackUp || shell.CanImportExcel || shell.CanSeeSettings);
    }

    [Fact]
    public async Task The_overview_adds_up_a_day_without_what_was_cancelled()
    {
        using var shop = await OpenAsync();
        await Saved(ShopDesk.SaveAsync(new ShopArticle("6001", "R1", "Clavier", "F", 10m, 800m, 500m)));
        await Saved(ShopDesk.SaveAsync(true, new ShopParty("Fournisseur", 0m) { Code = "FR1" }));
        var article = ShopArticle.All.Single();
        var sale = await SavedDocument(ShopDesk.RecordAsync(Doc(TradeKind.Sale, ShopParty.Anonymous, article, 3m, 2400m)));
        var cancelled = await SavedDocument(ShopDesk.RecordAsync(Doc(TradeKind.Sale, ShopParty.Anonymous, article, 1m, 800m)));
        await Saved(ShopDesk.CancelAsync(cancelled));
        var back = Doc(TradeKind.CustomerReturn, ShopParty.Anonymous, article, 1m, 0m);
        (back.Refunded, back.SourceNumber) = (true, sale.Number);
        await SavedDocument(ShopDesk.RecordAsync(back));
        await SavedDocument(ShopDesk.RecordAsync(new TradeDocument(TradeKind.Purchase, "F-1", ShopParty.Suppliers[0], new[] { new TradeLine(article, 2m, 800m, 500m) })));
        await Saved(ShopDesk.SaveAsync(new ExpenseRecord { Type = "Divers", Recipient = "Transport", Amount = 100m, Mode = MoneyLists.Modes[0] }));

        var day = Assert.Single(ShopDay.All());

        Assert.Equal((1, 2400m, 800m, 1000m), (day.SaleCount, day.Sales, day.ClientReturns, day.Purchases));
        Assert.Equal((0m, 100m, 500m), (day.SupplierReturns, day.Expenses, day.Profit)); // (2400 - 800) - (3 - 1) x 500 - 100
        Assert.Equal(ProfitLine.All().Sum(p => p.Profit), day.Profit);
    }

    private static TradeDocument Doc(TradeKind kind, ShopParty party, ShopArticle article, decimal quantity, decimal paid) =>
        new(kind, null, party, new[] { new TradeLine(article, quantity, 800m, 500m) }) { Paid = paid, Mode = MoneyLists.Modes[0] };
}
