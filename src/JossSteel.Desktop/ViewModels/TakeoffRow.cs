using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using JossSteel.Application;
using JossSteel.Domain;

namespace JossSteel.Desktop.ViewModels;

public partial class TakeoffRow : ObservableObject
{
    public TakeoffRow(EstimatesViewModel draft, string code, Material material, string quantity, int? extraIndex = null, string? label = null, string? billingNote = null, decimal? cutLengthMetres = null)
    {
        Draft = draft;
        Code = code;
        MaterialId = material.Id;
        Name = label ?? (code switch { "CURTAIN" => "Slats", "COVER" => "Cover slats", _ => material.Name });
        Unit = code is "CURTAIN" or "COVER" ? "slats" : material.Unit;
        UnitPriceCents = material.UnitPriceCents;
        IsPlaceholderPrice = material.IsPlaceholderPrice;
        this.quantity = quantity;
        ExtraIndex = extraIndex;
        stockNote = billingNote;
        IsSixMetreStock = BarrelStockPlanner.IsStock(material);
        ExtraCutLengthMetres = cutLengthMetres;
    }

    public EstimatesViewModel Draft { get; }
    public string Code { get; }
    public int MaterialId { get; }
    public string Name { get; }
    public string Unit { get; }
    public long? UnitPriceCents { get; }
    public bool IsPlaceholderPrice { get; }
    public int? ExtraIndex { get; }
    public bool IsExtra => ExtraIndex.HasValue;
    public bool IsSixMetreStock { get; }
    public decimal? ExtraCutLengthMetres { get; }
    public bool HasExtraCutLength => ExtraCutLengthMetres.HasValue;
    public bool IsSlat => Code is "CURTAIN" or "COVER";
    public bool IsCover => Code == "COVER";
    public bool IsBarrel => !IsExtra && (Code is "BARREL-PIPE-S20" or "BARS-SQUARE-05" or "ROLLER" or "SPRING");
    private readonly string? stockNote;
    public bool IsPooledStockRequirement => HasExtraCutLength ||
        (!IsExtra && BarrelStockPlanner.IsStock(Code) && !Draft.HasMultiplePanels);
    private const string StockLengthSuffix = " — 6 m";
    public string CutMaterialName => Name.EndsWith(StockLengthSuffix, StringComparison.Ordinal) ? Name[..^StockLengthSuffix.Length] : Name;
    public decimal RequiredCutLengthMetres => ExtraCutLengthMetres ?? Draft.SlatLengthMetres;
    public string CutMeasurement => $"{RequiredCutLengthMetres:0.###} m";
    public string TotalCutMeasurement => TryQuantity(out var pieces) ? $"{pieces * RequiredCutLengthMetres:0.###} m" : "—";
    public string EditQuantityLabel => IsPooledStockRequirement ? "Required pieces" : $"New quantity ({Unit})";
    public bool HasBillingDescription => IsSlat || IsPooledStockRequirement || !string.IsNullOrEmpty(stockNote);
    public bool IsQuantityReadOnly => IsCover || Code is "SPRING" or "ROLLER" ||
        (!IsExtra && Draft.HasMultiplePanels && IsSixMetreStock);
    public bool IsPieceCount => Code is "GUIDE" or "SIDE-PLATE" or "BARREL-PIPE-S20" or "BARS-SQUARE-05" or "SPRING" or "ROLLER" or "FOOTBOLT"
        || IsSixMetreStock || Code.StartsWith("CENTER-", StringComparison.Ordinal) || Code.StartsWith("FOOTBOLT-", StringComparison.Ordinal);
    private string StockCostLocation => Draft.IsPanelChild ? "Shared stock" : "See costs";
    public string UnitPrice => IsPooledStockRequirement ? StockCostLocation : UnitPriceCents is long price ? Money.Format(price) + (IsSlat ? "/m" : "") : "Not priced";
    public decimal CutLengthMetres => IsCover ? Draft.SlatLengthMetres
        : Draft.SlatLengthMetres > 0 ? RollUpCurtain.CurtainLength(Draft.SlatLengthMetres) : 0;
    public string BillingDescription => IsPooledStockRequirement
        ? PanelStockDescription()
        : stockNote ?? (IsSlat && TryQuantity(out var length)
            ? $"{Quantity} slats × {CutLengthMetres:0.###} m = {length:0.###} m total{(IsCover ? "" : " · 3 cm clearance")}" : "");
    public string Amount => IsPooledStockRequirement ? StockCostLocation : TryQuantity(out var amount) && UnitPriceCents is long price
        ? Money.Format(Money.RoundCents(amount * price)) : "—";

    private string PanelStockDescription()
    {
        return $"{Quantity} pieces × {RequiredCutLengthMetres:0.###} m = {TotalCutMeasurement} required · stock purchase calculated in review";
    }

    [ObservableProperty, NotifyPropertyChangedFor(nameof(Amount), nameof(BillingDescription), nameof(TotalCutMeasurement))] private string quantity;
    // Edits stay separate from the BOM until the user confirms them.
    [ObservableProperty] private string pendingQuantity = "";
    [ObservableProperty] private string pendingCutLength = "";

    public bool TryQuantity(out decimal value)
    {
        if (!decimal.TryParse(Quantity, NumberStyles.AllowDecimalPoint, CultureInfo.CurrentCulture, out value) ||
            value <= 0 || value > (IsSlat ? 200_000 : 10_000) || decimal.Round(value, 3) != value)
            return false;
        if (!IsSlat)
        {
            if (Code == "BOTTOM" && decimal.Round(value, 1) != value)
                return false;
            return !IsPieceCount || decimal.Truncate(value) == value;
        }
        if (decimal.Truncate(value) != value || CutLengthMetres <= 0)
            return false;
        value *= CutLengthMetres;
        return value <= 200_000;
    }

    partial void OnQuantityChanged(string value) => Draft.MaterialQuantityChanged(this);
}
