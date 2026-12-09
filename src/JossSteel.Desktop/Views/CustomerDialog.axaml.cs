using Avalonia.Controls;
using Avalonia.Interactivity;
using JossSteel.Desktop.ViewModels;
using JossSteel.Domain;

namespace JossSteel.Desktop.Views;

public partial class CustomerDialog : Window
{
    private readonly ProjectsViewModel? model;
    private bool saved;
    private readonly Customer? originalCustomer;
    private bool confirming;

    public CustomerDialog() => InitializeComponent();

    public CustomerDialog(ProjectsViewModel model, bool edit = false) : this()
    {
        this.model = model;
        if (edit && model.SelectedCustomer is { } selected)
        {
            originalCustomer = ProjectsViewModel.CopyCustomer(selected.Value);
            model.CustomerName = originalCustomer.Name;
            model.CustomerPhoneNumber = originalCustomer.PhoneNumber;
            model.CustomerEmail = originalCustomer.Email;
            Title = "Edit Customer | Joss Steel";
            DialogHeading.Text = "Edit Customer";
            SaveLabel.Text = "Save changes";
        }
        MaxHeight = 620;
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

    private async void SaveCustomer(object? sender, RoutedEventArgs args)
    {
        if (model is null || model.Workspace.Busy || confirming) return;
        CustomerOperationError.IsVisible = false;
        if (originalCustomer is not null)
        {
            confirming = true;
            try
            {
                var updated = new Customer { Name = model.CustomerName, PhoneNumber = model.CustomerPhoneNumber, Email = model.CustomerEmail };
                var confirmation = new CustomerActionDialog(originalCustomer, updated);
                if (!await confirmation.ShowDialog<bool>(this)) return;
                await model.UpdateCustomerAsync(originalCustomer);
            }
            finally { confirming = false; }
        }
        else await model.AddCustomerCommand.ExecuteAsync(null);
        if (!saved) CustomerOperationError.IsVisible = model.Workspace.StatusIsError;
    }
}
