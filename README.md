# Joss Steel Fabrication Services

The ITSD81 desktop mini-system prepares material cost estimates for manual roll-up doors and uses those estimates to prepare and revise quotations. It runs on Windows x64 and stores records in a local SQLite file.

## Run the published application

Open `release/win-x64/JossSteel.exe`. Keep the entire published directory together. The self-contained build includes the .NET runtime and SQLite native library.

If you received a Windows release ZIP, extract the whole archive and open `JossSteel.exe` in the extracted folder. If you cloned the source, use the build and publish commands below.

By default the app stores data at `%LOCALAPPDATA%\JossSteel\joss-steel.sqlite`. To use another writable file, set `JOSSSTEEL_DB_PATH` for the launching process. An absolute path is recommended.

```powershell
$env:JOSSSTEEL_DB_PATH = 'C:\Work\JossSteel\joss-steel.sqlite'
& '.\release\win-x64\JossSteel.exe'
```

The app creates the parent directory when needed and applies EF Core migrations on startup. The initial migration seeds material names and units with unset prices. Operational records remain in the database across launches. Close the app before copying the database for backup. A startup database error is shown in the status area. Correct permissions or availability, then use **Reload database**. If you change the environment variable, restart the app from that environment.

## Use the two workflows

To try the workflows with fictional data, select **Open sample workspace** in the header. It opens a separate window with its own SQLite file at `%LOCALAPPDATA%\JossSteel\Sample\joss-steel-sample.sqlite`. The sample includes a priced catalog, two customers, three projects and estimates, two quotations, and two revisions on the bakery storefront quotation. Changes you make there persist in the sample workspace.

For a workflow review, start with **Bakery storefront** to compare the saved bill of materials with the linked quotation and its two discount revisions. Then open **Stockroom entrance**, which has a saved estimate ready for quotation. Try a zero door dimension or a discount larger than the current total to check the rejection feedback. Note any unclear steps or results in the project’s GitHub Issues.

1. In **Material catalog**, enter the unit prices for the steel curtain, guide rail, bottom bar, and manual hardware. Add a material or price the reference lock when a project needs an extra.
2. In **Projects**, add or select the customer and create the project. To reopen an existing job, select it and choose **Load project records**.
3. In **Estimates**, enter dimensions in metres, labor and expenses in pesos, and markup as a percentage. Add any requested extras, preview the costing, then save it. The saved estimate retains its item quantities and original unit prices.
4. In **Quotations**, select the saved estimate and review its total before saving a quotation. To revise it, enter a peso discount and reason, preview the result, and save. The updated amount and history entry commit together.

The final mini-system captures project requirements through dimensions and requested extras. Changing projects clears the estimate draft. Changing quotations clears the discount draft. Reloading the same project or quotation keeps its draft inputs. A changed quotation total or revision invalidates its previous discount preview.

## Build, test, and publish

Development requires the .NET 10 SDK and access to the NuGet packages referenced in the solution. Run from the repository root.

```powershell
dotnet restore JossSteel.slnx
dotnet build JossSteel.slnx --no-restore
dotnet test tests/JossSteel.Tests
dotnet run --project src/JossSteel.Desktop
dotnet publish src/JossSteel.Desktop -c Release -r win-x64 --self-contained true -o release/win-x64
```

The Domain project holds the seven entities. Application owns the workflow rules and persistence contracts. Infrastructure implements those contracts with EF Core and SQLite and owns the migrations. Desktop wires the dependencies and provides separate Avalonia Views and ViewModels for Projects, Material Catalog, Estimates, and Quotations. The main window coordinates the active project and refreshes its saved records.

The existing initial migration retains its original ID, so moving it to Infrastructure does not create a new migration for existing databases. After changing the model, use a matching `dotnet-ef` 10.x tool and generate a new migration from the repository root.

```powershell
dotnet ef migrations add MigrationName --project src/JossSteel.Infrastructure --output-dir Persistence/Migrations
```

See [the ERD](docs/ERD.md) for schema relationships and [the verification record](docs/VERIFICATION.md) for acceptance and release results. The app uses local storage and requires no external service.

## Rules pending company confirmation

The project manuscript describes calculations maintained in company spreadsheets and calls for validation against approved examples. The supplied material does not specify the formulas, price list, or verified example totals. The app labels its current rules **Provisional demo rules**. Confirm these details with Joss Steel before using the app to issue customer quotations.

| Confirm with Joss Steel | Current demonstration behavior |
| --- | --- |
| Standard parts, stock and cut lengths, allowances, and quantity formulas | Curtain area = height × width, guide length = 2 × height, bottom-bar length = width, and one manual hardware set. The estimate adds the requested extra materials separately. |
| Measurement units, valid limits, quantity precision, and order of rounding | Dimensions are in metres, from 0.1 to 100, with up to three decimal places. Curtain area rounds to three decimals. Material line totals round to centavos, midpoint away from zero. |
| Material SKUs, unit definitions, and current prices | Five reference materials start without prices. Personnel enter confirmed amounts. |
| Labor and expense treatment, markup basis and limits, and quote adjustments such as tax | Labor and other expenses are entered in PHP. Markup is 0–100% of material, labor, and expense subtotal and rounds to centavos. The initial quote equals the saved estimate total. |
| Discount type, permitted limits, approval, and rounding | Each revision subtracts a positive fixed peso amount from the current total, requires a reason, and may not produce a negative total. |

The provisional rules sit behind `ISteelRules`. Update the rule implementation, related input bounds and UI as needed, then verify with company-approved spreadsheet or manual examples. Bulk import, formatted quotation export, and other fabrication and business modules are outside this build.
