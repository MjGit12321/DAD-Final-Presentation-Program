using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JossSteel.Core.Persistence.Migrations;

public partial class EditableQuotationDrafts : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(name: "IsDraft", table: "Estimates", type: "INTEGER", nullable: false, defaultValue: false);
        migrationBuilder.AddColumn<string>(name: "DraftJson", table: "Estimates", type: "TEXT", nullable: true);
        migrationBuilder.AddColumn<int>(name: "Version", table: "Estimates", type: "INTEGER", nullable: false, defaultValue: 0);
        migrationBuilder.AddColumn<string>(name: "Kind", table: "QuotationRevisions", type: "TEXT", nullable: false, defaultValue: "Discount");
        migrationBuilder.AddColumn<int>(name: "PreviousEstimateId", table: "QuotationRevisions", type: "INTEGER", nullable: true);
        migrationBuilder.AddColumn<int>(name: "NewEstimateId", table: "QuotationRevisions", type: "INTEGER", nullable: true);
        migrationBuilder.DropCheckConstraint(name: "CK_Quotation_Amounts", table: "Quotations");
        migrationBuilder.AddCheckConstraint(name: "CK_Quotation_Amounts", table: "Quotations", sql: "\"CurrentCents\" >= 0 AND \"OriginalCents\" >= 0");
        migrationBuilder.DropCheckConstraint(name: "CK_Revision_Amounts", table: "QuotationRevisions");
        migrationBuilder.AddCheckConstraint(name: "CK_Revision_Amounts", table: "QuotationRevisions",
            sql: "\"NewCents\" >= 0 AND ((\"Kind\" = 'Discount' AND \"NewCents\" < \"PreviousCents\") OR \"Kind\" = 'Edit')");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(name: "CK_Quotation_Amounts", table: "Quotations");
        migrationBuilder.AddCheckConstraint(name: "CK_Quotation_Amounts", table: "Quotations", sql: "\"CurrentCents\" >= 0 AND \"CurrentCents\" <= \"OriginalCents\"");
        migrationBuilder.DropCheckConstraint(name: "CK_Revision_Amounts", table: "QuotationRevisions");
        migrationBuilder.AddCheckConstraint(name: "CK_Revision_Amounts", table: "QuotationRevisions", sql: "\"NewCents\" >= 0 AND \"NewCents\" < \"PreviousCents\"");
        migrationBuilder.DropColumn(name: "IsDraft", table: "Estimates");
        migrationBuilder.DropColumn(name: "DraftJson", table: "Estimates");
        migrationBuilder.DropColumn(name: "Version", table: "Estimates");
        migrationBuilder.DropColumn(name: "Kind", table: "QuotationRevisions");
        migrationBuilder.DropColumn(name: "PreviousEstimateId", table: "QuotationRevisions");
        migrationBuilder.DropColumn(name: "NewEstimateId", table: "QuotationRevisions");
    }
}
