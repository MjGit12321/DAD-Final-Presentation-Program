using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JossSteel.Core.Persistence.Migrations;

public partial class SlatPricing : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<decimal>(
            name: "SlatThicknessMillimetres", table: "Estimates", type: "TEXT", nullable: true);
        migrationBuilder.AddColumn<bool>(
            name: "SlatsColored", table: "Estimates", type: "INTEGER", nullable: true);

        // Codes are unique; SQLite assigns IDs so existing user-added materials are preserved.
        // These starting prices can subsequently be updated through the material catalog.
        migrationBuilder.Sql("""
            INSERT INTO Materials (Code, Name, Unit, UnitPriceCents)
            SELECT 'SLAT-04-PLAIN', 'Slat 0.4 mm - plain (62 mm effective)', 'm', 3200
            WHERE NOT EXISTS (SELECT 1 FROM Materials WHERE Code = 'SLAT-04-PLAIN');
            INSERT INTO Materials (Code, Name, Unit, UnitPriceCents)
            SELECT 'SLAT-04-COLOR', 'Slat 0.4 mm - with color (62 mm effective)', 'm', 3300
            WHERE NOT EXISTS (SELECT 1 FROM Materials WHERE Code = 'SLAT-04-COLOR');
            INSERT INTO Materials (Code, Name, Unit, UnitPriceCents)
            SELECT 'SLAT-05-PLAIN', 'Slat 0.5 mm - plain (62 mm effective)', 'm', 4200
            WHERE NOT EXISTS (SELECT 1 FROM Materials WHERE Code = 'SLAT-05-PLAIN');
            INSERT INTO Materials (Code, Name, Unit, UnitPriceCents)
            SELECT 'SLAT-05-COLOR', 'Slat 0.5 mm - with color (62 mm effective)', 'm', 4300
            WHERE NOT EXISTS (SELECT 1 FROM Materials WHERE Code = 'SLAT-05-COLOR');
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "SlatsColored", table: "Estimates");
        migrationBuilder.DropColumn(name: "SlatThicknessMillimetres", table: "Estimates");
        migrationBuilder.Sql("""
            DELETE FROM Materials
            WHERE Code IN ('SLAT-04-PLAIN', 'SLAT-04-COLOR', 'SLAT-05-PLAIN', 'SLAT-05-COLOR')
              AND Id NOT IN (SELECT MaterialId FROM EstimateLines);
            """);
    }
}
