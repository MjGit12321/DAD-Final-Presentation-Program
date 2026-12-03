using JossSteel.Domain;

namespace JossSteel.Application;

public sealed class BusinessRuleException(string message) : Exception(message);
public sealed record ExtraMaterial(int MaterialId, decimal Quantity);
public sealed record EstimateInput(int ProjectId, decimal Height, decimal Width, decimal Labor,
    decimal Expenses, decimal MarkupPercent, IReadOnlyList<ExtraMaterial> Extras);
public sealed record MaterialRequirement(string Code, decimal Quantity);

public interface ISteelRules
{
    string Version { get; }
    IReadOnlyList<MaterialRequirement> StandardMaterials(decimal height, decimal width);
    long Markup(long subtotal, decimal percent);
    long DiscountedTotal(long current, decimal discount);
}

public sealed class ProvisionalSteelRules : ISteelRules
{
    public string Version => "Provisional demo v1";

    public IReadOnlyList<MaterialRequirement> StandardMaterials(decimal height, decimal width) =>
        [
            new("CURTAIN", Math.Round(height * width, 3, MidpointRounding.AwayFromZero)),
            new("GUIDE", 2 * height),
            new("BOTTOM", width),
            new("HARDWARE", 1)
        ];

    public long Markup(long subtotal, decimal percent) => Money.RoundCents(subtotal * percent / 100);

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

public sealed class EstimateCalculator(ISteelRules rules)
{
    public Estimate Calculate(EstimateInput input, IReadOnlyList<Material> catalog)
    {
        if (!ValidDimension(input.Height) || !ValidDimension(input.Width))
            throw new BusinessRuleException("Height and width must each be 0.1–100 metres with at most three decimal places.");
        if (input.MarkupPercent is < 0 or > 100 || decimal.Round(input.MarkupPercent, 2) != input.MarkupPercent)
            throw new BusinessRuleException("Enter a markup between 0 and 100% with at most two decimal places.");

        var labor = Money.FromPesos(input.Labor, "Labor");
        var expenses = Money.FromPesos(input.Expenses, "Other expenses");
        var lines = new List<EstimateLine>();
        foreach (var item in rules.StandardMaterials(input.Height, input.Width))
            lines.Add(CreateLine(catalog.SingleOrDefault(m => m.Code == item.Code), item.Quantity, false));
        foreach (var item in input.Extras)
            lines.Add(CreateLine(catalog.SingleOrDefault(m => m.Id == item.MaterialId), item.Quantity, true));

        var subtotal = lines.Sum(l => l.TotalCents) + labor + expenses;
        var markup = rules.Markup(subtotal, input.MarkupPercent);
        return new Estimate
        {
            ProjectId = input.ProjectId, HeightMetres = input.Height, WidthMetres = input.Width,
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
        if (quantity is <= 0 or > 10_000 || decimal.Round(quantity, 3) != quantity)
            throw new BusinessRuleException($"Enter a quantity from 0.001 to 10,000 for {material.Name} with at most three decimal places.");
        return new EstimateLine
        {
            MaterialId = material.Id, Name = material.Name, Unit = material.Unit, IsExtra = extra,
            Quantity = quantity, UnitPriceCents = price, TotalCents = Money.RoundCents(price * quantity)
        };
    }
}
