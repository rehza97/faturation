using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using Facturation.Contracts.Rpc;
using Facturation.Service.Licensing;
using Facturation.Service.Updating;
using Facturation.Tests.Support;
using Xunit;

namespace Facturation.Tests.Service;

/// <summary>Finding and installing a new version (tests E63 E129). The installer itself is replaced by one that only notes it was started.</summary>
public sealed class UpdateTests
{
    private readonly SecurityHarness _shop = new();
    private readonly FakeCloud _cloud = new() { NewVersion = "1.1.0" };
    private readonly FakeInstaller _runner = new();
    private readonly string _folder;
    private readonly LicenceKeeper _licence;
    private readonly ServerLink _server;
    private int _backups;

    public UpdateTests()
    {
        _folder = Path.Combine(_shop.Folder, "updates");
        var address = new ServerAddress(Path.Combine(_shop.Folder, "settings.json"));
        _server = new ServerLink(new HttpClient(_cloud), address);
        _licence = new LicenceKeeper(new LicenceFile(Path.Combine(_shop.Folder, "licence.dat")), _shop.Database, _server, address, _shop.Clock, FakeCloud.InstallationId);
        Assert.Null(_licence.Activate(new ActivateLicenceBody { Key = FakeCloud.Key, ServerAddress = FakeCloud.Address }));
    }

    private UpdateService Program(string version = "1.0.0", Action backUp = null) =>
        new(_folder, FakeCloud.InstallationId, _licence, _server, backUp ?? (() => _backups++), _runner, null, new Version(version));

    private static async Task<UpdateInfo> InstallAsync(UpdateService program)
    {
        Assert.Null(program.Check());
        Assert.Null(program.Install());
        await program.LastRun;
        return program.Describe();
    }

    private async Task ToldAsync(string what)
    {
        for (var i = 0; i < 100; i++)
        {
            lock (_cloud.Calls)
            {
                if (_cloud.Calls.Any(c => c.Contains("\"" + what + "\"")))
                {
                    return;
                }
            }

            await Task.Delay(20);
        }

        Assert.Fail("the server was not told: " + what);
    }

    [Fact]
    public async Task An_update_is_downloaded_checked_backed_up_and_started()
    {
        var program = Program();
        _runner.OnRun = file =>
        {
            Assert.Equal(_cloud.Installer, ReadShared(file));
            Assert.Equal(1, _backups);
            Assert.Equal(UpdateSteps.Installing, program.Describe().Step);
            Assert.Throws<IOException>(() => File.WriteAllText(file, "exchanged"));
        };
        await InstallAsync(program);
        Assert.Equal("Setup.exe", Path.GetFileName(Assert.Single(_runner.Started)));
        await ToldAsync("downloaded");
    }

    [Fact]
    public async Task The_next_start_knows_whether_it_worked_and_tidies_up()
    {
        // The real installer ends the service, so its mark stays: put it back as it was at that moment.
        var mark = string.Empty;
        _runner.OnRun = _ => mark = File.ReadAllText(Path.Combine(_folder, "pending.json"));
        await InstallAsync(Program());

        File.WriteAllText(Path.Combine(_folder, "pending.json"), mark);
        var updated = Program("1.1.0");
        updated.FinishLast();
        Assert.Null(updated.Describe().ErrorCode);
        Assert.Empty(Directory.GetFiles(_folder));
        await ToldAsync("installed");

        File.WriteAllText(Path.Combine(_folder, "pending.json"), mark);
        var unchanged = Program();
        unchanged.FinishLast();
        Assert.Equal(UpdateErrors.InstallFailed, unchanged.Describe().ErrorCode);
        await ToldAsync("install_failed");
    }

    [Fact]
    public void A_start_is_not_stopped_by_an_installer_that_is_still_open()
    {
        Directory.CreateDirectory(_folder);
        using var open = File.Create(Path.Combine(_folder, "Setup.exe"));
        Program().FinishLast();
    }

    [Theory]
    [InlineData("another file at all", UpdateErrors.DownloadFailed)] // longer than announced
    [InlineData("short", UpdateErrors.DownloadFailed)]
    [InlineData("the bad installer", UpdateErrors.FileWrong)] // same size, other content
    public async Task A_file_that_is_not_the_announced_one_is_never_started(string sent, string expected)
    {
        _cloud.Sent = Encoding.ASCII.GetBytes(sent);
        var info = await InstallAsync(Program());
        Assert.Equal((expected, UpdateSteps.Available), (info.ErrorCode, info.Step));
        Assert.Empty(_runner.Started);
        Assert.Equal(0, _backups);
    }

    [Fact]
    public async Task Without_a_backup_nothing_is_installed()
    {
        var info = await InstallAsync(Program(backUp: () => throw new IOException("disk full")));
        Assert.Equal(UpdateErrors.BackupFailed, info.ErrorCode);
        Assert.Empty(_runner.Started);
    }

    [Fact]
    public void A_changed_announcement_is_refused()
    {
        _cloud.OnTheWay = text => text.Replace("1.1.0", "1.2.0");
        var program = Program();
        Assert.Equal(LicenceErrors.AnswerInvalid, program.Check());
        Assert.Equal(UpdateErrors.None, program.Install());
    }

    [Theory]
    [InlineData("1.1.0")]
    [InlineData("1.2.0")]
    public void An_older_or_the_same_version_is_never_offered(string installed)
    {
        var program = Program(installed);
        program.Check();
        Assert.Null(program.Describe().NewVersion);
    }

    [Fact]
    public async Task A_second_click_does_not_start_it_twice()
    {
        var program = Program();
        _runner.OnRun = _ => Assert.Equal(UpdateErrors.Running, program.Install());
        await InstallAsync(program);
        Assert.Single(_runner.Started);
    }

    [Fact]
    public void Only_an_activated_pc_is_offered_updates()
    {
        Assert.Null(_licence.Release());
        Assert.Equal(LicenceErrors.NotActivated, Program().Check());
    }

    private static byte[] ReadShared(string file)
    {
        using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }
}
