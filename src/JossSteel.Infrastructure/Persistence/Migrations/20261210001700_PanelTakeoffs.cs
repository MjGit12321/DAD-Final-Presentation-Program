using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JossSteel.Core.Persistence.Migrations;

public partial class PanelTakeoffs : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(name: "PanelCount", table: "Estimates", type: "INTEGER", nullable: false, defaultValue: 1);
        migrationBuilder.AddColumn<string>(name: "PanelsJson", table: "Estimates", type: "TEXT", nullable: false, defaultValue: "[]");
        migrationBuilder.AddColumn<int>(name: "PanelNumber", table: "EstimateLines", type: "INTEGER", nullable: false, defaultValue: 1);
        migrationBuilder.Sql("""
            INSERT INTO Materials (Code, CategoryCode, Name, Unit, UnitPriceCents, IsPlaceholderPrice) VALUES
                ('CENTER-GUIDE-8FT', 'GUIDE', 'Center guide 8 ft', 'pc', NULL, 0),
                ('CENTER-GUIDE-10FT', 'GUIDE', 'Center guide 10 ft', 'pc', NULL, 0),
                ('CENTER-GUIDE-12FT', 'GUIDE', 'Center guide 12 ft', 'pc', NULL, 0),
                ('CENTER-GUIDE-14FT', 'GUIDE', 'Center guide 14 ft', 'pc', NULL, 0),
                ('CENTER-PLATE-13', 'PLATES', 'Center plate 13 in', 'pc', NULL, 0),
                ('CENTER-PLATE-14', 'PLATES', 'Center plate 14 in', 'pc', NULL, 0),
                ('FOOTBOLT', 'LOCK', 'Footbolt', 'pc', NULL, 0)
            ON CONFLICT (Code) DO NOTHING;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "PanelNumber", table: "EstimateLines");
        migrationBuilder.DropColumn(name: "PanelsJson", table: "Estimates");
        migrationBuilder.DropColumn(name: "PanelCount", table: "Estimates");
    }
}
