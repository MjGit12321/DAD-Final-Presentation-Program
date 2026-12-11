using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JossSteel.Application;
using JossSteel.Domain;

namespace JossSteel.Desktop.ViewModels;

public partial class MaterialCatalogViewModel(MainViewModel workspace) : ObservableObject
{
    public MainViewModel Workspace => workspace;
    public event EventHandler? MaterialSaved;
    private const string AllCategories = "All categories";
    private List<Material> codeCatalog = [];
    internal IReadOnlyList<Material> AllMaterials => codeCatalog;
    public IReadOnlyList<string> FilterCategories => new[] { AllCategories }.Concat(Materials
        .Select(m => MaterialCodes.CategoryOf(m.Value)).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(c => c)).ToArray();
    public bool HasFilteredMaterials => FilteredMaterials.Count > 0;
    public string FilteredCount => $"{FilteredMaterials.Count} / {Materials.Count}";
    public string GeneratedMaterialCode
    {
        get
        {
            try
            {
                return MaterialCodes.NextCode(MaterialCodes.ResolveCategory(MaterialCode, codeCatalog), codeCatalog.Select(m => m.Code));
            }
            catch (BusinessRuleException) { return "—"; }
        }
    }
    public bool HasValidCategory => GeneratedMaterialCode != "—";
    public string CategoryStatus
    {
        get
        {
            if (!HasValidCategory)
                return "Select or type a category.";
            var category = MaterialCodes.ResolveCategory(MaterialCode, codeCatalog);
            return MaterialCodes.StandardCategories.Contains(category) || codeCatalog.Any(m => MaterialCodes.CategoryOf(m).Equals(category, StringComparison.OrdinalIgnoreCase))
                ? "Existing category" : "New category";
        }
    }
    public bool HasMaterials => Materials.Count > 0;
    public bool HasSelectedMaterial => SelectedMaterial is not null;
    public bool HasSelectedPlaceholderPrice => SelectedMaterial?.Value.IsPlaceholderPrice == true;
    [ObservableProperty] private string unitPrice = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(GeneratedMaterialCode), nameof(HasValidCategory), nameof(CategoryStatus))]
    private string materialCode = "";
    [ObservableProperty] private IReadOnlyList<string> categoryCodes = [];
    [ObservableProperty] private string materialName = "";
    [ObservableProperty] private string materialUnit = "";
    [ObservableProperty] private string newMaterialPrice = "";
    [ObservableProperty] private string searchText = "";
    [ObservableProperty] private string? selectedCategoryFilter = AllCategories;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasMaterials), nameof(FilterCategories))] private IReadOnlyList<Choice<Material>> materials = [];
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasFilteredMaterials), nameof(FilteredCount))]
    private IReadOnlyList<Choice<Material>> filteredMaterials = [];
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasSelectedMaterial), nameof(HasSelectedPlaceholderPrice))] private Choice<Material>? selectedMaterial;

    partial void OnSearchTextChanged(string value) => ApplyFilters();
    partial void OnSelectedCategoryFilterChanged(string? value) => ApplyFilters();
    partial void OnMaterialsChanged(IReadOnlyList<Choice<Material>> value) => ApplyFilters();

    private void ApplyFilters()
    {
        var search = (SearchText ?? "").Trim();
        FilteredMaterials = Materials.Where(item =>
        {
            var material = item.Value;
            var category = MaterialCodes.CategoryOf(material);
            return (string.IsNullOrEmpty(SelectedCategoryFilter) || SelectedCategoryFilter == AllCategories ||
                    category.Equals(SelectedCategoryFilter, StringComparison.OrdinalIgnoreCase)) &&
                (search.Length == 0 || material.Name.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                    material.Code.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                    category.Contains(search, StringComparison.OrdinalIgnoreCase));
        }).ToArray();
        if (SelectedMaterial is not null && !FilteredMaterials.Contains(SelectedMaterial))
            SelectedMaterial = null;
    }

    partial void OnSelectedMaterialChanged(Choice<Material>? value)
    {
        UnitPrice = value?.Value.UnitPriceCents is long cents ? (cents / 100m).ToString("0.00") : "";
    }

    [RelayCommand]
    private Task SavePriceAsync() => workspace.RunAsync(async () =>
    {
        var material = SelectedMaterial?.Value ?? throw new BusinessRuleException("Select a catalog material.");
        await workspace.Service.SetPriceAsync(material.Id, MainViewModel.Number(UnitPrice, "Unit price"));
        await ReloadAsync(materialId: material.Id);
        workspace.Status = "Unit price saved for future estimates.";
    });

    [RelayCommand]
    private Task AddMaterialAsync() => workspace.RunAsync(async () =>
    {
        var id = await workspace.Service.AddMaterialInCategoryAsync(MaterialCode, MaterialName, MaterialUnit,
            MainViewModel.Number(NewMaterialPrice, "Unit price"));
        MaterialName = MaterialUnit = NewMaterialPrice = "";
        SearchText = "";
        SelectedCategoryFilter = AllCategories;
        await ReloadAsync(materialId: id);
        MaterialCode = SelectedMaterial?.Value.CategoryCode ?? MaterialCode;
        workspace.Status = "Material added.";
        MaterialSaved?.Invoke(this, EventArgs.Empty);
    });

    internal async Task ReloadAsync(int? materialId = null)
    {
        materialId ??= SelectedMaterial?.Value.Id;
        var extraId = workspace.Estimates.ExtraMaterial?.Value.Id;
        codeCatalog = await workspace.Service.MaterialsAsync();
        CategoryCodes = MaterialCodes.StandardCategories.Concat(codeCatalog
            .Where(m => m.Code is not ("CURTAIN" or "HARDWARE" or "LOCK"))
            .Select(MaterialCodes.CategoryOf).Where(c => c.Length <= 16).OrderBy(c => c))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        Materials = codeCatalog.Where(m => m.Code is not ("CURTAIN" or "HARDWARE" or "GUIDE" or "SPRING" or "LOCK")).Select(m => new Choice<Material>(m,
            $"{m.Name} ({m.Unit}){(BarrelStockPlanner.IsStock(m) ? " · 6 m" : "")} • {(m.UnitPriceCents is long cents ? Money.Format(cents) : "price needed")}")).ToArray();
        SelectedMaterial = FilteredMaterials.FirstOrDefault(m => m.Value.Id == materialId);
        workspace.Estimates.ExtraMaterial = Materials.FirstOrDefault(m => m.Value.Id == extraId);
        workspace.Estimates.RefreshSlatRate();
        OnPropertyChanged(nameof(GeneratedMaterialCode));
        OnPropertyChanged(nameof(HasValidCategory));
        OnPropertyChanged(nameof(CategoryStatus));
    }
}
