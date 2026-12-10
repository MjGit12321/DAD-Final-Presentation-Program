namespace JossSteel.Domain;

public sealed class Customer
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string PhoneNumber { get; set; } = "";
    public string Email { get; set; } = "";
}

public sealed class Project
{
    public int Id { get; set; }
    public int CustomerId { get; set; }
    public Customer Customer { get; set; } = null!;
    public string Name { get; set; } = "";
    public string Address { get; set; } = "";
    public string Company { get; set; } = "";
    public int NextDraftNumber { get; set; } = 1;
    public int NextQuotationNumber { get; set; } = 1;
}

public sealed class Material
{
    public bool IsSixMetreStock { get; set; }
    public int Id { get; set; }
    public string Code { get; set; } = "";
    public string? CategoryCode { get; set; }
    public string Name { get; set; } = "";
    public string Unit { get; set; } = "";
    public long? UnitPriceCents { get; set; }
    public bool IsPlaceholderPrice { get; set; }
}

public sealed class Estimate
{
    public int PanelCount { get; set; } = 1;
    public string PanelsJson { get; set; } = "[]";
    public int Id { get; set; }
    public string RecordName { get; set; } = "";
    public int RecordNumber { get; set; }
    public bool IsDraft { get; set; }
    public bool IsDraftHistory { get; set; }
    public string? DraftJson { get; set; }
    public int Version { get; set; }
    public int ProjectId { get; set; }
    public decimal HeightMetres { get; set; }
    public decimal WidthMetres { get; set; }
    public int? SlatCount { get; set; }
    public int? CoverSlatCount { get; set; }
    public int? SidePlateInches { get; set; }
    public decimal? SideGuideLengthFeet { get; set; }
    public int? SpringCount { get; set; }
    public string ExcludedMaterialCodesJson { get; set; } = "[]";
    public decimal? SlatThicknessMillimetres { get; set; }
    public bool? SlatsColored { get; set; }
    public string? SlatColor { get; set; }
    public long LaborCents { get; set; }
    public long ExpensesCents { get; set; }
    public decimal MarkupPercent { get; set; }
    public long MarkupCents { get; set; }
    public long TotalCents { get; set; }
    public string RuleSet { get; set; } = "";
    public DateTime CreatedUtc { get; set; }
    public List<EstimateLine> Lines { get; set; } = [];
}

public sealed class EstimateLine
{
    public bool IsStockPurchase { get; set; }
    public int PanelNumber { get; set; } = 1;
    public int Id { get; set; }
    public int EstimateId { get; set; }
    public int MaterialId { get; set; }
    public string Name { get; set; } = "";
    public string Unit { get; set; } = "";
    public bool IsExtra { get; set; }
    public decimal Quantity { get; set; }
    public long UnitPriceCents { get; set; }
    public long TotalCents { get; set; }
}

public sealed class Quotation
{
    public int Id { get; set; }
    public string Remarks { get; set; } = "";
    public string RecordName { get; set; } = "";
    public int RecordNumber { get; set; }
    public int EstimateId { get; set; }
    public long OriginalCents { get; set; }
    public long CurrentCents { get; set; }
    public int RevisionNumber { get; set; }
    public DateTime CreatedUtc { get; set; }
    public List<QuotationRevision> Revisions { get; set; } = [];
}

public sealed class QuotationRevision
{
    public int Id { get; set; }
    public int QuotationId { get; set; }
    public int Number { get; set; }
    public long PreviousCents { get; set; }
    public long NewCents { get; set; }
    public DateTime CreatedUtc { get; set; }
    public string Reason { get; set; } = "";
    public string Kind { get; set; } = "Discount";
    public int? PreviousEstimateId { get; set; }
    public int? NewEstimateId { get; set; }
}
