using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JossSteel.Core.Persistence.Migrations;

public partial class ConfirmedWorkshopPrices : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Confirmed workshop prices in centavos. Historical estimate lines retain their saved rates.
        migrationBuilder.Sql("""
            UPDATE Materials SET IsPlaceholderPrice = 0, UnitPriceCents = CASE Code
                WHEN 'FOOTBOLT' THEN 4500
                WHEN 'GUIDE-8FT' THEN 24400
                WHEN 'CENTER-GUIDE-8FT' THEN 48800
                WHEN 'SPRING-A' THEN 40800
                WHEN 'SPRING-E' THEN 40800
                WHEN 'SPRING-I' THEN 40800
                WHEN 'BARS-SQUARE-05' THEN 14000
                WHEN 'BARREL-PIPE-S20' THEN 66000
                WHEN 'ROLLER' THEN 4200
                WHEN 'SIDE-PLATE-13' THEN 28400
                WHEN 'SIDE-PLATE-14' THEN 28400
                WHEN 'CENTER-PLATE-13' THEN 28400
                WHEN 'CENTER-PLATE-14' THEN 28400 END
            WHERE Code IN ('FOOTBOLT', 'GUIDE-8FT', 'CENTER-GUIDE-8FT',
                'SPRING-A', 'SPRING-E', 'SPRING-I', 'BARS-SQUARE-05', 'BARREL-PIPE-S20', 'ROLLER',
                'SIDE-PLATE-13', 'SIDE-PLATE-14', 'CENTER-PLATE-13', 'CENTER-PLATE-14');
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Previous manually maintained prices cannot be reconstructed safely.
    }
}
