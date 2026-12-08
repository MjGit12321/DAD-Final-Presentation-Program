using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JossSteel.Application;
using JossSteel.Domain;

namespace JossSteel.Desktop.ViewModels;

public partial class MaterialCatalogViewModel(MainViewModel workspace) : ObservableObject
{
    public bool HasMaterials => Materials.Count > 0;
    public bool HasSelectedMaterial => SelectedMaterial is not null;
    [ObservableProperty] private string unitPrice = "";
    [ObservableProperty] private string materialCode = "";
    [ObservableProperty] private string materialName = "";
    [ObservableProperty] private string materialUnit = "";
    [ObservableProperty] private string newMaterialPrice = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasMaterials))] private IReadOnlyList<Choice<Material>> materials = [];
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasSelectedMaterial))] private Choice<Material>? selectedMaterial;

    partial void OnSelectedMaterialChanged(Choice<Material>? value) => UnitPrice =
        value?.Value.UnitPriceCents is long cents ? (cents / 100m).ToString("0.00") : "";

    [RelayCommand]
    private Task SavePriceAsync() => workspace.RunAsync(async () =>
    {
        var material = SelectedMaterial?.Value ?? throw new BusinessRuleException("Select a catalog material.");
        await workspace.Service.SetPriceAsync(material.Id, MainViewModel.Number(UnitPrice, "Unit price"));
        await ReloadAsync(materialId: material.Id);
        workspace.Estimates.InvalidateEstimate();
        workspace.Status = "Unit price saved for future estimates.";
    });

    [RelayCommand]
    private Task AddMaterialAsync() => workspace.RunAsync(async () =>
    {
        var id = await workspace.Service.AddMaterialAsync(MaterialCode, MaterialName, MaterialUnit,
            MainViewModel.Number(NewMaterialPrice, "Unit price"));
        MaterialCode = MaterialName = MaterialUnit = NewMaterialPrice = "";
        await ReloadAsync(materialId: id);
        workspace.Status = "Material added.";
    });

    internal async Task ReloadAsync(int? materialId = null)
    {
        materialId ??= SelectedMaterial?.Value.Id;
        var extraId = workspace.Estimates.ExtraMaterial?.Value.Id;
        Materials = (await workspace.Service.MaterialsAsync()).Select(m => new Choice<Material>(m,
            $"{m.Name} ({m.Unit}) • {(m.UnitPriceCents is long cents ? Money.Format(cents) : "price needed")}")).ToArray();
        SelectedMaterial = Materials.FirstOrDefault(m => m.Value.Id == materialId);
        workspace.Estimates.ExtraMaterial = Materials.FirstOrDefault(m => m.Value.Id == extraId);
        workspace.Estimates.RefreshSlatRate();
    }
}
