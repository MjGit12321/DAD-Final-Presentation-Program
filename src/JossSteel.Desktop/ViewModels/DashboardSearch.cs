using CommunityToolkit.Mvvm.ComponentModel;
using JossSteel.Application;

namespace JossSteel.Desktop.ViewModels;

public partial class MainViewModel
{
    private IReadOnlyList<DashboardQuotation> allDashboardQuotations = [];
    public IReadOnlyList<string> DashboardStatusFilters { get; } = ["All statuses", .. QuotationStatuses.Options];
    [ObservableProperty] private string dashboardSearch = "";
    [ObservableProperty] private string? dashboardStatusFilter = "All statuses";

    public IReadOnlyList<DashboardQuotation> DashboardResults
    {
        get
        {
            var terms = (DashboardSearch ?? "").Split((char[]?)null,
                StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            return allDashboardQuotations.Where(q =>
                (string.IsNullOrEmpty(DashboardStatusFilter) || DashboardStatusFilter == "All statuses" ||
                    q.RemarksLabel == DashboardStatusFilter) &&
                terms.All(term => $"{q.Customer} {q.Project} {q.Number}"
                    .Contains(term, StringComparison.OrdinalIgnoreCase))).ToArray();
        }
    }

    public bool HasDashboardResults => DashboardResults.Count > 0;
    public string DashboardResultCount => $"{DashboardResults.Count} / {TotalQuotations}";
    public string DashboardEmptyMessage => TotalQuotations == 0 ? "No quotations yet" : "No matching quotations";

    partial void OnDashboardSearchChanged(string value) => NotifyDashboardResults();
    partial void OnDashboardStatusFilterChanged(string? value) => NotifyDashboardResults();

    private void ReplaceDashboardQuotations(IReadOnlyList<DashboardQuotation> rows)
    {
        allDashboardQuotations = rows;
        RecentQuotations = rows.Take(6).ToArray();
        NotifyDashboardResults();
    }

    private void NotifyDashboardResults()
    {
        OnPropertyChanged(nameof(DashboardResults));
        OnPropertyChanged(nameof(HasDashboardResults));
        OnPropertyChanged(nameof(DashboardResultCount));
        OnPropertyChanged(nameof(DashboardEmptyMessage));
    }
}
