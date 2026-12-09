using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Controls.Templates;
using JossSteel.Desktop.ViewModels;

namespace JossSteel.Desktop.Views;

public partial class ProjectsView : UserControl
{
    private CustomerDialog? customerDialog;
    private bool customerActionOpen;

    public ProjectsView() => InitializeComponent();

    private async void EditCustomer(object? sender, RoutedEventArgs args)
    {
        if (customerDialog is not null || customerActionOpen || DataContext is not ProjectsViewModel model ||
            model.Workspace.Busy || !model.HasSelectedCustomer || TopLevel.GetTopLevel(this) is not Window owner)
            return;
        customerDialog = new CustomerDialog(model, edit: true)
        {
            MaxHeight = Math.Max(320, owner.ClientSize.Height - 64)
        };
        try { await customerDialog.ShowDialog(owner); }
        finally { customerDialog = null; }
    }

    private async void DeleteCustomer(object? sender, RoutedEventArgs args)
    {
        if (customerDialog is not null || customerActionOpen || DataContext is not ProjectsViewModel model ||
            model.Workspace.Busy || model.SelectedCustomer is not { } selected || TopLevel.GetTopLevel(this) is not Window owner)
            return;
        customerActionOpen = true;
        var expected = ProjectsViewModel.CopyCustomer(selected.Value);
        var dialog = new CustomerActionDialog(expected, projectCount: model.SelectedCustomerProjectCount)
        {
            ConfirmAction = async () => await model.DeleteCustomerAsync(expected) ? null : model.Workspace.Status
        };
        try { await dialog.ShowDialog<bool>(owner); }
        finally { customerActionOpen = false; }
    }

    private async void OpenProjectDialog(object? sender, RoutedEventArgs args)
    {
        if (DataContext is not ProjectsViewModel model || model.Workspace.Busy || !model.HasSelectedCustomer ||
            TopLevel.GetTopLevel(this) is not Window owner)
            return;
        model.ProjectName = model.ProjectAddress = model.ProjectCompany = "";
        var form = ((IDataTemplate)Resources["AddProjectForm"]!).Build(model)!;
        var dialog = new AddFormDialog("Add project", form, model, model.Workspace, model.AddProjectCommand, "Save project")
        {
            Width = 480,
            Height = double.NaN,
            MinHeight = 0,
            MaxHeight = Math.Max(320, owner.ClientSize.Height - 64),
            SizeToContent = SizeToContent.Height,
            CanResize = false
        };
        void Saved(object? source, EventArgs e) => dialog.Complete();
        model.ProjectSaved += Saved;
        try { await dialog.ShowDialog(owner); }
        finally { model.ProjectSaved -= Saved; model.ProjectName = model.ProjectAddress = model.ProjectCompany = ""; }
    }

    private async void OpenCustomerDialog(object? sender, RoutedEventArgs args)
    {
        if (customerDialog is not null || customerActionOpen || DataContext is not ProjectsViewModel model || model.Workspace.Busy ||
            TopLevel.GetTopLevel(this) is not Window owner)
            return;

        customerDialog = new CustomerDialog(model);
        customerDialog.MaxHeight = Math.Max(320, owner.ClientSize.Height - 64);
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
