using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JossSteel.Core.Persistence.Migrations;

public partial class MaterialCategories : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(name: "CategoryCode", table: "Materials", type: "TEXT", nullable: true);
        // Keep all existing material IDs and codes, including references from saved estimates.
        migrationBuilder.Sql("""
            UPDATE Materials SET CategoryCode = CASE
                WHEN Code LIKE 'SLAT-%' THEN 'SLAT'
                WHEN Code LIKE 'SIDE-PLATE-%' THEN 'SIDE-PLATE'
                WHEN Code IN ('GUIDE', 'BOTTOM', 'ROLLER', 'SPRING', 'LOCK') THEN Code
                ELSE NULL END;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropColumn(name: "CategoryCode", table: "Materials");
}
