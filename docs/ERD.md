# Joss Steel SQLite entity relationship diagram

Updated 11 December 2026 from the current entities, SteelDb mappings, and migrations. Seven business tables are implemented. INTEGER money fields contain centavos; decimal measurements, quantities, and percentages use SQLite TEXT through EF Core.

## Physical tables and enforced relationships

~~~mermaid
erDiagram
    CUSTOMERS ||--o{ PROJECTS : owns
    PROJECTS ||--o{ ESTIMATES : contains
    ESTIMATES ||--o{ ESTIMATE_LINES : captures
    MATERIALS ||--o{ ESTIMATE_LINES : identifies
    ESTIMATES ||--o{ QUOTATIONS : supplies_current_costing
    QUOTATIONS ||--o{ QUOTATION_REVISIONS : retains

    CUSTOMERS {
        INTEGER Id PK
        TEXT Name
        TEXT PhoneNumber
        TEXT Email
    }
    PROJECTS {
        INTEGER Id PK
        INTEGER CustomerId FK
        TEXT Name
        TEXT Address
        TEXT Company
        INTEGER NextDraftNumber
        INTEGER NextQuotationNumber
    }
    MATERIALS {
        INTEGER Id PK
        TEXT Code UK
        TEXT CategoryCode "nullable"
        TEXT Name
        TEXT Unit
        INTEGER UnitPriceCents "nullable"
        INTEGER IsPlaceholderPrice
        INTEGER IsSixMetreStock
    }
    ESTIMATES {
        INTEGER Id PK
        INTEGER ProjectId FK
        TEXT RecordName
        INTEGER RecordNumber
        INTEGER IsDraft
        INTEGER IsDraftHistory
        TEXT DraftJson "nullable"
        INTEGER Version
        INTEGER PanelCount
        TEXT PanelsJson
        TEXT HeightMetres
        TEXT WidthMetres
        INTEGER SlatCount "nullable"
        INTEGER CoverSlatCount "nullable"
        INTEGER SidePlateInches "nullable"
        TEXT SideGuideLengthFeet "nullable"
        INTEGER SpringCount "nullable"
        TEXT ExcludedMaterialCodesJson
        TEXT SlatThicknessMillimetres "nullable"
        INTEGER SlatsColored "nullable"
        TEXT SlatColor "nullable"
        INTEGER LaborCents
        INTEGER ExpensesCents
        TEXT MarkupPercent
        INTEGER MarkupCents
        INTEGER TotalCents
        TEXT RuleSet
        TEXT CreatedUtc
    }
    ESTIMATE_LINES {
        INTEGER Id PK
        INTEGER EstimateId FK
        INTEGER MaterialId FK
        INTEGER PanelNumber
        TEXT Name
        TEXT Unit
        INTEGER IsExtra
        INTEGER IsStockPurchase
        TEXT Quantity
        INTEGER UnitPriceCents
        INTEGER TotalCents
    }
    QUOTATIONS {
        INTEGER Id PK
        INTEGER EstimateId FK
        TEXT RecordName
        INTEGER RecordNumber
        TEXT Remarks
        INTEGER OriginalCents
        INTEGER CurrentCents
        INTEGER RevisionNumber
        TEXT CreatedUtc
    }
    QUOTATION_REVISIONS {
        INTEGER Id PK
        INTEGER QuotationId FK
        INTEGER Number
        INTEGER PreviousCents
        INTEGER NewCents
        TEXT CreatedUtc
        TEXT Reason
        TEXT Kind
        INTEGER PreviousEstimateId "nullable reference ID; not FK"
        INTEGER NewEstimateId "nullable reference ID; not FK"
    }
~~~

Each project requires one customer; each estimate requires one project. Each finalized material line requires an estimate and a catalog material. Each quotation requires one current source estimate, and each revision requires one quotation. There is no unique quotation-per-estimate constraint, so the diagram shows zero-to-many quotations for an estimate.

PreviousEstimateId and NewEstimateId record costing-version references for edited quotations. They are nullable integer fields and are **not configured database foreign keys**. No enforced relationship arrows are claimed for them.

## Panels and saved versions

There is no separate Panels table. PanelsJson stores an array of calculation inputs: panel measurements, material overrides/exclusions, spring selection, and extra-material cut requirements. Opening width equals combined panel widths; opening height is the maximum panel height.

EstimateLines.PanelNumber identifies panel-specific priced lines: 1-5 refer to panels; 0 identifies common materials and pooled stock purchases. IsStockPurchase distinguishes bought 6 m pieces from raw per-panel cutting requirements.

DraftJson stores unfinished editable inputs and quotation-edit context. Drafts may lack valid dimensions, prices, and calculated lines. They must not be described as finalized price snapshots. Saving another version preserves the preceding draft as history using IsDraftHistory.

Finalization stores a priced estimate and linked quotation atomically. Editing an existing quotation creates a new estimate snapshot, changes its current EstimateId, and records previous/new estimate IDs in a revision. Earlier estimates remain available for history. Discount-only revisions retain the costing source.

Project counters allocate display record numbers. Names use the project with a draft/quotation identifier and version information; they are not primary keys or separately enforced unique indexes.

## Integrity guarantees and validation

| Rule | Enforcement |
| --- | --- |
| Customer-project-estimate-material-quotation relationships | SQLite foreign keys enabled in the connection string. |
| Referenced customer, project, material, and costing records | Restrict deletion where configured in SteelDb. |
| Material identity | Unique Material.Code index. |
| Revision ordering | Unique composite index on QuotationId and Number. |
| Stale operations | Estimate.Version and Quotation.RevisionNumber concurrency tokens, plus expected-version checks. Remarks writes also check expected previous remarks. |
| Quotation amounts | Database constraint requires nonnegative OriginalCents and CurrentCents. An edited quotation can cost more than its original version. |
| Revision amounts | NewCents must be nonnegative. Discount revisions must reduce PreviousCents; Edit revisions may increase or decrease the total. |
| Atomic processing | EF Core transactions coordinate costing/quotation finalization and quotation amount/history writes. Failed required writes roll back. |
| Required customer phone, valid dimensions/prices, panel width sums, and costing rules | Application and field validation; these are not all separate database CHECK constraints. |

Historical estimate lines capture material name, unit, quantity, unit price, and line amount. Later catalog changes do not alter these snapshots. Customer/project contact information for PDF generation comes from linked current records; it is not an immutable per-quotation contact snapshot.

IsPlaceholderPrice remains internal even though sample-price badges are removed from the UI. IsSixMetreStock is material metadata; current bar/pipe classification also recognizes appropriate per-piece materials automatically. Calculated stock requirements do not track warehouse inventory.

## Initialization and scope continuity

Migrations are in src/JossSteel.Infrastructure/Persistence/Migrations. The original migration ID remains intact. EF's __EFMigrationsHistory is infrastructure metadata, not an eighth business entity.

The latest data migration, 20261211002000_ConfirmedWorkshopPrices, updates selected catalog rates once without changing these relationships or saved line amounts. Additional lock remains as a legacy row for historical references but is not offered for new material selection.

Relative to the midterm model, Estimate and EstimateLine explicitly separate costing from quotation issuance, while QuotationRevision retains changes. Labor/expenses are estimate fields, not a separate CostExpense table. Panels and draft editing use JSON payloads, not additional relational entities. This is the implemented schema; it does not claim inventory, supplier, production, payroll, or accounting modules.
