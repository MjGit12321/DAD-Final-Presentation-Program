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

    public async Task<DashboardSummary> DashboardAsync(bool includeAllQuotations = false)
    {
        await using var db = await factory.CreateDbContextAsync();
        var superseded = db.QuotationRevisions.Where(r => r.PreviousEstimateId.HasValue)
            .Select(r => r.PreviousEstimateId!.Value);
        var pending = await db.Estimates.CountAsync(e => !e.IsDraftHistory &&
            (e.IsDraft || (!db.Quotations.Any(q => q.EstimateId == e.Id) && !superseded.Contains(e.Id))));
        var quotationQuery = from quote in db.Quotations
                            join estimate in db.Estimates on quote.EstimateId equals estimate.Id
                            join project in db.Projects on estimate.ProjectId equals project.Id
                            orderby quote.CreatedUtc descending, quote.Id descending
                            select new DashboardQuote(project.Id, quote.Id, project.Customer.Name, project.Name,
                                quote.CreatedUtc, quote.RevisionNumber, quote.Remarks);
        var recent = await (includeAllQuotations ? quotationQuery : quotationQuery.Take(6)).ToListAsync();
        return new DashboardSummary(await db.Projects.CountAsync(), await db.Quotations.CountAsync(), pending, recent);
    }

    public async Task<int> AddCustomerAsync(Customer customer)
    {
        await using var db = await factory.CreateDbContextAsync();
        db.Customers.Add(customer);
        await db.SaveChangesAsync();
        return customer.Id;
    }

    public async Task UpdateCustomerAsync(Customer expected, Customer replacement)
    {
        await using var db = await factory.CreateDbContextAsync();
        var changed = await db.Customers.Where(c => c.Id == expected.Id && c.Name == expected.Name &&
            c.PhoneNumber == expected.PhoneNumber && c.Email == expected.Email)
            .ExecuteUpdateAsync(update => update.SetProperty(c => c.Name, replacement.Name)
                .SetProperty(c => c.PhoneNumber, replacement.PhoneNumber).SetProperty(c => c.Email, replacement.Email));
        if (changed == 0)
            throw new BusinessRuleException("This customer changed or was deleted. Reopen the customer before editing.");
    }

    public async Task DeleteCustomerAsync(Customer expected)
    {
        await using var db = await factory.CreateDbContextAsync();
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        if (await db.Projects.AnyAsync(p => p.CustomerId == expected.Id))
            throw new BusinessRuleException("This customer has linked projects and cannot be deleted.");
        var deleted = await db.Customers.Where(c => c.Id == expected.Id && c.Name == expected.Name &&
            c.PhoneNumber == expected.PhoneNumber && c.Email == expected.Email)
            .ExecuteDeleteAsync();
        if (deleted == 0)
            throw new BusinessRuleException("This customer changed or was deleted. Reopen the customer before deleting.");
        await transaction.CommitAsync();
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

    public async Task SetPriceAsync(int id, long price, bool? isSixMetreStock = null)
    {
        await using var db = await factory.CreateDbContextAsync();
        var material = await db.Materials.FindAsync(id) ?? throw new BusinessRuleException("Select a material.");
        if (isSixMetreStock == true && material.Unit != "pc")
            throw new BusinessRuleException("Six-metre stock must be priced per piece (pc).");
        if (isSixMetreStock.HasValue)
            material.IsSixMetreStock = isSixMetreStock.Value || BarrelStockPlanner.IsStock(material.Code);
        material.UnitPriceCents = price;
        material.IsPlaceholderPrice = false;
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

    public async Task<int> AddMaterialInCategoryAsync(string categoryInput, Material material)
    {
        await using var db = await factory.CreateDbContextAsync();
        // Allocate the suffix and insert under the same write transaction.
        // The unique Code index remains the final safeguard against duplicates.
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        var catalog = await db.Materials.AsNoTracking().ToListAsync();
        var category = MaterialCodes.ResolveCategory(categoryInput, catalog);
        if (catalog.Any(m => MaterialCodes.CategoryOf(m).Equals(category, StringComparison.OrdinalIgnoreCase) &&
            m.Name.Trim().Equals(material.Name, StringComparison.OrdinalIgnoreCase) &&
            m.Unit.Trim().Equals(material.Unit, StringComparison.OrdinalIgnoreCase)))
            throw new BusinessRuleException("This material already exists in the category. Select it in the catalog.");
        material.CategoryCode = category;
        material.Code = MaterialCodes.NextCode(category, catalog.Select(m => m.Code));
        material.IsSixMetreStock = BarrelStockPlanner.IsStock(material);
        db.Materials.Add(material);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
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

    public async Task<Estimate> SaveDraftAsync(int projectId, int? draftId, int expectedVersion, string json, DateTime updatedUtc)
    {
        await using var db = await factory.CreateDbContextAsync();
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        var project = await db.Projects.FindAsync(projectId) ?? throw new BusinessRuleException("Select an existing project.");
        var previous = draftId.HasValue ? await db.Estimates.SingleOrDefaultAsync(e => e.Id == draftId && e.ProjectId == projectId && e.IsDraft && !e.IsDraftHistory)
            ?? throw new BusinessRuleException("The draft is unavailable. Reload the project records.")
            : null;
        if ((previous?.Version ?? 0) != expectedVersion)
            throw new BusinessRuleException("The draft changed. Reload it before saving.");
        var draft = new Estimate { ProjectId = projectId, IsDraft = true,
            RecordNumber = previous?.RecordNumber ?? project.NextDraftNumber++,
            Version = (previous?.Version ?? 0) + 1 };
        draft.RecordName = previous?.RecordName ?? RecordNames.Draft(project.Name, draft.RecordNumber);
        draft.DraftJson = json;
        draft.PanelCount = System.Text.Json.JsonSerializer.Deserialize<EstimateDraftData>(json)?.Panels?.Count ?? 1;
        draft.CreatedUtc = updatedUtc;
        draft.RuleSet = "Unfinished draft";
        if (previous is not null)
            previous.IsDraftHistory = true;
        db.Estimates.Add(draft);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return draft;
    }

    public async Task<Quotation> SaveReviewedQuotationAsync(int projectId, int? quoteId, int expectedQuoteVersion,
        int? draftId, int expectedDraftVersion, long discountCents, string reason, DateTime createdUtc,
        Func<IReadOnlyList<Material>, Estimate> prepare)
    {
        await using var db = await factory.CreateDbContextAsync();
        await using var transaction = await db.Database.BeginTransactionAsync();
        var project = await db.Projects.FindAsync(projectId) ?? throw new BusinessRuleException("Select an existing project.");
        var draft = draftId.HasValue ? await db.Estimates.SingleOrDefaultAsync(e => e.Id == draftId && e.ProjectId == projectId && e.IsDraft && !e.IsDraftHistory) : null;
        if (draftId.HasValue && (draft is null || draft.Version != expectedDraftVersion))
            throw new BusinessRuleException("The draft changed. Reload it and review again.");
        var quote = quoteId.HasValue ? await db.Quotations.SingleOrDefaultAsync(q => q.Id == quoteId &&
            db.Estimates.Any(e => e.Id == q.EstimateId && e.ProjectId == projectId)) : null;
        if (quoteId.HasValue && (quote is null || quote.RevisionNumber != expectedQuoteVersion))
            throw new BusinessRuleException("The quotation changed. Reopen it and review your changes again.");
        var estimate = prepare(await db.Materials.AsNoTracking().ToListAsync());
        if (discountCents < 0 || discountCents > estimate.TotalCents)
            throw new BusinessRuleException("Discount must be between zero and the calculated total.");
        db.Estimates.Add(estimate);
        await db.SaveChangesAsync();
        var finalTotal = estimate.TotalCents - discountCents;
        if (quote is null)
        {
            quote = new Quotation { EstimateId = estimate.Id, OriginalCents = estimate.TotalCents,
                CurrentCents = finalTotal, CreatedUtc = createdUtc };
            quote.RecordNumber = project.NextQuotationNumber++;
            quote.RecordName = RecordNames.Quotation(project.Name, quote.RecordNumber);
            if (discountCents > 0)
            {
                quote.RevisionNumber = 1;
                quote.Revisions.Add(new QuotationRevision { Number = 1, PreviousCents = estimate.TotalCents,
                    NewCents = finalTotal, Reason = reason, CreatedUtc = createdUtc, Kind = "Discount" });
            }
            db.Quotations.Add(quote);
        }
        else
        {
            var previousEstimateId = quote.EstimateId;
            var previousTotal = quote.CurrentCents;
            quote.EstimateId = estimate.Id;
            quote.CurrentCents = finalTotal;
            quote.RevisionNumber++;
            MarkRevised(quote);
            db.QuotationRevisions.Add(new QuotationRevision { QuotationId = quote.Id, Number = quote.RevisionNumber,
                PreviousCents = previousTotal, NewCents = finalTotal, Reason = reason, CreatedUtc = createdUtc,
                Kind = "Edit", PreviousEstimateId = previousEstimateId, NewEstimateId = estimate.Id });
        }
        estimate.RecordName = $"{quote.RecordName} - Costs R{quote.RevisionNumber}";
        // Retain the last saved draft as history when its reviewed quotation is finalized.
        if (draft is not null)
            draft.IsDraftHistory = true;
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return quote;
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
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        var project = await db.Projects.FindAsync(projectId) ?? throw new BusinessRuleException("Select an existing project.");
        var estimate = await db.Estimates.AsNoTracking().Include(e => e.Lines).SingleOrDefaultAsync(
            e => e.Id == estimateId && e.ProjectId == projectId)
            ?? throw new BusinessRuleException("Select a saved estimate belonging to this project.");
        if (estimate.Lines.Count == 0)
            throw new BusinessRuleException("The saved estimate has no materials. Add materials and review it before quoting.");
        var quote = prepare(estimate);
        quote.RecordNumber = project.NextQuotationNumber++;
        quote.RecordName = RecordNames.Quotation(project.Name, quote.RecordNumber);
        db.Quotations.Add(quote);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return quote;
    }

    public async Task SaveQuotationRemarksAsync(int quotationId, int expectedRevision, string expectedRemarks, string remarks)
    {
        await using var db = await factory.CreateDbContextAsync();
        var updated = await db.Quotations.Where(q => q.Id == quotationId && q.RevisionNumber == expectedRevision &&
            q.Remarks == expectedRemarks)
            .ExecuteUpdateAsync(update => update.SetProperty(q => q.Remarks, remarks));
        if (updated == 0)
            throw new BusinessRuleException("The quotation or its remarks changed. Reopen Remarks from the dashboard and try again.");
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
        MarkRevised(quote);
        await db.SaveChangesAsync();
        db.QuotationRevisions.Add(revision);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
    }

    private static void MarkRevised(Quotation quote)
    {
        quote.Remarks = QuotationStatuses.Revised;
    }
}
