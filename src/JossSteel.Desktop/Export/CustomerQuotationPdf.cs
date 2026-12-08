using System.Globalization;
using SkiaSharp;

namespace JossSteel.Desktop.Export;

// Only customer-facing fields belong here. Never pass an Estimate, CostRow, or markup to the renderer.
public sealed record CustomerQuotationMaterial(string Description, string Quantity);
public sealed record CustomerQuotationDocument(string Number, string Date, int Revision, string Customer,
    string PhoneNumber, string Email, string Project, string Dimensions,
    IReadOnlyList<CustomerQuotationMaterial> Materials, long TotalCents, string ValidUntil, string RecordName);

public static class CustomerQuotationPdf
{
    public static byte[] Render(CustomerQuotationDocument quotation)
    {
        using var output = new MemoryStream();
        using var document = SKDocument.CreatePdf(output, new SKDocumentPdfMetadata
        {
            Title = $"Quotation {quotation.Number}",
            Author = "Joss Steel Fabrication Services"
        }) ?? throw new IOException("Could not create the quotation PDF.");
        using var regularFace = SKTypeface.FromFamilyName("Arial", SKFontStyle.Normal);
        using var boldFace = SKTypeface.FromFamilyName("Arial", SKFontStyle.Bold);
        using var body = new SKFont(regularFace, 9);
        using var bold = new SKFont(boldFace, 9);
        using var title = new SKFont(boldFace, 16);
        using var company = new SKFont(boldFace, 22);
        using var small = new SKFont(regularFace, 8);
        using var ink = new SKPaint { Color = SKColors.Black, IsAntialias = true };
        using var white = new SKPaint { Color = SKColors.White, IsAntialias = true };
        using var navy = new SKPaint { Color = new SKColor(26, 54, 93), IsAntialias = true };
        using var tableFill = new SKPaint { Color = new SKColor(216, 228, 188), IsAntialias = true };
        using var totalFill = new SKPaint { Color = new SKColor(253, 233, 217), IsAntialias = true };
        using var termsFill = new SKPaint { Color = new SKColor(255, 255, 0), IsAntialias = true };
        using var rule = new SKPaint { Color = SKColors.Black, Style = SKPaintStyle.Stroke, StrokeWidth = 0.7f, IsAntialias = true };

        const float pageWidth = 595.28f, pageHeight = 841.89f, margin = 50, right = pageWidth - margin;
        const float bottom = pageHeight - 65;
        // The company template has five columns. The one project is sold as one complete set.
        float[] columns = [margin, margin + 38, margin + 86, right - 183, right - 97, right];
        SKCanvas canvas = null!;
        float y = 0;
        var page = 0;

        void Draw(string text, float x, float baseline, SKFont font, SKPaint paint) =>
            canvas.DrawText(text, x, baseline, SKTextAlign.Left, font, paint);

        void Center(string text, float left, float width, float baseline, SKFont font, SKPaint paint) =>
            Draw(text, left + (width - font.MeasureText(text)) / 2, baseline, font, paint);

        void Box(float left, float top, float width, float height, SKPaint? background = null)
        {
            if (background is not null)
                canvas.DrawRect(left, top, width, height, background);
            canvas.DrawRect(left, top, width, height, rule);
        }

        void NewPage()
        {
            if (page > 0)
                document.EndPage();
            canvas = document.BeginPage(pageWidth, pageHeight);
            page++;
            Box(margin, margin, right - margin, 66, navy);
            // Reserved for the company logo when its image is supplied.
            canvas.DrawRect(margin + 9, margin + 9, 68, 48, white);
            Center("JOSS STEEL", margin + 86, right - margin - 94, margin + 29, company, white);
            Center("FABRICATION SERVICES", margin + 86, right - margin - 94, margin + 51, title, white);
            Box(margin, margin + 66, right - margin, 20);
            Center("Roll up Door  |  Steel Doors  |  Steel windows", margin, right - margin, margin + 80, bold, ink);
            Box(margin, margin + 86, right - margin, 25);
            Center("SALES QUOTATION", margin, right - margin, margin + 104, title, ink);
            Draw($"{quotation.Number}{(quotation.Revision > 0 ? $" - Revision {quotation.Revision}" : "")}  |  Page {page}",
                margin, pageHeight - 32, small, ink);
            y = margin + 111;
        }

        void EnsureSpace(float height)
        {
            if (y + height > bottom)
                NewPage();
        }

        void DetailsRow(string leftLabel, string leftValue, string rightLabel, string rightValue)
        {
            var leftLines = Wrap(leftValue, body, 174).ToArray();
            var rightLines = Wrap(rightValue, body, 126).ToArray();
            var height = Math.Max(1, Math.Max(leftLines.Length, rightLines.Length)) * 13 + 7;
            EnsureSpace(height);
            Box(margin, y, right - margin, height);
            Draw(leftLabel, margin + 6, y + 15, bold, ink);
            Draw(rightLabel, margin + 286, y + 15, bold, ink);
            for (var i = 0; i < leftLines.Length; i++)
                Draw(leftLines[i], margin + 72, y + 15 + i * 13, body, ink);
            for (var i = 0; i < rightLines.Length; i++)
                Draw(rightLines[i], margin + 361, y + 15 + i * 13, body, ink);
            y += height;
        }

        void TableHeader()
        {
            string[] headings = ["QTY", "UNIT", "ITEM'S DESCRIPTION", "UNIT PRICE", "AMOUNT"];
            for (var i = 0; i < headings.Length; i++)
            {
                Box(columns[i], y, columns[i + 1] - columns[i], 27, tableFill);
                Center(headings[i], columns[i], columns[i + 1] - columns[i], y + 18, bold, ink);
            }
            y += 27;
        }

        NewPage();
        DetailsRow("NAME :", quotation.Customer, "DATE :", quotation.Date);
        DetailsRow("CONTACT :", quotation.PhoneNumber, "PROJECT :", quotation.Project);
        DetailsRow("ADDRESS :", "", "VALID UNTIL :", quotation.ValidUntil);
        DetailsRow("COMPANY :", "", "CONTROL NO.", quotation.Number);
        if (!string.IsNullOrWhiteSpace(quotation.Email))
            DetailsRow("EMAIL :", quotation.Email, "", "");
        y += 12;
        EnsureSpace(100);
        Box(margin, y, right - margin, 25);
        Center("MANUAL ROLL UP DOOR", margin, right - margin, y + 17, bold, ink);
        y += 25;
        TableHeader();

        var descriptionWidth = columns[3] - columns[2] - 14;
        var description = new List<string>();
        description.AddRange(Wrap(quotation.Project, bold, descriptionWidth));
        description.AddRange(Wrap(quotation.Dimensions, body, descriptionWidth));
        description.Add("");
        description.Add("MATERIALS / SPECIFICATIONS:");
        foreach (var material in quotation.Materials)
            description.AddRange(Wrap($"- {material.Description} ({material.Quantity})", body, descriptionWidth));

        var total = $"PHP {quotation.TotalCents / 100m:N2}";
        var priceFont = bold;
        // Keep normal prices on one line; wrap unusually large saved totals inside their cells.
        using var compactPrice = new SKFont(boldFace, 7);
        if (priceFont.MeasureText(total) > columns[4] - columns[3] - 10)
            priceFont = compactPrice;
        var priceLines = Wrap(total, priceFont, columns[4] - columns[3] - 10).ToArray();
        var offset = 0;
        var firstPart = true;
        while (offset < description.Count)
        {
            var availableLines = (int)((bottom - y - 18) / 13);
            if (availableLines < 3 || bottom - y < 110)
            {
                NewPage();
                TableHeader();
                availableLines = (int)((bottom - y - 18) / 13);
            }
            var count = Math.Min(availableLines, description.Count - offset);
            var height = Math.Max(110, count * 13 + 18);
            for (var col = 0; col < 5; col++)
                Box(columns[col], y, columns[col + 1] - columns[col], height);
            if (firstPart)
            {
                Center("1", columns[0], columns[1] - columns[0], y + 22, body, ink);
                Center("SET", columns[1], columns[2] - columns[1], y + 22, body, ink);
                for (var i = 0; i < priceLines.Length; i++)
                {
                    Center(priceLines[i], columns[3], columns[4] - columns[3], y + 22 + i * 12, priceFont, ink);
                    Center(priceLines[i], columns[4], columns[5] - columns[4], y + 22 + i * 12, priceFont, ink);
                }
            }
            for (var i = 0; i < count; i++)
                Draw(description[offset + i], columns[2] + 7, y + 19 + i * 13, body, ink);
            y += height;
            offset += count;
            firstPart = false;
            if (offset < description.Count)
            {
                NewPage();
                TableHeader();
            }
        }

        var totalHeight = Math.Max(28, priceLines.Length * 12 + 12);
        EnsureSpace(totalHeight);
        Box(columns[3], y, right - columns[3], totalHeight, totalFill);
        canvas.DrawLine(columns[4], y, columns[4], y + totalHeight, rule);
        Center("Total Amount", columns[3], columns[4] - columns[3], y + 18, bold, ink);
        for (var i = 0; i < priceLines.Length; i++)
            Center(priceLines[i], columns[4], columns[5] - columns[4], y + 18 + i * 12, priceFont, ink);
        y += totalHeight + 18;

        // Company-approved wording from the sample; no customer-specific names or dates are copied.
        EnsureSpace(158);
        const float paymentWidth = 65, termsWidth = 155;
        var guaranteeLeft = margin + paymentWidth + termsWidth;
        var guaranteeWidth = right - guaranteeLeft;
        Box(margin, y, paymentWidth, 100);
        Box(margin + paymentWidth, y, termsWidth, 22, termsFill);
        Box(guaranteeLeft, y, guaranteeWidth, 22, termsFill);
        Box(margin + paymentWidth, y + 22, termsWidth, 78);
        Box(guaranteeLeft, y + 22, guaranteeWidth, 78);
        Center("Payments", margin, paymentWidth, y + 55, body, ink);
        Center("Terms and Condition", margin + paymentWidth, termsWidth, y + 15, bold, ink);
        Center("Guarantee", guaranteeLeft, guaranteeWidth, y + 15, bold, ink);
        Draw("50% Downpayment", margin + paymentWidth + 7, y + 41, body, ink);
        var paymentY = y + 64;
        foreach (var line in Wrap("50% Full payment upon delivery", body, termsWidth - 14))
        {
            Draw(line, margin + paymentWidth + 7, paymentY, body, ink);
            paymentY += 13;
        }
        var guaranteeY = y + 39;
        foreach (var note in new[]
        {
            "- Price is subject to change w/o prior notice",
            "- This form is not a contract, please submit it to our office for confirmation, approval and contract"
        })
        {
            foreach (var line in Wrap(note, body, guaranteeWidth - 14))
            {
                Draw(line, guaranteeLeft + 7, guaranteeY, body, ink);
                guaranteeY += 12;
            }
            guaranteeY += 4;
        }
        y += 149;
        Draw("Prepared by:", margin, y, body, ink);
        canvas.DrawLine(margin + 58, y + 3, margin + 220, y + 3, rule);
        Draw("Checked by:", margin + 272, y, body, ink);
        canvas.DrawLine(margin + 330, y + 3, right, y + 3, rule);
        document.EndPage();
        document.Close();
        return output.ToArray();
    }

    private static IEnumerable<string> Wrap(string text, SKFont font, float width)
    {
        var line = "";
        foreach (var word in text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate = line.Length == 0 ? word : $"{line} {word}";
            if (font.MeasureText(candidate) <= width)
            {
                line = candidate;
                continue;
            }
            if (line.Length > 0)
                yield return line;
            line = "";
            // Keep long names and email addresses inside the page without splitting Unicode text elements.
            var elements = StringInfo.GetTextElementEnumerator(word);
            while (elements.MoveNext())
            {
                var element = elements.GetTextElement();
                if (line.Length > 0 && font.MeasureText(line + element) > width)
                {
                    yield return line;
                    line = "";
                }
                line += element;
            }
        }
        if (line.Length > 0)
            yield return line;
    }
}
