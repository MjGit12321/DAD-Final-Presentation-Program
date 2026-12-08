using Avalonia.Controls;
using Avalonia.Interactivity;
using JossSteel.Desktop.ViewModels;

namespace JossSteel.Desktop.Views;

public partial class MainWindow : Window
{
    public MainWindow() => InitializeComponent();

    public event EventHandler? SampleRequested;

    private async void ChangeQuotationStatus(object? sender, SelectionChangedEventArgs args)
    {
        if (DataContext is not MainViewModel workspace ||
            sender is not ComboBox { DataContext: DashboardQuotation record } dropdown ||
            args.AddedItems.OfType<string>().FirstOrDefault() is not { } status || status == record.RemarksLabel)
            return;
        if (!await workspace.SaveDashboardRemarksAsync(record, status))
            dropdown.SelectedItem = record.RemarksLabel;
    }

    private void OpenSample(object? sender, RoutedEventArgs args) => SampleRequested?.Invoke(this, EventArgs.Empty);
}
