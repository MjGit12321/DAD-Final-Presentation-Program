using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JossSteel.Application;
using JossSteel.Domain;

namespace JossSteel.Desktop.ViewModels;

public sealed record CostRow(string Material, string Quantity, string UnitPrice, string Amount);

public partial class EstimatesViewModel(MainViewModel workspace) : ObservableObject
{
    public MaterialCatalogViewModel Catalog => workspace.Catalog;
    public ProjectsViewModel Projects => workspace.Projects;
    public IReadOnlyList<decimal> SlatThicknessOptions { get; } = [0.4m, 0.5m];
    public IReadOnlyList<string> SlatColorOptions { get; } = ["Silver", "Blue", "Beige"];
    public string SlatRateSummary
    {
        get
        {
            if (SelectedSlatThickness is not (0.4m or 0.5m) || SelectedSlatColor is not ("Silver" or "Blue" or "Beige"))
                return "Select a slat thickness and color.";
            var code = RollUpCurtain.MaterialCode(SelectedSlatThickness, RollUpCurtain.IsColored(SelectedSlatColor));
            var material = Catalog.Materials.FirstOrDefault(m => m.Value.Code == code)?.Value;
            return material?.UnitPriceCents is long price
                ? $"{Money.Format(price)} per linear metre" : "Set a price for this slat option in Materials.";
        }
    }
    public string PreviewMaterialTotal => reviewedEstimate is { } e ? Money.Format(e.Lines.Sum(l => l.TotalCents)) : "—";
    public string PreviewLaborTotal => reviewedEstimate is { } e ? Money.Format(e.LaborCents) : "—";
    public string PreviewExpensesTotal => reviewedEstimate is { } e ? Money.Format(e.ExpensesCents) : "—";
    public string PreviewMarkupTotal => reviewedEstimate is { } e ? Money.Format(e.MarkupCents) : "—";
    public string PreviewGrandTotal => reviewedEstimate is { } e ? Money.Format(e.TotalCents) : "—";
    public string EstimateCount => $"{Estimates.Count} {(Estimates.Count == 1 ? "estimate" : "estimates")}";
    public bool HasPreview => PreviewLines.Count > 0;
    public bool HasSavedEstimate => SavedLines.Count > 0;
    public string SlatCountSummary => decimal.TryParse(Height, System.Globalization.NumberStyles.AllowDecimalPoint,
        System.Globalization.CultureInfo.CurrentCulture, out var height) && height is >= 0.1m and <= 100m && decimal.Round(height, 3) == height
        ? $"{RollUpCurtain.SlatCount(height)} slats · {height * 1000m:0.###} mm ÷ 62 mm, rounded up"
        : "Enter a valid height to calculate the number of slats.";
    private readonly List<ExtraMaterial> extraItems = [];
    public ObservableCollection<string> ExtraDescriptions { get; } = [];
    private Estimate? reviewedEstimate;
    private int draftVersion;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(SlatCountSummary))] private string height = "";
    [ObservableProperty] private string width = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(SlatRateSummary))] private decimal selectedSlatThickness = 0.4m;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(SlatRateSummary))] private string selectedSlatColor = "Silver";
    [ObservableProperty] private string labor = "0";
    [ObservableProperty] private string expenses = "0";
    [ObservableProperty] private string markup = "0";
    [ObservableProperty] private string quantity = "1";
    [ObservableProperty] private string estimateSummary = "";
    [ObservableProperty] private string savedEstimateSummary = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasPreview), nameof(PreviewMaterialTotal), nameof(PreviewLaborTotal),
        nameof(PreviewExpensesTotal), nameof(PreviewMarkupTotal), nameof(PreviewGrandTotal))]
    private IReadOnlyList<CostRow> previewLines = [];
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasSavedEstimate))] private IReadOnlyList<CostRow> savedLines = [];
    [ObservableProperty, NotifyPropertyChangedFor(nameof(EstimateCount))] private IReadOnlyList<Choice<Estimate>> estimates = [];
    [ObservableProperty] private Choice<Material>? extraMaterial;
    [ObservableProperty] private string? selectedExtra;
    [ObservableProperty] private Choice<Estimate>? selectedEstimate;

    partial void OnSelectedEstimateChanged(Choice<Estimate>? value)
    {
        SavedEstimateSummary = value is null ? "" : Summary(value.Value);
        SavedLines = value is null ? [] : Lines(value.Value);
    }

    partial void OnHeightChanged(string value) => InvalidateEstimate();
    partial void OnWidthChanged(string value) => InvalidateEstimate();
    partial void OnSelectedSlatThicknessChanged(decimal value) => InvalidateEstimate();
    partial void OnSelectedSlatColorChanged(string value) => InvalidateEstimate();
    internal void RefreshSlatRate() => OnPropertyChanged(nameof(SlatRateSummary));
    partial void OnLaborChanged(string value) => InvalidateEstimate();
    partial void OnExpensesChanged(string value) => InvalidateEstimate();
    partial void OnMarkupChanged(string value) => InvalidateEstimate();

    [RelayCommand]
    private void OpenProjects() => workspace.ActiveTab = 2;

    [RelayCommand]
    private void ReviewQuotation() => workspace.ActiveTab = 3;

    [RelayCommand]
    private Task AddExtraAsync() => workspace.RunAsync(() =>
    {
        var material = ExtraMaterial?.Value ?? throw new BusinessRuleException("Select an extra material.");
        var quantity = MainViewModel.Number(Quantity, "Quantity");
        if (quantity is <= 0 or > 10_000 || decimal.Round(quantity, 3) != quantity)
            throw new BusinessRuleException("Enter a quantity from 0.001 to 10,000 with at most three decimal places.");
        extraItems.Add(new ExtraMaterial(material.Id, quantity));
        ExtraDescriptions.Add($"{extraItems.Count}. {material.Name} — {quantity:0.###} {material.Unit}");
        InvalidateEstimate();
        workspace.Status = "Extra material added to the draft.";
        return Task.CompletedTask;
    });

    [RelayCommand]
    private Task RemoveExtraAsync() => workspace.RunAsync(() =>
    {
        var index = SelectedExtra is null ? -1 : ExtraDescriptions.IndexOf(SelectedExtra);
        if (index < 0)
            throw new BusinessRuleException("Select an extra to remove.");
        extraItems.RemoveAt(index);
        ExtraDescriptions.RemoveAt(index);
        for (var i = index; i < ExtraDescriptions.Count; i++)
            ExtraDescriptions[i] = $"{i + 1}{ExtraDescriptions[i][ExtraDescriptions[i].IndexOf('.')..]}";
        InvalidateEstimate();
        workspace.Status = "Extra material removed.";
        return Task.CompletedTask;
    });

    [RelayCommand]
    private Task PreviewEstimateAsync() => workspace.RunAsync(async () =>
    {
        InvalidateEstimate();
        var version = draftVersion;
        var estimate = await workspace.Service.PreviewEstimateAsync(Input());
        if (version != draftVersion)
            return;
        reviewedEstimate = estimate;
        EstimateSummary = Summary(reviewedEstimate);
        PreviewLines = Lines(reviewedEstimate);
        workspace.Status = "Review the estimate before saving.";
    });

    [RelayCommand]
    private Task SaveEstimateAsync() => workspace.RunAsync(async () =>
    {
        var preview = reviewedEstimate ?? throw new BusinessRuleException("Preview the estimate before saving.");
        var saved = await workspace.Service.SaveEstimateAsync(Input(), preview);
        InvalidateEstimate();
        await workspace.LoadProjectRecordsAsync(saved.Id);
        workspace.Status = $"Estimate #{saved.Id} saved.";
    });

    internal void ReplaceRecords(List<Estimate> records, int? estimateId)
    {
        estimateId ??= SelectedEstimate?.Value.Id;
        Estimates = records.Select(e => new Choice<Estimate>(e,
            $"Estimate #{e.Id} • {e.HeightMetres:0.###} × {e.WidthMetres:0.###} m • {Money.Format(e.TotalCents)}")).ToArray();
        SelectedEstimate = Estimates.FirstOrDefault(e => e.Value.Id == estimateId) ?? Estimates.FirstOrDefault();
    }

    internal void ResetDraft()
    {
        Height = Width = "";
        SelectedSlatThickness = 0.4m;
        SelectedSlatColor = "Silver";
        Labor = Expenses = Markup = "0";
        Quantity = "1";
        ExtraMaterial = null;
        SelectedExtra = null;
        extraItems.Clear();
        ExtraDescriptions.Clear();
        InvalidateEstimate();
    }

    internal void InvalidateEstimate()
    {
        draftVersion++;
        reviewedEstimate = null;
        EstimateSummary = "";
        PreviewLines = [];
    }

    private EstimateInput Input() => new(workspace.ProjectId(), MainViewModel.Number(Height, "Height"), MainViewModel.Number(Width, "Width"),
        MainViewModel.Number(Labor, "Labor"), MainViewModel.Number(Expenses, "Other expenses"), MainViewModel.Number(Markup, "Markup"),
        extraItems.ToArray(), SelectedSlatThickness, SelectedSlatColor);

    private static string Summary(Estimate e) =>
        (e.SlatCount is int count ? $"Slats {count} (62 mm effective width)  •  " : "") +
        $"Materials {Money.Format(e.Lines.Sum(l => l.TotalCents))}  •  Labor {Money.Format(e.LaborCents)}  •  " +
        $"Expenses {Money.Format(e.ExpensesCents)}  •  Markup {Money.Format(e.MarkupCents)}  •  Total {Money.Format(e.TotalCents)}";

    private static CostRow[] Lines(Estimate e) => e.Lines.Select(l => new CostRow(
        $"{l.Name}{(l.IsExtra ? " (extra)" : "")}", $"{l.Quantity:0.###} {l.Unit}",
        Money.Format(l.UnitPriceCents), Money.Format(l.TotalCents))).ToArray();
}
