using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Facturation.App.Resources;
using Facturation.App.Services;
using Facturation.App.Services.Client;
using Facturation.App.Views.Replica;
using Facturation.App.Views.Replica.Documents;
using Facturation.App.Views.Replica.Screens;
using Facturation.Contracts.Rpc;
using Facturation.Contracts.Settings;
using Facturation.Platform.Ipc;
using Facturation.Tests.Support;
using Xunit;

namespace Facturation.Tests.App;

/// <summary>The settings screen, what is sent to the service, and what each applied setting changes on the screens.</summary>
[Collection("ShopBook")]
public sealed class ShopSettingsTests : IDisposable
{
    public ShopSettingsTests() => Reset();

    public void Dispose()
    {
        ShopBook.Clear();
        Reset();
    }

    private static void Reset() => ShopSettings.Load(Array.Empty<KeyValuePair<string, string>>());

    private static void Set(string name, string value)
    {
        Assert.True(SettingsCatalog.Find(name).Accepts(value), name + "=" + value);
        ShopSettings.Save(new Dictionary<string, string> { [name] = value });
    }

    private static TradeDocument Sale(params TradeLine[] lines) =>
        new(TradeKind.Sale, "001/26", new ShopParty("Client test", 0m), lines);

    private static ShopArticle Article(decimal price = 1000m, decimal cost = 600m, decimal vat = 19m) => new("9001", "R9001", "Article test", "F", 10m, price, cost) { VatRate = vat, Notes = "Note technique" };

    [Fact]
    public void Every_setting_is_on_exactly_one_tab_with_its_caption_and_a_first_value_it_accepts()
    {
        var shown = SettingsScreen.Tabs.SelectMany(t => t.Value).Where(n => n[0] != '#').ToList();
        Assert.Equal(SettingsCatalog.All.Select(s => s.Name).OrderBy(n => n), shown.OrderBy(n => n));
        Assert.All(SettingsScreen.Tabs.SelectMany(t => t.Value), n => Assert.DoesNotContain("[", Texts.Get("Set." + n.TrimStart('#'))));
        Assert.All(SettingsCatalog.All, s => Assert.True(s.Accepts(s.Default), s.Name));
    }

    [Fact]
    public void Every_choice_has_as_many_words_as_options() => Assert.All(SettingsCatalog.All.Where(s => s.Kind == SettingKind.Choice), s =>
    {
        var options = SettingsScreen.OptionsOf(s.Name).Split('|').Length;
        Assert.True(s.Accepts((options - 1).ToString()), s.Name);
        Assert.False(s.Accepts(options.ToString()), s.Name);
    });

    [Theory]
    [InlineData("Vat", "19.5", true)]
    [InlineData("Vat", "101", false)]
    [InlineData("Vat", "-1", false)]
    [InlineData("Vat", "", false)]
    [InlineData("Vat", "abc", false)]
    [InlineData("StampMax", "", true)]
    [InlineData("Decimals", "1.5", false)]
    [InlineData("Decimals", "4", false)]
    [InlineData("Credit", "2", true)]
    [InlineData("Credit", "3", false)]
    [InlineData("ShopName", " ", false)]
    [InlineData("ShopCity", "", true)]
    public void A_setting_accepts_only_what_makes_sense(string name, string value, bool accepted) => Assert.Equal(accepted, SettingsCatalog.Find(name).Accepts(value));

    [Fact]
    public void A_typed_number_is_stored_without_spaces_and_with_a_point()
    {
        Assert.Equal("1000000.5", ShopSettings.Clean(SettingsCatalog.Find("CashInvoiceMax"), " 1 000 000,5 "));
        Assert.Equal("abc", ShopSettings.Clean(SettingsCatalog.Find("Vat"), "abc"));
    }

    [Fact]
    public async Task Only_the_changes_are_sent_and_the_screens_use_them_once_saved()
    {
        var client = new FakeServiceClient { SettingsResult = ClientResult<SettingsInfo>.Success(new SettingsInfo { Values = { new SettingValue { Name = "Vat", Value = "9" }, new SettingValue { Name = "FromTheFuture", Value = "1" } } }) };
        var store = new SettingsStore(client, "Owner");
        Assert.Null(await store.LoadAsync());
        Assert.Equal(9m, ShopSettings.Number("Vat"));
        Assert.Empty(ShopSettings.Text("FromTheFuture"));

        client.CommandResults.Enqueue(ClientResult<CommandInfo>.Success(new CommandInfo { ResultRef = "1" }));
        Assert.Null(await store.SaveAsync(new Dictionary<string, string> { ["Vat"] = "9", ["Symbol"] = "DZD" }));

        var sent = Assert.Single(WireJson.Read<SaveSettingsPayload>(Assert.Single(client.Commands).Payload).Values);
        Assert.Equal("Symbol", sent.Name);
        Assert.Equal("DZD", ShopSettings.Text("Symbol"));
    }

    [Fact]
    public async Task Refused_changes_are_not_used_and_nothing_is_saved_before_a_first_read()
    {
        var client = new FakeServiceClient();
        var store = new SettingsStore(client, "Owner");
        var change = new Dictionary<string, string> { ["Vat"] = "9" };
        Assert.Equal(Texts.Get("Settings.NotLoaded"), await store.SaveAsync(change));
        Assert.Empty(client.Commands);

        await store.LoadAsync();
        client.CommandResults.Enqueue(ClientResult<CommandInfo>.Failure("invalid_setting"));
        Assert.Equal(Texts.Get("Err.invalid_setting"), await store.SaveAsync(change));
        Assert.Equal(19m, ShopSettings.Number("Vat"));
    }

    [Fact]
    public async Task After_a_lost_answer_the_same_change_is_settled_before_a_new_one_is_sent()
    {
        var client = new FakeServiceClient();
        var store = new SettingsStore(client, "Owner");
        await store.LoadAsync();
        client.CommandResults.Enqueue(ClientResult<CommandInfo>.Failure(ClientErrors.OutcomeUnknown));
        Assert.NotNull(await store.SaveAsync(new Dictionary<string, string> { ["Vat"] = "9" }));

        client.CommandResults.Enqueue(ClientResult<CommandInfo>.Success(new CommandInfo()));
        client.CommandResults.Enqueue(ClientResult<CommandInfo>.Success(new CommandInfo()));
        Assert.Null(await store.SaveAsync(new Dictionary<string, string> { ["Vat"] = "7" }));

        Assert.Equal(3, client.Commands.Count);
        Assert.Equal(client.Commands[0].Id, client.Commands[1].Id);
        Assert.NotEqual(client.Commands[1].Id, client.Commands[2].Id);
        Assert.Equal(7m, ShopSettings.Number("Vat"));
    }

    [Fact]
    public void Vat_follows_each_articles_rate_and_a_discount_is_shared_out()
    {
        var lines = new[] { new TaxedAmount(1000m, 19m), new TaxedAmount(1000m, 9m) };
        Assert.Equal(280m, ShopTaxes.Vat(lines));
        Assert.Equal(252m, ShopTaxes.Vat(lines, 200m));
        Assert.Equal(0m, ShopTaxes.Vat(Array.Empty<TaxedAmount>()));
    }

    [Fact]
    public void Stamp_duty_is_rounded_to_the_nearest_dinar_and_can_have_a_maximum()
    {
        Assert.Equal(95m, ShopTaxes.Stamp(9520m)); // 95.2
        Assert.Equal(60m, ShopTaxes.Stamp(5950m)); // 59.5
        Set("StampMax", "50");
        Assert.Equal(50m, ShopTaxes.Stamp(6001m));
        Assert.True(ShopTaxes.IsTooMuchCash(1000000.01m));
        Set("CashInvoiceMax", string.Empty);
        Assert.False(ShopTaxes.IsTooMuchCash(5000000m));
    }

    [Fact]
    public void Decimals_and_symbol_change_every_amount()
    {
        Set("Decimals", "0");
        Set("Symbol", "DZD");
        Assert.Equal("8 000 DZD", ShopDocuments.Dinars(8000m));
        Set("Decimals", "3");
        Assert.Equal("1 234.500", ScreenAmounts.Format(1234.5m));
    }

    [Fact]
    public void Numbers_go_on_after_the_last_one_given_and_can_run_without_the_year()
    {
        Set("LastInvoice", "500");
        Set("LastNote", "700");
        Assert.StartsWith("501/", ShopBook.NextInvoiceNumber());
        Assert.StartsWith("701/", ShopBook.NextNumber(TradeKind.Sale));
        Set("Numbering", "0");
        Assert.Equal("0000501", ShopBook.NextInvoiceNumber());
    }

    [Fact]
    public void The_article_follows_the_price_and_alert_settings()
    {
        var article = Article();
        article.LastCost = 700m;
        Assert.Equal(700m, article.ProfitCost);
        Assert.Equal(700m, article.ProposedCost);
        Set("ProfitBasis", "1");
        Set("PurchaseShows", "1");
        Assert.Equal(600m, article.ProfitCost);
        Assert.Equal(600m, article.ProposedCost);

        Set("GlobalSale", "1");
        Set("GlobalSaleRate", "10");
        Assert.Equal(900m, article.NetPrice);
        article.Discount = 50m;
        Assert.Equal(500m, article.NetPrice);
        Set("ShowTtc", "1");
        Assert.Equal("595.00 DA", article.SalePriceText);

        article.AlertLevel = 4m;
        Assert.Equal(4m, article.ActiveAlertLevel);
        Set("DefaultAlert", "8");
        Set("GlobalAlert", "1");
        Assert.Equal(8m, article.ActiveAlertLevel);
        Set("GlobalAlert", "2");
        Assert.Null(article.ActiveAlertLevel);
    }

    [Theory]
    [InlineData("2006001012500", true, 1.25)]
    [InlineData("200600101250", true, 1.25)]
    [InlineData("20060010125001", false, 0)]
    [InlineData("2106001012500", false, 0)]
    [InlineData("2009999012500", false, 0)]
    [InlineData("20O6001012500", false, 0)]
    public void A_scale_barcode_gives_the_article_and_the_weight(string code, bool isRead, double weight)
    {
        ShopArticle.All.Add(new ShopArticle("6001", "R", "Article", "F", 0m, 1m, 1m));
        Assert.False(ScaleLabel.TryRead(code, out _, out _)); // no key set: never a scale barcode
        Set("ScaleKey", "20");
        Assert.Equal(isRead, ScaleLabel.TryRead(code, out var article, out var kilograms));
        Assert.Equal((decimal)weight, kilograms * (isRead ? 1 : 0));
        Assert.Equal(isRead ? "6001" : null, isRead ? article.Code : null);
    }

    [Fact]
    public void The_delivery_note_follows_the_print_settings()
    {
        var sale = Sale(new TradeLine(Article(), 2m, 1000m, 600m));
        var usual = ShopDocuments.DeliveryNote(sale);
        Assert.Contains(usual.Figures, f => f.Caption == Texts.Get("Label.NouveauSoldeDuClient"));
        Assert.Equal(8, usual.Columns.Count);
        Assert.All(usual.Rows, r => Assert.Equal(usual.Columns.Count, r.Count));

        Set("NoteQuantities", "1");
        Set("NoteTechnical", "1");
        Set("WithNoteNumber", "0");
        Set("WithHeader", "0");
        var bare = ShopDocuments.DeliveryNote(sale);
        Assert.Equal(6, bare.Columns.Count);
        Assert.All(bare.Rows, r => Assert.Equal(6, r.Count));
        Assert.Empty(bare.Figures);
        Assert.Empty(bare.Number);
        Assert.False(bare.ShowsShop);
        Assert.Contains(bare.Rows[0], t => t.Contains("Note technique"));

        Assert.NotEmpty(ShopDocuments.Ticket(sale).Figures); // a ticket always shows its prices
        Set("NoteQuantities", "0");
        Set("PrintDebts", "0");
        Assert.DoesNotContain(ShopDocuments.DeliveryNote(sale).Figures, f => f.Caption == Texts.Get("Label.NouveauSoldeDuClient"));
    }

    [Fact]
    public void Vat_stands_on_the_ticket_only_when_asked()
    {
        var sale = Sale(new TradeLine(Article(), 1m, 1000m, 600m));
        sale.Vat = 190m;
        Assert.DoesNotContain(ShopDocuments.Ticket(sale).Figures, f => f.Caption == Texts.Get("Label.TVA"));
        Set("TicketVat", "1");
        Assert.Contains(ShopDocuments.Ticket(sale).Figures, f => f.Caption == Texts.Get("Label.TVA"));
    }
}
