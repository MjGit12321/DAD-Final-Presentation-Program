using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using JossSteel.Desktop.ViewModels;

namespace JossSteel.Desktop.Views;

public partial class BomChangeDialog : Window
{
    public BomChangeDialog() => InitializeComponent();

    public BomChangeDialog(TakeoffRow row, bool edit) : this()
    {
        DataContext = row;
        Title = edit ? "Edit quantity" : "Remove material";
        Heading.Text = edit ? "Change material quantity?" : "Remove this material?";
        Explanation.Text = edit ? "Enter the new quantity and confirm the change."
            : "This material will be removed from the current quotation.";
        EditFields.IsVisible = edit;
        ImpactMessage.Text = edit ? "The material subtotal and quotation costs will be recalculated."
            : "Its cost will be excluded and the quotation total will be recalculated.";
        ConfirmLabel.Text = edit ? "Apply change" : "Remove material";
        ConfirmButton.IsDefault = edit;
        if (edit)
        {
            DialogSymbol.Data = Geometry.Parse("M 8,1 A 7,7 0 1 1 8,15 A 7,7 0 1 1 8,1 M 8,7 L 8,11 M 8,4 L 8,5");
            ConfirmSymbol.Data = Geometry.Parse("M 1,8 L 6,13 L 15,2");
            Opened += (_, _) => { QuantityInput.Focus(); QuantityInput.SelectAll(); };
        }
    }

    private void Cancel(object? sender, RoutedEventArgs args) => Close(false);
    private void Confirm(object? sender, RoutedEventArgs args) => Close(true);
}
