using System;
using System.IO;
using System.Linq;
using Facturation.Core;
using Facturation.Core.Commands;
using Facturation.Core.Security;
using Facturation.Data;
using Facturation.Platform.Reporting;
using Facturation.Service.Handlers;
using Facturation.Service.Security;
using Microsoft.Data.Sqlite;

namespace Facturation.Tests.Support;

/// <summary>
/// A complete little installation for tests: a real encrypted database, a fake clock, the real sign-in, session and command code,
/// and (by default) a shop with its owner already created. Password hashing uses few rounds so tests stay fast.
/// </summary>
public sealed class SecurityHarness
{
    /// <summary>The owner's password after setup.</summary>
    public const string OwnerPassword = "owner-password-1";

    /// <summary>The owner's user name after setup.</summary>
    public const string OwnerName = "boss";

    public SecurityHarness(bool setUp = true)
    {
        Folder = TempFolder.Create();
        ReportFolder = Path.Combine(Folder, "reports");
        Database = new ShopDatabase(Path.Combine(Folder, "shop.db"), "test-key");
        Database.Migrate();
        Rebuild();
        if (setUp)
        {
            var result = FirstRun.Create("Epicerie Test", OwnerName, OwnerPassword);
            ShopId = result.ShopId;
            OwnerId = result.OwnerId;
        }
    }

    public string Folder { get; }

    public string ReportFolder { get; }

    public FakeClock Clock { get; } = new();

    public ShopDatabase Database { get; }

    public SecuritySettings Settings { get; } = new();

    public Facturation.Core.Domain.Stock.StockSettings StockSettings { get; } = new();

    public PasswordHasher Hasher { get; } = new(1000);

    public SessionStore Sessions { get; private set; }

    public SignInService SignIn { get; private set; }

    public FirstRunSetup FirstRun { get; private set; }

    public CommandPipeline Pipeline { get; private set; }

    public Guid ShopId { get; private set; }

    public Guid OwnerId { get; private set; }

    /// <summary>Builds new service objects on the same database, like a service restart (sessions are lost, the database stays).</summary>
    public void Rebuild()
    {
        Sessions = new SessionStore(Database, Clock, Settings);
        SignIn = new SignInService(Database, Hasher, Sessions, Clock, Settings);
        FirstRun = new FirstRunSetup(Database, Hasher, Clock, Settings);

        var reporter = new ErrorReporter(new ReporterInfo("service", "1.0", "inst-0123456789", "Test"), new ReportQueue(ReportFolder, Clock),
            new BreadcrumbTrail(Clock), new RecordingLog(), Clock);
        var permissions = new CommandPermissions()
            .Allow(CreateUserHandler.CommandName, Role.Owner)
            .Allow(DeactivateUserHandler.CommandName, Role.Owner)
            .Allow(ChangePasswordHandler.CommandName, Role.Cashier)
            .Allow(SaveCatalogItemHandler.CommandName, Role.Manager)
            .Allow(ReceiveStockHandler.CommandName, Role.Manager)
            .Allow(AdjustStockHandler.CommandName, Role.Manager)
            .Allow(CreateCustomerHandler.CommandName, Role.Cashier)
            .Allow(UpdateCustomerHandler.CommandName, Role.Manager)
            .Allow(IssueInvoiceHandler.CommandName, Role.Cashier)
            .Allow(OpenCashSessionHandler.CommandName, Role.Manager);
        var handlers = new ICommandHandler[]
        {
            new CreateUserHandler(Hasher, Clock, Settings),
            new DeactivateUserHandler(Clock),
            new ChangePasswordHandler(Hasher, Settings),
            new SaveCatalogItemHandler(Clock),
            new ReceiveStockHandler(new StockPoster(Clock, StockSettings)),
            new AdjustStockHandler(new StockPoster(Clock, StockSettings)),
            new CreateCustomerHandler(Clock),
            new UpdateCustomerHandler(Clock),
            new IssueInvoiceHandler(Clock, StockSettings),
            new OpenCashSessionHandler(Clock),
        };
        Pipeline = new CommandPipeline(Database, permissions, handlers, Clock, reporter);
    }

    public ActorContext Owner => new(OwnerId, Role.Owner);

    /// <summary>Sends one command through the pipeline as <paramref name="actor"/>.</summary>
    public CommandOutcome Run(ActorContext actor, string name, string payload, string secret = null, Guid? id = null) =>
        Pipeline.Execute(new CommandRequest(id ?? Guid.NewGuid(), ShopId, Guid.Parse("33333333-3333-3333-3333-333333333333"), actor, name, payload, secret));

    /// <summary>Creates a user as the owner and returns their id. Fails the test loudly if it was refused.</summary>
    public Guid AddUser(string username, Role role, string secret)
    {
        var outcome = Run(Owner, CreateUserHandler.CommandName, "{\"username\":\"" + username + "\",\"role\":\"" + role + "\"}", secret);
        if (!outcome.Succeeded)
        {
            throw new InvalidOperationException("Could not create test user: " + outcome.ErrorCode);
        }

        return Guid.Parse(outcome.ResultRef);
    }

    /// <summary>Counts rows, for example <c>Count("audit_event WHERE outcome='rejected'")</c>.</summary>
    public int Count(string tableAndFilter)
    {
        using var connection = Database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT count(*) FROM " + tableAndFilter;
        return Convert.ToInt32(command.ExecuteScalar());
    }

    /// <summary>Runs a query that returns one value, for example a sum.</summary>
    public object Scalar(string sql)
    {
        using var connection = Database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar();
    }

    /// <summary>All text the system keeps that could leak a secret: audit lines, command receipts and error reports.</summary>
    public string AllStoredText()
    {
        using var connection = Database.Open();
        var text = Query(connection, "SELECT group_concat(action||' '||target_type||' '||target_id||' '||outcome||' '||ifnull(reason,'')||' '||correlation_id, ' ') FROM audit_event")
                   + Query(connection, "SELECT group_concat(command_id||' '||request_hash||' '||ifnull(result_ref,''), ' ') FROM command_receipt");
        var reports = Directory.Exists(ReportFolder) ? string.Concat(Directory.GetFiles(ReportFolder).Select(File.ReadAllText)) : string.Empty;
        return text + reports;
    }

    private static string Query(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToString(command.ExecuteScalar()) ?? string.Empty;
    }
}
