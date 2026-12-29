using System;
using System.IO;
using System.Net.Http;
using System.Text;
using Facturation.Contracts.Rpc;
using Facturation.Contracts.Shop;
using Facturation.Core.Domain.Licensing;
using Facturation.Service.Licensing;
using Facturation.Tests.Support;
using Xunit;

namespace Facturation.Tests.Service;

/// <summary>The licence of a PC with a server that signs like the real one (tests E47 E73 E76-E79).</summary>
public sealed class LicenceTests
{
    private readonly SecurityHarness _shop = new();
    private readonly FakeCloud _cloud = new();
    private readonly string _file;
    private readonly string _settings;

    public LicenceTests()
    {
        _file = Path.Combine(_shop.Folder, "licence.dat");
        _settings = Path.Combine(_shop.Folder, "settings.json");
    }

    /// <summary>A keeper on the same files, like a restarted service.</summary>
    private LicenceKeeper Start(string builtInKey = null)
    {
        var address = new ServerAddress(_settings);
        return new LicenceKeeper(new LicenceFile(_file), _shop.Database, new ServerLink(new HttpClient(_cloud), address), address, _shop.Clock, FakeCloud.InstallationId, builtInKey);
    }

    private static ActivateLicenceBody Body(string key = FakeCloud.Key, string address = FakeCloud.Address) => new() { Key = key, ServerAddress = address };

    private LicenceKeeper Activated()
    {
        var keeper = Start();
        Assert.Null(keeper.Activate(Body()));
        return keeper;
    }

    private void DaysPass(int days, bool alsoOnTheServer = true)
    {
        _shop.Clock.Advance(TimeSpan.FromDays(days));
        _cloud.Now = alsoOnTheServer ? _shop.Clock.UtcNow : _cloud.Now;
    }

    [Fact]
    public void An_activation_is_kept_over_a_restart_and_the_address_too()
    {
        Activated();
        _cloud.IsAway = true;
        var info = Start().Describe();
        Assert.Equal(("Active", true, "Pro", FakeCloud.Address), (info.Phase, info.IsActivated, info.PlanName, info.ServerAddress));
    }

    [Fact]
    public void A_refused_activation_changes_nothing_and_a_wrong_address_does_not_stay()
    {
        var keeper = Start();
        var told = 0;
        keeper.Activated += () => told++;
        Assert.Equal(LicenceErrors.AddressMissing, keeper.Activate(Body(address: " ")));
        Assert.Equal(LicenceErrors.AddressInvalid, keeper.Activate(Body(address: "http://cloud.test")));
        Assert.Equal(LicenceErrors.KeyInvalid, keeper.Activate(Body("wrong")));
        _cloud.IsAway = true;
        Assert.Equal(LicenceErrors.Unreachable, keeper.Activate(Body()));
        Assert.Null(keeper.Describe().ServerAddress);
        Assert.False(File.Exists(_file));
        Assert.Equal("Trial", keeper.Describe().Phase);

        Assert.Equal(0, told);
        _cloud.IsAway = false;
        Assert.Null(keeper.Activate(Body()));
        Assert.Equal(1, told); // the version and the first backup leave at once
    }

    [Fact]
    public void The_file_says_nothing_to_a_reader_and_an_edited_or_copied_one_is_worth_nothing()
    {
        Activated();
        Assert.DoesNotContain("device-secret", Encoding.UTF8.GetString(File.ReadAllBytes(_file)));

        var file = new LicenceFile(_file);
        var record = file.Read();
        record.Statement = record.Statement.Replace("block_selling", "warn_only");
        file.Write(record);
        Assert.False(Start().Describe().IsActivated);

        File.WriteAllText(_file, "damaged");
        Assert.False(Start().Describe().IsActivated);
    }

    [Fact]
    public void An_answer_for_another_pc_or_from_another_server_is_refused()
    {
        _cloud.SignedFor = "inst-of-somebody-else";
        Assert.Equal(LicenceErrors.AnswerInvalid, Start().Activate(Body()));
        _cloud.SignedFor = FakeCloud.InstallationId;
        Assert.Equal(LicenceErrors.AnswerInvalid, Start(new FakeCloud().PublicKey).Activate(Body()));
        Assert.Null(Start(_cloud.PublicKey).Activate(Body()));
        Assert.False(Start(new FakeCloud().PublicKey).Describe().IsActivated);
    }

    [Fact]
    public void Being_offline_is_forgiven_for_the_days_of_the_plan_and_reaching_the_server_repairs_it()
    {
        var keeper = Activated();
        _cloud.IsAway = true;
        DaysPass(13);
        Assert.False(keeper.Tend());
        Assert.Equal(LicenceBlock.None, keeper.State().Block);
        DaysPass(1);
        Assert.Equal((LicencePhase.CheckOverdue, LicenceBlock.Selling), (keeper.State().Phase, keeper.State().Block));
        _cloud.IsAway = false;
        Assert.True(keeper.Tend());
        Assert.Equal(LicencePhase.Active, keeper.State().Phase);
    }

    [Fact]
    public void Turning_the_clock_back_gives_no_extra_days_even_after_a_restart()
    {
        var keeper = Activated();
        _cloud.IsAway = true;
        DaysPass(14);
        keeper.Tend();
        _shop.Clock.Advance(TimeSpan.FromDays(-13));
        Assert.Equal(LicencePhase.CheckOverdue, keeper.State().Phase);
        Assert.Equal(LicencePhase.CheckOverdue, Start().State().Phase);
    }

    [Fact]
    public void A_clock_that_was_wrong_for_a_while_is_forgiven_by_the_next_answer()
    {
        var keeper = Activated();
        _cloud.IsAway = true;
        DaysPass(400, alsoOnTheServer: false);
        keeper.Tend();
        _shop.Clock.Advance(TimeSpan.FromDays(-400));
        Assert.Equal(LicencePhase.CheckOverdue, keeper.State().Phase);
        _cloud.IsAway = false;
        Assert.True(keeper.Tend());
        Assert.Equal(LicencePhase.Active, keeper.State().Phase);
    }

    [Fact]
    public void A_suspended_licence_is_remembered_and_comes_back_by_itself()
    {
        var keeper = Activated();
        _cloud.Refuses = LicenceErrors.Suspended;
        Assert.Equal(LicenceErrors.Suspended, keeper.Confirm());
        var info = Start().Describe();
        Assert.Equal(("SwitchedOff", "Selling", LicenceErrors.Suspended), (info.Phase, info.Block, info.RefusalCode));
        _cloud.Refuses = null;
        Assert.Null(keeper.Confirm());
        Assert.Equal("Active", keeper.Describe().Phase);
    }

    [Fact]
    public void The_server_is_asked_every_few_hours_not_every_time()
    {
        var keeper = Activated();
        _cloud.Calls.Clear();
        Assert.True(keeper.Tend());
        _shop.Clock.Advance(TimeSpan.FromHours(5));
        Assert.True(keeper.Tend());
        Assert.Empty(_cloud.Calls);
        _shop.Clock.Advance(TimeSpan.FromHours(1));
        Assert.True(keeper.Tend());
        Assert.Single(_cloud.Calls);
    }

    [Fact]
    public void A_pc_is_only_released_when_the_server_knows_it()
    {
        var keeper = Activated();
        _cloud.IsAway = true;
        Assert.Equal(LicenceErrors.Unreachable, keeper.Release());
        Assert.True(keeper.Describe().IsActivated);
        _cloud.IsAway = false;
        Assert.Null(keeper.Release());
        Assert.False(File.Exists(_file));
        Assert.Equal("Trial", keeper.Describe().Phase);
    }

    [Fact]
    public void The_trial_counts_from_the_day_the_shop_was_created()
    {
        var keeper = Start();
        Assert.Equal(30, keeper.State().DaysLeft);
        DaysPass(30);
        Assert.Equal(LicencePhase.TrialOver, Start().State().Phase);
    }

    [Fact]
    public void A_build_for_testers_works_without_a_key_until_its_last_day()
    {
        var address = new ServerAddress(_settings);
        var keeper = new LicenceKeeper(new LicenceFile(_file), _shop.Database, new ServerLink(new HttpClient(_cloud), address), address, _shop.Clock,
            FakeCloud.InstallationId, testersUntil: _shop.Clock.UtcNow.AddDays(90));
        DaysPass(89);
        Assert.Equal((LicencePhase.Tester, LicenceBlock.None, 1), (keeper.State().Phase, keeper.State().Block, keeper.State().DaysLeft));
        DaysPass(1);
        Assert.Equal((LicencePhase.TrialOver, LicenceBlock.Selling), (keeper.State().Phase, keeper.State().Block));
        Assert.Null(keeper.Activate(Body()));
        Assert.Equal(LicencePhase.Active, keeper.State().Phase);
    }

    [Fact]
    public void An_ordinary_build_is_not_one_for_testers() => Assert.Null(LicenceKeeper.TestersUntilOfThisBuild);

    [Fact]
    public void A_licence_that_blocks_selling_leaves_the_rest_of_the_shop_alone()
    {
        using var shop = new ShopHarness();
        shop.Security.Block = LicenceBlock.Selling;
        Assert.Equal(LicenceErrors.BlocksSelling, shop.Refuse("RecordDocument", new RecordDocumentPayload { Document = new DocumentRow { Kind = "Sale" } }));
        Assert.Equal(LicenceErrors.BlocksSelling, shop.Refuse("MakeInvoice", new RowsPayload()));
        Assert.NotEqual(LicenceErrors.BlocksSelling, shop.Refuse("RecordDocument", new RecordDocumentPayload { Document = new DocumentRow { Kind = "CustomerReturn" } }));
        shop.Do("SaveName", new SaveNamePayload { Kind = "Family", Name = "Boissons" });
    }

    [Fact]
    public void A_licence_that_blocks_writing_still_lets_the_till_be_closed()
    {
        using var shop = new ShopHarness();
        shop.Security.Block = LicenceBlock.Writing;
        Assert.Equal(LicenceErrors.BlocksWriting, shop.Refuse("SaveName", new SaveNamePayload { Kind = "Family", Name = "Boissons" }));
        Assert.NotEqual(LicenceErrors.BlocksWriting, shop.Try("CloseTill", new TillClosingRow()).ErrorCode);
        Assert.NotEqual(LicenceErrors.BlocksWriting, shop.Try("ChangePassword", new { }).ErrorCode);
    }

    [Fact]
    public void A_change_saved_just_before_the_end_is_still_confirmed_to_a_retry()
    {
        using var shop = new ShopHarness();
        var id = Guid.NewGuid();
        var payload = new SaveNamePayload { Kind = "Family", Name = "Boissons" };
        Assert.True(shop.Try("SaveName", payload, id: id).Succeeded);
        shop.Security.Block = LicenceBlock.Writing;
        Assert.True(shop.Try("SaveName", payload, id: id).IsReplay);
    }

    [Theory]
    [InlineData("https://shop.example.com/", "https://shop.example.com")]
    [InlineData(" https://shop.example.com:8443 ", "https://shop.example.com:8443")]
    [InlineData("http://localhost:18080", "http://localhost:18080")]
    [InlineData("http://shop.example.com", null)]
    [InlineData("https://me:secret@shop.example.com", null)]
    [InlineData("shop.example.com", null)]
    [InlineData("", null)]
    public void Only_an_encrypted_address_is_taken(string typed, string expected) => Assert.Equal(expected, ServerAddress.Clean(typed));
}
