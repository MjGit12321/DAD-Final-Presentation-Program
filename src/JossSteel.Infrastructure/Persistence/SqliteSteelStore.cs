using JossSteel.Application;
using JossSteel.Domain;
using Microsoft.EntityFrameworkCore;

namespace JossSteel.Persistence;

public sealed class SqliteSteelStore(IDbContextFactory<SteelDb> factory) : ISteelStore
{
    public async Task InitializeAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        await db.Database.MigrateAsync();
    }

    public async Task<List<Customer>> CustomersAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.Customers.AsNoTracking().OrderBy(c => c.Name).ToListAsync();
    }

    public async Task<List<Project>> ProjectsAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.Projects.AsNoTracking().Include(p => p.Customer).OrderBy(p => p.Name).ToListAsync();
    }

    public async Task<int> AddCustomerAsync(Customer customer)
    {
        await using var db = await factory.CreateDbContextAsync();
        db.Customers.Add(customer);
        await db.SaveChangesAsync();
        return customer.Id;
    }

    public async Task<int> AddProjectAsync(Project project)
    {
        await using var db = await factory.CreateDbContextAsync();
        if (!await db.Customers.AnyAsync(c => c.Id == project.CustomerId))
            throw new BusinessRuleException("Select an existing customer.");
        db.Projects.Add(project);
        await db.SaveChangesAsync();
        return project.Id;
    }

    public async Task<List<Material>> MaterialsAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.Materials.AsNoTracking().OrderBy(m => m.Name).ToListAsync();
    }

    public async Task SetPriceAsync(int id, long price)
    {
        await using var db = await factory.CreateDbContextAsync();
        var material = await db.Materials.FindAsync(id) ?? throw new BusinessRuleException("Select a material.");
        material.UnitPriceCents = price;
        await db.SaveChangesAsync();
    }

    public async Task<int> AddMaterialAsync(Material material)
    {
        await using var db = await factory.CreateDbContextAsync();
        if (await db.Materials.AnyAsync(m => m.Code == material.Code))
            throw new BusinessRuleException("That material code is already in use.");
        db.Materials.Add(material);
        await db.SaveChangesAsync();
        return material.Id;
    }

    public async Task<bool> ProjectExistsAsync(int projectId)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.Projects.AnyAsync(p => p.Id == projectId);
    }

    public async Task<Estimate> SaveEstimateAsync(int projectId, Func<IReadOnlyList<Material>, Estimate> prepare)
    {
        await using var db = await factory.CreateDbContextAsync();
        await using var transaction = await db.Database.BeginTransactionAsync();
        if (!await db.Projects.AnyAsync(p => p.Id == projectId))
            throw new BusinessRuleException("Select an existing project.");
        var catalog = await db.Materials.AsNoTracking().OrderBy(m => m.Name).ToListAsync();
        var estimate = prepare(catalog);
        db.Estimates.Add(estimate);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return estimate;
    }

    public async Task<List<Estimate>> EstimatesAsync(int projectId)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.Estimates.AsNoTracking().Include(e => e.Lines)
            .Where(e => e.ProjectId == projectId).OrderByDescending(e => e.Id).ToListAsync();
    }

    public async Task<List<Quotation>> QuotationsAsync(int projectId)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.Quotations.AsNoTracking().Where(q => db.Estimates.Any(
                e => e.Id == q.EstimateId && e.ProjectId == projectId))
            .Include(q => q.Revisions.OrderBy(r => r.Number)).OrderByDescending(q => q.Id).ToListAsync();
    }

    public async Task<Quotation> SaveQuotationAsync(int projectId, int estimateId, Func<Estimate, Quotation> prepare)
    {
        await using var db = await factory.CreateDbContextAsync();
        var estimate = await db.Estimates.AsNoTracking().SingleOrDefaultAsync(
            e => e.Id == estimateId && e.ProjectId == projectId)
            ?? throw new BusinessRuleException("Select a saved estimate belonging to this project.");
        var quote = prepare(estimate);
        db.Quotations.Add(quote);
        await db.SaveChangesAsync();
        return quote;
    }

    public async Task ReviseQuotationAsync(int quotationId, Func<Quotation, QuotationRevision> prepare)
    {
        await using var db = await factory.CreateDbContextAsync();
        await using var transaction = await db.Database.BeginTransactionAsync();
        var quote = await db.Quotations.FindAsync(quotationId)
            ?? throw new BusinessRuleException("The quotation is no longer available.");
        var revision = prepare(quote);

        quote.CurrentCents = revision.NewCents;
        quote.RevisionNumber = revision.Number;
        await db.SaveChangesAsync();
        db.QuotationRevisions.Add(revision);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
    }
}
