using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JossSteel.Core.Persistence.Migrations;

public partial class SixMetreStockMaterials : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(name: "IsSixMetreStock", table: "Materials", type: "INTEGER", nullable: false, defaultValue: false);
        migrationBuilder.AddColumn<bool>(name: "IsStockPurchase", table: "EstimateLines", type: "INTEGER", nullable: false, defaultValue: false);
        migrationBuilder.Sql("UPDATE Materials SET IsSixMetreStock = 1 WHERE Code IN ('BARREL-PIPE-S20', 'BARS-SQUARE-05');");
        migrationBuilder.Sql("UPDATE EstimateLines SET IsStockPurchase = 1 WHERE PanelNumber = 0 AND IsExtra = 0 AND MaterialId IN (SELECT Id FROM Materials WHERE IsSixMetreStock = 1);");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "IsStockPurchase", table: "EstimateLines");
        migrationBuilder.DropColumn(name: "IsSixMetreStock", table: "Materials");
    }
}
