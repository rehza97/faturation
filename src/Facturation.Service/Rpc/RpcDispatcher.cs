using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Facturation.Contracts.Rpc;
using Facturation.Contracts.Shop;
using Facturation.Core;
using Facturation.Core.Commands;
using Facturation.Core.Domain.Billing;
using Facturation.Data;
using Facturation.Data.Keys;
using Facturation.Data.Repositories;
using Facturation.Data.Unit;
using Facturation.Platform.Ipc;
using Facturation.Platform.Reporting;
using Facturation.Platform.Time;
using Facturation.Service.Backup;
using Facturation.Service.Handlers;
using Facturation.Service.Security;
using Facturation.Service.Shop;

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
    private readonly DocumentRepository _documents = new();
    private readonly CashSessionRepository _cashSessions = new();
    private readonly CustomerAccountRepository _accounts = new();
    private readonly SettingsRepository _settings = new();
    private readonly ShopRepository _shops = new();
    private readonly BackupService _backups;

    /// <summary>Creates the dispatcher from the service's parts.</summary>
    public RpcDispatcher(CommandPipeline pipeline, SignInService signIn, SessionStore sessions, FirstRunSetup firstRun, DatabaseKeyStore keys,
        ShopDatabase database, IClock clock, ErrorReporter reporter, Guid deviceId, BackupService backups)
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
        _backups = backups;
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

    /// <summary>Asking how far a restore is must work during the restore; everything else waits outside the gate.</summary>
    private RpcResponse Dispatch(string requestJson)
    {
        var request = ParseRequest(requestJson);
        return request?.Operation == RpcOperations.GetBackupProgress
            ? GetBackupProgress(request)
            : _backups.Gate.Pass(() => Dispatch(request), () => Refused(BackupErrors.Busy));
    }

    private RpcResponse Dispatch(RpcRequest request)
    {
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
            case RpcOperations.ListProducts: return SignedIn(request, _ => ListProducts(request));
            case RpcOperations.ListCustomers: return SignedIn(request, role => ListCustomers(request, role));
            case RpcOperations.ListInvoices: return SignedInShop(request, shop => ListInvoices(request, shop));
            case RpcOperations.PreviewInvoice: return SignedIn(request, _ => PreviewInvoice(request));
            case RpcOperations.GetInvoice: return SignedIn(request, _ => GetInvoice(request));
            case RpcOperations.GetCashSession: return SignedInShop(request, shop => GetCashSession(shop));
            case RpcOperations.GetCustomerBalance: return SignedIn(request, _ => GetCustomerBalance(request));
            case RpcOperations.GetSettings: return SignedInShop(request, shop => GetSettings(shop));
            case RpcOperations.GetShopChanges: return SignedInShop(request, shop => GetShopChanges(request, shop));
            case RpcOperations.GetPhoto: return SignedInShop(request, shop => GetPhoto(request, shop));
            case RpcOperations.ListUsers: return OwnerOnly(request, RpcOperations.ListUsers, _ => ListUsers());
            case RpcOperations.GetRecoveryCode: return OwnerOnly(request, RpcOperations.GetRecoveryCode, _ => GetRecoveryCode());
            case RpcOperations.ConfirmRecoverySaved: return OwnerOnly(request, RpcOperations.ConfirmRecoverySaved, _ => ConfirmRecoverySaved());
            case RpcOperations.GetBackups: return OwnerOrNewShop(request, RpcOperations.GetBackups, () => Succeeded(_backups.Describe()));
            case RpcOperations.StartBackup: return OwnerOnly(request, RpcOperations.StartBackup, _ => Started(_backups.StartBackup()));
            case RpcOperations.BackupCopied: return OwnerOnly(request, RpcOperations.BackupCopied, _ => BackupCopied());
            case RpcOperations.StartRestore: return OwnerOrNewShop(request, RpcOperations.StartRestore, () => StartRestore(request));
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

    /// <summary>Like <see cref="SignedIn"/> for reads that need to know which shop the signed-in person belongs to.</summary>
    private RpcResponse SignedInShop(RpcRequest request, Func<Guid, RpcResponse> action)
    {
        var session = _sessions.ActorFor(request.SessionToken);
        return session.Ok ? action(session.ShopId) : Refused(session.ErrorCode);
    }

    /// <summary>Reads the page request. No body means the first page of everything; a body that is not valid, too long or negative is a bad request (null).</summary>
    private static ListQuery ReadQuery(RpcRequest request)
    {
        var query = string.IsNullOrEmpty(request.Body) ? new ListQuery() : ParseBody<ListQuery>(request.Body);
        if (query == null || query.Offset < 0 || query.Limit < 0 || (query.Search != null && query.Search.Length > ListQuery.MaxSearchLength))
        {
            return null;
        }

        query.Search = query.Search?.Trim() ?? string.Empty;
        query.Limit = query.Limit == 0 ? ListQuery.DefaultLimit : Math.Min(query.Limit, ListQuery.MaxLimit);
        return query;
    }

    /// <summary>Lists invoices one page at a time, newest first. Any signed-in person may read them (a cashier reprints a receipt for a customer).</summary>
    private RpcResponse ListInvoices(RpcRequest request, Guid shopId)
    {
        var query = ReadQuery(request);
        if (query == null)
        {
            return Refused(RpcErrors.BadRequest);
        }

        using var unit = new UnitOfWork(_database, forReadingOnly: true);
        var rows = _documents.Page(unit, shopId, query.Search, query.Offset, query.Limit, out var total);
        return Succeeded(new InvoicesInfo { Invoices = rows.Select(Summary).ToList(), Total = total, Offset = query.Offset });
    }

    /// <summary>Works out what a basket comes to with the same arithmetic the sale will use, and writes nothing.</summary>
    private RpcResponse PreviewInvoice(RpcRequest request)
    {
        var body = ParseBody<IssueInvoicePayload>(request.Body);
        if (body == null || body.Lines == null)
        {
            return Refused(RpcErrors.BadRequest);
        }

        var lines = new List<InvoiceLineInput>();
        using (var unit = new UnitOfWork(_database, forReadingOnly: true))
        {
            foreach (var line in body.Lines)
            {
                var product = Guid.TryParse(line?.ItemId, out var id) ? _catalog.FindById(unit, id) : null;
                if (product == null)
                {
                    return Refused("product_not_found");
                }

                lines.Add(new InvoiceLineInput { ItemId = product.Id, QuantityScaled = line.QuantityScaled, UnitPriceMinor = line.UnitPriceMinor, TaxRateScaled = product.TaxRateScaled });
            }
        }

        var totals = InvoiceCalculator.Calculate(lines, out var problem);
        return problem != null
            ? Refused(problem)
            : Succeeded(new InvoicePreview { TotalMinor = totals.TotalMinor, TaxMinor = totals.TaxMinor, LineTotalsMinor = totals.Lines.Select(l => l.TotalMinor).ToList() });
    }

    /// <summary>One invoice with its lines.</summary>
    private RpcResponse GetInvoice(RpcRequest request)
    {
        var body = ParseBody<GetInvoiceQuery>(request.Body);
        if (body == null || !Guid.TryParse(body.Id, out var id))
        {
            return Refused(RpcErrors.BadRequest);
        }

        using var unit = new UnitOfWork(_database, forReadingOnly: true);
        var document = _documents.FindWithLines(unit, id);
        if (document == null)
        {
            return Refused(RpcErrors.NotFound);
        }

        return Succeeded(new InvoiceDetail
        {
            Invoice = Summary(document),
            SellerName = document.SellerName,
            SubtotalMinor = document.SubtotalMinor,
            TaxMinor = document.TaxMinor,
            Lines = document.Lines.Select(l => new InvoiceLineInfo
            {
                Label = l.Label,
                Sku = l.Sku,
                QuantityScaled = l.QuantityScaled,
                UnitPriceMinor = l.UnitPriceMinor,
                TaxRateScaled = l.TaxRateScaled,
                TotalMinor = l.TotalMinor,
            }).ToList(),
        });
    }

    /// <summary>The open cash drawer session, if any.</summary>
    private RpcResponse GetCashSession(Guid shopId)
    {
        using var unit = new UnitOfWork(_database, forReadingOnly: true);
        var session = _cashSessions.FindOpen(unit, shopId);
        return Succeeded(session == null
            ? new CashSessionInfo()
            : new CashSessionInfo
            {
                IsOpen = true,
                Id = session.Id.ToString(),
                OpenedAt = session.OpenedAt.ToString("o"),
                OpeningFloatMinor = session.OpeningFloatMinor,
                CashReceivedMinor = session.CashReceivedMinor,
            });
    }

    /// <summary>What one customer owes the shop.</summary>
    private RpcResponse GetCustomerBalance(RpcRequest request)
    {
        var body = ParseBody<GetCustomerBalanceQuery>(request.Body);
        if (body == null || !Guid.TryParse(body.Id, out var id))
        {
            return Refused(RpcErrors.BadRequest);
        }

        using var unit = new UnitOfWork(_database, forReadingOnly: true);
        return Succeeded(new CustomerBalanceInfo { BalanceMinor = _accounts.Balance(unit, id) });
    }

    /// <summary>What the shop saved on its settings screen; the name is the one of the shop itself, chosen at first run. The first values are in the catalogue both sides share.</summary>
    private RpcResponse GetSettings(Guid shopId)
    {
        using var unit = new UnitOfWork(_database, forReadingOnly: true);
        var values = _settings.All(unit, shopId);
        values["ShopName"] = _shops.LegalName(unit, shopId);
        return Succeeded(new SettingsInfo { Values = values.Select(s => new SettingValue { Name = s.Key, Value = s.Value }).ToList() });
    }

    /// <summary>What changed in the shop since the screen last asked, a part at a time.</summary>
    private RpcResponse GetShopChanges(RpcRequest request, Guid shopId)
    {
        var query = ParseBody<ShopChangesQuery>(request.Body);
        if (query == null)
        {
            return Refused(RpcErrors.BadRequest);
        }

        using var unit = new UnitOfWork(_database, forReadingOnly: true);
        return Succeeded(ShopReader.Read(unit, shopId, query));
    }

    /// <summary>One picture. The lists know the photos from the changes; the picture is only sent when someone looks at it.</summary>
    private RpcResponse GetPhoto(RpcRequest request, Guid shopId)
    {
        using var unit = new UnitOfWork(_database, forReadingOnly: true);
        var picture = new ProofPhotoRepository().Find(unit, shopId, ParseBody<GetPhotoQuery>(request.Body)?.Id);
        return picture == null ? Refused(ShopErrors.NotFound) : Succeeded(new PhotoContent { Jpeg = Convert.ToBase64String(picture) });
    }

    private static InvoiceSummary Summary(DocumentRecord d) => new()
    {
        Id = d.Id.ToString(),
        Number = d.NumberText,
        Date = d.BusinessDate,
        BuyerName = d.BuyerName,
        BuyerCode = d.BuyerCode,
        TotalMinor = d.TotalMinor,
        PaidMinor = d.PaidMinor,
    };

    /// <summary>Lists customers one page at a time. The private notes are filled only for a manager or the owner: a cashier's answer never contains them.</summary>
    private RpcResponse ListCustomers(RpcRequest request, Role role)
    {
        var query = ReadQuery(request);
        if (query == null)
        {
            return Refused(RpcErrors.BadRequest);
        }

        var mayReadNotes = role == Role.Manager || role == Role.Owner;
        using var unit = new UnitOfWork(_database, forReadingOnly: true);
        int total;
        List<CustomerRecord> rows;
        if (query.Id != null)
        {
            var one = Guid.TryParse(query.Id, out var id) ? _customerRecords.FindById(unit, id) : null;
            rows = one == null ? new List<CustomerRecord>() : new List<CustomerRecord> { one };
            total = rows.Count;
        }
        else
        {
            rows = _customerRecords.Page(unit, query.Search, query.Offset, query.Limit, out total);
        }

        var customers = rows.Select(c => new CustomerSummary
        {
            Id = c.Id.ToString(),
            Code = c.Code,
            Name = c.Name,
            Phone = c.Phone,
            Address = c.Address,
            Notes = mayReadNotes ? c.Notes : null,
            Active = c.Active,
        }).ToList();
        return Succeeded(new CustomersInfo { Customers = customers, Total = total, Offset = query.Id != null ? 0 : query.Offset });
    }

    /// <summary>Lists products one page at a time, with stock on hand.</summary>
    private RpcResponse ListProducts(RpcRequest request)
    {
        var query = ReadQuery(request);
        if (query == null)
        {
            return Refused(RpcErrors.BadRequest);
        }

        using var unit = new UnitOfWork(_database, forReadingOnly: true);
        int total;
        List<ProductRecord> rows;
        if (query.Id != null)
        {
            var one = Guid.TryParse(query.Id, out var id) ? _catalog.FindWithStock(unit, id) : null;
            rows = one == null ? new List<ProductRecord>() : new List<ProductRecord> { one };
            total = rows.Count;
        }
        else
        {
            rows = _catalog.Page(unit, query.Search, query.Offset, query.Limit, out total);
        }

        var products = rows.Select(p => new ProductSummary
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
        return Succeeded(new ProductsInfo { Products = products, Total = total, Offset = query.Id != null ? 0 : query.Offset });
    }

    /// <summary>Like <see cref="OwnerOnly"/>, but open to anyone while no shop exists: a new PC starts from a backup before it has an owner.</summary>
    private RpcResponse OwnerOrNewShop(RpcRequest request, string operation, Func<RpcResponse> action) =>
        _firstRun.IsNeeded() ? action() : OwnerOnly(request, operation, _ => action());

    private static RpcResponse Started(BackupTask task) => task == null ? Refused(BackupErrors.Running) : Succeeded(task);

    private RpcResponse StartRestore(RpcRequest request)
    {
        var body = ParseBody<StartRestoreBody>(request.Body);
        return body == null || (body.FileName == null) == (body.IncomingName == null) ? Refused(RpcErrors.BadRequest) : Started(_backups.StartRestore(body));
    }

    private RpcResponse BackupCopied()
    {
        _backups.MarkCopied();
        return Succeeded(null);
    }

    private RpcResponse GetBackupProgress(RpcRequest request)
    {
        var progress = _backups.ProgressOf(ParseBody<BackupTask>(request.Body)?.Id);
        return progress == null ? Refused(RpcErrors.NotFound) : Succeeded(progress);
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
        if (response.Ok && operation != RpcOperations.ListUsers && operation != RpcOperations.GetBackups)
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
