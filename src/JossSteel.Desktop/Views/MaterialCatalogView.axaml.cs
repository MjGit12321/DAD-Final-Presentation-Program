using Avalonia.Controls;
using Avalonia.Data.Converters;
using System.Globalization;
using JossSteel.Application;
using Avalonia.Interactivity;

namespace JossSteel.Desktop.Views;

public partial class MaterialCatalogView : UserControl
{
    public MaterialCatalogView() => InitializeComponent();

    private void OpenCategoryCodes(object? sender, RoutedEventArgs args)
    {
        CategoryCodeInput.Focus();
        CategoryCodeInput.IsDropDownOpen = true;
    }
}

public sealed class MaterialPriceConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is long cents ? Money.Format(cents) : "Price needed";

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
