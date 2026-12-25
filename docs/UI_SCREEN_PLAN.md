# Screen plan - the full interface, built or greyed out

The owner decided on 2026-12-24 that the whole interface is shown before Beta 0.1: the layout and the workflow follow the reference study (`my_projects\sahel-study`), every planned screen is visible, and a feature that is not built yet is shown **greyed out with the tip "Bientôt disponible"**. Only the layout and workflow are followed. I use my own icons, colours and French wording, and I do not copy the reference product's artwork, texts or print layouts.

Status: **sample** = the screen works, on a made-up shop held in memory, nothing is saved; **built** = works end to end, **grey** = visible but disabled, **todo** = not drawn yet.

## 1. Shell
| Part | Status |
|---|---|
| Home page: dark board, coloured menu blocks on the left, greeting, date and time | built |
| Menu bar Fichier / Outils / Aide; "Fermer" on an open screen | built |
| Fichier: change user, quit | built |
| Outils: calculator, users and passwords | built |
| Outils: rights per screen, activity log, Excel import and export, settings | sample |
| Outils: "Données enregistrées", the screens that really save | built |
| Outils: backup, restore | grey |
| Aide: documentation, about | built |
| Aide: remote help | grey |
| Light/dark theme switch, language switch (French/Arabic) | todo |

## 2. Home menu
| Block | Entry | Status |
|---|---|---|
| Ventes | Vente (till) | sample |
| | Historique des ventes | sample |
| | Retours clients | sample |
| Achats | Nouvel achat | sample |
| | Historique des achats, Retours fournisseurs | sample |
| Stocks | Stock global, Mouvements, Inventaire | sample |
| Fiches | Articles | sample |
| | Tarifs, Fournisseurs | sample |
| | Clients | sample |
| | Règlements et dettes | sample |
| | Caisse | sample |
| | Dépenses, Commandes, Devis, Banque | sample |
| | Utilisateurs (owner) | built |
| Sortie | Se déconnecter | built |

## 3. Next: connect the screens to the real service
Order: articles, then sale and payment, then sales history, clients and till, because the service already has their logic. Returns, suppliers, purchases, expenses, bank, orders and quotes need their logic written first. The full list is in `docs/BACKLOG.md`.

## 4. Screen anatomy from the reference study (my words; layout only)
Seen on 2026-12-24 in the study screenshots (sheets 1-34 of 53 viewed; the last 19 are settings retests that repeat the settings tabs).

**Common pattern.** Every list screen is a window over the home page: a large title, a small period label next to it ("du jour", "du mois", "période totale"), a row of icon buttons with captions (Ajouter, Supprimer, Modifier, Imprimer, Excel, Fermer), a few radio groups ("classer par", "filtrer"), the table, and a footer with totals. A table row is highlighted in yellow. Forms (article, client, supplier) are separate windows with a language switch (French/Arabic) and a Fermer button.

| Screen | What it holds |
|---|---|
| Sign-in | on the home board: user list, password, "Entrer" |
| Home | coloured menu left, logo top left, shop name top right, date and time bottom right |
| Nouvelle vente | client box with a credit-situation dot, article list (reference, family, quantity, price), basket (number, reference, name, family, delivered, unit price, quantity, total), big red total, four parallel baskets, favourites / price check / remove / add buttons, discount and margin boxes, BL and invoice numbers, sale date |
| Payment window | client, total, document choice (delivery note / ticket / invoice), price display (HT / HT with VAT / TTC), payment mode, "give change" choice, amount paid, change |
| Credit steps | confirm credit amount, then due-date choice (1 week, 1 month, 2, 3, custom) |
| Historique des ventes | tabs delivery notes / invoices; filters (invoiced, cancelled, paid, regime, category, driver); buttons modify, cancel, BL to invoice, group, articles sold, Excel, print; colour legend; totals |
| Retours clients | choose free return or from an old note; same layout as the sale; settlement window (refund or reduce credit, HT or TTC, credit note) |
| Nouvel achat | small header window (supplier, date, receipt number, supplier invoice number), then a purchase grid with margin %, sale price, purchase price, quantity, totals; closing window to pay the supplier; due-date window |
| Historique des achats, Retours fournisseurs | same list pattern; return dialog with quantity, price, mode (reduce debt / refund) |
| Stocks: global, mouvements, inventaire | list with in / out / on hand / alert / value; movements by date with entries and exits side by side; count screen with change-quantity box, journal and reset |
| Articles (dictionary) | list with sort and filter, picture preview; article form with name, technical note, family, references, price pack, VAT, barcode, picture, type (article, service, production, kit), favourite, unit |
| Liste des prix | purchase price, last cost, sale price, margin, VAT, quantity; red flag when sale price is at or below cost; modify and details buttons |
| Fournisseurs, Clients | list plus a form (identity, tax identifiers, bank, credit password and ceiling, opening balance, category) |
| Règlements et dettes | tabs receivables / debts / barter; payment window; detailed statement with running balance |
| Caisse | day list of operations, safe box with + and -, receipts and expenses totals, balance; tabs profit and by client |
| Dépenses | list by month, add form (date, type, recipient, amount, mode) |
| Commandes, Devis | list plus a "new" screen with article list, quantity and threshold / price |
| Banque | list of operations by month, add form (date, bank, account, type, mode, amount) |
| Paramètres | seven tabs: business, classification, devices, money, invoicing, stock, preferences |
| Droits d'accès, utilisateurs, journal d'activité | users list; rights as one tick per screen per user; log of who did what and when |
| Price display | black full-screen window with the article name and a big yellow price |
| Favourites | touch screen with picture tiles by family, ticket on the right, number pad |

## 5. Not viewed or not seen on screen
Screens 149-223 of the study (settings retests) were not looked at one by one; Arabic mode, light theme, favourites ticket printing and the report designer are known only from the study text.

## 6. Build log
- 2026-12-24: sign-in redone as a small box top right on the dark board (title top left). Typed user name, not a user list: a list would show every account name to anyone at the till, which I chose not to do. Checked in the real program (locked-account screen and sign-in after restart), 680 unit tests pass.
- 2026-12-24: layout-only copies built as independent windows that lock the main one: sale screen (basket line, Importer menu, Calculatrice opens the Windows calculator, Arrivage, Jumeaux, thin-bar price display), client picker, sales history (two tabs), customer-return question (free / old note, "not found" notice, sample note 001/26 opens the return screen) and the payment window of "Caisse" (change = amount given minus total, client credit line for a named client). No saving, no real data. Return question and payment window were run in the real program; the return screen opened from a note number was not re-checked after the last test run timed out.
- 2026-12-25: the sale, payment and return windows were compared again with the reference and now follow its steps with made-up articles held in memory: several basket lines, four baskets, line editor, questions before adding, removing and cancelling, drawer password on an empty basket, client balance taken off the total, no credit for the walk-in client, credit question and due date, refund window. New: Nouvel achat (header box, purchase screen, article choice, entry strip, supplier payment, due date), opened from the home menu and from Arrivage. Checked in the real program case by case; nothing is saved.
- 2026-12-25: every remaining screen drawn from the study: purchase and sales histories, supplier returns, stock (global, movements, count), articles, prices, suppliers, clients, payments and debts, till and profit, expenses, bank, orders, quotes, favourites, settings, rights, activity log, Excel import and export, documentation. All share one made-up shop, so a sale moves the stock, the till and the client's account. Printable documents with preview and PDF. Checked: 737 unit tests, 92 steps in the real program, pictures read, one PDF opened. Not checked: paper, touch screen, Excel itself, and no new side-by-side comparison with the reference program: these screens follow the study.
- 2026-12-25: the reference program was explored live, screen by screen, and written up in a private manual kept outside this repository. No screen was changed here; the missing features are listed in `docs/BACKLOG.md`, section B.
- 2026-12-25: settings rebuilt with every option of the reference on seven tabs and saved by the service; payment window with seven modes and bank fields; amounts, numbers, documents and sale steps follow the settings (ADR 0018). Checked in the real program: a refused value, a save kept after a restart, a cheque sale. The shop data itself is still made up.
