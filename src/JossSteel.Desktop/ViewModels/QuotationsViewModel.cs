using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JossSteel.Application;
using JossSteel.Domain;

namespace JossSteel.Desktop.ViewModels;

public sealed record RevisionRow(string Sequence, string Date, string Before, string After, string Reason);
public sealed record QuotationDetails(string Number, string Status, string Date, string Project, string Customer,
    string Dimensions, IReadOnlyList<CostRow> Materials, string Labor, string Expenses, string Markup, bool HasEstimate,
    string PhoneNumber, string Email, string SlatCount);

public partial class QuotationsViewModel(MainViewModel workspace) : ObservableObject
{
    public EstimatesViewModel Source => workspace.Estimates;
    public string QuotationCount => $"{Quotations.Count} {(Quotations.Count == 1 ? "quotation" : "quotations")}";
    public bool HasQuotation => SelectedQuotation is not null;
    public bool HasRevisions => RevisionLines.Count > 0;
    private (int Id, int Version, decimal Discount, string Reason)? reviewedDiscount;
    private bool refreshingChoices;

    [ObservableProperty] private QuotationDetails? details;

    [ObservableProperty] private string discount = "";
    [ObservableProperty] private string reason = "";
    [ObservableProperty] private string quotationOriginal = "";
    [ObservableProperty] private string quotationCurrent = "";
    [ObservableProperty] private string quotationSource = "";
    [ObservableProperty] private string discountPreview = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasRevisions))] private IReadOnlyList<RevisionRow> revisionLines = [];
    [ObservableProperty, NotifyPropertyChangedFor(nameof(QuotationCount))] private IReadOnlyList<Choice<Quotation>> quotations = [];
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasQuotation))] private Choice<Quotation>? selectedQuotation;

    partial void OnSelectedQuotationChanged(Choice<Quotation>? oldValue, Choice<Quotation>? newValue)
    {
        if (!refreshingChoices)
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
        Details = quote is null ? null : new QuotationDetails(
            $"Quotation #Q-{quote.CreatedUtc:yyyy}-{quote.Id:D3}",
            quote.RevisionNumber > 0 ? "Revised" : "Saved",
            DateTime.SpecifyKind(quote.CreatedUtc, DateTimeKind.Utc).ToLocalTime().ToString("MMM dd, yyyy"),
            project?.Name ?? "", project?.Customer.Name ?? "",
            estimate is null ? "" : $"{estimate.WidthMetres:0.###} m wide × {estimate.HeightMetres:0.###} m high",
            estimate?.Lines.Select(l => new CostRow(l.Name + (l.IsExtra ? " (extra)" : ""),
                $"{l.Quantity:0.###} {l.Unit}", Money.Format(l.UnitPriceCents), Money.Format(l.TotalCents))).ToArray() ?? [],
            estimate is null ? "" : Money.Format(estimate.LaborCents),
            estimate is null ? "" : Money.Format(estimate.ExpensesCents),
            estimate is null ? "" : $"{Money.Format(estimate.MarkupCents)} ({estimate.MarkupPercent:0.##}%)",
            estimate is not null,
            string.IsNullOrWhiteSpace(project?.Customer.PhoneNumber) ? "Not provided" : project.Customer.PhoneNumber,
            string.IsNullOrWhiteSpace(project?.Customer.Email) ? "Not provided" : project.Customer.Email,
            estimate?.SlatCount is int slats ? $"{slats} slats (62 mm effective width)" : "Not recorded for this estimate");
    }

    [RelayCommand]
    private void OpenProjects() => workspace.ActiveTab = 2;

    [RelayCommand]
    private void NewEstimate() => workspace.ActiveTab = 1;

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
        var quote = SelectedQuotation?.Value ?? throw new BusinessRuleException("Select a quotation.");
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
        var previous = SelectedQuotation?.Value;
        quotationId ??= previous?.Id;
        refreshingChoices = true;
        try
        {
            Quotations = records.Select(q => new Choice<Quotation>(q,
                $"Quotation #{q.Id} • {Money.Format(q.CurrentCents)}")).ToArray();
            SelectedQuotation = Quotations.FirstOrDefault(q => q.Value.Id == quotationId) ?? Quotations.FirstOrDefault();
        }
        finally
        {
            refreshingChoices = false;
        }
        ApplySelection(previous, SelectedQuotation?.Value);
    }

    internal void ResetDraft()
    {
        Discount = Reason = "";
        InvalidateDiscount();
    }

    private void InvalidateDiscount()
    {
        reviewedDiscount = null;
        DiscountPreview = "";
    }
}
