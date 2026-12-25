using System;
using System.Collections.Generic;
using Facturation.Contracts.Shop;
using Facturation.Core;
using Facturation.Platform.Time;
using Facturation.Service.Security;

namespace Facturation.Service.Shop;

/// <summary>The one list of shop commands with the lowest role that may send each. Some commands ask for more inside, by what they change.</summary>
public static class ShopCommands
{
    /// <summary>Creates every shop command.</summary>
    public static IReadOnlyList<IShopCommand> All(IClock clock, PasswordHasher hasher)
    {
        var commands = new List<IShopCommand>();
        void Add<T>(string name, Role role, Func<ShopWriter, T, string> run)
            where T : class => commands.Add(new ShopCommand<T>(clock, name, role, run));

        Add<SaveArticlesPayload>("SaveArticles", Role.Manager, ArticleCommands.Save);
        Add<RowPayload>("RemoveArticle", Role.Manager, ArticleCommands.Remove);
        Add<CountStockPayload>("CountStock", Role.Manager, ArticleCommands.Count);
        Add<AddPhotoPayload>("AddPhoto", Role.Manager, PhotoCommands.Add);
        Add<SaveNamePayload>("SaveName", Role.Manager, ArticleCommands.SaveName);
        Add<SaveNamePayload>("RemoveName", Role.Manager, ArticleCommands.RemoveName);

        Add<SavePartiesPayload>("SaveParties", Role.Cashier, (shop, payload) => PartyCommands.Save(shop, payload, hasher));
        Add<RowPayload>("RemoveParty", Role.Manager, PartyCommands.Remove);

        Add<RecordDocumentPayload>("RecordDocument", Role.Cashier, (shop, payload) => DocumentCommands.Record(shop, payload, hasher));
        Add<EditDocumentPayload>("EditDocument", Role.Manager, DocumentCommands.Edit);
        Add<RowPayload>("CancelDocument", Role.Manager, DocumentCommands.Cancel);
        Add<RowsPayload>("MakeInvoice", Role.Cashier, DocumentCommands.MakeInvoice);
        Add<RowPayload>("CancelInvoice", Role.Manager, DocumentCommands.CancelInvoice);
        Add<RowPayload>("DeliverLine", Role.Cashier, DocumentCommands.Deliver);

        Add<RecordPaymentPayload>("RecordPayment", Role.Cashier, MoneyCommands.RecordPayment);
        Add<RowPayload>("CancelPayment", Role.Manager, MoneyCommands.CancelPayment);
        Add<MoveSafePayload>("MoveSafe", Role.Manager, MoneyCommands.MoveSafe);
        Add<RowPayload>("CancelSafe", Role.Manager, MoneyCommands.CancelSafe);
        Add<TillFloatRow>("SaveFloat", Role.Manager, TillCommands.SaveFloat);
        Add<RowPayload>("RemoveFloat", Role.Manager, TillCommands.RemoveFloat);
        Add<TillClosingRow>("CloseTill", Role.Cashier, TillCommands.Close);
        Add<RowPayload>("CancelClosing", Role.Manager, TillCommands.CancelClosing);
        Add<ExpenseRow>("SaveExpense", Role.Manager, MoneyCommands.SaveExpense);
        Add<RowPayload>("RemoveExpense", Role.Manager, MoneyCommands.RemoveExpense);
        Add<MoveBankPayload>("MoveBank", Role.Manager, MoneyCommands.MoveBank);
        Add<RowPayload>("CancelBankLine", Role.Manager, MoneyCommands.CancelBankLine);
        Add<BankAccountRow>("SaveAccount", Role.Manager, MoneyCommands.SaveAccount);
        Add<RowPayload>("RemoveAccount", Role.Manager, MoneyCommands.RemoveAccount);
        return commands;
    }
}
