using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JossSteel.Application;
using JossSteel.Domain;

namespace JossSteel.Desktop.ViewModels;

public sealed record CostRow(string Material, string Quantity, string UnitPrice, string Amount,
    string Measurement = "—", string PieceQuantity = "—", string TotalMeasurement = "—", string CutDetails = "", string SectionHeading = "")
{
    public bool HasCutDetails => CutDetails.Length > 0;
    public bool HasSectionHeading => SectionHeading.Length > 0;
    internal static string PanelHeading(Estimate estimate, EstimateLine line, HashSet<int> shownPanels) =>
        !shownPanels.Add(line.PanelNumber) ? "" : estimate.PanelCount <= 1 ? "Panel 1"
        : line.PanelNumber == 0 ? "Common materials" : $"Panel {line.PanelNumber}";
}

public partial class EstimatesViewModel(MainViewModel workspace, bool isPanelChild = false) : ObservableObject
{
    internal bool IsPanelChild => isPanelChild;
    internal Action? PanelPreviewChanged { get; set; }
    public event EventHandler? ExtraAdded;
    private MainViewModel Workspace => workspace;
    public MaterialCatalogViewModel Catalog => workspace.Catalog;
    public ProjectsViewModel Projects => workspace.Projects;
    public IReadOnlyList<decimal> SlatThicknessOptions { get; } = [0.4m, 0.5m];
    public IReadOnlyList<string> SlatColorOptions { get; } = ["Silver", "Blue", "Beige"];
    public IReadOnlyList<int> SidePlateOptions { get; } = [13, 14];
    public IReadOnlyList<int> SpringOptions { get; } = [1, 2];
    public IReadOnlyList<SpringSpecification> SpringSpecifications => SpringMatrix.Specifications;
    private SpringSelection? AutomaticSpring
    {
        get
        {
            try { return SpringMatrix.Lookup(MainViewModel.Number(Height, "Height"), MainViewModel.Number(Width, "Width")); }
            catch (BusinessRuleException) { return null; }
        }
    }
    private SpringSelection? CurrentSpring => SelectedManualSpring is { } specification && SelectedSpringCount is 1 or 2
        ? new SpringSelection(specification, SelectedSpringCount) : AutomaticSpring;
    public bool HasSpringControls => HasTakeoffRows;
    public SpringSpecification? SpringChoice
    {
        get => CurrentSpring?.Specification;
        set
        {
            if (value is null) return;
            if (SelectedManualSpring is null) SelectedSpringCount = CurrentSpring?.Count ?? SelectedSpringCount;
            SelectedManualSpring = value;
        }
    }
    public int SpringQuantity
    {
        get => CurrentSpring?.Count ?? SelectedSpringCount;
        set
        {
            var specification = CurrentSpring?.Specification;
            SelectedSpringCount = value;
            SelectedManualSpring = specification;
        }
    }
    public string SpringSummary => CurrentSpring is { } spring
        ? $"{spring.Specification.Name} · {spring.Count} {(spring.Count == 1 ? "spring" : "springs")} · {spring.WheelCount} wheels"
        : "No matrix entry. Select springs manually.";
    private readonly HashSet<string> excludedMaterials = new(StringComparer.Ordinal);
    public bool HasRemovedMaterials => excludedMaterials.Count > 0;
    public IReadOnlyList<TakeoffRow> DoorRows => TakeoffRows.Where(r => !r.IsBarrel && !r.IsExtra).ToArray();
    public IReadOnlyList<TakeoffRow> BarrelRows => TakeoffRows.Where(r => r.IsBarrel && !r.IsPooledStockRequirement).ToArray();
    public IReadOnlyList<TakeoffRow> CutRows => TakeoffRows.Where(r => r.IsPooledStockRequirement).ToArray();
    public bool HasCutRows => CutRows.Count > 0;
    public IReadOnlyList<TakeoffRow> ExtraRows => TakeoffRows.Where(r => r.IsExtra && !r.IsPooledStockRequirement).ToArray();
    public bool HasExtraRows => ExtraRows.Count > 0;
    public bool HasTemporaryPrices => reviewedEstimate is { } priced
        ? priced.Lines.Any(l => Catalog.AllMaterials.Any(m => m.Id == l.MaterialId && m.IsPlaceholderPrice))
        : TakeoffRows.Any(r => r.IsPlaceholderPrice && !r.IsPooledStockRequirement) ||
            (HasMultiplePanels && PanelEditors.Any(p => p.Draft.HasTemporaryPrices));
    private decimal AutomaticGuideLengthFeet
    {
        get
        {
            try { return SinglePanelParts.GuideLength(ProjectGuideHeight ?? MainViewModel.Number(Height, "Height")); }
            catch (BusinessRuleException) { return 0; }
        }
    }
    public string CoverSummary => SelectedSidePlateInches is 13 or 14
        ? $"{SinglePanelParts.CoverSlats(SelectedSidePlateInches)} cover slats" : "Select side plates.";
    public decimal SlatLengthMetres => decimal.TryParse(Width, System.Globalization.NumberStyles.AllowDecimalPoint,
        System.Globalization.CultureInfo.CurrentCulture, out var width) && width is >= 0.1m and <= 100m ? width : 0;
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
    public string ReviewMeasurements => reviewedEstimate is { } e ? PanelMaterials.Measurements(e) : "";
    public string EstimateCount => $"{Estimates.Count} {(Estimates.Count == 1 ? "estimate" : "estimates")}";
    public bool HasPreview => reviewedEstimate is not null && !draftSaved;
    public bool HasSavedEstimate => SelectedEstimate?.Value.IsDraft == false && SavedLines.Count > 0;
    public string SlatCountSummary => decimal.TryParse(Height, System.Globalization.NumberStyles.AllowDecimalPoint,
        System.Globalization.CultureInfo.CurrentCulture, out var height) && height is >= 0.1m and <= 100m && decimal.Round(height, 3) == height
        ? $"Suggested curtain: {RollUpCurtain.SlatCount(height)} slats"
        : "Enter height and width.";
    private readonly List<ExtraMaterial> extraItems = [];
    private readonly List<string> extraKeys = [];
    private int nextExtraKey;
    private bool resettingDraft;
    private bool draftSaved;
    public ObservableCollection<string> ExtraDescriptions { get; } = [];
    private Estimate? reviewedEstimate;
    private int draftVersion;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(SlatCountSummary))] private string height = "";
    [ObservableProperty] private string width = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(SlatRateSummary))] private decimal selectedSlatThickness = 0.4m;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(SlatRateSummary))] private string selectedSlatColor = "Silver";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CoverSummary))] private int selectedSidePlateInches = 13;
    [ObservableProperty] private int selectedSpringCount = 1;
    [ObservableProperty] private SpringSpecification? selectedManualSpring;
    [ObservableProperty] private string labor = "0";
    [ObservableProperty] private string expenses = "0";
    [ObservableProperty] private string markup = "10";
    [ObservableProperty] private string quantity = "1";
    [ObservableProperty] private string estimateSummary = "";
    [ObservableProperty] private string savedEstimateSummary = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasTakeoffRows), nameof(DoorRows), nameof(BarrelRows), nameof(CutRows), nameof(HasCutRows), nameof(ExtraRows), nameof(HasExtraRows), nameof(HasTemporaryPrices))] private IReadOnlyList<TakeoffRow> takeoffRows = [];
    [ObservableProperty] private string takeoffFeedback = "Enter height and width.";
    public bool HasTakeoffRows => TakeoffRows.Count > 0;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasPreview), nameof(PreviewMaterialTotal), nameof(PreviewLaborTotal),
        nameof(PreviewExpensesTotal), nameof(PreviewMarkupTotal), nameof(PreviewGrandTotal), nameof(PreviewDiscountTotal), nameof(PreviewFinalTotal), nameof(CanFinalize), nameof(ReviewMeasurements), nameof(HasTemporaryPrices))]
    private IReadOnlyList<CostRow> previewLines = [];
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasSavedEstimate))] private IReadOnlyList<CostRow> savedLines = [];
    [ObservableProperty, NotifyPropertyChangedFor(nameof(EstimateCount))] private IReadOnlyList<Choice<Estimate>> estimates = [];
    [ObservableProperty] private Choice<Material>? extraMaterial;
    [ObservableProperty] private string? selectedExtra;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanEditSelected))] private Choice<Estimate>? selectedEstimate;

    partial void OnSelectedEstimateChanged(Choice<Estimate>? value)
    {
        SavedEstimateSummary = value is null ? "" : value.Value.IsDraft ? "Draft — open to continue editing." : Summary(value.Value);
        SavedLines = value is null || value.Value.IsDraft ? [] : Lines(value.Value);
    }

    partial void OnHeightChanged(string value) => RebuildTakeoff(resetStandardQuantities: true);
    partial void OnWidthChanged(string value)
    {
        if (HasMultiplePanels && !resettingDraft && !changingPanels)
            ResizePanelsForOpeningWidth();
        else
            RebuildTakeoff(resetStandardQuantities: true);
    }
    partial void OnSelectedSlatThicknessChanged(decimal value) => RebuildTakeoff();
    partial void OnSelectedSlatColorChanged(string value) => RebuildTakeoff();
    partial void OnSelectedSidePlateInchesChanged(int value)
    {
        ApplyPanelPlateSize(value);
        RebuildTakeoff(resetCoverQuantity: true);
    }
    partial void OnSelectedSpringCountChanged(int value) => RebuildTakeoff();
    partial void OnSelectedManualSpringChanged(SpringSpecification? value) => RebuildTakeoff();
    internal void RefreshSlatRate()
    {
        OnPropertyChanged(nameof(SlatRateSummary));
        RefreshChildPanelPrices();
        RebuildTakeoff();
    }
    partial void OnLaborChanged(string value) => RefreshDraftPreview();
    partial void OnExpensesChanged(string value) => RefreshDraftPreview();
    partial void OnMarkupChanged(string value) => RefreshDraftPreview();

    private void RebuildTakeoff(bool resetStandardQuantities = false, bool resetCoverQuantity = false)
    {
        if (resettingDraft)
            return;
        if (HasMultiplePanels)
        {
            RebuildSharedTakeoff(resetStandardQuantities);
            return;
        }
        var previous = TakeoffRows.ToDictionary(r => r.Code);
        var rows = new List<TakeoffRow>();
        try
        {
            var requirements = workspace.Service.MaterialRequirements(MainViewModel.Number(Height, "Height"), MainViewModel.Number(Width, "Width"));
            foreach (var item in requirements)
            {
                if (excludedMaterials.Contains(item.Code))
                    continue;
                if (IsPanelChild && OuterSupportCount == 0 && (item.Code is "GUIDE" or "SIDE-PLATE"))
                    continue;
                var code = item.Code switch
                {
                    "CURTAIN" or "COVER" => RollUpCurtain.MaterialCode(SelectedSlatThickness, RollUpCurtain.IsColored(SelectedSlatColor)),
                    "SIDE-PLATE" => $"SIDE-PLATE-{SelectedSidePlateInches}",
                    "GUIDE" => SinglePanelParts.GuideCode(AutomaticGuideLengthFeet),
                    "SPRING" => CurrentSpring?.Specification.Code ?? "SPRING",
                    _ => item.Code
                };
                var material = Catalog.Materials.FirstOrDefault(m => m.Value.Code == code)?.Value ??
                    new Material
                    {
                        Code = code,
                        Name = item.Code switch
                        {
                            "GUIDE" => "Side guide (unavailable)",
                            "SPRING" when CurrentSpring is null => "Spring — select specification",
                            _ => $"{code} (missing from catalog)"
                        },
                        Unit = item.Code == "SPRING" ? "pc" : ""
                    };
                var suggested = item.Code switch
                {
                    "CURTAIN" => RollUpCurtain.SlatCount(MainViewModel.Number(Height, "Height")),
                    "COVER" => SinglePanelParts.CoverSlats(SelectedSidePlateInches),
                    "SPRING" => CurrentSpring?.Count ?? 0,
                    "ROLLER" => CurrentSpring?.WheelCount ?? 0,
                    "GUIDE" or "SIDE-PLATE" when IsPanelChild => OuterSupportCount,
                    _ => item.Quantity
                };
                var quantity = item.Code is not ("SPRING" or "ROLLER") && !resetStandardQuantities && !(resetCoverQuantity && item.Code == "COVER") && previous.TryGetValue(item.Code, out var old)
                    ? old.Quantity : suggested > 0 ? suggested.ToString(item.Code == "BOTTOM" ? "0.0" : "0.###") : "";
                rows.Add(new TakeoffRow(this, item.Code, material, quantity));
            }
        }
        catch (BusinessRuleException)
        {
            // Keep extras visible while measurements are incomplete. Saving still requires valid inputs.
        }
        for (var i = 0; i < extraItems.Count; i++)
        {
            var item = extraItems[i];
            var material = Catalog.AllMaterials.FirstOrDefault(m => m.Id == item.MaterialId) ??
                new Material { Id = item.MaterialId, Name = "Extra material (missing from catalog)" };
            var quantity = previous.TryGetValue(extraKeys[i], out var old) ? old.Quantity : item.Quantity.ToString("0.###");
            rows.Add(new TakeoffRow(this, extraKeys[i], material, quantity, i, cutLengthMetres: item.CutLengthMetres));
        }
        TakeoffRows = rows;
        OnPropertyChanged(nameof(HasSpringControls));
        OnPropertyChanged(nameof(SpringChoice));
        OnPropertyChanged(nameof(SpringQuantity));
        OnPropertyChanged(nameof(SpringSummary));
        RefreshDraftPreview();
    }

    internal void MaterialQuantityChanged(TakeoffRow row)
    {
        if (!TakeoffRows.Contains(row))
            return;
        if (row.ExtraIndex is int index && row.TryQuantity(out var quantity))
        {
            extraItems[index] = new ExtraMaterial(row.MaterialId, quantity, row.ExtraCutLengthMetres);
            ExtraDescriptions[index] = $"{index + 1}. {row.Name} — {quantity:0.###} {row.Unit}";
        }
        RefreshDraftPreview();
    }

    private void RefreshDraftPreview()
    {
        if (resettingDraft)
            return;
        InvalidateEstimate();
        try
        {
            var input = Input();
            reviewedEstimate = IsPanelChild ? workspace.Service.PreviewPanelDraft(input, Catalog.AllMaterials)
                : workspace.Service.PreviewEstimateDraft(input, Catalog.AllMaterials);
            EstimateSummary = Summary(reviewedEstimate);
            PreviewLines = Lines(reviewedEstimate);
            OnPropertyChanged(nameof(HasPreview));
            TakeoffFeedback = "";
        }
        catch (BusinessRuleException ex)
        {
            TakeoffFeedback = string.IsNullOrWhiteSpace(Height) || string.IsNullOrWhiteSpace(Width)
                ? "Enter height and width." : ex.Message;
        }
        PanelPreviewChanged?.Invoke();
    }

    internal Task ApplyBomEditAsync(TakeoffRow row) => workspace.RunAsync(() =>
    {
        if (!TakeoffRows.Contains(row)) throw new BusinessRuleException("Select a current material row.");
        decimal? cutLength = row.ExtraCutLengthMetres;
        if (row.HasExtraCutLength)
        {
            cutLength = MainViewModel.Number(row.PendingCutLength, "Cut length");
            if (cutLength is < 0.1m or > 6m || decimal.Round(cutLength.Value, 3) != cutLength.Value)
                throw new BusinessRuleException("Use a cut length of 0.1–6 m with at most three decimal places.");
        }
        row.Quantity = row.PendingQuantity;
        if (row.ExtraIndex is int index && row.HasExtraCutLength && row.TryQuantity(out var quantity))
        {
            extraItems[index] = new ExtraMaterial(row.MaterialId, quantity, cutLength);
            RebuildTakeoff();
        }
        return Task.CompletedTask;
    });

    [RelayCommand]
    private void OpenProjects() => workspace.ActiveTab = 2;

    [RelayCommand]
    private Task LoadProjectAsync() => workspace.RunAsync(async () =>
    {
        if (Projects.SelectedProject is not null)
            await workspace.LoadProjectRecordsAsync();
    });

    [RelayCommand]
    private Task AddExtraAsync() => workspace.RunAsync(() =>
    {
        var material = ExtraMaterial?.Value ?? throw new BusinessRuleException("Select an extra material.");
        var quantity = MainViewModel.Number(Quantity, "Quantity");
        if (quantity is <= 0 or > 10_000 || decimal.Round(quantity, 3) != quantity)
            throw new BusinessRuleException("Enter a quantity from 0.001 to 10,000 with at most three decimal places.");
        decimal? cutLength = null;
        if (BarrelStockPlanner.IsStock(material) && decimal.Truncate(quantity) != quantity)
            throw new BusinessRuleException("Enter a whole number of stock or cut pieces.");
        if (UsesStockCutLength)
        {
            cutLength = MainViewModel.Number(ExtraCutLength, "Cut length");
            if (cutLength is < 0.1m or > 6m || decimal.Round(cutLength.Value, 3) != cutLength.Value)
                throw new BusinessRuleException("Cut length must be 0.1–6 m with at most three decimal places.");
        }
        extraItems.Add(new ExtraMaterial(material.Id, quantity, cutLength));
        extraKeys.Add($"EXTRA-{++nextExtraKey}");
        ExtraDescriptions.Add($"{extraItems.Count}. {material.Name} — {quantity:0.###} {material.Unit}");
        RebuildTakeoff();
        workspace.Status = "Extra material added to the draft.";
        ExtraAdded?.Invoke(this, EventArgs.Empty);
        return Task.CompletedTask;
    });

    [RelayCommand]
    private Task RemoveMaterialAsync(TakeoffRow? row) => row?.IsExtra == true ? RemoveExtraAsync(row) : workspace.RunAsync(() =>
    {
        if (row is null || !TakeoffRows.Contains(row))
            throw new BusinessRuleException("Select a material to remove.");
        excludedMaterials.Add(row.Code);
        OnPropertyChanged(nameof(HasRemovedMaterials));
        RebuildTakeoff();
        workspace.Status = "Material removed from this draft.";
        return Task.CompletedTask;
    });

    [RelayCommand]
    private void RestoreMaterials()
    {
        excludedMaterials.Clear();
        OnPropertyChanged(nameof(HasRemovedMaterials));
        RebuildTakeoff();
    }

    [RelayCommand]
    private Task RemoveExtraAsync(TakeoffRow? row) => workspace.RunAsync(() =>
    {
        if (row is not null && (!TakeoffRows.Contains(row) || !row.IsExtra))
            throw new BusinessRuleException("Select a current extra material to remove.");
        var index = row?.ExtraIndex ?? (SelectedExtra is null ? -1 : ExtraDescriptions.IndexOf(SelectedExtra));
        if (index < 0)
            throw new BusinessRuleException("Select an extra to remove.");
        extraItems.RemoveAt(index);
        extraKeys.RemoveAt(index);
        ExtraDescriptions.RemoveAt(index);
        for (var i = index; i < ExtraDescriptions.Count; i++)
            ExtraDescriptions[i] = $"{i + 1}{ExtraDescriptions[i][ExtraDescriptions[i].IndexOf('.')..]}";
        RebuildTakeoff();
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
        var version = draftVersion;
        var saved = await workspace.Service.SaveEstimateAsync(Input(), preview);
        await workspace.LoadProjectRecordsAsync(saved.Id);
        if (version == draftVersion)
        {
            draftSaved = true;
            OnPropertyChanged(nameof(HasPreview));
        }
        workspace.Status = $"Estimate #{saved.Id} saved.";
    });

    internal void ReplaceRecords(List<Estimate> records, int? estimateId)
    {
        estimateId ??= SelectedEstimate?.Value.Id;
        Estimates = records.Select(e => new Choice<Estimate>(e,
            e.IsDraft ? $"{e.RecordName} - V{e.Version}{(e.IsDraftHistory ? " (previous)" : "")} • {DateTime.SpecifyKind(e.CreatedUtc, DateTimeKind.Utc).ToLocalTime():MMM d, yyyy HH:mm}"
                : $"{(string.IsNullOrWhiteSpace(e.RecordName) ? $"Estimate #{e.Id}" : e.RecordName)} • {Money.Format(e.TotalCents)}")).ToArray();
        SelectedEstimate = Estimates.FirstOrDefault(e => e.Value.Id == estimateId) ?? Estimates.FirstOrDefault();
    }

    internal void ResetDraft()
    {
        resettingDraft = true;
        ClearWorkflow();
        Height = Width = "";
        SelectedSlatThickness = 0.4m;
        SelectedSlatColor = "Silver";
        SelectedSidePlateInches = 13;
        SelectedSpringCount = 1;
        SelectedManualSpring = null;
        excludedMaterials.Clear();
        OnPropertyChanged(nameof(HasRemovedMaterials));
        Labor = Expenses = "0";
        Markup = "10";
        Quantity = "1";
        ExtraMaterial = null;
        SelectedExtra = null;
        extraItems.Clear();
        extraKeys.Clear();
        ExtraDescriptions.Clear();
        TakeoffRows = [];
        OnPropertyChanged(nameof(HasSpringControls));
        OnPropertyChanged(nameof(SpringChoice));
        OnPropertyChanged(nameof(SpringQuantity));
        OnPropertyChanged(nameof(SpringSummary));
        InvalidateEstimate();
        TakeoffFeedback = "Enter height and width.";
        resettingDraft = false;
    }

    internal void InvalidateEstimate()
    {
        IsReviewOpen = false;
        reviewedInputVersion = -1;
        if (!resettingDraft)
            WorkflowStatus = workingDraftId.HasValue ? $"Editing draft #{workingDraftId} · unsaved changes"
                : editingQuotationId.HasValue ? $"Editing quotation #{editingQuotationId} · unsaved changes" : "New quotation";
        draftVersion++;
        draftSaved = false;
        reviewedEstimate = null;
        EstimateSummary = "";
        PreviewLines = [];
        OnPropertyChanged(nameof(HasPreview));
    }

    private EstimateInput Input()
    {
        if (HasMultiplePanels) return MultiPanelInput();
        if (IsPanelChild && MaximumPanelWidth is { } maximum && MainViewModel.Number(Width, "Panel width") > maximum)
            throw new BusinessRuleException("Panel width must leave at least 0.1 m for every other panel within the project width.");
        if (!excludedMaterials.Contains("SPRING") || !excludedMaterials.Contains("ROLLER"))
            _ = SpringMatrix.Resolve(MainViewModel.Number(Height, "Height"), MainViewModel.Number(Width, "Width"),
                SelectedManualSpring?.Code, SelectedSpringCount);
        var quantities = new List<MaterialQuantityOverride>();
        var extras = new List<ExtraMaterial>();
        int? slatCount = null;
        var coverSlatCount = SinglePanelParts.CoverSlats(SelectedSidePlateInches);
        foreach (var row in TakeoffRows)
        {
            if (!row.TryQuantity(out var quantity))
                throw new BusinessRuleException(row.IsSlat ? "Enter a positive whole number of slats."
                    : row.Code == "BOTTOM" ? "Enter the bottom-bar quantity in feet with at most one decimal place."
                    : $"Enter a valid positive quantity with up to three decimal places for {row.Name}.");
            if (row.IsCover)
                coverSlatCount = (int)MainViewModel.Number(row.Quantity, "Cover slat count");
            else if (row.IsSlat)
                slatCount = (int)MainViewModel.Number(row.Quantity, "Slat count");
            if (row.IsExtra)
                extras.Add(new ExtraMaterial(row.MaterialId, quantity, row.ExtraCutLengthMetres));
            else
                quantities.Add(new MaterialQuantityOverride(row.Code, quantity));
        }
        return new EstimateInput(workspace.ProjectId(), MainViewModel.Number(Height, "Height"), MainViewModel.Number(Width, "Width"),
            MainViewModel.Number(Labor, "Labor"), MainViewModel.Number(Expenses, "Other expenses"), MainViewModel.Number(Markup, "Markup"),
            extras.ToArray(), SelectedSlatThickness, SelectedSlatColor, quantities, slatCount, coverSlatCount,
            SelectedSidePlateInches, CurrentSpring?.Count ?? SelectedSpringCount, EffectivePanelExclusions(),
            SelectedManualSpring?.Code, GuideHeight: ProjectGuideHeight);
    }

    private static string Summary(Estimate e) =>
        (e.SlatCount is int count ? $"Slats {count}  •  " : "") +
        (e.CoverSlatCount is int cover ? $"Cover {cover}  •  " : "") +
        $"Materials {Money.Format(e.Lines.Sum(l => l.TotalCents))}  •  Labor {Money.Format(e.LaborCents)}  •  " +
        $"Expenses {Money.Format(e.ExpensesCents)}  •  Markup {Money.Format(e.MarkupCents)}  •  Total {Money.Format(e.TotalCents)}";

    private CostRow[] Lines(Estimate estimate) => ReviewMaterialRows(estimate);
}
