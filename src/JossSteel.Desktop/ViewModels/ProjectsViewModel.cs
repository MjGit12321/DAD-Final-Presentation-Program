using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JossSteel.Application;
using JossSteel.Domain;

namespace JossSteel.Desktop.ViewModels;

public partial class ProjectsViewModel(MainViewModel workspace) : ObservableObject
{
    private List<Project> allProjects = [];
    private bool refreshingChoices;
    public string ProjectContext => SelectedProject is { Value: var project }
        ? $"{project.Name}  ·  {project.Customer.Name}"
        : "No project selected";

    [ObservableProperty] private string customerName = "";
    [ObservableProperty] private string projectName = "";
    [ObservableProperty] private string projectFilter = "";
    [ObservableProperty] private IReadOnlyList<Choice<Customer>> customers = [];
    [ObservableProperty] private IReadOnlyList<Choice<Project>> projects = [];
    [ObservableProperty] private Choice<Customer>? selectedCustomer;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ProjectContext))] private Choice<Project>? selectedProject;

    partial void OnProjectFilterChanged(string value) => FilterProjects();

    partial void OnSelectedProjectChanged(Choice<Project>? oldValue, Choice<Project>? newValue)
    {
        if (!refreshingChoices && oldValue?.Value.Id != newValue?.Value.Id)
            workspace.ProjectChanged();
    }

    [RelayCommand]
    private Task AddCustomerAsync() => workspace.RunAsync(async () =>
    {
        var id = await workspace.Service.AddCustomerAsync(CustomerName);
        CustomerName = "";
        await ReloadAsync(customerId: id);
        workspace.Status = "Customer saved.";
    });

    [RelayCommand]
    private Task AddProjectAsync() => workspace.RunAsync(async () =>
    {
        var id = await workspace.Service.AddProjectAsync(
            SelectedCustomer?.Value.Id ?? throw new BusinessRuleException("Select a customer."), ProjectName);
        ProjectName = "";
        ProjectFilter = "";
        await ReloadAsync(projectId: id);
        await workspace.LoadProjectRecordsAsync();
        workspace.Status = "Project saved and selected.";
    });

    [RelayCommand]
    private Task OpenProjectAsync() => workspace.RunAsync(async () =>
    {
        var selected = SelectedProject ?? throw new BusinessRuleException("Select a project.");
        await workspace.LoadProjectRecordsAsync();
        workspace.Status = $"Opened {selected.Caption}.";
    });

    internal async Task ReloadAsync(int? customerId = null, int? projectId = null)
    {
        customerId ??= SelectedCustomer?.Value.Id;
        Customers = (await workspace.Service.CustomersAsync()).Select(c => new Choice<Customer>(c, $"{c.Name} (#{c.Id})")).ToArray();
        SelectedCustomer = Customers.FirstOrDefault(c => c.Value.Id == customerId);
        allProjects = await workspace.Service.ProjectsAsync();
        FilterProjects(projectId);
    }

    private void FilterProjects(int? projectId = null)
    {
        var previous = SelectedProject;
        projectId ??= previous?.Value.Id;
        var choices = allProjects.Select(p => new Choice<Project>(p, $"{p.Name} — {p.Customer.Name} (#{p.Id})"))
            .Where(p => p.Caption.Contains(ProjectFilter.Trim(), StringComparison.CurrentCultureIgnoreCase)).ToArray();
        refreshingChoices = true;
        try
        {
            Projects = choices;
            SelectedProject = choices.FirstOrDefault(p => p.Value.Id == projectId);
        }
        finally
        {
            refreshingChoices = false;
        }
        if (previous?.Value.Id != SelectedProject?.Value.Id)
            workspace.ProjectChanged();
    }
}
