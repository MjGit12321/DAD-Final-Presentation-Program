using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JossSteel.Application;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace JossSteel.Desktop.ViewModels;

public sealed record DatabaseLocation(string Path, bool IsSample);

public sealed record Choice<T>(T Value, string Caption)
{
    public override string ToString() => Caption;
}

public partial class MainViewModel : ObservableObject
{
    private readonly DatabaseLocation location;
    private readonly ISampleWorkspace sampleWorkspace;

    public MainViewModel(SteelService service, DatabaseLocation location, ISampleWorkspace sampleWorkspace)
    {
        Service = service;
        this.location = location;
        this.sampleWorkspace = sampleWorkspace;
        Projects = new ProjectsViewModel(this);
        Catalog = new MaterialCatalogViewModel(this);
        Estimates = new EstimatesViewModel(this);
        Quotations = new QuotationsViewModel(this);
    }

    internal SteelService Service { get; }
    public ProjectsViewModel Projects { get; }
    public MaterialCatalogViewModel Catalog { get; }
    public EstimatesViewModel Estimates { get; }
    public QuotationsViewModel Quotations { get; }
    public string DatabasePath => location.Path;
    public bool IsSample => location.IsSample;
    public string WorkspaceLabel => IsSample ? "Sample workspace · fictional data" : "Workshop workspace";

    [ObservableProperty] private bool ready;
    [ObservableProperty] private bool busy;
    [ObservableProperty] private string status = "Opening database…";
    [ObservableProperty] private int activeTab;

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
