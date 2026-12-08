using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using JossSteel.Application;
using JossSteel.Desktop.Export;
using JossSteel.Desktop.ViewModels;
using JossSteel.Domain;

namespace JossSteel.Desktop.Views;

public partial class QuotationsView : UserControl
{
    public QuotationsView() => InitializeComponent();

    private async void SelectRecordProject(object? sender, SelectionChangedEventArgs args)
    {
        if (DataContext is not QuotationsViewModel model || model.IsRefreshingProjectPicker || model.Projects.IsRefreshing)
            return;
        var selected = args.AddedItems.OfType<Choice<Project>>().FirstOrDefault();
        if (selected is null)
            return;
        // Allow the selection binding to update the shared project before loading its records.
        await Task.Yield();
        if (model.Projects.SelectedProject?.Value.Id == selected.Value.Id)
            await model.LoadRecordProjectCommand.ExecuteAsync(null);
    }

    private async void SaveCustomerPdf(object? sender, RoutedEventArgs args)
    {
        if (DataContext is not QuotationsViewModel model)
            return;
        await model.SaveCustomerPdfAsync(async document =>
        {
            var owner = TopLevel.GetTopLevel(this) as Window
                ?? throw new BusinessRuleException("The quotation preview is unavailable in this window.");
            var rendered = await Task.Run(() => CustomerQuotationPdf.RenderWithPreview(document));
            var stem = $"{document.RecordName} - {document.Number}{(document.Revision > 0 ? $" - R{document.Revision}" : "")}";
            var invalidCharacters = Path.GetInvalidFileNameChars();
            var fileName = new string(stem.Select(c => c < 32 || invalidCharacters.Contains(c) ? '_' : c).ToArray()).Trim().TrimEnd('.');
            using var previewModel = new PdfPreviewViewModel(document.RecordName, rendered.PreviewPages);
            var preview = new PdfPreviewDialog(previewModel, async dialog =>
            {
                var storage = dialog.StorageProvider;
                if (!storage.CanSave)
                    throw new BusinessRuleException("Saving files is unavailable in this window.");
                using var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
                {
                    Title = "Save customer quotation PDF",
                    SuggestedFileName = $"{fileName}.pdf",
                    DefaultExtension = "pdf",
                    FileTypeChoices = [new FilePickerFileType("PDF document") { Patterns = ["*.pdf"], MimeTypes = ["application/pdf"] }],
                    ShowOverwritePrompt = true
                });
                if (file is null)
                    return false;
                await using var stream = await file.OpenWriteAsync();
                if (stream.CanSeek)
                {
                    stream.SetLength(0);
                    stream.Position = 0;
                }
                await stream.WriteAsync(rendered.PdfBytes);
                await stream.FlushAsync();
                return true;
            });
            return await preview.ShowDialog<bool>(owner);
        });
    }
}
