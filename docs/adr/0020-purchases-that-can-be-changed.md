# ADR 0020 - Purchases that can be changed, supplier returns that can be cancelled

- **Status:** accepted; the direction is the owner's (ADR 0018: the ways of the reference program), the details under "Decision" are mine
- **Date:** 2026-12-25

## Context
A purchase is typed from a supplier's paper, so mistakes are found later: a wrong quantity, a wrong price, an invoice number that comes after the goods. The reference program reopens the purchase and lets the person change it. ADR 0019 says that nothing of the past is edited. A sale stays that way, because its paper was given to a client.

## Decision
- **A purchase can be changed, and the old version is kept.** Before each change the service writes a copy of the whole purchase to `purchase_version`, which can never be edited or deleted (migration 010). A trigger refuses a change of a purchase when that copy is missing.
- **Stock, debt and money change by the difference.** Rows of money are replaced only when the amount, mode, account, piece number, date or supplier changed.
- **The average cost is worked out again.** `purchase_cost` keeps, for each article of each purchase, the stock and cost before and the costs after. A change or a cancellation is carried through the later purchases of the article. A cost typed by hand on the article sheet after the purchase is left as it is.
- **Returns limit what can change.** Once goods went back, the number and the supplier are fixed, and a quantity cannot go below what was returned.
- **Only a changed sale price reaches the article.** Correcting a quantity on an old purchase does not bring an old sale price back.
- **A supplier return can be cancelled.** The goods come back to stock, and the debt or the refund is put back.
- **Stamp duty** is accepted on a purchase only with a supplier invoice paid in cash, and only at the exact amount of the rule or 0. The person ticks it, because the supplier's paper decides.
- **Prices before tax are what is saved.** The entry strip accepts a price with VAT and a discount in percent, and shows the price before tax it gives.

## Consequences
- The profit of sales already made keeps the cost of the day of the sale; it is not worked out again.
- Old versions are stored but no screen shows them yet.
- The reports under "Articles entrés" follow the names seen in the reference program. What each one counts is my own reading of the name.
