using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JossSteel.Application;
using JossSteel.Desktop.Settings;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace JossSteel.Desktop.ViewModels;

public sealed record DatabaseLocation(string Path, bool IsSample);
public sealed record DashboardQuotation(int ProjectId, int QuotationId, string Number, string Customer, string Project, string Date, string Status, string Remarks)
{
    public string RemarksLabel => QuotationStatuses.Options.Contains(Remarks) ? Remarks : QuotationStatuses.AwaitingFeedback;
    public IReadOnlyList<string> StatusOptions => QuotationStatuses.Options;
}

public sealed record Choice<T>(T Value, string Caption)
{
    public override string ToString() => Caption;
}

public partial class MainViewModel : ObservableObject
{
    private readonly DatabaseLocation location;
    private readonly ISampleWorkspace sampleWorkspace;

    public MainViewModel(SteelService service, DatabaseLocation location, ISampleWorkspace sampleWorkspace, AppearanceSettings? appearance = null)
    {
        Service = service;
        this.location = location;
        this.sampleWorkspace = sampleWorkspace;
        Appearance = appearance ?? new AppearanceSettings();
        Projects = new ProjectsViewModel(this);
        Catalog = new MaterialCatalogViewModel(this);
        Estimates = new EstimatesViewModel(this);
        Quotations = new QuotationsViewModel(this);
        Quotations.AttachProjectPicker();
    }

    internal SteelService Service { get; }
    public ProjectsViewModel Projects { get; }
    public MaterialCatalogViewModel Catalog { get; }
    public EstimatesViewModel Estimates { get; }
    public QuotationsViewModel Quotations { get; }
    public AppearanceSettings Appearance { get; }
    public string DatabasePath => location.Path;
    public bool IsSample => location.IsSample;
    public string WorkspaceLabel => IsSample ? "Sample workspace · fictional data" : "Workshop workspace";

    public string DatabaseStatus => Busy ? "Working…" : Ready ? "Ready" : "Unavailable";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(DatabaseStatus))] private bool ready;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(DatabaseStatus))] private bool busy;
    [ObservableProperty] private string status = "Opening database…";
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDashboard), nameof(IsNewQuotation), nameof(IsProjects), nameof(IsQuotations), nameof(IsMaterials), nameof(IsSettings), nameof(ShowProjectContext), nameof(SelectedNavigation))]
    private int activeTab;
    public int SelectedNavigation
    {
        get => ActiveTab switch { 0 => 0, 2 => 1, 1 => 2, 3 => 3, 4 => 4, _ => -1 };
        set
        {
            if (value is >= 0 and < 5)
                ActiveTab = value switch { 1 => 2, 2 => 1, _ => value };
        }
    }
    public bool IsDashboard => ActiveTab == 0;
    public bool IsNewQuotation => ActiveTab == 1;
    public bool IsProjects => ActiveTab == 2;
    public bool IsQuotations => ActiveTab == 3;
    public bool IsMaterials => ActiveTab == 4;
    public bool IsSettings => ActiveTab == 5;
    public bool ShowProjectContext => IsNewQuotation || IsQuotations;
    [ObservableProperty] private int totalProjects;
    [ObservableProperty] private int totalQuotations;
    [ObservableProperty] private int pendingEstimates;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasRecentQuotations))]
    private IReadOnlyList<DashboardQuotation> recentQuotations = [];
    public bool HasRecentQuotations => RecentQuotations.Count > 0;

    [RelayCommand]
    private void NewQuotation() => ActiveTab = Projects.SelectedProject is null ? 2 : 1;

    [RelayCommand]
    private void OpenSettings() => ActiveTab = 5;

    internal async Task<bool> SaveDashboardRemarksAsync(DashboardQuotation record, string status)
    {
        var saved = false;
        await RunAsync(async () =>
        {
            await Service.SaveQuotationRemarksAsync(record.QuotationId, record.Remarks, status);
            Status = $"Remarks saved for {record.Number}.";
            saved = true;
        });
        return saved;
    }

    [RelayCommand]
    private Task OpenDashboardQuotationAsync(DashboardQuotation? record) => RunAsync(async () =>
    {
        if (record is null)
            return;
        var project = Projects.AllProjectChoices.FirstOrDefault(p => p.Value.Id == record.ProjectId)
            ?? throw new BusinessRuleException("This project is unavailable. Reload the database and try again.");
        Projects.QuotationSelectedProject = project;
        Quotations.RecordSearch = "";
        Quotations.SelectedRecordType = "All records";
        await LoadProjectRecordsAsync(quotationId: record.QuotationId);
        if (Projects.SelectedProject?.Value.Id != record.ProjectId)
            return;
        if (Quotations.SelectedRecord?.Snapshot?.Id != record.QuotationId)
            throw new BusinessRuleException("This quotation is unavailable. Refresh the project records.");
        ActiveTab = 3;
        Status = $"Opened {record.Number}.";
    });

    internal async Task RefreshDashboardAsync()
    {
        var projects = await Service.ProjectsAsync();
        var rows = new List<(DateTime Created, int Id, DashboardQuotation Row)>();
        var pending = 0;
        foreach (var project in projects)
        {
            var estimates = await Service.EstimatesAsync(project.Id);
            var quotes = await Service.QuotationsAsync(project.Id);
            var quotedEstimates = quotes.Select(q => q.EstimateId).ToHashSet();
            var superseded = quotes.SelectMany(q => q.Revisions).Where(r => r.PreviousEstimateId.HasValue)
                .Select(r => r.PreviousEstimateId!.Value).ToHashSet();
            pending += estimates.Count(e => !e.IsDraftHistory &&
                (e.IsDraft || (!quotedEstimates.Contains(e.Id) && !superseded.Contains(e.Id))));
            rows.AddRange(quotes.Select(q => (q.CreatedUtc, q.Id, new DashboardQuotation(
                project.Id, q.Id, $"Q-{q.CreatedUtc:yyyy}-{q.Id:D3}", project.Customer.Name, project.Name,
                DateTime.SpecifyKind(q.CreatedUtc, DateTimeKind.Utc).ToLocalTime().ToString("MMM dd, yyyy"),
                q.RevisionNumber > 0 ? "Revised" : "Saved", q.Remarks))));
        }
        TotalProjects = projects.Count;
        TotalQuotations = rows.Count;
        PendingEstimates = pending;
        RecentQuotations = rows.OrderByDescending(r => r.Created).ThenByDescending(r => r.Id)
            .Take(6).Select(r => r.Row).ToArray();
    }

    [RelayCommand]
    private Task ReloadAsync() => RunAsync(async () =>
    {
        Ready = false;
        var fullPath = Path.GetFullPath(location.Path);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        await Service.InitializeAsync();
        if (IsSample)
            await sampleWorkspace.PopulateAsync();
        await Projects.ReloadAsync();
        await Catalog.ReloadAsync();
        if (IsSample && Projects.SelectedProject is null)
            Projects.SelectedProject = Projects.Projects.FirstOrDefault();
        await LoadProjectRecordsAsync();
        Ready = true;
        Status = IsSample ? "Sample workspace ready." : "Database ready.";
    }, requireReady: false);

    internal void ProjectChanged()
    {
        Estimates.ResetDraft();
        Estimates.ReplaceRecords([], null);
        Quotations.ResetDraft();
        Quotations.ReplaceRecords([], null);
        Quotations.RecordSearch = "";
    }

    internal async Task LoadProjectRecordsAsync(int? estimateId = null, int? quotationId = null)
    {
        if (Projects.SelectedProject is not { Value.Id: var projectId })
            return;
        var estimates = await Service.EstimatesAsync(projectId);
        var quotations = await Service.QuotationsAsync(projectId);
        if (Projects.SelectedProject?.Value.Id != projectId)
            return;
        Estimates.ReplaceRecords(estimates, estimateId);
        Quotations.ReplaceRecords(quotations, quotationId);
    }

    internal int ProjectId() => Projects.SelectedProject?.Value.Id ??
        throw new BusinessRuleException("Select a project in the Projects tab.");

    internal static decimal Number(string value, string label) =>
        decimal.TryParse(value, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
            CultureInfo.CurrentCulture, out var number)
            ? number : throw new BusinessRuleException($"Enter a valid number for {label.ToLowerInvariant()}.");

    internal async Task RunAsync(Func<Task> work, bool requireReady = true)
    {
        if (Busy || (requireReady && !Ready))
            return;
        Busy = true;
        try
        {
            await work();
            if (Ready)
                await RefreshDashboardAsync();
        }
        catch (BusinessRuleException ex)
        {
            Status = ex.Message;
        }
        catch (DbUpdateConcurrencyException)
        {
            Status = "Another operation changed the record. Reopen the project and preview again.";
        }
        catch (Exception ex) when (ex is SqliteException or DbUpdateException or IOException or UnauthorizedAccessException)
        {
            Status = Ready ? "Database operation failed. Reopen the project to check the saved records."
                : "Cannot open the database. Check its path and write permissions, then retry.";
        }
        catch (Exception ex) when (!Ready && ex is ArgumentException or InvalidOperationException or NotSupportedException)
        {
            Status = "Cannot initialize the database. Check its path and configuration, then retry.";
        }
        finally
        {
            Busy = false;
        }
    }
}
