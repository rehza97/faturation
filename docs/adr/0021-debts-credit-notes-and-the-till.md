# ADR 0021 - Payments on chosen notes, credit notes, and closing the till

- **Status:** accepted; the direction is the owner's (ADR 0018: the ways of the reference program), the details under "Decision" are mine
- **Date:** 2026-12-25

## Context
A client often pays for certain notes and not for "the account". Goods that come back may be on an invoice, and an invoice can never be edited. At the end of the day somebody counts the drawer. The reference program has payments on notes, a credit note on returns and an opening float per person and day; it has no closing.

## Decision
- **A later payment can be shared over notes.** `payment_share` (migration 011) keeps the part of each note. The parts add up to the payment, belong to the same client or supplier, and are never more than what is left on the note. What is left = total, less what was paid at once, less the shares of payments that still count, less goods brought back on the account.
- **A corrected payment replaces the old one.** The old one stays in the database, cancelled. The new one keeps its voucher number and is dated by the person. Only a manager may do it.
- **What was charged is what goes back.** A return from an old note takes its part of that note's discount, carries VAT only when the note had VAT, and comes back at the cost of the day of the sale. Stamp duty is not given back.
- **A credit note exists only for goods on an invoice.** It is stored beside the invoices with the same frozen buyer details, names the invoice it corrects, always has its full VAT, and has its own yearly numbers (`AV_001/26`), starting after the setting `LastCredit`. A cancelled credit note keeps its number.
- **A client return can be cancelled.** The goods leave the stock again (refused when they are no longer there), and the money or the balance is put back.
- **Safe and bank.** Money put in or taken from the safe has a date, and can come from or go to a bank account in the same step.
- **Opening float:** one per person and day.
- **Closing (my addition).** Expected = float + cash taken - cash given by that person that day. The person types what was counted. The difference is written as its own kind of money, so the cash in the books equals the cash found. The figures of a closing cannot be edited; a manager can open the till again, which takes the difference back. A cashier closes only the own till.

## Consequences
- A payment "on the account" lowers the balance but not what is left on any note, so the notes can show more to pay than the client owes. The balance is what counts.
- Closing does not block later sales of the same day: the shop must be able to go on. The list of closings shows in red the cash that moved after the count.
- The float is written down only to compare with the count. It is not added to the cash of the shop, because that money was already in it.
- The value of the stock on a past day uses the purchase prices of today.
- The legal form of the credit note, and whether stamp duty must be given back, are to be confirmed with the accountant.
