using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JossSteel.Core.Persistence.Migrations;

public partial class BarrelAssemblyMaterials : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(name: "SpringCount", table: "Estimates", type: "INTEGER", nullable: true);
        migrationBuilder.AddColumn<string>(name: "ExcludedMaterialCodesJson", table: "Estimates", type: "TEXT", nullable: false, defaultValue: "[]");
        // Prices are per full 6 m stock length; workshop prices await confirmation.
        migrationBuilder.Sql("""
            INSERT INTO Materials (Code, CategoryCode, Name, Unit, UnitPriceCents)
            SELECT 'BARREL-PIPE-S20', 'BARREL', 'GI pipe 1 in, schedule 20 — 6 m', 'pc', NULL
            WHERE NOT EXISTS (SELECT 1 FROM Materials WHERE Code = 'BARREL-PIPE-S20');
            INSERT INTO Materials (Code, CategoryCode, Name, Unit, UnitPriceCents)
            SELECT 'BARS-SQUARE-05', 'BARS', 'Square bar 1/2 in — 6 m', 'pc', NULL
            WHERE NOT EXISTS (SELECT 1 FROM Materials WHERE Code = 'BARS-SQUARE-05');
            UPDATE Materials SET Name = 'Fabricated roller wheel' WHERE Code = 'ROLLER';
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "SpringCount", table: "Estimates");
        migrationBuilder.DropColumn(name: "ExcludedMaterialCodesJson", table: "Estimates");
        migrationBuilder.Sql("""
            DELETE FROM Materials WHERE Code IN ('BARREL-PIPE-S20', 'BARS-SQUARE-05')
                AND Id NOT IN (SELECT MaterialId FROM EstimateLines);
            UPDATE Materials SET Name = 'Roller wheel' WHERE Code = 'ROLLER';
            """);
    }
}
