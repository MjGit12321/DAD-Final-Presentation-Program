using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JossSteel.Core.Persistence.Migrations;

public partial class CustomerContactsAndSlatCount : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "PhoneNumber", table: "Customers", type: "TEXT", nullable: false, defaultValue: "");
        migrationBuilder.AddColumn<string>(
            name: "Email", table: "Customers", type: "TEXT", nullable: false, defaultValue: "");
        // Historical estimates keep their original calculations; only new estimates have a slat count.
        migrationBuilder.AddColumn<int>(
            name: "SlatCount", table: "Estimates", type: "INTEGER", nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "SlatCount", table: "Estimates");
        migrationBuilder.DropColumn(name: "Email", table: "Customers");
        migrationBuilder.DropColumn(name: "PhoneNumber", table: "Customers");
    }
}
