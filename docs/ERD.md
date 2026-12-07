# SQLite entity relationship diagram

```mermaid
erDiagram
    CUSTOMERS ||--o{ PROJECTS : owns
    PROJECTS ||--o{ ESTIMATES : has
    ESTIMATES ||--o{ ESTIMATE_LINES : contains
    MATERIALS ||--o{ ESTIMATE_LINES : references
    ESTIMATES ||--o{ QUOTATIONS : supplies
    QUOTATIONS ||--o{ QUOTATION_REVISIONS : records

    CUSTOMERS {
        INTEGER Id PK
        TEXT Name
    }
    PROJECTS {
        INTEGER Id PK
        INTEGER CustomerId FK
        TEXT Name
    }
    MATERIALS {
        INTEGER Id PK
        TEXT Code UK
        TEXT Name
        TEXT Unit
        INTEGER UnitPriceCents
    }
    ESTIMATES {
        INTEGER Id PK
        INTEGER ProjectId FK
        TEXT HeightMetres
        TEXT WidthMetres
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
        TEXT Name
        TEXT Unit
        INTEGER IsExtra
        TEXT Quantity
        INTEGER UnitPriceCents
        INTEGER TotalCents
    }
    QUOTATIONS {
        INTEGER Id PK
        INTEGER EstimateId FK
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
    }
```

Money is stored as integer centavos, including captured unit prices. EF Core maps decimal measurements, percentages and quantities to SQLite TEXT and materializes them as .NET decimal values. Material prices may be unset until staff enter them. Estimate lines retain their material labels, units and prices. Quotation derives its project from the source estimate. The revision number is an optimistic concurrency token on the quotation, and the database enforces unique revision numbers within each quotation. The estimate, quotation, and revision foreign keys and amount constraints are installed by the initial migration.

The application captures scoped project requirements as dimensions on the estimate and requested extras on estimate lines. The architecture refactor moved the existing migration and its snapshot to `JossSteel.Infrastructure/Persistence/Migrations`. The seven tables and the existing migration ID are unchanged.
