# ADR 0016 - Lists are read one page at a time, and searched inside the service

- **Status:** proposed by me on 2026-12-23, after a load test; the owner asked for both fixes
- **Date:** 2026-12-23

## Context
I filled a real encrypted database with 1 000, 100 000 and 500 000 products, the same number of customers and stock movements, and measured what the screens do (opt-in test `tests/Facturation.Tests/Load/LoadTest.cs`, set `FACTURATION_LOAD=1000,100000,500000`; it only writes to a temporary folder). It found two real defects in what I had just built:
1. The product list was one pipe message. It was 2.2 MB at 10 000 products, and one message may not exceed 1 MB (ADR 0013), so the screen would have shown an error from about 4 800 products. Customers would have done the same.
2. Barcode, SKU and customer-code lookups read the whole table: the unique index starts with `shop_id` and the question did not mention it. 1.3 ms at 10 000 products became 87 ms at 100 000.

## Decision
- **Pages:** `ListProducts` and `ListCustomers` take a `ListQuery` (search words, offset, limit). The service answers with at most 200 rows (default 100), the total number of matches and the offset. A page is about 22 KB, the largest possible about 85 KB. A negative offset or limit, or search words longer than 100 characters, is `bad_request`. One row can be fetched by `Id` (used to refresh the selected row after a change, because a saved product may not be on the current page).
- **Search happens in the database:** words are looked for in name, SKU and barcode (customers: name, code, phone), ignoring capitals AND accents ("cafe" finds "Café"). A small function `fold` (lower case, no accents; `Core/Text/TextFolding.cs`) is registered on every connection. The words are bound as parameters, never joined into SQL (a test sends an injection attempt).
- **Lookups:** `FindBySku`, `FindByBarcode` and `FindByCode` take the shop id and (for the two product codes) `IS NOT NULL`, so the unique indexes of migrations 004 and 005 are used. A test reads `EXPLAIN QUERY PLAN` and fails if any of the three goes back to a table scan. Migration 006 adds name-order indexes.
- **Screens:** "Précédent / Suivant" and "1 à 100 sur 4 321"; typing waits 250 ms before asking; only the newest answer is used (`PageState`); the product being edited stays selected while the person searches or turns pages (the list control reports "nothing selected" on every page change and that is ignored on purpose; "Nouveau" is the only way to clear it).
- The RPC version stays 1 (new optional body, additional answer fields).

## Measured after the fix (development PC, encrypted database)
| | 1 000 | 100 000 | 500 000 |
|---|---|---|---|
| database file | 0 MB | 143 MB | 720 MB |
| first page of 100 products | 3 ms | 180 ms | 785 ms |
| last page | 1 ms | 235 ms | 1.2 s |
| text search matching one product | 17 ms | 1.3 s | 4.8 s |
| search matching every product | 2 ms | 354 ms | 1.5 s |
| first page of 100 customers | 1 ms | 162 ms | 770 ms |
| customer search by phone part | 15 ms | 453 ms | 2.2 s |
| barcode or SKU lookup (till scan) | 0.02 ms | 0.11 ms | 0.13 ms |
| receive stock (full safe-save) | 32 ms | 2 ms | 2 ms |
| create a customer (automatic code) | - | - | 553 ms |
| database quick integrity check | - | 1.9 s | 9.5 s |
| time to add the rows | 0.1 s | 50 s | 301 s |

## Consequences / what is still slow
- Reading and saving stay fast at any size; the till scan is 0.13 ms. A text search over 100 000 products takes about 1 s and over 500 000 about 5 s, because the database computes `fold` for every row and scans twice (count and page). A real shop has far fewer products; the follow-ups are in the invoicing step (ADR 0017): plain `count(*)` when no search words are given, one scan instead of two, and customer codes from a counter instead of reading every code.
- Names are ordered by plain letter code, so "Cafetière" comes before "Café noir" (accent-aware ordering would need a custom index).
- The total shown ("sur 4 321") costs a count on every page; later it could be capped ("100+").
- The load test measured the database, the page size and the screen model only. It did not measure the WPF list drawing 100 rows, a slow disk, or two PCs.
