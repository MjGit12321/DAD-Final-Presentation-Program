using JossSteel.Domain;
using JossSteel.Persistence;
using Microsoft.EntityFrameworkCore;

namespace JossSteel.Application;

public sealed class SteelService(IDbContextFactory<SteelDb> factory, EstimateCalculator calculator,
    ISteelRules rules, TimeProvider clock)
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

    public async Task<int> AddCustomerAsync(string name)
    {
        await using var db = await factory.CreateDbContextAsync();
        var customer = new Customer { Name = Required(name, "Customer name", 120) };
        db.Customers.Add(customer);
        await db.SaveChangesAsync();
        return customer.Id;
    }

    public async Task<int> AddProjectAsync(int customerId, string name)
    {
        await using var db = await factory.CreateDbContextAsync();
        if (!await db.Customers.AnyAsync(c => c.Id == customerId))
            throw new BusinessRuleException("Select an existing customer.");
        var project = new Project { CustomerId = customerId, Name = Required(name, "Project name", 120) };
        db.Projects.Add(project);
        await db.SaveChangesAsync();
        return project.Id;
    }

    public async Task<List<Material>> MaterialsAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.Materials.AsNoTracking().OrderBy(m => m.Name).ToListAsync();
    }

    public async Task SetPriceAsync(int id, decimal price)
    {
        await using var db = await factory.CreateDbContextAsync();
        var material = await db.Materials.FindAsync(id) ?? throw new BusinessRuleException("Select a material.");
        material.UnitPriceCents = Money.FromPesos(price, "Unit price");
        await db.SaveChangesAsync();
    }

    public async Task<int> AddMaterialAsync(string code, string name, string unit, decimal price)
    {
        await using var db = await factory.CreateDbContextAsync();
        code = Required(code, "Material code", 24).ToUpperInvariant();
        if (await db.Materials.AnyAsync(m => m.Code == code))
            throw new BusinessRuleException("That material code is already in use.");
        var material = new Material
        {
            Code = code, Name = Required(name, "Material name", 100),
            Unit = Required(unit, "Unit", 20), UnitPriceCents = Money.FromPesos(price, "Unit price")
        };
        db.Materials.Add(material);
        await db.SaveChangesAsync();
        return material.Id;
    }

    public async Task<Estimate> PreviewEstimateAsync(EstimateInput input)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await CalculateAsync(db, input);
    }

    public async Task<Estimate> SaveEstimateAsync(EstimateInput input, Estimate reviewed)
    {
        await using var db = await factory.CreateDbContextAsync();
        await using var transaction = await db.Database.BeginTransactionAsync();
        var estimate = await CalculateAsync(db, input);
        if (reviewed.ProjectId != input.ProjectId || reviewed.HeightMetres != input.Height ||
            reviewed.WidthMetres != input.Width || reviewed.LaborCents != estimate.LaborCents ||
            reviewed.ExpensesCents != estimate.ExpensesCents || reviewed.MarkupPercent != input.MarkupPercent ||
            reviewed.RuleSet != estimate.RuleSet || reviewed.TotalCents != estimate.TotalCents ||
            !reviewed.Lines.Select(LineValues).SequenceEqual(estimate.Lines.Select(LineValues)))
            throw new BusinessRuleException("The estimate or catalog changed. Preview the current amounts before saving.");
        estimate.CreatedUtc = clock.GetUtcNow().UtcDateTime;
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

    public async Task<Quotation> CreateQuotationAsync(int projectId, int estimateId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var estimate = await db.Estimates.SingleOrDefaultAsync(e => e.Id == estimateId && e.ProjectId == projectId)
            ?? throw new BusinessRuleException("Select a saved estimate belonging to this project.");
        var quote = new Quotation
        {
            EstimateId = estimate.Id, OriginalCents = estimate.TotalCents, CurrentCents = estimate.TotalCents,
            CreatedUtc = clock.GetUtcNow().UtcDateTime
        };
        db.Quotations.Add(quote);
        await db.SaveChangesAsync();
        return quote;
    }

    public long PreviewDiscount(Quotation quote, decimal discount, string reason)
    {
        Required(reason, "Revision reason", 250);
        return rules.DiscountedTotal(quote.CurrentCents, discount);
    }

    public async Task ReviseQuotationAsync(int quotationId, int reviewedVersion, decimal discount, string reason)
    {
        await using var db = await factory.CreateDbContextAsync();
        await using var transaction = await db.Database.BeginTransactionAsync();
        var quote = await db.Quotations.FindAsync(quotationId)
            ?? throw new BusinessRuleException("The quotation is no longer available.");
        if (quote.RevisionNumber != reviewedVersion)
            throw new BusinessRuleException("The quotation changed. Reload it and preview the discount again.");

        var newTotal = PreviewDiscount(quote, discount, reason);
        var previous = quote.CurrentCents;
        quote.CurrentCents = newTotal;
        quote.RevisionNumber++;
        await db.SaveChangesAsync();

        db.QuotationRevisions.Add(new QuotationRevision
        {
            QuotationId = quote.Id, Number = quote.RevisionNumber, PreviousCents = previous, NewCents = newTotal,
            CreatedUtc = clock.GetUtcNow().UtcDateTime, Reason = reason.Trim()
        });
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
    }

    private async Task<Estimate> CalculateAsync(SteelDb db, EstimateInput input)
    {
        if (!await db.Projects.AnyAsync(p => p.Id == input.ProjectId))
            throw new BusinessRuleException("Select an existing project.");
        return calculator.Calculate(input, await db.Materials.AsNoTracking().ToListAsync());
    }

    private static (int, string, string, bool, decimal, long, long) LineValues(EstimateLine line) =>
        (line.MaterialId, line.Name, line.Unit, line.IsExtra, line.Quantity, line.UnitPriceCents, line.TotalCents);

    private static string Required(string value, string field, int max)
    {
        value = value.Trim();
        if (value.Length == 0 || value.Length > max)
            throw new BusinessRuleException($"{field} must contain 1–{max} characters.");
        return value;
    }
}
