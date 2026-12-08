using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JossSteel.Application;
using JossSteel.Domain;

namespace JossSteel.Desktop.ViewModels;

public partial class QuotationsViewModel
{
    public ProjectsViewModel Projects => Workspace.Projects;
    internal bool IsRefreshingProjectPicker { get; private set; }
    [ObservableProperty] private IReadOnlyList<Choice<Project>> projectOptions = [];
    [ObservableProperty] private Choice<Project>? selectedRecordProject;
    public bool HasMatchingProjects => ProjectOptions.Count > 0;
    public string RecordsEmptyMessage => !Projects.HasSelectedProject ? "Select a project above to view its records."
        : SavedRecords.Count == 0 ? "This project has no saved records yet." : "No matching saved records.";

    internal void AttachProjectPicker()
    {
        Projects.PropertyChanged += OnProjectContextChanged;
        RefreshProjectOptions();
    }

    private void OnProjectContextChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName is nameof(ProjectsViewModel.AllProjectChoices) or nameof(ProjectsViewModel.SelectedProject)
            or nameof(ProjectsViewModel.SelectedCustomer))
        {
            RefreshProjectOptions();
            OnPropertyChanged(nameof(RecordsEmptyMessage));
        }
    }

    partial void OnSelectedRecordProjectChanged(Choice<Project>? value)
    {
        if (!IsRefreshingProjectPicker && value is not null)
            Projects.QuotationSelectedProject = value;
    }

    private void RefreshProjectOptions()
    {
        IsRefreshingProjectPicker = true;
        try
        {
            ProjectOptions = Projects.AllProjectChoices
                .Where(p => Projects.SelectedCustomer is null || p.Value.CustomerId == Projects.SelectedCustomer.Value.Id)
                .ToArray();
            SelectedRecordProject = ProjectOptions.FirstOrDefault(p => p.Value.Id == Projects.SelectedProject?.Value.Id);
        }
        finally
        {
            IsRefreshingProjectPicker = false;
        }
        OnPropertyChanged(nameof(HasMatchingProjects));
    }

    [RelayCommand]
    private Task LoadRecordProjectAsync() => Workspace.RunAsync(async () =>
    {
        var project = Projects.SelectedProject?.Value ?? throw new BusinessRuleException("Select a project.");
        RecordSearch = "";
        SelectedRecordType = "All records";
        await Workspace.LoadProjectRecordsAsync();
        if (Projects.SelectedProject?.Value.Id == project.Id)
            Workspace.Status = $"Loaded records for {project.Name}.";
    });
}
