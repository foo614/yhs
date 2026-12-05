using System.Text;
using YSHeng.Api.Domain;
using YSHeng.Api.Features;
using Xunit;

namespace YSHeng.Api.Tests;

public sealed class FinancialPdfTextTests
{
    [Fact]
    public void Reads_visible_form_values_attached_to_a_page_without_a_widget_page_pointer()
    {
        const string labels = "BT /F1 10 Tf 40 750 Td (Bank loan approval letter for a vehicle purchase subject to the following terms) Tj ET";
        var objects = new[]
        {
            "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [6 0 R 7 0 R 8 0 R] >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 600 800] /Resources << /Font << /F1 4 0 R >> >> /Contents 5 0 R /Annots [6 0 R 7 0 R 8 0 R] >>",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
            $"<< /Length {labels.Length} >>\nstream\n{labels}\nendstream",
            "<< /Type /Annot /Subtype /Widget /FT /Tx /T (Amount) /F 4 /Rect [150 600 210 615] /V (RM 22400) >>",
            "<< /Type /Annot /Subtype /Widget /FT /Tx /T (Hidden) /F 2 /Rect [150 620 210 635] /V (secretHidden) >>",
            "<< /Type /Annot /Subtype /Widget /FT /Tx /T (Password) /Ff 8192 /Rect [150 640 210 655] /V (secretPassword) >>"
        };
        var pdf = new StringBuilder("%PDF-1.7\n");
        var offsets = new List<int>();
        foreach (var item in objects)
        {
            offsets.Add(pdf.Length);
            pdf.Append($"{offsets.Count} 0 obj\n{item}\nendobj\n");
        }
        var xref = pdf.Length;
        pdf.Append($"xref\n0 {objects.Length + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets) pdf.Append($"{offset:D10} 00000 n \n");
        pdf.Append($"trailer << /Size {objects.Length + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        var result = FinancialPdfText.Read(new DocumentBlob
        {
            Category = FileCategory.LoanDocument, MimeType = "application/pdf", Content = Encoding.ASCII.GetBytes(pdf.ToString())
        });
        Assert.NotNull(result);
        Assert.Contains(result.LayoutLines!, line => line.Text == "RM 22400" && line.Page == 1 && line.Left == 0.25);
        Assert.DoesNotContain("secret", result.RawText);
    }
}
