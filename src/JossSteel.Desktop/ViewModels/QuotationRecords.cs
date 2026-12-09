using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JossSteel.Application;
using JossSteel.Domain;

namespace JossSteel.Desktop.ViewModels;

public sealed record SavedQuotationRecord(string Key, string Name, int Version, DateTime SavedUtc,
    Estimate? Estimate, Quotation? Snapshot, bool IsCurrent, string Reason)
{
    public bool IsDraft => Estimate?.IsDraft == true;
    public bool IsEstimate => Snapshot is null && !IsDraft;
    public string TypeLabel => IsDraft ? IsCurrent ? "Draft" : "Previous draft" : IsEstimate ? "Estimate" : IsCurrent ? "Saved" : "Previous";
    public string VersionLabel => IsDraft ? $"V{Version}" : IsEstimate ? "Saved" : Version == 0 ? "Original" : $"R{Version}";
    public string SavedDate => DateTime.SpecifyKind(SavedUtc, DateTimeKind.Utc).ToLocalTime().ToString("MMM dd, yyyy HH:mm");
    public string Amount => Snapshot is not null ? Money.Format(Snapshot.CurrentCents)
        : !IsDraft && Estimate is not null ? Money.Format(Estimate.TotalCents) : "—";
}

public partial class QuotationsViewModel
{
    private bool refreshingRecordSelection;
    public IReadOnlyList<string> RecordTypes { get; } = ["All records", "Saved quotations", "Drafts", "Previous versions", "Estimates"];
    [ObservableProperty] private string recordSearch = "";
    [ObservableProperty] private string? selectedRecordType = "All records";
    [ObservableProperty] private IReadOnlyList<SavedQuotationRecord> savedRecords = [];
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanOpenRecord), nameof(OpenRecordLabel), nameof(HasDraftSelection),
        nameof(IsPreviousSelection), nameof(CanAdjustDiscount), nameof(HasSelectedReason), nameof(HasDiscountPreview),
        nameof(SavedRecordMeasurements), nameof(SavedRecordMaterials), nameof(HasSavedRecordMaterials))]
    private SavedQuotationRecord? selectedRecord;
    public bool CanOpenRecord => SelectedRecord?.Estimate is not null;
    public bool HasDraftSelection => SelectedRecord is { Snapshot: null, Estimate: not null };
    public bool IsPreviousSelection => SelectedRecord?.IsCurrent == false;
    public bool CanAdjustDiscount => SelectedRecord is { IsCurrent: true, Snapshot: not null };
    public bool HasSelectedReason => !string.IsNullOrWhiteSpace(SelectedRecord?.Reason);
    public string OpenRecordLabel => SelectedRecord?.IsCurrent == false ? "Open copy" : SelectedRecord?.IsEstimate == true
        ? "Open / Edit" : HasDraftSelection ? "Edit draft" : "Edit quotation";
    public IReadOnlyList<SavedQuotationRecord> FilteredRecords => SavedRecords.Where(record =>
        (SelectedRecordType switch
        {
            "Saved quotations" => record.Snapshot is not null,
            "Drafts" => record.IsDraft,
            "Previous versions" => !record.IsCurrent,
            "Estimates" => record.IsEstimate,
            _ => true
        }) && MatchesRecord(record)).ToArray();
    public bool HasVisibleRecords => FilteredRecords.Count > 0;
    public string RecordCount => $"{FilteredRecords.Count} / {SavedRecords.Count}";

    private string QuoteName(Quotation quote) => string.IsNullOrWhiteSpace(quote.RecordName)
        ? RecordNames.Quotation(Workspace.Projects.SelectedProject?.Value.Name ?? "Project", quote.RecordNumber > 0 ? quote.RecordNumber : quote.Id)
        : quote.RecordName;

    private bool MatchesRecord(SavedQuotationRecord record)
    {
        var terms = (RecordSearch ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var number = record.Snapshot is { } quote ? $"Q-{quote.CreatedUtc:yyyy}-{quote.Id:D3}" : "";
        var searchable = $"{record.Name} {record.TypeLabel} {record.VersionLabel} {number} {record.SavedDate}";
        return terms.All(term => searchable.Contains(term, StringComparison.OrdinalIgnoreCase));
    }

    partial void OnRecordSearchChanged(string value) => RefreshNamedRecords();
    partial void OnSelectedRecordTypeChanged(string? value) => RefreshNamedRecords();
    partial void OnSelectedRecordChanged(SavedQuotationRecord? oldValue, SavedQuotationRecord? newValue)
    {
        if (!refreshingRecordSelection)
            ApplyRecordSelection(newValue, oldValue?.Snapshot);
    }

    private void RebuildSavedRecords(int? preferredQuotationId)
    {
        var previous = SelectedRecord;
        var estimates = Source.Estimates.ToDictionary(e => e.Value.Id, e => e.Value);
        var rows = Source.Estimates.Where(e => e.Value.IsDraft).Select(e => new SavedQuotationRecord(
            $"D-{e.Value.Id}", e.Value.RecordName, Math.Max(1, e.Value.Version), e.Value.CreatedUtc,
            e.Value, null, !e.Value.IsDraftHistory, "")).ToList();
        foreach (var choice in Quotations)
        {
            var quote = choice.Value;
            var revisions = quote.Revisions.OrderBy(r => r.Number).ToArray();
            var estimateId = revisions.FirstOrDefault(r => r.PreviousEstimateId.HasValue)?.PreviousEstimateId ?? quote.EstimateId;
            void AddVersion(int version, long amount, DateTime date, int sourceId, string reason)
            {
                estimates.TryGetValue(sourceId, out var estimate);
                var snapshot = new Quotation
                {
                    Id = quote.Id, RecordName = QuoteName(quote), RecordNumber = quote.RecordNumber,
                    EstimateId = sourceId, OriginalCents = quote.OriginalCents, CurrentCents = amount,
                    RevisionNumber = version, CreatedUtc = quote.CreatedUtc,
                    Revisions = revisions.Where(r => r.Number <= version).ToList()
                };
                rows.Add(new SavedQuotationRecord($"Q-{quote.Id}-R{version}", QuoteName(quote), version, date,
                    estimate, snapshot, version == quote.RevisionNumber, reason));
            }
            AddVersion(0, quote.OriginalCents, quote.CreatedUtc, estimateId, "");
            foreach (var revision in revisions)
            {
                estimateId = revision.NewEstimateId ?? estimateId;
                AddVersion(revision.Number, revision.NewCents, revision.CreatedUtc, estimateId, revision.Reason);
            }
            if (quote.RevisionNumber > 0 && !revisions.Any(r => r.Number == quote.RevisionNumber))
                AddVersion(quote.RevisionNumber, quote.CurrentCents, quote.CreatedUtc, quote.EstimateId, "");
        }
        var linkedEstimates = Quotations.Select(q => q.Value.EstimateId).Concat(Quotations.SelectMany(q => q.Value.Revisions)
            .SelectMany(r => new[] { r.PreviousEstimateId, r.NewEstimateId }).Where(id => id.HasValue).Select(id => id!.Value)).ToHashSet();
        rows.AddRange(Source.Estimates.Where(e => !e.Value.IsDraft && !linkedEstimates.Contains(e.Value.Id))
            .Select(e => new SavedQuotationRecord($"E-{e.Value.Id}", string.IsNullOrWhiteSpace(e.Value.RecordName)
                ? $"Estimate #{e.Value.Id}" : e.Value.RecordName, 0, e.Value.CreatedUtc, e.Value, null, true, "")));
        refreshingRecordSelection = true;
        SavedRecords = rows.OrderByDescending(r => r.SavedUtc).ThenByDescending(r => r.Version).ThenBy(r => r.Name).ToArray();
        var preferred = preferredQuotationId.HasValue
            ? SavedRecords.FirstOrDefault(r => r.Snapshot?.Id == preferredQuotationId && r.IsCurrent)
            : Source.SelectedEstimate?.Value is { IsDraft: true, IsDraftHistory: false } draft
                ? SavedRecords.FirstOrDefault(r => r.Key == $"D-{draft.Id}")
                : previous is { IsCurrent: true, Snapshot.Id: var id }
                    ? SavedRecords.FirstOrDefault(r => r.IsCurrent && r.Snapshot?.Id == id)
                    : SavedRecords.FirstOrDefault(r => r.Key == previous?.Key);
        if (preferred is not null && !FilteredRecords.Contains(preferred))
        {
            RecordSearch = "";
            SelectedRecordType = "All records";
        }
        NotifyRecordList();
        SelectedRecord = preferred ?? FilteredRecords.FirstOrDefault();
        refreshingRecordSelection = false;
        ApplyRecordSelection(SelectedRecord, previous?.Snapshot);
        if (SelectedRecord is null)
            IsRecordDetailsOpen = false;
        else if (preferredQuotationId.HasValue)
            IsRecordDetailsOpen = true;
    }

    private void NotifyRecordList()
    {
        OnPropertyChanged(nameof(FilteredRecords));
        OnPropertyChanged(nameof(HasVisibleRecords));
        OnPropertyChanged(nameof(RecordCount));
        OnPropertyChanged(nameof(RecordsEmptyMessage));
    }

    private void RefreshNamedRecords()
    {
        if (refreshingRecordSelection)
            return;
        var previous = SelectedRecord;
        refreshingRecordSelection = true;
        NotifyRecordList();
        SelectedRecord = FilteredRecords.FirstOrDefault(r => r.Key == previous?.Key) ?? FilteredRecords.FirstOrDefault();
        refreshingRecordSelection = false;
        ApplyRecordSelection(SelectedRecord, previous?.Snapshot);
    }

    private void ApplyRecordSelection(SavedQuotationRecord? record, Quotation? previous)
    {
        if (record is null) IsRecordDetailsOpen = false;
        refreshingRecordSelection = true;
        SelectedQuotation = record?.Snapshot is { } snapshot ? Quotations.FirstOrDefault(q => q.Value.Id == snapshot.Id) : null;
        refreshingRecordSelection = false;
        ApplySelection(previous, record?.Snapshot);
    }

    private Quotation CurrentQuotationForChanges()
    {
        if (!CanAdjustDiscount)
            throw new BusinessRuleException("Select the current saved quotation to change it. Previous versions can be opened as copies.");
        return SelectedQuotation?.Value ?? throw new BusinessRuleException("Select a quotation.");
    }

    [RelayCommand]
    private Task OpenSelectedRecordAsync() => Workspace.RunAsync(() =>
    {
        var row = SelectedRecord ?? throw new BusinessRuleException("Select a saved record.");
        var estimate = row.Estimate ?? throw new BusinessRuleException("The saved estimate is unavailable. Reload the project records.");
        Source.OpenForEditing(estimate, row.Snapshot, asNew: !row.IsCurrent);
        return Task.CompletedTask;
    });
}
