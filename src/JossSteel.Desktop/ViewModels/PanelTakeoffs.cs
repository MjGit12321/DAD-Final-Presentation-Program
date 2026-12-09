using System.Globalization;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JossSteel.Application;
using JossSteel.Domain;

namespace JossSteel.Desktop.ViewModels;

public sealed record PanelEditorItem(int Number, EstimatesViewModel Draft)
{
    public string Title => $"Panel {Number}";
}

public partial class EstimatesViewModel
{
    private bool changingPanels;
    private decimal? ProjectGuideHeight { get; set; }
    internal int OuterSupportCount { get; private set; } = 2;
    public IReadOnlyList<int> PanelCountOptions { get; } = [1, 2, 3];
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasMultiplePanels), nameof(IsSinglePanel))]
    private int panelCount = 1;
    [ObservableProperty] private IReadOnlyList<PanelEditorItem> panelEditors = [];
    public bool HasMultiplePanels => !IsPanelChild && PanelCount > 1;
    public bool IsSinglePanel => !HasMultiplePanels;
    public IReadOnlyList<TakeoffRow> SharedCenterRows => TakeoffRows.Where(r => !r.IsExtra).ToArray();
    public string PanelOpeningSummary => HasMultiplePanels
        ? $"{PanelCount} panels · {Width} m total width · {Height} m maximum height" : "";

    partial void OnPanelCountChanged(int value)
    {
        if (resettingDraft || changingPanels || IsPanelChild) return;
        if (value is < 1 or > 3) { PanelCount = 1; return; }
        changingPanels = true;
        try
        {
            if (value == 1)
            {
                foreach (var panel in PanelEditors) panel.Draft.PanelPreviewChanged = null;
                PanelEditors = [];
                excludedMaterials.Clear();
            }
            else
            {
                var children = PanelEditors.Take(value).ToList();
                foreach (var removed in PanelEditors.Skip(value)) removed.Draft.PanelPreviewChanged = null;
                while (children.Count < value)
                {
                    var child = new EstimatesViewModel(Workspace, isPanelChild: true);
                    child.resettingDraft = true;
                    child.Height = Height;
                    child.Width = "";
                    child.SelectedSlatThickness = SelectedSlatThickness;
                    child.SelectedSlatColor = SelectedSlatColor;
                    child.SelectedSidePlateInches = SelectedSidePlateInches;
                    child.SelectedManualSpring = SelectedManualSpring;
                    child.SelectedSpringCount = SelectedSpringCount;
                    child.resettingDraft = false;
                    child.PanelPreviewChanged = OnChildPanelChanged;
                    children.Add(new(children.Count + 1, child));
                }
                PanelEditors = children;
                excludedMaterials.Clear();
                ConfigurePanelPositions();
                SplitOpeningIntoPanels();
            }
        }
        finally { changingPanels = false; }
        RebuildTakeoff(resetStandardQuantities: true);
        NotifyPanelSummary();
    }

    private void ConfigurePanelPositions()
    {
        for (var i = 0; i < PanelEditors.Count; i++)
        {
            var child = PanelEditors[i].Draft;
            child.OuterSupportCount = i == 0 || i == PanelEditors.Count - 1 ? 1 : 0;
            child.SelectedSidePlateInches = SelectedSidePlateInches;
            child.RebuildTakeoff();
        }
    }

    [RelayCommand]
    private void EqualSplitPanels()
    {
        if (Workspace.Busy || !HasMultiplePanels) return;
        changingPanels = true;
        try { SplitOpeningIntoPanels(); }
        finally { changingPanels = false; }
        RebuildSharedTakeoff(reset: true);
    }

    private void SplitOpeningIntoPanels()
    {
        if (!decimal.TryParse(Width, NumberStyles.AllowDecimalPoint, CultureInfo.CurrentCulture, out var width) || width <= 0)
            return;
        var each = decimal.Round(width / PanelEditors.Count, 3, MidpointRounding.AwayFromZero);
        for (var i = 0; i < PanelEditors.Count; i++)
        {
            var child = PanelEditors[i].Draft;
            child.Height = Height;
            child.Width = (i == PanelEditors.Count - 1 ? width - each * i : each).ToString("0.###");
        }
    }

    private void OnChildPanelChanged()
    {
        if (changingPanels || resettingDraft || !HasMultiplePanels) return;
        changingPanels = true;
        try
        {
            var widths = PanelEditors.Select(p => MainViewModel.Number(p.Draft.Width, "Panel width")).ToArray();
            var heights = PanelEditors.Select(p => MainViewModel.Number(p.Draft.Height, "Panel height")).ToArray();
            if (widths.All(w => w > 0) && heights.All(h => h > 0))
            {
                Width = widths.Sum().ToString("0.###");
                Height = heights.Max().ToString("0.###");
            }
        }
        catch (BusinessRuleException) { }
        finally { changingPanels = false; }
        RebuildSharedTakeoff();
    }

    private void RebuildSharedTakeoff(bool reset = false)
    {
        if (changingPanels || resettingDraft) return;
        SynchronizePanelGuides();
        var previous = TakeoffRows.ToDictionary(r => r.Code);
        var rows = new List<TakeoffRow>();
        try
        {
            var heights = PanelEditors.Select(p => MainViewModel.Number(p.Draft.Height, "Panel height")).ToArray();
            foreach (var item in PanelMaterials.Shared(heights, SelectedSidePlateInches))
            {
                if (excludedMaterials.Contains(item.Key)) continue;
                var material = Catalog.AllMaterials.FirstOrDefault(m => m.Code == item.MaterialCode)
                    ?? new Material { Code = item.MaterialCode, Name = item.Label, Unit = "pc" };
                var quantity = !reset && previous.TryGetValue(item.Key, out var old) ? old.Quantity : "1";
                rows.Add(new TakeoffRow(this, item.Key, material, quantity, label: PanelMaterials.SharedName(item.Label)));
            }
        }
        catch (BusinessRuleException) { }
        for (var i = 0; i < extraItems.Count; i++)
        {
            var extra = extraItems[i];
            var material = Catalog.AllMaterials.FirstOrDefault(m => m.Id == extra.MaterialId)
                ?? new Material { Id = extra.MaterialId, Name = "Material unavailable" };
            var quantity = previous.TryGetValue(extraKeys[i], out var old) ? old.Quantity : extra.Quantity.ToString("0.###");
            rows.Add(new TakeoffRow(this, extraKeys[i], material, quantity, i));
        }
        TakeoffRows = rows;
        OnPropertyChanged(nameof(SharedCenterRows));
        OnPropertyChanged(nameof(HasRemovedMaterials));
        NotifyPanelSummary();
        RefreshDraftPreview();
    }

    private void SynchronizePanelGuides()
    {
        decimal? height = null;
        try
        {
            var heights = PanelEditors.Select(p => MainViewModel.Number(p.Draft.Height, "Panel height")).ToArray();
            if (heights.Length > 0 && heights.All(h => h is >= 0.1m and <= 100m && decimal.Round(h, 3) == h))
                height = heights.Max();
        }
        catch (BusinessRuleException) { }
        changingPanels = true;
        try
        {
            foreach (var panel in PanelEditors)
            {
                if (panel.Draft.ProjectGuideHeight == height) continue;
                panel.Draft.ProjectGuideHeight = height;
                panel.Draft.RebuildTakeoff();
            }
        }
        finally { changingPanels = false; }
    }

    private EstimateInput MultiPanelInput()
    {
        if (PanelEditors.Count != PanelCount) throw new BusinessRuleException("Set measurements for every panel.");
        var panels = PanelEditors.Select(p => p.Draft.Input()).ToArray();
        var height = panels.Max(p => p.Height);
        var width = panels.Sum(p => p.Width);
        if (MainViewModel.Number(Height, "Opening height") != height || MainViewModel.Number(Width, "Opening width") != width)
            throw new BusinessRuleException("Use Equal split or adjust the panels to match the opening measurements.");
        var adjusted = new List<MaterialQuantityOverride>();
        var extras = new List<ExtraMaterial>();
        foreach (var row in TakeoffRows)
        {
            if (!row.TryQuantity(out var quantity))
                throw new BusinessRuleException($"Enter a valid quantity for {row.Name}.");
            if (row.IsExtra) extras.Add(new(row.MaterialId, quantity));
            else adjusted.Add(new(row.Code, quantity));
        }
        return new EstimateInput(Workspace.ProjectId(), height, width, MainViewModel.Number(Labor, "Labor"),
            MainViewModel.Number(Expenses, "Other expenses"), MainViewModel.Number(Markup, "Markup"), extras,
            QuantityOverrides: adjusted, SidePlateInches: SelectedSidePlateInches,
            ExcludedMaterialCodes: excludedMaterials.OrderBy(c => c).ToArray(), Panels: panels);
    }

    private string[] EffectivePanelExclusions()
    {
        var excluded = excludedMaterials.ToHashSet(StringComparer.Ordinal);
        if (IsPanelChild && OuterSupportCount == 0) { excluded.Add("GUIDE"); excluded.Add("SIDE-PLATE"); }
        return excluded.OrderBy(c => c).ToArray();
    }

    private void ApplyPanelPlateSize(int value)
    {
        if (!HasMultiplePanels || changingPanels || resettingDraft) return;
        changingPanels = true;
        try { foreach (var panel in PanelEditors) panel.Draft.SelectedSidePlateInches = value; }
        finally { changingPanels = false; }
    }

    private void RefreshChildPanelPrices()
    {
        if (!HasMultiplePanels) return;
        changingPanels = true;
        try { foreach (var panel in PanelEditors) panel.Draft.RefreshSlatRate(); }
        finally { changingPanels = false; }
    }

    private void ResetPanelState()
    {
        foreach (var panel in PanelEditors) panel.Draft.PanelPreviewChanged = null;
        PanelEditors = [];
        PanelCount = 1;
    }

    private void NotifyPanelSummary() => OnPropertyChanged(nameof(PanelOpeningSummary));

    private static bool ValidPanelDrafts(IReadOnlyList<EstimateDraftData>? panels) => panels is null ||
        (panels.Count is >= 2 and <= 3 && panels.All(p => p is
            { Height: not null, Width: not null, Labor: not null, Expenses: not null, Markup: not null,
              SlatColor: not null, ExcludedCodes: not null, Rows: not null, Discount: not null, ChangeReason: not null,
              Panels: null } && p.Rows.All(r => r is { Code: not null, Quantity: not null })));

    private void RestorePanelDrafts(IReadOnlyList<EstimateDraftData>? panels)
    {
        if (panels is null) return;
        if (!ValidPanelDrafts(panels)) throw new BusinessRuleException("The saved panel data could not be read.");
        PanelCount = panels.Count;
        var children = new List<PanelEditorItem>();
        for (var i = 0; i < panels.Count; i++)
        {
            var child = new EstimatesViewModel(Workspace, isPanelChild: true)
            {
                OuterSupportCount = i == 0 || i == panels.Count - 1 ? 1 : 0
            };
            child.RestoreDraft(panels[i], new Estimate { RecordName = $"Panel {i + 1}" }, asNew: true);
            child.PanelPreviewChanged = OnChildPanelChanged;
            children.Add(new(i + 1, child));
        }
        PanelEditors = children;
        NotifyPanelSummary();
    }

    private EstimateDraftData DraftFromPanelEstimate(Estimate estimate)
    {
        var inputs = JsonSerializer.Deserialize<EstimateInput[]>(estimate.PanelsJson) ?? [];
        if (inputs.Length != estimate.PanelCount || inputs.Length is < 2 or > 3)
            throw new BusinessRuleException("The saved panel measurements are unavailable.");
        var drafts = inputs.Select((input, i) => DraftFromEstimate(new Estimate
        {
            HeightMetres = input.Height, WidthMetres = input.Width, SidePlateInches = estimate.SidePlateInches,
            SlatThicknessMillimetres = input.SlatThicknessMillimetres, SlatColor = input.SlatColor,
            SlatCount = input.SlatCountOverride, CoverSlatCount = SinglePanelParts.CoverSlats(estimate.SidePlateInches ?? 13),
            SpringCount = input.SpringCount, Lines = estimate.Lines.Where(l => l.PanelNumber == i + 1).ToList()
        })).ToArray();
        var shared = PanelMaterials.Shared(inputs.Select(p => p.Height).ToArray(), estimate.SidePlateInches ?? 13);
        var rows = new List<DraftMaterialRow>();
        var omitted = new List<string>();
        foreach (var part in shared)
        {
            var line = estimate.Lines.FirstOrDefault(l => l.PanelNumber == 0 && !l.IsExtra && l.Name == part.Label);
            if (line is null) omitted.Add(part.Key);
            else rows.Add(new(part.Key, line.MaterialId, line.Quantity.ToString("0.###"), false));
        }
        rows.AddRange(estimate.Lines.Where(l => l.PanelNumber == 0 && l.IsExtra)
            .Select(l => new DraftMaterialRow("EXTRA", l.MaterialId, l.Quantity.ToString("0.###"), true)));
        return new EstimateDraftData(estimate.HeightMetres.ToString("0.###"), estimate.WidthMetres.ToString("0.###"),
            (estimate.LaborCents / 100m).ToString("0.00"), (estimate.ExpensesCents / 100m).ToString("0.00"),
            estimate.MarkupPercent.ToString("0.##"), 0.4m, "Silver", estimate.SidePlateInches ?? 13, 1, null,
            omitted, rows, null, null, "0", "", drafts);
    }

    internal bool OwnsPanelDraft(EstimatesViewModel draft) => ReferenceEquals(this, draft) || PanelEditors.Any(p => ReferenceEquals(p.Draft, draft));
}
