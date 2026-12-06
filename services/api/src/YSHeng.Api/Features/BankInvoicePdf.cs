using System.Globalization;
using System.Text;
using YSHeng.Api.Domain;

namespace YSHeng.Api.Features;

public static class BankInvoicePdf
{
    public static byte[] Create(BankInvoice invoice)
    {
        var draft = invoice.InvoiceNumber is null;
        var reference = invoice.InvoiceNumber ?? "DRAFT - NOT ISSUED";
        var page = new StringBuilder();
        BrandedPdf.Header(page, "SALES INVOICE", reference, draft ? "BANK COPY - DRAFT" : "BANK COPY");
        BrandedPdf.TextBlock(page, 36, 723, 10, invoice.IssuerName, 375, 11, 2, BrandedPdf.Dark);
        BrandedPdf.TextBlock(page, 36, 693, 8, Display(invoice.IssuerAddress), 370, 9, 2, BrandedPdf.Muted);
        BrandedPdf.Text(page, 425, 693, 9, "HIRE PURCHASE / BANK COPY", bold: true, color: BrandedPdf.Blue);
        BrandedPdf.Text(page, 36, 672, 9, $"Invoice date: {invoice.InvoiceDate:dd MMM yyyy}", color: BrandedPdf.Muted);
        BrandedPdf.TextBlock(page, 305, 675, 8, $"Bank reference: {Display(invoice.BankReference)}", 250, 9, 2, BrandedPdf.Muted);

        BrandedPdf.Fill(page, 36, 574, 523, 88, BrandedPdf.PaleGray);
        BrandedPdf.Text(page, 48, 648, 9, "HIRE PURCHASER / CUSTOMER", bold: true, color: BrandedPdf.Blue);
        BrandedPdf.TextBlock(page, 48, 632, 10, Display(invoice.BuyerName), 242, 11, 2, BrandedPdf.Dark);
        BrandedPdf.TextBlock(page, 48, 608, 8, Display(invoice.BuyerAddress), 242, 9, 3, BrandedPdf.Dark);
        BrandedPdf.TextBlock(page, 48, 580, 8, $"NRIC: {Display(invoice.BuyerIdentityNumber)}  Tel: {Display(invoice.BuyerPhone)}", 242, 9, 1, BrandedPdf.Muted);
        BrandedPdf.Text(page, 306, 648, 9, "FINANCIER / BANK", bold: true, color: BrandedPdf.Blue);
        BrandedPdf.TextBlock(page, 306, 632, 10, Display(invoice.BankName), 242, 11, 2, BrandedPdf.Dark);
        BrandedPdf.TextBlock(page, 306, 608, 8, Display(invoice.BankAddress), 242, 9, 3, BrandedPdf.Dark);

        BrandedPdf.Text(page, 36, 563, 9, "VEHICLE PARTICULARS", bold: true, color: BrandedPdf.Blue);
        BrandedPdf.Line(page, 36, 556, 559, 556, BrandedPdf.Rule);
        BrandedPdf.TextBlock(page, 36, 541, 9, $"Registration No.: {Display(invoice.PlateNumber)}", 250, 10, 1, BrandedPdf.Dark);
        BrandedPdf.TextBlock(page, 302, 541, 9, $"Model: {Display(invoice.VehicleDescription)}", 250, 10, 2, BrandedPdf.Dark);
        BrandedPdf.TextBlock(page, 36, 516, 9, $"Chassis No.: {Display(invoice.ChassisNumber)}", 250, 10, 2, BrandedPdf.Dark);
        BrandedPdf.TextBlock(page, 302, 516, 9, $"Engine No.: {Display(invoice.EngineNumber)}", 250, 10, 2, BrandedPdf.Dark);
        BrandedPdf.Text(page, 36, 490, 9, $"Year made: {invoice.VehicleYear?.ToString(CultureInfo.InvariantCulture) ?? "-"}", color: BrandedPdf.Dark);

        BrandedPdf.Fill(page, 36, 453, 253, 20, BrandedPdf.Navy);
        BrandedPdf.Fill(page, 306, 453, 253, 20, BrandedPdf.Navy);
        BrandedPdf.Text(page, 47, 460, 9, "CASH PRICE / PARTICULARS", bold: true, color: "1 1 1");
        BrandedPdf.Text(page, 317, 460, 9, "HIRE PURCHASE PARTICULARS", bold: true, color: "1 1 1");

        const int firstRow = 437;
        MoneyRows(page, 36, firstRow,
        [
            ("Selling price", invoice.SalesPrice), ("Less discount", -invoice.DiscountAmount),
            ("Nett vehicle price", invoice.SalesPrice - invoice.DiscountAmount),
            ("Registration fee", invoice.RegistrationFee),
            (invoice.RoadTaxIncludedInPrice ? "Road tax (included)" : "Road tax", invoice.RoadTaxAmount),
            (invoice.InsuranceIncludedInPrice ? "Insurance (included)" : "Insurance", invoice.InsuranceAmount), ("Other charges", invoice.OtherCharges),
            ("Total amount", invoice.TotalAmount)
        ]);
        MoneyRows(page, 306, firstRow,
        [
            ("Amount financed", invoice.LoanAmount), ("Total inclusive of charges", invoice.TotalAmount),
            ("Less booking deposit", -invoice.DepositAmount), ("Less down payment", -invoice.DownPaymentAmount),
            ("Less bank financing", -invoice.LoanAmount), ("Balance payable", invoice.BalanceAmount)
        ]);

        if (!string.IsNullOrWhiteSpace(invoice.Remarks))
        {
            BrandedPdf.Text(page, 36, 247, 8, "REMARKS", bold: true, color: BrandedPdf.Blue);
            BrandedPdf.TextBlock(page, 36, 233, 9, invoice.Remarks, 523, 11, 3, BrandedPdf.Dark);
        }
        BrandedPdf.Line(page, 36, 120, 253, 120, BrandedPdf.Rule);
        BrandedPdf.Line(page, 306, 120, 523, 120, BrandedPdf.Rule);
        BrandedPdf.Text(page, 36, 105, 9, "Hirer signature / date", color: BrandedPdf.Muted);
        BrandedPdf.Text(page, 306, 105, 9, "Authorised signature / company stamp", color: BrandedPdf.Muted);
        BrandedPdf.Footer(page, reference, 1, 1, "YS Heng - Bank copy");

        return BrandedPdf.Create([page.ToString()], [reference, invoice.IssuerName, Display(invoice.IssuerAddress), invoice.BankName, Display(invoice.BankAddress), Display(invoice.BankReference),
            invoice.BuyerName, Display(invoice.BuyerAddress), Display(invoice.BuyerPhone), Display(invoice.BuyerIdentityNumber), invoice.PlateNumber, invoice.VehicleDescription,
            Display(invoice.ChassisNumber), Display(invoice.EngineNumber), Display(invoice.Remarks)]);
    }

    private static void MoneyRows(StringBuilder page, double x, double y, (string Label, decimal Amount)[] rows)
    {
        foreach (var (label, amount) in rows)
        {
            BrandedPdf.Text(page, x + 10, y, 9, label, color: BrandedPdf.Dark);
            BrandedPdf.Text(page, x + 166, y, 8.5, $"RM {amount.ToString("N2", CultureInfo.InvariantCulture)}", color: BrandedPdf.Dark);
            BrandedPdf.Line(page, x, y - 6, x + 253, y - 6, BrandedPdf.Rule);
            y -= 19;
        }
    }

    private static string Display(string? text) => string.IsNullOrWhiteSpace(text) ? "-" : text;
}
