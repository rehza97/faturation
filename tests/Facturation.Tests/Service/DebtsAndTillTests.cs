using System;
using System.Linq;
using Facturation.Contracts.Shop;
using Facturation.Core;
using Facturation.Service.Shop;
using Facturation.Tests.Support;
using Xunit;

namespace Facturation.Tests.Service;

/// <summary>Collecting debts, returns with their credit notes, the safe, and the till of each person (ADR 0021).</summary>
public sealed class DebtsAndTillTests : IDisposable
{
    private const string Day = "2026-12-25";
    private readonly ShopHarness _shop = new();

    public void Dispose() => _shop.Dispose();

    // ---- Payments on chosen notes ----

    [Fact]
    public void A_payment_is_spread_over_chosen_notes_and_never_over_what_is_left()
    {
        var (article, client) = (_shop.AddArticle(), _shop.AddParty());
        var first = _shop.Do("RecordDocument", ShopHarness.Doc("Sale", client, article, 1_000));
        var second = _shop.Do("RecordDocument", ShopHarness.Doc("Sale", client, article, 2_000, paid: 600_000));

        _shop.Do("RecordPayment", Pay(client, 1_000_000, (first, 800_000), (second, 200_000)));
        Assert.Equal(2, _shop.Read().Shares.Count);
        Assert.Equal(-800_000, _shop.Party(client).BalanceMinor);

        Assert.Equal(ShopErrors.MoreThanLeft, _shop.Refuse("RecordPayment", Pay(client, 1, (first, 1))));
        Assert.Equal(ShopErrors.MoreThanLeft, _shop.Refuse("RecordPayment", Pay(client, 800_001, (second, 800_001))));
        Assert.Equal(ShopErrors.AmountsDiffer, _shop.Refuse("RecordPayment", Pay(client, 500_000, (second, 400_000))));
        _shop.Do("RecordPayment", Pay(client, 800_000, (second, 800_000)));
        Assert.Equal(0, _shop.Party(client).BalanceMinor);
        _shop.AssertBooksBalance();
    }

    [Fact]
    public void Only_notes_of_the_same_client_that_still_count_can_be_paid()
    {
        var article = _shop.AddArticle();
        var (client, other) = (_shop.AddParty(), _shop.AddParty("Client 2"));
        var note = _shop.Do("RecordDocument", ShopHarness.Doc("Sale", other, article, 1_000));
        Assert.Equal(ShopErrors.InvalidField, _shop.Refuse("RecordPayment", Pay(client, 100, (note, 100))));
        Assert.Equal(ShopErrors.InvalidField, _shop.Refuse("RecordPayment", Pay(other, 200, (note, 100), (note, 100))));
        _shop.Do("CancelDocument", new RowPayload { Id = note });
        Assert.Equal(ShopErrors.AlreadyDone, _shop.Refuse("RecordPayment", Pay(other, 100, (note, 100))));
    }

    [Fact]
    public void Goods_brought_back_on_the_account_leave_less_to_pay_on_the_note()
    {
        var (article, client) = (_shop.AddArticle(), _shop.AddParty());
        var note = _shop.Document(_shop.Do("RecordDocument", ShopHarness.Doc("Sale", client, article, 3_000)));
        _shop.Do("RecordDocument", ShopHarness.Doc("CustomerReturn", client, article, 1_000, source: note.Number));
        Assert.Equal(ShopErrors.MoreThanLeft, _shop.Refuse("RecordPayment", Pay(client, 1_600_001, (note.Id, 1_600_001))));
        _shop.Do("RecordPayment", Pay(client, 1_600_000, (note.Id, 1_600_000)));
        Assert.Equal(0, _shop.Party(client).BalanceMinor);
    }

    [Fact]
    public void A_cancelled_payment_frees_its_notes_and_a_corrected_one_keeps_its_number()
    {
        var (article, client) = (_shop.AddArticle(), _shop.AddParty());
        var note = _shop.Do("RecordDocument", ShopHarness.Doc("Sale", client, article, 1_000));
        var wrong = _shop.Do("RecordPayment", Pay(client, 800_000, (note, 800_000)));

        var better = Pay(client, 700_000, (note, 700_000));
        better.ReplacesId = wrong;
        var right = _shop.Do("RecordPayment", better);
        var money = _shop.Read().Money;
        Assert.True(money.Single(m => m.Id == wrong).Cancelled);
        Assert.Equal(money.Single(m => m.Id == wrong).Number, money.Single(m => m.Id == right).Number);
        Assert.Equal(-100_000, _shop.Party(client).BalanceMinor);
        Assert.Equal(ShopErrors.AlreadyDone, _shop.Refuse("RecordPayment", better));

        _shop.Do("CancelPayment", new RowPayload { Id = right });
        _shop.Do("RecordPayment", Pay(client, 800_000, (note, 800_000)));
        Assert.Equal(0, _shop.Party(client).BalanceMinor);
        _shop.AssertBooksBalance();
    }

    [Fact]
    public void A_correction_cannot_move_a_payment_to_somebody_else_nor_be_made_by_a_cashier()
    {
        var (client, other) = (_shop.AddParty(), _shop.AddParty("Client 2"));
        var payment = _shop.Do("RecordPayment", Pay(client, 1_000));
        var moved = Pay(other, 1_000);
        moved.ReplacesId = payment;
        Assert.Equal(ShopErrors.InvalidField, _shop.Refuse("RecordPayment", moved));
        var changed = Pay(client, 500);
        changed.ReplacesId = payment;
        Assert.Equal("permission_denied", _shop.Refuse("RecordPayment", changed, role: Role.Cashier));
    }

    [Fact]
    public void A_cheque_keeps_the_bank_of_the_client_and_its_number()
    {
        var client = _shop.AddParty();
        var account = _shop.Do("SaveAccount", new BankAccountRow { Bank = "B", Number = "1" });
        var payment = Pay(client, 1_000);
        (payment.Mode, payment.AccountId, payment.PartyBank, payment.PieceNumber) = (1, account, "BNA", "CH 77");
        var saved = _shop.Do("RecordPayment", payment);
        var money = _shop.Read().Money.Single(m => m.Id == saved);
        Assert.Equal(("BNA", "CH 77"), (money.PartyBank, money.PieceNumber));
    }

    // ---- Returns and credit notes ----

    [Fact]
    public void A_return_with_a_credit_note_gives_the_tax_back_under_its_own_number()
    {
        var (article, client) = (_shop.AddArticle(), _shop.AddParty());
        var note = Invoiced(client, article, 2_000);
        var id = _shop.Do("RecordDocument", CreditNote(client, article, note.Number));

        var all = _shop.Read();
        var credit = all.Invoices.Single(i => i.Kind == "CreditNote");
        Assert.Equal((note.InvoiceNumber, 800_000L, 152_000L, 952_000L, 0L), (credit.SourceNumber, credit.NetMinor, credit.VatMinor, credit.TotalMinor, credit.StampMinor));
        Assert.StartsWith("AV", credit.Number);
        Assert.Equal(credit.Number, all.Documents.Single(d => d.Id == id).InvoiceNumber);
        Assert.Equal(all.Invoices.Single(i => i.Kind == "Invoice").BuyerName, credit.BuyerName);
        Assert.Equal(-952_000, _shop.Party(client).BalanceMinor);
        _shop.AssertBooksBalance();
    }

    [Fact]
    public void A_credit_note_needs_an_invoice_and_its_full_tax()
    {
        var (article, client) = (_shop.AddArticle(), _shop.AddParty());
        var plain = _shop.Document(_shop.Do("RecordDocument", ShopHarness.Doc("Sale", client, article, 1_000)));
        var withoutTax = CreditNote(client, article, plain.Number);
        withoutTax.Document.VatMinor = 0;
        Assert.Contains(_shop.Refuse("RecordDocument", withoutTax), new[] { ShopErrors.CreditNeedsInvoice, ShopErrors.AmountsDiffer });
        Assert.Equal(ShopErrors.AmountsDiffer, _shop.Refuse("RecordDocument", CreditNote(client, article, plain.Number)));
        Assert.Equal(ShopErrors.CreditNeedsInvoice, _shop.Refuse("RecordDocument", CreditNote(client, article, null)));

        withoutTax.Document.SourceNumber = Invoiced(client, article, 1_000).Number;
        Assert.Equal(ShopErrors.AmountsDiffer, _shop.Refuse("RecordDocument", withoutTax));
    }

    [Fact]
    public void A_cancelled_credit_note_keeps_its_number_for_ever()
    {
        var (article, client) = (_shop.AddArticle(), _shop.AddParty());
        var note = Invoiced(client, article, 2_000);
        var before = (_shop.Article(article).StockScaled, _shop.Party(client).BalanceMinor);
        var back = _shop.Do("RecordDocument", CreditNote(client, article, note.Number));
        _shop.Do("CancelDocument", new RowPayload { Id = back });
        Assert.Equal(before, (_shop.Article(article).StockScaled, _shop.Party(client).BalanceMinor));
        Assert.Equal(ShopErrors.AlreadyDone, _shop.Refuse("CancelDocument", new RowPayload { Id = back }));

        _shop.Do("RecordDocument", CreditNote(client, article, note.Number));
        var credits = _shop.Read().Invoices.Where(i => i.Kind == "CreditNote").ToList();
        Assert.Equal(2, credits.Select(c => c.Number).Distinct().Count());
        Assert.Single(credits, c => c.Cancelled);
        _shop.AssertBooksBalance();
    }

    [Fact]
    public void Cancelling_a_refunded_return_puts_the_money_back_and_frees_the_sale()
    {
        var (article, client) = (_shop.AddArticle(), _shop.AddParty());
        var note = _shop.Document(_shop.Do("RecordDocument", ShopHarness.Doc("Sale", client, article, 1_000, paid: 800_000)));
        var payload = ShopHarness.Doc("CustomerReturn", client, article, 1_000, source: note.Number);
        payload.Document.Refunded = true;
        var back = _shop.Do("RecordDocument", payload);
        Assert.Equal(0, Cash());
        _shop.Do("CancelDocument", new RowPayload { Id = back });
        Assert.Equal((800_000L, 0L), (Cash(), _shop.Party(client).BalanceMinor));
        _shop.Do("CancelDocument", new RowPayload { Id = note.Id });
        Assert.Equal((0L, 10_000L), (Cash(), _shop.Article(article).StockScaled));
        _shop.AssertBooksBalance();
    }

    [Fact]
    public void A_return_gives_back_its_part_of_the_discount()
    {
        var (article, client) = (_shop.AddArticle(), _shop.AddParty());
        var sale = ShopHarness.Doc("Sale", client, article, 4_000);
        sale.Document.DiscountMinor = 400_000;
        var note = _shop.Document(_shop.Do("RecordDocument", sale));
        var back = ShopHarness.Doc("CustomerReturn", client, article, 1_000, source: note.Number);
        Assert.Equal(ShopErrors.AmountsDiffer, _shop.Refuse("RecordDocument", back));
        back.Document.DiscountMinor = 100_000;
        _shop.Do("RecordDocument", back);
        Assert.Equal(-2_800_000 + 700_000, _shop.Party(client).BalanceMinor);
    }

    // ---- The safe ----

    [Fact]
    public void Money_moves_between_the_safe_and_the_bank_and_back()
    {
        var account = _shop.Do("SaveAccount", new BankAccountRow { Bank = "B", Number = "1" });
        _shop.Do("MoveSafe", new MoveSafePayload { AmountMinor = 5_000, Remark = "Fond" });
        var toBank = _shop.Do("MoveSafe", new MoveSafePayload { AmountMinor = -3_000, AccountId = account, Date = Day + "T09:00:00.000" });
        Assert.Equal((2_000L, 3_000L), (Cash(), Bank()));
        Assert.Equal(ShopErrors.NotEnoughCash, _shop.Refuse("MoveSafe", new MoveSafePayload { AmountMinor = -2_001, AccountId = account }));

        _shop.Do("CancelSafe", new RowPayload { Id = toBank });
        Assert.Equal((5_000L, 0L), (Cash(), Bank()));
        Assert.Equal(ShopErrors.AlreadyDone, _shop.Refuse("CancelSafe", new RowPayload { Id = toBank }));
        _shop.Set("BankBlock", "1");
        Assert.Equal(ShopErrors.NotEnoughInBank, _shop.Refuse("MoveSafe", new MoveSafePayload { AmountMinor = 1, AccountId = account }));
        _shop.AssertBooksBalance();
    }

    // ---- The till ----

    [Fact]
    public void A_person_has_one_opening_float_a_day()
    {
        var me = Owner();
        var id = _shop.Do("SaveFloat", Float(me, 5_000));
        Assert.Equal(ShopErrors.Taken, _shop.Refuse("SaveFloat", Float(me, 6_000)));
        var changed = Float(me, 7_000);
        changed.Id = id;
        _shop.Do("SaveFloat", changed);
        Assert.Equal(7_000, _shop.Read().Floats.Single().AmountMinor);
        _shop.Do("RemoveFloat", new RowPayload { Id = id });
        _shop.Do("SaveFloat", Float(me, 6_000));
        Assert.Equal(ShopErrors.NotFound, _shop.Refuse("SaveFloat", Float("nobody", 1)));
        Assert.Equal(ShopErrors.InvalidField, _shop.Refuse("SaveFloat", Float(me, 0)));
    }

    [Fact]
    public void Closing_the_till_writes_the_missing_money_and_opening_again_takes_it_back()
    {
        var (article, me) = (_shop.AddArticle(), Owner());
        var opening = _shop.Do("SaveFloat", Float(me, 5_000));
        _shop.Do("RecordDocument", ShopHarness.Doc("Sale", null, article, 1_000, paid: 800_000));

        Assert.Equal(ShopErrors.AmountsDiffer, _shop.Refuse("CloseTill", Closing(me, 5_000, 799_999, 805_000)));
        var closing = _shop.Do("CloseTill", Closing(me, 5_000, 800_000, 804_000));
        Assert.Equal(-1_000, _shop.Read().Money.Single(m => m.Kind == "TillGap").AmountMinor);
        Assert.Equal(799_000, Cash());

        Assert.Equal(ShopErrors.TillClosed, _shop.Refuse("CloseTill", Closing(me, 5_000, 800_000, 805_000)));
        Assert.Equal(ShopErrors.TillClosed, _shop.Refuse("RemoveFloat", new RowPayload { Id = opening }));

        _shop.Do("CancelClosing", new RowPayload { Id = closing });
        Assert.Equal(800_000, Cash());
        _shop.Do("CloseTill", Closing(me, 5_000, 800_000, 805_000));
        Assert.Equal(800_000, Cash());
        _shop.AssertBooksBalance();
    }

    [Fact]
    public void A_cashier_closes_only_the_own_till()
    {
        var me = Owner();
        Assert.Equal("permission_denied", _shop.Refuse("CloseTill", Closing(me, 0, 0, 0), role: Role.Cashier));
        Assert.Equal("permission_denied", _shop.Refuse("SaveFloat", Float("userCashier", 100), role: Role.Cashier));
        var closing = _shop.Do("CloseTill", Closing("userCashier", 0, 0, 0), role: Role.Cashier);
        Assert.Equal("permission_denied", _shop.Refuse("CancelClosing", new RowPayload { Id = closing }, role: Role.Cashier));
        Assert.Equal("userCashier", _shop.Read().Closings.Single().ClosedBy);
    }

    [Theory]
    [InlineData("UPDATE payment_share SET amount_minor=1")]
    [InlineData("DELETE FROM payment_share")]
    [InlineData("UPDATE till_closing SET counted_minor=1")]
    [InlineData("DELETE FROM till_closing")]
    [InlineData("DELETE FROM till_float")]
    [InlineData("UPDATE sale_invoice SET kind='Invoice', source_number=NULL WHERE kind='CreditNote'")]
    [InlineData("UPDATE trade_document SET invoice_number='X' WHERE kind='CustomerReturn'")]
    public void The_database_itself_refuses_to_rewrite_what_was_settled(string sql)
    {
        var (article, client, me) = (_shop.AddArticle(), _shop.AddParty(), Owner());
        var note = Invoiced(client, article, 2_000);
        _shop.Do("RecordPayment", Pay(client, 100, (note.Id, 100)));
        _shop.Do("RecordDocument", CreditNote(client, article, note.Number));
        _shop.Do("SaveFloat", Float(me, 100));
        var cash = _shop.Read().Money.Where(m => m.Mode == 0 && !m.Cancelled).Sum(m => m.AmountMinor);
        _shop.Do("CloseTill", Closing(me, 100, cash, cash + 100));
        var refusal = Assert.ThrowsAny<Exception>(() => _shop.Security.Scalar(sql));
        Assert.Matches("append-only|frozen", refusal.Message);
    }

    // ---- Short ways ----

    private static RecordPaymentPayload Pay(string party, long amount, params (string Document, long Amount)[] shares) => new()
    {
        PartyId = party, AmountMinor = amount, Date = Day + "T12:00:00.000",
        Shares = shares.Select(s => new PaymentShareRow { DocumentId = s.Document, AmountMinor = s.Amount }).ToList(),
    };

    private static TillFloatRow Float(string user, long amount) => new() { Date = Day, UserName = user, AmountMinor = amount };

    private static TillClosingRow Closing(string user, long opening, long cash, long counted) => new() { Date = Day, UserName = user, FloatMinor = opening, CashMinor = cash, CountedMinor = counted };

    /// <summary>One article of 8 000,00 brought back from an invoiced note, with its VAT of 19 %.</summary>
    private static RecordDocumentPayload CreditNote(string client, string article, string source)
    {
        var back = ShopHarness.Doc("CustomerReturn", client, article, 1_000, source: source);
        back.WantsInvoice = true;
        back.Document.VatMinor = 152_000;
        return back;
    }

    private DocumentRow Invoiced(string client, string article, long quantity)
    {
        var sale = ShopHarness.Doc("Sale", client, article, quantity);
        sale.WantsInvoice = true;
        sale.Document.Mode = 6;
        sale.Document.VatMinor = quantity * 152;
        return _shop.Document(_shop.Do("RecordDocument", sale));
    }

    private string Owner() => _shop.Security.Scalar("SELECT username FROM app_user WHERE role='Owner'").ToString();

    private long Cash() => _shop.Read().Money.Where(m => m.Mode == 0 && !m.Cancelled).Sum(m => m.AmountMinor);

    private long Bank() => _shop.Read().BankLines.Where(b => !b.Cancelled).Sum(b => b.AmountMinor);
}
