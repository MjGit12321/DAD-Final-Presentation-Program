using System.Globalization;
using SkiaSharp;

namespace JossSteel.Desktop.Export;

// Only customer-facing fields belong here. Internal prices and markup never enter the renderer.
public sealed record CustomerQuotationMaterial(string Description, string Quantity, long? PriceCents = null);
public sealed record CustomerQuotationDocument(string Number, string Date, int Revision, string Customer,
    string PhoneNumber, string Email, string Project, string Dimensions,
    IReadOnlyList<CustomerQuotationMaterial> Materials, long TotalCents, string ValidUntil, string RecordName, string Address = "", string Company = "");
public sealed record RenderedQuotationPdf(byte[] PdfBytes, IReadOnlyList<byte[]> PreviewPages);

public static class CustomerQuotationPdf
{
    public const float PageWidth = 595.28f;
    public const float PageHeight = 841.89f;
    public static byte[] Render(CustomerQuotationDocument quotation) => Create(quotation, false).PdfBytes;
    public static RenderedQuotationPdf RenderWithPreview(CustomerQuotationDocument quotation) => Create(quotation, true);

    private static RenderedQuotationPdf Create(CustomerQuotationDocument quotation, bool includePreview)
    {
        using var logoStream = typeof(CustomerQuotationPdf).Assembly.GetManifestResourceStream("JossSteel.Assets.joss-logo.jpg")
            ?? throw new IOException("The company logo is unavailable.");
        using var logo = SKImage.FromEncodedData(logoStream)
            ?? throw new IOException("The company logo could not be read.");
        using var output = new MemoryStream();
        using var document = SKDocument.CreatePdf(output, new SKDocumentPdfMetadata
        {
            Title = quotation.RecordName, Author = "Joss Steel Fabrication Services"
        }) ?? throw new IOException("Could not create the quotation PDF.");
        using var regularFace = SKTypeface.FromFamilyName("Arial", SKFontStyle.Normal);
        using var boldFace = SKTypeface.FromFamilyName("Arial", SKFontStyle.Bold);
        using var body = new SKFont(regularFace, 9.5f);
        using var bold = new SKFont(boldFace, 9.5f);
        using var title = new SKFont(boldFace, 16);
        using var company = new SKFont(boldFace, 22);
        using var small = new SKFont(regularFace, 8.5f);
        using var ink = new SKPaint { Color = new SKColor(30, 41, 59), IsAntialias = true };
        using var muted = new SKPaint { Color = new SKColor(83, 98, 117), IsAntialias = true };
        using var white = new SKPaint { Color = SKColors.White, IsAntialias = true };
        using var navy = new SKPaint { Color = new SKColor(26, 54, 93), IsAntialias = true };
        using var tableFill = new SKPaint { Color = new SKColor(216, 228, 188), IsAntialias = true };
        using var totalFill = new SKPaint { Color = new SKColor(253, 238, 216), IsAntialias = true };
        using var termsFill = new SKPaint { Color = new SKColor(255, 247, 216), IsAntialias = true };
        using var rule = new SKPaint { Color = new SKColor(174, 185, 199), Style = SKPaintStyle.Stroke, StrokeWidth = 0.6f, IsAntialias = true };
        using var recorder = new SKPictureRecorder();
        SKPicture? contentPicture = null;
        SKPicture? pagePicture = null;
        const float margin = 42, right = PageWidth - margin;
        // This conservative text-derived recording bound avoids clipping before fitting the complete form.
        var textLength = (long)quotation.Customer.Length + quotation.PhoneNumber.Length + quotation.Email.Length +
            quotation.Project.Length + quotation.Address.Length + quotation.Company.Length + quotation.Dimensions.Length;
        var contentBound = PageHeight + 24f * (textLength + 2048);
        float[] columns = [margin, margin + 50, margin + 140, right - 166, right - 83, right];
        SKCanvas canvas = null!;
        float y = 0;

        void Draw(string text, float x, float baseline, SKFont font, SKPaint paint) =>
            canvas.DrawText(text, x, baseline, SKTextAlign.Left, font, paint);
        void Center(string text, float left, float width, float baseline, SKFont font, SKPaint paint) =>
            Draw(text, left + (width - font.MeasureText(text)) / 2, baseline, font, paint);
        void Box(float left, float top, float width, float height, SKPaint? background = null)
        {
            if (background is not null) canvas.DrawRect(left, top, width, height, background);
            canvas.DrawRect(left, top, width, height, rule);
        }
        void BeginLayout()
        {
            canvas = recorder.BeginRecording(SKRect.Create(PageWidth, contentBound));
            Box(margin, margin, right - margin, 66, navy);
            // Crop the supplied image's white margins so the complete artwork fills the logo area.
            var logoCrop = new SKRect(logo.Width * 0.065f, logo.Height * 0.055f,
                logo.Width * 0.97f, logo.Height * 0.915f);
            canvas.DrawRect(margin + 10, margin + 9, 65, 48, white);
            var logoScale = Math.Min(65f / logoCrop.Width, 48f / logoCrop.Height);
            var logoWidth = logoCrop.Width * logoScale;
            var logoHeight = logoCrop.Height * logoScale;
            var logoBounds = SKRect.Create(margin + 10 + (65 - logoWidth) / 2,
                margin + 9 + (48 - logoHeight) / 2, logoWidth, logoHeight);
            canvas.DrawImage(logo, logoCrop, logoBounds, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.None));
            Center("JOSS STEEL", margin + 85, right - margin - 95, margin + 29, company, white);
            Center("FABRICATION SERVICES", margin + 85, right - margin - 95, margin + 51, title, white);
            Box(margin, margin + 66, right - margin, 25);
            Center("Roll up Door  |  Steel Doors  |  Steel windows", margin, right - margin, margin + 83, small, muted);
            Box(margin, margin + 91, right - margin, 29);
            Center("SALES QUOTATION", margin, right - margin, margin + 109, title, ink);
            y = margin + 120;
        }
        void InfoRow(string leftLabel, string leftValue, string rightLabel, string rightValue)
        {
            var leftLines = Wrap(leftValue, body, 192).ToArray();
            var rightLines = Wrap(rightValue, body, right - margin - 364).ToArray();
            var height = Math.Max(1, Math.Max(leftLines.Length, rightLines.Length)) * 14 + 10;
            Box(margin, y, right - margin, height);
            Draw(leftLabel, margin + 5, y + 17, small, muted);
            Draw(rightLabel, margin + 280, y + 17, small, muted);
            for (var i = 0; i < leftLines.Length; i++) Draw(leftLines[i], margin + 70, y + 17 + i * 14, body, ink);
            for (var i = 0; i < rightLines.Length; i++) Draw(rightLines[i], margin + 356, y + 17 + i * 14, body, ink);
            y += height;
        }
        void TableHeader()
        {
            const string projectHeading = "Manual roll up door";
            var headingLines = Wrap(projectHeading, bold, right - margin - 20).ToArray();
            var headingHeight = Math.Max(26, headingLines.Length * 14 + 12);
            Box(margin, y, right - margin, headingHeight);
            for (var i = 0; i < headingLines.Length; i++)
                Center(headingLines[i], margin, right - margin, y + 18 + i * 14, bold, ink);
            y += headingHeight;
            string[][] headings = [["QTY"], ["UNIT"], ["ITEM'S DESCRIPTION"], ["UNIT PRICE", "(PHP)"], ["AMOUNT", "(PHP)"]];
            for (var col = 0; col < 5; col++)
            {
                Box(columns[col], y, columns[col + 1] - columns[col], 34, tableFill);
                for (var i = 0; i < headings[col].Length; i++)
                    Center(headings[col][i], columns[col], columns[col + 1] - columns[col], y + 14 + i * 12, small, ink);
            }
            y += 34;
        }
        try
        {
            BeginLayout();
            InfoRow("NAME", quotation.Customer, "DATE", quotation.Date);
            var contact = string.Join(" / ", new[] { quotation.PhoneNumber, quotation.Email }
                .Where(value => !string.IsNullOrWhiteSpace(value)).Select(value => value.Trim()));
            InfoRow("CONTACT", contact, "PROJECT", quotation.Project);
            InfoRow("ADDRESS", quotation.Address, "VALID UNTIL", quotation.ValidUntil);
            InfoRow("COMPANY", quotation.Company, "CONTROL NO.", quotation.Number);
            y += 14;

            // Keep the company table, describing only the panels and their measurements.
            var descriptionWidth = columns[3] - columns[2] - 20;
            IReadOnlyList<CustomerQuotationMaterial> panelRows = quotation.Materials.Count > 0
                ? quotation.Materials : [new(quotation.Dimensions, "1")];
            var amount = (quotation.TotalCents / 100m).ToString("N2", CultureInfo.CurrentCulture);
            var amountLines = Wrap(amount, bold, 63).ToArray();
            var totalHeight = Math.Max(32, amountLines.Length * 15 + 18);
            if (panelRows.Count > 1 && (panelRows.Any(row => !row.PriceCents.HasValue) ||
                panelRows.Sum(row => row.PriceCents!.Value) != quotation.TotalCents))
                throw new InvalidOperationException("The panel prices must match the saved quotation total.");
            var panelBlocks = new List<(string[] Description, string[] Prices, float Height)>();
            for (var panelIndex = 0; panelIndex < panelRows.Count; panelIndex++)
            {
                var panelRow = panelRows[panelIndex];
                var description = panelRow.Description.Split('\n')
                    .SelectMany(paragraph => Wrap(paragraph, body, descriptionWidth)).ToArray();
                var priceCents = panelRow.PriceCents ?? quotation.TotalCents;
                var priceLines = Wrap((priceCents / 100m).ToString("N2", CultureInfo.CurrentCulture), bold, 63).ToArray();
                panelBlocks.Add((description, priceLines, Math.Max(description.Length * 14, priceLines.Length * 15) + 12));
            }
            TableHeader();
            var itemHeight = Math.Max(70, Math.Max(panelBlocks.Sum(block => block.Height) + 12, amountLines.Length * 15 + 24));
            for (var col = 0; col < 5; col++) Box(columns[col], y, columns[col + 1] - columns[col], itemHeight);
            var centerY = y + itemHeight / 2 + 4;
            Center("1", columns[0], columns[1] - columns[0], centerY, body, ink);
            Center("SET", columns[1], columns[2] - columns[1], centerY, body, ink);
            var panelTop = y + (itemHeight - (panelBlocks.Sum(block => block.Height) - 12)) / 2;
            foreach (var block in panelBlocks)
            {
                var panelCenterY = panelTop + (block.Height - 12) / 2 + 4;
                for (var i = 0; i < block.Description.Length; i++)
                    Draw(block.Description[i], columns[2] + 10, panelCenterY - (block.Description.Length - 1) * 7 + i * 14, body, ink);
                for (var i = 0; i < block.Prices.Length; i++)
                    Center(block.Prices[i], columns[3], columns[4] - columns[3], panelCenterY - (block.Prices.Length - 1) * 7.5f + i * 15, bold, ink);
                panelTop += block.Height;
            }
            for (var i = 0; i < amountLines.Length; i++)
                Center(amountLines[i], columns[4], columns[5] - columns[4], centerY - (amountLines.Length - 1) * 7.5f + i * 15, bold, ink);
            y += itemHeight;
            Box(columns[3], y, right - columns[3], totalHeight, totalFill);
            canvas.DrawLine(columns[4], y, columns[4], y + totalHeight, rule);
            Center("Total Amount", columns[3], columns[4] - columns[3], y + 21, bold, ink);
            for (var i = 0; i < amountLines.Length; i++) Center(amountLines[i], columns[4], columns[5] - columns[4], y + 21 + i * 15, bold, ink);
            y += totalHeight + 22;

            // Measure the terms and keep the complete block with the signature lines.
            var paymentLabelWidth = columns[1] - margin;
            var termsLeft = columns[1];
            var termsWidth = columns[2] - columns[1];
            var guaranteeLeft = columns[2];
            var guaranteeWidth = right - guaranteeLeft;
            var payments = new[] { "50% Downpayment", "50% Full payment upon delivery" };
            var notes = new[] { "Price is subject to change w/o prior notice",
                "This form is not a contract, please submit it to our office for confirmation, approval and contract" };
            var paymentLines = payments.Select(text => Wrap(text, body, termsWidth - 16).ToArray()).ToArray();
            var noteLines = notes.Select(text => Wrap(text, body, guaranteeWidth - 24).ToArray()).ToArray();
            var termHeading = Wrap("Terms and Condition", bold, termsWidth - 16).ToArray();
            var termsHeaderHeight = Math.Max(30, termHeading.Length * 12 + 14);
            var termsHeight = Math.Max(paymentLines.Sum(lines => lines.Length * 15 + 9), noteLines.Sum(lines => lines.Length * 15 + 9)) + 20;
            Box(margin, y, paymentLabelWidth, termsHeaderHeight);
            Box(termsLeft, y, termsWidth, termsHeaderHeight, termsFill);
            Box(guaranteeLeft, y, guaranteeWidth, termsHeaderHeight, termsFill);
            for (var i = 0; i < termHeading.Length; i++)
                Center(termHeading[i], termsLeft, termsWidth, y + 16 + i * 12, bold, ink);
            Draw("Guarantee", guaranteeLeft + 12, y + 20, bold, ink);
            y += termsHeaderHeight;
            Box(margin, y, paymentLabelWidth, termsHeight);
            Box(termsLeft, y, termsWidth, termsHeight);
            Box(guaranteeLeft, y, guaranteeWidth, termsHeight);
            Center("Payments", margin, paymentLabelWidth, y + termsHeight / 2 + 3, small, ink);
            var paymentY = y + 21;
            foreach (var paragraph in paymentLines)
            {
                foreach (var line in paragraph) { Draw(line, termsLeft + 8, paymentY, body, ink); paymentY += 15; }
                paymentY += 9;
            }
            var noteY = y + 21;
            foreach (var paragraph in noteLines)
            {
                foreach (var line in paragraph) { Draw(line, guaranteeLeft + 12, noteY, body, ink); noteY += 15; }
                noteY += 9;
            }
            y += termsHeight + 44;
            Draw("Prepared by:", margin, y, body, ink);
            canvas.DrawLine(margin + 64, y + 4, margin + 228, y + 4, rule);
            Draw("Checked by:", margin + 274, y, body, ink);
            canvas.DrawLine(margin + 337, y + 4, right, y + 4, rule);
            contentPicture = recorder.EndRecording() ?? throw new IOException("Could not prepare the quotation layout.");

            // Fit the complete company form on one A4 page, retaining every row, term and signature.
            // Replay this same fitted page for the PDF and modal, rather than paginating either output.
            var contentHeight = y + 8 - margin;
            var availableHeight = PageHeight - margin - 52;
            var scale = Math.Min(1f, availableHeight / contentHeight);
            using var pageRecorder = new SKPictureRecorder();
            canvas = pageRecorder.BeginRecording(SKRect.Create(PageWidth, PageHeight));
            canvas.Save();
            canvas.Translate((PageWidth - PageWidth * scale) / 2, margin * (1 - scale));
            canvas.Scale(scale);
            canvas.DrawPicture(contentPicture);
            canvas.Restore();
            canvas.DrawLine(margin, PageHeight - 35, right, PageHeight - 35, rule);
            Draw($"{quotation.Number}{(quotation.Revision > 0 ? $" - Revision {quotation.Revision}" : "")}", margin, PageHeight - 21, small, muted);
            Draw("Page 1 of 1", right - 48, PageHeight - 21, small, muted);
            pagePicture = pageRecorder.EndRecording() ?? throw new IOException("Could not prepare the quotation page.");
            var pdfCanvas = document.BeginPage(PageWidth, PageHeight);
            pdfCanvas.DrawPicture(pagePicture);
            document.EndPage();

            var previews = new List<byte[]>();
            if (includePreview)
            {
                using var surface = SKSurface.Create(new SKImageInfo((int)Math.Ceiling(PageWidth * 2), (int)Math.Ceiling(PageHeight * 2)))
                    ?? throw new IOException("Could not prepare the PDF preview.");
                surface.Canvas.Clear(SKColors.White);
                surface.Canvas.Scale(2);
                surface.Canvas.DrawPicture(pagePicture);
                using var image = surface.Snapshot();
                using var png = image.Encode(SKEncodedImageFormat.Png, 100) ?? throw new IOException("Could not prepare the PDF preview.");
                previews.Add(png.ToArray());
            }
            document.Close();
            return new RenderedQuotationPdf(output.ToArray(), previews);
        }
        finally
        {
            pagePicture?.Dispose();
            contentPicture?.Dispose();
        }
    }

    private static IEnumerable<string> Wrap(string text, SKFont font, float width)
    {
        var line = "";
        foreach (var word in text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate = line.Length == 0 ? word : $"{line} {word}";
            if (font.MeasureText(candidate) <= width) { line = candidate; continue; }
            if (line.Length > 0) yield return line;
            line = "";
            var elements = StringInfo.GetTextElementEnumerator(word);
            while (elements.MoveNext())
            {
                var element = elements.GetTextElement();
                if (line.Length > 0 && font.MeasureText(line + element) > width) { yield return line; line = ""; }
                line += element;
            }
        }
        if (line.Length > 0) yield return line;
    }
}
