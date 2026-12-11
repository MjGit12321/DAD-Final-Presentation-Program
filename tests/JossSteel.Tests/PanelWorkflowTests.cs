using System.Text.Json;
using JossSteel.Application;
using JossSteel.Desktop.Export;
using JossSteel.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace JossSteel.Tests;

public sealed partial class WorkflowTests
{
    private EstimateInput PanelInput(decimal width, decimal height = 2m) =>
        new(project, height, width, 0, 0, 0, []);

    private EstimateInput Opening(params EstimateInput[] panels) =>
        new(project, panels.Max(p => p.Height), panels.Sum(p => p.Width), 300, 10, 10, [], Panels: panels);

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public async Task MultiPanelTakeoffPoolsCutsAndKeepsMaterialOnlyMarkup(int count)
    {
        var input = Opening(Enumerable.Range(0, count).Select(_ => PanelInput(1.5m)).ToArray());
        var catalog = await service.MaterialsAsync();
        var saved = await service.SaveEstimateAsync(input, await service.PreviewEstimateAsync(input));
        EstimateLine ByCode(string code) => Assert.Single(saved.Lines, l => l.MaterialId == catalog.Single(m => m.Code == code).Id);
        Assert.Equal(count, saved.PanelCount);
        for (var number = 1; number <= count; number++)
        {
            var rows = saved.Lines.Where(l => l.PanelNumber == number).ToArray();
            Assert.Equal(48.51m, Assert.Single(rows, l => l.Name.StartsWith("Slats —")).Quantity);
            Assert.Equal(12m, Assert.Single(rows, l => l.Name.StartsWith("Cover slats —")).Quantity);
            Assert.Equal(1m, Assert.Single(rows, l => l.MaterialId == catalog.Single(m => m.Code == "SPRING-I").Id).Quantity);
            Assert.Equal(3m, Assert.Single(rows, l => l.MaterialId == catalog.Single(m => m.Code == "ROLLER").Id).Quantity);
        }
        Assert.Equal((decimal)Math.Ceiling(count / 4m), ByCode("BARREL-PIPE-S20").Quantity);
        Assert.Equal((decimal)Math.Ceiling(count / 2m), ByCode("BARS-SQUARE-05").Quantity);
        Assert.True(ByCode("BARREL-PIPE-S20").IsStockPurchase);
        foreach (var code in new[] { "CENTER-GUIDE-8FT", "CENTER-PLATE-13", "FOOTBOLT" })
            Assert.Equal(count - 1m, ByCode(code).Quantity);
        Assert.Equal(2m, saved.Lines.Where(l => l.MaterialId == catalog.Single(m => m.Code == "GUIDE-8FT").Id).Sum(l => l.Quantity));
        var materialTotal = saved.Lines.Sum(l => l.TotalCents);
        Assert.Equal(Money.RoundCents(materialTotal * 0.1m), saved.MarkupCents);
        Assert.Equal(materialTotal + saved.MarkupCents + 31_000, saved.TotalCents);
    }

    [Fact]
    public async Task AddedAngleBarAutomaticallyPoolsSixMetreCutsAcrossPanels()
    {
        var id = await service.AddMaterialInCategoryAsync("BARS", "Angle bar QA", "pc", 600);
        var catalog = await service.MaterialsAsync();
        Assert.True(BarrelStockPlanner.IsStock(catalog.Single(m => m.Id == id)));
        var panel = PanelInput(1.5m) with { Extras = [new(id, 2, 1.5m)] };
        var estimate = await service.PreviewEstimateAsync(Opening(panel, panel));
        var line = Assert.Single(estimate.Lines, l => l.MaterialId == id);
        Assert.Equal(1m, line.Quantity);
        Assert.Equal(60_000, line.TotalCents);
        Assert.True(line.IsStockPurchase);
    }

    [Fact]
    public async Task PanelPriceAllocationUsesSavedCostsAndPreservesDiscountedTotal()
    {
        var input = Opening(PanelInput(2), PanelInput(3));
        var estimate = await service.SaveEstimateAsync(input, await service.PreviewEstimateAsync(input));
        var catalog = await service.MaterialsAsync();
        var total = estimate.TotalCents - 10_001;
        var prices = PanelQuotationPricing.Allocate(estimate, total, catalog);
        Assert.Equal(total, prices.Sum());
        Assert.True(prices[1] > prices[0]);
        var changedPrices = catalog.Select(m => new Material
        {
            Id = m.Id, Code = m.Code, CategoryCode = m.CategoryCode, Name = m.Name, Unit = m.Unit,
            IsSixMetreStock = m.IsSixMetreStock, UnitPriceCents = 999_999
        }).ToArray();
        Assert.Equal(prices.ToArray(), PanelQuotationPricing.Allocate(estimate, total, changedPrices).ToArray());
        var document = new CustomerQuotationDocument("QA", "Dec 11, 2026", 0, "QA customer", "09123456789", "qa@example.test",
            "QA project", PanelMaterials.QuotationDescription(estimate),
            PanelMaterials.QuotationPanelDescriptions(estimate).Select((text, i) => new CustomerQuotationMaterial(text, "1", prices[i])).ToArray(),
            total, "Dec 18, 2026", "QA panels");
        var result = CustomerQuotationPdf.RenderWithPreview(document);
        Assert.Single(result.PreviewPages);
        Assert.StartsWith("%PDF-", System.Text.Encoding.ASCII.GetString(result.PdfBytes, 0, 5));
    }

    [Fact]
    public async Task MatrixSpringCanBeOverriddenAndWheelQuantityFollowsTheChoice()
    {
        var workspace = await OpenWorkspace();
        var draft = workspace.Estimates;
        draft.Height = "2"; draft.Width = "3";
        Assert.Equal("SPRING-I", draft.SpringChoice?.Code);
        Assert.Equal(2, draft.SpringQuantity);
        draft.SpringChoice = SpringMatrix.Specifications.Single(s => s.Code == "SPRING-E");
        Assert.Equal(2, draft.SpringQuantity);
        draft.SpringQuantity = 1;
        Assert.Equal("1", draft.BarrelRows.Single(r => r.Code == "SPRING").Quantity);
        Assert.Equal("3", draft.BarrelRows.Single(r => r.Code == "ROLLER").Quantity);
        var input = Input with { ManualSpringCode = "SPRING-E", SpringCount = 1 };
        var estimate = await service.SaveEstimateAsync(input, await service.PreviewEstimateAsync(input));
        var materialId = (await service.MaterialsAsync()).Single(m => m.Code == "SPRING-E").Id;
        Assert.Equal(1m, Assert.Single(estimate.Lines, l => l.MaterialId == materialId).Quantity);
        Assert.Equal("SPRING-E", Assert.Single(JsonSerializer.Deserialize<EstimateInput[]>(estimate.PanelsJson)!).ManualSpringCode);
    }

    [Fact]
    public async Task TwoPanelsBalanceWidthsButThreePanelsRemainIndependent()
    {
        var workspace = await OpenWorkspace();
        var draft = workspace.Estimates;
        draft.Height = "2"; draft.Width = "3"; draft.PanelCount = 2;
        draft.PanelEditors[0].Draft.Width = "1.2";
        Assert.Equal("1.8", draft.PanelEditors[1].Draft.Width);
        draft.PanelEditors[0].Draft.Height = "2.6";
        Assert.Equal("2", draft.PanelEditors[1].Draft.Height);
        Assert.False(draft.HasPanelWidthNotice);
        draft.PanelCount = 3;
        draft.PanelEditors[0].Draft.Width = "1.2";
        Assert.Equal("1", draft.PanelEditors[1].Draft.Width);
        Assert.Equal("1", draft.PanelEditors[2].Draft.Width);
        Assert.True(draft.HasPanelWidthNotice);
        await draft.ReviewQuotationCommand.ExecuteAsync(null);
        Assert.True(workspace.StatusIsError);
        draft.PanelEditors[2].Draft.Width = "0.8";
        Assert.False(draft.HasPanelWidthNotice);
        await draft.ReviewQuotationCommand.ExecuteAsync(null);
        Assert.False(workspace.StatusIsError, workspace.Status);
        Assert.True(draft.CanFinalize);
    }

    [Fact]
    public async Task MissingPhoneNumberIsRejectedWithoutCreatingACustomer()
    {
        await Assert.ThrowsAsync<BusinessRuleException>(() => service.AddCustomerAsync("Missing phone", " ", "qa@example.test"));
        Assert.DoesNotContain(await service.CustomersAsync(), c => c.Name == "Missing phone");
    }

    [Fact]
    public async Task ConfirmedWorkshopPriceUpgradePreservesSavedQuotationAmounts()
    {
        var quote = await CreateQuote();
        var original = Assert.Single(await service.EstimatesAsync(project));
        await using (var db = factory.CreateDbContext())
            await db.GetService<IMigrator>().MigrateAsync("20261210001900_SixMetreStockMaterials");
        await service.InitializeAsync();
        var catalog = await service.MaterialsAsync();
        foreach (var (code, price) in new (string, long)[]
        {
            ("FOOTBOLT", 4500), ("GUIDE-8FT", 24400), ("CENTER-GUIDE-8FT", 48800),
            ("SPRING-A", 40800), ("SPRING-E", 40800), ("SPRING-I", 40800),
            ("BARS-SQUARE-05", 14000), ("BARREL-PIPE-S20", 66000), ("ROLLER", 4200),
            ("SIDE-PLATE-13", 28400), ("SIDE-PLATE-14", 28400),
            ("CENTER-PLATE-13", 28400), ("CENTER-PLATE-14", 28400)
        })
        {
            var material = Assert.Single(catalog, m => m.Code == code);
            Assert.Equal(price, material.UnitPriceCents);
            Assert.False(material.IsPlaceholderPrice);
        }
        Assert.Equal(original.TotalCents, Assert.Single(await service.EstimatesAsync(project)).TotalCents);
        Assert.Equal(quote.CurrentCents, Assert.Single(await service.QuotationsAsync(project)).CurrentCents);
        var workspace = await OpenWorkspace();
        Assert.DoesNotContain(workspace.Catalog.Materials, m => m.Value.Code == "LOCK");
        Assert.Contains(workspace.Catalog.Materials, m => m.Value.Code == "FOOTBOLT");
    }

    [Fact]
    public async Task UnequalPanelWidthTotalCannotBeSaved()
    {
        var input = Opening(PanelInput(1), PanelInput(2)) with { Width = 4 };
        await Assert.ThrowsAsync<BusinessRuleException>(() => service.PreviewEstimateAsync(input));
        Assert.Empty(await service.EstimatesAsync(project));
    }
}

public sealed class PanelRulesTests
{
    [Theory]
    [InlineData(1.5, 1)]
    [InlineData(3, 2)]
    [InlineData(4, 3)]
    public void SixMetrePurchasesRespectIndividualCutFit(double cut, int expectedPieces)
    {
        var angle = new Material { Id = 100, Code = "BARS-001", CategoryCode = "BARS", Name = "Angle bar", Unit = "pc" };
        var panel = new EstimateInput(1, 2, (decimal)cut, 0, 0, 0, [new(100, 1, (decimal)cut)]);
        var plan = Assert.Single(BarrelStockPlanner.Plan([panel, panel, panel], [angle]), p => p.Code == angle.Code);
        Assert.Equal(expectedPieces, plan.StockPieces);
    }

    [Theory]
    [InlineData(2.4, 8)]
    [InlineData(2.5, 10)]
    [InlineData(3.1, 12)]
    [InlineData(3.8, 14)]
    public void GuideLengthUsesTheNextAvailableEvenFootLength(double height, int feet) =>
        Assert.Equal((decimal)feet, SinglePanelParts.GuideLength((decimal)height));

    [Theory]
    [InlineData(13, 8)]
    [InlineData(14, 9)]
    public void CoverSlatsFollowPlateSize(int plate, int covers) => Assert.Equal(covers, SinglePanelParts.CoverSlats(plate));

    [Fact]
    public void BetweenMatrixMeasurementsRoundUpAndBlankCellsRequireManualSelection()
    {
        Assert.Equal(SpringMatrix.Lookup(2.6m, 2.6m), SpringMatrix.Lookup(2.5m, 2.5m));
        Assert.Throws<BusinessRuleException>(() => SpringMatrix.Resolve(1.4m, 2, null, 1));
        Assert.Equal("SPRING-E", SpringMatrix.Resolve(1.4m, 2, "SPRING-E", 1).Specification.Code);
    }
}
