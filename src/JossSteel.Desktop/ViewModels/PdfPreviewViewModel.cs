using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using JossSteel.Desktop.Export;

namespace JossSteel.Desktop.ViewModels;

public sealed record PdfPreviewPage(Bitmap Image, string Label);
public sealed record PdfPreviewZoom(double Scale, string Label);

public sealed partial class PdfPreviewViewModel : ObservableObject, IDisposable
{
    private double fitScale = 0.65;
    public string DocumentName { get; }
    public IReadOnlyList<PdfPreviewPage> Pages { get; }
    public string PageCount => $"{Pages.Count} {(Pages.Count == 1 ? "page" : "pages")}";
    public IReadOnlyList<PdfPreviewZoom> ZoomOptions { get; } =
        [new(0, "Fit page"), new(0.75, "75%"), new(1, "100%"), new(1.25, "125%"), new(1.5, "150%")];
    public double PageWidth => CustomerQuotationPdf.PageWidth * (SelectedZoom is { Scale: > 0 } zoom ? zoom.Scale : fitScale);
    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);

    [ObservableProperty, NotifyPropertyChangedFor(nameof(PageWidth))] private PdfPreviewZoom? selectedZoom;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasError))] private string errorMessage = "";

    public PdfPreviewViewModel(string name, IReadOnlyList<byte[]> pageImages)
    {
        DocumentName = name;
        SelectedZoom = ZoomOptions[0];
        var pages = new List<PdfPreviewPage>();
        try
        {
            for (var i = 0; i < pageImages.Count; i++)
            {
                using var stream = new MemoryStream(pageImages[i], writable: false);
                pages.Add(new PdfPreviewPage(new Bitmap(stream), $"Page {i + 1} of {pageImages.Count}"));
            }
            Pages = pages;
        }
        catch
        {
            foreach (var page in pages)
                page.Image.Dispose();
            throw;
        }
    }

    public void UpdateViewport(double width, double height)
    {
        if (width <= 0 || height <= 0)
            return;
        // Allow for the surrounding page margins, label, border and spacing in the viewer.
        var scale = Math.Clamp(Math.Min(Math.Max(1, width - 56) / CustomerQuotationPdf.PageWidth,
            Math.Max(1, height - 90) / CustomerQuotationPdf.PageHeight), 0.1, 1.5);
        if (Math.Abs(scale - fitScale) < 0.001)
            return;
        fitScale = scale;
        if (SelectedZoom is not { Scale: > 0 })
            OnPropertyChanged(nameof(PageWidth));
    }

    public void Dispose()
    {
        foreach (var page in Pages)
            page.Image.Dispose();
    }
}
