using System.Text.Json;
using JossSteel.Domain;

namespace JossSteel.Application;

public static class PanelQuotationPricing
{
    public static IReadOnlyList<long> Allocate(Estimate estimate, long quotationTotalCents, IReadOnlyList<Material> catalog)
    {
        if (estimate.PanelCount <= 1) return [quotationTotalCents];
        var panels = JsonSerializer.Deserialize<EstimateInput[]>(estimate.PanelsJson) ?? [];
        if (panels.Length != estimate.PanelCount)
            throw new BusinessRuleException("The saved panel measurements are unavailable. Reload the quotation records.");

        // Use saved amounts, never today's catalog prices, for historical quotations.
        var materials = Enumerable.Range(1, panels.Length).Select(number =>
            estimate.Lines.Where(line => line.PanelNumber == number).Sum(line => line.TotalCents)).ToArray();
        decimal[] commonWeights = materials.Any(amount => amount > 0)
            ? materials.Select(amount => (decimal)amount).ToArray()
            : panels.Select(panel => panel.Width * panel.Height).ToArray();

        foreach (var line in estimate.Lines.Where(line => line.PanelNumber == 0))
        {
            var material = catalog.FirstOrDefault(item => item.Id == line.MaterialId);
            var weights = commonWeights;
            if (line.IsStockPurchase || (!line.IsExtra && material is not null && BarrelStockPlanner.IsStock(material)))
            {
                // A pooled pipe/bar purchase belongs to panels in proportion to their actual cuts.
                var cutLengths = panels.Select(panel =>
                {
                    var length = panel.Extras.Where(extra => extra.MaterialId == line.MaterialId && extra.CutLengthMetres.HasValue)
                        .Sum(extra => extra.Quantity * extra.CutLengthMetres!.Value);
                    if (material is not null && BarrelStockPlanner.IsStock(material.Code) &&
                        panel.ExcludedMaterialCodes?.Contains(material.Code) != true)
                    {
                        var pieces = panel.QuantityOverrides?.FirstOrDefault(item => item.Code == material.Code)?.Quantity
                            ?? BarrelAssembly.CutPieces(material.Code);
                        length += panel.Width * pieces;
                    }
                    return length;
                }).ToArray();
                if (cutLengths.Any(length => length > 0)) weights = cutLengths;
            }
            var shares = Split(line.TotalCents, weights);
            for (var i = 0; i < materials.Length; i++) materials[i] += shares[i];
        }

        // Common expenses, saved material markup and any discount follow each panel's cost share.
        var finalWeights = materials.Any(amount => amount > 0)
            ? materials.Select(amount => (decimal)amount).ToArray() : commonWeights;
        return Split(quotationTotalCents, finalWeights);
    }

    private static long[] Split(long total, IReadOnlyList<decimal> weights)
    {
        var weightTotal = weights.Sum();
        var exact = weights.Select(weight => total * (weightTotal > 0 ? weight / weightTotal : 1m / weights.Count)).ToArray();
        var shares = exact.Select(value => (long)decimal.Floor(value)).ToArray();
        var remainder = total - shares.Sum();
        foreach (var index in Enumerable.Range(0, weights.Count).OrderByDescending(i => exact[i] - shares[i]).ThenBy(i => i))
        {
            if (remainder-- <= 0) break;
            shares[index]++;
        }
        return shares;
    }
}
