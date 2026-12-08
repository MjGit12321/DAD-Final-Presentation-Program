using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Controls.Templates;
using JossSteel.Desktop.ViewModels;

namespace JossSteel.Desktop.Views;

public partial class ProjectsView : UserControl
{
    private CustomerDialog? customerDialog;

    public ProjectsView() => InitializeComponent();

    private async void OpenProjectDialog(object? sender, RoutedEventArgs args)
    {
        if (DataContext is not ProjectsViewModel model || model.Workspace.Busy || !model.HasSelectedCustomer ||
            TopLevel.GetTopLevel(this) is not Window owner)
            return;
        model.ProjectName = model.ProjectAddress = model.ProjectCompany = "";
        var form = ((IDataTemplate)Resources["AddProjectForm"]!).Build(model)!;
        var dialog = new AddFormDialog("Add project", form, model, model.Workspace, model.AddProjectCommand);
        void Saved(object? source, EventArgs e) => dialog.Complete();
        model.ProjectSaved += Saved;
        try { await dialog.ShowDialog(owner); }
        finally { model.ProjectSaved -= Saved; model.ProjectName = model.ProjectAddress = model.ProjectCompany = ""; }
    }

    private async void OpenCustomerDialog(object? sender, RoutedEventArgs args)
    {
        if (customerDialog is not null || DataContext is not ProjectsViewModel model ||
            TopLevel.GetTopLevel(this) is not Window owner)
            return;

        customerDialog = new CustomerDialog(model);
        try
        {
            await customerDialog.ShowDialog(owner);
        }
        finally
        {
            customerDialog = null;
        }
    }
}
