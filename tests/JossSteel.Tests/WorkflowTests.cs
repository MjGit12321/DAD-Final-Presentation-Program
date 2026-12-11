using JossSteel.Application;
using JossSteel.Desktop.Export;
using JossSteel.Desktop.ViewModels;
using JossSteel.Domain;
using JossSteel.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace JossSteel.Tests;

public sealed partial class WorkflowTests : IAsyncLifetime
{
    private const long ExpectedEstimateCents = 959_215;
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
        var catalog = await service.MaterialsAsync();
        foreach (var (code, price) in new (string, decimal)[]
        {
            ("BOTTOM", 80), ("LOCK", 75), ("GUIDE-8FT", 250), ("SIDE-PLATE-13", 250),
            ("BARREL-PIPE-S20", 650), ("BARS-SQUARE-05", 450), ("ROLLER", 150), ("SPRING-I", 450)
        })
            await service.SetPriceAsync(catalog.Single(m => m.Code == code).Id, price);
        var customer = await service.AddCustomerAsync("Synthetic customer", "09123456789");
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
        var slatId = (await service.MaterialsAsync()).Single(m => m.Code == "SLAT-04-PLAIN").Id;
        await service.SetPriceAsync(slatId, 999);
        await using var db = factory.CreateDbContext();
        var fresh = await db.Estimates.Include(e => e.Lines).SingleAsync();
        Assert.Equal(saved.Id, fresh.Id);
        Assert.Equal(project, fresh.ProjectId);
        // A 2 m x 3 m opening uses 33 curtain slats, 8 cover slats, and two I springs
        // with four wheels. Each curtain slat is 2.97 m; cover slats remain 3 m.
        // PHP 8,438.32 materials + PHP 843.83 material markup + PHP 310 labor/expenses = PHP 9,592.15.
        Assert.Equal(ExpectedEstimateCents, fresh.TotalCents);
        Assert.Equal(84_383, fresh.MarkupCents);
        Assert.Equal(33, fresh.SlatCount);
        Assert.Equal(0.4m, fresh.SlatThicknessMillimetres);
        Assert.Equal("Silver", fresh.SlatColor);
        var slats = fresh.Lines.Single(l => l.Name.StartsWith("Slats — ", StringComparison.Ordinal));
        Assert.Equal(98.01m, slats.Quantity);
        Assert.Equal(313_632, slats.TotalCents);
        var cover = fresh.Lines.Single(l => l.Name.StartsWith("Cover slats — ", StringComparison.Ordinal));
        Assert.Equal(24m, cover.Quantity);
        Assert.Equal(76_800, cover.TotalCents);
        Assert.Equal(2, fresh.Lines.Count(l => l.MaterialId == slatId));
        Assert.All(fresh.Lines.Where(l => l.MaterialId == slatId), l => Assert.Equal(3_200, l.UnitPriceCents));
        var catalog = await service.MaterialsAsync();
        var expected = new (string Code, decimal Quantity, long Cents)[]
        {
            ("GUIDE-8FT", 2, 50_000), ("BOTTOM", 9.8m, 78_400), ("SIDE-PLATE-13", 2, 50_000),
            ("BARREL-PIPE-S20", 1, 65_000), ("BARS-SQUARE-05", 1, 45_000), ("ROLLER", 4, 60_000),
            ("SPRING-I", 2, 90_000), ("LOCK", 2, 15_000)
        };
        Assert.Equal(expected.Length + 2, fresh.Lines.Count);
        foreach (var (code, quantity, cents) in expected)
        {
            var materialId = catalog.Single(m => m.Code == code).Id;
            var line = fresh.Lines.Single(l => l.MaterialId == materialId);
            Assert.Equal(quantity, line.Quantity);
            Assert.Equal(cents, line.TotalCents);
        }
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
    public async Task EmptyTakeoffCannotBeReviewedOrQuoted()
    {
        var excluded = new ProvisionalSteelRules().StandardMaterials(2, 3).Select(r => r.Code).ToArray();
        var empty = Input with { Extras = [], Labor = 0, Expenses = 0, MarkupPercent = 0, ExcludedMaterialCodes = excluded };
        var rejection = await Assert.ThrowsAsync<BusinessRuleException>(() => service.PreviewEstimateAsync(empty));
        Assert.Contains("at least one material", rejection.Message);
        await using var db = factory.CreateDbContext();
        Assert.Empty(await db.Estimates.ToListAsync());

        // Also protect existing databases that already contain a finalized estimate without lines.
        var legacy = new Estimate { ProjectId = project, HeightMetres = 2, WidthMetres = 3, CreatedUtc = DateTime.UtcNow };
        db.Estimates.Add(legacy);
        await db.SaveChangesAsync();
        var rejectedQuote = await Assert.ThrowsAsync<BusinessRuleException>(() => service.CreateQuotationAsync(project, legacy.Id));
        Assert.Contains("no materials", rejectedQuote.Message);
        Assert.Empty(await db.Quotations.ToListAsync());
    }

    [Fact]
    public async Task QuoteInheritsSelectedEstimateAndLeavesOtherProjectUnchanged()
    {
        var saved = await SaveEstimate();
        var other = await service.AddProjectAsync((await service.CustomersAsync()).Single().Id, "Other project");
        var otherInput = Input with { ProjectId = other, Width = 4, ManualSpringCode = "SPRING-I" };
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
        Assert.Equal(quote.CurrentCents - 10_000, service.PreviewDiscount(quote, 100, "Customer request"));
        await service.ReviseQuotationAsync(quote.Id, 0, 100, "Customer request");
        await using var db = factory.CreateDbContext();
        var fresh = await db.Quotations.Include(q => q.Revisions).SingleAsync();
        var revision = Assert.Single(fresh.Revisions);
        Assert.Equal(quote.OriginalCents, fresh.OriginalCents);
        Assert.Equal(quote.CurrentCents - 10_000, fresh.CurrentCents);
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
        await service.SaveQuotationRemarksAsync(quote.Id, 1, QuotationStatuses.Revised, QuotationStatuses.Approved);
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
        Assert.Equal(quote.CurrentCents - 10_000, fresh.CurrentCents);
        Assert.Equal(1, fresh.RevisionNumber);
        Assert.Equal(QuotationStatuses.Approved, fresh.Remarks);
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
        Assert.Equal(quote.CurrentCents - 10_000, fresh.CurrentCents);
        Assert.Equal("Persist me", Assert.Single(fresh.Revisions).Reason);
    }

    [Fact]
    public async Task SameProjectRefreshPreservesDraftAndSwitchingProjectClearsIt()
    {
        var other = await service.AddProjectAsync((await service.CustomersAsync()).Single().Id, "Second job");
        var workspace = await OpenWorkspace();
        var estimates = workspace.Estimates;
        estimates.Height = "2";
        estimates.Width = "3";
        estimates.Labor = "300";
        estimates.Expenses = "10";
        estimates.Markup = "10";
        estimates.Quantity = "2";
        estimates.ExtraMaterial = workspace.Catalog.Materials.Single(m => m.Value.Code == "FOOTBOLT");
        await estimates.AddExtraCommand.ExecuteAsync(null);
        await estimates.PreviewEstimateCommand.ExecuteAsync(null);
        Assert.True(estimates.HasPreview);

        // ComboBox/ListBox may clear selection while replacing their item source.
        workspace.Projects.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(ProjectsViewModel.Projects))
                workspace.Projects.SelectedProject = null;
        };
        await workspace.ReloadCommand.ExecuteAsync(null);
        Assert.Equal(project, workspace.Projects.SelectedProject?.Value.Id);
        Assert.Equal("2", estimates.Height);
        Assert.Equal("3", estimates.Width);
        Assert.Equal("300", estimates.Labor);
        Assert.Equal("10", estimates.Expenses);
        Assert.Equal("10", estimates.Markup);
        Assert.Single(estimates.ExtraDescriptions);
        Assert.True(estimates.HasPreview);

        workspace.Projects.SelectedProject = workspace.Projects.Projects.Single(p => p.Value.Id == other);
        Assert.Equal("", estimates.Height);
        Assert.Equal("", estimates.Width);
        Assert.Equal("0", estimates.Labor);
        Assert.Equal("0", estimates.Expenses);
        Assert.Equal("10", estimates.Markup);
        Assert.Equal("1", estimates.Quantity);
        Assert.Null(estimates.ExtraMaterial);
        Assert.Empty(estimates.ExtraDescriptions);
        Assert.False(estimates.HasPreview);
    }

    [Fact]
    public async Task RefreshPreservesSameQuotationDraftAndSwitchingQuotesClearsIt()
    {
        var first = await CreateQuote();
        var second = await service.CreateQuotationAsync(project, first.EstimateId);
        var workspace = await OpenWorkspace();
        var quotes = workspace.Quotations;
        quotes.SelectedQuotation = quotes.Quotations.Single(q => q.Value.Id == first.Id);
        quotes.Discount = "100";
        quotes.Reason = "Customer request";
        await quotes.PreviewDiscountCommand.ExecuteAsync(null);
        Assert.NotEmpty(quotes.DiscountPreview);

        quotes.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(QuotationsViewModel.Quotations))
                quotes.SelectedQuotation = null;
        };
        await workspace.Projects.OpenProjectCommand.ExecuteAsync(null);
        Assert.Equal(first.Id, quotes.SelectedQuotation?.Value.Id);
        Assert.Equal("100", quotes.Discount);
        Assert.Equal("Customer request", quotes.Reason);
        Assert.NotEmpty(quotes.DiscountPreview);

        await service.ReviseQuotationAsync(first.Id, 0, 50, "External revision");
        await workspace.ReloadCommand.ExecuteAsync(null);
        Assert.Equal(first.Id, quotes.SelectedQuotation?.Value.Id);
        Assert.True(quotes.SelectedRecord?.IsCurrent);
        Assert.Equal(1, quotes.SelectedRecord?.Version);
        Assert.Equal("100", quotes.Discount);
        Assert.Empty(quotes.DiscountPreview);

        quotes.SelectedQuotation = quotes.Quotations.Single(q => q.Value.Id == second.Id);
        Assert.Empty(quotes.Discount);
        Assert.Empty(quotes.Reason);
        Assert.Empty(quotes.DiscountPreview);
    }

    [Fact]
    public async Task DatabaseRejectsAnOrphanQuotationAtTheForeignKey()
    {
        await using var db = factory.CreateDbContext();
        db.Quotations.Add(new Quotation { EstimateId = 999_999, OriginalCents = 100, CurrentCents = 100 });
        var failure = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.Equal(787, Assert.IsType<Microsoft.Data.Sqlite.SqliteException>(failure.InnerException).SqliteExtendedErrorCode);
        await using var fresh = factory.CreateDbContext();
        Assert.Empty(await fresh.Quotations.ToListAsync());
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
        var slatId = (await sampleService.MaterialsAsync()).Single(m => m.Code == "SLAT-04-PLAIN").Id;
        await sampleService.SetPriceAsync(slatId, 1234);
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
        Assert.Equal(123_400, (await sampleService.MaterialsAsync()).Single(m => m.Id == slatId).UnitPriceCents);
        var slatLines = estimate.Lines.Where(l => l.MaterialId == slatId).ToArray();
        Assert.Equal(2, slatLines.Length);
        Assert.All(slatLines, l => Assert.Equal(3_200, l.UnitPriceCents));
        Assert.Single(await service.ProjectsAsync());
        Assert.Empty(await service.EstimatesAsync(project));
    }

    [Fact]
    public async Task PriceChangedAfterPreviewRequiresAReviewBeforeSaving()
    {
        var preview = await service.PreviewEstimateAsync(Input);
        var slatId = (await service.MaterialsAsync()).Single(m => m.Code == "SLAT-04-PLAIN").Id;
        await service.SetPriceAsync(slatId, 111);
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
        Assert.Equal(quote.CurrentCents - 10_000, fresh.CurrentCents);
        Assert.Single(fresh.Revisions);
    }

    [Fact]
    public async Task DashboardCountsAllProjectsAndUnquotedEstimatesAndRefreshesAfterCreatingQuote()
    {
        var quote = await CreateQuote();
        await service.ReviseQuotationAsync(quote.Id, 0, 10, "Dashboard fixture");
        var other = await service.AddProjectAsync((await service.CustomersAsync()).Single().Id, "Second project");
        var input = Input with { ProjectId = other };
        await service.SaveEstimateAsync(input, await service.PreviewEstimateAsync(input));
        var workspace = await OpenWorkspace();
        Assert.True(workspace.IsNewQuotation);
        Assert.Equal(2, workspace.TotalProjects);
        Assert.Equal(1, workspace.TotalQuotations);
        Assert.Equal(1, workspace.PendingEstimates);
        Assert.Equal("Revised", Assert.Single(workspace.RecentQuotations).Status);

        workspace.Projects.SelectedProject = workspace.Projects.Projects.Single(p => p.Value.Id == other);
        await workspace.Projects.OpenProjectCommand.ExecuteAsync(null);
        await workspace.Quotations.CreateQuotationCommand.ExecuteAsync(null);
        Assert.Equal(2, workspace.TotalQuotations);
        Assert.Equal(0, workspace.PendingEstimates);
        Assert.Equal("Second project", workspace.RecentQuotations[0].Project);
        Assert.Equal("Saved", workspace.RecentQuotations[0].Status);
    }

    [Fact]
    public async Task EmptyDashboardShowsZeroCountsAndNewQuotationStartsWithProjects()
    {
        var workspace = await OpenWorkspace();
        Assert.Equal(0, workspace.TotalQuotations);
        Assert.False(workspace.HasRecentQuotations);
        workspace.Projects.SelectedProject = null;
        workspace.NewQuotationCommand.Execute(null);
        Assert.True(workspace.IsProjects);
        workspace.Projects.SelectedProject = workspace.Projects.Projects.Single();
        workspace.NewQuotationCommand.Execute(null);
        Assert.True(workspace.IsNewQuotation);
    }

    [Fact]
    public async Task DashboardNewQuotationStartsFreshWithoutRevisingAnExistingQuote()
    {
        var existing = await CreateQuote();
        var workspace = await OpenWorkspace();
        await workspace.Quotations.OpenSelectedRecordCommand.ExecuteAsync(null);
        Assert.Contains("Editing quotation", workspace.Estimates.WorkflowStatus);
        Assert.Equal("2", workspace.Estimates.Height);

        workspace.ActiveTab = 0;
        workspace.NewQuotationCommand.Execute(null);
        Assert.True(workspace.IsNewQuotation);
        Assert.Empty(workspace.Estimates.Height);
        Assert.Empty(workspace.Estimates.Width);
        Assert.Equal("New quotation", workspace.Estimates.WorkflowStatus);
        workspace.Estimates.Height = "2";
        workspace.Estimates.Width = "3";
        await workspace.Estimates.ReviewQuotationCommand.ExecuteAsync(null);
        Assert.True(workspace.Estimates.CanFinalize, workspace.Status);
        await workspace.Estimates.FinalizeQuotationCommand.ExecuteAsync(null);

        var quotes = await service.QuotationsAsync(project);
        Assert.Equal(2, quotes.Count);
        var unchanged = quotes.Single(q => q.Id == existing.Id);
        Assert.Equal(existing.EstimateId, unchanged.EstimateId);
        Assert.Equal(existing.CurrentCents, unchanged.CurrentCents);
        Assert.Empty(unchanged.Revisions);
    }

    [Theory]
    [InlineData(0.4, "Silver", 3200)]
    [InlineData(0.4, "Blue", 3300)]
    [InlineData(0.4, "Beige", 3300)]
    [InlineData(0.5, "Silver", 4200)]
    [InlineData(0.5, "Blue", 4300)]
    [InlineData(0.5, "Beige", 4300)]
    public async Task SlatOptionsUseRoundedCountAndPerMetrePrice(double thickness, string color, long price)
    {
        var input = Input with { Height = 2.4m, SlatThicknessMillimetres = (decimal)thickness, SlatColor = color };
        var saved = await service.SaveEstimateAsync(input, await service.PreviewEstimateAsync(input));
        var fresh = Assert.Single(await service.EstimatesAsync(project));
        Assert.Equal(saved.Id, fresh.Id);
        Assert.Equal(39, fresh.SlatCount);
        Assert.Equal((decimal)thickness, fresh.SlatThicknessMillimetres);
        Assert.Equal(color, fresh.SlatColor);
        Assert.Equal(color != "Silver", fresh.SlatsColored);
        var slats = fresh.Lines.Single(l => l.Name.StartsWith("Slats — ", StringComparison.Ordinal));
        var cover = fresh.Lines.Single(l => l.Name.StartsWith("Cover slats — ", StringComparison.Ordinal));
        Assert.Equal(115.83m, slats.Quantity);
        Assert.Equal("m", slats.Unit);
        Assert.Equal(price, slats.UnitPriceCents);
        Assert.Equal((long)(115.83m * price), slats.TotalCents);
        Assert.Contains(color, slats.Name);
        Assert.Equal(24m, cover.Quantity);
        Assert.Equal(24 * price, cover.TotalCents);
    }

    [Theory]
    [InlineData(2.480, 40)]
    [InlineData(2.481, 41)]
    [InlineData(0.100, 2)]
    public void SlatCountRoundsOnlyIncompleteSlatsUp(double height, int count) =>
        Assert.Equal(count, RollUpCurtain.SlatCount((decimal)height));

    [Fact]
    public async Task InvalidColorAndChangedColorAfterPreviewCannotBeSaved()
    {
        var preview = await service.PreviewEstimateAsync(Input);
        await Assert.ThrowsAsync<BusinessRuleException>(() => service.PreviewEstimateAsync(Input with { SlatColor = "Red" }));
        await Assert.ThrowsAsync<BusinessRuleException>(() => service.SaveEstimateAsync(Input with { SlatColor = "Blue" }, preview));
        var blue = Input with { SlatColor = "Blue" };
        var bluePreview = await service.PreviewEstimateAsync(blue);
        await Assert.ThrowsAsync<BusinessRuleException>(() => service.SaveEstimateAsync(blue with { SlatColor = "Beige" }, bluePreview));
        Assert.Empty(await service.EstimatesAsync(project));
    }

    [Fact]
    public async Task CustomerContactsPersistAndInvalidEmailDoesNotCreateCustomer()
    {
        var id = await service.AddCustomerAsync("Contact customer", "+63 912 345 6789", "customer@example.com");
        var reopened = CreateService(new Factory(Path.Combine(folder, "test.sqlite")));
        var customer = (await reopened.CustomersAsync()).Single(c => c.Id == id);
        Assert.Equal("+63 912 345 6789", customer.PhoneNumber);
        Assert.Equal("customer@example.com", customer.Email);
        await Assert.ThrowsAsync<BusinessRuleException>(() => service.AddCustomerAsync("Rejected", "09123456789", "invalid email"));
        Assert.DoesNotContain(await service.CustomersAsync(), c => c.Name == "Rejected");
    }

    [Fact]
    public async Task ProjectActionsOpenTheSelectedProjectsQuotationScreens()
    {
        await CreateQuote();
        var workspace = await OpenWorkspace();
        Assert.True(workspace.IsNewQuotation);
        Assert.Single(workspace.Quotations.Quotations);
        await workspace.Projects.ViewQuotationsCommand.ExecuteAsync(null);
        Assert.True(workspace.IsQuotations);
        Assert.Single(workspace.Quotations.Quotations);
        workspace.Projects.SelectedProject = null;
        await workspace.Projects.OpenProjectCommand.ExecuteAsync(null);
        Assert.True(workspace.IsQuotations);
        Assert.Equal("Select a project.", workspace.Status);
    }

    [Fact]
    public async Task ExistingDatabaseUpgradePreservesRecordsAndCustomMaterialIds()
    {
        var legacyFactory = new Factory(Path.Combine(folder, "legacy.sqlite"));
        await using (var db = legacyFactory.CreateDbContext())
        {
            await db.GetService<IMigrator>().MigrateAsync("20261203011208_InitialCreate");
            await db.Database.ExecuteSqlRawAsync("""
                INSERT INTO Customers (Name) VALUES ('Existing customer');
                INSERT INTO Projects (CustomerId, Name) VALUES (1, 'Existing project');
                INSERT INTO Materials (Code, Name, Unit, UnitPriceCents)
                    VALUES ('CUSTOM-EXTRA', 'Existing custom material', 'pc', 900);
                INSERT INTO Estimates (ProjectId, HeightMetres, WidthMetres, LaborCents, ExpensesCents,
                    MarkupPercent, MarkupCents, TotalCents, RuleSet, CreatedUtc)
                    VALUES (1, '2', '3', 0, 0, '0', 0, 12345, 'Provisional demo v1', '2026-12-07 00:00:00');
                """);
        }
        var upgraded = CreateService(legacyFactory);
        await upgraded.InitializeAsync();
        await upgraded.InitializeAsync();
        var customer = Assert.Single(await upgraded.CustomersAsync());
        Assert.Equal("Existing customer", customer.Name);
        Assert.Equal("", customer.PhoneNumber);
        Assert.Equal("", customer.Email);
        var estimate = Assert.Single(await upgraded.EstimatesAsync(1));
        Assert.Equal(12345, estimate.TotalCents);
        Assert.Null(estimate.SlatCount);
        Assert.Null(estimate.SlatColor);
        var materials = await upgraded.MaterialsAsync();
        Assert.Equal("CUSTOM-EXTRA", materials.Single(m => m.Id == 6).Code);
        Assert.Equal(4, materials.Count(m => m.Code.StartsWith("SLAT-")));
        Assert.Equal(3200, materials.Single(m => m.Code == "SLAT-04-PLAIN").UnitPriceCents);
    }

    private async Task<MainViewModel> OpenWorkspace()
    {
        var rules = new ProvisionalSteelRules();
        var workspace = new MainViewModel(service, new DatabaseLocation(Path.Combine(folder, "test.sqlite"), false),
            new SampleWorkspace(factory, new EstimateCalculator(rules), rules, TimeProvider.System));
        await workspace.ReloadCommand.ExecuteAsync(null);
        Assert.True(workspace.Ready);
        workspace.Projects.SelectedProject = workspace.Projects.Projects.Single(p => p.Value.Id == project);
        await workspace.Projects.OpenProjectCommand.ExecuteAsync(null);
        return workspace;
    }

    [Fact]
    public async Task RevisedPriceRequiresFreshApproval()
    {
        var quote = await CreateQuote();
        await service.SaveQuotationRemarksAsync(quote.Id, 0, "", QuotationStatuses.Approved);
        await service.ReviseQuotationAsync(quote.Id, 0, 100, "Customer discount");
        var revised = Assert.Single(await service.QuotationsAsync(project));
        Assert.Equal(QuotationStatuses.Revised, revised.Remarks);
        Assert.Equal(quote.CurrentCents - 10_000, revised.CurrentCents);
        Assert.Single(revised.Revisions);
    }

    [Fact]
    public async Task StaleDashboardStatusUpdateCannotApproveARevisedQuote()
    {
        var quote = await CreateQuote();
        await service.ReviseQuotationAsync(quote.Id, 0, 100, "Later revision");
        await Assert.ThrowsAsync<BusinessRuleException>(() =>
            service.SaveQuotationRemarksAsync(quote.Id, 0, "", QuotationStatuses.Approved));
        var current = Assert.Single(await service.QuotationsAsync(project));
        Assert.NotEqual(QuotationStatuses.Approved, current.Remarks);
        await service.SaveQuotationRemarksAsync(quote.Id, 1, current.Remarks, QuotationStatuses.Approved);
        Assert.Equal(QuotationStatuses.Approved, Assert.Single(await service.QuotationsAsync(project)).Remarks);
    }

    [Fact]
    public async Task EditingApprovedQuotationRequestsFreshApprovalAndKeepsHistory()
    {
        var quote = await CreateQuote();
        await service.SaveQuotationRemarksAsync(quote.Id, 0, "", QuotationStatuses.Approved);
        var workspace = await OpenWorkspace();
        await workspace.Quotations.OpenSelectedRecordCommand.ExecuteAsync(null);
        workspace.Estimates.Labor = "310";
        workspace.Estimates.ChangeReason = "Updated labor";
        await workspace.Estimates.ReviewQuotationCommand.ExecuteAsync(null);
        Assert.True(workspace.Estimates.CanFinalize, workspace.Status);
        await workspace.Estimates.FinalizeQuotationCommand.ExecuteAsync(null);
        var revised = Assert.Single(await service.QuotationsAsync(project));
        Assert.Equal(QuotationStatuses.Revised, revised.Remarks);
        Assert.NotEqual(quote.EstimateId, revised.EstimateId);
        var revision = Assert.Single(revised.Revisions);
        Assert.Equal("Edit", revision.Kind);
        Assert.Equal(quote.EstimateId, revision.PreviousEstimateId);
        Assert.Equal(revised.EstimateId, revision.NewEstimateId);
        Assert.Equal(0, (await service.DashboardAsync()).PendingEstimates);
    }

    [Fact]
    public async Task DashboardQueryCountStaysBoundedWithMoreProjects()
    {
        var customer = Assert.Single(await service.CustomersAsync());
        for (var index = 0; index < 50; index++)
            await service.AddProjectAsync(customer.Id, $"QA project {index}");
        var commands = new ReadCounter();
        var instrumented = CreateService(new Factory(Path.Combine(folder, "test.sqlite"), commands));
        var totals = await instrumented.DashboardAsync();
        Assert.Equal(51, totals.Projects);
        Assert.Equal(0, totals.Quotations);
        Assert.Empty(totals.Recent);
        Assert.Equal(4, commands.Reads);
    }

    [Fact]
    public async Task FailedQuotationEditKeepsTheApprovedQuoteAndDoesNotAddAnEstimate()
    {
        var original = await CreateQuote();
        await service.SaveQuotationRemarksAsync(original.Id, 0, "", QuotationStatuses.Approved);
        var workspace = await OpenWorkspace();
        await workspace.Quotations.OpenSelectedRecordCommand.ExecuteAsync(null);
        workspace.Estimates.ChangeReason = "QA changed costs";
        workspace.Estimates.Labor = "325";
        await workspace.Estimates.ReviewQuotationCommand.ExecuteAsync(null);
        Assert.True(workspace.Estimates.CanFinalize, workspace.Status);
        await using (var db = factory.CreateDbContext())
            await db.Database.ExecuteSqlRawAsync("""
                CREATE TRIGGER RejectEditedRevision BEFORE INSERT ON QuotationRevisions
                BEGIN SELECT RAISE(ABORT, 'Simulated inability to save edit history'); END;
                """);
        await workspace.Estimates.FinalizeQuotationCommand.ExecuteAsync(null);
        Assert.True(workspace.StatusIsError);
        Assert.True(workspace.Estimates.CanFinalize);
        var fresh = Assert.Single(await service.QuotationsAsync(project));
        Assert.Equal(original.EstimateId, fresh.EstimateId);
        Assert.Equal(original.CurrentCents, fresh.CurrentCents);
        Assert.Equal(QuotationStatuses.Approved, fresh.Remarks);
        Assert.Empty(fresh.Revisions);
        Assert.Equal(original.EstimateId, Assert.Single(await service.EstimatesAsync(project)).Id);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"Rows\":null,\"ExcludedCodes\":null}")]
    [InlineData("{\"Rows\":[null],\"ExcludedCodes\":[]}")]
    public async Task IncompleteSavedDraftShowsAnErrorRatherThanCrashing(string json)
    {
        var store = new SqliteSteelStore(factory);
        var draft = await store.SaveDraftAsync(project, null, 0, json, DateTime.UtcNow);
        var workspace = await OpenWorkspace();
        Assert.Equal(draft.Id, workspace.Quotations.SelectedRecord?.Estimate?.Id);
        await workspace.Quotations.OpenSelectedRecordCommand.ExecuteAsync(null);
        Assert.Contains("saved draft could not be read", workspace.Status);
        Assert.True(workspace.StatusIsError);
        Assert.Equal(draft.Id, Assert.Single(await service.EstimatesAsync(project)).Id);
    }

    [Fact]
    public async Task DuplicateCatalogEntryDoesNotAllocateAnotherMaterial()
    {
        var first = await service.AddMaterialInCategoryAsync("QA Parts", "Latch", "pc", 100);
        await Assert.ThrowsAsync<BusinessRuleException>(() =>
            service.AddMaterialInCategoryAsync("qa parts", " latch ", "PC", 130));
        var entry = Assert.Single(await service.MaterialsAsync(), m => m.CategoryCode == "QA-PARTS");
        Assert.Equal(first, entry.Id);
        Assert.Equal("QA-PARTS-001", entry.Code);
        Assert.Equal(10_000, entry.UnitPriceCents);
    }

    [Fact]
    public async Task MissingAndOutOfRangeInputsAreRejectedBeforeWrites()
    {
        await Assert.ThrowsAsync<BusinessRuleException>(() => service.AddCustomerAsync(" "));
        await Assert.ThrowsAsync<BusinessRuleException>(() => service.AddCustomerAsync("Name", "++()"));
        await Assert.ThrowsAsync<BusinessRuleException>(() => service.AddProjectAsync(project, "Name", new string('x', 251)));
        await Assert.ThrowsAsync<BusinessRuleException>(() => service.AddProjectAsync(int.MaxValue, "Name"));
        await Assert.ThrowsAsync<BusinessRuleException>(() => service.SetPriceAsync(1, -1));
        await Assert.ThrowsAsync<BusinessRuleException>(() => service.SetPriceAsync(1, 1.001m));
        await Assert.ThrowsAsync<BusinessRuleException>(() => service.PreviewEstimateAsync(Input with { MarkupPercent = 100.01m }));
        await Assert.ThrowsAsync<BusinessRuleException>(() => service.PreviewEstimateAsync(Input with { Height = 2.0001m }));
        await Assert.ThrowsAsync<BusinessRuleException>(() => service.PreviewEstimateAsync(Input with { Extras = [new ExtraMaterial(int.MaxValue, 1)] }));
        Assert.Single(await service.CustomersAsync());
        Assert.Single(await service.ProjectsAsync());
        Assert.Empty(await service.EstimatesAsync(project));
    }

    [Fact]
    public async Task UnavailableDatabaseCanBeRetriedAfterThePathIsRepaired()
    {
        var path = Path.Combine(folder, "blocked.sqlite");
        Directory.CreateDirectory(path);
        var blockedFactory = new Factory(path);
        var rules = new ProvisionalSteelRules();
        var workspace = new MainViewModel(CreateService(blockedFactory), new DatabaseLocation(path, false),
            new SampleWorkspace(blockedFactory, new EstimateCalculator(rules), rules, TimeProvider.System));
        await workspace.ReloadCommand.ExecuteAsync(null);
        Assert.False(workspace.Ready);
        Assert.False(workspace.Busy);
        Assert.True(workspace.StatusIsError);
        Assert.Contains("Cannot open the database", workspace.Status);
        Directory.Delete(path);
        await workspace.ReloadCommand.ExecuteAsync(null);
        Assert.True(workspace.Ready, workspace.Status);
        Assert.False(workspace.StatusIsError);
    }

    [Fact]
    public void QuotationProducesPdfAndPngPreviewWithLongFields()
    {
        var doc = new CustomerQuotationDocument("Q-2026-001", "Dec 9, 2026", 1, new string('X', 120),
            "+63 900 000 0000", "sample@example.test", "QA project", "3 m wide × 2 m high",
            [new("Slats — 0.4 mm", "99 m")], 123_456, "Dec 16, 2026", "QA quotation",
            new string('A', 250), "Test company");
        var rendered = CustomerQuotationPdf.RenderWithPreview(doc);
        Assert.StartsWith("%PDF-", System.Text.Encoding.ASCII.GetString(rendered.PdfBytes, 0, 5));
        Assert.Equal(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }, Assert.Single(rendered.PreviewPages)[..8]);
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
        return new SteelService(new SqliteSteelStore(dbFactory), new EstimateCalculator(rules), rules, TimeProvider.System);
    }

    private sealed class Factory(string path, DbCommandInterceptor? interceptor = null) : IDbContextFactory<SteelDb>
    {
        public SteelDb CreateDbContext()
        {
            var options = new DbContextOptionsBuilder<SteelDb>()
                .UseSqlite(SteelDb.ConnectionString(path) + ";Pooling=False");
            if (interceptor is not null)
                options.AddInterceptors(interceptor);
            return new SteelDb(options.Options);
        }
    }

    private sealed class ReadCounter : DbCommandInterceptor
    {
        public int Reads { get; private set; }

        public override ValueTask<InterceptionResult<System.Data.Common.DbDataReader>> ReaderExecutingAsync(
            System.Data.Common.DbCommand command, CommandEventData eventData,
            InterceptionResult<System.Data.Common.DbDataReader> result, CancellationToken cancellationToken = default)
        {
            Reads++;
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }
}
