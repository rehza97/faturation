using System;
using System.Linq;
using Facturation.Contracts.Security;
using Facturation.Core;
using Facturation.Core.Commands;
using Facturation.Core.Domain.Stock;
using Facturation.Core.Security;
using Facturation.Data;
using Facturation.Platform.Reporting;
using Facturation.Platform.Time;
using Facturation.Service.Security;
using Facturation.Service.Shop;

namespace Facturation.Service.Handlers;

/// <summary>The one place that says which commands exist and who may run them. The real service and the tests both build their pipeline here.</summary>
public static class CommandSetup
{
    /// <summary>Creates the gate every change goes through.</summary>
    public static CommandPipeline CreatePipeline(ShopDatabase database, PasswordHasher hasher, IClock clock, SecuritySettings settings, ErrorReporter reporter, StockSettings stock = null,
        Func<CommandRequest, string> licence = null)
    {
        stock ??= StockSettings.Default;
        var shopCommands = ShopCommands.All(clock, hasher);
        var permissions = new CommandPermissions()
            .Allow(CreateUserHandler.CommandName, Role.Owner)
            .Allow(DeactivateUserHandler.CommandName, Role.Owner)
            .Allow(ReactivateUserHandler.CommandName, Role.Owner)
            .Allow(UnlockUserHandler.CommandName, Role.Owner)
            .Allow(ResetUserSecretHandler.CommandName, Role.Owner)
            .Allow(SaveUserRightsHandler.CommandName, Role.Owner)
            .Allow(ChangePasswordHandler.CommandName, Role.Inspector)
            .AllowWith(SaveCatalogItemHandler.CommandName, RightsCatalog.EditArticles)
            .AllowWith(ReceiveStockHandler.CommandName, RightsCatalog.Buy)
            .AllowWith(AdjustStockHandler.CommandName, RightsCatalog.StockCount)
            .AllowWith(CreateCustomerHandler.CommandName, RightsCatalog.Clients)
            .AllowWith(UpdateCustomerHandler.CommandName, RightsCatalog.ClientTerms)
            .AllowWith(IssueInvoiceHandler.CommandName, RightsCatalog.Sell)
            .AllowWith(OpenCashSessionHandler.CommandName, RightsCatalog.ManageTill)
            .Allow(SaveSettingsHandler.CommandName, Role.Owner);
        var handlers = new ICommandHandler[]
        {
            new CreateUserHandler(hasher, clock, settings),
            new DeactivateUserHandler(clock),
            new ReactivateUserHandler(clock),
            new UnlockUserHandler(clock),
            new ResetUserSecretHandler(hasher, clock, settings),
            new SaveUserRightsHandler(clock),
            new ChangePasswordHandler(hasher, clock, settings),
            new SaveCatalogItemHandler(clock),
            new ReceiveStockHandler(new StockPoster(clock, stock)),
            new AdjustStockHandler(new StockPoster(clock, stock)),
            new CreateCustomerHandler(clock),
            new UpdateCustomerHandler(clock),
            new IssueInvoiceHandler(clock, stock),
            new OpenCashSessionHandler(clock),
            new SaveSettingsHandler(clock),
        };
        foreach (var command in shopCommands)
        {
            permissions.AllowWith(command.Name, command.Rights);
        }

        return new CommandPipeline(database, permissions, handlers.Concat(shopCommands).ToArray(), clock, reporter, licence);
    }
}
