using Xunit;
using YSHeng.Api.Domain;
using YSHeng.Api.Features;

namespace YSHeng.Api.Tests;

public sealed class LoanDocumentOcrTests
{
    [Fact]
    public void Keeps_neighboring_finance_columns_and_rental_basis_separate()
    {
        GoogleDocumentAiLayoutLine[] layout =
        [
            Line("AEON CREDIT SERVICE", .04, .09, .26),
            Line("Cash Price", .03, .31, .12),
            Line("76,140.00", .19, .31, .25),
            Line("Deposit", .34, .31, .41),
            Line("26,900.00", .50, .31, .57),
            Line("Finance", .63, .31, .68),
            Line("Price", .69, .31, .72),
            Line("49,240.00", .83, .31, .89),
            Line("Rental Rate", .34, .34, .44),
            Line("0.545", .50, .34, .55),
            Line("Tenor", .63, .34, .70),
            Line("72", .83, .34, .85),
            Line("Mthly Instalment", .34, .37, .44),
            Line("655.00", .50, .37, .55)
        ];

        var fields = Parse(layout: layout);
        Assert.Equal("AEON Credit Service (M) Berhad", fields["loanBank"]);
        Assert.Equal("49240.00", fields["loanAmount"]);
        Assert.Equal("76140.00", fields["purchasePrice"]);
        Assert.Equal("26900.00", fields["depositAmount"]);
        Assert.Equal("655.00", fields["monthlyInstallment"]);
        Assert.Equal("0.545", fields["rentalRate"]);
        Assert.Equal("72", fields["loanTenureMonths"]);
        Assert.Null(fields["interestRate"]);
    }

    [Fact]
    public void Leaves_approved_amount_blank_when_only_vehicle_price_and_undertaking_balance_are_printed()
    {
        var fields = Parse("""
            Public Bank
            Purchase Price: RM 73,800.00
            Hiring Period: 7 years
            We undertake to pay you the sum of RM 64,225.80 (Ringgit Malaysia: Sixty Four Thousand Two Hundred Twenty Five and Eighty Cents
            Only) being balance of the Purchase Price subject to the following conditions:
            1. Provide the original invoice.
            Yours faithfully
            """);

        Assert.Null(fields["loanAmount"]);
        Assert.Null(fields["amount"]);
        Assert.Equal("64225.80", fields["purchasePriceBalance"]);
        Assert.Equal("73800.00", fields["purchasePrice"]);
        Assert.Equal("84", fields["loanTenureMonths"]);
        Assert.Equal("1. Provide the original invoice.", fields["loanTerms"]);
    }

    [Fact]
    public void Accepts_explicit_grant_and_grouping_with_an_ocr_misread_but_rejects_ambiguous_numbers()
    {
        var fields = Parse("""
            Bank: Synthetic Lender
            We are agreeable to grant a Hire Purchase facility of RM 48.7O0.00 for the goods.
            Purchase Price: RM 77,00000
            Deposit: RM 14.200.08
            Interest Rate: 6.17% per annum
            """);

        Assert.Equal("Synthetic Lender", fields["loanBank"]);
        Assert.Equal("48700.00", fields["loanAmount"]);
        Assert.Null(fields["purchasePrice"]);
        Assert.Equal("14200.08", fields["depositAmount"]);
        Assert.Equal("6.17", fields["interestRate"]);
        Assert.Null(Parse("Loan Amount: RM 48,700.00\nAmount Financed: RM 48,600.00")["loanAmount"]);
    }

    [Fact]
    public void Reads_regular_and_final_scheduled_payments_independently_of_approved_finance()
    {
        GoogleDocumentAiLayoutLine[] layout =
        [
            Line("FIN AMT: 57,258.00", .50, .18, .71),
            Line("Tenure/M: 90", .50, .20, .65),
            Line("Flat Rate: 6.25 p.a.", .06, .20, .31),
            Line("Mthly Instalment:", .06, .22, .23),
            Line("1~89: RM 812", .18, .24, .37),
            Line("90: RM 795.25", .18, .26, .40)
        ];

        var fields = Parse(layout: layout);
        Assert.Equal("57258.00", fields["loanAmount"]);
        Assert.Equal("6.25", fields["interestRate"]);
        Assert.Equal("90", fields["loanTenureMonths"]);
        Assert.Equal("812.00", fields["monthlyInstallment"]);
        Assert.Equal("795.25", fields["finalInstallment"]);
    }

    private static GoogleDocumentAiLayoutLine Line(string text, double left, double top, double right) => new(text, 1, left, top, right, top + .012);

    private static Dictionary<string, string?> Parse(string text = "", GoogleDocumentAiLayoutLine[]? layout = null) =>
        LoanDocumentOcr.Apply(new OcrExtractionResult(FileCategory.LoanDocument, .89m, [], [], text, []), layout ?? []).Fields;
}
