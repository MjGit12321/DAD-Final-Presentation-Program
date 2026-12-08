using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using JossSteel.Application;
using JossSteel.Desktop.Export;
using JossSteel.Desktop.ViewModels;

namespace JossSteel.Desktop.Views;

public partial class QuotationsView : UserControl
{
    public QuotationsView() => InitializeComponent();

    private async void SaveCustomerPdf(object? sender, RoutedEventArgs args)
    {
        if (DataContext is not QuotationsViewModel model)
            return;
        await model.SaveCustomerPdfAsync(async document =>
        {
            var storage = TopLevel.GetTopLevel(this)?.StorageProvider;
            if (storage is null || !storage.CanSave)
                throw new BusinessRuleException("Saving files is unavailable in this window.");
            // Finish rendering before opening a destination file, so rendering errors cannot leave an empty PDF.
            var bytes = CustomerQuotationPdf.Render(document);
            var stem = $"{document.RecordName} - {document.Number}{(document.Revision > 0 ? $" - R{document.Revision}" : "")}";
            var invalidCharacters = Path.GetInvalidFileNameChars();
            var fileName = new string(stem.Select(c => c < 32 || invalidCharacters.Contains(c) ? '_' : c).ToArray()).Trim().TrimEnd('.');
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
            await stream.WriteAsync(bytes);
            await stream.FlushAsync();
            return true;
        });
    }
}
