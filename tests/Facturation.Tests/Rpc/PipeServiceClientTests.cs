using System;
using System.IO.Pipes;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Facturation.App.Services.Client;
using Facturation.Contracts.Rpc;
using Facturation.Platform.Ipc;
using Facturation.Service.Handlers;
using Facturation.Service.Rpc;
using Facturation.Tests.Support;
using Xunit;

namespace Facturation.Tests.Rpc;

/// <summary>The App's real client against the real server over a real pipe.</summary>
public class PipeServiceClientTests : IDisposable
{
    private static readonly TimeSpan[] Quick = { TimeSpan.FromMilliseconds(10), TimeSpan.FromMilliseconds(10) };

    private readonly RpcHarness _h = new();

    public void Dispose() => _h.Dispose();

    private PipeServiceClient NewClient(TimeSpan[] delays = null, TimeSpan? timeout = null) => new(_h.PipeName, delays ?? Quick, timeout);

    private async Task<PipeServiceClient> SignedInOwner()
    {
        var client = NewClient();
        var result = await client.SignInAsync(SecurityHarness.OwnerName, SecurityHarness.OwnerPassword);
        Assert.True(result.Ok);
        return client;
    }

    private static string CreateUserPayload(string name) => "{\"username\":\"" + name + "\",\"role\":\"Cashier\"}";

    [Fact]
    public async Task Hello_sign_in_and_a_command_work_and_the_state_becomes_connected()
    {
        using var client = NewClient();
        Assert.Equal(ConnectionState.Connecting, client.State);

        var hello = await client.HelloAsync();
        Assert.True(hello.Ok);
        Assert.False(hello.Value.FirstRunNeeded);
        Assert.Equal(ConnectionState.Connected, client.State);

        var signedIn = await client.SignInAsync(SecurityHarness.OwnerName, SecurityHarness.OwnerPassword);
        Assert.Equal("Owner", signedIn.Value.Role);

        var created = await client.SendCommandAsync(Guid.NewGuid(), CreateUserHandler.CommandName, CreateUserPayload("amine"), "4829");
        Assert.True(created.Ok, created.ErrorCode);
        Assert.Equal(1, _h.Service.Count("app_user WHERE username='amine'"));
    }

    [Fact]
    public async Task Refusals_come_back_as_codes_not_exceptions_and_the_lock_minutes_are_kept()
    {
        using var client = NewClient();
        var wrong = await client.SignInAsync(SecurityHarness.OwnerName, "bad");
        Assert.False(wrong.Ok);
        Assert.Equal(RpcErrors.InvalidCredentials, wrong.ErrorCode);

        for (var i = 0; i < 5; i++)
        {
            await client.SignInAsync(SecurityHarness.OwnerName, "bad" + i);
        }

        var locked = await client.SignInAsync(SecurityHarness.OwnerName, SecurityHarness.OwnerPassword);
        Assert.Equal(RpcErrors.AccountLocked, locked.ErrorCode);
        Assert.True(locked.RetryAfterMinutes >= 1);
        Assert.Equal(ConnectionState.Connected, client.State);
    }

    [Fact]
    public async Task When_no_service_is_running_the_answer_is_unreachable_and_the_state_disconnected()
    {
        using var client = new PipeServiceClient("Facturation.Test.NobodyHome." + Guid.NewGuid().ToString("N"), Quick);
        var changed = 0;
        client.StateChanged += () => changed++;

        var result = await client.HelloAsync();

        Assert.False(result.Ok);
        Assert.Equal(ClientErrors.ServiceUnreachable, result.ErrorCode);
        Assert.Equal(ConnectionState.Disconnected, client.State);
        Assert.Equal(1, changed);
    }

    [Fact]
    public async Task A_command_sent_while_the_service_is_down_is_reported_as_not_done()
    {
        using var client = new PipeServiceClient("Facturation.Test.NobodyHome." + Guid.NewGuid().ToString("N"), Quick);
        var result = await client.SendCommandAsync(Guid.NewGuid(), CreateUserHandler.CommandName, CreateUserPayload("x1"), "4829");
        Assert.Equal(ClientErrors.ServiceUnreachable, result.ErrorCode); // never delivered, so the screen may say "nothing was changed"
    }

    [Fact]
    public async Task E122_a_lost_reply_is_retried_with_the_same_id_and_the_change_happens_exactly_once()
    {
        using var client = await SignedInOwner();
        var drops = 0;
        _h.Server.ShouldDropReply = request => request.Contains("CreateUser") && Interlocked.Increment(ref drops) == 1;

        var id = Guid.NewGuid();
        var result = await client.SendCommandAsync(id, CreateUserHandler.CommandName, CreateUserPayload("amine"), "4829");

        Assert.True(result.Ok, result.ErrorCode);
        Assert.True(result.Value.IsReplay, "the retry was answered from what the first try already saved");
        Assert.Equal(1, _h.Service.Count("app_user WHERE username='amine'"));
        Assert.Equal(1, _h.Service.Count("command_receipt WHERE command_id='" + id + "'"));
        Assert.Equal(ConnectionState.Connected, client.State);
    }

    [Fact]
    public async Task E121_E122_when_every_reply_is_lost_the_outcome_is_unknown_and_a_later_resend_with_the_same_id_settles_it()
    {
        using var client = await SignedInOwner();
        var states = new System.Collections.Generic.List<ConnectionState>();
        client.StateChanged += () => states.Add(client.State);
        _h.Server.ShouldDropReply = request => request.Contains("CreateUser");

        var id = Guid.NewGuid();
        var unknown = await client.SendCommandAsync(id, CreateUserHandler.CommandName, CreateUserPayload("amine"), "4829");

        Assert.False(unknown.Ok);
        Assert.Equal(ClientErrors.OutcomeUnknown, unknown.ErrorCode);
        Assert.Equal(ConnectionState.OutcomeUnknown, client.State);
        Assert.Contains(ConnectionState.OutcomeUnknown, states);
        Assert.Equal(1, _h.Service.Count("app_user WHERE username='amine'")); // it WAS saved, and only once, despite 3 sends

        _h.Server.ShouldDropReply = null; // the link is healthy again
        var settled = await client.SendCommandAsync(id, CreateUserHandler.CommandName, CreateUserPayload("amine"), "4829");
        Assert.True(settled.Ok);
        Assert.True(settled.Value.IsReplay);
        Assert.Equal(1, _h.Service.Count("app_user WHERE username='amine'"));
        Assert.Equal(ConnectionState.Connected, client.State);
    }

    [Fact]
    public async Task A_resend_with_the_same_id_but_other_content_is_refused()
    {
        using var client = await SignedInOwner();
        var id = Guid.NewGuid();
        await client.SendCommandAsync(id, CreateUserHandler.CommandName, CreateUserPayload("amine"), "4829");

        var other = await client.SendCommandAsync(id, CreateUserHandler.CommandName, CreateUserPayload("someone-else"), "4829");

        Assert.Equal(RpcErrors.CommandIdReused, other.ErrorCode);
        Assert.Equal(0, _h.Service.Count("app_user WHERE username='someone-else'"));
    }

    [Fact]
    public async Task A_service_that_never_answers_is_given_up_on_instead_of_freezing_the_screen()
    {
        var name = "Facturation.Test.Silent." + Guid.NewGuid().ToString("N");
        using var silent = new NamedPipeServerStream(name, PipeDirection.InOut, 4, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        _ = Task.Run(() =>
        {
            silent.WaitForConnection();
            MessageFraming.Read(silent); // reads the request and then says nothing
            Thread.Sleep(5000);
        });
        using var client = new PipeServiceClient(name, new TimeSpan[0], TimeSpan.FromMilliseconds(400));

        var started = DateTime.UtcNow;
        var result = await client.SendCommandAsync(Guid.NewGuid(), "CreateUser", "{}");

        Assert.Equal(ClientErrors.OutcomeUnknown, result.ErrorCode);
        Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(4));
    }

    [Fact]
    public async Task After_the_service_restarts_the_client_reconnects_by_itself()
    {
        using var client = NewClient();
        Assert.True((await client.HelloAsync()).Ok);

        _h.Server.Stop();
        var down = await client.HelloAsync();
        Assert.Equal(ClientErrors.ServiceUnreachable, down.ErrorCode);
        Assert.Equal(ConnectionState.Disconnected, client.State);

        using var again = new PipeServer(_h.PipeName, _h.Dispatcher, new RecordingLog());
        again.Start();
        Assert.True((await client.HelloAsync()).Ok);
        Assert.Equal(ConnectionState.Connected, client.State);
    }

    [Fact]
    public async Task When_the_session_ends_the_client_forgets_it_and_tells_the_screen()
    {
        using var client = NewClient();
        var signedIn = await client.SignInAsync(SecurityHarness.OwnerName, SecurityHarness.OwnerPassword);
        string lost = null;
        client.SessionLost += code => lost = code;

        _h.Service.Sessions.SignOut(signedIn.Value.Token); // for example the service restarted, or idle time ran out

        var result = await client.ListUsersAsync();
        Assert.Equal(RpcErrors.SessionInvalid, result.ErrorCode);
        Assert.Equal(RpcErrors.SessionInvalid, lost);
        Assert.Equal(RpcErrors.SessionInvalid, (await client.ListUsersAsync()).ErrorCode); // token is gone, not re-sent
    }

    [Fact]
    public async Task Sign_out_forgets_the_session_even_when_the_service_is_gone()
    {
        using var client = await SignedInOwner();
        _h.Server.Stop();
        await client.SignOutAsync();
        _h.Server.ShouldDropReply = null;

        using var again = new PipeServer(_h.PipeName, _h.Dispatcher, new RecordingLog());
        again.Start();
        Assert.Equal(RpcErrors.SessionInvalid, (await client.ListUsersAsync()).ErrorCode);
    }

    [Fact]
    public async Task Requests_from_several_screens_threads_are_handled_one_at_a_time_without_mixing_answers()
    {
        using var client = await SignedInOwner();
        var tasks = Enumerable.Range(0, 15).Select(i => client.SendCommandAsync(Guid.NewGuid(), CreateUserHandler.CommandName, CreateUserPayload("user" + i), "4829")).ToArray();
        var results = await Task.WhenAll(tasks);

        Assert.All(results, r => Assert.True(r.Ok, r.ErrorCode));
        Assert.Equal(15, _h.Service.Count("app_user WHERE username LIKE 'user%'"));
    }

    [Fact]
    public async Task The_owner_flow_for_the_recovery_code_works_through_the_client()
    {
        using var client = await SignedInOwner();
        var code = await client.GetRecoveryCodeAsync();
        Assert.True(code.Ok);
        Assert.True((await client.ConfirmRecoverySavedAsync()).Ok);
        Assert.Equal(RpcErrors.NoRecoveryCodePending, (await client.GetRecoveryCodeAsync()).ErrorCode);
        var users = await client.ListUsersAsync();
        Assert.Equal(new[] { "Owner", "Inspector" }, users.Value.Users.Select(u => u.Role));
    }

    [Fact]
    public async Task The_client_never_leaves_a_stream_behind_after_many_calls()
    {
        using var client = NewClient();
        for (var i = 0; i < 50; i++)
        {
            await client.HelloAsync();
        }

        Assert.Equal(ConnectionState.Connected, client.State);
        Assert.DoesNotContain(_h.Log.Lines, l => l.StartsWith("WARN") || l.StartsWith("ERROR"));
    }
}
