using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Facturation.Core;
using Facturation.Core.Commands;
using Facturation.Core.Security;
using Facturation.Data;
using Facturation.Data.Unit;
using Facturation.Platform.Reporting;
using Facturation.Service.Handlers;
using Facturation.Tests.Support;
using Microsoft.Data.Sqlite;
using Xunit;

namespace Facturation.Tests.Service;

/// <summary>The safe-save pipeline against a real temporary encrypted database. The handlers below only write rows into a scratch table.</summary>
public class CommandPipelineTests
{
    private const string SecretPayload = "SECRET-PAYLOAD-12345";

    private readonly string _folder = TempFolder.Create();
    private readonly FakeClock _clock = new();
    private readonly Guid _shop = Guid.NewGuid();
    private readonly Guid _device = Guid.NewGuid();
    private readonly ActorContext _cashier = new(Guid.NewGuid(), Role.Cashier);
    private readonly ShopDatabase _database;
    private readonly ScratchHandler _insert = new("Insert", (unit, request) => HandlerResult.Ok("done:" + request.Payload));
    private readonly CommandPipeline _pipeline;
    private readonly string _reportFolder;

    public CommandPipelineTests()
    {
        _database = new ShopDatabase(Path.Combine(_folder, "shop.db"), "test-key");
        _database.Migrate();
        using (var connection = _database.Open())
        {
            Run(connection, "CREATE TABLE scratch(id TEXT PRIMARY KEY, text TEXT)");
        }

        _reportFolder = Path.Combine(_folder, "reports");
        var reporter = new ErrorReporter(new ReporterInfo("service", "1.0", "inst-0123456789", "Test"), new ReportQueue(_reportFolder, _clock),
            new BreadcrumbTrail(_clock), new RecordingLog(), _clock);

        var handlers = new ICommandHandler[]
        {
            _insert,
            new ScratchHandler("InsertThenThrow", (unit, request) => { Insert(unit, request); throw new InvalidOperationException("disk broke"); }),
            new ScratchHandler("InsertThenRefuse", (unit, request) => { Insert(unit, request); return HandlerResult.Refuse("not_enough_stock"); }),
            new ScratchHandler("InsertThenLoseReceiptTable", (unit, request) => { Insert(unit, request); Execute(unit, "DROP TABLE command_receipt"); return HandlerResult.Ok("x"); }),
            new ScratchHandler("OwnerOnly", (unit, request) => HandlerResult.Ok("owner-done")),
        };
        var permissions = new CommandPermissions()
            .Allow("Insert", Role.Cashier).Allow("InsertThenThrow", Role.Cashier).Allow("InsertThenRefuse", Role.Cashier)
            .Allow("InsertThenLoseReceiptTable", Role.Cashier).Allow("OwnerOnly", Role.Owner);
        _pipeline = new CommandPipeline(_database, permissions, handlers, _clock, reporter);
    }

    [Fact]
    public void E16_the_same_command_sent_twice_is_saved_once_and_answered_twice()
    {
        var request = Request("Insert", "a");

        var first = _pipeline.Execute(request);
        var second = _pipeline.Execute(request);

        Assert.True(first.Succeeded);
        Assert.False(first.IsReplay);
        Assert.True(second.Succeeded);
        Assert.True(second.IsReplay);
        Assert.Equal(first.ResultRef, second.ResultRef);
        Assert.Equal(1, _insert.Runs);
        Assert.Equal(1, Count("scratch"));
        Assert.Equal(1, Count("command_receipt"));
    }

    [Fact]
    public void E19_E122_a_lost_reply_is_harmless_because_the_retry_returns_the_original_answer()
    {
        var request = Request("Insert", "invoice-1");
        _pipeline.Execute(request); // the reply to this call "never arrives"

        var retry = _pipeline.Execute(request);

        Assert.Equal("done:invoice-1", retry.ResultRef);
        Assert.Equal(1, _insert.Runs);
    }

    [Fact]
    public void E18_the_same_id_with_changed_content_is_refused_and_nothing_is_written()
    {
        var id = Guid.NewGuid();
        _pipeline.Execute(Request("Insert", "100", id));

        var changed = _pipeline.Execute(Request("Insert", "999", id));

        Assert.False(changed.Succeeded);
        Assert.Equal(CommandErrors.CommandIdReused, changed.ErrorCode);
        Assert.Equal(1, Count("scratch"));
        Assert.Equal(1, _insert.Runs);
    }

    [Fact]
    public void E18_the_same_id_from_another_person_or_another_pc_is_refused()
    {
        var id = Guid.NewGuid();
        _pipeline.Execute(Request("Insert", "a", id));

        var otherPerson = new CommandRequest(id, _shop, _device, new ActorContext(Guid.NewGuid(), Role.Cashier), "Insert", "a");
        var otherPc = new CommandRequest(id, _shop, Guid.NewGuid(), _cashier, "Insert", "a");

        Assert.Equal(CommandErrors.CommandIdReused, _pipeline.Execute(otherPerson).ErrorCode);
        Assert.Equal(CommandErrors.CommandIdReused, _pipeline.Execute(otherPc).ErrorCode);
        Assert.Equal(1, _insert.Runs);
    }

    [Fact]
    public async Task E29_a_double_click_from_many_threads_is_saved_once()
    {
        var request = Request("Insert", "pay-50");

        var outcomes = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() => _pipeline.Execute(request))));

        Assert.All(outcomes, outcome => Assert.True(outcome.Succeeded));
        Assert.Equal(1, outcomes.Count(outcome => !outcome.IsReplay));
        Assert.All(outcomes, outcome => Assert.Equal("done:pay-50", outcome.ResultRef));
        Assert.Equal(1, _insert.Runs);
        Assert.Equal(1, Count("scratch"));
    }

    [Fact]
    public void E42_a_failure_after_writing_leaves_no_rows_and_no_receipt_and_is_reported()
    {
        var outcome = _pipeline.Execute(Request("InsertThenThrow", "half"));

        Assert.False(outcome.Succeeded);
        Assert.Equal(CommandErrors.InternalError, outcome.ErrorCode);
        Assert.Equal(0, Count("scratch"));
        Assert.Equal(0, Count("command_receipt"));
        Assert.Single(Directory.GetFiles(_reportFolder, "*.json"));
    }

    [Fact]
    public void E42_a_failure_while_writing_the_receipt_undoes_everything_including_the_change()
    {
        var outcome = _pipeline.Execute(Request("InsertThenLoseReceiptTable", "half"));

        Assert.Equal(CommandErrors.InternalError, outcome.ErrorCode);
        Assert.Equal(0, Count("scratch"));
        Assert.Equal(0, Count("command_receipt")); // the table is back, because the DROP was undone too
    }

    [Fact]
    public void A_business_refusal_saves_nothing_and_a_corrected_retry_with_the_same_id_can_still_succeed()
    {
        var id = Guid.NewGuid();
        var refused = _pipeline.Execute(Request("InsertThenRefuse", "x", id));

        Assert.False(refused.Succeeded);
        Assert.Equal("not_enough_stock", refused.ErrorCode);
        Assert.Equal(0, Count("scratch"));
        Assert.Equal(0, Count("command_receipt"));

        var retry = _pipeline.Execute(Request("Insert", "x", id));
        Assert.NotEqual(CommandErrors.CommandIdReused, retry.ErrorCode);
        Assert.True(retry.Succeeded);
    }

    [Fact]
    public void E03_E117_a_cashier_calling_an_owner_command_is_refused_audited_and_the_handler_does_not_run()
    {
        var outcome = _pipeline.Execute(Request("OwnerOnly", "x"));

        Assert.Equal(CommandErrors.PermissionDenied, outcome.ErrorCode);
        Assert.Equal(0, Count("command_receipt"));
        Assert.Equal(1, Count("audit_event WHERE outcome='rejected' AND reason='permission_denied' AND action='OwnerOnly'"));
    }

    [Fact]
    public void An_unknown_command_is_refused_and_audited()
    {
        var outcome = _pipeline.Execute(Request("DeleteEverything", "x"));

        Assert.Equal(CommandErrors.UnknownCommand, outcome.ErrorCode);
        Assert.Equal(1, Count("audit_event WHERE reason='unknown_command'"));
    }

    [Fact]
    public void A_success_is_audited_and_the_audit_never_contains_the_payload()
    {
        _pipeline.Execute(Request("Insert", SecretPayload));
        _pipeline.Execute(Request("OwnerOnly", SecretPayload));

        Assert.Equal(1, Count("audit_event WHERE outcome='succeeded'"));
        Assert.Equal(0, Count("audit_event WHERE action || target_id || ifnull(reason,'') LIKE '%" + SecretPayload + "%'"));
    }

    [Fact]
    public void The_audit_trail_cannot_be_changed_or_deleted()
    {
        _pipeline.Execute(Request("Insert", "a"));
        using var connection = _database.Open();

        Assert.ThrowsAny<Exception>(() => Run(connection, "UPDATE audit_event SET outcome='x'"));
        Assert.ThrowsAny<Exception>(() => Run(connection, "DELETE FROM audit_event"));
    }

    [Fact]
    public void Two_handlers_with_the_same_name_are_a_programming_mistake()
    {
        var twice = new ICommandHandler[] { _insert, _insert };

        Assert.Throws<ArgumentException>(() =>
            new CommandPipeline(_database, new CommandPermissions(), twice, _clock, null));
    }

    private CommandRequest Request(string name, string payload, Guid? id = null) =>
        new(id ?? Guid.NewGuid(), _shop, _device, _cashier, name, payload);

    private int Count(string tableAndFilter)
    {
        SqliteConnection.ClearAllPools();
        using var connection = _database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT count(*) FROM " + tableAndFilter;
        return Convert.ToInt32(command.ExecuteScalar());
    }

    private static void Insert(UnitOfWork unit, CommandRequest request)
    {
        using var command = unit.CreateCommand("INSERT INTO scratch(id, text) VALUES(@id, @text)");
        command.Parameters.AddWithValue("@id", Guid.NewGuid().ToString());
        command.Parameters.AddWithValue("@text", request.Payload);
        command.ExecuteNonQuery();
    }

    private static void Execute(UnitOfWork unit, string sql)
    {
        using var command = unit.CreateCommand(sql);
        command.ExecuteNonQuery();
    }

    private static void Run(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    /// <summary>A handler for tests: writes one scratch row, counts how often it ran, then does what the test asked.</summary>
    private sealed class ScratchHandler : ICommandHandler
    {
        private readonly Func<UnitOfWork, CommandRequest, HandlerResult> _behaviour;
        private int _runs;

        public ScratchHandler(string name, Func<UnitOfWork, CommandRequest, HandlerResult> behaviour)
        {
            Name = name;
            _behaviour = behaviour;
        }

        public string Name { get; }

        public int Runs => _runs;

        public HandlerResult Handle(UnitOfWork unit, CommandRequest request)
        {
            Interlocked.Increment(ref _runs);
            Insert(unit, request);
            return _behaviour(unit, request);
        }
    }
}
