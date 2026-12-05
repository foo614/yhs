using System.Text;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Annotations;
using UglyToad.PdfPig.Tokens;
using YSHeng.Api.Domain;

namespace YSHeng.Api.Features;

public static class FinancialPdfText
{
    private const int NativePageLimit = 120;

    // Bank letters and policy schedules contain separate label/value columns. Preserve
    // both physical rows and the location of each cell for the document-specific reader.
    public static GoogleDocumentAiRecognition? Read(DocumentBlob document, CancellationToken ct = default)
    {
        if (document.Category is not (FileCategory.LoanDocument or FileCategory.Policy) ||
            document.MimeType != "application/pdf" || document.Content.Length == 0) return null;
        try
        {
            using var pdf = PdfDocument.Open(document.Content);
            var pageLimit = Math.Min(pdf.NumberOfPages, NativePageLimit);
            var isPolicy = document.Category == FileCategory.Policy;
            if (!isPolicy && pdf.NumberOfPages > pageLimit) return null;
            var text = new StringBuilder();
            var lines = new List<GoogleDocumentAiLayoutLine>();
            var omittedPages = new List<int>();
            var warnings = new List<string>();
            for (var number = 1; number <= pageLimit; number++)
            {
                ct.ThrowIfCancellationRequested();
                var page = pdf.GetPage(number);
                if (page.Width <= 0 || page.Height <= 0 || page.Letters.Count > 40000) return null;
                var words = page.GetWords().Where(word => !string.IsNullOrWhiteSpace(word.Text))
                    .Select(word => new GoogleDocumentAiLayoutLine(word.Text, number,
                        word.BoundingBox.Left / page.Width, 1 - word.BoundingBox.Top / page.Height,
                        word.BoundingBox.Right / page.Width, 1 - word.BoundingBox.Bottom / page.Height))
                    .ToList();
                // Filled bank forms store their values in positioned widgets outside the page text.
                foreach (var widget in page.GetAnnotations().Where(item => item.Type == AnnotationType.Widget))
                {
                    var data = widget.AnnotationDictionary;
                    var bounds = widget.Rectangle;
                    if (!data.TryGet<NameToken>(NameToken.Create("FT"), out var type) || type.Data != "Tx" ||
                        ((int)widget.Flags & (1 | 2 | 32)) != 0 ||
                        (data.TryGet<NumericToken>(NameToken.Create("Ff"), out var flags) && (flags.Int & ((1 << 13) | (1 << 20))) != 0) ||
                        bounds.Width <= 0 || bounds.Height <= 0 || bounds.Right <= 0 || bounds.Top <= 0 ||
                        bounds.Left >= page.Width || bounds.Bottom >= page.Height ||
                        !data.TryGet(NameToken.Create("V"), out var value)) continue;
                    var content = value switch { StringToken str => str.Data, HexToken hex => hex.Data, _ => null };
                    if (string.IsNullOrWhiteSpace(content)) continue;
                    var cell = new GoogleDocumentAiLayoutLine(content.Trim(), number, bounds.Left / page.Width,
                        1 - bounds.Top / page.Height, bounds.Right / page.Width, 1 - bounds.Bottom / page.Height);
                    if (!words.Any(word => word.Text == cell.Text && word.Left < cell.Right && word.Right > cell.Left &&
                        word.Top < cell.Bottom && word.Bottom > cell.Top)) words.Add(cell);
                }
                words.Sort((a, b) => a.Bottom.CompareTo(b.Bottom));
                // An image or outlined text on a later page may be the schedule.
                // A page number alone is not a reliable native text layer.
                if (number == 1 && words.Count < 12) return null;
                if (words.Count < 12 && (page.NumberOfImages > 0 || page.Paths.Any(path => path.IsFilled || path.IsStroked)))
                {
                    if (!isPolicy) return null;
                    omittedPages.Add(number);
                    continue;
                }
                for (int i = 0; i < words.Count;)
                {
                    var first = words[i];
                    var end = i + 1;
                    var tolerance = Math.Clamp((first.Bottom - first.Top) * 0.45, 0.0015, 0.005);
                    while (end < words.Count && words[end].Bottom - first.Bottom <= tolerance) end++;
                    var row = words.GetRange(i, end - i).OrderBy(word => word.Left).ToList();
                    text.AppendLine(string.Join(" ", row.Select(word => word.Text)));
                    for (int pos = 0; pos < row.Count;)
                    {
                        int next = pos + 1;
                        while (next < row.Count && row[next].Left - row[next - 1].Right <= 0.014) next++;
                        var cell = row.GetRange(pos, next - pos);
                        lines.Add(new GoogleDocumentAiLayoutLine(string.Join(" ", cell.Select(word => word.Text)), number,
                            cell.Min(word => word.Left), cell.Min(word => word.Top), cell.Max(word => word.Right), cell.Max(word => word.Bottom)));
                        pos = next;
                    }
                    i = end;
                }
                if (text.Length > 1500000) return null;
            }
            if (omittedPages.Count > 0)
                warnings.Add($"Native policy text is incomplete. Check the original PDF pages {string.Join(", ", omittedPages)} before applying these fields.");
            if (pdf.NumberOfPages > pageLimit)
                warnings.Add($"Native policy reading stopped after {pageLimit} pages. Check the remaining pages in the original PDF before applying these fields.");
            return text.Length < 80 ? null : new GoogleDocumentAiRecognition(text.ToString(), 1m, [], warnings, lines);
        }
        catch (Exception ex) when (ex is not (OperationCanceledException or OutOfMemoryException))
        {
            // Unsupported or damaged text layers still go through the configured OCR provider.
            return null;
        }
    }
}
