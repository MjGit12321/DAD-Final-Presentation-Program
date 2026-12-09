using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using JossSteel.Application;
using JossSteel.Domain;

namespace JossSteel.Desktop.ViewModels;

public partial class TakeoffRow : ObservableObject
{
    public TakeoffRow(EstimatesViewModel draft, string code, Material material, string quantity, int? extraIndex = null, string? label = null)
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
    public bool IsSlat => Code is "CURTAIN" or "COVER";
    public bool IsCover => Code == "COVER";
    public bool IsBarrel => !IsExtra && (Code is "BARREL-PIPE-S20" or "BARS-SQUARE-05" or "ROLLER" or "SPRING");
    public bool IsQuantityReadOnly => IsCover || Code is "SPRING" or "ROLLER";
    public bool IsPieceCount => Code is "GUIDE" or "SIDE-PLATE" or "BARREL-PIPE-S20" or "BARS-SQUARE-05" or "SPRING" or "ROLLER"
        || Code.StartsWith("CENTER-", StringComparison.Ordinal) || Code.StartsWith("FOOTBOLT-", StringComparison.Ordinal);
    public string UnitPrice => UnitPriceCents is long price ? Money.Format(price) + (IsSlat ? "/m" : "") : "Not priced";
    public string BillingDescription => IsSlat && TryQuantity(out var length)
        ? $"{Quantity} slats × {Draft.SlatLengthMetres:0.###} m = {length:0.###} m total" : "";
    public string Amount => TryQuantity(out var amount) && UnitPriceCents is long price
        ? Money.Format(Money.RoundCents(amount * price)) : "—";

    [ObservableProperty, NotifyPropertyChangedFor(nameof(Amount), nameof(BillingDescription))] private string quantity;
    // Edits stay separate from the BOM until the user confirms them.
    [ObservableProperty] private string pendingQuantity = "";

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
        if (decimal.Truncate(value) != value || Draft.SlatLengthMetres <= 0)
            return false;
        value *= Draft.SlatLengthMetres;
        return value <= 200_000;
    }

    partial void OnQuantityChanged(string value) => Draft.MaterialQuantityChanged(this);
}
