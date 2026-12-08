using Avalonia.Controls;
using Avalonia.Interactivity;
using JossSteel.Desktop.ViewModels;

namespace JossSteel.Desktop.Views;

public partial class ProjectsView : UserControl
{
    private CustomerDialog? customerDialog;

    public ProjectsView() => InitializeComponent();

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
