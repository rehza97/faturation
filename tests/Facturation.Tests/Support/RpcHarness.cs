using System;
using System.IO;
using System.IO.Pipes;
using System.Net.Http;
using Facturation.Contracts.Rpc;
using Facturation.Data.Keys;
using Facturation.Platform.Ipc;
using Facturation.Platform.Paths;
using Facturation.Service.Backup;
using Facturation.Service.Licensing;
using Facturation.Service.Rpc;
using Facturation.Service.Updating;

namespace Facturation.Tests.Support;

/// <summary>
/// A real pipe server (real named pipe, real dispatcher, real encrypted database) on a private pipe name, so tests never meet a real service.
/// <see cref="Raw"/> talks to it with the framing only, like a screen would, but with full control over what is sent.
/// </summary>
public sealed class RpcHarness : IDisposable
{
    public RpcHarness(bool setUp = true, bool activate = true)
    {
        Service = new SecurityHarness(setUp);
        PipeName = "Facturation.Test." + Guid.NewGuid().ToString("N");

        var keyFolder = Path.Combine(Service.Folder, "keys");
        Directory.CreateDirectory(keyFolder);
        Keys = new DatabaseKeyStore(keyFolder, Path.Combine(keyFolder, "none.db"));
        Keys.LoadOrCreate(); // leaves a recovery code waiting to be confirmed

        Paths = new AppPaths(Service.Folder);
        Paths.EnsureCreated();
        Backups = new BackupService(Paths, Service.Database, SecurityHarness.DatabaseKey, Keys, Service.Sessions, Service.Clock, null);
        var address = new ServerAddress(Paths.SettingsFile);
        var server = new ServerLink(new HttpClient(Cloud), address);
        Licence = new LicenceKeeper(new LicenceFile(Paths.LicenceFile), Service.Database, server, address, Service.Clock, FakeCloud.InstallationId);
        if (!setUp && activate)
        {
            Activate(); // a new installation refuses to go on without a key
        }

        Updates = new UpdateService(Paths.UpdatesFolder, FakeCloud.InstallationId, Licence, server, () => Backups.CreateNow(BackupKinds.BeforeUpgrade), Runner, null, new Version(1, 0, 0));
        Online = new OnlineBackup(Paths, Backups, Service.Database, Licence, server, Service.Clock);
        Dispatcher = new RpcDispatcher(Service.Pipeline, Service.SignIn, Service.Sessions, Service.FirstRun, Keys, Service.Database,
            Service.Clock, null, DeviceIdentity.FromInstallationId("inst-test"), Backups, Licence, Updates, Online);
        Server = new PipeServer(PipeName, Dispatcher, Log);
        Server.Start();
    }

    public RecordingLog Log { get; } = new();

    public SecurityHarness Service { get; }

    public string PipeName { get; }

    public DatabaseKeyStore Keys { get; }

    public RpcDispatcher Dispatcher { get; }

    public AppPaths Paths { get; }

    public BackupService Backups { get; }

    public OnlineBackup Online { get; }

    public FakeCloud Cloud { get; } = new();

    public FakeInstaller Runner { get; } = new();

    public LicenceKeeper Licence { get; }

    public UpdateService Updates { get; }

    public PipeServer Server { get; }

    /// <summary>Activates this PC at the test server.</summary>
    public void Activate()
    {
        if (Licence.Activate(new ActivateLicenceBody { Key = FakeCloud.Key, ServerAddress = FakeCloud.Address }) is { } error)
        {
            throw new InvalidOperationException(error);
        }
    }

    /// <summary>Opens a new connection to the server.</summary>
    public NamedPipeClientStream Connect()
    {
        var client = new NamedPipeClientStream(".", PipeName, PipeDirection.InOut);
        client.Connect(5000);
        return client;
    }

    /// <summary>Sends one request on its own connection and returns the answer.</summary>
    public RpcResponse Raw(string operation, object body = null, string token = null, int? version = null)
    {
        using var client = Connect();
        return Send(client, operation, body, token, version);
    }

    /// <summary>Sends one request on an open connection and returns the answer.</summary>
    public static RpcResponse Send(Stream stream, string operation, object body = null, string token = null, int? version = null)
    {
        var request = new RpcRequest
        {
            RpcVersion = version ?? Facturation.Contracts.Rpc.RpcVersion.Current,
            Operation = operation,
            SessionToken = token,
            Body = body == null ? null : WireJson.Write(body),
        };
        MessageFraming.Write(stream, WireJson.Write(request));
        var answer = MessageFraming.Read(stream);
        return answer == null ? throw new IOException("The server closed the connection.") : WireJson.Read<RpcResponse>(answer);
    }

    /// <summary>Signs in over the pipe and returns the token.</summary>
    public string SignInToken(string username, string secret)
    {
        var response = Raw(RpcOperations.SignIn, new SignInBody { Username = username, Secret = secret });
        return WireJson.Read<SignInInfo>(response.Body).Token;
    }

    public void Dispose()
    {
        Server.Dispose();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
    }
}
