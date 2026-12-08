using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JossSteel.Application;
using JossSteel.Domain;

namespace JossSteel.Desktop.ViewModels;

public partial class ProjectsViewModel(MainViewModel workspace) : ObservableObject
{
    private List<Project> allProjects = [];
    private bool refreshingChoices;
    private bool refreshingCustomers;
    internal bool IsRefreshing => refreshingChoices || refreshingCustomers;
    public MainViewModel Workspace => workspace;
    public event EventHandler? CustomerSaved;
    public bool HasProjects => Projects.Count > 0;
    public bool HasSelectedProject => SelectedProject is not null;
    public bool HasSelectedCustomer => SelectedCustomer is not null;
    public Choice<Project>? QuotationSelectedProject
    {
        get => SelectedProject;
        set
        {
            if (value is not null && ProjectFilter.Length > 0)
                ProjectFilter = "";
            SelectedProject = value;
        }
    }
    public string SelectedCustomerPhone => string.IsNullOrWhiteSpace(SelectedCustomer?.Value.PhoneNumber)
        ? "Not provided" : SelectedCustomer.Value.PhoneNumber;
    public string SelectedCustomerEmail => string.IsNullOrWhiteSpace(SelectedCustomer?.Value.Email)
        ? "Not provided" : SelectedCustomer.Value.Email;
    public string ProjectContext => SelectedProject is { Value: var project }
        ? $"{project.Name}  ·  {project.Customer.Name}"
        : "No project selected";

    [ObservableProperty] private string customerName = "";
    [ObservableProperty] private string customerPhoneNumber = "";
    [ObservableProperty] private string customerEmail = "";
    [ObservableProperty] private string projectName = "";
    [ObservableProperty] private string projectFilter = "";
    [ObservableProperty] private bool isProjectFormOpen;
    [ObservableProperty] private IReadOnlyList<Choice<Customer>> customers = [];
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasProjects))] private IReadOnlyList<Choice<Project>> projects = [];
    [ObservableProperty] private IReadOnlyList<Choice<Project>> customerProjects = [];
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasSelectedCustomer), nameof(SelectedCustomerPhone), nameof(SelectedCustomerEmail))] private Choice<Customer>? selectedCustomer;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ProjectContext), nameof(HasSelectedProject), nameof(QuotationSelectedProject))] private Choice<Project>? selectedProject;

    partial void OnProjectFilterChanged(string value) => FilterProjects();

    partial void OnSelectedCustomerChanged(Choice<Customer>? oldValue, Choice<Customer>? newValue)
    {
        if (refreshingCustomers || oldValue?.Value.Id == newValue?.Value.Id)
            return;
        ProjectName = "";
        IsProjectFormOpen = false;
        FilterProjects();
    }

    [RelayCommand]
    private void ShowAllCustomers() => SelectedCustomer = null;

    [RelayCommand]
    private void ShowProjectForm()
    {
        if (HasSelectedCustomer)
            IsProjectFormOpen = true;
    }

    [RelayCommand]
    private void HideProjectForm()
    {
        if (workspace.Busy)
            return;
        ProjectName = "";
        IsProjectFormOpen = false;
    }

    partial void OnSelectedProjectChanged(Choice<Project>? oldValue, Choice<Project>? newValue)
    {
        if (!refreshingChoices && oldValue?.Value.Id != newValue?.Value.Id)
        {
            workspace.ProjectChanged();
            if (newValue is not null && SelectedCustomer?.Value.Id != newValue.Value.CustomerId &&
                Customers.FirstOrDefault(c => c.Value.Id == newValue.Value.CustomerId) is { } customer)
                SelectedCustomer = customer;
        }
    }

    [RelayCommand]
    private Task AddCustomerAsync() => workspace.RunAsync(async () =>
    {
        var id = await workspace.Service.AddCustomerAsync(CustomerName, CustomerPhoneNumber, CustomerEmail);
        CustomerName = "";
        CustomerPhoneNumber = CustomerEmail = "";
        await ReloadAsync(customerId: id);
        workspace.Status = "Customer saved.";
        CustomerSaved?.Invoke(this, EventArgs.Empty);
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
        IsProjectFormOpen = false;
        workspace.Status = "Project saved and selected.";
    });

    [RelayCommand]
    private Task OpenProjectAsync() => workspace.RunAsync(async () =>
    {
        var selected = SelectedProject ?? throw new BusinessRuleException("Select a project.");
        await workspace.LoadProjectRecordsAsync();
        if (SelectedProject?.Value.Id != selected.Value.Id)
            return;
        workspace.ActiveTab = 1;
        workspace.Status = $"Opened {selected.Caption}.";
    });

    [RelayCommand]
    private Task ViewQuotationsAsync() => workspace.RunAsync(async () =>
    {
        var selected = SelectedProject ?? throw new BusinessRuleException("Select a project.");
        await workspace.LoadProjectRecordsAsync();
        if (SelectedProject?.Value.Id != selected.Value.Id)
            return;
        workspace.ActiveTab = 3;
        workspace.Status = $"Opened quotations for {selected.Value.Name}.";
    });

    internal async Task ReloadAsync(int? customerId = null, int? projectId = null)
    {
        var previousCustomerId = SelectedCustomer?.Value.Id;
        customerId ??= SelectedCustomer?.Value.Id;
        var customers = (await workspace.Service.CustomersAsync()).Select(c => new Choice<Customer>(c, c.Name)).ToArray();
        refreshingCustomers = true;
        try
        {
            Customers = customers;
            SelectedCustomer = Customers.FirstOrDefault(c => c.Value.Id == customerId);
        }
        finally
        {
            refreshingCustomers = false;
        }
        if (previousCustomerId != SelectedCustomer?.Value.Id)
        {
            ProjectName = "";
            IsProjectFormOpen = false;
        }
        allProjects = await workspace.Service.ProjectsAsync();
        FilterProjects(projectId);
    }

    private void FilterProjects(int? projectId = null)
    {
        var previous = SelectedProject;
        projectId ??= previous?.Value.Id;
        var customerChoices = allProjects.Select(p => new Choice<Project>(p, $"{p.Name} — {p.Customer.Name} (#{p.Id})"))
            .Where(p => SelectedCustomer is null || p.Value.CustomerId == SelectedCustomer.Value.Id).ToArray();
        var choices = customerChoices
            .Where(p => p.Caption.Contains(ProjectFilter.Trim(), StringComparison.CurrentCultureIgnoreCase)).ToArray();
        refreshingChoices = true;
        try
        {
            CustomerProjects = SelectedCustomer is null ? [] : customerChoices;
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
