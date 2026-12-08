using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JossSteel.Application;
using JossSteel.Domain;

namespace JossSteel.Desktop.ViewModels;

public partial class QuotationsViewModel
{
    [ObservableProperty] private string recordSearch = "";
    [ObservableProperty] private Choice<Estimate>? selectedSavedDraft;
    public bool HasSelectedSavedDraft => SelectedSavedDraft is not null;
    public IReadOnlyList<Choice<Quotation>> FilteredQuotations => Quotations.Where(q => MatchesRecord(q.Caption) ||
        $"Q-{q.Value.CreatedUtc:yyyy}-{q.Value.Id:D3}".Contains((RecordSearch ?? "").Trim(), StringComparison.OrdinalIgnoreCase)).ToArray();
    public IReadOnlyList<Choice<Estimate>> FilteredDrafts => Source.Estimates
        .Where(e => e.Value.IsDraft && MatchesRecord(e.Value.RecordName)).ToArray();

    private string QuoteName(Quotation quote) => string.IsNullOrWhiteSpace(quote.RecordName)
        ? RecordNames.Quotation(Workspace.Projects.SelectedProject?.Value.Name ?? "Project", quote.RecordNumber > 0 ? quote.RecordNumber : quote.Id)
        : quote.RecordName;

    private bool MatchesRecord(string name)
    {
        var search = (RecordSearch ?? "").Trim();
        return search.Length == 0 || name.Contains(search, StringComparison.OrdinalIgnoreCase) ||
            (Workspace.Projects.SelectedProject?.Value.Customer.Name ?? "").Contains(search, StringComparison.OrdinalIgnoreCase);
    }

    partial void OnSelectedSavedDraftChanged(Choice<Estimate>? value) => OnPropertyChanged(nameof(HasSelectedSavedDraft));
    partial void OnQuotationsChanged(IReadOnlyList<Choice<Quotation>> value) => OnPropertyChanged(nameof(FilteredQuotations));
    partial void OnRecordSearchChanged(string value) => RefreshNamedRecords();

    private void RefreshNamedRecords()
    {
        OnPropertyChanged(nameof(FilteredQuotations));
        OnPropertyChanged(nameof(FilteredDrafts));
        if (SelectedQuotation is not null && !FilteredQuotations.Contains(SelectedQuotation))
            SelectedQuotation = null;
        var draftId = Source.SelectedEstimate?.Value.IsDraft == true ? Source.SelectedEstimate.Value.Id : SelectedSavedDraft?.Value.Id;
        SelectedSavedDraft = FilteredDrafts.FirstOrDefault(e => e.Value.Id == draftId);
    }

    [RelayCommand]
    private Task OpenSavedDraftAsync() => Workspace.RunAsync(() =>
    {
        var draft = SelectedSavedDraft?.Value ?? throw new BusinessRuleException("Select a saved draft.");
        Source.OpenForEditing(draft, null);
        return Task.CompletedTask;
    });
}
