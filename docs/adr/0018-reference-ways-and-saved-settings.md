# ADR 0018 - Prices before tax, saved settings, suppliers and purchases in version 1

- **Status:** accepted by the owner on 2026-12-25 (points under "Owner choices"); the details under "Decision" are mine
- **Date:** 2026-12-25

## Context
The new screens showed prices before tax with VAT and stamp duty on top, while the service (ADR 0017) holds prices that include tax and has no stamp duty. The settings screen kept its values in memory and lacked most of what the reference program offers. It was open whether suppliers and purchases belong to version 1.

## Owner choices
- Use the ways and methods of the reference program: price before tax (HT) + VAT + stamp duty, and the seller chooses what the note shows.
- Include every setting the reference program has.
- Suppliers and purchases are in version 1: profit and stock value depend on purchase prices.

## Decision
- **Prices.** A sale price is before tax. VAT follows each article's rate. A discount on the whole basket is shared over the lines in proportion before VAT. This replaces "prices include tax" in ADR 0017. The service still works the old way until sales are connected; the two must not be mixed.
- **Stamp duty.** Only on an invoice paid in cash: one rate chosen by the size of the amount, rounded to the nearest dinar, with a minimum and an optional maximum. The rates, steps and limits are settings. They are starting values, NOT confirmed by an accountant.
- **One list of settings.** `SettingsCatalog` (Contracts) names every setting with its kind, first value and limits. The service and the screen check values against the same list, so an unknown name or a bad value is refused in both places.
- **Storage.** Table `shop_setting` (migration 008), one row per setting that was changed. A setting never saved has its first value. Values that a later version adds need no migration.
- **Who.** Everyone signed in can read the settings; only the Owner saves them. One bad value refuses the whole change. The shop name is the one of the `shop` row, so new invoices print the new name and old ones keep theirs.
- **Honest screen.** Settings that change nothing yet stand under the title "Enregistré, mais sans effet pour le moment".
- **Numbers.** "Last number used" is a floor: numbering continues after it and never goes back.
- **Not copied:** printing an unregistered paper as an invoice, and giving a cancelled invoice's number again.

## Consequences
- The service needs new price, stamp, supplier and purchase logic before the new screens can save sales.
- The maximum for an invoice paid in cash is a plain refusal; the law behind it must be checked with the accountant.
- The logo is stored as text in the same table, at most 400,000 characters.
