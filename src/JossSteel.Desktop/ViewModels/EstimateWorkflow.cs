using System.Globalization;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JossSteel.Application;
using JossSteel.Domain;

namespace JossSteel.Desktop.ViewModels;

public partial class EstimatesViewModel
{
    private int? workingDraftId;
    private int workingDraftVersion;
    private int? editingQuotationId;
    private int editingQuotationVersion;
    private int reviewedInputVersion = -1;

    [ObservableProperty] private string draftDiscount = "0";
    [ObservableProperty] private string changeReason = "";
    [ObservableProperty] private string workflowStatus = "New quotation";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanFinalize))] private bool isReviewOpen;
    public bool CanEditSelected => SelectedEstimate is not null;
    public bool CanFinalize => IsReviewOpen && HasPreview && reviewedInputVersion == draftVersion;
    public string PreviewDiscountTotal => TryDiscount(out var cents) ? Money.Format(cents) : "—";
    public string PreviewFinalTotal => reviewedEstimate is { } estimate && TryDiscount(out var cents)
        ? Money.Format(estimate.TotalCents - cents) : "—";

    partial void OnDraftDiscountChanged(string value) => RefreshDraftPreview();
    partial void OnChangeReasonChanged(string value) => RefreshDraftPreview();

    internal long? ValidationTotalCents => reviewedEstimate?.TotalCents;
    internal bool RequiresChangeReason => editingQuotationId.HasValue ||
        (decimal.TryParse(DraftDiscount, NumberStyles.AllowDecimalPoint, CultureInfo.CurrentCulture, out var discount) && discount > 0);

    private bool TryDiscount(out long cents)
    {
        cents = 0;
        if (reviewedEstimate is not { } estimate || !decimal.TryParse(DraftDiscount, NumberStyles.AllowDecimalPoint,
            CultureInfo.CurrentCulture, out var amount) || amount < 0 || amount > 10_000_000 || decimal.Round(amount, 2) != amount)
            return false;
        cents = (long)(amount * 100);
        return cents <= estimate.TotalCents;
    }

    private void ClearWorkflow()
    {
        ResetPanelState();
        IsCostsStep = false;
        workingDraftId = null;
        workingDraftVersion = 0;
        editingQuotationId = null;
        editingQuotationVersion = 0;
        DraftDiscount = "0";
        ChangeReason = "";
        WorkflowStatus = "New quotation";
        IsReviewOpen = false;
    }

    private EstimateDraftData CaptureDraft() => new(Height, Width, Labor, Expenses, Markup,
        SelectedSlatThickness, SelectedSlatColor, SelectedSidePlateInches, SelectedSpringCount, SelectedManualSpring?.Code,
        excludedMaterials.OrderBy(c => c).ToArray(), TakeoffRows.Select(row =>
            new DraftMaterialRow(row.Code, row.MaterialId, row.Quantity, row.IsExtra, row.ExtraCutLengthMetres)).ToArray(),
        editingQuotationId, editingQuotationId.HasValue ? editingQuotationVersion : null, DraftDiscount, ChangeReason,
        HasMultiplePanels ? PanelEditors.Select(p => p.Draft.CaptureDraft()).ToArray() : null);

    [RelayCommand]
    private Task SaveDraftAsync() => Workspace.RunAsync(async () =>
    {
        var projectId = Workspace.ProjectId();
        var version = draftVersion;
        var saved = await Workspace.Service.SaveDraftAsync(projectId, workingDraftId, workingDraftVersion, CaptureDraft());
        if (Workspace.Projects.SelectedProject?.Value.Id != projectId)
            return;
        workingDraftId = saved.Id;
        workingDraftVersion = saved.Version;
        WorkflowStatus = version == draftVersion ? $"{saved.RecordName} saved" : $"{saved.RecordName} saved · unsaved changes";
        Workspace.Quotations.RecordSearch = "";
        await Workspace.LoadProjectRecordsAsync(saved.Id);
        Workspace.Status = "Draft saved. You can reopen and edit it later.";
    });

    [RelayCommand]
    private Task ReviewQuotationAsync() => Workspace.RunAsync(async () =>
    {
        var projectId = Workspace.ProjectId();
        await Catalog.ReloadAsync();
        if (Workspace.Projects.SelectedProject?.Value.Id != projectId)
            return;
        var version = draftVersion;
        var estimate = await Workspace.Service.PreviewEstimateAsync(Input());
        if (version != draftVersion)
            return;
        reviewedEstimate = estimate;
        PreviewLines = Lines(estimate);
        OnPropertyChanged(nameof(HasPreview));
        EstimateSummary = Summary(estimate);
        if (!TryDiscount(out _))
            throw new BusinessRuleException("Enter a discount from zero to the calculated total, with at most two decimal places.");
        if ((editingQuotationId.HasValue || MainViewModel.Number(DraftDiscount, "Discount") > 0) &&
            (string.IsNullOrWhiteSpace(ChangeReason) || ChangeReason.Trim().Length > 250))
            throw new BusinessRuleException("Enter a change / discount reason (up to 250 characters).");
        reviewedInputVersion = version;
        IsReviewOpen = true;
        TakeoffFeedback = "";
        Workspace.Status = "Review the costs and final price, then save the quotation.";
    });

    [RelayCommand]
    private void BackToEditing() => IsReviewOpen = false;

    [RelayCommand]
    private Task FinalizeQuotationAsync() => Workspace.RunAsync(async () =>
    {
        if (!CanFinalize || reviewedEstimate is not { } preview)
            throw new BusinessRuleException("Review the latest changes before saving.");
        var version = draftVersion;
        var projectId = Workspace.ProjectId();
        var quote = await Workspace.Service.SaveReviewedQuotationAsync(Input(), preview, CaptureDraft(), workingDraftId, workingDraftVersion);
        if (Workspace.Projects.SelectedProject?.Value.Id != projectId)
            return;
        workingDraftId = null;
        workingDraftVersion = 0;
        editingQuotationId = quote.Id;
        editingQuotationVersion = quote.RevisionNumber;
        IsReviewOpen = false;
        if (version == draftVersion)
        {
            draftSaved = true;
            OnPropertyChanged(nameof(HasPreview));
        }
        Workspace.Quotations.RecordSearch = "";
        await Workspace.LoadProjectRecordsAsync(quote.EstimateId, quote.Id);
        WorkflowStatus = version == draftVersion ? $"{quote.RecordName} saved · editable"
            : $"{quote.RecordName} saved · unsaved changes";
        if (version == draftVersion)
            Workspace.ActiveTab = 3;
        Workspace.Status = version == draftVersion
            ? "Quotation saved. Use Edit to make changes, or Save PDF for the customer copy."
            : "The reviewed quotation was saved. Your newer changes are still unsaved.";
    });

    [RelayCommand]
    private Task EditSelectedAsync() => Workspace.RunAsync(() =>
    {
        var estimate = SelectedEstimate?.Value ?? throw new BusinessRuleException("Select a draft or estimate.");
        var quote = Workspace.Quotations.Quotations.FirstOrDefault(q => q.Value.EstimateId == estimate.Id)?.Value;
        OpenForEditing(estimate, quote);
        return Task.CompletedTask;
    });

    [RelayCommand]
    private void NewDraft()
    {
        if (!Workspace.Busy)
            ResetDraft();
    }

    internal void OpenForEditing(Estimate estimate, Quotation? quote, bool asNew = false)
    {
        if (estimate.ProjectId != Workspace.ProjectId())
            throw new BusinessRuleException("Select the quotation's project before editing.");
        EstimateDraftData data;
        try
        {
            if (estimate.DraftJson is not { } json)
                data = DraftFromEstimate(estimate);
            else if (JsonSerializer.Deserialize<EstimateDraftData>(json) is
                { Height: not null, Width: not null, Labor: not null, Expenses: not null, Markup: not null,
                    SlatColor: not null, ExcludedCodes: not null, Rows: not null, Discount: not null, ChangeReason: not null } loaded &&
                loaded.Rows.All(row => row is { Code: not null, Quantity: not null }) && ValidPanelDrafts(loaded.Panels))
                data = loaded;
            else
                throw new BusinessRuleException("The saved draft could not be read.");
        }
        catch (JsonException)
        {
            throw new BusinessRuleException("The saved draft could not be read.");
        }
        if (!estimate.IsDraft && quote is not null)
            data = data with { QuotationId = quote.Id, QuotationVersion = quote.RevisionNumber,
                Discount = ((estimate.TotalCents - quote.CurrentCents) / 100m).ToString("0.00"), ChangeReason = "" };
        asNew = asNew || estimate.IsDraftHistory || (!estimate.IsDraft && quote is null);
        if (asNew)
            data = data with { QuotationId = null, QuotationVersion = null, ChangeReason = "" };
        RestoreDraft(data, estimate, asNew);
        Workspace.ActiveTab = 1;
        Workspace.Status = "Opened for editing. Review uses current catalog prices before saving.";
    }

    private void RestoreDraft(EstimateDraftData data, Estimate source, bool asNew)
    {
        data = PanelMaterials.CombineSharedDraftRows(data);
        ResetDraft();
        resettingDraft = true;
        Height = data.Height; Width = data.Width; Labor = data.Labor; Expenses = data.Expenses; Markup = data.Markup;
        SelectedSlatThickness = data.SlatThickness; SelectedSlatColor = data.SlatColor;
        SelectedSidePlateInches = data.SidePlateInches; SelectedSpringCount = data.SpringCount;
        SelectedManualSpring = SpringSpecifications.FirstOrDefault(s => s.Code == data.ManualSpringCode);
        DraftDiscount = data.Discount; ChangeReason = data.ChangeReason;
        excludedMaterials.UnionWith(data.ExcludedCodes);
        var restored = new List<TakeoffRow>();
        foreach (var row in data.Rows)
        {
            var material = Catalog.AllMaterials.FirstOrDefault(m => m.Id == row.MaterialId)
                ?? new Material { Id = row.MaterialId, Name = "Material unavailable" };
            if (row.IsExtra)
            {
                var index = extraItems.Count;
                var key = $"EXTRA-{++nextExtraKey}";
                decimal.TryParse(row.Quantity, NumberStyles.AllowDecimalPoint, CultureInfo.CurrentCulture, out var quantity);
                extraItems.Add(new ExtraMaterial(row.MaterialId, quantity, row.CutLengthMetres));
                extraKeys.Add(key);
                ExtraDescriptions.Add($"{index + 1}. {material.Name} — {row.Quantity} {material.Unit}");
                restored.Add(new TakeoffRow(this, key, material, row.Quantity, index, cutLengthMetres: row.CutLengthMetres));
            }
            else
                restored.Add(new TakeoffRow(this, row.Code, material, row.Quantity));
        }
        TakeoffRows = restored;
        RestorePanelDrafts(data.Panels);
        workingDraftId = source.IsDraft && !asNew ? source.Id : null;
        workingDraftVersion = source.IsDraft && !asNew ? source.Version : 0;
        editingQuotationId = data.QuotationId;
        editingQuotationVersion = data.QuotationVersion ?? 0;
        WorkflowStatus = asNew ? $"New copy of {source.RecordName}" : source.IsDraft ? $"Editing {source.RecordName}" : editingQuotationId.HasValue
            ? $"Editing quotation #{editingQuotationId}" : $"Editing estimate #{source.Id}";
        resettingDraft = false;
        OnPropertyChanged(nameof(HasRemovedMaterials));
        RebuildTakeoff();
    }

    private EstimateDraftData DraftFromEstimate(Estimate estimate)
    {
        if (estimate.PanelCount > 1) return DraftFromPanelEstimate(estimate);
        var rows = new List<DraftMaterialRow>();
        var roles = new[] { "CURTAIN", "COVER", "GUIDE", "BOTTOM", "SIDE-PLATE", "BARREL-PIPE-S20", "BARS-SQUARE-05", "ROLLER", "SPRING" };
        var present = new HashSet<string>(StringComparer.Ordinal);
        foreach (var line in estimate.Lines)
        {
            var code = Catalog.AllMaterials.FirstOrDefault(m => m.Id == line.MaterialId)?.Code ?? "";
            var role = line.Name.StartsWith("Cover slats", StringComparison.Ordinal) ? "COVER"
                : code.StartsWith("SLAT-", StringComparison.Ordinal) ? "CURTAIN"
                : code.StartsWith("GUIDE-", StringComparison.Ordinal) ? "GUIDE"
                : code.StartsWith("SIDE-PLATE-", StringComparison.Ordinal) ? "SIDE-PLATE"
                : code.StartsWith("SPRING-", StringComparison.Ordinal) ? "SPRING" : code;
            var extra = line.IsExtra || !roles.Contains(role) || !present.Add(role);
            var quantity = role == "CURTAIN" && !extra ? (estimate.SlatCount ?? RollUpCurtain.SlatCount(estimate.HeightMetres)).ToString()
                : role == "COVER" && !extra ? (estimate.CoverSlatCount ?? SinglePanelParts.CoverSlats(estimate.SidePlateInches ?? 13)).ToString()
                : role == "GUIDE" && !extra && line.Unit == "m" ? "2" : line.Quantity.ToString("0.###");
            rows.Add(new DraftMaterialRow(role, line.MaterialId, quantity, extra));
        }
        var draft = new EstimateDraftData(estimate.HeightMetres.ToString("0.###"), estimate.WidthMetres.ToString("0.###"),
            (estimate.LaborCents / 100m).ToString("0.00"), (estimate.ExpensesCents / 100m).ToString("0.00"),
            estimate.MarkupPercent.ToString("0.##"), estimate.SlatThicknessMillimetres ?? 0.4m,
            estimate.SlatColor ?? "Silver", estimate.SidePlateInches ?? 13, estimate.SpringCount ?? 1,
            estimate.Lines.Select(l => Catalog.AllMaterials.FirstOrDefault(m => m.Id == l.MaterialId)?.Code)
                .FirstOrDefault(code => SpringSpecifications.Any(s => s.Code == code)),
            roles.Where(role => !present.Contains(role)).ToArray(), rows, null, null, "0", "");
        var inputs = JsonSerializer.Deserialize<EstimateInput[]>(estimate.PanelsJson) ?? [];
        if (inputs.Length == 1)
        {
            return RestorePanelStockRequirements(inputs[0], draft);
        }
        return draft;
    }
}
