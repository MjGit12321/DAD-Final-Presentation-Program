using System.Text.Json;
using System.Globalization;
using JossSteel.Domain;

namespace JossSteel.Application;

public sealed record SharedPanelMaterial(string Key, string MaterialCode, string Label, int Quantity);

public static class PanelMaterials
{
    public const int MaximumPanelCount = 5;

    public static IReadOnlyList<SharedPanelMaterial> Shared(IReadOnlyList<decimal> heights, int plateSize)
    {
        _ = SinglePanelParts.CoverSlats(plateSize);
        if (heights.Count < 2) return [];
        var guide = SinglePanelParts.GuideLength(heights.Max());
        var quantity = heights.Count - 1;
        return
        [
            new("CENTER-GUIDE", $"CENTER-GUIDE-{guide:0}FT", $"Center guide {guide:0} ft", quantity),
            new("CENTER-PLATE", $"CENTER-PLATE-{plateSize}", $"Center plate {plateSize} in", quantity),
            new("FOOTBOLT", "FOOTBOLT", "Footbolt", quantity)
        ];
    }

    public static EstimateDraftData CombineSharedDraftRows(EstimateDraftData data)
    {
        if (data.Panels is not { Count: >= 2 and <= MaximumPanelCount } panels || data.Rows is null ||
            data.ExcludedCodes is null || data.Rows.Any(r => r is null || r.Code is null || r.Quantity is null) ||
            data.ExcludedCodes.Any(c => c is null)) return data;
        string[] roles = ["CENTER-GUIDE", "CENTER-PLATE", "FOOTBOLT"];
        bool LegacyKey(string code, string role) => code.StartsWith(role + "-", StringComparison.Ordinal) &&
            int.TryParse(code[(role.Length + 1)..], out var number) && number is >= 1 and < MaximumPanelCount;
        if (!roles.Any(role => data.Rows.Any(r => !r.IsExtra && LegacyKey(r.Code, role)) ||
            data.ExcludedCodes.Any(c => LegacyKey(c, role)))) return data;

        var rows = data.Rows.Where(r => r.IsExtra || !roles.Any(role => r.Code == role || LegacyKey(r.Code, role))).ToList();
        var excluded = data.ExcludedCodes.Where(c => !roles.Any(role => c == role || LegacyKey(c, role))).ToHashSet(StringComparer.Ordinal);
        foreach (var role in roles)
        {
            var matches = data.Rows.Where(r => !r.IsExtra && (r.Code == role || LegacyKey(r.Code, role))).ToArray();
            if (matches.Length > 0)
            {
                // Preserve invalid unfinished quantities for correction rather than silently rounding them.
                var invalid = matches.FirstOrDefault(r => !decimal.TryParse(r.Quantity, NumberStyles.AllowDecimalPoint,
                    CultureInfo.CurrentCulture, out var quantity) || quantity is <= 0 or > 10_000 || decimal.Truncate(quantity) != quantity);
                var total = invalid?.Quantity ?? matches.Sum(r => decimal.Parse(r.Quantity, CultureInfo.CurrentCulture)).ToString(CultureInfo.CurrentCulture);
                rows.Add(new(role, matches[0].MaterialId, total, false));
            }
            else
            {
                var omitted = Enumerable.Range(1, panels.Count - 1).Count(i => data.ExcludedCodes.Contains($"{role}-{i}"));
                if (data.ExcludedCodes.Contains(role) || omitted == panels.Count - 1) excluded.Add(role);
                else if (omitted > 0) rows.Add(new(role, 0, (panels.Count - 1 - omitted).ToString(), false));
            }
        }
        return data with { Rows = rows, ExcludedCodes = excluded.OrderBy(c => c).ToArray() };
    }

    public static string SharedName(string name)
    {
        var separator = name.IndexOf(" · ", StringComparison.Ordinal);
        return name.StartsWith("Panels ", StringComparison.Ordinal) && separator >= 0 ? name[(separator + 3)..] : name;
    }

    public static string LineName(Estimate estimate, EstimateLine line) => estimate.PanelCount > 1
        ? line.PanelNumber == 0 ? $"Shared · {SharedName(line.Name)}" : $"Panel {line.PanelNumber} · {line.Name}" : line.Name;

    public static IReadOnlyList<EstimateLine> DisplayLines(Estimate estimate)
    {
        if (estimate.PanelCount <= 1) return OrderDisplayLines(estimate.Lines);
        var lines = estimate.Lines.Where(l => l.PanelNumber != 0).ToList();
        lines.AddRange(estimate.Lines.Where(l => l.PanelNumber == 0 && !l.IsExtra)
            .GroupBy(l => new { l.MaterialId, l.Unit, l.UnitPriceCents, l.IsStockPurchase, Name = SharedName(l.Name) })
            .Select(group => new EstimateLine
            {
                PanelNumber = 0, MaterialId = group.Key.MaterialId, Name = group.Key.Name,
                Unit = group.Key.Unit, UnitPriceCents = group.Key.UnitPriceCents,
                IsStockPurchase = group.Key.IsStockPurchase,
                Quantity = group.Sum(l => l.Quantity), TotalCents = group.Sum(l => l.TotalCents)
            }));
        lines.AddRange(estimate.Lines.Where(l => l.PanelNumber == 0 && l.IsExtra));
        return OrderDisplayLines(lines);
    }

    private static EstimateLine[] OrderDisplayLines(IEnumerable<EstimateLine> lines) => lines
        .OrderBy(line => line.PanelNumber == 0 ? int.MaxValue : line.PanelNumber)
        .ThenBy(line => MaterialDisplayOrder(SharedName(line.Name)))
        .ThenBy(line => line.MaterialId)
        .ThenBy(line => SharedName(line.Name), StringComparer.OrdinalIgnoreCase)
        .ThenBy(line => line.Unit, StringComparer.OrdinalIgnoreCase)
        .ThenBy(line => line.UnitPriceCents)
        .ThenBy(line => line.IsExtra)
        .ToArray();

    private static int MaterialDisplayOrder(string name)
    {
        string[] order = ["Slats", "Cover slats", "Side guide", "Center guide", "Bottom bar",
            "Side plate", "Center plate", "GI pipe", "Square bar", "Fabricated roller wheel", "Spring", "Footbolt"];
        for (var i = 0; i < order.Length; i++)
            if (name.StartsWith(order[i], StringComparison.OrdinalIgnoreCase)) return i;
        if (name.StartsWith("Roller wheel", StringComparison.OrdinalIgnoreCase)) return 9;
        if (name.StartsWith("Angle bar", StringComparison.OrdinalIgnoreCase)) return 8;
        return order.Length;
    }

    public static string Measurements(Estimate estimate)
    {
        if (estimate.PanelCount <= 1)
            return $"{estimate.WidthMetres:0.###} m wide × {estimate.HeightMetres:0.###} m high";
        var panels = JsonSerializer.Deserialize<EstimateInput[]>(estimate.PanelsJson) ?? [];
        return string.Join("; ", panels.Select((p, i) => $"Panel {i + 1}: {p.Width:0.###} m wide × {p.Height:0.###} m high"));
    }

    public static string QuotationDescription(Estimate estimate) => string.Join("\n\n", QuotationPanelDescriptions(estimate));

    public static IReadOnlyList<string> QuotationPanelDescriptions(Estimate estimate)
    {
        if (estimate.PanelCount <= 1)
            return [$"1 panel manual roll up door\n{estimate.WidthMetres:0.###} m wide × {estimate.HeightMetres:0.###} m high"];
        var panels = JsonSerializer.Deserialize<EstimateInput[]>(estimate.PanelsJson) ?? [];
        return panels.Select((p, i) =>
            $"Panel {i + 1}\n{p.Width:0.###} m wide × {p.Height:0.###} m high").ToArray();
    }
}

public sealed partial class EstimateCalculator
{
    private Estimate CalculatePanels(EstimateInput input, IReadOnlyList<Material> catalog)
    {
        var panels = input.Panels!;
        if (panels.Count is < 2 or > PanelMaterials.MaximumPanelCount || panels.Any(p => p is null || p.Panels is not null || p.ProjectId != input.ProjectId))
            throw new BusinessRuleException("Select two to five panels belonging to the same project.");
        if (input.MarkupPercent is < 0 or > 100 || decimal.Round(input.MarkupPercent, 2) != input.MarkupPercent)
            throw new BusinessRuleException("Enter a markup between 0 and 100% with at most two decimal places.");
        if (panels.Any(p => !ValidDimension(p.Height) || !ValidDimension(p.Width)))
            throw new BusinessRuleException("Enter valid height and width measurements for every panel.");
        var height = panels.Max(p => p.Height);
        var width = panels.Sum(p => p.Width);
        if (!ValidDimension(height) || !ValidDimension(width) || input.Height != height || input.Width != width)
            throw new BusinessRuleException("Opening measurements must match the combined panel widths and tallest panel height.");
        var result = new Estimate
        {
            ProjectId = input.ProjectId, HeightMetres = height, WidthMetres = width, PanelCount = panels.Count,
            PanelsJson = JsonSerializer.Serialize(panels), SidePlateInches = input.SidePlateInches,
            LaborCents = Money.FromPesos(input.Labor, "Labor"), ExpensesCents = Money.FromPesos(input.Expenses, "Other expenses"),
            MarkupPercent = input.MarkupPercent, RuleSet = rules.Version,
            ExcludedMaterialCodesJson = JsonSerializer.Serialize((input.ExcludedMaterialCodes ?? []).OrderBy(c => c).ToArray())
        };
        for (var i = 0; i < panels.Count; i++)
        {
            var panel = panels[i];
            var excluded = (panel.ExcludedMaterialCodes ?? []).ToHashSet(StringComparer.Ordinal);
            var overrides = (panel.QuantityOverrides ?? []).ToList();
            excluded.Add("BARREL-PIPE-S20");
            excluded.Add("BARS-SQUARE-05");
            overrides.RemoveAll(o => BarrelStockPlanner.IsStock(o.Code));
            foreach (var code in new[] { "GUIDE", "SIDE-PLATE" })
            {
                if (i != 0 && i != panels.Count - 1)
                {
                    excluded.Add(code);
                    overrides.RemoveAll(o => o.Code == code);
                }
                else if (!excluded.Contains(code) && !overrides.Any(o => o.Code == code))
                    overrides.Add(new(code, 1));
            }
            var normalized = panel with
            {
                Labor = 0, Expenses = 0, MarkupPercent = 0, SidePlateInches = input.SidePlateInches,
                CoverSlatCount = SinglePanelParts.CoverSlats(input.SidePlateInches),
                ExcludedMaterialCodes = excluded.ToArray(), QuantityOverrides = overrides, Panels = null,
                GuideHeight = height,
                Extras = panel.Extras.Where(e => e.CutLengthMetres is null).ToArray()
            };
            Estimate priced;
            try { priced = CalculateSinglePanel(normalized, catalog, allowEmpty: true); }
            catch (BusinessRuleException ex) { throw new BusinessRuleException($"Panel {i + 1}: {ex.Message}"); }
            foreach (var line in priced.Lines) { line.PanelNumber = i + 1; result.Lines.Add(line); }
        }
        var shared = PanelMaterials.Shared(panels.Select(p => p.Height).ToArray(), input.SidePlateInches)
            .Concat(BarrelStockPlanner.Plan(panels, catalog).Select(p => new SharedPanelMaterial(p.Code, p.Code, p.Name, p.StockPieces))).ToArray();
        var omitted = (input.ExcludedMaterialCodes ?? []).ToHashSet(StringComparer.Ordinal);
        var adjusted = input.QuantityOverrides ?? [];
        if (omitted.Any(code => !shared.Any(s => s.Key == code)) || adjusted.Select(o => o.Code).Distinct().Count() != adjusted.Count ||
            adjusted.Any(o => omitted.Contains(o.Code) || !shared.Any(s => s.Key == o.Code)))
            throw new BusinessRuleException("Shared-material adjustments must refer to the current shared materials.");
        foreach (var item in shared.Where(s => !omitted.Contains(s.Key)))
        {
            var stockPurchase = item.Key == item.MaterialCode && catalog.Any(m => m.Code == item.MaterialCode && BarrelStockPlanner.IsStock(m));
            if (stockPurchase && adjusted.Any(o => o.Code == item.Key && o.Quantity != item.Quantity))
                throw new BusinessRuleException("Shared barrel-stock quantities must match the panel cutting requirements. Add extra stock as an extra material.");
            if (item.Quantity == 0) continue;
            var quantity = adjusted.FirstOrDefault(o => o.Code == item.Key)?.Quantity ?? item.Quantity;
            if (quantity <= 0 || decimal.Truncate(quantity) != quantity)
                throw new BusinessRuleException("Use positive whole pieces for shared center materials.");
            var material = catalog.SingleOrDefault(m => m.Code == item.MaterialCode);
            if (material is not null && material.Unit != "pc")
                throw new BusinessRuleException("Shared stock and center materials must be priced per piece (pc).");
            var line = CreateLine(material, quantity, false);
            line.IsStockPurchase = stockPurchase;
            line.PanelNumber = 0;
            line.Name = item.Label;
            result.Lines.Add(line);
        }
        foreach (var extra in input.Extras)
        {
            var line = CreateLine(catalog.SingleOrDefault(m => m.Id == extra.MaterialId), extra.Quantity, true);
            line.PanelNumber = 0;
            result.Lines.Add(line);
        }
        if (result.Lines.Count == 0)
            throw new BusinessRuleException("Include at least one material before reviewing this estimate.");
        var materialTotal = result.Lines.Sum(l => l.TotalCents);
        result.MarkupCents = rules.Markup(materialTotal, input.MarkupPercent);
        result.TotalCents = materialTotal + result.MarkupCents + result.LaborCents + result.ExpensesCents;
        return result;
    }
}
