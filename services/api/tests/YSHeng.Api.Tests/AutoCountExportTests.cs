using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using YSHeng.Api.Domain;
using YSHeng.Api.Features;
using Xunit;

namespace YSHeng.Api.Tests;

public sealed class AutoCountExportTests
{
    // The shared item metadata and saving rules must not change purchase/special
    // sales descriptions, plate suffixes or the distinct M002/M001 accounts.
    [Fact]
    public void Insurance_other_charges_use_canonical_descriptions_and_verified_accounts()
    {
        var expected = new[] { ("LICENSE", "DRIVER LICENSE"), ("INTERCHANGE NUMBER", "INTERCHANGE NUMBER"),
            ("STMS/E-SERAHAN", "TUNTUTAN HAK MILIK"), ("SAMAN", "SAMAN"), ("TENDER", "TENDER NUMBER") };
        var source = InsuranceRules.Normalize(new InsuranceCase { PlateNumber = "SYNTH123", Company = "Auto", SpecialJpjSale = true,
            OtherCharges = expected.Select(item => new InsuranceCharge(item.Item1, "Caller cannot change the mapping", 5)).ToArray() });
        var purchase = InsuranceAutoCount.Build(source, "PurchaseOther");
        var sales = InsuranceAutoCount.Build(source, "CustomerSales");
        Assert.Empty(purchase.Blockers); Assert.Empty(sales.Blockers);
        Assert.Equal(expected.Length, purchase.Rows.Length); Assert.Equal(expected.Length, sales.Rows.Length);
        for (var index = 0; index < expected.Length; index++)
        {
            Assert.Equal(expected[index].Item2, source.OtherCharges[index].Description);
            Assert.Equal(expected[index].Item1, purchase.Rows[index][0]);
            Assert.Equal(expected[index].Item2 + " - SYNTH123", purchase.Rows[index][2]);
            Assert.Equal(purchase.Rows[index][2], sales.Rows[index][2]);
            Assert.Equal("4001-M002", purchase.Rows[index][1]);
            Assert.Equal("4001-M001", sales.Rows[index][1]);
        }
    }

    // Prevents workbook generation from shifting screenshot columns, dropping blank
    // placeholders, exporting blocked mappings or losing per-vehicle monetary lines.
    [Fact]
    public void Insurance_monthly_workbook_preserves_preview_columns_rows_and_blank_cells()
    {
        var first = new InsuranceCase { PlateNumber = "SYNTH1", InsuranceAmount = 1230.23m, RoadTaxAmount = 90m,
            OtherCharges = [new("STMS/E-SERAHAN", "Ownership", 50m)] };
        var preview = InsuranceAutoCount.Monthly([first, first with { Id = Guid.NewGuid(), PlateNumber = "SYNTH2", InsuranceAmount = 0, OtherCharges = [] }], "2026-11");
        using var archive = new ZipArchive(new MemoryStream(AutoCountExcel.ExportInsuranceMonthly(preview)), ZipArchiveMode.Read);
        XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        var sheet = Assert.Single(XDocument.Parse(Read(archive, "xl/workbook.xml")).Descendants(ns + "sheet"));
        Assert.Equal("MonthlySales", (string?)sheet.Attribute("name"));
        var xmlRows = XDocument.Parse(Read(archive, "xl/worksheets/sheet1.xml")).Descendants(ns + "row").ToArray();
        Assert.Equal(preview.Rows.Length + 1, xmlRows.Length);
        Assert.Equal(preview.Columns, xmlRows[0].Elements(ns + "c").Select(cell => cell.Value));
        for (var row = 0; row < preview.Rows.Length; row++)
        {
            var cells = xmlRows[row + 1].Elements(ns + "c").ToArray();
            Assert.Equal(preview.Columns.Length, cells.Length);
            for (var column = 0; column < cells.Length; column++)
            {
                Assert.Equal($"{(char)('A' + column)}{row + 2}", (string?)cells[column].Attribute("r"));
                var expected = preview.Rows[row][column];
                if ((string?)cells[column].Attribute("t") == "n")
                    Assert.Equal(decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), decimal.Parse(cells[column].Value, System.Globalization.CultureInfo.InvariantCulture));
                else Assert.Equal(expected, cells[column].Value);
            }
            Assert.Empty(cells[3].Value); // Further placeholder.
            Assert.Empty(cells[7].Value); // Discount placeholder.
        }
        Assert.Contains("SYNTH2", xmlRows[^1].Value);
        Assert.Throws<InvalidOperationException>(() => AutoCountExcel.ExportInsuranceMonthly(InsuranceAutoCount.Monthly([], "2026-11")));
        var blocked = InsuranceAutoCount.Monthly([first with { OtherCharges = [new("UNVERIFIED", "Do not map", 10)] }], "2026-11");
        Assert.Throws<InvalidOperationException>(() => AutoCountExcel.ExportInsuranceMonthly(blocked));
    }

    // Export must bind to the reviewed financial payload, with stable header ordering.
    [Fact]
    public void Insurance_preview_fingerprint_changes_for_export_values_and_blockers()
    {
        var preview = InsuranceAutoCount.Monthly([new InsuranceCase { PlateNumber = "SYNTH1", InsuranceAmount = 100m }], "2026-11");
        Assert.Equal(64, preview.Fingerprint.Length);
        Assert.Equal(preview.Fingerprint, (preview with { Headers = preview.Headers.Reverse().ToDictionary(pair => pair.Key, pair => pair.Value) }).Fingerprint);
        Assert.NotEqual(preview.Fingerprint, (preview with { Book = "Other book" }).Fingerprint);
        Assert.NotEqual(preview.Fingerprint, (preview with { Columns = ["Other column"] }).Fingerprint);
        Assert.NotEqual(preview.Fingerprint, (preview with { Rows = [["different amount"]] }).Fingerprint);
        Assert.NotEqual(preview.Fingerprint, (preview with { Blockers = ["unconfirmed account"] }).Fingerprint);
        Assert.NotEqual(preview.Fingerprint, (preview with { Headers = new() { ["Month"] = "2026-12" } }).Fingerprint);
    }

    // Prevents silent wrong-book accounts, missing clipboard placeholders and unverified money exports.
    [Fact]
    public void Insurance_copy_uses_exact_screenshot_columns_and_blocks_unconfirmed_money_or_accounts()
    {
        var record = new InsuranceCase { PlateNumber = "TEST123", CustomerName = "Synthetic", InsuranceAmount = 1230.23m, RoadTaxAmount = 90m,
            RoadTaxMethod = "JPJ", RunnerFee = 20m, PolicyNumber = "SYNTH-POL", CoverStartDate = new(2026, 11, 1), Company = "Auto", InvoiceNumber = "SYNTH-IV" };
        Assert.Empty(InsuranceAutoCount.Build(record, "PurchaseInsurance").Clipboard);
        var purchase = InsuranceAutoCount.Build(record, "PurchaseInsurance", 1117.25m, true);
        Assert.Empty(purchase.Blockers);
        Assert.Equal(new[] { "INS-MV", "4001-I002", "INSURANCE FOR M/V - TEST123", "", "UNIT", "1", "1230.23", "", "1230.23" }, purchase.Rows[0]);
        Assert.Equal("5C00-0000", purchase.Rows[1][1]); Assert.Equal("-112.98", purchase.Rows[1][6]);
        Assert.All(purchase.Clipboard.Split('\n'), row => Assert.Equal(9, row.Split('\t').Length));
        var auto = InsuranceAutoCount.Build(record, "CustomerSales");
        Assert.Equal("5020-001", auto.Rows[2][1]); Assert.Empty(auto.Blockers);
        var automotive = InsuranceAutoCount.Build(record with { Company = "Automotive" }, "CustomerSales");
        Assert.Equal("006", automotive.Rows[0][8]); Assert.Equal("INSURANCE (MV)", automotive.Rows[0][0]);
        Assert.Empty(automotive.Rows[2][1]); Assert.Empty(automotive.Clipboard); Assert.NotEmpty(automotive.Blockers);
        var eauto = InsuranceAutoCount.Build(record with { Company = "Automotive", RoadTaxMethod = "EAuto" }, "CustomerSales");
        Assert.Equal(2, eauto.Rows.Length); Assert.Empty(eauto.Blockers);
        var receipt = new InsuranceReceipt { CaseId = record.Id, Company = "Auto", InvoiceNumber = "SYNTH-IV", Amount = 30, PaymentType = "TNG", DepositAccount = "PBB", ReceivedDate = new(2026, 11, 1) };
        Assert.Empty(InsuranceAutoCount.Build(record, "Receipt", receipt: receipt).Clipboard);
        var confirmed = receipt with { Status = "Confirmed", ConfirmedAt = DateTimeOffset.UtcNow, ConfirmedBy = "synthetic-admin" };
        var payment = InsuranceAutoCount.Build(record, "Receipt", receipt: confirmed);
        Assert.Equal("YS Heng Auto", payment.Book);
        Assert.Equal(new[] { "PBB", "-", "30.00", "0.00", "1", "", "False", "" }, payment.Rows.Single());
        Assert.Empty(InsuranceAutoCount.Build(record, "Receipt", receipt: confirmed with { CaseId = Guid.NewGuid() }).Clipboard);
    }

    [Fact]
    public void Insurance_intercompany_retains_plates_and_ap_allows_external_supplier_invoice_with_exact_accounts()
    {
        var first = new InsuranceCase { PlateNumber = "SYNTH1", Company = "Automotive", InsuranceAmount = 100, RoadTaxAmount = 90, RunnerFee = 0,
            OtherCharges = [new("STMS/E-SERAHAN", "Ownership", 50), new("INTERCHANGE NUMBER", "Interchange", 205)] };
        var second = first with { Id = Guid.NewGuid(), PlateNumber = "SYNTH2" };
        var monthly = InsuranceAutoCount.Monthly([first, second], "2026-11");
        Assert.Empty(monthly.Blockers); Assert.Equal(8, monthly.Rows.Length);
        Assert.Equal("4001-M001", monthly.Rows[2][1]); Assert.Contains("SYNTH2", monthly.Rows[4][2]);
        var manualAp = InsuranceAutoCount.Build(first, "AutomotiveAP");
        Assert.Empty(manualAp.Blockers); Assert.NotEmpty(manualAp.Clipboard);
        Assert.Empty(manualAp.Headers["Supplier IV No."]);
        Assert.NotEmpty(InsuranceAutoCount.Build(first with { CaseType = "BankArranged" }, "AutomotiveAP").Blockers);
        var ap = InsuranceAutoCount.Build(first with { IntercompanyInvoiceNumber = "SYNTH-AUTO-IV" }, "AutomotiveAP");
        Assert.Empty(ap.Blockers); Assert.Equal("SYNTH-AUTO-IV", ap.Headers["Supplier IV No."]);
        Assert.Equal("SYNTH1", ap.Headers["Ref. No. 2"]); Assert.Equal("<<New>>", ap.Headers["Invoice No."]);
        Assert.Equal(new[] { "4001-I002", "4001-R002", "6000-0000", "4001-M002" }, ap.Rows.Select(row => row[0]));
        Assert.All(ap.Rows, row => Assert.Equal(3, row.Length));
    }

    // Removing case invoice inputs must not remove receipt ownership, book or
    // confirmation gates when copying only AutoCount's top payment row.
    [Fact]
    public void Insurance_receipt_copy_allows_external_invoice_without_weakening_confirmation_or_book_guards()
    {
        var item = new InsuranceCase { PlateNumber = "SYNTH1", Company = "Automotive", CustomerName = "Synthetic" };
        var receipt = new InsuranceReceipt { CaseId = item.Id, Company = "Automotive", Amount = 30m, InvoiceNumber = "",
            Status = "Confirmed", ConfirmedBy = "synthetic-admin", ConfirmedAt = DateTimeOffset.UtcNow, ReceivedDate = InsuranceRules.Today };
        var payment = InsuranceAutoCount.Build(item, "Receipt", receipt: receipt);
        Assert.Empty(payment.Blockers); Assert.Equal("YS Heng Automotive Sdn Bhd", payment.Book);
        Assert.Empty(payment.Headers["Invoice to knock off manually"]);
        Assert.Equal(new[] { "PBB", "-", "30.00", "0.00", "1", "", "False", "" }, Assert.Single(payment.Rows));
        Assert.NotEmpty(InsuranceAutoCount.Build(item, "Receipt", receipt: receipt with { Company = "Auto" }).Blockers);
        Assert.NotEmpty(InsuranceAutoCount.Build(item, "Receipt", receipt: receipt with { CaseId = Guid.NewGuid() }).Blockers);
        Assert.NotEmpty(InsuranceAutoCount.Build(item, "Receipt", receipt: receipt with { Status = "Pending" }).Blockers);
        Assert.NotEmpty(InsuranceAutoCount.Build(item with { InvoiceNumber = "SAVED-IV" }, "Receipt", receipt: receipt with { InvoiceNumber = "WRONG-IV" }).Blockers);
    }

    [Fact]
    public void Export_creates_valid_xlsx_with_manifest_categories_and_remarks()
    {
        var vehicle = new Vehicle
        {
            PlateNumber = "ABC1234",
            Make = "YS",
            Model = "Test",
            IntakeDate = new DateOnly(2026, 8, 1),
            CustomerId = Guid.NewGuid(),
            PurchasePrice = 42000m,
            ModifiedPurchasePrice = 40000m
        };
        var customer = new Customer { Id = vehicle.CustomerId!.Value, Name = "Test Buyer" };
        var payment = new PaymentRecord { VehicleId = vehicle.Id, NettPrice = 50000m, CreatedAt = new DateTime(2026, 8, 2, 3, 0, 0, DateTimeKind.Utc) };

        var bytes = AutoCountExcel.Export(Input([vehicle], [customer], [payment]));

        using var archive = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        Assert.NotNull(archive.GetEntry("[Content_Types].xml"));
        var workbook = Read(archive, "xl/workbook.xml");
        Assert.Contains("Manifest", workbook);
        Assert.Contains("Customers", workbook);
        Assert.Contains("Vehicles", workbook);
        Assert.Contains("Purchases", workbook);
        Assert.Contains("Payments", workbook);
        Assert.Contains("Expenses", workbook);
        Assert.Contains("SalesInvoices", workbook);
        Assert.Contains("Collections", workbook);
        Assert.Contains("Remark", Read(archive, "xl/worksheets/sheet1.xml"));
        Assert.Contains("PasteGuide", workbook);
        Assert.Contains("ABC1234", Read(archive, "xl/worksheets/sheet3.xml"));
        var vehicles = Read(archive, "xl/worksheets/sheet3.xml");
        Assert.Contains("42000", vehicles);
        Assert.Contains("40000", vehicles);
        Assert.Contains("Test Buyer", Read(archive, "xl/worksheets/sheet2.xml"));
        Assert.Contains("t=\"n\"><v>50000</v>", Read(archive, "xl/worksheets/sheet5.xml"));
    }

    [Fact]
    public void Export_adds_v2_invoice_and_collection_sheets_without_moving_legacy_sheets()
    {
        var vehicle = new Vehicle { PlateNumber = "V2CAR", IntakeDate = new DateOnly(2026, 8, 1), CustomerId = Guid.NewGuid() };
        var customer = new Customer { Id = vehicle.CustomerId!.Value, Name = "V2 Buyer" };
        var payment = new PaymentRecord { VehicleId = vehicle.Id, CustomerId = customer.Id, NettPrice = 500m, FinanceWorkflowVersion = 2, CreatedAt = new DateTime(2026, 8, 2, 0, 0, 0, DateTimeKind.Utc) };
        var invoice = new FinanceInvoice { PaymentRecordId = payment.Id, VehicleId = vehicle.Id, CustomerId = customer.Id, CustomerName = customer.Name, VehiclePlateNumber = vehicle.PlateNumber, InvoiceNumber = "YSH-INV-2026-000001", InvoiceDate = new DateOnly(2026, 8, 2), Amount = 500m };
        var collection = new CollectionTransaction { PaymentRecordId = payment.Id, Amount = 200m, Method = CollectionMethod.DownPayment, Status = CollectionStatus.Reconciled, Reference = "PAY-1", ReceivedDate = new DateOnly(2026, 8, 3), CreatedBy = "finance-1" };
        var input = Input([vehicle], [customer], [payment]) with { FinanceInvoices = [invoice], Collections = [collection] };

        using var archive = new ZipArchive(new MemoryStream(AutoCountExcel.Export(input)), ZipArchiveMode.Read);
        Assert.Contains("YSH-INV-2026-000001", Read(archive, "xl/worksheets/sheet7.xml"));
        Assert.Contains("PAY-1", Read(archive, "xl/worksheets/sheet8.xml"));
        Assert.Contains("DownPayment", Read(archive, "xl/worksheets/sheet8.xml"));
        Assert.Contains("Expenses", Read(archive, "xl/workbook.xml"));
    }

    [Fact]
    public void August_collection_keeps_its_july_invoice_reference_without_reexporting_the_july_invoice()
    {
        var vehicle = new Vehicle { PlateNumber = "PERIOD1", IntakeDate = new DateOnly(2026, 7, 1), CustomerId = Guid.NewGuid() };
        var customer = new Customer { Id = vehicle.CustomerId!.Value, Name = "Period Buyer" };
        var payment = new PaymentRecord
        {
            VehicleId = vehicle.Id,
            CustomerId = customer.Id,
            NettPrice = 500m,
            FinanceWorkflowVersion = 2,
            CreatedAt = new DateTime(2026, 7, 2, 0, 0, 0, DateTimeKind.Utc)
        };
        var invoice = new FinanceInvoice
        {
            PaymentRecordId = payment.Id,
            VehicleId = vehicle.Id,
            CustomerId = customer.Id,
            CustomerName = customer.Name,
            VehiclePlateNumber = vehicle.PlateNumber,
            InvoiceNumber = "YSH-INV-2026-000099",
            InvoiceDate = new DateOnly(2026, 7, 2),
            Amount = 500m
        };
        var collection = new CollectionTransaction
        {
            PaymentRecordId = payment.Id,
            Amount = 200m,
            Method = CollectionMethod.BankTransfer,
            Status = CollectionStatus.Reconciled,
            Reference = "AUG-PAY-1",
            ReceivedDate = new DateOnly(2026, 8, 3)
        };
        var input = Input([vehicle], [customer], [payment]) with
        {
            FinanceInvoices = [invoice],
            Collections = [collection],
            From = new DateOnly(2026, 8, 1),
            To = new DateOnly(2026, 8, 31)
        };

        using var archive = new ZipArchive(new MemoryStream(AutoCountExcel.Export(input)), ZipArchiveMode.Read);
        var salesInvoices = Read(archive, "xl/worksheets/sheet7.xml");
        var collections = Read(archive, "xl/worksheets/sheet8.xml");
        Assert.DoesNotContain(invoice.InvoiceNumber, salesInvoices);
        Assert.Contains(invoice.InvoiceNumber, collections);
        Assert.Contains(collection.Reference, collections);
    }

    [Fact]
    public void Export_uses_transaction_date_and_keeps_referenced_july_vehicle_master_for_august_transaction()
    {
        var julyVehicle = new Vehicle { PlateNumber = "JULY123", IntakeDate = new DateOnly(2026, 7, 31), CustomerId = Guid.NewGuid() };
        var augustVehicle = new Vehicle { PlateNumber = "OUT123", IntakeDate = new DateOnly(2026, 8, 20) };
        var customer = new Customer { Id = julyVehicle.CustomerId!.Value, Name = "Referenced Buyer" };
        var input = Input(
            [julyVehicle, augustVehicle],
            [customer],
            [new PaymentRecord { VehicleId = julyVehicle.Id, NettPrice = 1, CreatedAt = new DateTime(2026, 8, 11, 0, 0, 0, DateTimeKind.Utc) }]) with
        {
            PaymentVouchers = [new PaymentVoucher { VehicleId = julyVehicle.Id, IssuedDate = new DateOnly(2026, 8, 12), Amount = 2, PayeeName = "Pickup" }],
            DebtRecoveries = [new DebtRecoveryCase { VehicleId = julyVehicle.Id, CustomerId = customer.Id, FollowUpDate = new DateOnly(2026, 8, 13), BalanceAmount = 3 }],
            Settlements = [new SettlementReminder { VehicleId = julyVehicle.Id, Deadline = new DateOnly(2026, 8, 14), Amount = 4 }],
            From = new DateOnly(2026, 8, 10),
            To = new DateOnly(2026, 8, 15)
        };

        using var archive = new ZipArchive(new MemoryStream(AutoCountExcel.Export(input)), ZipArchiveMode.Read);
        var vehicles = Read(archive, "xl/worksheets/sheet3.xml");
        var payments = Read(archive, "xl/worksheets/sheet5.xml");
        var expenses = Read(archive, "xl/worksheets/sheet6.xml");
        var customers = Read(archive, "xl/worksheets/sheet2.xml");
        Assert.Contains("JULY123", vehicles);
        Assert.DoesNotContain("OUT123", vehicles);
        Assert.Contains("JULY123", payments);
        Assert.Contains("JULY123", expenses);
        Assert.Contains("Referenced Buyer", customers);
    }

    [Fact]
    public void Export_distinguishes_calculated_seller_payment_collection_and_internal_offset_without_auto_posting()
    {
        var vehicle = new Vehicle { PlateNumber = "SETTLE1", IntakeDate = new DateOnly(2026, 8, 1) };
        var deadline = new DateOnly(2026, 8, 14);
        var settlements = new[]
        {
            new SettlementReminder { VehicleId = vehicle.Id, Direction = SettlementDirection.PaySeller, PurchasePriceSnapshot = 50_000m, BankDebtAmount = 20_000m, Amount = 30_000m, Deadline = deadline },
            new SettlementReminder { VehicleId = vehicle.Id, Direction = SettlementDirection.CollectFromSeller, PurchasePriceSnapshot = 50_000m, BankDebtAmount = 60_000m, Amount = 10_000m, Deadline = deadline },
            new SettlementReminder { VehicleId = vehicle.Id, Direction = SettlementDirection.InternalOffset, PurchasePriceSnapshot = 50_000m, BankDebtAmount = 50_000m, Amount = 0m, Deadline = deadline }
        };

        using var archive = new ZipArchive(new MemoryStream(AutoCountExcel.Export(Input([vehicle]) with { Settlements = settlements })), ZipArchiveMode.Read);
        var expenses = Read(archive, "xl/worksheets/sheet6.xml");

        Assert.Contains("SettlementPaySeller", expenses);
        Assert.Contains("Suggested Payment Voucher", expenses);
        Assert.Contains("SettlementCollectFromSeller", expenses);
        Assert.Contains("Suggested Official Receipt", expenses);
        Assert.Contains("SettlementInternalOffset", expenses);
        Assert.Contains("no cash action", expenses);
        Assert.Contains("Purchase snapshot RM 50000.00", expenses);
        Assert.Contains("Bank debt RM 60000.00", expenses);
        Assert.Contains("Do not post automatically", expenses);
        Assert.Contains("t=\"n\"><v>-10000</v>", expenses);
    }

    [Fact]
    public void Export_marks_active_and_historical_supplier_statuses_without_claiming_an_auto_mapping()
    {
        var suppliers = new[]
        {
            new Supplier { CompanyName = "Active", Address = "A", Phone = "1", Status = SupplierStatus.Active },
            new Supplier { CompanyName = "Inactive", Address = "A", Phone = "1", Status = SupplierStatus.Inactive }
        };

        using var archive = new ZipArchive(new MemoryStream(AutoCountExcel.Export(Input() with { Suppliers = suppliers })), ZipArchiveMode.Read);
        var supplierRows = Read(archive, "xl/worksheets/sheet9.xml");

        Assert.Contains("manually map its AutoCount creditor code", supplierRows);
        Assert.DoesNotContain("ApprovalStatus", supplierRows);
        Assert.Contains("Inactive supplier; do not import.", supplierRows);
    }

    [Fact]
    public void Payment_period_uses_Singapore_accounting_date_at_utc_month_boundary()
    {
        Assert.Equal(new DateOnly(2026, 7, 31), AutoCountDateRules.SingaporeAccountingDate(new DateTime(2026, 7, 31, 15, 59, 0, DateTimeKind.Utc)));
        Assert.Equal(new DateOnly(2026, 8, 1), AutoCountDateRules.SingaporeAccountingDate(new DateTime(2026, 7, 31, 16, 0, 0, DateTimeKind.Utc)));

        var vehicle = new Vehicle { PlateNumber = "SGT123", IntakeDate = new DateOnly(2026, 7, 1) };
        var input = Input(vehicles: [vehicle], payments:
        [
            new PaymentRecord { VehicleId = vehicle.Id, NettPrice = 1, CreatedAt = new DateTime(2026, 7, 31, 15, 59, 0, DateTimeKind.Utc) },
            new PaymentRecord { VehicleId = vehicle.Id, NettPrice = 2, CreatedAt = new DateTime(2026, 7, 31, 16, 0, 0, DateTimeKind.Utc) }
        ]) with { From = new DateOnly(2026, 8, 1), To = new DateOnly(2026, 8, 1) };

        using var archive = new ZipArchive(new MemoryStream(AutoCountExcel.Export(input)), ZipArchiveMode.Read);
        var payments = Read(archive, "xl/worksheets/sheet5.xml");
        Assert.DoesNotContain("<v>1</v>", payments);
        Assert.Contains("<v>2</v>", payments);
        Assert.Contains("2026-08-01", payments);
    }

    [Fact]
    public void Period_validation_rejects_reverse_ranges_and_labels_audit_scope()
    {
        Assert.False(AutoCountDateRules.IsValidPeriod(new DateOnly(2026, 8, 2), new DateOnly(2026, 8, 1)));
        Assert.True(AutoCountDateRules.IsValidPeriod(new DateOnly(2026, 8, 1), new DateOnly(2026, 8, 2)));
        Assert.Equal("20260801-20260831", AutoCountDateRules.PeriodLabel(new DateOnly(2026, 8, 1), new DateOnly(2026, 8, 31)));
        Assert.Equal("all", AutoCountDateRules.PeriodLabel(null, null));
    }

    [Fact]
    public void Export_keeps_classification_separate_from_tax_code_and_uses_approved_accounts()
    {
        var vehicle = new Vehicle { PlateNumber = "MAP025", IntakeDate = new DateOnly(2026, 8, 1), CustomerId = Guid.NewGuid() };
        var customer = new Customer { Id = vehicle.CustomerId!.Value, Name = "Mapped Buyer", TinNumber = "IG123" };
        var payment = new PaymentRecord { VehicleId = vehicle.Id, CustomerId = customer.Id, SalesAgentName = "Agent One", SalesPrice = 50_000m, InsurancePaidOnBehalfAmount = 1_000m, RoadTaxPaidOnBehalfAmount = 100m };
        var invoice = new FinanceInvoice
        {
            PaymentRecordId = payment.Id, VehicleId = vehicle.Id, CustomerId = customer.Id, CustomerName = customer.Name,
            CustomerTinNumber = customer.TinNumber, VehiclePlateNumber = vehicle.PlateNumber, InvoiceNumber = "INV-MAP-1",
            InvoiceDate = new DateOnly(2026, 8, 2), SalesPrice = 50_000m, InsurancePaidOnBehalfAmount = 1_000m, RoadTaxPaidOnBehalfAmount = 100m
        };
        var purchase = new PurchaseInvoice
        {
            VehicleId = vehicle.Id, InvoiceNumber = "PI-MAP-1", InvoiceDate = new DateOnly(2026, 8, 1), Amount = 4m,
            Lines =
            [
                new PurchaseInvoiceLine { LineType = PurchaseInvoiceLineType.VehiclePurchase, Description = "Vehicle", Amount = 1m },
                new PurchaseInvoiceLine { LineType = PurchaseInvoiceLineType.PurchaseProcessing, Description = "Processing", Amount = 1m },
                new PurchaseInvoiceLine { LineType = PurchaseInvoiceLineType.Parking, Description = "Parking", Amount = 1m },
                new PurchaseInvoiceLine { LineType = PurchaseInvoiceLineType.Refurbishment, Description = "Refurbishment", Amount = 1m }
            ]
        };

        var input = Input([vehicle], [customer], [payment]) with { FinanceInvoices = [invoice], PurchaseInvoices = [purchase] };
        using var archive = new ZipArchive(new MemoryStream(AutoCountExcel.Export(input)), ZipArchiveMode.Read);
        var salesLines = Read(archive, "xl/worksheets/sheet11.xml");
        var purchaseLines = Read(archive, "xl/worksheets/sheet4.xml");

        Assert.Contains("ClassificationCode", salesLines);
        Assert.Contains("TaxCode", salesLines);
        Assert.Contains("5S00-0000", salesLines);
        Assert.Contains(">025<", salesLines);
        Assert.Contains("4001-I001", salesLines);
        Assert.Contains("4001-R001", salesLines);
        Assert.Contains(">006<", salesLines);
        Assert.Contains("IG123", salesLines);
        Assert.Contains("6P00-0000", purchaseLines);
        Assert.Contains("6P00-1000", purchaseLines);
        Assert.Contains("6T00-1000", purchaseLines);
        Assert.Contains("6R00-0000", purchaseLines);
    }

    [Fact]
    public void Dealer_purchase_invoice_export_keeps_fee_lines_and_line_source_references()
    {
        var vehicle = new Vehicle
        {
            PlateNumber = "CARRO261",
            Make = "Perodua",
            Model = "Axia",
            Year = 2022,
            PurchasePrice = 50_000m,
            ModifiedPurchasePrice = 48_000m,
            PurchaseSource = VehiclePurchaseSource.Carro,
            IntakeDate = new DateOnly(2026, 9, 1),
            OwnerId = Guid.NewGuid()
        };
        var owner = new Owner { Id = vehicle.OwnerId!.Value, Name = "Owner Snapshot", Phone = "0123456789" };
        var supplier = new Supplier { CompanyName = "Carro Motors", Phone = "03-12345678" };
        var draft = OwnerPurchaseInvoiceFactory.CreateInitial(
            vehicle with { DealerProcessingFee = 120m, DealerTrailerFee = 80m, DealerParkingFee = 40m, DealerLateCharge = 20m, DealerDiscount = 10m },
            owner,
            supplier,
            "YSH-PINV-2026-000103",
            vehicle.IntakeDate,
            "boss",
            DateTime.UtcNow,
            supplierInvoiceNumber: "IV-123",
            supplierInvoiceDate: new DateOnly(2026, 9, 2),
            discountVoucherReference: "DISC-10");
        var snapshot = draft.Revision with
        {
            Lines = draft.Lines.Select(line => line.LineType == PurchaseInvoiceLineType.LatePaymentCharge
                ? line with { SupplierInvoiceNumber = "LATE-456 (1)" }
                : line).ToList()
        };
        var invoice = draft.Invoice with
        {
            AccountingStatus = AccountingConfirmationStatus.FinanceConfirmed,
            CurrentRevision = snapshot,
            Lines = OwnerPurchaseInvoiceFactory.ToCurrentLines(snapshot)
        };

        using var archive = new ZipArchive(new MemoryStream(AutoCountExcel.Export(Input([vehicle]) with { Owners = [owner], Suppliers = [supplier], PurchaseInvoices = [invoice] })), ZipArchiveMode.Read);
        var lines = Rows(archive, "Purchases");
        Assert.Equal(new[] { "CARRO261", "PROCESS (PURCHASE)", "TRANSPORT", "PROCESS (PURCHASE)", "PARKING" }, lines.Select(line => line["ItemCode"]));
        Assert.Equal(new[] { "6P00-0000", "6P00-1000", "6T00-0000", "6P00-1000", "6T00-1000" }, lines.Select(line => line["AccountCode"]));
        Assert.Equal(new[] { "47990", "120", "80", "20", "40" }, lines.Select(line => line["Amount"]));
        Assert.Equal(new[] { "48000", "120", "80", "20", "40" }, lines.Select(line => line["UnitPrice"]));
        Assert.Equal(new[] { "10", "0", "0", "0", "0" }, lines.Select(line => line["Discount"]));
        Assert.All(lines, line =>
        {
            Assert.Equal(line["LineType"] == "LatePaymentCharge" ? "LATE-456 (1)" : "IV-123", line["SupplierInvoiceNumber"]);
            Assert.Equal("2026-09-02", line["SupplierInvoiceDate"]);
            Assert.Equal("DISC-10", line["DiscountVoucherReference"]);
        });
        var document = Assert.Single(Rows(archive, "PasteGuide"), row => row["SourceId"] == invoice.Id.ToString());
        var nativeRows = NativeRows(archive, document["Sheet"]);
        var header = nativeRows.FindIndex(row => row.Count > 2 && row[0] == "ItemCode");
        var furtherDescription = nativeRows[header].IndexOf("FurtherDescription");
        Assert.Equal(new[] { "IV-123", "IV-123", "IV-123", "LATE-456 (1)", "IV-123" },
            nativeRows.Skip(header + 1).Select(row => row[furtherDescription]));
        Assert.Equal("48250", Assert.Single(Rows(archive, "PurchaseInvoices"))["LineTotal"]);
    }

    [Fact]
    public void Sales_export_matches_video_lines_and_retains_issued_customer_snapshot()
    {
        var vehicle = new Vehicle { PlateNumber = "TEST100", Make = "Test", Model = "Car", Year = 2020, CustomerId = Guid.NewGuid() };
        var customer = new Customer { Id = vehicle.CustomerId!.Value, Name = "Changed Buyer", Address = "Changed address" };
        var invoice = new FinanceInvoice
        {
            CustomerId = customer.Id, CustomerName = "Issued Buyer", CustomerAddress = "Issued address",
            CustomerPhone = "Test phone", CustomerTinNumber = "TEST-TIN", VehicleId = vehicle.Id,
            VehiclePlateNumber = vehicle.PlateNumber, VehicleDescription = "Test Car 2020", InvoiceNumber = "TEST-SALE-1",
            InvoiceDate = new DateOnly(2026, 9, 22), SalesPrice = 56_820.35m, InsurancePaidOnBehalfAmount = 2_089.65m,
            RoadTaxPaidOnBehalfAmount = 90m, Amount = 59_000m, SalesAgentName = "Test agent", LoanBankReference = "Test bank"
        };
        using var archive = new ZipArchive(new MemoryStream(AutoCountExcel.Export(Input([vehicle], [customer]) with { FinanceInvoices = [invoice] })), ZipArchiveMode.Read);

        var header = Assert.Single(Rows(archive, "SalesInvoices"));
        Assert.Equal("Issued address", header["CustomerAddress"]);
        Assert.Equal("Test agent", header["SalesAgent"]);
        Assert.Equal("Test bank", header["LoanBankReference"]);
        Assert.Equal("59000", header["LineTotal"]);
        Assert.Equal("0", header["Difference"]);
        Assert.Equal("", header["DebtorCode"]);
        var lines = Rows(archive, "SalesLines");
        Assert.Equal(3, lines.Count);
        Assert.Equal(new[] { "5S00-0000", "4001-I001", "4001-R001" }, lines.Select(line => line["AccountCode"]));
        Assert.Equal(new[] { "025", "006", "006" }, lines.Select(line => line["ClassificationCode"]));
        Assert.All(lines, line => { Assert.Equal("1", line["Quantity"]); Assert.Equal("UNIT", line["UOM"]); Assert.Equal(line["Amount"], line["UnitPrice"]); Assert.Equal("", line["TaxCode"]); });
        Assert.Contains("Test Car 2020", lines[0]["Description"]);
        Assert.Equal(59_000m, lines.Sum(line => decimal.Parse(line["Amount"], System.Globalization.CultureInfo.InvariantCulture)));

        var document = Assert.Single(Rows(archive, "PasteGuide"), row => row["SourceId"] == invoice.Id.ToString());
        Assert.Equal("A1:AG43", document["CopyRange"]);
        var native = NativeRows(archive, document["Sheet"]);
        var columns = native.FindIndex(row => row.Count > 2 && row[0] == "ItemCode");
        Assert.DoesNotContain("Classification", native[columns]);
        Assert.Equal("", native.Single(row => row.Count == 2 && row[0] == "ShipInfo")[1]);

        Assert.Equal("025", document["VehicleClassification"]);
        Assert.Equal("SalesLines!K2:K4", document["SalesClassificationRange"]);
    }

    [Fact]
    public void Sales_export_flags_approved_price_variance_without_inventing_a_balancing_line()
    {
        var invoice = new FinanceInvoice { InvoiceNumber = "TEST-VARIANCE", SalesPrice = 500m, Amount = 450m };
        using var archive = new ZipArchive(new MemoryStream(AutoCountExcel.Export(Input() with { FinanceInvoices = [invoice] })), ZipArchiveMode.Read);
        var header = Assert.Single(Rows(archive, "SalesInvoices"));
        Assert.Equal("500", header["LineTotal"]);
        Assert.Equal("-50", header["Difference"]);
        Assert.Equal("TotalsMismatch", header["ReviewStatus"]);
        Assert.Contains("do not post", header["Remark"]);
        Assert.Single(Rows(archive, "SalesLines"));
    }

    [Fact]
    public void Repair_supplier_invoice_exports_refurbishment_line_and_known_creditor()
    {
        var vehicle = new Vehicle { PlateNumber = "TEST200", IntakeDate = new DateOnly(2026, 7, 1) };
        var supplier = new Supplier { CompanyName = "Test Workshop", AutoCountCreditorCode = "TEST-CREDITOR" };
        var invoice = new SupplierInvoice { VehicleId = vehicle.Id, SupplierId = supplier.Id, SupplierName = supplier.CompanyName, InvoiceNumber = "TEST-REPAIR-1", InvoiceDate = new DateOnly(2026, 9, 21), Amount = 190m };
        using var archive = new ZipArchive(new MemoryStream(AutoCountExcel.Export(Input([vehicle]) with { Suppliers = [supplier], SupplierInvoices = [invoice] })), ZipArchiveMode.Read);
        var line = Assert.Single(Rows(archive, "Purchases"));
        Assert.Equal("REFURBISHMENT", line["ItemCode"]);
        Assert.Equal("6R00-0000", line["AccountCode"]);
        Assert.Equal("TEST-CREDITOR", line["SupplierCreditorCode"]);
        Assert.Equal("1", line["Quantity"]);
        Assert.Equal("190", line["UnitPrice"]);
        Assert.Equal("UNIT", line["UOM"]);
        Assert.Equal("", line["SupplierDONumber"]);
        Assert.Equal("2026-09-21", line["InvoiceDate"]);
    }

    [Fact]
    public void Unmatched_repair_review_uses_its_start_date_instead_of_vehicle_intake()
    {
        var vehicle = new Vehicle { PlateNumber = "TEST300", IntakeDate = new DateOnly(2026, 7, 1) };
        var repair = new RepairJob { VehicleId = vehicle.Id, StartedOn = new DateOnly(2026, 9, 21), Cost = 190m };
        using var archive = new ZipArchive(new MemoryStream(AutoCountExcel.Export(Input([vehicle]) with { Repairs = [repair], From = new DateOnly(2026, 9, 1), To = new DateOnly(2026, 9, 30) })), ZipArchiveMode.Read);
        var row = Assert.Single(Rows(archive, "Expenses"));
        Assert.Equal("2026-09-21", row["EffectiveDate"]);
        Assert.Equal("ReviewOnly", row["AccountingTreatment"]);
        Assert.Contains("do not post", row["Remark"]);
    }

    internal static IReadOnlyList<Dictionary<string, string>> Rows(ZipArchive archive, string sheetName)
    {
        XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        var sheets = XDocument.Parse(Read(archive, "xl/workbook.xml")).Descendants(ns + "sheet").ToList();
        var index = sheets.FindIndex(sheet => (string?)sheet.Attribute("name") == sheetName);
        Assert.True(index >= 0, $"Missing worksheet {sheetName}");
        var rows = XDocument.Parse(Read(archive, $"xl/worksheets/sheet{index + 1}.xml")).Descendants(ns + "row").ToList();
        var headers = rows[0].Elements(ns + "c").Select(cell => cell.Value).ToList();
        return rows.Skip(1).Select(row =>
        {
            var cells = row.Elements(ns + "c").ToList();
            Assert.Equal(headers.Count, cells.Count);
            return headers.Select((header, i) => (header, value: cells[i].Value)).ToDictionary(pair => pair.header, pair => pair.value);
        }).ToList();
    }

    [Fact]
    public void Confirmed_repair_receipt_uses_invoice_period_and_does_not_duplicate_operational_cost()
    {
        var input = RepairInput() with { From = new DateOnly(2026, 9, 1), To = new DateOnly(2026, 9, 30) };
        using var archive = new ZipArchive(new MemoryStream(AutoCountExcel.Export(input)), ZipArchiveMode.Read);
        var lines = Rows(archive, "Purchases");
        Assert.Equal(2, lines.Count);
        Assert.Equal(new[] { "2", "3" }, lines.Select(line => line["Quantity"]));
        Assert.Equal(new[] { "50", "30" }, lines.Select(line => line["UnitPrice"]));
        Assert.Equal(new[] { "100", "90" }, lines.Select(line => line["Amount"]));
        Assert.All(lines, line =>
        {
            Assert.Equal("6R00-0000", line["AccountCode"]);
            Assert.Equal("REFURBISHMENT", line["ItemCode"]);
            Assert.Equal("2026-09-21", line["InvoiceDate"]);
            Assert.Equal(input.SupplierInvoices[0].Id.ToString(), line["InvoiceSourceId"]);
            Assert.Equal(input.RepairReceipts![0].Id.ToString(), line["ReceiptId"]);
        });
        Assert.Empty(Rows(archive, "Expenses"));
        Assert.Contains(input.Vehicles[0].PlateNumber, Assert.Single(Rows(archive, "Vehicles"))["CarPlate"]);
        var header = Assert.Single(Rows(archive, "PurchaseInvoices"));
        Assert.Equal("190", header["LineTotal"]);
        Assert.Equal("0", header["Difference"]);
        Assert.All(Rows(archive, "RepairReceiptReview"), row => Assert.Equal("ReferenceOnly", row["AccountingTreatment"]));

        using var july = new ZipArchive(new MemoryStream(AutoCountExcel.Export(input with { From = new DateOnly(2026, 7, 1), To = new DateOnly(2026, 7, 31) })), ZipArchiveMode.Read);
        Assert.Empty(Rows(july, "Purchases"));
        Assert.Empty(Rows(july, "Expenses"));
        Assert.Empty(Rows(july, "RepairReceiptReview"));
    }

    [Theory]
    [InlineData("different supplier")]
    [InlineData("different vehicle")]
    [InlineData("missing reference")]
    [InlineData("duplicate receipt")]
    [InlineData("duplicate invoice")]
    public void Ambiguous_or_incomplete_receipt_links_remain_review_only(string scenario)
    {
        var input = RepairInput();
        var receipt = input.RepairReceipts![0];
        input = scenario switch
        {
            "different supplier" => input with { RepairReceipts = [receipt with { SupplierName = "Another supplier" }] },
            "different vehicle" => input with { Repairs = [input.Repairs[0] with { VehicleId = Guid.NewGuid() }] },
            "missing reference" => input with { RepairReceipts = [receipt with { InvoiceNumber = "" }] },
            "duplicate receipt" => input with { RepairReceipts = [receipt, receipt with { Id = Guid.NewGuid(), DocumentId = Guid.NewGuid() }] },
            "duplicate invoice" => input with { SupplierInvoices = [input.SupplierInvoices[0], input.SupplierInvoices[0] with { Id = Guid.NewGuid() }] },
            _ => throw new InvalidOperationException()
        };
        using var archive = new ZipArchive(new MemoryStream(AutoCountExcel.Export(input)), ZipArchiveMode.Read);
        Assert.All(Rows(archive, "Purchases"), row =>
        {
            Assert.Equal("", row["ReceiptId"]);
            Assert.Contains("No unique confirmed receipt link", row["Remark"]);
        });
        Assert.Equal("ReviewOnly", Assert.Single(Rows(archive, "Expenses"))["AccountingTreatment"]);
        Assert.All(Rows(archive, "RepairReceiptReview"), row => Assert.Equal("Unresolved", row["LinkStatus"]));
    }

    [Fact]
    public void Receipt_line_total_mismatch_and_missing_line_fields_are_visible_without_invented_values()
    {
        var input = RepairInput();
        var item = input.RepairReceiptItems![0] with { Amount = 189m, Quantity = "1,5", Unit = null, UnitPrice = null };
        input = input with { RepairReceiptItems = [item] };
        using var archive = new ZipArchive(new MemoryStream(AutoCountExcel.Export(input)), ZipArchiveMode.Read);
        var header = Assert.Single(Rows(archive, "PurchaseInvoices"));
        Assert.Equal("189", header["LineTotal"]);
        Assert.Equal("1", header["Difference"]);
        Assert.Equal("TotalsMismatch", header["ReviewStatus"]);
        var line = Assert.Single(Rows(archive, "Purchases"));
        Assert.Equal("1,5", line["Quantity"]);
        Assert.Equal("", line["UnitPrice"]);
        Assert.Equal("", line["UOM"]);
        Assert.Contains("non-numeric receipt quantity", line["Remark"]);
    }

    [Fact]
    public void Receipt_unit_price_keeps_source_precision_and_flags_unrepresented_discount()
    {
        var input = RepairInput();
        var item = input.RepairReceiptItems![0] with { Amount = 24.69m, Quantity = "2", UnitPrice = 12.345m };
        input = input with { RepairReceiptItems = [item], SupplierInvoices = [input.SupplierInvoices[0] with { Amount = 24.69m }], RepairReceipts = [input.RepairReceipts![0] with { TotalAmount = 24.69m }] };
        using var archive = new ZipArchive(new MemoryStream(AutoCountExcel.Export(input)), ZipArchiveMode.Read);
        Assert.Equal("12.345", Assert.Single(Rows(archive, "Purchases"))["UnitPrice"]);
        using var mismatch = new ZipArchive(new MemoryStream(AutoCountExcel.Export(input with { RepairReceiptItems = [item with { Amount = 24m }] })), ZipArchiveMode.Read);
        Assert.Contains("review any discount or rounding", Assert.Single(Rows(mismatch, "Purchases"))["Remark"]);
    }

    [Fact]
    public void Purchase_headers_keep_seller_snapshot_and_classified_item_codes()
    {
        var vehicle = new Vehicle { PlateNumber = "TEST400", Make = "Current", Model = "Model", Year = 2021 };
        var owner = new Owner { Name = "Changed owner", Address = "Changed address" };
        var invoice = new PurchaseInvoice
        {
            VehicleId = vehicle.Id, OwnerId = owner.Id, SourceType = PurchaseInvoiceSourceType.OwnerAcquisition,
            InvoiceNumber = "TEST-PURCHASE", InvoiceDate = new DateOnly(2026, 9, 23), Amount = 4m,
            CurrentRevision = new PurchaseInvoiceRevision { SellerName = "Issued seller", SellerAddress = "Issued address", SellerTinNumber = "TEST-OWNER-TIN", VehiclePlateNumber = "ISSUED400", VehicleDescription = "Issued Make Model 2019" },
            Lines =
            [
                new PurchaseInvoiceLine { LineType = PurchaseInvoiceLineType.VehiclePurchase, Amount = 1m },
                new PurchaseInvoiceLine { LineType = PurchaseInvoiceLineType.PurchaseProcessing, Amount = 1m },
                new PurchaseInvoiceLine { LineType = PurchaseInvoiceLineType.Parking, Amount = 1m },
                new PurchaseInvoiceLine { LineType = PurchaseInvoiceLineType.Refurbishment, Amount = 1m }
            ]
        };
        using var archive = new ZipArchive(new MemoryStream(AutoCountExcel.Export(Input([vehicle]) with { Owners = [owner], PurchaseInvoices = [invoice] })), ZipArchiveMode.Read);
        var header = Assert.Single(Rows(archive, "PurchaseInvoices"));
        Assert.Equal("Issued seller", header["CreditorName"]);
        Assert.Equal("Issued address", header["Address"]);
        Assert.Equal("Issued Make Model 2019", header["VehicleDescription"]);
        Assert.Equal("", header["CreditorCode"]);
        Assert.Equal("0", header["Difference"]);
        Assert.Equal(owner.Id.ToString(), Assert.Single(Rows(archive, "Owners"))["SourceId"]);
        Assert.Equal(new[] { "ISSUED400", "PROCESS (PURCHASE)", "PARKING", "REFURBISHMENT" }, Rows(archive, "Purchases").Select(row => row["ItemCode"]));
        var guide = Assert.Single(Rows(archive, "PasteGuide"), row => row["SourceId"] != "");
        var clipboard = NativeRows(archive, guide["Sheet"]);
        Assert.Equal("ISSUED400", clipboard.Single(row => row.Count == 2 && row[0] == "Description")[1]);
        Assert.Equal("Issued Make Model 2019", clipboard.Single(row => row.Count == 2 && row[0] == "ShipInfo")[1]);
        Assert.Equal("C.O.D.", clipboard.Single(row => row.Count == 2 && row[0] == "DisplayTerm")[1]);
    }

    [Fact]
    public void Undated_invoice_and_inactive_creditor_are_explicitly_blocked_in_review()
    {
        var input = RepairInput();
        input = input with { SupplierInvoices = [input.SupplierInvoices[0] with { InvoiceDate = null }], Suppliers = [input.Suppliers![0] with { Status = SupplierStatus.Inactive }] };
        using var archive = new ZipArchive(new MemoryStream(AutoCountExcel.Export(input)), ZipArchiveMode.Read);
        var header = Assert.Single(Rows(archive, "PurchaseInvoices"));
        Assert.Equal("", header["InvoiceDate"]);
        Assert.Contains("Missing supplier invoice date; do not post", header["Remark"]);
        Assert.Contains("Inactive supplier; do not import", header["Remark"]);
    }

    [Fact]
    public void Export_preserves_sheet_order_and_numeric_cells_without_converting_account_identifiers()
    {
        var input = RepairInput();
        using var archive = new ZipArchive(new MemoryStream(AutoCountExcel.Export(input)), ZipArchiveMode.Read);
        XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        var names = XDocument.Parse(Read(archive, "xl/workbook.xml")).Descendants(ns + "sheet").Select(sheet => (string)sheet.Attribute("name")!).ToList();
        Assert.Equal(new[] { "Manifest", "Customers", "Vehicles", "Purchases", "Payments", "Expenses", "SalesInvoices", "Collections", "Suppliers", "Owners", "SalesLines", "DeliveryCharges" }, names.Take(12));
        foreach (var name in names.Take(16)) _ = Rows(archive, name);
        var stock = Assert.Single(Rows(archive, "StockItems"));
        Assert.Equal("MV", stock["SuggestedItemGroup"]);
        Assert.Equal("FIFO", stock["SuggestedCostingMethod"]);
        Assert.Equal("025", stock["ClassificationCode"]);
        var cells = XDocument.Parse(Read(archive, "xl/worksheets/sheet4.xml")).Descendants(ns + "row").ToList();
        var headers = cells[0].Elements(ns + "c").Select(cell => cell.Value).ToList();
        var data = cells[1].Elements(ns + "c").ToList();
        Assert.Equal("n", (string?)data[headers.IndexOf("Quantity")].Attribute("t"));
        Assert.Equal("n", (string?)data[headers.IndexOf("UnitPrice")].Attribute("t"));
        Assert.Equal("inlineStr", (string?)data[headers.IndexOf("SupplierCreditorCode")].Attribute("t"));
        Assert.Equal("inlineStr", (string?)data[headers.IndexOf("AccountCode")].Attribute("t"));
    }

    [Fact]
    public void Empty_period_and_repeat_generation_keep_review_data_consistent()
    {
        var input = RepairInput() with { From = new DateOnly(2026, 1, 1), To = new DateOnly(2026, 1, 31) };
        using var empty = new ZipArchive(new MemoryStream(AutoCountExcel.Export(input)), ZipArchiveMode.Read);
        Assert.Empty(Rows(empty, "Purchases"));
        Assert.Empty(Rows(empty, "PurchaseInvoices"));
        Assert.Empty(Rows(empty, "Expenses"));
        Assert.Empty(Rows(empty, "RepairReceiptReview"));
        using var first = new ZipArchive(new MemoryStream(AutoCountExcel.Export(input with { From = null, To = null })), ZipArchiveMode.Read);
        using var second = new ZipArchive(new MemoryStream(AutoCountExcel.Export(input with { From = null, To = null })), ZipArchiveMode.Read);
        Assert.Equal(Read(first, "xl/worksheets/sheet4.xml"), Read(second, "xl/worksheets/sheet4.xml"));
    }

    [Fact]
    public void Rejected_repair_never_exports_a_payable_purchase_even_with_ambiguous_receipts()
    {
        var input = RepairInput();
        input = input with { Repairs = [input.Repairs[0] with { ApprovalStatus = RepairApprovalStatus.Rejected }], RepairReceipts = [input.RepairReceipts![0], input.RepairReceipts[0] with { Id = Guid.NewGuid() }] };
        using var archive = new ZipArchive(new MemoryStream(AutoCountExcel.Export(input)), ZipArchiveMode.Read);
        Assert.Empty(Rows(archive, "Purchases"));
        Assert.Empty(Rows(archive, "Expenses"));
        Assert.Empty(Rows(archive, "PurchaseInvoices"));
    }

    private static AutoCountExportInput RepairInput()
    {
        var vehicle = new Vehicle { PlateNumber = "TEST500", IntakeDate = new DateOnly(2026, 7, 1) };
        var supplier = new Supplier { CompanyName = "Test workshop", AutoCountCreditorCode = "001-TEST" };
        var invoice = new SupplierInvoice { VehicleId = vehicle.Id, SupplierId = supplier.Id, SupplierName = supplier.CompanyName, InvoiceNumber = "TEST-REPAIR", InvoiceDate = new DateOnly(2026, 9, 21), Amount = 190m };
        var repair = new RepairJob { VehicleId = vehicle.Id, Cost = 190m, StartedOn = new DateOnly(2026, 10, 1) };
        var receipt = new RepairReceipt { RepairJobId = repair.Id, DocumentId = Guid.NewGuid(), SupplierName = " Test WORKSHOP ", InvoiceNumber = " test-repair ", TotalAmount = 190m };
        return Input([vehicle]) with
        {
            Suppliers = [supplier], SupplierInvoices = [invoice], Repairs = [repair], RepairReceipts = [receipt],
            RepairReceiptItems =
            [
                new RepairReceiptItem { RepairReceiptId = receipt.Id, Description = "Test part", Quantity = "2", Unit = "UNIT", UnitPrice = 50m, Amount = 100m, SortOrder = 0 },
                new RepairReceiptItem { RepairReceiptId = receipt.Id, Description = "Test labour", Quantity = "3", Unit = "UNIT", UnitPrice = 30m, Amount = 90m, SortOrder = 1 }
            ]
        };
    }

    [Fact]
    public void Partially_invoiced_repair_keeps_its_operational_cost_difference_for_review()
    {
        var input = RepairInput();
        var repair = input.Repairs[0] with { Cost = 1000m };
        var invoice = input.SupplierInvoices[0] with { Amount = 600m };
        input = input with { Repairs = [repair], SupplierInvoices = [invoice], RepairReceipts = [input.RepairReceipts![0] with { TotalAmount = 600m }], RepairReceiptItems = [input.RepairReceiptItems![0] with { Quantity = "1", UnitPrice = 600m, Amount = 600m }] };
        using var archive = new ZipArchive(new MemoryStream(AutoCountExcel.Export(input)), ZipArchiveMode.Read);
        var expense = Assert.Single(Rows(archive, "Expenses"));
        Assert.Equal("1000", expense["Amount"]);
        Assert.Equal("ReviewOnly", expense["AccountingTreatment"]);
        Assert.Contains("invoice total 600.00; cost difference 400.00", expense["Remark"]);
        Assert.Equal("600", Assert.Single(Rows(archive, "Purchases"))["Amount"]);
    }

    [Fact]
    public void Multiple_unique_invoices_can_represent_one_repair_cost_without_duplicate_expense()
    {
        var input = RepairInput();
        var secondInvoice = input.SupplierInvoices[0] with { Id = Guid.NewGuid(), InvoiceNumber = "TEST-REPAIR-2", Amount = 810m };
        var secondReceipt = input.RepairReceipts![0] with { Id = Guid.NewGuid(), InvoiceNumber = secondInvoice.InvoiceNumber, TotalAmount = secondInvoice.Amount };
        input = input with
        {
            Repairs = [input.Repairs[0] with { Cost = 1000m }],
            SupplierInvoices = [input.SupplierInvoices[0], secondInvoice],
            RepairReceipts = [input.RepairReceipts[0], secondReceipt],
            RepairReceiptItems = [..input.RepairReceiptItems!, new RepairReceiptItem { RepairReceiptId = secondReceipt.Id, Amount = 810m, Quantity = "1", Unit = "UNIT", UnitPrice = 810m, Description = "Test additional work" }]
        };
        using var archive = new ZipArchive(new MemoryStream(AutoCountExcel.Export(input)), ZipArchiveMode.Read);
        Assert.Empty(Rows(archive, "Expenses"));
        Assert.Equal(1000m, Rows(archive, "Purchases").Sum(line => decimal.Parse(line["Amount"], System.Globalization.CultureInfo.InvariantCulture)));
    }

    [Fact]
    public void Supplier_master_edits_are_not_presented_as_historical_invoice_contact_facts()
    {
        var input = RepairInput();
        input = input with { Suppliers = [input.Suppliers![0] with { CompanyName = "Changed master", Address = "Changed address", Phone = "Changed phone", TinNumber = "CHANGED-TIN" }] };
        using var archive = new ZipArchive(new MemoryStream(AutoCountExcel.Export(input)), ZipArchiveMode.Read);
        var header = Assert.Single(Rows(archive, "PurchaseInvoices"));
        Assert.Equal("Test workshop", header["CreditorName"]);
        Assert.Equal("", header["Address"]);
        Assert.Equal("", header["Phone"]);
        Assert.Equal("", header["TinNumber"]);
        Assert.Equal("Changed address", header["CurrentSupplierAddress"]);
        Assert.Contains("current master references only", header["Remark"]);
    }

    [Fact]
    public void Receipt_link_normalization_matches_existing_whitespace_rules_and_detects_collisions()
    {
        var input = RepairInput();
        input = input with { RepairReceipts = [input.RepairReceipts![0] with { SupplierName = "Test  Workshop", InvoiceNumber = " TEST-REPAIR " }] };
        using var matched = new ZipArchive(new MemoryStream(AutoCountExcel.Export(input)), ZipArchiveMode.Read);
        Assert.All(Rows(matched, "Purchases"), row => Assert.NotEqual("", row["ReceiptId"]));
        using var collision = new ZipArchive(new MemoryStream(AutoCountExcel.Export(input with
        {
            SupplierInvoices = [input.SupplierInvoices[0], input.SupplierInvoices[0] with { Id = Guid.NewGuid(), SupplierName = "Test  Workshop" }]
        })), ZipArchiveMode.Read);
        Assert.All(Rows(collision, "Purchases"), row => Assert.Equal("", row["ReceiptId"]));
        Assert.Equal("ReviewOnly", Assert.Single(Rows(collision, "Expenses"))["AccountingTreatment"]);
    }

    [Fact]
    public void Native_purchase_documents_keep_invoice_identity_and_receipt_money_separate()
    {
        var input = RepairInput();
        var second = input.SupplierInvoices[0] with { Id = Guid.NewGuid(), InvoiceNumber = "SECOND-REPAIR", Amount = 810m };
        input = input with { SupplierInvoices = [input.SupplierInvoices[0], second] };
        using var archive = new ZipArchive(new MemoryStream(AutoCountExcel.Export(input)), ZipArchiveMode.Read);
        var guide = Rows(archive, "PasteGuide").Where(row => row["SourceId"] != "").ToList();
        Assert.Equal(2, guide.Count);
        var first = NativeRows(archive, guide.Single(row => row["InvoiceNumber"] == "TEST-REPAIR")["Sheet"]);
        Assert.Equal("TEST-REPAIR", guide.Single(row => row["InvoiceNumber"] == "TEST-REPAIR")["SupplierInvoiceNumber"]);
        Assert.Equal("", first.Single(row => row.Count == 2 && row[0] == "RefDocNo")[1]);
        Assert.Equal("", first.Single(row => row.Count == 2 && row[0] == "DisplayTerm")[1]);
        Assert.Equal(input.Vehicles.Single().PlateNumber, first.Single(row => row.Count == 2 && row[0] == "Description")[1]);
        Assert.Equal("001-TEST", first.Single(row => row.Count == 2 && row[0] == "CreditorCode")[1]);
        Assert.Equal("21/09/2026", first.Single(row => row.Count == 2 && row[0] == "Date")[1]);
        Assert.Equal("<<New>>", first.Single(row => row.Count == 2 && row[0] == "DocNo")[1]);
        var detailIndex = first.FindIndex(row => row.Count > 2 && row[0] == "ItemCode");
        var columns = first[detailIndex];
        var details = first.Skip(detailIndex + 1).ToList();
        Assert.Equal(2, details.Count);
        Assert.Equal("2", details[0][columns.IndexOf("Qty")]);
        Assert.Equal("50", details[0][columns.IndexOf("UnitPrice")]);
        Assert.Equal("UNIT", details[0][columns.IndexOf("UOM")]);
        Assert.All(details, row => Assert.Equal("6R00-0000", row[columns.IndexOf("AccNo")]));
        Assert.Equal(190m, details.Sum(row => decimal.Parse(row[columns.IndexOf("SubTotal")], System.Globalization.CultureInfo.InvariantCulture)));
        var other = NativeRows(archive, guide.Single(row => row["InvoiceNumber"] == "SECOND-REPAIR")["Sheet"]);
        var otherHeader = other.FindIndex(row => row.Count > 2 && row[0] == "ItemCode");
        Assert.Equal("810", Assert.Single(other.Skip(otherHeader + 1))[other[otherHeader].IndexOf("SubTotal")]);
    }

    [Fact]
    public void Multi_vehicle_repair_receipt_exports_each_plate_and_only_its_share_of_the_original()
    {
        var input = RepairInput();
        const string original = "LK-690";
        var source = Guid.NewGuid();
        var first = input.SupplierInvoices.Single() with { OriginalInvoiceNumber = original, SourceRepairReceiptId = source, InvoiceNumber = original + " (1)", PlateNumberOnInvoice = "TEST 500" };
        var otherCar = input.Vehicles.Single() with { Id = Guid.NewGuid(), PlateNumber = "TEST501" };
        var second = first with { Id = Guid.NewGuid(), VehicleId = otherCar.Id, InvoiceNumber = original + " (2)", Amount = 110m, PlateNumberOnInvoice = otherCar.PlateNumber };
        var otherJob = input.Repairs.Single() with { Id = Guid.NewGuid(), VehicleId = otherCar.Id, Cost = second.Amount };
        var firstReceipt = input.RepairReceipts!.Single() with { InvoiceNumber = first.InvoiceNumber, SourceRepairReceiptId = source };
        var secondReceipt = firstReceipt with { Id = Guid.NewGuid(), RepairJobId = otherJob.Id, InvoiceNumber = second.InvoiceNumber, TotalAmount = second.Amount };
        input = input with {
            Vehicles = [..input.Vehicles, otherCar], Repairs = [..input.Repairs, otherJob],
            RepairReceipts = [firstReceipt, secondReceipt], SupplierInvoices = [first, second]
        };

        using var archive = new ZipArchive(new MemoryStream(AutoCountExcel.Export(input)), ZipArchiveMode.Read);
        var guide = Rows(archive, "PasteGuide").Where(row => row["SourceId"] != "").ToDictionary(row => row["CarPlate"]);
        Assert.Equal(2, guide.Count);
        Assert.Empty(Rows(archive, "Expenses"));
        foreach (var pair in new[] { (Plate: "TEST500", Invoice: first), (Plate: "TEST501", Invoice: second) })
        {
            var entry = guide[pair.Plate];
            Assert.Equal(pair.Invoice.InvoiceNumber, entry["SupplierInvoiceNumber"]);
            Assert.Equal("ReviewRequired", entry["ReviewStatus"]);
            var sheet = NativeRows(archive, entry["Sheet"]);
            Assert.Equal(pair.Plate, sheet.Single(row => row.Count == 2 && row[0] == "Description")[1]);
            Assert.Equal(pair.Plate, sheet.Single(row => row.Count == 2 && row[0] == "Remark3")[1]);
            Assert.Equal(original, sheet.Single(row => row.Count == 2 && row[0] == "Remark4")[1]);
            var header = sheet.FindIndex(row => row.Count > 2 && row[0] == "ItemCode");
            var columns = sheet[header];
            var lines = sheet.Skip(header + 1).ToArray();
            Assert.Equal(pair.Invoice.Amount, lines.Sum(row => decimal.Parse(row[columns.IndexOf("SubTotal")], System.Globalization.CultureInfo.InvariantCulture)));
            var line = Assert.Single(lines);
            Assert.Equal($"REFURBISHMENT COST-{pair.Plate}", line[columns.IndexOf("Description")]);
            Assert.Equal("1", line[columns.IndexOf("Qty")]);
        }
        var review = Rows(archive, "RepairReceiptReview").Where(row => row["CarPlate"] == "TEST500").ToList();
        Assert.Equal(new[] { "Test part", "Test labour" }, review.Select(row => row["Description"]));
    }

    [Fact]
    public void Native_sales_preserves_all_signed_charge_lines_and_text_account_codes()
    {
        var vehicle = new Vehicle { PlateNumber = "PASTE100" };
        var invoice = new FinanceInvoice { VehicleId = vehicle.Id, InvoiceNumber = "TEST-SALE", InvoiceDate = new DateOnly(2026, 9, 22), SalesPrice = 50000m, NcdAmount = 100m, InsurancePaidOnBehalfAmount = 1000m, Amount = 50900m, VehiclePlateNumber = "ISSUED100", SalesAgentName = "Verified Agent Code", LoanBankName = "Synthetic lender", LoanBankReference = "APPROVAL-123", VehicleDescription = "Test\ncar\tdescription" };
        using var archive = new ZipArchive(new MemoryStream(AutoCountExcel.Export(Input([vehicle]) with { FinanceInvoices = [invoice] })), ZipArchiveMode.Read);
        var document = Assert.Single(Rows(archive, "PasteGuide"), row => row["SourceId"] != "");
        var rows = NativeRows(archive, document["Sheet"]);
        var headerIndex = rows.FindIndex(row => row.Count > 2 && row[0] == "ItemCode");
        var columns = rows[headerIndex];
        var details = rows.Skip(headerIndex + 1).ToList();
        Assert.Equal(3, details.Count);
        Assert.Equal("ISSUED100", rows.Single(row => row.Count == 2 && row[0] == "Description")[1]);
        Assert.Equal("C.O.D.", rows.Single(row => row.Count == 2 && row[0] == "DisplayTerm")[1]);
        Assert.Equal("Verified Agent Code", rows.Single(row => row.Count == 2 && row[0] == "SalesAgent")[1]);
        Assert.Equal("Synthetic lender", rows.Single(row => row.Count == 2 && row[0] == "ShipInfo")[1]);
        Assert.Equal(50900m, details.Sum(row => decimal.Parse(row[columns.IndexOf("SubTotal")], System.Globalization.CultureInfo.InvariantCulture)));
        Assert.Contains(details, row => row[columns.IndexOf("SubTotal")] == "-100");
        Assert.Equal("5S00-0000", details[0][columns.IndexOf("AccNo")]);
        Assert.All(details, row => Assert.Equal("1", row[columns.IndexOf("Qty")]));
        Assert.All(details.SelectMany(row => row), value => { Assert.DoesNotContain('\t', value); Assert.DoesNotContain('\n', value); });
        XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        var sheets = XDocument.Parse(Read(archive, "xl/workbook.xml")).Descendants(ns + "sheet").ToList();
        var index = sheets.FindIndex(sheet => (string?)sheet.Attribute("name") == document["Sheet"]);
        var xmlRows = XDocument.Parse(Read(archive, $"xl/worksheets/sheet{index + 1}.xml")).Descendants(ns + "row").ToList();
        var cells = xmlRows[headerIndex + 1].Elements(ns + "c").ToList();
        Assert.Equal("n", (string?)cells[columns.IndexOf("Qty")].Attribute("t"));
        Assert.Equal("n", (string?)cells[columns.IndexOf("UnitPrice")].Attribute("t"));
        Assert.Equal("n", (string?)cells[columns.IndexOf("SubTotal")].Attribute("t"));
        Assert.Equal("inlineStr", (string?)cells[columns.IndexOf("AccNo")].Attribute("t"));
    }

    [Theory]
    [InlineData("InvoiceTotal")]
    [InlineData("ItemPrice")]
    [InlineData("ReceiptTotal")]
    public void Inconsistent_invoice_or_receipt_amount_cannot_produce_a_paste_document(string mismatch)
    {
        var input = RepairInput();
        input = mismatch switch
        {
            "InvoiceTotal" => input with { SupplierInvoices = [input.SupplierInvoices[0] with { Amount = 999m }] },
            "ReceiptTotal" => input with { RepairReceipts = [input.RepairReceipts![0] with { TotalAmount = 189m }] },
            _ => input with { RepairReceiptItems = [input.RepairReceiptItems![0] with { UnitPrice = 999m }, input.RepairReceiptItems[1]] }
        };
        using var archive = new ZipArchive(new MemoryStream(AutoCountExcel.Export(input)), ZipArchiveMode.Read);
        var document = Assert.Single(Rows(archive, "PasteGuide"), row => row["SourceId"] != "");
        Assert.Equal("BlockedForPaste", document["ReviewStatus"]);
        Assert.Equal("", document["Sheet"]);
        Assert.Equal("", document["CopyRange"]);
        Assert.NotEmpty(Rows(archive, "Purchases"));
    }

    internal static List<List<string>> NativeRows(ZipArchive archive, string name)
    {
        XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        var sheets = XDocument.Parse(Read(archive, "xl/workbook.xml")).Descendants(ns + "sheet").ToList();
        var index = sheets.FindIndex(sheet => (string?)sheet.Attribute("name") == name);
        Assert.True(index >= 0);
        return XDocument.Parse(Read(archive, $"xl/worksheets/sheet{index + 1}.xml")).Descendants(ns + "row")
            .Select(row => row.Elements(ns + "c").Select(cell => cell.Value).ToList()).ToList();
    }

    [Theory]
    [InlineData(InspectionCompany.YSHengAutomotive, 2)]
    [InlineData(InspectionCompany.YSHengAuto, 4)]
    public void Trade_in_export_balances_each_book_and_separates_posting_and_reversal_by_period(InspectionCompany purchaseBook, int lines)
    {
        var allocation = new TradeInAllocation
        {
            CollectionTransactionId = Guid.NewGuid(), Amount = 1250.50m,
            SalesAccountingBook = InspectionCompany.YSHengAutomotive, PurchaseAccountingBook = purchaseBook,
            SalesInvoiceNumber = "SALE-1", SalesPlateNumber = "NEW1", BuyerName = "Buyer",
            PurchaseInvoiceNumber = "PUR-1", AutoCountPurchaseInvoiceNumber = "PI-1", PurchaseInvoiceRevisionNumber = 2,
            TradeInPlateNumber = "OLD1", SellerName = "Seller",
            PostedAt = new DateTime(2026, 9, 30, 15, 59, 0, DateTimeKind.Utc),
            ReversedAt = new DateTime(2026, 9, 30, 16, 1, 0, DateTimeKind.Utc)
        };
        var credit = new CollectionTransaction
        {
            Id = allocation.CollectionTransactionId, TradeInAllocation = allocation, Method = CollectionMethod.TradeInCredit,
            Status = CollectionStatus.Reversed, OfficialReceiptNumber = "OR-1", ReversalReason = "Wrong agreement",
            ReceivedDate = new(2026, 9, 28), Reference = "AGR-1"
        };
        var historical = new CollectionTransaction { Method = CollectionMethod.TradeInCredit, Status = CollectionStatus.Reconciled,
            ReceivedDate = credit.ReceivedDate };
        var input = Input() with { Collections = [credit, historical] };
        var reference = $"TC-{allocation.Id:N}";
        foreach (var (date, reversal) in new[] { (new DateOnly(2026, 9, 30), false), (new DateOnly(2026, 10, 1), true) })
        {
            using var archive = new ZipArchive(new MemoryStream(AutoCountExcel.Export(input with { From = date, To = date })));
            var rows = Rows(archive, "TradeInContra");
            Assert.Equal(lines, rows.Count);
            Assert.All(rows, row =>
            {
                Assert.Equal(reference, row["ContraReference"]);
                Assert.Equal(reversal ? "Reversal" : "Posting", row["Event"]);
                Assert.Equal("SALE-1", row["SalesInvoiceNumber"]);
                Assert.Equal("PUR-1", row["PurchaseInvoiceNumber"]);
                Assert.Equal("PI-1", row["AutoCountPurchaseInvoiceNumber"]);
                Assert.Equal("NEW1", row["SalesPlate"]);
                Assert.Equal("OLD1", row["TradeInPlate"]);
                Assert.Equal("OR-1", row["CustomerReceipt"]);
                Assert.Equal(reversal ? "Wrong agreement" : "", row["ReversalReason"]);
            });
            foreach (var group in rows.GroupBy(row => row["AccountingBook"]))
            {
                Assert.Single(group, row => row["Debit"] == "1250.5");
                Assert.Single(group, row => row["Credit"] == "1250.5");
            }
            Assert.Equal("1250.5", rows.Single(row => row["AccountRole"].StartsWith("A/P"))[reversal ? "Credit" : "Debit"]);
            Assert.Equal("1250.5", rows.Single(row => row["AccountRole"].StartsWith("A/R"))[reversal ? "Debit" : "Credit"]);
            if (lines == 4)
            {
                Assert.Equal("YS Heng Automotive", rows.Single(row => row["AccountRole"] == "Intercompany receivable")["AccountingBook"]);
                Assert.Equal("YS Heng Auto", rows.Single(row => row["AccountRole"] == "Intercompany payable")["AccountingBook"]);
            }
        }
        using var earlier = new ZipArchive(new MemoryStream(AutoCountExcel.Export(input with { To = new(2026, 9, 28) })));
        Assert.Empty(Rows(earlier, "TradeInContra"));
        var history = Rows(earlier, "Collections");
        Assert.Contains(history, row => row["Remark"].Contains("Use TradeInContra"));
        Assert.Contains(history, row => row["Remark"].Contains("No posted paired offset"));
    }

    private static AutoCountExportInput Input(IReadOnlyList<Vehicle>? vehicles = null, IReadOnlyList<Customer>? customers = null, IReadOnlyList<PaymentRecord>? payments = null) =>
        new(vehicles ?? [], customers ?? [], [], [], payments ?? [], [], [], [], [], [], [], null, null, new DateTime(2026, 8, 22, 0, 0, 0, DateTimeKind.Utc));

    private static string Read(ZipArchive archive, string path)
    {
        using var stream = archive.GetEntry(path)!.Open();
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }
}
