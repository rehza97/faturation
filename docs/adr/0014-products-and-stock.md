# ADR 0014 - Products and stock

- **Status:** proposed by me on 2026-12-23; the owner chose the stock policy and the scope below
- **Date:** 2026-12-23

## Context
Customers and invoices (next steps) both need products and stock: an invoice line points at a product, and issuing it will move stock. This step adds the catalogue (products and services), delivery receipts, stock corrections with a history that cannot be edited, and the screen to use them. It reuses the command pipeline (ADR 0011) and the pipe and screens pattern (ADR 0013).

## Decision
- **Owner choices (2026-12-23):** stock MAY go below zero and the list shows a red "Stock négatif" warning; scope = products + receive stock + correct stock. Counting the whole shop (stocktake) and a per-product history screen are in the backlog.
- **Scales:** money in centimes; quantity times 1000 (2,5 kg is 2500); tax rate times 100 (19 % is 1900). The screen turns what is typed into whole numbers (`InputParser`, digit by digit, no floating point); the service only ever sees whole numbers. The scales are still open for the owner and the accountant (BACKLOG 6a, 6b).
- **Tax per product:** each product keeps its own rate (0 to 100 %, 19 % proposed on the form). No rate is hard-coded anywhere.
- **Who:** every signed-in role can list products and see stock. Only Manager and Owner can save a product, receive stock, or correct stock; a cashier's try is refused and written to the audit trail.
- **Services** (`stock_tracked = 0`) have no stock; stock commands on them are refused. Once a product has stock movements, "counted or service" can no longer change (`tracking_locked`).
- **Never deleted:** a product is switched off (`active = 0`); old records keep pointing at it. A switched-off product takes no stock.
- **Unique codes:** SKU and barcode are unique per shop when present, letter case ignored (database index plus a clear refusal).
- **Stock = ledger plus balance:** `stock_movement` is append-only (database triggers refuse update and delete); `stock_balance` is updated in the same transaction. A test proves balance = sum of movements after 150 random movements. Kinds today: Receipt (positive) and Adjustment (signed, never zero, reason required). Sales, returns and stocktake will reuse the table.
- **Negative stock policy** lives in one place, `StockSettings.AllowNegativeStock` (true). When it is false a correction below zero is refused (`stock_would_go_negative`); that path is tested but there is no screen to change the setting yet.
- **Limits, never wrap-around:** price at most 1 000 000 000,00 DA; one movement at most 1 000 000 units; balance at most 1 000 000 000 units (`quantity_overflow`). Arithmetic is checked.
- **Reading over the pipe:** one new operation `ListProducts` (any signed-in role) returns products with stock on hand. Changes use the existing `Command` operation. This only adds an operation, so the RPC version stays 1.
- **Replays:** the same command id twice changes stock once; the same id with other content is refused (tested).
- **What the audit trail keeps:** command name, actor and outcome only. Product names and correction reasons are not copied into audit lines or logs (tested, and checked in a real run).

## Consequences
- The list loads every product at once. Fine for a few thousand; paging comes later.
- With negative stock allowed, the shop can sell goods not yet entered, so the stock figure is only as good as the receipts.
- The default stock location is created on first use; several locations are not offered yet.

## Found while testing
- `Math.Abs(long.MinValue)` throws, so quantity checks use range comparisons.
- The real run showed the list, the negative-stock warning, search by barcode and name, the cashier read-only view, and the same stock after killing and restarting the service.
