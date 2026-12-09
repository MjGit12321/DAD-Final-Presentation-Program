using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JossSteel.Core.Persistence.Migrations;

public partial class CenterMaterialSamplePrices : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Temporary example rates per piece. Preserve any prices already entered by the workshop.
        migrationBuilder.Sql("""
            UPDATE Materials SET IsPlaceholderPrice = 1, UnitPriceCents = CASE Code
                WHEN 'CENTER-GUIDE-8FT' THEN 25000
                WHEN 'CENTER-GUIDE-10FT' THEN 30000
                WHEN 'CENTER-GUIDE-12FT' THEN 35000
                WHEN 'CENTER-GUIDE-14FT' THEN 40000
                WHEN 'CENTER-PLATE-13' THEN 25000
                WHEN 'CENTER-PLATE-14' THEN 30000
                WHEN 'FOOTBOLT' THEN 15000 END
            WHERE UnitPriceCents IS NULL AND Code IN (
                'CENTER-GUIDE-8FT', 'CENTER-GUIDE-10FT', 'CENTER-GUIDE-12FT', 'CENTER-GUIDE-14FT',
                'CENTER-PLATE-13', 'CENTER-PLATE-14', 'FOOTBOLT');
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            UPDATE Materials SET UnitPriceCents = NULL, IsPlaceholderPrice = 0
            WHERE IsPlaceholderPrice = 1 AND (
                (Code IN ('CENTER-GUIDE-8FT', 'CENTER-PLATE-13') AND UnitPriceCents = 25000) OR
                (Code IN ('CENTER-GUIDE-10FT', 'CENTER-PLATE-14') AND UnitPriceCents = 30000) OR
                (Code = 'CENTER-GUIDE-12FT' AND UnitPriceCents = 35000) OR
                (Code = 'CENTER-GUIDE-14FT' AND UnitPriceCents = 40000) OR
                (Code = 'FOOTBOLT' AND UnitPriceCents = 15000));
            """);
    }
}
