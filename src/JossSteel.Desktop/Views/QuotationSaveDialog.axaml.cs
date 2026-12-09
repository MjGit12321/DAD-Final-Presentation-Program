using Avalonia.Controls;
using Avalonia.Interactivity;
using JossSteel.Desktop.ViewModels;

namespace JossSteel.Desktop.Views;

public partial class QuotationSaveDialog : Window
{
    public QuotationSaveDialog() => InitializeComponent();

    public QuotationSaveDialog(EstimatesViewModel model, bool draft) : this()
    {
        DataContext = model;
        Title = draft ? "Save draft" : "Save quotation";
        Heading.Text = draft ? "Save this draft?" : "Save this quotation?";
        RecordType.Text = draft ? "Draft" : "Quotation";
        TotalLabel.Text = draft ? "Current final price" : "Final price";
        TotalCard.IsVisible = !draft || (model.HasPreview && model.PreviewFinalTotal != "—");
        SaveInformation.Text = draft
            ? "Your current progress will be saved. You can complete or edit this draft later."
            : "The reviewed quotation will be saved. You can still edit it if the customer requests changes.";
        ConfirmLabel.Text = draft ? "Save draft" : "Save quotation";
    }

    private void Cancel(object? sender, RoutedEventArgs args) => Close(false);
    private void Confirm(object? sender, RoutedEventArgs args) => Close(true);
}
