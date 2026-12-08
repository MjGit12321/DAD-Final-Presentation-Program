using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JossSteel.Core.Persistence.Migrations;

public partial class RecordNamesAndTemporaryPrices : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(name: "IsPlaceholderPrice", table: "Materials", type: "INTEGER", nullable: false, defaultValue: false);
        migrationBuilder.AddColumn<int>(name: "NextDraftNumber", table: "Projects", type: "INTEGER", nullable: false, defaultValue: 1);
        migrationBuilder.AddColumn<int>(name: "NextQuotationNumber", table: "Projects", type: "INTEGER", nullable: false, defaultValue: 1);
        foreach (var table in new[] { "Estimates", "Quotations" })
        {
            migrationBuilder.AddColumn<string>(name: "RecordName", table: table, type: "TEXT", nullable: false, defaultValue: "");
            migrationBuilder.AddColumn<int>(name: "RecordNumber", table: table, type: "INTEGER", nullable: false, defaultValue: 0);
        }
        migrationBuilder.Sql("""
            WITH numbered AS (
                SELECT Id, ROW_NUMBER() OVER (PARTITION BY ProjectId ORDER BY Id) AS n
                FROM Estimates WHERE IsDraft = 1
            )
            UPDATE Estimates SET RecordNumber = (SELECT n FROM numbered WHERE numbered.Id = Estimates.Id)
            WHERE IsDraft = 1;
            WITH numbered AS (
                SELECT q.Id, ROW_NUMBER() OVER (PARTITION BY e.ProjectId ORDER BY q.Id) AS n
                FROM Quotations q JOIN Estimates e ON e.Id = q.EstimateId
            )
            UPDATE Quotations SET RecordNumber = (SELECT n FROM numbered WHERE numbered.Id = Quotations.Id);
            UPDATE Estimates SET RecordName = (SELECT Name FROM Projects WHERE Id = Estimates.ProjectId)
                || CASE WHEN IsDraft = 1 THEN ' - Draft ' || RecordNumber ELSE ' - Estimate ' || Id END;
            UPDATE Quotations SET RecordName = (
                SELECT p.Name FROM Projects p JOIN Estimates e ON e.ProjectId = p.Id WHERE e.Id = Quotations.EstimateId
            ) || ' - Quotation ' || RecordNumber;
            UPDATE Estimates SET RecordName = (
                SELECT q.RecordName || ' - Costs R' || q.RevisionNumber FROM Quotations q
                WHERE q.EstimateId = Estimates.Id ORDER BY q.Id LIMIT 1
            ) WHERE Id IN (SELECT EstimateId FROM Quotations);
            UPDATE Projects SET NextDraftNumber = COALESCE((SELECT MAX(RecordNumber) + 1 FROM Estimates
                WHERE ProjectId = Projects.Id AND IsDraft = 1), 1),
                NextQuotationNumber = COALESCE((SELECT MAX(q.RecordNumber) + 1 FROM Quotations q
                JOIN Estimates e ON e.Id = q.EstimateId WHERE e.ProjectId = Projects.Id), 1);

            -- These four rates were supplied by the company; restore them only if still missing.
            UPDATE Materials SET UnitPriceCents = CASE Code
                WHEN 'SLAT-04-PLAIN' THEN 3200 WHEN 'SLAT-04-COLOR' THEN 3300
                WHEN 'SLAT-05-PLAIN' THEN 4200 WHEN 'SLAT-05-COLOR' THEN 4300 END
            WHERE UnitPriceCents IS NULL AND Code IN ('SLAT-04-PLAIN', 'SLAT-04-COLOR', 'SLAT-05-PLAIN', 'SLAT-05-COLOR');

            -- Fictional placeholder prices in centavos. Existing prices are never overwritten.
            UPDATE Materials SET IsPlaceholderPrice = 1, UnitPriceCents = CASE Code
                WHEN 'BOTTOM' THEN 6500 WHEN 'LOCK' THEN 15000
                WHEN 'SIDE-PLATE-13' THEN 25000 WHEN 'SIDE-PLATE-14' THEN 30000
                WHEN 'GUIDE-8FT' THEN 25000 WHEN 'GUIDE-10FT' THEN 30000
                WHEN 'GUIDE-12FT' THEN 35000 WHEN 'GUIDE-14FT' THEN 40000
                WHEN 'BARREL-PIPE-S20' THEN 65000 WHEN 'BARS-SQUARE-05' THEN 45000 WHEN 'ROLLER' THEN 15000
                WHEN 'SPRING-A' THEN 35000 WHEN 'SPRING-B' THEN 40000 WHEN 'SPRING-C' THEN 45000 WHEN 'SPRING-D' THEN 50000
                WHEN 'SPRING-E' THEN 55000 WHEN 'SPRING-F' THEN 60000 WHEN 'SPRING-G' THEN 65000 WHEN 'SPRING-H' THEN 70000
                WHEN 'SPRING-I' THEN 45000 WHEN 'SPRING-J' THEN 50000 WHEN 'SPRING-K' THEN 55000 WHEN 'SPRING-L' THEN 60000
                WHEN 'SPRING-M' THEN 90000 ELSE 10000 END
            WHERE UnitPriceCents IS NULL AND Code NOT IN ('CURTAIN', 'GUIDE', 'HARDWARE', 'SPRING');
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("UPDATE Materials SET UnitPriceCents = NULL WHERE IsPlaceholderPrice = 1;");
        migrationBuilder.DropColumn(name: "IsPlaceholderPrice", table: "Materials");
        migrationBuilder.DropColumn(name: "NextDraftNumber", table: "Projects");
        migrationBuilder.DropColumn(name: "NextQuotationNumber", table: "Projects");
        foreach (var table in new[] { "Estimates", "Quotations" })
        {
            migrationBuilder.DropColumn(name: "RecordName", table: table);
            migrationBuilder.DropColumn(name: "RecordNumber", table: table);
        }
    }
}
