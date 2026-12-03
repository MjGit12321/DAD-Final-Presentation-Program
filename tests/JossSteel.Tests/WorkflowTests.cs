using JossSteel.Application;
using JossSteel.Domain;
using JossSteel.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace JossSteel.Tests;

public sealed class WorkflowTests : IAsyncLifetime
{
    private readonly string folder = Directory.CreateTempSubdirectory("joss-steel-tests-").FullName;
    private Factory factory = null!;
    private SteelService service = null!;
    private int project;
    private EstimateInput Input => new(project, 2, 3, 300, 10, 10, [new ExtraMaterial(5, 2)]);

    public async Task InitializeAsync()
    {
        factory = new Factory(Path.Combine(folder, "test.sqlite"));
        service = CreateService(factory);
        await service.InitializeAsync();
        foreach (var (id, price) in new (int, decimal)[] { (1, 100), (2, 50), (3, 80), (4, 200), (5, 75) })
            await service.SetPriceAsync(id, price);
        var customer = await service.AddCustomerAsync("Synthetic customer");
        project = await service.AddProjectAsync(customer, "Roll-up door");
    }

    public Task DisposeAsync()
    {
        Directory.Delete(folder, recursive: true);
        return Task.CompletedTask;
    }

    [Fact]
    public async Task EstimateMatchesIndependentlyWorkedDemoFixtureAndRetainsHistoricalPrices()
    {
        var saved = await SaveEstimate();
        await service.SetPriceAsync(1, 999);
        await using var db = factory.CreateDbContext();
        var fresh = await db.Estimates.Include(e => e.Lines).SingleAsync();
        Assert.Equal(saved.Id, fresh.Id);
        Assert.Equal(project, fresh.ProjectId);
        Assert.Equal(187_000, fresh.TotalCents);
        Assert.Equal(17_000, fresh.MarkupCents);
        Assert.Equal(new[] { 6m, 4m, 3m, 1m, 2m }, fresh.Lines.OrderBy(l => l.MaterialId).Select(l => l.Quantity));
        Assert.Equal(new long[] { 60_000, 20_000, 24_000, 20_000, 15_000 },
            fresh.Lines.OrderBy(l => l.MaterialId).Select(l => l.TotalCents));
        Assert.Equal(10_000, fresh.Lines.Single(l => l.MaterialId == 1).UnitPriceCents);
    }

    [Fact]
    public async Task ZeroHeightRejectsEstimateWithoutWritingRows()
    {
        var preview = await service.PreviewEstimateAsync(Input);
        var rejected = await Assert.ThrowsAsync<BusinessRuleException>(() =>
            service.SaveEstimateAsync(Input with { Height = 0 }, preview));
        Assert.Contains("Height", rejected.Message);
        await using var db = factory.CreateDbContext();
        Assert.Empty(await db.Estimates.ToListAsync());
        Assert.Empty(await db.EstimateLines.ToListAsync());
    }

    [Fact]
    public async Task QuoteInheritsSelectedEstimateAndLeavesOtherProjectUnchanged()
    {
        var saved = await SaveEstimate();
        var other = await service.AddProjectAsync((await service.CustomersAsync()).Single().Id, "Other project");
        var otherInput = Input with { ProjectId = other, Width = 4 };
        await service.SaveEstimateAsync(otherInput, await service.PreviewEstimateAsync(otherInput));
        var quote = await service.CreateQuotationAsync(project, saved.Id);
        await using var db = factory.CreateDbContext();
        var fresh = await db.Quotations.SingleAsync();
        Assert.Equal(quote.Id, fresh.Id);
        Assert.Equal(saved.Id, fresh.EstimateId);
        Assert.Equal(saved.TotalCents, fresh.OriginalCents);
        Assert.Equal(fresh.OriginalCents, fresh.CurrentCents);
        Assert.Empty(await service.QuotationsAsync(other));
    }

    [Fact]
    public async Task RevisionCommitsTheCurrentAmountAndHistoryTogether()
    {
        var quote = await CreateQuote();
        Assert.Equal(177_000, service.PreviewDiscount(quote, 100, "Customer request"));
        await service.ReviseQuotationAsync(quote.Id, 0, 100, "Customer request");
        await using var db = factory.CreateDbContext();
        var fresh = await db.Quotations.Include(q => q.Revisions).SingleAsync();
        var revision = Assert.Single(fresh.Revisions);
        Assert.Equal(187_000, fresh.OriginalCents);
        Assert.Equal(177_000, fresh.CurrentCents);
        Assert.Equal(1, revision.Number);
        Assert.Equal(fresh.OriginalCents, revision.PreviousCents);
        Assert.Equal(fresh.CurrentCents, revision.NewCents);
        Assert.Equal("Customer request", revision.Reason);
        Assert.NotEqual(default, revision.CreatedUtc);
    }

    [Fact]
    public async Task FailedSecondWriteRollsBackTheFirstWrite()
    {
        var quote = await CreateQuote();
        await service.ReviseQuotationAsync(quote.Id, 0, 100, "First revision");
        await using (var db = factory.CreateDbContext())
        {
            await db.Database.ExecuteSqlRawAsync("""
                CREATE TRIGGER RejectRevision BEFORE INSERT ON QuotationRevisions
                BEGIN SELECT RAISE(ABORT, 'Simulated history write failure'); END;
                """);
        }
        var failure = await Assert.ThrowsAsync<DbUpdateException>(() =>
            service.ReviseQuotationAsync(quote.Id, 1, 125, "Second revision"));
        Assert.Contains("Simulated history write failure", failure.InnerException!.Message);
        await using var freshDb = factory.CreateDbContext();
        var fresh = await freshDb.Quotations.Include(q => q.Revisions).SingleAsync();
        Assert.Equal(177_000, fresh.CurrentCents);
        Assert.Equal(1, fresh.RevisionNumber);
        Assert.Equal("First revision", Assert.Single(fresh.Revisions).Reason);
    }

    [Fact]
    public async Task QuotationRejectsMissingAndCrossProjectEstimates()
    {
        var estimate = await SaveEstimate();
        var other = await service.AddProjectAsync((await service.CustomersAsync()).Single().Id, "Other project");
        await Assert.ThrowsAsync<BusinessRuleException>(() => service.CreateQuotationAsync(other, estimate.Id));
        await Assert.ThrowsAsync<BusinessRuleException>(() => service.CreateQuotationAsync(project, estimate.Id + 1));
        await using var db = factory.CreateDbContext();
        Assert.Empty(await db.Quotations.ToListAsync());
    }

    [Fact]
    public async Task ReinitializationRetainsEstimatesQuotationsAndRevisionHistory()
    {
        var quote = await CreateQuote();
        await service.ReviseQuotationAsync(quote.Id, 0, 100, "Persist me");
        var reopened = CreateService(new Factory(Path.Combine(folder, "test.sqlite")));
        await reopened.InitializeAsync();
        var fresh = Assert.Single(await reopened.QuotationsAsync(project));
        Assert.Equal(quote.EstimateId, Assert.Single(await reopened.EstimatesAsync(project)).Id);
        Assert.Equal(quote.EstimateId, fresh.EstimateId);
        Assert.Equal(177_000, fresh.CurrentCents);
        Assert.Equal("Persist me", Assert.Single(fresh.Revisions).Reason);
    }

    [Fact]
    public async Task SampleWorkspaceAddsLinkedFictionalRecordsOnceWithoutChangingWorkshopData()
    {
        var sampleFactory = new Factory(Path.Combine(folder, "sample.sqlite"));
        var sampleService = CreateService(sampleFactory);
        await sampleService.InitializeAsync();
        var rules = new ProvisionalSteelRules();
        var sample = new SampleWorkspace(sampleFactory, new EstimateCalculator(rules), rules, TimeProvider.System);
        await sample.PopulateAsync();
        await sampleService.SetPriceAsync(1, 1234);
        await sample.PopulateAsync();

        var projects = await sampleService.ProjectsAsync();
        Assert.Equal(3, projects.Count);
        Assert.Equal(2, (await sampleService.CustomersAsync()).Count);
        var storefront = projects.Single(p => p.Name == "Bakery storefront");
        var estimate = Assert.Single(await sampleService.EstimatesAsync(storefront.Id));
        var quote = Assert.Single(await sampleService.QuotationsAsync(storefront.Id));
        Assert.Equal(estimate.Id, quote.EstimateId);
        Assert.Equal(estimate.TotalCents - 75_000, quote.CurrentCents);
        Assert.Equal(new[] { 1, 2 }, quote.Revisions.Select(r => r.Number));
        Assert.Equal(123_400, (await sampleService.MaterialsAsync()).Single(m => m.Id == 1).UnitPriceCents);
        Assert.Equal(95_000, estimate.Lines.Single(l => l.MaterialId == 1).UnitPriceCents);
        Assert.Single(await service.ProjectsAsync());
        Assert.Empty(await service.EstimatesAsync(project));
    }

    [Fact]
    public async Task PriceChangedAfterPreviewRequiresAReviewBeforeSaving()
    {
        var preview = await service.PreviewEstimateAsync(Input);
        await service.SetPriceAsync(1, 111);
        var rejected = await Assert.ThrowsAsync<BusinessRuleException>(() => service.SaveEstimateAsync(Input, preview));
        Assert.Contains("Preview", rejected.Message);
        Assert.Empty(await service.EstimatesAsync(project));
    }

    [Fact]
    public async Task InvalidOrStaleDiscountLeavesCommittedHistoryIntact()
    {
        var quote = await CreateQuote();
        await Assert.ThrowsAsync<BusinessRuleException>(() =>
            service.ReviseQuotationAsync(quote.Id, 0, 9999, "Too much"));
        await service.ReviseQuotationAsync(quote.Id, 0, 100, "First");
        await Assert.ThrowsAsync<BusinessRuleException>(() =>
            service.ReviseQuotationAsync(quote.Id, 0, 100, "Stale preview"));
        var fresh = Assert.Single(await service.QuotationsAsync(project));
        Assert.Equal(177_000, fresh.CurrentCents);
        Assert.Single(fresh.Revisions);
    }

    private async Task<Quotation> CreateQuote()
    {
        var estimate = await SaveEstimate();
        return await service.CreateQuotationAsync(project, estimate.Id);
    }

    private async Task<Estimate> SaveEstimate() =>
        await service.SaveEstimateAsync(Input, await service.PreviewEstimateAsync(Input));

    private static SteelService CreateService(Factory dbFactory)
    {
        var rules = new ProvisionalSteelRules();
        return new SteelService(dbFactory, new EstimateCalculator(rules), rules, TimeProvider.System);
    }

    private sealed class Factory(string path) : IDbContextFactory<SteelDb>
    {
        public SteelDb CreateDbContext() => new(new DbContextOptionsBuilder<SteelDb>()
            .UseSqlite(SteelDb.ConnectionString(path) + ";Pooling=False").Options);
    }
}
