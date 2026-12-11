# Joss Steel Fabrication Services

Windows desktop mini-system for manual roll-up-door material costing and quotation preparation/revision. It uses C#/.NET 10, Avalonia 12.1.2/XAML, MVVM, dependency injection, EF Core 10, and local SQLite.

## Scope and workflows

1. **Prepare costing information:** select/add a customer and project, enter opening/panel measurements, generate and adjust the material takeoff, and review material costs, labor, expenses, markup, and discount. Save draft preserves editable inputs for later completion.
2. **Issue and revise a quotation:** review/finalize costing, retrieve the quotation, revise measurements/materials or apply a discount with a reason, and retain previous versions. Successful revisions set remarks to **Revised**.

Finalizing saves a priced estimate snapshot and linked quotation. An unfinished draft stores raw inputs; it does not freeze catalog prices or represent an approved final estimate. Reopening for editing uses current catalog prices for a newly reviewed version; already saved costing snapshots retain their original prices.

**Advanced capability: Option A - Transactional Business Processing.** Quotation amount/state and revision history commit together. A failed required write rolls back the operation. PDF export is supporting functionality, not a replacement advanced-capability claim.

The submitted reconciliation sheet originally deferred PDF export and described discount-focused revisions. PDF preview/export, panel costing, and broader quotation editing were subsequently requested by the group. Briefly explain these differences in the final submission. The teacher's later instruction permits continued work without resubmitting the sheet or waiting for individual approval; it does not remove the published requirements. Do not claim undocumented approval.

Excluded: inventory/stock tracking, procurement/supplier management, payroll, accounting, production management, customer portal, other fabrication products, and bulk Excel import. Stock-length calculations are costing, not inventory management.

## Run and configuration

Extract the entire submitted Windows x64 published folder and open **JossSteel.exe** outside Visual Studio. Keep its DLLs, native dependencies, and other published files together. A self-contained release does not require a separately installed .NET runtime.

Default database: %LOCALAPPDATA%\JossSteel\joss-steel.sqlite. Settings shows its location, readiness, and Reload control. Set an override before launching to use a separate demonstration workspace:

~~~powershell
$env:JOSSSTEEL_DB_PATH = 'C:\JossSteel-Demo\demo.sqlite'
& '.\release\win-x64\JossSteel.exe'
~~~

The app creates the database directory and applies outstanding EF Core migrations. Normal startup retains operational records. Migration 20261211002000_ConfirmedWorkshopPrices updates specified catalog rates once; it does not rewrite saved estimate-line prices. Later manual price edits remain after restart.

For a database failure, correct the path/permissions and use **Settings > Database > Reload**. Restart after changing the environment variable. Close the app before making a consistent database backup.

Settings provides light/dark mode and a separate fictional sample workspace at %LOCALAPPDATA%\JossSteel\Sample\joss-steel-sample.sqlite. Appearance preferences are at %LOCALAPPDATA%\JossSteel\settings.json. Sample records support practice; demonstrate record creation through the actual workflows.

## Using the system

- **Projects:** select/add the customer, then add/select a project. Customer name and phone are required; email and project company are optional. Enter the installation address for the PDF.
- **Materials:** search/filter by category/code, update prices, or add a specification. The code arrow lists all codes even when text is entered. Additional lock is removed from new selection; its legacy record remains for historical references.
- **New Quotation:** enter dimensions, plate size, and 1-5 panels. Use panel tabs for measurements/materials, then Costs and Review. Adjustable BOM edits/removals use confirmation dialogs.
- **Quotations:** select customer/project, search/filter records, open details, edit the current record or open a previous version as a copy, and review/save changes. Names use project-based draft/quotation identifiers and versions.
- **Dashboard:** search by customer, project, or quotation/control number; filter remarks; open records and update remarks. Remarks are Awaiting feedback, Approved, For revision, and Revised.
- **Customer PDF:** preview before saving. The one-page company table has one SET, panel measurements/prices, combined amount, phone/email, address/company, seven-day validity, and payment terms. Internal markup is not displayed.

## Calculation rules

| Item | Current behavior |
| --- | --- |
| Measurements | Metres, 0.1-100 per dimension, up to three decimal places; physical guide/cut limits also apply. |
| Curtain slats | Count = ceiling(height x 1000 / 62). Each cut is panel width minus 0.03 m; price is per linear metre. |
| Cover slats | 13-inch plate: 8; 14-inch plate: 9. Cover cuts use full panel width. |
| Panel widths | Two panels: changing one width adjusts the other. Three to five: widths stay independently editable and must sum to project width before finalizing. Equal split is explicit. Heights remain independent. |
| Guides/supports | Next sufficient 8/10/12/14 ft guide based on maximum project/panel height. Two outer side supports; N panels require N-1 center guides, center plates, and footbolts. |
| Bottom bar | Per foot; each panel quantity rounds to one decimal place. |
| Barrel assembly | Per panel: 1 pipe cut and 2 square-bar cuts, defaulting to panel width. Matching 6 m bar/pipe cuts are pooled for purchase quantities, considering individual cut fit. |
| Springs/wheels | Matrix dimensions round up to the next 0.2 m entry. Manual specification/count overrides are allowed even with a match. One spring uses 3 wheels; two use 4. Blank/out-of-range cells require manual selection. |
| Markup | Defaults to 10%, editable from 0-100%; applies only to materials. Labor/expenses are added afterward. |
| Discount | Peso adjustment with reason; cannot make the final total negative. A discount-only revision must reduce the current amount. |
| Money | Integer centavos; line amounts and markup round to centavos, midpoint away from zero. |
| PDF panel prices | Saved panel costs plus allocated common costs; pooled stock follows cut lengths. Final markup, labor/expenses, and discount follow the resulting cost shares. Panel prices sum exactly to the selected quotation total. |

### Price sources

Measurements, spring matrix, and these rates were supplied by the group from workshop discussions. They are not a live supplier feed or independent certification of every company rule.

| Material | Price (PHP) |
| --- | ---: |
| Slats, 0.4 mm Silver / Blue or Beige, per metre | 32 / 33 |
| Slats, 0.5 mm Silver / Blue or Beige, per metre | 42 / 43 |
| Footbolt, per piece | 45 |
| Side guide / center guide, 8 ft, per piece | 244 / 488 |
| All 16 ft spring variants, per piece | 408 |
| Square bar, 6 m piece / GI pipe, 6 m piece | 140 / 660 |
| Fabricated roller wheel, per piece | 42 |
| Side and center plates, 13 or 14 inches, per piece | 284 |

Other rates may still be seeded example values. Verify specifications and unconfirmed prices before a real customer quotation. Staff can update catalog prices; saved costing history retains captured amounts.

## Build, test, and publish

Development requires the .NET 10 SDK, Windows for release verification, and the referenced NuGet packages. Run from the repository root:

~~~powershell
dotnet restore JossSteel.slnx
dotnet build JossSteel.slnx --configuration Release --no-restore
dotnet test JossSteel.slnx --configuration Release --no-restore --verbosity minimal
dotnet run --project src/JossSteel.Desktop
dotnet publish src/JossSteel.Desktop --configuration Release --runtime win-x64 --self-contained true --output release/win-x64
~~~

Publishing output is excluded from Git. Submit the complete published folder, not just the EXE. The latest verified Release test run on 11 December 2026 passed **63/63 cases** with disposable SQLite databases. A build/test run is not a published-release launch check; see the [verification record](docs/VERIFICATION.md).

## Architecture and data

- Domain: entities and stored values.
- Application: costing, panel/stock calculations, price allocation, validation, and persistence contracts.
- Infrastructure: EF Core/SQLite, migrations, transactional writes, and fictional sample setup.
- Desktop: Avalonia views, ViewModels, dependency injection, settings, and PDF/preview rendering.

SQLite is the only required provider. No PostgreSQL server, external API, email service, or cloud service is required. Company/customer information is externally obtained and entered by staff; it is not external-service integration. See the [current ERD](docs/ERD.md).

## Verification and limitations

The [verification record](docs/VERIFICATION.md) maps eight acceptance scenarios to evidence and lists the separate manual release check.

- Published Windows x64 testing on 11 December 2026 passed the two-panel costing/quotation workflows, PDF preview/export, and close/reopen persistence. A minor post-discount validation-display issue was observed; see the verification record. Unavailable-database UI recovery and broader visual cases remain pending.
- Guide heights above 14 ft need an installer-confirmed arrangement.
- Standard barrel calculations currently combine 6 m lengths for panel widths above 6 m; joining feasibility is unconfirmed. Do not present this as a verified fabrication arrangement.
- Over 16 short cuts per material use feasible best-fit packing; globally minimum waste is not guaranteed.
- Labor/general expenses are project totals; per-panel shares are allocations, not independently measured labor charges.
- One-page PDF fitting still needs manual readability checks for unusually long fields and five panels.
- Local desktop operation is supported; shared multi-user deployment is not validated.

## Final submission and recorded demonstration

Submit source, the submitted reconciliation sheet and brief scope-change explanation, updated ERD, xUnit project and verification record, self-contained Windows x64 release, README, and video/access link.

The recording should introduce the scope, demonstrate both workflows and their connection, show Option A success/failure evidence, reject an invalid operation, close/reopen and retrieve records, and establish use of the submitted published EXE outside Visual Studio. Both members should contribute verbally. Use fictional customer data. No new slides, mockups, cinematic editing, or separate demonstration report are required. The handout's original 8-10 minute live-demo planning baseline is not a verified duration in the later pasted video notice.
