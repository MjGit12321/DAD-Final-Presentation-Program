using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using JossSteel.Application;
using JossSteel.Domain;

namespace JossSteel.Desktop.ViewModels;

public partial class EstimatesViewModel
{
    [ObservableProperty] private string extraMaterialSearch = "";
    [ObservableProperty] private string extraCutLength = "";
    private const string AllExtraCategories = "All codes";
    [ObservableProperty] private string extraCategory = AllExtraCategories;
    public IReadOnlyList<string> ExtraCategories => new[] { AllExtraCategories }.Concat(Catalog.Materials
        .Select(m => MaterialCodes.CategoryOf(m.Value)).Distinct(StringComparer.OrdinalIgnoreCase)
        .OrderBy(category => category, StringComparer.OrdinalIgnoreCase)).ToArray();

    partial void OnExtraCategoryChanged(string value)
    {
        ExtraMaterial = null;
        ExtraMaterialSearch = "";
        OnPropertyChanged(nameof(ExtraMaterialOptions));
        OnPropertyChanged(nameof(HasExtraMaterialOptions));
    }
    public bool UsesStockCutLength => !HasMultiplePanels && ExtraMaterial is { } selected && BarrelStockPlanner.IsStock(selected.Value);
    public string ExtraQuantityLabel => UsesStockCutLength ? "Cut pieces" : "Quantity";
    public bool HasExtraMaterialSelection => ExtraMaterial is not null;
    public string ExtraSelectedPrice => ExtraMaterial?.Value is { } material
        ? (material.UnitPriceCents is long price ? $"{Money.Format(price)} / {material.Unit}" : "Price needed") : "—";
    public string ExtraSelectedDetails => ExtraMaterial?.Value is { } material
        ? $"{material.Code} · {(BarrelStockPlanner.IsStock(material) ? "6 m per piece" : material.Unit)}" : "";

    partial void OnExtraMaterialChanged(Choice<Material>? value)
    {
        ExtraCutLength = UsesStockCutLength ? Width : "";
        OnPropertyChanged(nameof(UsesStockCutLength));
        OnPropertyChanged(nameof(ExtraQuantityLabel));
        OnPropertyChanged(nameof(HasExtraMaterialSelection));
        OnPropertyChanged(nameof(ExtraSelectedPrice));
        OnPropertyChanged(nameof(ExtraSelectedDetails));
    }

    public IReadOnlyList<Choice<Material>> ExtraMaterialOptions => Catalog.Materials
        .Where(m => string.IsNullOrEmpty(ExtraCategory) || ExtraCategory == AllExtraCategories ||
            MaterialCodes.CategoryOf(m.Value).Equals(ExtraCategory, StringComparison.OrdinalIgnoreCase))
        .OrderBy(m => MaterialCodes.CategoryOf(m.Value), StringComparer.OrdinalIgnoreCase)
        .ThenBy(m => m.Value.Name, StringComparer.OrdinalIgnoreCase)
        .Select(m => new Choice<Material>(m.Value, $"{m.Value.Name} · {m.Value.Code}")).ToArray();
    public bool HasExtraMaterialOptions => ExtraMaterialOptions.Count > 0;

    internal void AttachExtraMaterialPicker() => Catalog.PropertyChanged += OnExtraCatalogChanged;

    private void OnExtraCatalogChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName != nameof(MaterialCatalogViewModel.Materials)) return;
        OnPropertyChanged(nameof(ExtraCategories));
        OnPropertyChanged(nameof(ExtraMaterialOptions));
        OnPropertyChanged(nameof(HasExtraMaterialOptions));
    }

    partial void OnExtraMaterialSearchChanged(string value)
    {
        if (ExtraMaterial is { } selected && !string.Equals(value, selected.Caption, StringComparison.OrdinalIgnoreCase))
            ExtraMaterial = null;
    }

    internal void ResetExtraMaterialPicker()
    {
        ExtraCategory = AllExtraCategories;
        ExtraMaterial = null;
        ExtraMaterialSearch = "";
        Quantity = "1";
        ExtraCutLength = "";
    }
}
