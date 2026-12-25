using System;
using System.Globalization;
using Facturation.Contracts.Shop;
using Facturation.Core;

namespace Facturation.Service.Shop;

/// <summary>Later payments, the safe, the general expenses and the bank book.</summary>
internal static class MoneyCommands
{
    /// <summary>The list of expense types in the table of names.</summary>
    internal const string ExpenseType = "ExpenseType";

    /// <summary>Records a later payment by a client, or to a supplier.</summary>
    internal static string RecordPayment(ShopWriter shop, RecordPaymentPayload payload)
    {
        var party = shop.Party(payload.PartyId);
        if (party.IsSupplier)
        {
            shop.Need(Role.Manager);
        }

        ShopRefusal.Unless(PayModes.IsPaid(payload.Mode), ShopErrors.InvalidField);
        var signed = (party.IsSupplier ? -1 : 1) * Positive(payload.AmountMinor);
        var money = new MoneyRow
        {
            Kind = party.IsSupplier ? "SupplierPayment" : "ClientPayment",
            Date = ShopWriter.ReadMoment(payload.Date),
            Mode = payload.Mode,
            PartyId = party.Id,
            Name = party.Name,
            AmountMinor = signed,
            BalanceBeforeMinor = party.BalanceMinor,
            Remark = ShopWriter.Clean(payload.Remark, 1000),
            Number = shop.NextNumber("Payment"),
        };
        shop.AddMoney(money, shop.AccountFor(payload.Mode, payload.AccountId), ShopWriter.Clean(payload.PieceNumber));
        var owesNothing = party.IsSupplier ? party.BalanceMinor + signed <= 0 : party.BalanceMinor + signed >= 0;
        party.DueDate = owesNothing ? null : party.DueDate;
        shop.MoveBalance(party, signed, money.Kind);
        shop.Log("Payment", party.Name);
        return money.Id;
    }

    /// <summary>Cancels a later payment: the account gets its old balance back.</summary>
    internal static string CancelPayment(ShopWriter shop, RowPayload payload)
    {
        var money = shop.Get(ShopTables.Money, payload.Id);
        ShopRefusal.Unless(money.Kind is "ClientPayment" or "SupplierPayment" && money.DocumentId == null, ShopErrors.InvalidField);
        ShopRefusal.Unless(!money.Cancelled, ShopErrors.AlreadyDone);
        shop.CancelMoney(new[] { money });
        shop.MoveBalance(shop.Party(money.PartyId), -money.AmountMinor, "PaymentCancelled");
        shop.Log("PaymentCancelled", money.Name);
        return money.Id;
    }

    /// <summary>Puts money in the safe or takes some out. Only the cash that is there can be taken.</summary>
    internal static string MoveSafe(ShopWriter shop, MoveSafePayload payload)
    {
        var isIn = payload.AmountMinor > 0;
        Positive(isIn ? payload.AmountMinor : -Math.Max(payload.AmountMinor, -long.MaxValue));
        var cash = shop.Ledger.Number(shop.Unit, shop.ShopId, "SELECT SUM(amount_minor) FROM money_entry WHERE shop_id=@shop AND mode=0 AND cancelled=0");
        ShopRefusal.Unless(isIn || cash + payload.AmountMinor >= 0, ShopErrors.NotEnoughCash);
        var money = new MoneyRow { Kind = isIn ? "SafeIn" : "SafeOut", Date = shop.Now, Name = ShopWriter.Clean(payload.Remark, 1000), AmountMinor = payload.AmountMinor };
        shop.AddMoney(money, null, string.Empty);
        shop.Log("Safe", InDinars(payload.AmountMinor));
        return money.Id;
    }

    /// <summary>Adds an expense, or changes one: the money of the old version is cancelled and the new amount goes out.</summary>
    internal static string SaveExpense(ShopWriter shop, ExpenseRow expense)
    {
        expense.Date = ShopWriter.ReadMoment(expense.Date);
        expense.Type = ShopWriter.Clean(expense.Type);
        expense.Recipient = ShopWriter.Clean(expense.Recipient);
        expense.Remark = ShopWriter.Clean(expense.Remark, 1000);
        Positive(expense.AmountMinor);
        ShopRefusal.Unless(expense.Type.Length > 0 && PayModes.IsPaid(expense.Mode), ShopErrors.InvalidField);
        ArticleCommands.EnsureName(shop, ExpenseType, expense.Type);
        expense.Active = true;
        expense.UserName = shop.UserName;
        if (expense.Id == null)
        {
            expense.Number = shop.Ledger.Number(shop.Unit, shop.ShopId, "SELECT MAX(number) FROM expense WHERE shop_id=@shop") + 1;
            shop.Add(ShopTables.Expenses, expense);
        }
        else
        {
            var old = shop.Get(ShopTables.Expenses, expense.Id);
            ShopRefusal.Unless(old.Active, ShopErrors.NotFound);
            expense.Number = old.Number;
            shop.Save(ShopTables.Expenses, expense);
            shop.CancelMoney(shop.Where(ShopTables.Money, "expense_id=@p0", expense.Id));
        }

        shop.AddMoney(
            new MoneyRow { Kind = "Expense", Date = expense.Date, Mode = expense.Mode, Name = expense.Recipient, AmountMinor = -expense.AmountMinor, Remark = expense.Remark, ExpenseId = expense.Id },
            null,
            string.Empty);
        shop.Log("Expense", expense.Type);
        return expense.Id;
    }

    /// <summary>Removes an expense: the money comes back.</summary>
    internal static string RemoveExpense(ShopWriter shop, RowPayload payload)
    {
        var expense = shop.Get(ShopTables.Expenses, payload.Id);
        ShopRefusal.Unless(expense.Active, ShopErrors.NotFound);
        expense.Active = false;
        shop.Save(ShopTables.Expenses, expense);
        shop.CancelMoney(shop.Where(ShopTables.Money, "expense_id=@p0", expense.Id));
        shop.Log("ExpenseRemoved", expense.Type);
        return expense.Id;
    }

    /// <summary>Writes a deposit, a withdrawal or a move between two accounts in the bank book.</summary>
    internal static string MoveBank(ShopWriter shop, MoveBankPayload payload)
    {
        var isIn = payload.AmountMinor > 0;
        Positive(isIn ? payload.AmountMinor : -Math.Max(payload.AmountMinor, -long.MaxValue));
        ShopRefusal.Unless(PayModes.IsPaid(payload.Mode) && (payload.TargetId == null || (!isIn && payload.TargetId != payload.AccountId)), ShopErrors.InvalidField);
        ShopRefusal.Unless(shop.Get(ShopTables.Accounts, payload.AccountId).Active, ShopErrors.NotFound);
        if (!isIn && shop.IsOn("BankBlock"))
        {
            var balance = shop.Ledger.Number(shop.Unit, shop.ShopId, "SELECT SUM(amount_minor) FROM bank_line WHERE shop_id=@shop AND account_id=@value AND cancelled=0", payload.AccountId);
            ShopRefusal.Unless(balance + payload.AmountMinor >= 0, ShopErrors.NotEnoughInBank);
        }

        BankLineRow Line(string account, long amount) =>
            new() { Date = ShopWriter.ReadMoment(payload.Date), AccountId = account, Mode = payload.Mode, Name = ShopWriter.Clean(payload.Name), AmountMinor = amount };
        var line = Line(payload.AccountId, payload.AmountMinor);
        shop.AddBankLine(line);
        if (payload.TargetId != null)
        {
            ShopRefusal.Unless(shop.Get(ShopTables.Accounts, payload.TargetId).Active, ShopErrors.NotFound);
            shop.AddBankLine(Line(payload.TargetId, -payload.AmountMinor));
        }

        shop.Log("Bank", InDinars(payload.AmountMinor));
        return line.Id;
    }

    /// <summary>Cancels a line typed in the bank book. A line that comes from a payment is cancelled with that payment.</summary>
    internal static string CancelBankLine(ShopWriter shop, RowPayload payload)
    {
        var line = shop.Get(ShopTables.BankLines, payload.Id);
        ShopRefusal.Unless(!line.Cancelled, ShopErrors.AlreadyDone);
        ShopRefusal.Unless(line.MoneyId == null, ShopErrors.InUse);
        line.Cancelled = true;
        shop.Save(ShopTables.BankLines, line);
        shop.Log("BankCancelled", line.Number.ToString(CultureInfo.InvariantCulture));
        return line.Id;
    }

    /// <summary>Adds a bank account of the shop, or changes one.</summary>
    internal static string SaveAccount(ShopWriter shop, BankAccountRow account)
    {
        account.Bank = ShopWriter.Clean(account.Bank);
        account.Number = ShopWriter.Clean(account.Number, 64);
        account.Address = ShopWriter.Clean(account.Address, 400);
        account.Active = true;
        ShopRefusal.Unless(account.Bank.Length > 0 && account.Number.Length > 0, ShopErrors.InvalidField);
        ShopRefusal.Unless(shop.Where(ShopTables.Accounts, "bank=@p0 AND number=@p1 AND active=1", account.Bank, account.Number).TrueForAll(a => a.Id == account.Id), ShopErrors.Taken);
        if (account.Id == null)
        {
            shop.Add(ShopTables.Accounts, account);
        }
        else
        {
            ShopRefusal.Unless(shop.Get(ShopTables.Accounts, account.Id).Active, ShopErrors.NotFound);
            shop.Save(ShopTables.Accounts, account);
        }

        shop.Log("Account", account.Bank);
        return account.Id;
    }

    /// <summary>Removes a bank account without operations.</summary>
    internal static string RemoveAccount(ShopWriter shop, RowPayload payload)
    {
        var account = shop.Get(ShopTables.Accounts, payload.Id);
        ShopRefusal.Unless(account.Active, ShopErrors.NotFound);
        ShopRefusal.Unless(shop.Ledger.Number(shop.Unit, shop.ShopId, "SELECT EXISTS(SELECT 1 FROM bank_line WHERE shop_id=@shop AND account_id=@value AND cancelled=0)", account.Id) == 0, ShopErrors.InUse);
        account.Active = false;
        shop.Save(ShopTables.Accounts, account);
        shop.Log("AccountRemoved", account.Bank);
        return account.Id;
    }

    private static long Positive(long minor)
    {
        ShopRefusal.Unless(minor > 0, ShopErrors.InvalidField);
        return ShopWriter.Amount(minor);
    }

    private static string InDinars(long minor) => (minor / 100m).ToString("0.00", CultureInfo.InvariantCulture);
}
