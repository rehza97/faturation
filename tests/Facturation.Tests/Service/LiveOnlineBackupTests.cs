using System;
using System.Net.Http;
using Facturation.Contracts.Rpc;
using Facturation.Service.Backup;
using Facturation.Service.Licensing;
using Facturation.Tests.Support;
using Xunit;

namespace Facturation.Tests.Service;

/// <summary>
/// Runs only when asked: set <c>FACTURATION_CLOUD_URL</c> and <c>FACTURATION_CLOUD_KEY</c> (an unused activation key of a test server).
/// It proves that the real server takes a backup made and sent by the real program.
/// </summary>
public class LiveOnlineBackupTests
{
    [Fact]
    public void Live_cloud_keeps_a_backup_of_the_real_program()
    {
        var url = Environment.GetEnvironmentVariable("FACTURATION_CLOUD_URL");
        var key = Environment.GetEnvironmentVariable("FACTURATION_CLOUD_KEY");
        if (string.IsNullOrEmpty(url) || string.IsNullOrEmpty(key))
        {
            return;
        }

        using var shop = new RpcHarness();
        using var http = new HttpClient();
        var address = new ServerAddress(shop.Paths.SettingsFile);
        var server = new ServerLink(http, address);
        var licence = new LicenceKeeper(new LicenceFile(shop.Paths.LicenceFile), shop.Service.Database, server, address, shop.Service.Clock, "inst-" + Guid.NewGuid().ToString("N"));
        Assert.Null(licence.Activate(new ActivateLicenceBody { Key = key, ServerAddress = url }));

        var online = new OnlineBackup(shop.Paths, shop.Backups, shop.Service.Database, licence, server, shop.Service.Clock);
        shop.Backups.MakeDailyBackup();
        Assert.True(online.Send());
        Assert.Equal(OnlineBackupStates.Sent, online.Describe().OnlineState);
    }
}
