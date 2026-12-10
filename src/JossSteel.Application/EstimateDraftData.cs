namespace JossSteel.Application;

// Raw input allows an unfinished draft to be saved without inventing quantities or prices.
public sealed record DraftMaterialRow(string Code, int MaterialId, string Quantity, bool IsExtra, decimal? CutLengthMetres = null);
public sealed record EstimateDraftData(string Height, string Width, string Labor, string Expenses, string Markup,
    decimal SlatThickness, string SlatColor, int SidePlateInches, int SpringCount, string? ManualSpringCode,
    IReadOnlyList<string> ExcludedCodes, IReadOnlyList<DraftMaterialRow> Rows,
    int? QuotationId, int? QuotationVersion, string Discount, string ChangeReason,
    IReadOnlyList<EstimateDraftData>? Panels = null);
