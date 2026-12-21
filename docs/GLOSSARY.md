# Glossary

French business words appear in the UI; English names appear in code. Same thing, two languages.

| UI (French) | Code | Meaning |
|---|---|---|
| Facture | `Document` (kind Invoice) | A sale document. Final once issued. |
| Ticket / reçu | `Document` (kind Receipt) | A point-of-sale sale. Same rules as an invoice. |
| Avoir | `CreditNote` | A document that reduces an earlier sale. The only way to correct an issued document. |
| Caisse | `CashRegister` | A cash drawer. |
| Session de caisse | `CashSession` | One open-to-close period of a drawer. |
| Fond de caisse | opening float | Cash placed in the drawer at opening. Not revenue. |
| Encaissement | `Payment` | Money received for a sale or a debt. |
| Règlement / affectation | `PaymentAllocation` | Applying a payment to a specific invoice. |
| Solde client | `CustomerAccountEntry` (sum) | What the customer owes (positive) or is owed (negative). |
| Créance / dette | outstanding | Unpaid amount on an invoice. |
| Stock / mouvement de stock | `StockMovement` | A signed quantity change. On-hand stock is the sum of movements. |
| Quarantaine | `StockCondition.Quarantine` | Returned or suspect goods, not sellable until a manager decides. |
| Inventaire | `Stocktake` | Counting real stock and posting the difference. |
| Incident | `StockIncident` | A return, damage or loss, with photo proof. |
| TVA | tax / VAT | Sales tax; rate stored as a scaled integer. |
| DA / DZD | `Money` | Algerian dinar. Stored in centimes (1 DA = 100). |

## Number conventions
- **Money** is a whole number of centimes (`long`). `1 000,50 DA` is `100050`.
- **Quantities and tax rates** are scaled integers ("scaled" = multiplied by a fixed factor so no decimals are stored).
  The factor is decided in phase P0; do not invent one in code.
- **Dates**: store UTC plus the shop's local business date separately (blueprint 7.11).

## Terms used by the architecture
- **Command**: a request to change something. Has a unique **command ID**; sending it twice has the effect of once.
- **Host / main PC**: the one PC that runs the Service and owns the database.
- **Seat**: one licensed PC. A licence with three seats allows three activated PCs.
- **Outbox**: the queue of events waiting to be uploaded to the cloud.
- **Entitlement**: the signed statement from the cloud saying a PC is licensed until a date.
