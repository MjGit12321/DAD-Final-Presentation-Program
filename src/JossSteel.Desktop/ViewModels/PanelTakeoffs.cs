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
    private string balancedPanelWidth = "";
    internal decimal? MaximumPanelWidth { get; private set; }
    internal int OuterSupportCount { get; private set; } = 2;
    public IReadOnlyList<int> PanelCountOptions { get; } = Enumerable.Range(1, PanelMaterials.MaximumPanelCount).ToArray();
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasMultiplePanels), nameof(IsSinglePanel), nameof(PanelWidthNotice), nameof(HasPanelWidthNotice))]
    private int panelCount = 1;
    [ObservableProperty] private IReadOnlyList<PanelEditorItem> panelEditors = [];
    public bool HasMultiplePanels => !IsPanelChild && PanelCount > 1;
    public bool IsSinglePanel => !HasMultiplePanels;
    public IReadOnlyList<TakeoffRow> SharedCenterRows => TakeoffRows.Where(r => !r.IsExtra && !r.IsSixMetreStock).ToArray();
    public string PanelOpeningSummary => HasMultiplePanels
        ? $"{PanelCount} panels · {Width} m total width · {Height} m maximum height" : "";
    public string PanelWidthNotice
    {
        get
        {
            if (!HasMultiplePanels || !TryPanelWidth(Width, out var openingWidth)) return "";
            var total = 0m;
            foreach (var panel in PanelEditors)
            {
                if (!TryPanelWidth(panel.Draft.Width, out var panelWidth))
                    return $"Enter a valid width for every panel to match the {openingWidth:0.###} m project width.";
                total += panelWidth;
            }
            if (total == openingWidth) return "";
            var difference = Math.Abs(total - openingWidth);
            return $"Panel widths total {total:0.###} m; project width is {openingWidth:0.###} m. " +
                $"{(total > openingWidth ? "Reduce" : "Increase")} the panel widths by {difference:0.###} m in total.";
        }
    }
    public bool HasPanelWidthNotice => PanelWidthNotice.Length > 0;

    partial void OnPanelCountChanged(int value)
    {
        if (resettingDraft || changingPanels || IsPanelChild) return;
        if (value is < 1 or > PanelMaterials.MaximumPanelCount) { PanelCount = 1; return; }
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
                    child.PanelPreviewChanged = () => OnChildPanelChanged(child);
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
        if (!TryPanelWidth(Width, out var width) || width < PanelEditors.Count * 0.1m)
            return;
        var shares = SplitPanelWidths(width, PanelEditors.Count);
        for (var i = 0; i < PanelEditors.Count; i++)
        {
            var child = PanelEditors[i].Draft;
            child.Width = shares[i].ToString("0.###");
            child.balancedPanelWidth = child.Width;
        }
    }

    private void ResizePanelsForOpeningWidth()
    {
        changingPanels = true;
        try { if (PanelCount == 2) SplitOpeningIntoPanels(); }
        finally { changingPanels = false; }
        RebuildSharedTakeoff(reset: true);
    }

    private static bool TryPanelWidth(string text, out decimal width) =>
        decimal.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.CurrentCulture, out width) &&
        width is >= 0.1m and <= 100m && decimal.Round(width, 3) == width;

    private static decimal[] SplitPanelWidths(decimal width, int count)
    {
        // Distribute whole millimetres so rounding cannot change the project width
        // or leave the last panel below the minimum width.
        var millimetres = decimal.ToInt32(width * 1000m);
        var each = millimetres / count;
        var remainder = millimetres % count;
        return Enumerable.Range(0, count).Select(i => (each + (i < remainder ? 1 : 0)) / 1000m).ToArray();
    }

    private void BalanceRemainingPanelWidths(EstimatesViewModel changed)
    {
        if (PanelCount != 2 || changed.Width == changed.balancedPanelWidth || !TryPanelWidth(Width, out var openingWidth) ||
            !TryPanelWidth(changed.Width, out var panelWidth)) return;
        var others = PanelEditors.Where(p => !ReferenceEquals(p.Draft, changed)).ToArray();
        if (others.Length == 0 || openingWidth - panelWidth < others.Length * 0.1m) return;
        var shares = SplitPanelWidths(openingWidth - panelWidth, others.Length);
        for (var i = 0; i < others.Length; i++)
        {
            var other = others[i].Draft;
            other.Width = shares[i].ToString("0.###");
            other.balancedPanelWidth = other.Width;
        }
        changed.balancedPanelWidth = changed.Width;
    }

    private void OnChildPanelChanged(EstimatesViewModel changed)
    {
        if (changingPanels || resettingDraft || !HasMultiplePanels) return;
        changingPanels = true;
        try
        {
            BalanceRemainingPanelWidths(changed);
            var heights = PanelEditors.Select(p => MainViewModel.Number(p.Draft.Height, "Panel height")).ToArray();
            if (heights.All(h => h is >= 0.1m and <= 100m && decimal.Round(h, 3) == h))
            {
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
        UpdatePanelWidthLimits();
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
                var quantity = !reset && previous.TryGetValue(item.Key, out var old) ? old.Quantity : item.Quantity.ToString();
                rows.Add(new TakeoffRow(this, item.Key, material, quantity, label: PanelMaterials.SharedName(item.Label)));
            }
        }
        catch (BusinessRuleException) { }
        try
        {
            foreach (var plan in BarrelStockPlanner.Plan(BarrelStockInputs(), Catalog.AllMaterials))
            {
                if (plan.StockPieces == 0 || excludedMaterials.Contains(plan.Code)) continue;
                var material = Catalog.AllMaterials.FirstOrDefault(m => m.Code == plan.Code)
                    ?? new Material { Code = plan.Code, Name = plan.Name, Unit = "pc" };
                rows.Add(new TakeoffRow(this, plan.Code, material, plan.StockPieces.ToString(), billingNote: plan.Summary));
            }
        }
        catch (BusinessRuleException) { }
        for (var i = 0; i < extraItems.Count; i++)
        {
            var extra = extraItems[i];
            var material = Catalog.AllMaterials.FirstOrDefault(m => m.Id == extra.MaterialId)
                ?? new Material { Id = extra.MaterialId, Name = "Material unavailable" };
            var quantity = previous.TryGetValue(extraKeys[i], out var old) ? old.Quantity : extra.Quantity.ToString("0.###");
            rows.Add(new TakeoffRow(this, extraKeys[i], material, quantity, i, cutLengthMetres: extra.CutLengthMetres));
        }
        TakeoffRows = rows;
        OnPropertyChanged(nameof(SharedCenterRows));
        OnPropertyChanged(nameof(HasRemovedMaterials));
        NotifyPanelSummary();
        RefreshDraftPreview();
    }

    private EstimateInput[] BarrelStockInputs() => PanelEditors.Select(panel =>
    {
        var draft = panel.Draft;
        var overrides = new List<MaterialQuantityOverride>();
        foreach (var row in draft.TakeoffRows.Where(r => !r.IsExtra && BarrelStockPlanner.IsStock(r.Code)))
        {
            if (!row.TryQuantity(out var quantity))
                throw new BusinessRuleException("Enter a valid number of barrel cut pieces in each panel.");
            overrides.Add(new(row.Code, quantity));
        }
        return new EstimateInput(0, 0, MainViewModel.Number(draft.Width, "Panel width"), 0, 0, 0, draft.extraItems.ToArray(),
            QuantityOverrides: overrides, ExcludedMaterialCodes: draft.excludedMaterials.ToArray());
    }).ToArray();

    private void UpdatePanelWidthLimits()
    {
        decimal? maximum = TryPanelWidth(Width, out var openingWidth) ? openingWidth - (PanelCount - 1) * 0.1m : null;
        changingPanels = true;
        try
        {
            foreach (var panel in PanelEditors)
            {
                var child = panel.Draft;
                if (child.MaximumPanelWidth == maximum) continue;
                child.MaximumPanelWidth = maximum;
                child.RefreshDraftPreview();
            }
        }
        finally { changingPanels = false; }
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
        if (HasPanelWidthNotice) throw new BusinessRuleException(PanelWidthNotice);
        var panels = PanelEditors.Select(p => p.Draft.Input()).ToArray();
        var height = panels.Max(p => p.Height);
        var width = panels.Sum(p => p.Width);
        if (MainViewModel.Number(Height, "Opening height") != height || MainViewModel.Number(Width, "Opening width") != width)
            throw new BusinessRuleException("Panel widths must add up to the entered project width. Use Equal split or correct the panel measurements.");
        var adjusted = new List<MaterialQuantityOverride>();
        var extras = new List<ExtraMaterial>();
        foreach (var row in TakeoffRows)
        {
            if (!row.TryQuantity(out var quantity))
                throw new BusinessRuleException($"Enter a valid quantity for {row.Name}.");
            if (row.IsExtra) extras.Add(new(row.MaterialId, quantity, row.ExtraCutLengthMetres));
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

    private void NotifyPanelSummary()
    {
        OnPropertyChanged(nameof(PanelOpeningSummary));
        OnPropertyChanged(nameof(PanelWidthNotice));
        OnPropertyChanged(nameof(HasPanelWidthNotice));
    }

    private static bool ValidPanelDrafts(IReadOnlyList<EstimateDraftData>? panels) => panels is null ||
        (panels.Count is >= 2 and <= PanelMaterials.MaximumPanelCount && panels.All(p => p is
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
            child.balancedPanelWidth = child.Width;
            child.PanelPreviewChanged = () => OnChildPanelChanged(child);
            children.Add(new(i + 1, child));
        }
        PanelEditors = children;
        NotifyPanelSummary();
    }

    private EstimateDraftData DraftFromPanelEstimate(Estimate estimate)
    {
        var inputs = JsonSerializer.Deserialize<EstimateInput[]>(estimate.PanelsJson) ?? [];
        if (inputs.Length != estimate.PanelCount || inputs.Length is < 2 or > PanelMaterials.MaximumPanelCount)
            throw new BusinessRuleException("The saved panel measurements are unavailable.");
        var drafts = inputs.Select((input, i) => RestorePanelStockRequirements(input, DraftFromEstimate(new Estimate
        {
            HeightMetres = input.Height, WidthMetres = input.Width, SidePlateInches = estimate.SidePlateInches,
            SlatThicknessMillimetres = input.SlatThicknessMillimetres, SlatColor = input.SlatColor,
            SlatCount = input.SlatCountOverride, CoverSlatCount = SinglePanelParts.CoverSlats(estimate.SidePlateInches ?? 13),
            SpringCount = input.SpringCount, Lines = estimate.Lines.Where(l => l.PanelNumber == i + 1).ToList()
        }))).ToArray();
        var shared = PanelMaterials.Shared(inputs.Select(p => p.Height).ToArray(), estimate.SidePlateInches ?? 13);
        var rows = new List<DraftMaterialRow>();
        var omitted = new List<string>();
        foreach (var part in shared)
        {
            var lines = estimate.Lines.Where(l => l.PanelNumber == 0 && !l.IsExtra).Where(l =>
            {
                var code = Catalog.AllMaterials.FirstOrDefault(m => m.Id == l.MaterialId)?.Code ?? "";
                return code == part.MaterialCode || (part.Key != "FOOTBOLT" && code.StartsWith(part.Key + "-", StringComparison.Ordinal));
            }).ToArray();
            if (lines.Length == 0) omitted.Add(part.Key);
            else rows.Add(new(part.Key, lines[0].MaterialId, lines.Sum(l => l.Quantity).ToString("0.###"), false));
        }
        foreach (var code in Catalog.AllMaterials.Where(BarrelStockPlanner.IsStock).Select(m => m.Code))
        {
            var material = Catalog.AllMaterials.FirstOrDefault(m => m.Code == code);
            var purchased = estimate.Lines.Where(l => l.PanelNumber == 0 && !l.IsExtra && l.MaterialId == material?.Id).ToArray();
            if (purchased.Length > 0)
                rows.Add(new(code, purchased[0].MaterialId, purchased.Sum(l => l.Quantity).ToString("0.###"), false));
            else if (inputs.Any(p => (BarrelStockPlanner.IsStock(code) && p.ExcludedMaterialCodes?.Contains(code) != true) ||
                p.Extras.Any(e => e.MaterialId == material?.Id && e.CutLengthMetres.HasValue)) &&
                !estimate.Lines.Any(l => !l.IsExtra && l.MaterialId == material?.Id))
                omitted.Add(code);
        }
        rows.AddRange(estimate.Lines.Where(l => l.PanelNumber == 0 && l.IsExtra)
            .Select(l => new DraftMaterialRow("EXTRA", l.MaterialId, l.Quantity.ToString("0.###"), true)));
        return new EstimateDraftData(estimate.HeightMetres.ToString("0.###"), estimate.WidthMetres.ToString("0.###"),
            (estimate.LaborCents / 100m).ToString("0.00"), (estimate.ExpensesCents / 100m).ToString("0.00"),
            estimate.MarkupPercent.ToString("0.##"), 0.4m, "Silver", estimate.SidePlateInches ?? 13, 1, null,
            omitted, rows, null, null, "0", "", drafts);
    }

    private EstimateDraftData RestorePanelStockRequirements(EstimateInput input, EstimateDraftData draft)
    {
        var rows = draft.Rows.Where(r => !r.IsExtra && !BarrelStockPlanner.IsStock(r.Code)).ToList();
        var omitted = draft.ExcludedCodes.Where(c => !BarrelStockPlanner.IsStock(c)).ToHashSet(StringComparer.Ordinal);
        foreach (var code in new[] { "BARREL-PIPE-S20", "BARS-SQUARE-05" })
        {
            if (input.ExcludedMaterialCodes?.Contains(code) == true) { omitted.Add(code); continue; }
            var quantity = input.QuantityOverrides?.FirstOrDefault(o => o.Code == code)?.Quantity
                ?? BarrelAssembly.CutPieces(code);
            rows.Add(new(code, Catalog.AllMaterials.FirstOrDefault(m => m.Code == code)?.Id ?? 0, quantity.ToString("0.###"), false));
        }
        rows.AddRange(input.Extras
            .Select(e => new DraftMaterialRow("EXTRA", e.MaterialId, e.Quantity.ToString("0.###"), true, e.CutLengthMetres)));
        return draft with { Rows = rows, ExcludedCodes = omitted.ToArray() };
    }

    internal bool OwnsPanelDraft(EstimatesViewModel draft) => ReferenceEquals(this, draft) || PanelEditors.Any(p => ReferenceEquals(p.Draft, draft));
}
