using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JossSteel.Core.Persistence.Migrations;

public partial class BottomBarFeet : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // A per-metre price cannot be reused as a per-foot price. Historical estimate lines are unchanged.
        migrationBuilder.Sql("""
            UPDATE Materials SET Unit = 'ft', UnitPriceCents = NULL
            WHERE Code = 'BOTTOM' AND Unit <> 'ft';
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            UPDATE Materials SET Unit = 'm', UnitPriceCents = NULL
            WHERE Code = 'BOTTOM' AND Unit = 'ft';
            """);
    }
}
