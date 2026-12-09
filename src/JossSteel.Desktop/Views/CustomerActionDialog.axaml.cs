using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using JossSteel.Domain;

namespace JossSteel.Desktop.Views;

public partial class CustomerActionDialog : Window
{
    private bool working;
    private bool blocked;
    public Func<Task<string?>>? ConfirmAction { get; set; }

    public CustomerActionDialog() => InitializeComponent();

    public CustomerActionDialog(Customer original, Customer? updated = null, int projectCount = 0) : this()
    {
        var edit = updated is not null;
        blocked = !edit && projectCount > 0;
        var customer = updated ?? original;
        Title = edit ? "Confirm customer changes" : "Delete customer";
        Heading.Text = edit ? "Save customer changes?" : blocked ? "Customer cannot be deleted" : "Delete this customer?";
        Explanation.Text = edit ? "Review the updated customer details." : "Check the customer details before continuing.";
        CustomerName.Text = customer.Name.Trim();
        CustomerPhone.Text = string.IsNullOrWhiteSpace(customer.PhoneNumber) ? "Not provided" : customer.PhoneNumber.Trim();
        CustomerEmail.Text = string.IsNullOrWhiteSpace(customer.Email) ? "Not provided" : customer.Email.Trim();
        ImpactMessage.Text = edit ? "These details will update across the customer's projects and quotation previews."
            : blocked ? $"This customer has {projectCount} linked project(s). Deletion is blocked to preserve project and quotation records."
            : "This permanently deletes the customer. This action cannot be undone.";
        ConfirmButton.IsVisible = !blocked;
        ConfirmLabel.Text = edit ? "Save changes" : "Delete customer";
        CancelButton.Content = blocked ? "Close" : "Cancel";
        if (edit)
        {
            ActionSymbol.Data = Geometry.Parse("M 8,1 A 7,7 0 1 1 8,15 A 7,7 0 1 1 8,1 M 8,7 L 8,11 M 8,4 L 8,5");
            ConfirmSymbol.Data = Geometry.Parse("M 1,8 L 6,13 L 15,2");
        }
        Closing += (_, args) => args.Cancel = working;
    }

    private void Cancel(object? sender, RoutedEventArgs args)
    {
        if (!working) Close(false);
    }

    private async void Confirm(object? sender, RoutedEventArgs args)
    {
        if (working || blocked) return;
        if (ConfirmAction is null) { Close(true); return; }
        working = true;
        Actions.IsEnabled = false;
        ActionError.IsVisible = false;
        try
        {
            var error = await ConfirmAction();
            if (error is null)
            {
                working = false;
                Close(true);
            }
            else
            {
                ActionError.Text = error;
                ActionError.IsVisible = true;
            }
        }
        finally { working = false; Actions.IsEnabled = true; }
    }
}
