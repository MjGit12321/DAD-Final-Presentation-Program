using System.Globalization;
using System.Text.RegularExpressions;
using JossSteel.Domain;

namespace JossSteel.Application;

public static class MaterialCodes
{
    public static IReadOnlyList<string> StandardCategories { get; } = ["BARS", "SLATS", "PLATES", "GUIDE", "SPRING", "WHEELS", "BARREL"];
    public static string NormalizeCategory(string value)
    {
        var code = Regex.Replace((value ?? "").Trim().ToUpperInvariant(), @"\s+", "-");
        code = Regex.Replace(code, "-{2,}", "-");
        code = code switch
        {
            "SLAT" or "STEEL-SLATS" or "STEEL-CURTAIN" => "SLATS",
            "SIDE-GUIDE" or "SIDE-GUIDES" or "CENTER-GUIDE" or "GUIDE-RAIL" => "GUIDE",
            "BAR" or "BOTTOM" or "BOTTOM-BAR" or "SQUARE-BAR" or "ANGLE-BAR" => "BARS",
            "PLATE" or "SIDE-PLATE" or "SIDE-PLATES" => "PLATES",
            "WHEEL" or "ROLLER" or "ROLLERS" or "ROLLER-WHEEL" => "WHEELS",
            "SPRINGS" => "SPRING",
            "BARREL-ASSEMBLY" => "BARREL",
            _ => code
        };
        if (code.Length is < 1 or > 16 || !Regex.IsMatch(code, "^[A-Z0-9]+(?:-[A-Z0-9]+)*$"))
            throw new BusinessRuleException("Use a category code of 1–16 letters, digits, or hyphens.");
        return code;
    }

    public static string CategoryOf(Material material)
    {
        if (!string.IsNullOrWhiteSpace(material.CategoryCode))
            return NormalizeCategory(material.CategoryCode);
        if (material.Code.StartsWith("SLAT-", StringComparison.OrdinalIgnoreCase))
            return "SLATS";
        if (material.Code.StartsWith("SIDE-PLATE-", StringComparison.OrdinalIgnoreCase))
            return "PLATES";
        var category = Regex.Replace(material.Code.ToUpperInvariant(), @"-\d+$", "");
        // Legacy custom identifiers may exceed the new category length limit.
        try { return NormalizeCategory(category); }
        catch (BusinessRuleException) { return category; }
    }

    public static string ResolveCategory(string input, IReadOnlyList<Material> materials)
    {
        var existing = materials.FirstOrDefault(m => string.Equals(m.Code, input?.Trim(), StringComparison.OrdinalIgnoreCase));
        return NormalizeCategory(existing is null ? input ?? "" : CategoryOf(existing));
    }

    public static string NextCode(string category, IEnumerable<string> existingCodes)
    {
        category = NormalizeCategory(category);
        var prefix = category + "-";
        var highest = 0;
        foreach (var code in existingCodes)
        {
            var split = code.LastIndexOf('-');
            if (split <= 0)
                continue;
            string existingCategory;
            try { existingCategory = NormalizeCategory(code[..split]); }
            catch (BusinessRuleException) { continue; }
            if (existingCategory != category)
                continue;
            var suffix = code[(split + 1)..];
            if (int.TryParse(suffix, NumberStyles.None, CultureInfo.InvariantCulture, out var number))
                highest = Math.Max(highest, number);
        }
        if (highest >= 9_999_999)
            throw new BusinessRuleException("This category has reached its material-code limit.");
        return prefix + (highest + 1).ToString("D3", CultureInfo.InvariantCulture);
    }
}
