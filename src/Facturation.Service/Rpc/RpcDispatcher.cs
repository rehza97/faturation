using System;
using System.Linq;
using System.Text.Json;
using Facturation.Contracts.Rpc;
using Facturation.Core;
using Facturation.Core.Commands;
using Facturation.Data;
using Facturation.Data.Keys;
using Facturation.Data.Repositories;
using Facturation.Data.Unit;
using Facturation.Platform.Ipc;
using Facturation.Platform.Reporting;
using Facturation.Platform.Time;
using Facturation.Service.Handlers;
using Facturation.Service.Security;

namespace Facturation.Service.Rpc;

/// <summary>
/// Turns one request from a screen into one answer. It is the only door from the pipe to the rest of the service, and it is strict:
/// <list type="bullet">
/// <item>only operations on the fixed list in <see cref="RpcOperations"/> exist;</item>
/// <item>a screen too old or too new is refused (tests E63 E128);</item>
/// <item>who the person is and what they may do is never taken from the message: it is looked up from the session token on EVERY request;</item>
/// <item>nothing here throws and nothing logs a message body (bodies hold passwords).</item>
/// </list>
/// </summary>
public sealed class RpcDispatcher
{
    private readonly CommandPipeline _pipeline;
    private readonly SignInService _signIn;
    private readonly SessionStore _sessions;
    private readonly FirstRunSetup _firstRun;
    private readonly DatabaseKeyStore _keys;
    private readonly ShopDatabase _database;
    private readonly IClock _clock;
    private readonly ErrorReporter _reporter;
    private readonly Guid _deviceId;
    private readonly UserRepository _users = new();
    private readonly AuditRepository _audit = new();
    private readonly CatalogRepository _catalog = new();
    private readonly CustomerRepository _customerRecords = new();

    /// <summary>Creates the dispatcher from the service's parts.</summary>
    public RpcDispatcher(CommandPipeline pipeline, SignInService signIn, SessionStore sessions, FirstRunSetup firstRun, DatabaseKeyStore keys,
        ShopDatabase database, IClock clock, ErrorReporter reporter, Guid deviceId)
    {
        _pipeline = pipeline;
        _signIn = signIn;
        _sessions = sessions;
        _firstRun = firstRun;
        _keys = keys;
        _database = database;
        _clock = clock;
        _reporter = reporter;
        _deviceId = deviceId;
    }

    /// <summary>Handles one request text and returns the answer text. Never throws.</summary>
    public string Handle(string requestJson)
    {
        try
        {
            return WireJson.Write(Dispatch(requestJson));
        }
        catch (Exception ex)
        {
            // Broken infrastructure only: nothing was saved by this request. The report holds the exception, never the request text.
            _reporter?.Report(ex, "rpc");
            return WireJson.Write(Refused(RpcErrors.InternalError));
        }
    }

    private RpcResponse Dispatch(string requestJson)
    {
        var request = ParseRequest(requestJson);
        if (request == null || string.IsNullOrEmpty(request.Operation))
        {
            return Refused(RpcErrors.BadRequest);
        }

        if (request.RpcVersion < RpcVersion.MinimumClient || request.RpcVersion > RpcVersion.Current)
        {
            return Refused(RpcErrors.ClientIncompatible, Hello());
        }

        switch (request.Operation)
        {
            case RpcOperations.Hello: return Succeeded(Hello());
            case RpcOperations.FirstRun: return FirstRun(request);
            case RpcOperations.SignIn: return SignIn(request);
            case RpcOperations.SignOut:
                _sessions.SignOut(request.SessionToken);
                return Succeeded(null);
            case RpcOperations.Command: return Command(request);
            case RpcOperations.ListProducts: return SignedIn(request, _ => ListProducts());
            case RpcOperations.ListCustomers: return SignedIn(request, ListCustomers);
            case RpcOperations.ListUsers: return OwnerOnly(request, RpcOperations.ListUsers, _ => ListUsers());
            case RpcOperations.GetRecoveryCode: return OwnerOnly(request, RpcOperations.GetRecoveryCode, _ => GetRecoveryCode());
            case RpcOperations.ConfirmRecoverySaved: return OwnerOnly(request, RpcOperations.ConfirmRecoverySaved, _ => ConfirmRecoverySaved());
            default: return Refused(RpcErrors.UnknownOperation);
        }
    }

    private HelloInfo Hello() => new()
    {
        RpcVersion = RpcVersion.Current,
        MinimumClientVersion = RpcVersion.MinimumClient,
        SchemaVersion = _database.SchemaVersion(),
        FirstRunNeeded = _firstRun.IsNeeded(),
    };

    private RpcResponse FirstRun(RpcRequest request)
    {
        var body = ParseBody<FirstRunBody>(request.Body);
        if (body == null)
        {
            return Refused(RpcErrors.BadRequest);
        }

        var result = _firstRun.Create(body.ShopName, body.OwnerUsername, body.OwnerPassword);
        return result.Succeeded ? Succeeded(null) : Refused(result.ErrorCode);
    }

    private RpcResponse SignIn(RpcRequest request)
    {
        var body = ParseBody<SignInBody>(request.Body);
        if (body == null)
        {
            return Refused(RpcErrors.BadRequest);
        }

        var result = _signIn.SignIn(body.Username, body.Secret);
        if (!result.Succeeded)
        {
            return new RpcResponse { Ok = false, ErrorCode = result.ErrorCode, RetryAfterMinutes = result.RetryAfterMinutes };
        }

        return Succeeded(new SignInInfo
        {
            Token = result.Token,
            UserId = result.UserId.ToString(),
            Username = result.Username,
            Role = result.Role.ToString(),
            RecoveryCodePending = result.Role == Role.Owner && _keys.HasPendingRecoveryCode,
        });
    }

    private RpcResponse Command(RpcRequest request)
    {
        var session = _sessions.ActorFor(request.SessionToken);
        if (!session.Ok)
        {
            return Refused(session.ErrorCode);
        }

        var body = ParseBody<CommandBody>(request.Body);
        if (body == null || !Guid.TryParse(body.CommandId, out var commandId) || string.IsNullOrEmpty(body.Name))
        {
            return Refused(RpcErrors.BadRequest);
        }

        // The actor and the shop come from the session, never from the message: a screen cannot claim a role it does not have.
        var outcome = _pipeline.Execute(new CommandRequest(commandId, session.ShopId, _deviceId, session.Actor, body.Name, body.Payload, body.Secret));
        return outcome.Succeeded
            ? Succeeded(new CommandInfo { ResultRef = outcome.ResultRef, IsReplay = outcome.IsReplay })
            : Refused(outcome.ErrorCode);
    }

    /// <summary>Runs a read that any signed-in person may do. The session is checked first; the action learns the role so it can leave private data out.</summary>
    private RpcResponse SignedIn(RpcRequest request, Func<Role, RpcResponse> action)
    {
        var session = _sessions.ActorFor(request.SessionToken);
        return session.Ok ? action(session.Actor.Role) : Refused(session.ErrorCode);
    }

    /// <summary>Lists customers. The private notes are filled only for a manager or the owner: a cashier's answer never contains them.</summary>
    private RpcResponse ListCustomers(Role role)
    {
        var mayReadNotes = role == Role.Manager || role == Role.Owner;
        using var unit = new UnitOfWork(_database, forReadingOnly: true);
        var customers = _customerRecords.List(unit).Select(c => new CustomerSummary
        {
            Id = c.Id.ToString(),
            Code = c.Code,
            Name = c.Name,
            Phone = c.Phone,
            Address = c.Address,
            Notes = mayReadNotes ? c.Notes : null,
            Active = c.Active,
        }).ToList();
        return Succeeded(new CustomersInfo { Customers = customers });
    }

    private RpcResponse ListProducts()
    {
        using var unit = new UnitOfWork(_database, forReadingOnly: true);
        var products = _catalog.ListWithStock(unit).Select(p => new ProductSummary
        {
            Id = p.Id.ToString(),
            Label = p.Label,
            Sku = p.Sku,
            Barcode = p.Barcode,
            PriceMinor = p.PriceMinor,
            TaxRateScaled = p.TaxRateScaled,
            StockTracked = p.StockTracked,
            Active = p.Active,
            OnHandScaled = p.OnHandScaled,
        }).ToList();
        return Succeeded(new ProductsInfo { Products = products });
    }

    /// <summary>Runs an owner-only read or action. A refused attempt is written to the audit trail (test E03).</summary>
    private RpcResponse OwnerOnly(RpcRequest request, string operation, Func<SessionLookup, RpcResponse> action)
    {
        var session = _sessions.ActorFor(request.SessionToken);
        if (!session.Ok)
        {
            return Refused(session.ErrorCode);
        }

        if (session.Actor.Role != Role.Owner)
        {
            WriteAudit(session, operation, "rejected", RpcErrors.PermissionDenied);
            return Refused(RpcErrors.PermissionDenied);
        }

        var response = action(session);
        if (response.Ok && operation != RpcOperations.ListUsers)
        {
            WriteAudit(session, operation, "succeeded", null); // sensitive actions are recorded; plain reads are not
        }

        return response;
    }

    private RpcResponse ListUsers()
    {
        using var unit = new UnitOfWork(_database, forReadingOnly: true);
        var list = _users.ListAll(unit).Select(u => new UserSummary { Id = u.Id.ToString(), Username = u.Username, Role = u.Role.ToString(), Active = u.Active }).ToList();
        return Succeeded(new UsersInfo { Users = list });
    }

    private RpcResponse GetRecoveryCode()
    {
        var code = _keys.ReadPendingRecoveryCode();
        return code == null ? Refused(RpcErrors.NoRecoveryCodePending) : Succeeded(new RecoveryCodeInfo { Code = code });
    }

    private RpcResponse ConfirmRecoverySaved()
    {
        _keys.ConfirmRecoveryCodeSaved();
        return Succeeded(null);
    }

    private void WriteAudit(SessionLookup session, string action, string outcome, string reason)
    {
        using var unit = new UnitOfWork(_database);
        _audit.Append(unit, new AuditEntry(session.ShopId, session.Actor.Id, action, "rpc", action, outcome, reason, Guid.NewGuid()), _clock.UtcNow);
        unit.Commit();
    }

    private static RpcRequest ParseRequest(string json)
    {
        try
        {
            return WireJson.Read<RpcRequest>(json);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static T ParseBody<T>(string body)
        where T : class
    {
        try
        {
            return string.IsNullOrEmpty(body) ? null : WireJson.Read<T>(body);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static RpcResponse Succeeded(object body) =>
        new() { Ok = true, Body = body == null ? null : WireJson.Write(body) };

    private static RpcResponse Refused(string errorCode, object body = null) =>
        new() { Ok = false, ErrorCode = errorCode, Body = body == null ? null : WireJson.Write(body) };
}
