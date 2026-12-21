using System;
using System.IO;
using System.Linq;
using Facturation.Platform.Formatting;
using Facturation.Platform.Logging;
using Facturation.Platform.Paths;
using Facturation.Platform.Reporting;
using Facturation.Platform.Settings;
using Facturation.Tests.Support;
using Xunit;

namespace Facturation.Tests.Platform;

public class FileLogTests
{
    private readonly FakeClock _clock = new();
    private readonly string _folder = TempFolder.Create();

    [Fact]
    public void Lines_are_written_with_the_time_and_secrets_are_hidden()
    {
        new FileLog(_folder, "app", _clock).Error("login failed password=hunter2", new InvalidOperationException("token=abc"));
        var text = File.ReadAllText(Directory.GetFiles(_folder).Single());
        Assert.Contains("2026-12-21T09:00:00.000Z ERROR login failed password=[redacted]", text);
        Assert.DoesNotContain("hunter2", text);
        Assert.DoesNotContain("token=abc", text);
    }

    [Fact]
    public void Files_older_than_the_retention_are_deleted_and_newer_ones_kept()
    {
        var log = new FileLog(_folder, "app", _clock, keepDays: 14);
        File.WriteAllText(Path.Combine(_folder, "app-20261201.log"), "old");
        File.WriteAllText(Path.Combine(_folder, "app-20261215.log"), "recent");
        File.WriteAllText(Path.Combine(_folder, "service-20261201.log"), "other program's file");
        log.Info("today");
        Assert.False(File.Exists(Path.Combine(_folder, "app-20261201.log")));
        Assert.True(File.Exists(Path.Combine(_folder, "app-20261215.log")));
        Assert.True(File.Exists(Path.Combine(_folder, "service-20261201.log")));
    }

    [Fact]
    public void A_logging_failure_never_throws()
    {
        var blocker = Path.Combine(_folder, "not-a-folder");
        File.WriteAllText(blocker, "x");
        Assert.Null(Record.Exception(() => new FileLog(blocker, "app", _clock).Info("hello")));
    }
}

public class BreadcrumbTrailTests
{
    [Fact]
    public void Only_the_last_twenty_steps_are_kept_oldest_first_and_secrets_are_hidden()
    {
        var trail = new BreadcrumbTrail(new FakeClock());
        for (var i = 0; i < 30; i++)
        {
            trail.Add("screen", "step " + i);
        }

        trail.Add("command", "SignIn password=hunter2");
        var steps = trail.Snapshot();
        Assert.Equal(BreadcrumbTrail.Capacity, steps.Count);
        Assert.Equal("step 11", steps.First().Name);
        Assert.Equal("SignIn password=[redacted]", steps.Last().Name);
    }
}

public class DinarFormatterTests
{
    [Theory]
    [InlineData(100050, "1\u00A0000,50\u00A0DA")]
    [InlineData(0, "0,00\u00A0DA")]
    [InlineData(5, "0,05\u00A0DA")]
    [InlineData(-250000, "-2\u00A0500,00\u00A0DA")]
    [InlineData(123456789, "1\u00A0234\u00A0567,89\u00A0DA")]
    public void Amounts_are_shown_the_shop_way(long centimes, string expected) => Assert.Equal(expected, DinarFormatter.Format(centimes));
}

public class SettingsAndPathsTests
{
    [Fact]
    public void A_missing_or_corrupt_settings_file_gives_defaults_instead_of_crashing()
    {
        var folder = TempFolder.Create();
        Assert.Equal(string.Empty, AppSettings.Load(Path.Combine(folder, "none.json")).CloudBaseUrl);
        File.WriteAllText(Path.Combine(folder, "bad.json"), "{ this is not json");
        Assert.Equal(string.Empty, AppSettings.Load(Path.Combine(folder, "bad.json")).CloudBaseUrl);
    }

    [Fact]
    public void Settings_survive_a_save_and_load()
    {
        var file = Path.Combine(TempFolder.Create(), "settings.json");
        new AppSettings { CloudBaseUrl = "https://cloud.example.com", ShopName = "Epicerie" }.Save(file);
        var loaded = AppSettings.Load(file);
        Assert.Equal("https://cloud.example.com", loaded.CloudBaseUrl);
        Assert.Equal("Epicerie", loaded.ShopName);
    }

    [Fact]
    public void The_installation_id_is_created_once_and_then_stays_the_same()
    {
        var file = Path.Combine(TempFolder.Create(), "installation.id");
        var first = InstallationId.LoadOrCreate(file);
        Assert.Equal(first, InstallationId.LoadOrCreate(file));
        Assert.InRange(first.Length, 8, 64); // the cloud's accepted range
    }

    [Fact]
    public void Every_path_lives_under_the_one_root_and_EnsureCreated_makes_the_folders()
    {
        var root = Path.Combine(TempFolder.Create(), "Facturation");
        var paths = new AppPaths(root);
        paths.EnsureCreated();
        Assert.All(new[] { paths.DatabaseFile, paths.LogsFolder, paths.ErrorQueueFolder, paths.SettingsFile, paths.InstallationIdFile }, p => Assert.StartsWith(root, p));
        Assert.True(Directory.Exists(paths.LogsFolder) && Directory.Exists(paths.ErrorQueueFolder) && Directory.Exists(paths.DataFolder));
        Assert.Equal(paths.DataFolder, Path.GetDirectoryName(paths.DatabaseFile)); // the database must stay inside the locked-down folder
    }
}
