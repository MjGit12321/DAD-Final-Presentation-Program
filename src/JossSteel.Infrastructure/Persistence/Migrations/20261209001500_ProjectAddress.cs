using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JossSteel.Core.Persistence.Migrations;

public partial class ProjectAddress : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.AddColumn<string>(name: "Address", table: "Projects", type: "TEXT", nullable: false, defaultValue: "");

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropColumn(name: "Address", table: "Projects");
}
