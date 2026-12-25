using System;
using System.Collections.Generic;
using Facturation.Contracts.Security;
using Facturation.Contracts.Shop;
using Facturation.Platform.Time;
using Facturation.Service.Security;

namespace Facturation.Service.Shop;

/// <summary>The one list of shop commands with the rights that allow each. Some commands ask for more inside, by what they change.</summary>
public static class ShopCommands
{
    /// <summary>Creates every shop command.</summary>
    public static IReadOnlyList<IShopCommand> All(IClock clock, PasswordHasher hasher)
    {
        var commands = new List<IShopCommand>();
        void Add<T>(string name, string[] rights, Func<ShopWriter, T, string> run)
            where T : class => commands.Add(new ShopCommand<T>(clock, name, rights, run));

        Add<SaveArticlesPayload>("SaveArticles", new[] { RightsCatalog.EditArticles }, ArticleCommands.Save);
        Add<RowPayload>("RemoveArticle", new[] { RightsCatalog.EditArticles }, ArticleCommands.Remove);
        Add<CountStockPayload>("CountStock", new[] { RightsCatalog.StockCount }, ArticleCommands.Count);
        Add<AddPhotoPayload>("AddPhoto", new[] { RightsCatalog.CustomerReturns, RightsCatalog.StockCount }, PhotoCommands.Add);
        Add<SaveNamePayload>("SaveName", new[] { RightsCatalog.EditArticles, RightsCatalog.Expenses }, ArticleCommands.SaveName);
        Add<SaveNamePayload>("RemoveName", new[] { RightsCatalog.EditArticles, RightsCatalog.Expenses }, ArticleCommands.RemoveName);

        Add<SavePartiesPayload>("SaveParties", new[] { RightsCatalog.Clients, RightsCatalog.Suppliers }, (shop, payload) => PartyCommands.Save(shop, payload, hasher));
        Add<RowPayload>("RemoveParty", new[] { RightsCatalog.ClientTerms, RightsCatalog.Suppliers }, PartyCommands.Remove);

        Add<RecordDocumentPayload>("RecordDocument", new[] { RightsCatalog.Sell, RightsCatalog.CustomerReturns, RightsCatalog.Buy, RightsCatalog.SupplierReturns, RightsCatalog.Orders, RightsCatalog.Quotes }, (shop, payload) => DocumentCommands.Record(shop, payload, hasher));
        Add<EditDocumentPayload>("EditDocument", new[] { RightsCatalog.EditSales, RightsCatalog.Buy }, DocumentCommands.Edit);
        Add<RowPayload>("CancelDocument", new[] { RightsCatalog.EditSales, RightsCatalog.CustomerReturns, RightsCatalog.CancelPurchases, RightsCatalog.SupplierReturns, RightsCatalog.Orders }, DocumentCommands.Cancel);
        Add<RowsPayload>("MakeInvoice", new[] { RightsCatalog.MakeInvoice }, DocumentCommands.MakeInvoice);
        Add<RowPayload>("CancelInvoice", new[] { RightsCatalog.EditSales }, DocumentCommands.CancelInvoice);
        Add<RowPayload>("DeliverLine", new[] { RightsCatalog.Sell }, DocumentCommands.Deliver);

        Add<RecordPaymentPayload>("RecordPayment", new[] { RightsCatalog.Payments }, MoneyCommands.RecordPayment);
        Add<RowPayload>("CancelPayment", new[] { RightsCatalog.EditPayments }, MoneyCommands.CancelPayment);
        Add<MoveSafePayload>("MoveSafe", new[] { RightsCatalog.ManageTill }, MoneyCommands.MoveSafe);
        Add<RowPayload>("CancelSafe", new[] { RightsCatalog.ManageTill }, MoneyCommands.CancelSafe);
        Add<TillFloatRow>("SaveFloat", new[] { RightsCatalog.ManageTill }, TillCommands.SaveFloat);
        Add<RowPayload>("RemoveFloat", new[] { RightsCatalog.ManageTill }, TillCommands.RemoveFloat);
        Add<TillClosingRow>("CloseTill", new[] { RightsCatalog.Till }, TillCommands.Close);
        Add<RowPayload>("CancelClosing", new[] { RightsCatalog.ManageTill }, TillCommands.CancelClosing);
        Add<ExpenseRow>("SaveExpense", new[] { RightsCatalog.Expenses }, MoneyCommands.SaveExpense);
        Add<RowPayload>("RemoveExpense", new[] { RightsCatalog.Expenses }, MoneyCommands.RemoveExpense);
        Add<MoveBankPayload>("MoveBank", new[] { RightsCatalog.Bank }, MoneyCommands.MoveBank);
        Add<RowPayload>("CancelBankLine", new[] { RightsCatalog.Bank }, MoneyCommands.CancelBankLine);
        Add<BankAccountRow>("SaveAccount", new[] { RightsCatalog.Bank }, MoneyCommands.SaveAccount);
        Add<RowPayload>("RemoveAccount", new[] { RightsCatalog.Bank }, MoneyCommands.RemoveAccount);
        return commands;
    }
}
