using System.Linq;
using Facturation.Core;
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
    public static CommandPipeline CreatePipeline(ShopDatabase database, PasswordHasher hasher, IClock clock, SecuritySettings settings, ErrorReporter reporter, StockSettings stock = null)
    {
        stock ??= StockSettings.Default;
        var shopCommands = ShopCommands.All(clock, hasher);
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
            .Allow(OpenCashSessionHandler.CommandName, Role.Manager)
            .Allow(SaveSettingsHandler.CommandName, Role.Owner);
        var handlers = new ICommandHandler[]
        {
            new CreateUserHandler(hasher, clock, settings),
            new DeactivateUserHandler(clock),
            new ChangePasswordHandler(hasher, settings),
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
            permissions.Allow(command.Name, command.LowestRole);
        }

        return new CommandPipeline(database, permissions, handlers.Concat(shopCommands).ToArray(), clock, reporter);
    }
}
