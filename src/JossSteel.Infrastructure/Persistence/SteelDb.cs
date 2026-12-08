using JossSteel.Domain;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace JossSteel.Persistence;

public sealed class SteelDb(DbContextOptions<SteelDb> options) : DbContext(options)
{
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Project> Projects => Set<Project>();
    public DbSet<Material> Materials => Set<Material>();
    public DbSet<Estimate> Estimates => Set<Estimate>();
    public DbSet<EstimateLine> EstimateLines => Set<EstimateLine>();
    public DbSet<Quotation> Quotations => Set<Quotation>();
    public DbSet<QuotationRevision> QuotationRevisions => Set<QuotationRevision>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<Project>().HasOne(p => p.Customer).WithMany()
            .HasForeignKey(p => p.CustomerId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<Material>().HasIndex(m => m.Code).IsUnique();
        model.Entity<Estimate>().HasOne<Project>().WithMany()
            .HasForeignKey(e => e.ProjectId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<Estimate>().Property(e => e.Version).IsConcurrencyToken();
        model.Entity<Estimate>().HasMany(e => e.Lines).WithOne().HasForeignKey(l => l.EstimateId);
        model.Entity<EstimateLine>().HasOne<Material>().WithMany()
            .HasForeignKey(l => l.MaterialId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<Quotation>().HasOne<Estimate>().WithMany()
            .HasForeignKey(q => q.EstimateId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<Quotation>().Property(q => q.RevisionNumber).IsConcurrencyToken();
        model.Entity<Quotation>().HasMany(q => q.Revisions).WithOne().HasForeignKey(r => r.QuotationId);
        model.Entity<QuotationRevision>().HasIndex(r => new { r.QuotationId, r.Number }).IsUnique();
        model.Entity<Quotation>().ToTable(table => table.HasCheckConstraint(
            "CK_Quotation_Amounts", "\"CurrentCents\" >= 0 AND \"OriginalCents\" >= 0"));
        model.Entity<QuotationRevision>().ToTable(table => table.HasCheckConstraint(
            "CK_Revision_Amounts", "\"NewCents\" >= 0 AND ((\"Kind\" = 'Discount' AND \"NewCents\" < \"PreviousCents\") OR \"Kind\" = 'Edit')"));
        model.Entity<Material>().HasData(
            new Material { Id = 1, Code = "CURTAIN", Name = "Steel curtain", Unit = "m²" },
            new Material { Id = 2, Code = "GUIDE", Name = "Side guide", Unit = "m" },
            new Material { Id = 3, Code = "BOTTOM", Name = "Bottom bar", Unit = "ft" },
            new Material { Id = 4, Code = "HARDWARE", Name = "Manual hardware", Unit = "set" },
            new Material { Id = 5, Code = "LOCK", Name = "Additional lock", Unit = "pc" });
    }

    public static string ConnectionString(string path) => new SqliteConnectionStringBuilder
    {
        DataSource = path,
        ForeignKeys = true
    }.ToString();
}

public sealed class SteelDesignFactory : IDesignTimeDbContextFactory<SteelDb>
{
    public SteelDb CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<SteelDb>().UseSqlite(SteelDb.ConnectionString("design.sqlite")).Options);
}
