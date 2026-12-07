using JossSteel.Domain;
using JossSteel.Application;
using Microsoft.EntityFrameworkCore;

namespace JossSteel.Persistence;

public sealed class SampleWorkspace(IDbContextFactory<SteelDb> factory, EstimateCalculator calculator,
    ISteelRules rules, TimeProvider clock) : ISampleWorkspace
{
    public async Task PopulateAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        await using var transaction = await db.Database.BeginTransactionAsync();
        if (await db.Customers.AnyAsync())
            return;

        var catalog = await db.Materials.ToListAsync();
        var prices = new Dictionary<string, long>
        {
            ["CURTAIN"] = 95_000, ["GUIDE"] = 42_000, ["BOTTOM"] = 61_000,
            ["HARDWARE"] = 285_000, ["LOCK"] = 65_000
        };
        foreach (var material in catalog)
        {
            if (prices.TryGetValue(material.Code, out var price))
                material.UnitPriceCents ??= price;
        }

        var shop = new Customer { Name = "Bayside Bakehouse (sample)" };
        var workshop = new Customer { Name = "Cedar Workshop (sample)" };
        var projects = new[]
        {
            new Project { Name = "Bakery storefront", Customer = shop },
            new Project { Name = "Stockroom entrance", Customer = shop },
            new Project { Name = "Workshop service bay", Customer = workshop }
        };
        db.Projects.AddRange(projects);
        await db.SaveChangesAsync();

        var now = clock.GetUtcNow().UtcDateTime;
        var lockId = catalog.Single(m => m.Code == "LOCK").Id;
        var inputs = new[]
        {
            new EstimateInput(projects[0].Id, 2.4m, 3m, 3700, 650, 15, [new ExtraMaterial(lockId, 1)]),
            new EstimateInput(projects[1].Id, 2.1m, 1.8m, 2400, 400, 12, []),
            new EstimateInput(projects[2].Id, 3m, 3.6m, 4600, 850, 18, [new ExtraMaterial(lockId, 2)])
        };
        var estimates = inputs.Select(input => calculator.Calculate(input, catalog)).ToArray();
        foreach (var estimate in estimates)
            estimate.CreatedUtc = now.AddDays(-4);
        db.Estimates.AddRange(estimates);
        await db.SaveChangesAsync();

        var revised = CreateQuotation(estimates[0], now.AddDays(-3));
        AddRevision(revised, 500, "Customer requested a storefront discount", now.AddDays(-2));
        AddRevision(revised, 250, "Agreed final price adjustment", now.AddDays(-1));
        db.Quotations.AddRange(revised, CreateQuotation(estimates[2], now.AddDays(-1)));
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
    }

    private static Quotation CreateQuotation(Estimate estimate, DateTime time) => new()
    {
        EstimateId = estimate.Id, OriginalCents = estimate.TotalCents,
        CurrentCents = estimate.TotalCents, CreatedUtc = time
    };

    private void AddRevision(Quotation quote, decimal discount, string reason, DateTime time)
    {
        var previous = quote.CurrentCents;
        quote.CurrentCents = rules.DiscountedTotal(previous, discount);
        quote.Revisions.Add(new QuotationRevision
        {
            Number = ++quote.RevisionNumber, PreviousCents = previous, NewCents = quote.CurrentCents,
            Reason = reason, CreatedUtc = time
        });
    }
}
