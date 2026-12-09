# BPNV Convenience Store

Avalonia desktop application for sales, inventory, cashier operations, reporting, and accounts receivable at **BPNV Convenience Store**. The desktop client uses the ASP.NET Core BPNV API with MariaDB as the authoritative operational database.

## Current Features

The Inventory > Import Excel workflow accepts the supported legacy workbook or the BPNV standard template. It provides section mappings and bulk defaults, performs local and backend validation, and imports suppliers, products, packages, and opening balances only after confirmation.

Inventory > Batch Receive captures Eyoyo keyboard exports as tab-separated text, preserves exact barcode values, validates suppliers, unit conversions, and prices with the API, and atomically receives a confirmed batch into Bodega. Delivery time defaults to the exact server commit time or can be entered in Philippine store time.

Inventory > Delivery History provides server-paged receipt/invoice search, supplier and Philippine delivery-date filters, and expandable immutable receipt-line snapshots. Delivery and recorded timestamps are always displayed in Philippine store time.

Product Catalog supports periodic physical stock counts for active Consumables and Supplies. Inventory users enter the quantity remaining in Display or Bodega; the system records the variance as an attributed stock adjustment and refreshes the catalog balance.

The system deliberately keeps two inventory locations:

- **Display**: sellable stock available at the counter. The internal model still calls this `ShelfStock` for persisted-data compatibility.
- **Bodega**: reserve stock.
- **Total stock** is always calculated as `Display + Bodega`; users never enter it manually.

## Business Rules

- Every inventory item requires a supplier.
- Receiving stock increases Bodega.
- Moving stock to Display deducts Bodega and increases Display by the same quantity, so Total does not change.
- POS sales deduct Display only.
- AR issues deduct Display and are recorded in movement history.
- Spoilage/BO can be recorded against either Display or Bodega.
- Supply usage can be recorded against either location.
- Corrections can increase or decrease either location, subject to available-stock validation.
- Reorder and out-of-stock statuses are calculated from Total stock and the configured reorder level.
- Products at or below Reorder Level use `Target Stock - Total Stock` as the suggested order quantity.
- Stock cannot become negative.

## Inventory Types

The Products page separates inventory into three tabs:

- **Merchandise**: sellable by default and visible in POS.
- **Consumables**: internal by default, but an operator may mark individual products sellable.
- **Supplies**: operational supplies and always excluded from POS.

Products may also be marked perishable. Perishable receipts require an expiry/discard time and are tracked by backend inventory lots. POS continues to submit only product units and counts; the backend selects eligible unexpired lots and remains authoritative for conflicts.

Excel terminology is generalized into stock movements rather than duplicated as daily worksheet columns.

## Inventory Navigation

Inventory has sidebar children:

- Products
- Add Product
- Receive Stock
- Batch Receive
- Delivery History
- Import Excel
- Suppliers
- Stock Movements

When the sidebar is collapsed, child icons are hidden. Selecting the Inventory icon opens a compact flyout with its destinations. The selected Inventory subsection is restored when the sidebar expands.

Batch Receive follows `Capture -> local parse -> backend validate -> preview -> confirm -> commit`. Scanner rows must contain supplier library, barcode, and positive whole-number quantity separated by true tabs; the raw capture remains available when validation or receipt fails.

## Accounts Receivable

The Accounts Receivable area includes:

- **Customer Accounts**: automatically generated account numbers, editable customer details, active/inactive status, and any number of associated vehicles or equipment units.
- **Add Account Charge**: one charge may combine catalog products, tracked fuel, and manual lines. Product prices, available Display stock, and current fuel prices are server-authoritative.
- **Statements of Account**: admins use the running balances list to open a customer ledger and export an SOA as PDF or Excel for any date range, with a Last month shortcut. Other authorized roles can preview and export a PDF statement for a selected customer and date range.
- **Enter Payment**: records customer payments and allocates them to the oldest outstanding sources first.

Selecting a customer opens a details dialog containing the customer record and all historical vehicle records. Inactive vehicles remain visible for audit history but cannot be selected for new charges.

Catalog-product charge lines deduct Display stock atomically. Fuel and manual lines create debt without changing inventory. Unpaid voids restore catalog stock and perishable-lot allocations.

Account charges receive a generated year-based reference such as `CCHG-2026-00001`. An external invoice, delivery receipt, or fuel-slip reference is optional; when omitted, the generated charge number is used.

## Fuel Pricing And Numeric Precision

- Fuel prices are maintained as append-only price history and entered/displayed with three decimal places.
- Fuel and manual charge quantities support three decimal places.
- Fuel and manual charge unit prices support three decimal places.
- Product prices, payments, balances, and monetary totals use two decimal places.
- Inventory, receiving, reorder, and catalog-product quantities are whole numbers.

## Product Entry

Product catalog, registration, stock receiving, and New Sale use the authenticated MariaDB-backed API. The dedicated **Add Product** inventory page accepts:

- Supplier
- Item type
- Product name
- Critical reorder level and fixed order quantity
- Warning reorder level and fixed order quantity
- Purchase price per piece
- Selling price
- Employee price
- Piece barcode
- Optional package barcodes, piece conversions, and package prices

New products start with zero stock. Use **Receive Stock** to scan a piece or package barcode and receive the converted piece quantity into Bodega. Package prices are suggested from the piece price and remain editable.

The product catalog can generate or replace unit barcodes and export printable Code 128 PDF labels. Barcode replacement requires confirmation. Labels include the product, unit, SKU, human-readable barcode, and selling price.

SKU, category, and unit are required. Merchandise requires a piece barcode; Consumables and Supplies may leave it blank. Barcode values are stored as text so leading zeroes are preserved.

Single receiving captures lot code, Philippine received/prepared and optional production timestamps, plus required expiry/discard date and time for perishable products. Batch receiving accepts optional fourth and fifth tab-separated columns for lot code and Philippine expiry (for example, `2026-10-01` or `2026-10-01 6:30 PM`). Existing 24-hour scanner exports are still accepted; different lot/expiry combinations remain distinct backend records.

## Persistence

The application uses a versioned local JSON store:

```text
%LOCALAPPDATA%\BNPV.Stockroom\store.json
```

The technical folder retains `BNPV` for compatibility even though the visible store branding is `BPNV Convenience Store`.

Before each save, the previous document is copied to:

```text
%LOCALAPPDATA%\BNPV.Stockroom\store.json.bak
```

The API database is authoritative for product registration, stock receipts, sales, customer accounts, account charges, payments, statements, fuel pricing, and cashier operations. The JSON file remains temporarily in use by legacy screens while they are migrated to API endpoints. Do not treat its data as synchronized with MariaDB.

## Prototype Data

An empty first-run store receives prototype data based on examples from the workbook:

- Suppliers such as SHOPPERS, DOUBLE DRAGON, MEGABUCKS, and LUBRICANTS
- Merchandise examples such as Boy Bawang, Wilkins, and lubricant products
- Consumables such as cups, lids, and coffee filters
- Supplies such as tissue and hotdog boxes
- Five sample sales with matching Display deductions and stock-movement records

Prototype seeding never replaces an existing saved inventory. Known older prototype supply records are migrated into the newer Consumable/Supply split.

## Login

Login uses the BPNV backend JWT endpoints. Start MariaDB and `BPNV.Api` before signing in. The API address defaults to `https://localhost:7282/`; set `BPNV_API_BASE_URL` to the server PC address on another LAN client, for example:

```powershell
$env:BPNV_API_BASE_URL = "https://192.168.1.50:7282/"
```

The bootstrap administrator is created from backend configuration when the users table is empty. Production defaults require changing that bootstrap password; local Development can disable the requirement. Access and refresh tokens are kept in memory and cleared on logout.

Navigation follows backend roles: Cashier can access Overview/New Sale, Inventory can access Overview/Inventory/Reports, and Admin can access all current sections. The dashboard opens maximized after login.

## Reports

The Reports page is separated into three tabs:

- **Sales Summary**: sales today, gross sales, transaction count, units sold, top products, and recent sales.
- **Inventory Summary**: Display, Bodega, Total units, selling value, inventory type counts, and current product balances.
- **Order Summary**: supplier-grouped products at or below reorder level with suggested order quantities.

Reports can be exported to PDF and Excel. Inventory reports include:

- Supplier
- Inventory type
- Display, Bodega, and Total balances
- Reorder level and status
- Prices
- Stock movement history

Default export names use `BPNV-store-report`.

## Theme And UI

- Theme source: `Assets/index.css`
- `ThemeConverter` maps CSS tokens into Avalonia resources.
- Text selection, focus outlines, and Fluent control accents use CSS `--primary` and `--ring`.
- Preserve the existing MVVM pattern and keep code-behind limited to view behavior such as sidebar animation and hover flyouts.

## Architecture

- .NET 10
- Avalonia 12.1
- CommunityToolkit.Mvvm
- ASP.NET Core Web API
- MariaDB with MySqlConnector
- ClosedXML for Excel report export
- QuestPDF for PDF export
- Views are built with code-only Avalonia controls; the project does not use AXAML view files.
- `StoreApiClient` is the authenticated frontend boundary for authoritative API operations.
- Backend repositories execute inventory and financial mutations transactionally.
- `StoreState` and `StorePersistenceService` remain for legacy local workflows during migration.

Important files:

- `Services/StoreApiClient.cs`: authenticated API requests
- `Services/StoreApiContracts.cs`: frontend API contracts and display models
- `ViewModels/SalesViewModel.cs`: POS workflow
- `ViewModels/CustomerAccountsViewModel.cs`: customer and vehicle management
- `ViewModels/CustomerAccountChargesViewModel.cs`: mixed account-charge workflow
- `Services/ReportExportService.cs`: PDF and Excel report exports
- `Views/DashboardWindow.cs`: sidebar and main navigation
- `Assets/index.css`: theme tokens

## Run And Validate

Start MariaDB and apply backend migrations in numerical order through `033_account_charge_catalog_lines.sql`.

From the workspace, start the backend in the first terminal:

```powershell
cd .\BPNV_Backend
dotnet run --project .\BPNV.Api\BPNV.Api.csproj --launch-profile https
```

Start the frontend with hot reload in a second terminal:

```powershell
cd .\BPNV_Frontend
dotnet watch --project .\AvaloniaApp.csproj
```

Release build:

```powershell
dotnet build .\AvaloniaApp.csproj --configuration Release
```

Tests use MSTest 4 with Microsoft.Testing.Platform. Build and run them with:

```powershell
dotnet build .\AvaloniaApp.Tests\AvaloniaApp.Tests.csproj --configuration Release
dotnet run --project .\AvaloniaApp.Tests\AvaloniaApp.Tests.csproj --configuration Release --no-build
```

Using the legacy `dotnet test <project>` form may fail under the installed .NET 10 SDK because this test project uses Microsoft.Testing.Platform.

## Current Validation

At the time this README was created:

- Frontend Release build: 0 warnings, 0 errors
- Frontend tests: 191 passed
- Backend Release build: 0 warnings, 0 errors
- Backend tests: 177 passed; 26 MariaDB-dependent tests skipped when the integration database was unavailable
