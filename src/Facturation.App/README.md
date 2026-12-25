# Facturation.App - the screens

**Purpose:** the WPF application cashiers use. French interface.

**Depends on:** Contracts and Platform (never Core or Data). **Used by:** nobody (it is an executable).

## Layout
- `Views/` - XAML screens (`ShellWindow` picks the screen for the current view-model; text comes from `{res:Text Key}`), grouped by area (Pos, Invoices, Customers, Stock, Incidents, Cash, Reports, Settings, Setup).
- `ViewModels/` - one view-model per screen: holds screen state and turns clicks into commands. No business rules.
- `Services/Client` - `IServiceClient` / `PipeServiceClient`: sends Contracts messages over the pipe, keeps the connection state, re-sends an unanswered change with the SAME command id (ADR 0013). `ViewModels/SafeCommandSender` keeps that id until the outcome is known.
- `ViewModels/ProductsViewModel` + `Views/Stock/ProductsView` - products list, search, edit form, receive and correct stock (ADR 0014); `Platform/Formatting/InputParser` turns typed French numbers into whole numbers.
- `ViewModels/CustomersViewModel` + `Views/Customers/CustomersView` - customers list, search, form; a cashier can add but not change (ADR 0015).
- `ViewModels/SaleViewModel` + `Views/Pos/SaleView` - the till: product search or scan, basket, customer, payments, "Encaisser"; amounts come from the service (ADR 0017).
- `ViewModels/InvoicesViewModel` + `Views/Invoices/InvoicesView` - invoice history, search, detail (read only).
- `ViewModels/CashSessionViewModel` + `Views/Cash/CashSessionView` - open the drawer with a float (manager or owner).
- `ViewModels/PageState` - page and "newest answer wins" bookkeeping shared by the products and customers screens (ADR 0016).
- `Services/Phone` - the small Wi-Fi of this PC, the page a phone opens and the photos it sends (ADR 0023). The page is `Resources/Phone/photos.html`; `Views/Replica/Photos` holds its windows.
- `Services/Access` - what the person signed in may do; screens use it only to leave things out (`RecordListDefinition.Needs`, `FormField.Needs`), the service decides (ADR 0024). `Services/RightsDesk` reads and saves the rights of others.
- `Services/Printing`, `Services/Camera` - hardware.
- `Resources/` - `Strings/Strings.resx` holds ALL user-visible French text; read it with `Texts.Get("Key")`. Never write a literal string in XAML or code.
- `App.xaml.cs` starts the diagnostics (log, error reporter, background uploader) and catches screen-thread errors. Screens add steps with `App.Breadcrumbs.Add("screen", "Invoices")`.

## Rules
- A view (`.xaml`) contains layout only. A code-behind file may only wire up the view.
- A view-model never calls the database or Core; it calls `Services/Client`.
- If the service is unreachable show a clear "disconnected" state; never pretend a sale succeeded (blueprint 3, "Lost RPC response").

## Licence and updates (ADR 0026)
*Aide, Licence* and *Aide, Mises à jour* (owner). The bottom bar says when something must be done. `Access.SaleRefusal` keeps a new sale closed before a basket is filled; the service refuses it in any case.
