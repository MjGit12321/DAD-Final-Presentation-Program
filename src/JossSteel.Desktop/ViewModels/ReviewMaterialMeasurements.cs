using System.Globalization;
using System.Text.Json;
using JossSteel.Application;
using JossSteel.Domain;

namespace JossSteel.Desktop.ViewModels;

public partial class EstimatesViewModel
{
    private CostRow[] ReviewMaterialRows(Estimate estimate)
    {
        var inputs = JsonSerializer.Deserialize<EstimateInput[]>(estimate.PanelsJson) ?? [];
        EstimateInput[] panels = estimate.PanelCount > 1 ? inputs : [];
        var purchasedIds = estimate.Lines.Where(l => l.IsStockPurchase).Select(l => l.MaterialId).ToHashSet();
        var stockIds = Catalog.AllMaterials.Where(BarrelStockPlanner.IsStock).Select(m => m.Id).ToHashSet();
        // Saved purchase metadata keeps historical cuts readable after catalog settings change.
        var stockCatalog = Catalog.AllMaterials.Select(m => purchasedIds.Contains(m.Id) ? new Material
        {
            Id = m.Id, Code = m.Code, Name = m.Name, Unit = m.Unit, IsSixMetreStock = true
        } : m).ToArray();
        IReadOnlyList<BarrelStockPlan> stockPlans = inputs.Length > 0 &&
            (purchasedIds.Count > 0 || estimate.Lines.Any(l => l.PanelNumber == 0 && !l.IsExtra && stockIds.Contains(l.MaterialId)))
            ? BarrelStockPlanner.Plan(inputs, stockCatalog) : [];
        var shownPanels = new HashSet<int>();
        return PanelMaterials.DisplayLines(estimate).Select(line =>
        {
            var material = Catalog.AllMaterials.FirstOrDefault(m => m.Id == line.MaterialId);
            var code = material?.Code ?? "";
            var measurement = "—";
            var quantity = line.Unit == "pc" ? $"{line.Quantity:0.###} pc" : "—";
            var total = line.Unit is "m" or "ft" or "m²" ? $"{line.Quantity:0.###} {line.Unit}" : "—";
            var details = "";
            var panel = line.PanelNumber > 0 && line.PanelNumber <= panels.Length ? panels[line.PanelNumber - 1] : null;

            if (!line.IsExtra && !line.IsStockPurchase && code.StartsWith("SLAT-", StringComparison.Ordinal))
            {
                var cover = line.Name.StartsWith("Cover slats", StringComparison.Ordinal);
                var count = panel is not null
                    ? cover ? SinglePanelParts.CoverSlats(estimate.SidePlateInches ?? panel.SidePlateInches)
                        : panel.SlatCountOverride ?? RollUpCurtain.SlatCount(panel.Height)
                    : cover ? estimate.CoverSlatCount : estimate.SlatCount;
                if (count is > 0)
                {
                    // Saved billed length preserves the actual cut size, including historical clearances.
                    measurement = $"{line.Quantity / count.Value:0.###} m";
                    quantity = $"{count.Value} slats";
                }
            }
            else if (!line.IsExtra && code == "BOTTOM")
            {
                measurement = $"{line.Quantity:0.###} ft";
                quantity = "1 pc";
            }
            else if (line.IsStockPurchase || (material is not null && BarrelStockPlanner.IsStock(material)))
            {
                measurement = "6 m";
                total = $"{line.Quantity * BarrelAssembly.StockLengthMetres:0.###} m";
                if ((line.IsStockPurchase || (line.PanelNumber == 0 && !line.IsExtra)) && stockPlans.FirstOrDefault(p => p.Code == code) is { } plan)
                {
                    total = $"{plan.RequiredMetres:0.###} m";
                    details = string.Join("; ", plan.Cuts.Select(c => $"Panel {c.Panel}: {c.Quantity} × {c.Length:0.###} m"));
                }
            }
            else if ((code.StartsWith("GUIDE-", StringComparison.Ordinal) || code.StartsWith("CENTER-GUIDE-", StringComparison.Ordinal)) &&
                code.EndsWith("FT", StringComparison.Ordinal) &&
                decimal.TryParse(code[(code.LastIndexOf('-') + 1)..^2], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var feet))
            {
                measurement = $"{feet:0.###} ft";
                total = $"{feet * line.Quantity:0.###} ft";
            }
            else if ((code.StartsWith("SIDE-PLATE-", StringComparison.Ordinal) || code.StartsWith("CENTER-PLATE-", StringComparison.Ordinal)) &&
                int.TryParse(code[(code.LastIndexOf('-') + 1)..], out var inches))
                measurement = $"{inches} in";
            else if (SpringMatrix.Specifications.FirstOrDefault(s => s.Code == code) is { } spring)
                measurement = $"{spring.WireMillimetres:0.#} mm × {spring.DiameterInches} in × {spring.LengthFeet} ft";

            var name = PanelMaterials.SharedName(line.Name);
            return new CostRow($"{name}{(line.IsExtra ? " (extra)" : "")}",
                $"{line.Quantity:0.###} {line.Unit}", $"{Money.Format(line.UnitPriceCents)}/{line.Unit}",
                Money.Format(line.TotalCents), measurement, quantity, total, details, CostRow.PanelHeading(estimate, line, shownPanels));
        }).ToArray();
    }
}
