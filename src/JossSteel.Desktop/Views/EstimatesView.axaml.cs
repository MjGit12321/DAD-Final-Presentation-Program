using Avalonia.Controls;
using JossSteel.Desktop.ViewModels;
using JossSteel.Domain;

namespace JossSteel.Desktop.Views;

public partial class EstimatesView : UserControl
{
    public EstimatesView() => InitializeComponent();

    private async void SelectQuotationProject(object? sender, SelectionChangedEventArgs args)
    {
        // Let the two-way selection binding finish before reading the selected project.
        await Task.Yield();
        if (DataContext is EstimatesViewModel model && !model.Projects.IsRefreshing &&
            sender is ComboBox { SelectedItem: Choice<Project> selected } &&
            model.Projects.SelectedProject?.Value.Id == selected.Value.Id)
            await model.LoadProjectCommand.ExecuteAsync(null);
    }
}
