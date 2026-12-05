using Xunit;
using YSHeng.Api.Domain;
using YSHeng.Api.Features;

namespace YSHeng.Api.Tests;

public sealed class InsurancePolicyOcrTests
{
    [Fact]
    public void Vehicle_policy_mapping_keeps_reference_types_and_financial_components_separate()
    {
        var extraction = Extract("""
            Insurer: Synthetic General Insurance
            Renewal of Policy No.: OLD-123456
            Policy No.: MY-FIC-8842
            Certificate No.: CT-203488
            Cover Note No.: CN-004441
            SST Registration No.: M09-123456
            Vehicle Registration No.: ZQQ 8765
            Date of Issue: 03/04/2026
            Period of Insurance: From 06/04/2026 to 05/04/2027
            Sum Insured: RM 75,440.00
            Windscreen (Sum Insured: RM 850.00)
            Basic Premium: RM 1,734.60
            Gross Premium: RM 1,420.30
            Total Excluding Service Tax: RM 1,420.30
            Service Tax / Cukai Perkhidmatan 8.00 %: RM 113.62
            Stamp Duty: RM 10.00
            Total Payable (OTC): RM 1,490.05
            Total Amount Payable: RM 1,543.92
            """);

        Assert.Equal("MY-FIC-8842", extraction.Fields["policyNumber"]);
        Assert.Equal("CT-203488", extraction.Fields["certificateNumber"]);
        Assert.Equal("CN-004441", extraction.Fields["coverNoteNumber"]);
        Assert.Equal("ZQQ8765", extraction.Fields["plateNumber"]);
        Assert.Equal("Synthetic General Insurance", extraction.Fields["insurerName"]);
        Assert.Equal("2026-04-06", extraction.Fields["coverStartDate"]);
        Assert.Equal("2027-04-05", extraction.Fields["coverEndDate"]);
        Assert.Equal("75440.00", extraction.Fields["sumInsured"]);
        Assert.Equal("1543.92", extraction.Fields["premium"]);
        Assert.Equal("1734.60", extraction.Fields["basicPremium"]);
        Assert.Equal("1420.30", extraction.Fields["grossPremium"]);
        Assert.Equal("113.62", extraction.Fields["taxAmount"]);
    }

    [Fact]
    public void Bilingual_cover_note_reads_aligned_table_cells_and_keeps_policy_number_blank()
    {
        var extraction = Extract("", [
            Cell("COVER NOTE", 0.07, 0.06),
            Cell("NO: CN-880401", 0.07, 0.08),
            Cell("NO. PENDAFTARAN /", 0.60, 0.15),
            Cell("REGISTRATION NO.", 0.60, 0.16),
            Cell("ZW 6689", 0.61, 0.175),
            Cell("SUM COVERED", 0.70, 0.20),
            Cell("RM 49,650.00", 0.72, 0.22),
            Cell("TEMPOH TAKAFUL /", 0.10, 0.30),
            Cell("DARI /", 0.25, 0.30),
            Cell("HINGGA", 0.70, 0.298),
            Cell("09/04/2026", 0.35, 0.308),
            Cell("08/04/2027", 0.81, 0.308),
            Cell("PERIOD OF TAKAFUL", 0.10, 0.315),
            Cell("FROM", 0.25, 0.315),
            Cell("TO MIDNIGHT OF", 0.70, 0.320),
            Cell("JUMLAH", 0.62, 0.85),
            Cell(":", 0.75, 0.85),
            Cell("962.47", 0.81, 0.85),
            Cell("SUMBANGAN", 0.62, 0.87),
            Cell("RM", 0.75, 0.87)
        ]);

        Assert.Equal("CN-880401", extraction.Fields["coverNoteNumber"]);
        Assert.Equal("ZW6689", extraction.Fields["plateNumber"]);
        Assert.False(extraction.Fields.ContainsKey("policyNumber"));
        Assert.Equal("49650.00", extraction.Fields["sumInsured"]);
        Assert.Equal("962.47", extraction.Fields["premium"]);
        Assert.Equal("2026-04-09", extraction.Fields["coverStartDate"]);
        Assert.Equal("2027-04-08", extraction.Fields["coverEndDate"]);
    }

    [Fact]
    public void Missing_or_conflicting_values_are_left_for_review()
    {
        var extraction = Extract("""
            Date of Issue: 03/04/2026
            Policy No: MY-LAS-8812
            Policy No: MY-LAS-7762
            Trailer Sum Insured: RM 24,000.00
            Windscreen Sum Insured: RM 1,000.00
            Basic Premium: RM 322.00
            """, fields: new Dictionary<string, string?> { ["premium"] = "1500", ["coverStartDate"] = "2026-04-03" });

        Assert.False(extraction.Fields.ContainsKey("policyNumber"));
        Assert.False(extraction.Fields.ContainsKey("coverStartDate"));
        Assert.False(extraction.Fields.ContainsKey("coverEndDate"));
        Assert.False(extraction.Fields.ContainsKey("sumInsured"));
        Assert.False(extraction.Fields.ContainsKey("premium"));
        Assert.Equal("322.00", extraction.Fields["basicPremium"]);
        Assert.Single(extraction.Warnings);

        var alternativeSums = Extract("", [
            Cell("Estimate of Value", 0.30, 0.10),
            Cell("51,800.00", 0.32, 0.13),
            Cell("SUM INSURED (RM)", 0.37, 0.15),
            Cell("40,000.00", 0.41, 0.17),
            Cell("45,000.00", 0.52, 0.17),
            Cell("51,800.00", 0.68, 0.17)
        ]);

        Assert.Equal("51800.00", alternativeSums.Fields["vehicleValueEstimate"]);
        Assert.False(alternativeSums.Fields.ContainsKey("sumInsured"));
    }

    private static OcrExtractionResult Extract(string rawText, IReadOnlyList<GoogleDocumentAiLayoutLine>? lines = null, Dictionary<string, string?>? fields = null) =>
        InsurancePolicyOcr.Apply(new OcrExtractionResult(FileCategory.Policy, 0.96m, [], fields ?? [], rawText, []), lines ?? []);

    private static GoogleDocumentAiLayoutLine Cell(string text, double left, double bottom) =>
        new(text, 1, left, bottom - 0.007, Math.Min(1, left + text.Length * 0.004), bottom);
}
