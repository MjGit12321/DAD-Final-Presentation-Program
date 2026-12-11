using JossSteel.Domain;

namespace JossSteel.Application;

public sealed record BarrelStockPlan(string Code, string Name, int StockPieces, decimal RequiredMetres,
    IReadOnlyList<(int Panel, decimal Length, int Quantity)> Cuts)
{
    public string Summary => StockPieces == 0 ? "" :
        string.Join("; ", Cuts.Select(c => $"Panel {c.Panel}: {c.Quantity} × {c.Length:0.###} m")) +
        $" · {RequiredMetres:0.###} m required · {StockPieces} × 6 m stock · {StockPieces * 6m - RequiredMetres:0.###} m remaining";
}

public static class BarrelStockPlanner
{
    public static bool IsStock(string code) => code is "BARREL-PIPE-S20" or "BARS-SQUARE-05";
    public static bool IsStock(Material material) => material.Unit == "pc" &&
        (material.IsSixMetreStock || IsStock(material.Code) ||
         (MaterialCodes.CategoryOf(material) == "BARS" && !material.Name.Contains("bottom", StringComparison.OrdinalIgnoreCase)) ||
         material.Name.Contains("pipe", StringComparison.OrdinalIgnoreCase));

    public static IReadOnlyList<BarrelStockPlan> Plan(IReadOnlyList<EstimateInput> panels, IReadOnlyList<Material>? catalog = null)
    {
        catalog ??= [];
        var stock = catalog.Where(IsStock).ToDictionary(m => m.Code);
        foreach (var extra in panels.SelectMany(p => p.Extras).Where(e => e.CutLengthMetres.HasValue))
        {
            var cutLength = extra.CutLengthMetres!.Value;
            var material = catalog.FirstOrDefault(m => m.Id == extra.MaterialId);
            if (material is null || !IsStock(material) || material.Unit != "pc")
                throw new BusinessRuleException("Cut lengths require a catalog material marked as 6 m stock and priced per piece (pc).");
            if (cutLength is < 0.1m or > 6m || decimal.Round(cutLength, 3) != cutLength ||
                extra.Quantity is <= 0 or > 10_000 || decimal.Truncate(extra.Quantity) != extra.Quantity)
                throw new BusinessRuleException("Enter a cut length of 0.1–6 m and a positive whole number of cut pieces.");
        }
        var plans = new List<BarrelStockPlan>();
        foreach (var code in new[] { "BARREL-PIPE-S20", "BARS-SQUARE-05" }.Concat(stock.Keys).Distinct())
        {
            var fullStocks = 0;
            var remainingCuts = new List<decimal>();
            var cuts = new List<(int Panel, decimal Length, int Quantity)>();
            for (var i = 0; i < panels.Count; i++)
            {
                var panel = panels[i];
                foreach (var extra in panel.Extras.Where(e => e.CutLengthMetres.HasValue &&
                    stock.TryGetValue(code, out var item) && e.MaterialId == item.Id))
                {
                    var length = extra.CutLengthMetres!.Value;
                    cuts.Add((i + 1, length, (int)extra.Quantity));
                    if (length == BarrelAssembly.StockLengthMetres) fullStocks += (int)extra.Quantity;
                    else for (var cut = 0; cut < (int)extra.Quantity; cut++) remainingCuts.Add(length);
                }
                if (!IsStock(code)) continue;
                var overrides = (panel.QuantityOverrides ?? []).Where(o => o.Code == code).ToArray();
                if (overrides.Length > 1)
                    throw new BusinessRuleException("Enter only one cut-piece quantity per material in each panel.");
                if (panel.ExcludedMaterialCodes?.Contains(code) == true)
                {
                    if (overrides.Length > 0) throw new BusinessRuleException("Removed cut materials cannot also have a quantity.");
                    continue;
                }
                if (panel.Width is < 0.1m or > 100m || decimal.Round(panel.Width, 3) != panel.Width)
                    throw new BusinessRuleException($"Enter a valid width for Panel {i + 1} before planning barrel stock.");
                var quantity = overrides.FirstOrDefault()?.Quantity ?? BarrelAssembly.CutPieces(code);
                if (quantity < 1 || quantity > 10_000 || decimal.Truncate(quantity) != quantity)
                    throw new BusinessRuleException($"Panel {i + 1}: enter a positive whole number of required cut pieces.");
                cuts.Add((i + 1, panel.Width, (int)quantity));
                fullStocks += (int)decimal.Floor(panel.Width / BarrelAssembly.StockLengthMetres) * (int)quantity;
                var remainder = panel.Width % BarrelAssembly.StockLengthMetres;
                if (remainder > 0)
                    for (var cut = 0; cut < (int)quantity; cut++) remainingCuts.Add(remainder);
            }
            var pieces = fullStocks + PackCuts(remainingCuts);
            var name = stock.TryGetValue(code, out var entry) ? entry.Name
                : code == "BARREL-PIPE-S20" ? "GI pipe 1 in, schedule 20 — 6 m" : "Square bar 1/2 in — 6 m";
            plans.Add(new(code, name, pieces, cuts.Sum(c => c.Length * c.Quantity), cuts));
        }
        return plans;
    }

    private static int PackCuts(IReadOnlyList<decimal> lengths)
    {
        var cuts = lengths.OrderByDescending(length => length).ToArray();
        if (cuts.Length == 0) return 0;
        // Keep a valid cutting plan for large manually added batches without exponential work.
        if (cuts.Length > 16)
        {
            var spaces = new SortedSet<decimal>();
            var counts = new Dictionary<decimal, int>();
            var pieces = 0;
            foreach (var cut in cuts)
            {
                using var candidate = spaces.GetViewBetween(cut, BarrelAssembly.StockLengthMetres).GetEnumerator();
                decimal availableLength;
                if (candidate.MoveNext())
                {
                    availableLength = candidate.Current;
                    if (--counts[availableLength] == 0) spaces.Remove(availableLength);
                }
                else { pieces++; availableLength = BarrelAssembly.StockLengthMetres; }
                var left = availableLength - cut;
                if (left > 0)
                {
                    spaces.Add(left);
                    counts[left] = counts.GetValueOrDefault(left) + 1;
                }
            }
            return pieces;
        }
        var space = new decimal[cuts.Length];
        var best = cuts.Length + 1;
        var lowerBound = (int)Math.Ceiling(cuts.Sum() / BarrelAssembly.StockLengthMetres);
        void Place(int index, int used)
        {
            if (used >= best || best == lowerBound) return;
            if (index == cuts.Length) { best = used; return; }
            var tried = new HashSet<decimal>();
            for (var bin = 0; bin < used; bin++)
            {
                if (space[bin] < cuts[index] || !tried.Add(space[bin])) continue;
                space[bin] -= cuts[index];
                Place(index + 1, used);
                space[bin] += cuts[index];
            }
            space[used] = BarrelAssembly.StockLengthMetres - cuts[index];
            Place(index + 1, used + 1);
        }
        Place(0, 0);
        return best;
    }
}
