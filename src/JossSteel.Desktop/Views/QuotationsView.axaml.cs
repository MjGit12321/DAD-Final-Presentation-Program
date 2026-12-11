using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using JossSteel.Application;
using JossSteel.Desktop.Export;
using JossSteel.Desktop.ViewModels;
using JossSteel.Desktop.Validation;
using JossSteel.Domain;
using Avalonia;
using Avalonia.Input;
using Avalonia.Threading;
using System.ComponentModel;
using Avalonia.VisualTree;

namespace JossSteel.Desktop.Views;

public partial class QuotationsView : UserControl
{
    private QuotationsViewModel? navigationModel;
    private Vector savedListOffset;
    private ScrollViewer? RecordListScroller => SavedRecordsList.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault();

    public QuotationsView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (navigationModel is not null)
            {
                navigationModel.PropertyChanged -= OnRecordNavigationChanged;
                navigationModel.DiscountDraftReset -= OnDiscountDraftReset;
            }
            navigationModel = DataContext as QuotationsViewModel;
            if (navigationModel is not null)
            {
                navigationModel.PropertyChanged += OnRecordNavigationChanged;
                navigationModel.DiscountDraftReset += OnDiscountDraftReset;
            }
        };
    }

    private void OnDiscountDraftReset(object? sender, EventArgs args)
    {
        // Text bindings and their queued TextChanged events must finish before clearing touched state.
        Dispatcher.UIThread.Post(() =>
        {
            if (!ReferenceEquals(sender, navigationModel)) return;
            InputValidation.Reset(ValidatedField17);
            InputValidation.Reset(ValidatedField18);
        }, DispatcherPriority.Loaded);
    }

    private void OnRecordNavigationChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName != nameof(QuotationsViewModel.IsRecordDetailsOpen)) return;
        if (navigationModel?.IsRecordDetailsOpen == true)
        {
            savedListOffset = RecordListScroller?.Offset ?? default;
            Dispatcher.UIThread.Post(() => RecordDetailsScroll.Offset = default, DispatcherPriority.Loaded);
        }
        else
            Dispatcher.UIThread.Post(() =>
            {
                SavedRecordsList.Focus();
                if (RecordListScroller is { } scroller) scroller.Offset = savedListOffset;
            }, DispatcherPriority.Loaded);
    }

    private void OpenRecordDetails(object? sender, TappedEventArgs args)
    {
        var item = args.Source as ListBoxItem ?? (args.Source as Visual)?.GetVisualAncestors().OfType<ListBoxItem>().FirstOrDefault();
        if (DataContext is QuotationsViewModel model && item?.DataContext is SavedQuotationRecord record)
            model.ShowRecordDetailsCommand.Execute(record);
    }

    private void OpenRecordDetailsKey(object? sender, KeyEventArgs args)
    {
        if ((args.Key is Key.Enter or Key.Space) && DataContext is QuotationsViewModel model &&
            sender is ListBox { SelectedItem: SavedQuotationRecord record })
        {
            args.Handled = true;
            model.ShowRecordDetailsCommand.Execute(record);
        }
    }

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
