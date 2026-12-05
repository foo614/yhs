using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using YSHeng.Api.Domain;
using YSHeng.Api.Features;
using Xunit;

namespace YSHeng.Api.Tests;

public sealed class StockListExportTests
{
    [Fact]
    public void Export_contains_only_slide_18_columns_and_current_stock()
    {
        var ksa = VehicleSeed.Available(publicVisible: false) with
        {
            PlateNumber = "KSA1234",
            Model = "=Civic",
            PurchaseSource = VehiclePurchaseSource.KSA,
            HasSpareKey = true,
            PurchasePrice = 999_999m,
            OwnerId = Guid.NewGuid(),
            CustomerId = Guid.NewGuid()
        };
        var sold = ksa with { Id = Guid.NewGuid(), PlateNumber = "SOLD123", Status = VehicleStatus.Sold };

        var workbook = StockListExport.Export(
            [ksa, sold],
            [new SettlementReminder { VehicleId = ksa.Id, BankDebtAmount = 123_456m, BankName = "CIMB" }],
            new StockListExportFilter(VehiclePurchaseSource.KSA));
        var sheet = ReadSheet(workbook);

        Assert.Contains("KLG", sheet);
        Assert.Contains("CIMB", sheet);
        Assert.Contains("YES", sheet);
        Assert.DoesNotContain("TIN", sheet, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("PurchasePrice", sheet, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("999999", sheet, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("123456", sheet, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("SOLD123", sheet, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<f>", sheet, StringComparison.OrdinalIgnoreCase); // Values are inline strings, never formulas.
    }

    [Theory]
    [InlineData(VehiclePurchaseSource.Carro, "MY YS HENG", true, "YES")]
    [InlineData(VehiclePurchaseSource.Carsome, "CAR YS HENG", false, "-")]
    [InlineData(VehiclePurchaseSource.YSHeng, "YS HENG", null, "")]
    [InlineData(VehiclePurchaseSource.KSA, "KLG", true, "YES")]
    public void Workbook_and_pdf_use_intake_date_and_customer_sample_labels(
        VehiclePurchaseSource source, string sourceLabel, bool? hasSpareKey, string spareKeyLabel)
    {
        var vehicle = VehicleSeed.Available(publicVisible: false) with
        {
            PlateNumber = "TEST123",
            IntakeDate = new DateOnly(2025, 12, 19),
            PurchaseSource = source,
            HasSpareKey = hasSpareKey
        };

        var filter = new StockListExportFilter();
        var sheet = XDocument.Parse(ReadSheet(StockListExport.Export([vehicle], [], filter)));
        XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        var cells = sheet.Descendants(ns + "c").ToDictionary(cell => (string)cell.Attribute("r")!, cell => cell.Value);
        Assert.Equal(new[] { "", "DATE", "VEHICLE NO", "MODEL", "YEAR", "", "", "", "S.KEY" },
            sheet.Descendants(ns + "row").First().Elements(ns + "c").Select(cell => cell.Value));
        Assert.Equal("19/12/2025", cells["B2"]);
        Assert.Equal(sourceLabel, cells["F2"]);
        Assert.Empty(cells["G2"]);
        Assert.Equal(spareKeyLabel, cells["I2"]);

        using var pdf = UglyToad.PdfPig.PdfDocument.Open(
            StockListPdf.Export([vehicle], [], filter, new DateOnly(2026, 12, 5)));
        var page = pdf.GetPage(1);
        Assert.Contains(sourceLabel, page.Text);
        Assert.Single(page.GetWords(), word => word.Text == "19/12/2025");
        if (spareKeyLabel.Length > 0)
            Assert.Contains(page.GetWords(), word => word.Text == spareKeyLabel);
    }

    [Fact]
    public void Paid_or_superseded_bank_debt_is_not_exported_as_outstanding()
    {
        var vehicle = VehicleSeed.Available(publicVisible: false);
        var sheet = ReadSheet(StockListExport.Export([vehicle], [
            new SettlementReminder { VehicleId = vehicle.Id, BankDebtAmount = 50_000m, IsPaid = true, Direction = SettlementDirection.PayBank },
            new SettlementReminder { VehicleId = vehicle.Id, BankDebtAmount = 50_000m, SupersededById = Guid.NewGuid() }
        ], new StockListExportFilter()));
        Assert.Contains("<c r=\"H2\" t=\"inlineStr\"><is><t xml:space=\"preserve\">CASH</t>", sheet);
    }

    [Fact]
    public void Pdf_repeats_headers_and_preserves_the_filtered_workbook_rows()
    {
        var source = VehiclePurchaseSource.YSHeng;
        var vehicles = Enumerable.Range(1, 43).Select(index => VehicleSeed.Available(publicVisible: false) with
        {
            PlateNumber = $"DEMO{index:000}",
            Model = "Hybrid Touring",
            PurchaseSource = source,
            HasBankDebt = false,
            HasSpareKey = true
        }).ToArray();
        var selected = vehicles.Take(41).ToArray();
        vehicles[41] = vehicles[41] with { Status = VehicleStatus.Sold };
        vehicles[42] = vehicles[42] with { PurchaseSource = VehiclePurchaseSource.Carro };
        var filter = new StockListExportFilter(source);
        var sheet = ReadSheet(StockListExport.Export(vehicles, [], filter));
        using var pdf = UglyToad.PdfPig.PdfDocument.Open(
            StockListPdf.Export(vehicles, [], filter, new DateOnly(2026, 11, 23)));

        Assert.True(pdf.NumberOfPages > 1);
        foreach (var page in pdf.GetPages())
        {
            Assert.Contains("VEHICLE NO", page.Text);
            Assert.Contains("S.KEY", page.Text);
            Assert.DoesNotContain("UCD", page.Text);
            Assert.Contains("41 vehicles", page.Text);
        }

        var words = pdf.GetPages().SelectMany(page => page.GetWords()).Select(word => word.Text).ToArray();
        foreach (var vehicle in selected)
        {
            Assert.Contains(vehicle.PlateNumber, sheet);
            Assert.Single(words, word => word == vehicle.PlateNumber);
        }
        Assert.DoesNotContain("DEMO042", words);
        Assert.DoesNotContain("DEMO043", words);
        Assert.Equal(selected.Length, words.Count(word => word == "CASH"));
        Assert.Equal(selected.Length, words.Count(word => word == "YES"));
    }

    private static string ReadSheet(byte[] workbook)
    {
        using var archive = new ZipArchive(new MemoryStream(workbook), ZipArchiveMode.Read);
        using var stream = archive.GetEntry("xl/worksheets/sheet1.xml")!.Open();
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }
}
