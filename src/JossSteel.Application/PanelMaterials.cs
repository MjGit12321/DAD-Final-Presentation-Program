using System.Text.Json;
using JossSteel.Domain;

namespace JossSteel.Application;

public sealed record SharedPanelMaterial(string Key, string MaterialCode, string Label);

public static class PanelMaterials
{
    public static IReadOnlyList<SharedPanelMaterial> Shared(IReadOnlyList<decimal> heights, int plateSize)
    {
        _ = SinglePanelParts.CoverSlats(plateSize);
        var materials = new List<SharedPanelMaterial>();
        if (heights.Count < 2) return materials;
        var guide = SinglePanelParts.GuideLength(heights.Max());
        for (var i = 0; i < heights.Count - 1; i++)
        {
            var between = $"Panels {i + 1}–{i + 2}";
            materials.Add(new($"CENTER-GUIDE-{i + 1}", $"CENTER-GUIDE-{guide:0}FT", $"{between} · Center guide {guide:0} ft"));
            materials.Add(new($"CENTER-PLATE-{i + 1}", $"CENTER-PLATE-{plateSize}", $"{between} · Center plate {plateSize} in"));
            materials.Add(new($"FOOTBOLT-{i + 1}", "FOOTBOLT", $"{between} · Footbolt"));
        }
        return materials;
    }

    public static string SharedName(string name)
    {
        var separator = name.IndexOf(" · ", StringComparison.Ordinal);
        return name.StartsWith("Panels ", StringComparison.Ordinal) && separator >= 0 ? name[(separator + 3)..] : name;
    }

    public static string LineName(Estimate estimate, EstimateLine line) => estimate.PanelCount > 1
        ? line.PanelNumber == 0 ? $"Shared · {SharedName(line.Name)}" : $"Panel {line.PanelNumber} · {line.Name}" : line.Name;

    public static string Measurements(Estimate estimate)
    {
        if (estimate.PanelCount <= 1)
            return $"{estimate.WidthMetres:0.###} m wide × {estimate.HeightMetres:0.###} m high";
        var panels = JsonSerializer.Deserialize<EstimateInput[]>(estimate.PanelsJson) ?? [];
        return string.Join("; ", panels.Select((p, i) => $"Panel {i + 1}: {p.Width:0.###} m wide × {p.Height:0.###} m high"));
    }

    public static string QuotationDescription(Estimate estimate)
    {
        if (estimate.PanelCount <= 1)
            return $"1 panel manual roll up door\n{estimate.WidthMetres:0.###} m wide × {estimate.HeightMetres:0.###} m high";
        var panels = JsonSerializer.Deserialize<EstimateInput[]>(estimate.PanelsJson) ?? [];
        return string.Join("\n\n", panels.Select((p, i) =>
            $"Panel {i + 1}\n{p.Width:0.###} m wide × {p.Height:0.###} m high"));
    }
}

public sealed partial class EstimateCalculator
{
    private Estimate CalculatePanels(EstimateInput input, IReadOnlyList<Material> catalog)
    {
        var panels = input.Panels!;
        if (panels.Count is < 2 or > 3 || panels.Any(p => p is null || p.Panels is not null || p.ProjectId != input.ProjectId))
            throw new BusinessRuleException("Select two or three panels belonging to the same project.");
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
                GuideHeight = height
            };
            Estimate priced;
            try { priced = CalculateSinglePanel(normalized, catalog); }
            catch (BusinessRuleException ex) { throw new BusinessRuleException($"Panel {i + 1}: {ex.Message}"); }
            foreach (var line in priced.Lines) { line.PanelNumber = i + 1; result.Lines.Add(line); }
        }
        var shared = PanelMaterials.Shared(panels.Select(p => p.Height).ToArray(), input.SidePlateInches);
        var omitted = (input.ExcludedMaterialCodes ?? []).ToHashSet(StringComparer.Ordinal);
        var adjusted = input.QuantityOverrides ?? [];
        if (omitted.Any(code => !shared.Any(s => s.Key == code)) || adjusted.Select(o => o.Code).Distinct().Count() != adjusted.Count ||
            adjusted.Any(o => omitted.Contains(o.Code) || !shared.Any(s => s.Key == o.Code)))
            throw new BusinessRuleException("Shared-material adjustments must refer to the current center connections.");
        foreach (var item in shared.Where(s => !omitted.Contains(s.Key)))
        {
            var quantity = adjusted.FirstOrDefault(o => o.Code == item.Key)?.Quantity ?? 1;
            if (quantity <= 0 || decimal.Truncate(quantity) != quantity)
                throw new BusinessRuleException("Use positive whole pieces for shared center materials.");
            var material = catalog.SingleOrDefault(m => m.Code == item.MaterialCode);
            if (material is not null && material.Unit != "pc")
                throw new BusinessRuleException("Center guides, center plates, and footbolts must be priced per piece (pc).");
            var line = CreateLine(material, quantity, false);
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
        var materialTotal = result.Lines.Sum(l => l.TotalCents);
        result.MarkupCents = rules.Markup(materialTotal, input.MarkupPercent);
        result.TotalCents = materialTotal + result.MarkupCents + result.LaborCents + result.ExpensesCents;
        return result;
    }
}
