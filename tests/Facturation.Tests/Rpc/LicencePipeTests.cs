using System;
using System.Threading.Tasks;
using Facturation.Contracts.Rpc;
using Facturation.Core;
using Facturation.Platform.Ipc;
using Facturation.Tests.Support;
using Xunit;

namespace Facturation.Tests.Rpc;

/// <summary>The licence and updates through the real pipe: who may do what.</summary>
public sealed class LicencePipeTests : IDisposable
{
    private readonly RpcHarness _h = new();

    public void Dispose() => _h.Dispose();

    [Fact]
    public void The_owner_activates_and_everybody_can_read_where_the_licence_stands()
    {
        _h.Service.AddUser("amine", Role.Cashier, "7391");
        var owner = _h.SignInToken(SecurityHarness.OwnerName, SecurityHarness.OwnerPassword);
        var cashier = _h.SignInToken("amine", "7391");
        var body = new ActivateLicenceBody { Key = FakeCloud.Key, ServerAddress = FakeCloud.Address };

        Assert.Equal("Trial", WireJson.Read<LicenceInfo>(_h.Raw(RpcOperations.GetLicence, token: cashier).Body).Phase);
        Assert.Equal(RpcErrors.SessionInvalid, _h.Raw(RpcOperations.GetLicence).ErrorCode);
        Assert.Equal(RpcErrors.PermissionDenied, _h.Raw(RpcOperations.ActivateLicence, body, cashier).ErrorCode);
        Assert.Equal(LicenceErrors.KeyInvalid, _h.Raw(RpcOperations.ActivateLicence, new ActivateLicenceBody { Key = "x", ServerAddress = FakeCloud.Address }, owner).ErrorCode);
        Assert.Equal("Active", WireJson.Read<LicenceInfo>(_h.Raw(RpcOperations.ActivateLicence, body, owner).Body).Phase);
        Assert.DoesNotContain(FakeCloud.Key, _h.Service.AllStoredText());
        Assert.Equal(1, _h.Service.Count("audit_event WHERE action='ActivateLicence' AND outcome='succeeded'"));
        Assert.Equal("Trial", WireJson.Read<LicenceInfo>(_h.Raw(RpcOperations.ReleaseLicence, token: owner).Body).Phase);
    }

    [Theory]
    [InlineData(RpcOperations.CheckLicence)]
    [InlineData(RpcOperations.ReleaseLicence)]
    [InlineData(RpcOperations.GetUpdate)]
    [InlineData(RpcOperations.CheckUpdate)]
    [InlineData(RpcOperations.InstallUpdate)]
    public void Only_the_owner_decides_about_the_licence_and_updates(string operation)
    {
        _h.Service.AddUser("amine", Role.Manager, "7391-manager");
        Assert.Equal(RpcErrors.PermissionDenied, _h.Raw(operation, token: _h.SignInToken("amine", "7391-manager")).ErrorCode);
    }

    [Fact]
    public async Task The_owner_installs_an_update_after_a_real_backup()
    {
        var owner = _h.SignInToken(SecurityHarness.OwnerName, SecurityHarness.OwnerPassword);
        _h.Raw(RpcOperations.ActivateLicence, new ActivateLicenceBody { Key = FakeCloud.Key, ServerAddress = FakeCloud.Address }, owner);
        _h.Cloud.NewVersion = "1.1.0";
        Assert.Equal("1.1.0", WireJson.Read<UpdateInfo>(_h.Raw(RpcOperations.CheckUpdate, token: owner).Body).NewVersion);
        Assert.True(_h.Raw(RpcOperations.InstallUpdate, token: owner).Ok);
        await _h.Updates.LastRun;
        Assert.Single(_h.Runner.Started);
        Assert.Contains(_h.Backups.Describe().Files, f => f.Kind == Facturation.Service.Backup.BackupKinds.BeforeUpgrade);
    }
}
