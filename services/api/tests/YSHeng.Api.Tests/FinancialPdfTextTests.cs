using System.Text;
using YSHeng.Api.Domain;
using YSHeng.Api.Features;
using Xunit;

namespace YSHeng.Api.Tests;

public sealed class FinancialPdfTextTests
{
    private const string TextPage = "BT /F1 10 Tf 40 750 Td (Bank loan approval letter for a vehicle purchase subject to the following terms) Tj ET";
    private const string Footer = "BT /F1 10 Tf 40 20 Td (Page 2) Tj ET";
    private const string Image = "q 480 0 0 600 20 40 cm BI /W 1 /H 1 /CS /RGB /BPC 8 ID abc EI Q";
    private const string Vector = "q 1 w 20 40 m 480 620 l S Q";
    [Fact]
    public void Reads_visible_form_values_attached_to_a_page_without_a_widget_page_pointer()
    {
        var objects = new[]
        {
            "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [6 0 R 7 0 R 8 0 R] >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 600 800] /Resources << /Font << /F1 4 0 R >> >> /Contents 5 0 R /Annots [6 0 R 7 0 R 8 0 R] >>",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
            Stream(TextPage),
            "<< /Type /Annot /Subtype /Widget /FT /Tx /T (Amount) /F 4 /Rect [150 600 210 615] /V (RM 22400) >>",
            "<< /Type /Annot /Subtype /Widget /FT /Tx /T (Hidden) /F 2 /Rect [150 620 210 635] /V (secretHidden) >>",
            "<< /Type /Annot /Subtype /Widget /FT /Tx /T (Password) /Ff 8192 /Rect [150 640 210 655] /V (secretPassword) >>"
        };
        var result = FinancialPdfText.Read(new DocumentBlob
        {
            Category = FileCategory.LoanDocument, MimeType = "application/pdf", Content = BuildPdf(objects)
        });
        Assert.NotNull(result);
        Assert.Contains(result.LayoutLines!, line => line.Text == "RM 22400" && line.Page == 1 && line.Left == 0.25);
        Assert.DoesNotContain("secret", result.RawText);
    }
    [Theory]
    [InlineData(Image)]
    [InlineData(Vector)]
    public void A_later_graphical_loan_page_needs_whole_document_ocr(string content)
    {
        var pdf = Pages(FileCategory.LoanDocument, TextPage, Footer + " " + content);
        Assert.Null(FinancialPdfText.Read(pdf));
    }

    [Theory]
    [InlineData(Image)]
    [InlineData(Vector)]
    public void A_hybrid_policy_keeps_native_pages_and_flags_the_unread_schedule(string content)
    {
        var pdf = Pages(FileCategory.Policy, TextPage, Footer + " " + content, TextPage);
        var result = FinancialPdfText.Read(pdf);
        Assert.NotNull(result);
        Assert.Contains(result.LayoutLines!, line => line.Page == 1);
        Assert.Contains(result.LayoutLines!, line => line.Page == 3);
        Assert.DoesNotContain(result.LayoutLines!, line => line.Page == 2);
        Assert.Contains(result.Warnings, warning => warning.Contains("PDF pages 2", StringComparison.Ordinal));
    }

    [Fact]
    public void Blank_trailing_page_does_not_invalidate_native_text()
    {
        var result = FinancialPdfText.Read(Pages(FileCategory.LoanDocument, TextPage, "q Q"));
        Assert.NotNull(result);
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public void Warns_when_a_policy_exceeds_the_native_page_limit()
    {
        var pages = new[] { TextPage }.Concat(Enumerable.Repeat("q Q", 119)).Append(TextPage).ToArray();
        var result = FinancialPdfText.Read(Pages(FileCategory.Policy, pages));
        Assert.NotNull(result);
        Assert.Contains(result.Warnings, warning => warning.Contains("stopped after 120 pages", StringComparison.Ordinal));
        Assert.DoesNotContain(result.LayoutLines!, line => line.Page == 121);
        Assert.Null(FinancialPdfText.Read(Pages(FileCategory.LoanDocument, pages)));
    }

    private static string Stream(string content) => $"<< /Length {content.Length} >>\nstream\n{content}\nendstream";

    private static DocumentBlob Pages(FileCategory category, params string[] streams)
    {
        var objects = new List<string>
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            $"<< /Type /Pages /Kids [{string.Join(" ", streams.Select((_, index) => $"{4 + index * 2} 0 R"))}] /Count {streams.Length} >>",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>"
        };
        foreach (var content in streams)
        {
            objects.Add($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 600 800] /Resources << /Font << /F1 3 0 R >> >> /Contents {objects.Count + 2} 0 R >>");
            objects.Add(Stream(content));
        }
        return new DocumentBlob { Category = category, MimeType = "application/pdf", Content = BuildPdf(objects) };
    }

    private static byte[] BuildPdf(IReadOnlyList<string> objects)
    {
        var pdf = new StringBuilder("%PDF-1.7\n");
        var offsets = new List<int>();
        foreach (var item in objects)
        {
            offsets.Add(pdf.Length);
            pdf.Append($"{offsets.Count} 0 obj\n{item}\nendobj\n");
        }
        var xref = pdf.Length;
        pdf.Append($"xref\n0 {objects.Count + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets) pdf.Append($"{offset:D10} 00000 n \n");
        pdf.Append($"trailer << /Size {objects.Count + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return Encoding.ASCII.GetBytes(pdf.ToString());
    }

}
