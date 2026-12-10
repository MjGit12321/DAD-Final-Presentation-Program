using JossSteel.Domain;

namespace JossSteel.Application;

public sealed class BusinessRuleException(string message) : Exception(message);
public sealed record ExtraMaterial(int MaterialId, decimal Quantity, decimal? CutLengthMetres = null);
public sealed record MaterialQuantityOverride(string Code, decimal Quantity);
public sealed record EstimateInput(int ProjectId, decimal Height, decimal Width, decimal Labor,
    decimal Expenses, decimal MarkupPercent, IReadOnlyList<ExtraMaterial> Extras,
    decimal SlatThicknessMillimetres = 0.4m, string SlatColor = "Silver",
    IReadOnlyList<MaterialQuantityOverride>? QuantityOverrides = null, int? SlatCountOverride = null,
    int? CoverSlatCount = null, int SidePlateInches = 13, int SpringCount = 1,
    IReadOnlyList<string>? ExcludedMaterialCodes = null, string? ManualSpringCode = null,
    IReadOnlyList<EstimateInput>? Panels = null, decimal? GuideHeight = null);
public sealed record MaterialRequirement(string Code, decimal Quantity);

public interface ISteelRules
{
    string Version { get; }
    IReadOnlyList<MaterialRequirement> StandardMaterials(decimal height, decimal width);
    long Markup(long materialTotal, decimal percent);
    long DiscountedTotal(long current, decimal discount);
}

public static class RollUpCurtain
{
    public const decimal EffectiveSlatWidthMillimetres = 62m;
    public const decimal CurtainClearanceMetres = 0.03m;

    public static decimal CurtainLength(decimal panelWidth) => panelWidth - CurtainClearanceMetres;

    public static int SlatCount(decimal heightMetres) =>
        (int)Math.Ceiling(heightMetres * 1000m / EffectiveSlatWidthMillimetres);

    public static bool IsColored(string color) => color switch
    {
        "Silver" => false,
        "Blue" or "Beige" => true,
        _ => throw new BusinessRuleException("Select Silver (no color), Blue, or Beige for the slats.")
    };

    public static string MaterialCode(decimal thicknessMillimetres, bool colored) =>
        (thicknessMillimetres, colored) switch
        {
            (0.4m, false) => "SLAT-04-PLAIN",
            (0.4m, true) => "SLAT-04-COLOR",
            (0.5m, false) => "SLAT-05-PLAIN",
            (0.5m, true) => "SLAT-05-COLOR",
            _ => throw new BusinessRuleException("Select a slat thickness of 0.4 mm or 0.5 mm.")
        };
}

public static class SinglePanelParts
{
    public const decimal MetresPerFoot = 0.3048m;
    public static IReadOnlyList<decimal> GuideLengthsFeet { get; } = [8m, 10m, 12m, 14m];
    public static int CoverSlats(int sidePlateInches) => sidePlateInches switch
    {
        13 => 8,
        14 => 9,
        _ => throw new BusinessRuleException("Select 13-inch or 14-inch side plates.")
    };
    public static decimal GuideLength(decimal heightMetres)
    {
        foreach (var feet in GuideLengthsFeet)
            if (feet * MetresPerFoot >= heightMetres)
                return feet;
        throw new BusinessRuleException("Height exceeds a 14 ft guide. Confirm the guide arrangement with the installer.");
    }
    public static string GuideCode(decimal feet) => $"GUIDE-{feet:0}FT";
}

public static class BarrelAssembly
{
    public const decimal StockLengthMetres = 6m;
    public static int CutPieces(string code) => code == "BARS-SQUARE-05" ? 2 : 1;
    public static int WheelCount(int springs) => springs switch
    {
        1 => 3,
        2 => 4,
        _ => throw new BusinessRuleException("Select one or two springs.")
    };
}

public sealed class ProvisionalSteelRules : ISteelRules
{
    public string Version => "Roll-up v13; manual spring overrides; panel cut pieces; shared six-metre stock; 30 mm curtain clearance; material-only markup; workshop spring matrix";

    public IReadOnlyList<MaterialRequirement> StandardMaterials(decimal height, decimal width)
    {
        var spring = SpringMatrix.Lookup(height, width);
        return
        [
            new("CURTAIN", RollUpCurtain.SlatCount(height) * RollUpCurtain.CurtainLength(width)),
            new("COVER", 8 * width),
            new("GUIDE", 2),
            new("BOTTOM", Math.Round(width / SinglePanelParts.MetresPerFoot, 1, MidpointRounding.AwayFromZero)),
            new("SIDE-PLATE", 2),
            new("BARREL-PIPE-S20", BarrelAssembly.CutPieces("BARREL-PIPE-S20")),
            new("BARS-SQUARE-05", BarrelAssembly.CutPieces("BARS-SQUARE-05")),
            new("ROLLER", spring?.WheelCount ?? 0),
            new("SPRING", spring?.Count ?? 0)
        ];
    }

    public long Markup(long materialTotal, decimal percent) => Money.RoundCents(materialTotal * percent / 100);

    public long DiscountedTotal(long current, decimal discount)
    {
        var cents = Money.FromPesos(discount, "Discount");
        if (cents <= 0 || cents > current)
            throw new BusinessRuleException("Enter a discount greater than zero and no more than the current total.");
        return current - cents;
    }
}

public static class Money
{
    public static long FromPesos(decimal amount, string field)
    {
        if (amount < 0 || amount > 10_000_000 || decimal.Round(amount, 2) != amount)
            throw new BusinessRuleException($"{field} must be between ₱0 and ₱10,000,000 with at most two decimal places.");
        return (long)(amount * 100);
    }

    public static long RoundCents(decimal cents) =>
        (long)Math.Round(cents, MidpointRounding.AwayFromZero);

    public static string Format(long cents) => $"₱{cents / 100m:N2}";
}

public sealed partial class EstimateCalculator(ISteelRules rules)
{
    public IReadOnlyList<MaterialRequirement> MaterialRequirements(decimal height, decimal width)
    {
        if (!ValidDimension(height) || !ValidDimension(width))
            throw new BusinessRuleException("Height and width must each be 0.1–100 metres with at most three decimal places.");
        return rules.StandardMaterials(height, width);
    }

    public Estimate Calculate(EstimateInput input, IReadOnlyList<Material> catalog)
    {
        if (input.Panels is { Count: > 0 }) return CalculatePanels(input, catalog);
        return CalculateSinglePanel(input, catalog);
    }

    public Estimate CalculatePanelDraft(EstimateInput input, IReadOnlyList<Material> catalog) =>
        CalculateSinglePanel(input with
        {
            ExcludedMaterialCodes = (input.ExcludedMaterialCodes ?? []).Concat(["BARREL-PIPE-S20", "BARS-SQUARE-05"]).Distinct().ToArray(),
            QuantityOverrides = (input.QuantityOverrides ?? []).Where(o => !BarrelStockPlanner.IsStock(o.Code)).ToArray(),
            Extras = input.Extras.Where(e => e.CutLengthMetres is null).ToArray()
        }, catalog, allowEmpty: true);

    private Estimate CalculateSinglePanel(EstimateInput input, IReadOnlyList<Material> catalog, bool allowEmpty = false)
    {
        if (!ValidDimension(input.Height) || !ValidDimension(input.Width))
            throw new BusinessRuleException("Height and width must each be 0.1–100 metres with at most three decimal places.");
        if (input.MarkupPercent is < 0 or > 100 || decimal.Round(input.MarkupPercent, 2) != input.MarkupPercent)
            throw new BusinessRuleException("Enter a markup between 0 and 100% with at most two decimal places.");

        var labor = Money.FromPesos(input.Labor, "Labor");
        var expenses = Money.FromPesos(input.Expenses, "Other expenses");
        var colored = RollUpCurtain.IsColored(input.SlatColor);
        var slatCount = input.SlatCountOverride ?? RollUpCurtain.SlatCount(input.Height);
        if (slatCount <= 0 || slatCount > 200_000)
            throw new BusinessRuleException("Enter a positive whole slat count, no more than 200,000.");
        var coverSlats = SinglePanelParts.CoverSlats(input.SidePlateInches);
        if (input.CoverSlatCount is int requestedCover && requestedCover != coverSlats)
            throw new BusinessRuleException($"{input.SidePlateInches}-inch plates require {coverSlats} cover slats.");
        var requirements = MaterialRequirements(input.Height, input.Width);
        var excluded = (input.ExcludedMaterialCodes ?? []).ToHashSet(StringComparer.Ordinal);
        if (excluded.Any(code => !requirements.Any(r => r.Code == code)))
            throw new BusinessRuleException("An excluded material is not part of this takeoff.");
        var guideHeight = input.GuideHeight ?? input.Height;
        if (!ValidDimension(guideHeight) || guideHeight < input.Height)
            throw new BusinessRuleException("Guide height must cover the panel height.");
        var guideLength = excluded.Contains("GUIDE") ? 0 : SinglePanelParts.GuideLength(guideHeight);
        var spring = excluded.Contains("SPRING") && excluded.Contains("ROLLER") ? null
            : SpringMatrix.Resolve(input.Height, input.Width, input.ManualSpringCode, input.SpringCount);
        var overrides = input.QuantityOverrides ?? [];
        if (overrides.Select(o => o.Code).Distinct().Count() != overrides.Count ||
            overrides.Any(o => excluded.Contains(o.Code) || !requirements.Any(r => r.Code == o.Code)))
            throw new BusinessRuleException("Quantity adjustments must refer to distinct standard materials.");
        var lines = new List<EstimateLine>();
        foreach (var item in requirements.Where(r => !excluded.Contains(r.Code) && !BarrelStockPlanner.IsStock(r.Code)))
        {
            var isSlat = item.Code is "CURTAIN" or "COVER";
            var code = item.Code switch
            {
                "CURTAIN" or "COVER" => RollUpCurtain.MaterialCode(input.SlatThicknessMillimetres, colored),
                "SIDE-PLATE" => $"SIDE-PLATE-{input.SidePlateInches}",
                "GUIDE" => SinglePanelParts.GuideCode(guideLength),
                "SPRING" => spring!.Specification.Code,
                _ => item.Code
            };
            var material = catalog.SingleOrDefault(m => m.Code == code);
            if (isSlat && material is not null && material.Unit != "m")
                throw new BusinessRuleException("The selected slat material must be priced per linear metre (m).");
            if (item.Code == "BOTTOM" && material is not null && material.Unit != "ft")
                throw new BusinessRuleException("The bottom bar must be priced per foot (ft).");
            var adjusted = overrides.FirstOrDefault(o => o.Code == item.Code);
            var quantity = item.Code switch
            {
                "COVER" => coverSlats * input.Width,
                "CURTAIN" when input.SlatCountOverride.HasValue => slatCount * RollUpCurtain.CurtainLength(input.Width),
                "SPRING" => spring!.Count,
                "ROLLER" => spring!.WheelCount,
                _ => item.Quantity
            };
            if ((item.Code is "ROLLER" or "SPRING") && adjusted is not null && adjusted.Quantity != quantity)
                throw new BusinessRuleException("Wheel and spring quantities must match the selected spring configuration.");
            if (isSlat && (item.Code == "COVER" || input.SlatCountOverride.HasValue) && adjusted is not null && adjusted.Quantity != quantity)
                throw new BusinessRuleException("Curtain slats use panel width minus 3 cm; cover slats use the full panel width.");
            if (!isSlat && (adjusted?.Quantity ?? quantity) <= 0)
                throw new BusinessRuleException($"Enter the quantity for {material?.Name ?? item.Code}.");
            if (item.Code == "BOTTOM" && decimal.Round(adjusted?.Quantity ?? quantity, 1) != (adjusted?.Quantity ?? quantity))
                throw new BusinessRuleException("Enter the bottom-bar quantity in feet with at most one decimal place.");
            if ((item.Code is "GUIDE" or "SIDE-PLATE" or "BARS-SQUARE-05" or "BARREL-PIPE-S20") && decimal.Truncate(adjusted?.Quantity ?? quantity) != (adjusted?.Quantity ?? quantity))
                throw new BusinessRuleException("Enter whole pieces for guides, side plates, and 6 m stock.");
            if ((item.Code is "GUIDE" or "SIDE-PLATE" or "BARS-SQUARE-05" or "BARREL-PIPE-S20" or "ROLLER" or "SPRING") && material is not null && material.Unit != "pc")
                throw new BusinessRuleException("Guides, side plates, barrel parts and 6 m stock must be priced per piece (pc).");
            var line = CreateLine(material, adjusted?.Quantity ?? quantity, false);
            if (isSlat)
                line.Name = $"{(item.Code == "COVER" ? "Cover slats" : "Slats")} — {input.SlatThicknessMillimetres:0.0} mm, {input.SlatColor}";
            lines.Add(line);
        }
        foreach (var item in input.Extras.Where(e => e.CutLengthMetres is null))
            lines.Add(CreateLine(catalog.SingleOrDefault(m => m.Id == item.MaterialId), item.Quantity, true));
        foreach (var plan in BarrelStockPlanner.Plan([input], catalog).Where(p => p.StockPieces > 0))
        {
            var material = catalog.SingleOrDefault(m => m.Code == plan.Code);
            if (material is not null && material.Unit != "pc")
                throw new BusinessRuleException("Six-metre stock must be priced per piece (pc).");
            var line = CreateLine(material, plan.StockPieces, !BarrelStockPlanner.IsStock(plan.Code) || excluded.Contains(plan.Code));
            line.IsStockPurchase = true;
            lines.Add(line);
        }

        if (lines.Count == 0 && !allowEmpty)
            throw new BusinessRuleException("Include at least one material before reviewing this estimate.");

        var materialTotal = lines.Sum(l => l.TotalCents);
        var subtotal = materialTotal + labor + expenses;
        var markup = rules.Markup(materialTotal, input.MarkupPercent);
        return new Estimate
        {
            ProjectId = input.ProjectId, HeightMetres = input.Height, WidthMetres = input.Width,
            PanelsJson = System.Text.Json.JsonSerializer.Serialize(new[] { input }),
            SlatCount = excluded.Contains("CURTAIN") ? null : slatCount,
            CoverSlatCount = excluded.Contains("COVER") ? null : coverSlats,
            SidePlateInches = excluded.Contains("SIDE-PLATE") ? null : input.SidePlateInches,
            SideGuideLengthFeet = excluded.Contains("GUIDE") ? null : guideLength,
            SpringCount = spring?.Count,
            ExcludedMaterialCodesJson = System.Text.Json.JsonSerializer.Serialize(excluded.OrderBy(c => c).ToArray()),
            SlatThicknessMillimetres = input.SlatThicknessMillimetres, SlatsColored = colored, SlatColor = input.SlatColor,
            LaborCents = labor, ExpensesCents = expenses, MarkupPercent = input.MarkupPercent,
            MarkupCents = markup, TotalCents = subtotal + markup, Lines = lines, RuleSet = rules.Version
        };
    }

    private static bool ValidDimension(decimal value) =>
        value is >= 0.1m and <= 100m && decimal.Round(value, 3) == value;

    private static EstimateLine CreateLine(Material? material, decimal quantity, bool extra)
    {
        if (material is null)
            throw new BusinessRuleException("A required material could not be found in the catalog.");
        if (material.UnitPriceCents is not long price || price < 0)
            throw new BusinessRuleException($"Set a valid unit price for {material.Name} in the material catalog.");
        var maximumQuantity = !extra && material.Code.StartsWith("SLAT-", StringComparison.Ordinal) ? 200_000 : 10_000;
        if (quantity <= 0 || quantity > maximumQuantity || decimal.Round(quantity, 3) != quantity)
            throw new BusinessRuleException($"Enter a quantity from 0.001 to {maximumQuantity:N0} for {material.Name} with at most three decimal places.");
        return new EstimateLine
        {
            MaterialId = material.Id, Name = material.Name, Unit = material.Unit, IsExtra = extra,
            Quantity = quantity, UnitPriceCents = price, TotalCents = Money.RoundCents(price * quantity)
        };
    }
}
