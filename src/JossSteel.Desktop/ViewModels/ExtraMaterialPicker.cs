using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using JossSteel.Domain;

namespace JossSteel.Desktop.ViewModels;

public partial class EstimatesViewModel
{
    [ObservableProperty] private string extraMaterialSearch = "";

    public IReadOnlyList<Choice<Material>> ExtraMaterialOptions => Catalog.Materials
        .Select(m => new Choice<Material>(m.Value, $"{m.Value.Code} · {m.Caption}")).ToArray();
    public bool HasExtraMaterialOptions => ExtraMaterialOptions.Count > 0;

    internal void AttachExtraMaterialPicker() => Catalog.PropertyChanged += OnExtraCatalogChanged;

    private void OnExtraCatalogChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName != nameof(MaterialCatalogViewModel.Materials)) return;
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
        ExtraMaterial = null;
        ExtraMaterialSearch = "";
        Quantity = "1";
    }
}
