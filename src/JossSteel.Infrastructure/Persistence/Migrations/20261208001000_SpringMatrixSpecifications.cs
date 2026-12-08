using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JossSteel.Core.Persistence.Migrations;

public partial class SpringMatrixSpecifications : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Keep each specification separately priced. Legacy SPRING and saved estimate lines remain intact.
        (string Code, string Name)[] specifications =
        [
            ("SPRING-A", "Spring a — 5 mm × 3 in × 16 ft"),
            ("SPRING-B", "Spring b — 5 mm × 3 in × 18 ft"),
            ("SPRING-C", "Spring c — 5 mm × 3 in × 20 ft"),
            ("SPRING-D", "Spring d — 5 mm × 3 in × 24 ft"),
            ("SPRING-E", "Spring e — 6 mm × 3 in × 16 ft"),
            ("SPRING-F", "Spring f — 6 mm × 3 in × 18 ft"),
            ("SPRING-G", "Spring g — 6 mm × 3 in × 20 ft"),
            ("SPRING-H", "Spring h — 6 mm × 3 in × 24 ft"),
            ("SPRING-I", "Spring i — 5.5 mm × 3 in × 16 ft"),
            ("SPRING-J", "Spring j — 5.5 mm × 3 in × 18 ft"),
            ("SPRING-K", "Spring k — 5.5 mm × 3 in × 20 ft"),
            ("SPRING-L", "Spring l — 5.5 mm × 3 in × 24 ft"),
            ("SPRING-M", "Spring m — 6 mm × 4 in × 24 ft")
        ];
        foreach (var (code, name) in specifications)
            migrationBuilder.Sql($"""
                INSERT INTO Materials (Code, CategoryCode, Name, Unit, UnitPriceCents)
                SELECT '{code}', 'SPRING', '{name}', 'pc', NULL
                WHERE NOT EXISTS (SELECT 1 FROM Materials WHERE Code = '{code}');
                """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DELETE FROM Materials WHERE Code IN
                ('SPRING-A', 'SPRING-B', 'SPRING-C', 'SPRING-D', 'SPRING-E', 'SPRING-F', 'SPRING-G',
                 'SPRING-H', 'SPRING-I', 'SPRING-J', 'SPRING-K', 'SPRING-L', 'SPRING-M')
                AND Id NOT IN (SELECT MaterialId FROM EstimateLines);
            """);
    }
}
