using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JossSteel.Core.Persistence.Migrations;

public partial class RefineMaterialCategories : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            UPDATE Materials SET CategoryCode = 'BARS'
                WHERE CategoryCode IN ('BOTTOM', 'BOTTOM-BAR', 'SQUARE-BAR', 'ANGLE-BAR', 'BAR')
                   OR Code = 'BOTTOM';
            UPDATE Materials SET CategoryCode = 'SLATS'
                WHERE CategoryCode IN ('SLAT', 'STEEL-SLATS') OR Code LIKE 'SLAT-%';
            UPDATE Materials SET CategoryCode = 'PLATES'
                WHERE CategoryCode IN ('SIDE-PLATE', 'SIDE-PLATES', 'PLATE') OR Code LIKE 'SIDE-PLATE-%';
            UPDATE Materials SET CategoryCode = 'GUIDE'
                WHERE CategoryCode IN ('SIDE-GUIDE', 'CENTER-GUIDE') OR Code = 'GUIDE';
            UPDATE Materials SET CategoryCode = 'WHEELS'
                WHERE CategoryCode IN ('ROLLER', 'ROLLERS', 'ROLLER-WHEEL', 'WHEEL') OR Code = 'ROLLER';
            UPDATE Materials SET CategoryCode = 'SPRING' WHERE Code = 'SPRING';
            UPDATE Materials SET Name = 'Roller wheel' WHERE Code = 'ROLLER' AND Name = 'Roller';
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            UPDATE Materials SET CategoryCode = 'BOTTOM' WHERE CategoryCode = 'BARS';
            UPDATE Materials SET CategoryCode = 'SLAT' WHERE CategoryCode = 'SLATS';
            UPDATE Materials SET CategoryCode = 'SIDE-PLATE' WHERE CategoryCode = 'PLATES';
            UPDATE Materials SET CategoryCode = 'ROLLER' WHERE CategoryCode = 'WHEELS';
            UPDATE Materials SET Name = 'Roller' WHERE Code = 'ROLLER' AND Name = 'Roller wheel';
            """);
    }
}
