using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JossSteel.Core.Persistence.Migrations;

public partial class SlatColor : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "SlatColor", table: "Estimates", type: "TEXT", nullable: true);
        // Preserve unknown historical colors; only plain slats can be identified as silver.
        migrationBuilder.Sql("UPDATE Estimates SET SlatColor = 'Silver' WHERE SlatsColored = 0;");
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropColumn(name: "SlatColor", table: "Estimates");
}
