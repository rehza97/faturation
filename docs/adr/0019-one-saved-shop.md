# ADR 0019 - One saved shop behind every screen

- **Status:** accepted; the direction is the owner's (ADR 0018), the details under "Decision" are mine
- **Date:** 2026-12-25

## Context
The screens worked on a made-up shop held in memory. The service (ADR 0014 to 0017) could save articles, customers and sales, but with tax-inclusive prices and without suppliers, purchases, returns, bank, expenses or stamp duty.

## Decision
- **One model.** Migration 009 adds clients and suppliers, documents of every kind, invoices, money, bank, expenses, counts and the activity log. Prices become prices before tax. Customers known so far keep their identifier, and what they owed becomes their opening balance.
- **The service decides.** A screen sends what the person did. The service works out the amounts again with the same arithmetic (`TradeMath` in Contracts) and refuses the change if they differ. It gives the numbers, checks stock, credit, cash and roles, and does everything in one transaction.
- **Screens keep a copy.** `ShopBook` in the App is a copy of the saved shop. Every row has a change number that only grows, so after a change the App asks only for what is newer. Nothing changes on screen before it is saved.
- **Nothing is deleted.** A mistake is cancelled: the row stays, marked, and stock and account get an opposite entry. The number of a cancelled invoice is never used again. Triggers in the database refuse edits of the past.
- **Lost answers.** A change keeps its identifier until the outcome is known. An unknown one is settled before the next is sent.
- **Credit code.** It travels as the secret of the command, is stored as a hash and never comes back to a screen.

## Consequences
- The whole shop is read at sign-in. Measured on the development PC, 3 lines per sale: 20,000 sales in 2.7 s, 100,000 sales in 16 s and 181 MB of memory. One sale takes about 30 ms at that size. A shop with several years of sales needs a shorter first read (for example only recent documents).
- A cashier's screens receive costs and purchases too, until rights per screen are built.
- The first connected screens and their commands are no longer in the menu. Their code and their old invoices stay in the database until they are removed or converted.
