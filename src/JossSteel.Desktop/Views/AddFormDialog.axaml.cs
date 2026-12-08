using Avalonia.Controls;
using Avalonia.Interactivity;
using CommunityToolkit.Mvvm.Input;
using JossSteel.Desktop.ViewModels;

namespace JossSteel.Desktop.Views;

public partial class AddFormDialog : Window
{
    private readonly MainViewModel? workspace;
    private readonly IAsyncRelayCommand? saveCommand;
    private bool saved;

    public AddFormDialog() => InitializeComponent();

    public AddFormDialog(string heading, Control form, object model, MainViewModel workspace,
        IAsyncRelayCommand saveCommand, string saveLabel = "Save") : this()
    {
        this.workspace = workspace;
        this.saveCommand = saveCommand;
        Title = $"{heading} | Joss Steel";
        DialogHeading.Text = heading;
        SaveButton.Content = saveLabel;
        DataContext = workspace;
        form.DataContext = model;
        FormHost.Content = form;
        Closing += (_, args) => args.Cancel = !saved && workspace.Busy;
    }

    public void Complete()
    {
        saved = true;
        Close();
    }

    private async void Save(object? sender, RoutedEventArgs args)
    {
        if (workspace?.Busy == false && saveCommand is not null)
        {
            FormStatus.IsVisible = true;
            await saveCommand.ExecuteAsync(null);
        }
    }

    private void Cancel(object? sender, RoutedEventArgs args)
    {
        if (workspace?.Busy != true) Close();
    }
}
