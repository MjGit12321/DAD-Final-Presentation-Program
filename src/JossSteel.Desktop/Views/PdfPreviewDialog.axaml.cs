using Avalonia.Controls;
using Avalonia.Interactivity;
using JossSteel.Application;
using JossSteel.Desktop.ViewModels;

namespace JossSteel.Desktop.Views;

public partial class PdfPreviewDialog : Window
{
    private readonly PdfPreviewViewModel? model;
    private readonly Func<Window, Task<bool>>? save;
    private bool saving;

    public PdfPreviewDialog() => InitializeComponent();

    public PdfPreviewDialog(PdfPreviewViewModel model, Func<Window, Task<bool>> save) : this()
    {
        this.model = model;
        this.save = save;
        DataContext = model;
        Opened += (_, _) => model.UpdateViewport(PreviewScroller.Bounds.Width, PreviewScroller.Bounds.Height);
        Closing += (_, args) =>
        {
            if (saving)
                args.Cancel = true;
        };
    }

    private void PreviewSizeChanged(object? sender, SizeChangedEventArgs args)
    {
        if (sender is ScrollViewer viewer && DataContext is PdfPreviewViewModel preview)
            preview.UpdateViewport(viewer.Bounds.Width, viewer.Bounds.Height);
    }

    private async void SavePdf(object? sender, RoutedEventArgs args)
    {
        if (saving || save is null || model is null)
            return;
        saving = true;
        SaveButton.IsEnabled = CancelButton.IsEnabled = false;
        model.ErrorMessage = "";
        var saved = false;
        try
        {
            saved = await save(this);
        }
        catch (Exception ex) when (ex is BusinessRuleException or IOException or UnauthorizedAccessException or NotSupportedException or InvalidOperationException)
        {
            model.ErrorMessage = ex is BusinessRuleException ? ex.Message : "Could not save the PDF. Check the destination and try again.";
        }
        finally
        {
            saving = false;
            SaveButton.IsEnabled = CancelButton.IsEnabled = true;
        }
        if (saved)
            Close(true);
    }

    private void Cancel(object? sender, RoutedEventArgs args)
    {
        if (!saving)
            Close(false);
    }
}
