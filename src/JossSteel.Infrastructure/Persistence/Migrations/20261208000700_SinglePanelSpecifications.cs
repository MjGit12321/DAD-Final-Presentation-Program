using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JossSteel.Core.Persistence.Migrations;

public partial class SinglePanelSpecifications : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(name: "SidePlateInches", table: "Estimates", type: "INTEGER", nullable: true);
        migrationBuilder.AddColumn<decimal>(name: "SideGuideLengthFeet", table: "Estimates", type: "TEXT", nullable: true);
        // Stock guide prices are per piece, separate from the legacy per-metre guide.
        migrationBuilder.Sql("""
            INSERT INTO Materials (Code, CategoryCode, Name, Unit, UnitPriceCents)
            SELECT 'SIDE-PLATE-14', 'PLATES', 'Side plate 14 in', 'pc', NULL
            WHERE NOT EXISTS (SELECT 1 FROM Materials WHERE Code = 'SIDE-PLATE-14');
            INSERT INTO Materials (Code, CategoryCode, Name, Unit, UnitPriceCents)
            SELECT 'GUIDE-8FT', 'GUIDE', 'Side guide 8 ft', 'pc', NULL
            WHERE NOT EXISTS (SELECT 1 FROM Materials WHERE Code = 'GUIDE-8FT');
            INSERT INTO Materials (Code, CategoryCode, Name, Unit, UnitPriceCents)
            SELECT 'GUIDE-10FT', 'GUIDE', 'Side guide 10 ft', 'pc', NULL
            WHERE NOT EXISTS (SELECT 1 FROM Materials WHERE Code = 'GUIDE-10FT');
            INSERT INTO Materials (Code, CategoryCode, Name, Unit, UnitPriceCents)
            SELECT 'GUIDE-12FT', 'GUIDE', 'Side guide 12 ft', 'pc', NULL
            WHERE NOT EXISTS (SELECT 1 FROM Materials WHERE Code = 'GUIDE-12FT');
            INSERT INTO Materials (Code, CategoryCode, Name, Unit, UnitPriceCents)
            SELECT 'GUIDE-14FT', 'GUIDE', 'Side guide 14 ft', 'pc', NULL
            WHERE NOT EXISTS (SELECT 1 FROM Materials WHERE Code = 'GUIDE-14FT');
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "SidePlateInches", table: "Estimates");
        migrationBuilder.DropColumn(name: "SideGuideLengthFeet", table: "Estimates");
        migrationBuilder.Sql("""
            DELETE FROM Materials
            WHERE Code IN ('SIDE-PLATE-14', 'GUIDE-8FT', 'GUIDE-10FT', 'GUIDE-12FT', 'GUIDE-14FT')
              AND Id NOT IN (SELECT MaterialId FROM EstimateLines);
            """);
    }
}
