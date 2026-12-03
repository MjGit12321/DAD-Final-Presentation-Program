using Avalonia.Controls;
using Avalonia.Interactivity;

namespace JossSteel.Desktop.Views;

public partial class MainWindow : Window
{
    public MainWindow() => InitializeComponent();

    public event EventHandler? SampleRequested;

    private void OpenSample(object? sender, RoutedEventArgs args) => SampleRequested?.Invoke(this, EventArgs.Empty);
}
