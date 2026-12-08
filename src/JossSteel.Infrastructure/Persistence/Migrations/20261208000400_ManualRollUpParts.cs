using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JossSteel.Core.Persistence.Migrations;

public partial class ManualRollUpParts : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(name: "CoverSlatCount", table: "Estimates", type: "INTEGER", nullable: true);
        migrationBuilder.UpdateData(table: "Materials", keyColumn: "Id", keyValue: 2, column: "Name", value: "Side guide");
        migrationBuilder.Sql("""
            INSERT INTO Materials (Code, Name, Unit, UnitPriceCents)
            SELECT 'SIDE-PLATE-13', 'Side plate 13 in', 'pc', NULL
            WHERE NOT EXISTS (SELECT 1 FROM Materials WHERE Code = 'SIDE-PLATE-13');
            INSERT INTO Materials (Code, Name, Unit, UnitPriceCents)
            SELECT 'ROLLER', 'Roller', 'pc', NULL
            WHERE NOT EXISTS (SELECT 1 FROM Materials WHERE Code = 'ROLLER');
            INSERT INTO Materials (Code, Name, Unit, UnitPriceCents)
            SELECT 'SPRING', 'Spring', 'pc', NULL
            WHERE NOT EXISTS (SELECT 1 FROM Materials WHERE Code = 'SPRING');
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "CoverSlatCount", table: "Estimates");
        migrationBuilder.UpdateData(table: "Materials", keyColumn: "Id", keyValue: 2, column: "Name", value: "Guide rail");
        migrationBuilder.Sql("""
            DELETE FROM Materials
            WHERE Code IN ('SIDE-PLATE-13', 'ROLLER', 'SPRING')
              AND Id NOT IN (SELECT MaterialId FROM EstimateLines);
            """);
    }
}
