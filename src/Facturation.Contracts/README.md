# Facturation.Contracts - messages between App and Service

**Purpose:** the plain request and response types the screens and the service exchange. Think of it as the vocabulary of the pipe.

**Depends on:** nothing. **Used by:** App, Service.

## Rules
- Types here are **data only**: properties, no methods that decide anything.
- Every request that changes data carries a `CommandId` (GUID) so retrying is safe.
- Results carry either the data or an error code - never an exception across the pipe.
- Adding or changing a message is an interface change: bump the RPC version and note it in the release.

Today: the pipe conversation in `Rpc/` (hello, first-run, sign-in, commands, users, recovery code). Products and stock (`CatalogBodies.cs`: `ProductSummary`, `SaveCatalogItemPayload`, `StockEntryPayload`) were added in ADR 0014. Customers (`CustomerBodies.cs`) were added in ADR 0015. Lists are read one page at a time with `ListQuery` (ADR 0016). Invoices, payments and the drawer (`BillingBodies.cs`: `IssueInvoicePayload`, `InvoiceSummary`, `InvoiceDetail`, `InvoicePreview`, `CashSessionInfo`) were added in ADR 0017. Business messages are added with each feature.
