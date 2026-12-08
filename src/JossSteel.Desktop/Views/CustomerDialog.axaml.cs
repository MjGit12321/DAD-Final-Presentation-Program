using Avalonia.Controls;
using Avalonia.Interactivity;
using JossSteel.Desktop.ViewModels;

namespace JossSteel.Desktop.Views;

public partial class CustomerDialog : Window
{
    private readonly ProjectsViewModel? model;
    private bool saved;

    public CustomerDialog() => InitializeComponent();

    public CustomerDialog(ProjectsViewModel model) : this()
    {
        this.model = model;
        DataContext = model;
        model.CustomerSaved += OnCustomerSaved;
        Opened += (_, _) => CustomerNameInput.Focus();
        Closing += (_, args) =>
        {
            if (!saved && model.Workspace.Busy)
                args.Cancel = true;
        };
        Closed += (_, _) =>
        {
            model.CustomerSaved -= OnCustomerSaved;
            model.CustomerName = "";
            model.CustomerPhoneNumber = "";
            model.CustomerEmail = "";
        };
    }

    private void OnCustomerSaved(object? sender, EventArgs args)
    {
        saved = true;
        Close();
    }

    private void Cancel(object? sender, RoutedEventArgs args)
    {
        if (model?.Workspace.Busy != true)
            Close();
    }
}
