using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JossSteel.Application;
using JossSteel.Domain;
using JossSteel.Desktop.Export;

namespace JossSteel.Desktop.ViewModels;

public sealed record RevisionRow(string Sequence, string Date, string Before, string After, string Reason);
public sealed record QuotationDetails(string Number, string Status, string Date, string Project, string Customer,
    string Dimensions, IReadOnlyList<CostRow> Materials, string Labor, string Expenses, string Markup, bool HasEstimate,
    string PhoneNumber, string Email, string SlatCount, string CoverSlatCount, string CalculatedTotal)
{
    public string PanelMeasurements => Dimensions.Replace("; Panel ", "\nPanel ", StringComparison.Ordinal)
        .Replace(": ", " - ", StringComparison.Ordinal);
}

public partial class QuotationsViewModel(MainViewModel workspace) : ObservableObject
{
    private MainViewModel Workspace => workspace;
    public EstimatesViewModel Source => workspace.Estimates;
    public string QuotationCount => $"{Quotations.Count} {(Quotations.Count == 1 ? "quotation" : "quotations")}";
    public bool HasQuotation => SelectedQuotation is not null;
    public bool CanSavePdf => HasQuotation && Details?.HasEstimate == true;
    public bool HasRevisions => RevisionLines.Count > 0;
    public bool HasDiscountPreview => reviewedDiscount.HasValue && CanAdjustDiscount;
    private (int Id, int Version, decimal Discount, string Reason)? reviewedDiscount;
    private bool refreshingChoices;
    public event EventHandler? DiscountDraftReset;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanSavePdf))] private QuotationDetails? details;

    [ObservableProperty] private string discount = "";
    [ObservableProperty] private string reason = "";
    [ObservableProperty] private string quotationOriginal = "";
    [ObservableProperty] private string quotationCurrent = "";
    [ObservableProperty] private string quotationSource = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasDiscountPreview))] private string discountPreview = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasRevisions))] private IReadOnlyList<RevisionRow> revisionLines = [];
    [ObservableProperty, NotifyPropertyChangedFor(nameof(QuotationCount))] private IReadOnlyList<Choice<Quotation>> quotations = [];
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasQuotation), nameof(CanSavePdf))] private Choice<Quotation>? selectedQuotation;

    internal Task SaveCustomerPdfAsync(Func<CustomerQuotationDocument, Task<bool>> save) => workspace.RunAsync(async () =>
    {
        var quote = SelectedRecord?.Snapshot ?? SelectedQuotation?.Value ?? throw new BusinessRuleException("Select a saved quotation.");
        var project = workspace.Projects.SelectedProject?.Value ?? throw new BusinessRuleException("Select a project.");
        var estimate = Source.Estimates.FirstOrDefault(e => e.Value.Id == quote.EstimateId)?.Value
            ?? throw new BusinessRuleException("The quotation's estimate is unavailable. Reload the project records.");
        if (estimate.ProjectId != project.Id)
            throw new BusinessRuleException("Reload the project records before exporting this quotation.");

        // Copy only approved customer fields from saved records; internal costs never reach the PDF renderer.
        var panelPrices = PanelQuotationPricing.Allocate(estimate, quote.CurrentCents, workspace.Catalog.AllMaterials);
        var document = new CustomerQuotationDocument(
            $"Q-{quote.CreatedUtc:yyyy}-{quote.Id:D3}",
            DateTime.SpecifyKind(SelectedRecord?.SavedUtc ?? quote.CreatedUtc, DateTimeKind.Utc).ToLocalTime().ToString("MMM dd, yyyy"),
            quote.RevisionNumber, project.Customer.Name, project.Customer.PhoneNumber, project.Customer.Email,
            project.Name, PanelMaterials.QuotationDescription(estimate),
            PanelMaterials.QuotationPanelDescriptions(estimate).Select((description, index) =>
                new CustomerQuotationMaterial(description, "1", panelPrices[index])).ToArray(), quote.CurrentCents,
            DateTime.SpecifyKind(SelectedRecord?.SavedUtc ?? quote.CreatedUtc, DateTimeKind.Utc).ToLocalTime().AddDays(7).ToString("MMM dd, yyyy"),
            QuoteName(quote), project.Address, project.Company);
        try
        {
            if (await save(document))
                workspace.Status = "Customer quotation PDF saved.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or InvalidOperationException)
        {
            throw new BusinessRuleException("Could not save the PDF. Check the destination and try again.");
        }
    });

    partial void OnSelectedQuotationChanged(Choice<Quotation>? oldValue, Choice<Quotation>? newValue)
    {
        if (refreshingChoices || refreshingRecordSelection)
            return;
        var row = SavedRecords.FirstOrDefault(r => r.IsCurrent && r.Snapshot?.Id == newValue?.Value.Id && r.Snapshot is not null);
        if (row is not null && SelectedRecord?.Key != row.Key)
            SelectedRecord = row;
        else if (newValue is null && SelectedRecord is not null)
            SelectedRecord = null;
        else
            ApplySelection(oldValue?.Value, newValue?.Value);
    }

    private void ApplySelection(Quotation? previous, Quotation? quote)
    {
        if (previous?.Id != quote?.Id)
            ResetDraft();
        else if (previous?.RevisionNumber != quote?.RevisionNumber || previous?.CurrentCents != quote?.CurrentCents)
            InvalidateDiscount();

        QuotationOriginal = quote is null ? "" : Money.Format(quote.OriginalCents);
        QuotationCurrent = quote is null ? "" : Money.Format(quote.CurrentCents);
        QuotationSource = quote is null ? "" : $"Estimate #{quote.EstimateId}";
        RevisionLines = quote?.Revisions.Select(r => new RevisionRow($"#{r.Number}",
            DateTime.SpecifyKind(r.CreatedUtc, DateTimeKind.Utc).ToLocalTime().ToString("MMM d, yyyy"),
            Money.Format(r.PreviousCents), Money.Format(r.NewCents), r.Reason)).ToArray() ?? [];
        var estimate = Source.Estimates.FirstOrDefault(e => e.Value.Id == quote?.EstimateId)?.Value;
        var project = workspace.Projects.SelectedProject?.Value;
        var shownPanels = new HashSet<int>();
        Details = quote is null ? null : new QuotationDetails(
            QuoteName(quote),
            IsPreviousSelection ? "Previous version" : quote.RevisionNumber > 0 ? "Revised" : "Saved",
            DateTime.SpecifyKind(SelectedRecord?.SavedUtc ?? quote.CreatedUtc, DateTimeKind.Utc).ToLocalTime().ToString("MMM dd, yyyy"),
            project?.Name ?? "", project?.Customer.Name ?? "",
            estimate is null ? "" : PanelMaterials.Measurements(estimate),
            estimate is null ? [] : PanelMaterials.DisplayLines(estimate).Select(l => new CostRow(PanelMaterials.SharedName(l.Name) + (l.IsExtra ? " (extra)" : ""),
                $"{l.Quantity:0.###} {l.Unit}", Money.Format(l.UnitPriceCents), Money.Format(l.TotalCents),
                SectionHeading: CostRow.PanelHeading(estimate, l, shownPanels))).ToArray(),
            estimate is null ? "" : Money.Format(estimate.LaborCents),
            estimate is null ? "" : Money.Format(estimate.ExpensesCents),
            estimate is null ? "" : $"{Money.Format(estimate.MarkupCents)} ({estimate.MarkupPercent:0.##}%)",
            estimate is not null,
            string.IsNullOrWhiteSpace(project?.Customer.PhoneNumber) ? "Not provided" : project.Customer.PhoneNumber,
            string.IsNullOrWhiteSpace(project?.Customer.Email) ? "Not provided" : project.Customer.Email,
            estimate?.PanelCount > 1 ? "Listed per panel in the breakdown" : estimate?.SlatCount is int slats ? $"{slats} slats" : "Not recorded",
            estimate?.PanelCount > 1 ? "Listed per panel in the breakdown" : estimate?.CoverSlatCount is int cover ? $"{cover} slats" : "Not recorded",
            estimate is null ? "" : Money.Format(estimate.TotalCents));
    }

    [RelayCommand]
    private void OpenProjects() => workspace.ActiveTab = 2;

    [RelayCommand]
    private void NewEstimate()
    {
        if (workspace.Busy)
            return;
        Source.NewDraftCommand.Execute(null);
        workspace.ActiveTab = 1;
    }

    [RelayCommand]
    private Task EditQuotationAsync() => workspace.RunAsync(() =>
    {
        var quote = CurrentQuotationForChanges();
        var estimate = Source.Estimates.FirstOrDefault(e => e.Value.Id == quote.EstimateId)?.Value
            ?? throw new BusinessRuleException("Reload the project records before editing this quotation.");
        Source.OpenForEditing(estimate, quote);
        return Task.CompletedTask;
    });

    partial void OnDiscountChanged(string value) => InvalidateDiscount();
    partial void OnReasonChanged(string value) => InvalidateDiscount();

    [RelayCommand]
    private Task CreateQuotationAsync() => workspace.RunAsync(async () =>
    {
        var estimate = Source.SelectedEstimate?.Value ?? throw new BusinessRuleException("Select a saved estimate.");
        var quote = await workspace.Service.CreateQuotationAsync(workspace.ProjectId(), estimate.Id);
        await workspace.LoadProjectRecordsAsync(estimate.Id, quote.Id);
        workspace.Status = $"Quotation #{quote.Id} saved.";
    });

    [RelayCommand]
    private Task PreviewDiscountAsync() => workspace.RunAsync(() =>
    {
        var quote = CurrentQuotationForChanges();
        var amount = MainViewModel.Number(Discount, "Discount");
        var newTotal = workspace.Service.PreviewDiscount(quote, amount, Reason);
        reviewedDiscount = (quote.Id, quote.RevisionNumber, amount, Reason);
        DiscountPreview = $"Current {Money.Format(quote.CurrentCents)} → Revised {Money.Format(newTotal)}";
        workspace.Status = "Review the revised total before saving.";
        return Task.CompletedTask;
    });

    [RelayCommand]
    private Task SaveDiscountAsync() => workspace.RunAsync(async () =>
    {
        _ = CurrentQuotationForChanges();
        var preview = reviewedDiscount ?? throw new BusinessRuleException("Preview the discount before saving.");
        InvalidateDiscount();
        await workspace.Service.ReviseQuotationAsync(preview.Id, preview.Version, preview.Discount, preview.Reason);
        if (SelectedQuotation?.Value.Id == preview.Id)
            ResetDraft();
        await workspace.LoadProjectRecordsAsync(Source.SelectedEstimate?.Value.Id, preview.Id);
        workspace.Status = "Discount revision committed.";
    });

    internal void ReplaceRecords(List<Quotation> records, int? quotationId)
    {
        var preferredQuotationId = quotationId;
        var previous = SelectedQuotation?.Value;
        quotationId ??= previous?.Id;
        refreshingChoices = true;
        try
        {
            Quotations = records.Select(q => new Choice<Quotation>(q,
                $"{QuoteName(q)} • {Money.Format(q.CurrentCents)}")).ToArray();
            SelectedQuotation = Quotations.FirstOrDefault(q => q.Value.Id == quotationId) ?? Quotations.FirstOrDefault();
        }
        finally
        {
            refreshingChoices = false;
        }
        RebuildSavedRecords(preferredQuotationId);
    }

    internal void ResetDraft()
    {
        Discount = Reason = "";
        InvalidateDiscount();
        DiscountDraftReset?.Invoke(this, EventArgs.Empty);
    }

    private void InvalidateDiscount()
    {
        reviewedDiscount = null;
        DiscountPreview = "";
    }
}
