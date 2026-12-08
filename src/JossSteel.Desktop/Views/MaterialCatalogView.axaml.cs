using Avalonia.Controls;
using Avalonia.Data.Converters;
using System.Globalization;
using JossSteel.Application;
using Avalonia.Interactivity;
using Avalonia.Controls.Templates;
using JossSteel.Desktop.ViewModels;

namespace JossSteel.Desktop.Views;

public partial class MaterialCatalogView : UserControl
{
    public MaterialCatalogView() => InitializeComponent();

    private async void OpenMaterialDialog(object? sender, RoutedEventArgs args)
    {
        if (DataContext is not MaterialCatalogViewModel model || model.Workspace.Busy ||
            TopLevel.GetTopLevel(this) is not Window owner)
            return;
        model.MaterialName = model.MaterialUnit = model.NewMaterialPrice = "";
        var form = ((IDataTemplate)Resources["AddMaterialForm"]!).Build(model)!;
        var dialog = new AddFormDialog("Add material", form, model, model.Workspace, model.AddMaterialCommand);
        void Saved(object? source, EventArgs e) => dialog.Complete();
        model.MaterialSaved += Saved;
        try { await dialog.ShowDialog(owner); }
        finally
        {
            model.MaterialSaved -= Saved;
            model.MaterialName = model.MaterialUnit = model.NewMaterialPrice = "";
        }
    }

    private void OpenCategoryCodes(object? sender, RoutedEventArgs args)
    {
        if (sender is Button { Parent: Grid grid } && grid.Children.OfType<AutoCompleteBox>().FirstOrDefault() is { } input)
        {
            input.Focus();
            input.IsDropDownOpen = true;
        }
    }
}

public sealed class MaterialPriceConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is long cents ? Money.Format(cents) : "Price needed";

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
