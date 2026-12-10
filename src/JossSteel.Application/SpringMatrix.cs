namespace JossSteel.Application;

public sealed record SpringSpecification(string Letter, decimal WireMillimetres, int DiameterInches, int LengthFeet)
{
    public string Code => $"SPRING-{Letter.ToUpperInvariant()}";
    public string Name => $"Spring {Letter} — {WireMillimetres:0.#} mm × {DiameterInches} in × {LengthFeet} ft";
    public override string ToString() => Name;
}

public sealed record SpringSelection(SpringSpecification Specification, int Count)
{
    public int WheelCount => BarrelAssembly.WheelCount(Count);
}

public static class SpringMatrix
{
    // Transcribed from the workshop matrix supplied on 8 December 2026.
    // Dimensions are metres; spring diameters are inches and lengths are feet.
    public static IReadOnlyList<SpringSpecification> Specifications { get; } =
    [
        new("a", 5m, 3, 16), new("b", 5m, 3, 18), new("c", 5m, 3, 20), new("d", 5m, 3, 24),
        new("e", 6m, 3, 16), new("f", 6m, 3, 18), new("g", 6m, 3, 20), new("h", 6m, 3, 24),
        new("i", 5.5m, 3, 16), new("j", 5.5m, 3, 18), new("k", 5.5m, 3, 20), new("l", 5.5m, 3, 24),
        new("m", 6m, 4, 24)
    ];

    // Columns: widths 0.8–3.4 m, in 0.2 m steps. Rows: heights 1.6–3.8 m.
    // The unlisted height rows 0.8–1.4 m are blank in the supplied matrix.
    private static readonly string[][] Rows =
    [
        "i i i i i i e e f f f i2 i2 i2".Split(' '), // 1.6
        "i i i i i i e e f f f i2 i2 i2".Split(' '), // 1.8
        "i i i i i i e e f f f i2 i2 i2".Split(' '), // 2.0
        "i i i i i i f f f f f i2 i2 i2".Split(' '), // 2.2
        "i i i i i e f f f f f i2 i2 i2".Split(' '), // 2.4
        "i i i i i e f f f h i2 i2 i2 i2".Split(' '), // 2.6
        "i i i i i f h h h i2 i2 i2 i2 i2".Split(' '), // 2.8
        "i i i i i f h h h i2 i2 i2 h2 h2".Split(' '), // 3.0
        "i i e e f f h i2 i2 i2 i2 h2 h2 h2".Split(' '), // 3.2
        "i i e e f h h i2 i2 i2 i2 h2 h2 h2".Split(' '), // 3.4
        "i i e e f h i2 i2 i2 i2 h2 h2 h2 h2".Split(' '), // 3.6
        "i i e e f h i2 i2 i2 i2 h2 h2 h2 h2".Split(' ')  // 3.8
    ];

    public static SpringSelection? Lookup(decimal height, decimal width)
    {
        if (height is < 0.8m or > 3.8m || width is < 0.8m or > 3.4m)
            return null;
        var roundedHeight = Math.Ceiling(height * 5m) / 5m;
        var roundedWidth = Math.Ceiling(width * 5m) / 5m;
        if (roundedHeight < 1.6m)
            return null;
        var cell = Rows[(int)((roundedHeight - 1.6m) * 5m)][(int)((roundedWidth - 0.8m) * 5m)];
        return new SpringSelection(Specifications.Single(s => s.Letter == cell[..1]), cell.EndsWith('2') ? 2 : 1);
    }

    public static SpringSelection Resolve(decimal height, decimal width, string? manualCode, int manualCount)
    {
        if (!string.IsNullOrWhiteSpace(manualCode))
        {
            var specification = Specifications.SingleOrDefault(s => s.Code == manualCode)
                ?? throw new BusinessRuleException("Select a valid spring specification.");
            _ = BarrelAssembly.WheelCount(manualCount);
            return new SpringSelection(specification, manualCount);
        }
        return Lookup(height, width)
            ?? throw new BusinessRuleException("No spring matrix entry for these dimensions. Select a spring specification and quantity manually.");
    }
}
