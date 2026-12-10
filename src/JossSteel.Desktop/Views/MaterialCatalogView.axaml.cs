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
        if (sender is Button { Parent: Grid grid, DataContext: MaterialCatalogViewModel model } &&
            grid.Children.OfType<AutoCompleteBox>().FirstOrDefault() is { } input)
        {
            input.Focus();
            input.IsDropDownOpen = false;
            // The arrow browses every code; typing in the field still searches normally.
            var codes = new ListBox
            {
                ItemsSource = model.CategoryCodes,
                Width = Math.Max(240, grid.Bounds.Width - 24),
                MaxHeight = 260,
                FontSize = 14,
                BorderThickness = new Avalonia.Thickness(0),
                Padding = new Avalonia.Thickness(0)
            };
            var dropdown = new Flyout { Content = codes };
            codes.SelectionChanged += (_, _) =>
            {
                if (codes.SelectedItem is not string code) return;
                model.MaterialCode = code;
                input.IsDropDownOpen = false;
                dropdown.Hide();
            };
            dropdown.ShowAt(grid);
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
