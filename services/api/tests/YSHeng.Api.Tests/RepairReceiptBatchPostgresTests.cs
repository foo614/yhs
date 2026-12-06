using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using SkiaSharp;
using UglyToad.PdfPig.Writer;
using Xunit;
using YSHeng.Api.Data;
using YSHeng.Api.Domain;
using YSHeng.Api.Features;

namespace YSHeng.Api.Tests;

public sealed class RepairReceiptBatchPostgresTests
{
    // Exercise real transaction/lock semantics and the existing evidence, approval and payment routes.
    [RepairPostgresFact]
    public async Task Batch_receipt_allocations_preserve_one_original_and_cannot_be_posted_twice()
    {
        var config = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("WHATSAPP_TEST_POSTGRES")) { Pooling = false };
        Assert.Contains(config.Host, new[] { "127.0.0.1", "localhost" });
        Assert.Equal("whatsapp_ci", config.Database);
        var database = "repair_batch_check_" + Guid.NewGuid().ToString("N");
        await using (var connection = new NpgsqlConnection(config.ConnectionString))
        {
            await connection.OpenAsync();
            await using var create = new NpgsqlCommand($"CREATE DATABASE \"{database}\"", connection);
            await create.ExecuteNonQueryAsync();
        }
        config.Database = database;
        await using var factory = new RepairFactory(config.ConnectionString);
        using var admin = factory.CreateClient();
        using var login = await admin.PostAsJsonAsync("/api/auth/login?useCookies=true", new { email = "repair-admin@example.test", password = "Synthetic-CI-123!" });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        using var newUser = await admin.PostAsJsonAsync("/api/admin/users", new { email = "repair-worker@example.test", displayName = "Synthetic repair worker", password = "Synthetic-CI-123!", role = "Repair" });
        Assert.Equal(HttpStatusCode.Created, newUser.StatusCode);
        using var repairUser = factory.CreateClient();
        using var repairLogin = await repairUser.PostAsJsonAsync("/api/auth/login?useCookies=true", new { email = "repair-worker@example.test", password = "Synthetic-CI-123!" });
        Assert.Equal(HttpStatusCode.OK, repairLogin.StatusCode);
        using var loanSetup = await admin.PostAsJsonAsync("/api/admin/users", new { email = "receipt-loan@example.test", displayName = "Synthetic loan worker", password = "Synthetic-CI-123!", role = "Loan" });
        Assert.Equal(HttpStatusCode.Created, loanSetup.StatusCode);
        using var loanUser = factory.CreateClient();
        using var loanLogin = await loanUser.PostAsJsonAsync("/api/auth/login?useCookies=true", new { email = "receipt-loan@example.test", password = "Synthetic-CI-123!" });
        Assert.Equal(HttpStatusCode.OK, loanLogin.StatusCode);

        var supplier = new Supplier { CompanyName = "Synthetic repairs", AutoCountCreditorCode = "CR-REPAIR-TEST" };
        var secondSupplier = new Supplier { CompanyName = "Other synthetic repairs" };
        var first = new Vehicle { PlateNumber = "TST1001" };
        var second = new Vehicle { PlateNumber = "TST1002" };
        var third = new Vehicle { PlateNumber = "TST1003" };
        var historical = new SupplierInvoice { VehicleId = third.Id, SupplierName = supplier.CompanyName, InvoiceNumber = "historical", Amount = 20m };
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.AddRange(supplier, secondSupplier, first, second, third, historical);
        await db.SaveChangesAsync();
        var original = CreatePdf();
        var date = new DateOnly(2026, 11, 2);

        var split = new RepairReceiptBatchEntry("INV-2026", date, 110.01m,
            [new(first.Id, 50m, PlateNumberOnInvoice: first.PlateNumber,
                Items: [new("Recorded labour", null, 50m, 0, "1", "UNIT", 50m)]),
             new(second.Id, 60.01m)], DueDate: date.AddDays(14));
        var single = new RepairReceiptBatchEntry("SINGLE-2026", date, 70m, [new(third.Id, 70m)]);
        using var unauthorized = factory.CreateClient();
        using var denied = await Submit(unauthorized, supplier.Id, original, split);
        Assert.Equal(HttpStatusCode.Unauthorized, denied.StatusCode);

        using var failedPreviewForm = new MultipartFormDataContent();
        AddPdf(failedPreviewForm, original, "file", "fail-preview.pdf");
        using var failedPreview = await repairUser.PostAsync("/api/repairs/receipt-batch/ocr", failedPreviewForm);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, failedPreview.StatusCode);
        using var oversizedForm = new MultipartFormDataContent();
        AddPdf(oversizedForm, original, "file", "oversize-preview.pdf");
        using var oversizedPreview = await repairUser.PostAsync("/api/repairs/receipt-batch/ocr", oversizedForm);
        Assert.Equal(HttpStatusCode.OK, oversizedPreview.StatusCode);
        using (var oversized = JsonDocument.Parse(await oversizedPreview.Content.ReadAsStringAsync()))
        {
            Assert.Equal(JsonValueKind.Null, oversized.RootElement.GetProperty("ocrPreviewToken").ValueKind);
            Assert.Contains(oversized.RootElement.GetProperty("warnings").EnumerateArray(), warning => warning.GetString()!.Contains("too large"));
        }
        using var previewForm = new MultipartFormDataContent();
        AddPdf(previewForm, original, "file", "preview.pdf");
        var previewStarted = DateTime.UtcNow;
        using var preview = await repairUser.PostAsync("/api/repairs/receipt-batch/ocr", previewForm);
        var previewFinished = DateTime.UtcNow;
        Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
        using var previewData = JsonDocument.Parse(await preview.Content.ReadAsStringAsync());
        Assert.Equal("TST1001, TST1002", previewData.RootElement.GetProperty("fields").GetProperty("plates").GetString());
        Assert.Equal("2026-11-02", previewData.RootElement.GetProperty("fields").GetProperty("invoiceDate").GetString());
        var previewToken = previewData.RootElement.GetProperty("ocrPreviewToken").GetString();
        Assert.False(string.IsNullOrWhiteSpace(previewToken));
        var usageAfterPreview = await db.AiUsageRecords.CountAsync();
        Assert.False(await db.DocumentBlobs.AsNoTracking().AnyAsync(document => document.FileName == "preview.pdf"));

        using (var deniedPreview = await Submit(admin, supplier.Id, original, split with { OcrPreviewToken = previewToken }))
            Assert.Equal(HttpStatusCode.BadRequest, deniedPreview.StatusCode);
        using (var deniedPreview = await Submit(repairUser, supplier.Id, [.. original, (byte)' '], split with { OcrPreviewToken = previewToken }))
        {
            Assert.Equal(HttpStatusCode.BadRequest, deniedPreview.StatusCode);
            Assert.Contains("does not match", await deniedPreview.Content.ReadAsStringAsync());
        }
        using (var deniedPreview = await Submit(repairUser, supplier.Id, original, split with { OcrPreviewToken = "invalid" + previewToken }))
            Assert.Equal(HttpStatusCode.BadRequest, deniedPreview.StatusCode);

        using var duplicate = await Submit(repairUser, supplier.Id, original, split, single with { InvoiceNumber = " HistorICAL " });
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        using var invalidAllocation = await Submit(repairUser, supplier.Id, original, split with { TotalAmount = 110m });
        Assert.Equal(HttpStatusCode.BadRequest, invalidAllocation.StatusCode);
        using var duplicatePlate = await Submit(repairUser, supplier.Id, original, split with
        {
            Allocations = [split.Allocations[0], split.Allocations[1] with { VehicleId = first.Id }]
        });
        Assert.Equal(HttpStatusCode.BadRequest, duplicatePlate.StatusCode);
        Assert.False(await db.SourceRepairReceipts.AnyAsync());
        Assert.False(await db.DocumentBlobs.AsNoTracking().AnyAsync(document => document.FileName == "receipt-0.pdf"));

        using var bitmap = new SKBitmap(2, 2);
        using var encoded = bitmap.Encode(SKEncodedImageFormat.Jpeg, 90);
        var originalPhoto = encoded.ToArray();
        using var mixedUpload = new MultipartFormDataContent();
        mixedUpload.Add(JsonContent.Create(new CreateRepairReceiptBatchRequest(supplier.Id, [split with { OcrPreviewToken = previewToken }, single])), "batch");
        AddPdf(mixedUpload, original, "files", "receipt-0.pdf");
        var photo = new ByteArrayContent(originalPhoto);
        photo.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        mixedUpload.Add(photo, "files", "receipt-1.jpg");
        using var saved = await repairUser.PostAsync("/api/repairs/receipt-batch", mixedUpload);
        Assert.Equal(HttpStatusCode.Created, saved.StatusCode);
        using var savedData = JsonDocument.Parse(await saved.Content.ReadAsStringAsync());
        var entries = savedData.RootElement.GetProperty("receipts");
        Assert.Equal(2, entries.GetArrayLength());
        var source = entries[0].GetProperty("source");
        var sourceId = source.GetProperty("id").GetGuid();
        var allocations = entries[0].GetProperty("allocations").EnumerateArray().ToArray();
        Assert.Equal(110.01m, source.GetProperty("totalAmount").GetDecimal());
        Assert.Equal(new[] { "INV-2026 (1)", "INV-2026 (2)" }, allocations.Select(item => item.GetProperty("invoice").GetProperty("invoiceNumber").GetString()));
        var singleAllocation = entries[1].GetProperty("allocations")[0];
        Assert.Equal("SINGLE-2026", singleAllocation.GetProperty("invoice").GetProperty("invoiceNumber").GetString());
        Assert.Equal(JsonValueKind.Null, singleAllocation.GetProperty("invoice").GetProperty("dueDate").ValueKind);
        var photoDocumentId = singleAllocation.GetProperty("receipt").GetProperty("documentId").GetGuid();
        Assert.Equal(originalPhoto, await repairUser.GetByteArrayAsync($"/api/vehicles/{third.Id}/documents/{photoDocumentId}/content"));
        Assert.Equal("Recorded labour", allocations[0].GetProperty("items")[0].GetProperty("description").GetString());
        foreach (var allocation in allocations)
        {
            var invoice = allocation.GetProperty("invoice");
            Assert.Equal("INV-2026", invoice.GetProperty("originalInvoiceNumber").GetString());
            Assert.Equal(sourceId, invoice.GetProperty("sourceRepairReceiptId").GetGuid());
            var documentId = allocation.GetProperty("receipt").GetProperty("documentId").GetGuid();
            var vehicleId = invoice.GetProperty("vehicleId").GetGuid();
            Assert.Equal(original, await repairUser.GetByteArrayAsync($"/api/vehicles/{vehicleId}/documents/{documentId}/content"));
        }
        var savedDocs = await db.DocumentBlobs.AsNoTracking().Where(document => document.FileName == "receipt-0.pdf").ToListAsync();
        Assert.Equal(2, savedDocs.Count);
        Assert.Single(savedDocs, document => document.Content.SequenceEqual(original));
        Assert.Single(savedDocs, document => document.Content.Length == 0 && document.OriginalRepairDocumentId == source.GetProperty("documentId").GetGuid());
        var firstRepairId = allocations[0].GetProperty("repair").GetProperty("id").GetGuid();
        var secondRepairId = allocations[1].GetProperty("repair").GetProperty("id").GetGuid();
        var firstDocumentId = allocations[0].GetProperty("receipt").GetProperty("documentId").GetGuid();
        var secondDocumentId = allocations[1].GetProperty("receipt").GetProperty("documentId").GetGuid();
        Assert.Equal(usageAfterPreview, await db.AiUsageRecords.CountAsync());
        var savedScan = await db.OcrJobs.AsNoTracking().SingleAsync(job => job.DocumentId == firstDocumentId);
        Assert.Equal(OcrJobStatus.Reviewed, savedScan.Status);
        Assert.Equal(OcrReviewDecision.Reviewed, savedScan.ReviewDecision);
        Assert.InRange(savedScan.CreatedAt, previewStarted, previewFinished);
        Assert.Equal(savedScan.CreatedAt, savedScan.CompletedAt);
        Assert.True(savedScan.ReviewedAt >= savedScan.CompletedAt);
        Assert.Contains("2026-11-02", savedScan.ResultJson);
        Assert.Contains("INV-2026", savedScan.ReviewedResultJson);
        using (var raw = JsonDocument.Parse(savedScan.ResultJson))
        {
            Assert.Equal(25, raw.RootElement.GetProperty("LineItems").GetArrayLength());
            Assert.Equal("", raw.RootElement.GetProperty("RawText").GetString());
            Assert.Equal(JsonValueKind.Null, raw.RootElement.GetProperty("LineItems")[0].GetProperty("RawText").ValueKind);
            Assert.True(raw.RootElement.GetProperty("Fields").TryGetProperty("field24", out _));
        }
        Assert.False(await db.OcrJobs.AsNoTracking().AnyAsync(job => job.DocumentId == photoDocumentId));
        var unconfirmed = new DocumentBlob { VehicleId = first.Id, RepairJobId = firstRepairId, Category = FileCategory.RepairInvoice,
            FileName = "unconfirmed.pdf", MimeType = "application/pdf", Content = original };
        var orphan = new RepairReceipt { RepairJobId = firstRepairId, DocumentId = Guid.NewGuid(), SupplierName = "Legacy", TotalAmount = 3m };
        var legacyFile = new DocumentBlob { VehicleId = first.Id, RepairJobId = firstRepairId, Category = FileCategory.RepairInvoice,
            FileName = "legacy.pdf", MimeType = "application/pdf", Content = original };
        var legacy = new RepairReceipt { RepairJobId = firstRepairId, DocumentId = legacyFile.Id, InvoiceNumber = "LEGACY-1", TotalAmount = 29m };
        var otherFile = new DocumentBlob { VehicleId = second.Id, RepairJobId = secondRepairId, Category = FileCategory.RepairInvoice,
            FileName = "other.pdf", MimeType = "application/pdf", Content = original };
        var wrongDocument = new RepairReceipt { RepairJobId = firstRepairId, DocumentId = otherFile.Id, InvoiceNumber = "MISMATCH", TotalAmount = 4m };
        var failedOcr = new OcrJob { DocumentId = firstDocumentId, Category = FileCategory.RepairInvoice, Status = OcrJobStatus.Failed };
        var secondOcr = new OcrJob { DocumentId = secondDocumentId, Category = FileCategory.RepairInvoice, Status = OcrJobStatus.NeedsReview };
        var wrongOcr = new OcrJob { DocumentId = otherFile.Id, Category = FileCategory.RepairInvoice, Status = OcrJobStatus.Failed };
        var unrelatedOcr = new OcrJob { DocumentId = photoDocumentId, Category = FileCategory.RepairInvoice, Status = OcrJobStatus.Failed };
        db.AddRange(unconfirmed, orphan, legacyFile, legacy, otherFile, wrongDocument, failedOcr, secondOcr, wrongOcr, unrelatedOcr);
        await db.SaveChangesAsync();
        using (var noAccess = await unauthorized.GetAsync($"/api/repairs/{firstRepairId}/receipt-list")) Assert.Equal(HttpStatusCode.Unauthorized, noAccess.StatusCode);
        using (var noAccess = await loanUser.GetAsync($"/api/repairs/{firstRepairId}/receipt-list")) Assert.Equal(HttpStatusCode.Forbidden, noAccess.StatusCode);
        using (var missing = await repairUser.GetAsync($"/api/repairs/{Guid.NewGuid()}/receipt-list")) Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        var listed = await repairUser.GetFromJsonAsync<JsonElement>($"/api/repairs/{firstRepairId}/receipt-list");
        var batchRow = listed.EnumerateArray().Single(row => row.GetProperty("sourceReceiptId").ValueKind == JsonValueKind.String && row.GetProperty("sourceReceiptId").GetGuid() == sourceId);
        Assert.Equal(110.01m, batchRow.GetProperty("totalAmount").GetDecimal());
        Assert.Equal(firstDocumentId, batchRow.GetProperty("document").GetProperty("id").GetGuid());
        Assert.Equal(new[] { first.Id, second.Id }.Order(), batchRow.GetProperty("allocations").EnumerateArray().Select(row => row.GetProperty("vehicleId").GetGuid()).Order());
        Assert.Equal(new[] { "INV-2026 (1)", "INV-2026 (2)" }, batchRow.GetProperty("allocations").EnumerateArray().Select(row => row.GetProperty("invoiceNumber").GetString()).Order());
        Assert.Equal(new[] { savedScan.Id, failedOcr.Id, secondOcr.Id }.Order(), batchRow.GetProperty("ocrJobs").EnumerateArray().Select(row => row.GetProperty("id").GetGuid()).Order());
        Assert.Contains(listed.EnumerateArray(), row => row.GetProperty("document").ValueKind == JsonValueKind.Object && row.GetProperty("document").GetProperty("id").GetGuid() == unconfirmed.Id);
        Assert.Contains(listed.EnumerateArray(), row => row.GetProperty("id").GetString() == $"legacy:{orphan.DocumentId}" && row.GetProperty("document").ValueKind == JsonValueKind.Null);
        Assert.Contains(listed.EnumerateArray(), row => row.GetProperty("id").GetString() == $"legacy:{legacyFile.Id}" && row.GetProperty("totalAmount").GetDecimal() == 29m && row.GetProperty("document").GetProperty("id").GetGuid() == legacyFile.Id);
        Assert.Contains(listed.EnumerateArray(), row => row.GetProperty("id").GetString() == $"legacy:{otherFile.Id}" && row.GetProperty("document").ValueKind == JsonValueKind.Null && row.GetProperty("ocrJobs").GetArrayLength() == 0);
        var fromSecond = await repairUser.GetFromJsonAsync<JsonElement>($"/api/repairs/{secondRepairId}/receipt-list");
        var secondBatch = Assert.Single(fromSecond.EnumerateArray(), row => row.GetProperty("sourceReceiptId").ValueKind == JsonValueKind.String);
        Assert.Equal(sourceId, secondBatch.GetProperty("sourceReceiptId").GetGuid());
        Assert.Equal(firstDocumentId, secondBatch.GetProperty("document").GetProperty("id").GetGuid());
        Assert.Contains(secondBatch.GetProperty("ocrJobs").EnumerateArray(), row => row.GetProperty("id").GetGuid() == savedScan.Id);
        using (var scanRetry = await Submit(repairUser, supplier.Id, original, split with { OcrPreviewToken = previewToken }))
            Assert.Equal(HttpStatusCode.Conflict, scanRetry.StatusCode);
        Assert.Single(await db.OcrJobs.AsNoTracking().Where(job => job.DocumentId == firstDocumentId && job.Status == OcrJobStatus.Reviewed).ToListAsync());
        db.RemoveRange(unconfirmed, orphan, legacyFile, legacy, otherFile, wrongDocument, failedOcr, secondOcr, wrongOcr, unrelatedOcr);
        await db.SaveChangesAsync();
        var savedDueDates = await db.SupplierInvoices.AsNoTracking().Where(invoice => invoice.SourceRepairReceiptId == sourceId)
            .Select(invoice => invoice.DueDate).ToListAsync();
        Assert.Equal(new DateOnly?[] { split.DueDate, split.DueDate }, savedDueDates);

        var savedInvoice = allocations[0].GetProperty("invoice").Deserialize<SupplierInvoice>(new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        var repairId = allocations[0].GetProperty("repair").GetProperty("id").GetGuid();
        using var changed = await repairUser.PutAsJsonAsync($"/api/supplier-invoices/{savedInvoice.Id}", savedInvoice with { Amount = 50.01m });
        Assert.Equal(HttpStatusCode.Conflict, changed.StatusCode);
        using var approval = await admin.PostAsJsonAsync($"/api/repairs/{repairId}/approval", new RepairApprovalRequest(null, 50m));
        Assert.Equal(HttpStatusCode.OK, approval.StatusCode);
        using var payment = await admin.PostAsJsonAsync($"/api/repair-review/{savedInvoice.Id}/paid", new RepairPaymentRequest(date, 50m));
        Assert.Equal(HttpStatusCode.OK, payment.StatusCode);
        using var paymentRetry = await admin.PostAsJsonAsync($"/api/repair-review/{savedInvoice.Id}/paid", new RepairPaymentRequest(date, 50m));
        Assert.Equal(HttpStatusCode.Conflict, paymentRetry.StatusCode);

        var workbook = await admin.GetByteArrayAsync("/api/payments/export-autocount?from=2026-11-02&to=2026-11-02");
        using (var archive = new ZipArchive(new MemoryStream(workbook), ZipArchiveMode.Read))
        {
            var guide = AutoCountExportTests.Rows(archive, "PasteGuide")
                .Where(row => row["SupplierInvoiceNumber"].StartsWith("INV-2026", StringComparison.Ordinal))
                .ToList();
            Assert.Equal(new[] { "INV-2026 (1)", "INV-2026 (2)" }, guide.Select(row => row["SupplierInvoiceNumber"]).Order(StringComparer.Ordinal));
            foreach (var entry in guide)
            {
                var rows = AutoCountExportTests.NativeRows(archive, entry["Sheet"]);
                Assert.Equal("INV-2026", rows.Single(row => row.Count == 2 && row[0] == "Remark4")[1]);
                var header = rows.FindIndex(row => row.Count > 2 && row[0] == "ItemCode");
                var line = Assert.Single(rows.Skip(header + 1));
                var subtotal = decimal.Parse(line[rows[header].IndexOf("SubTotal")], CultureInfo.InvariantCulture);
                Assert.Equal(entry["CarPlate"] == first.PlateNumber ? 50m : 60.01m, subtotal);
            }
        }

        using var availability = await repairUser.GetAsync($"/api/repairs/receipt-batch/availability?supplierId={supplier.Id}&invoiceNumber=historical");
        using var availabilityJson = JsonDocument.Parse(await availability.Content.ReadAsStringAsync());
        Assert.False(availabilityJson.RootElement.GetProperty("available").GetBoolean());
        using var retry = await Submit(repairUser, supplier.Id, original, split, single);
        Assert.Equal(HttpStatusCode.Conflict, retry.StatusCode);
        using var legacyDuplicate = await repairUser.PostAsJsonAsync("/api/supplier-invoices", new SupplierInvoice
        {
            SupplierId = supplier.Id, VehicleId = third.Id, InvoiceNumber = split.InvoiceNumber!, Amount = 1m
        });
        Assert.Equal(HttpStatusCode.Conflict, legacyDuplicate.StatusCode);
        using var distinctSupplier = await Submit(repairUser, secondSupplier.Id, original, split);
        Assert.Equal(HttpStatusCode.Created, distinctSupplier.StatusCode);

        var competing = split with { InvoiceNumber = "CONCURRENT" };
        var responses = await Task.WhenAll(
            Submit(repairUser, supplier.Id, original, competing),
            Submit(repairUser, supplier.Id, original, single with { InvoiceNumber = " concurrent " }));
        Assert.Contains(responses, response => response.StatusCode == HttpStatusCode.Created);
        Assert.Contains(responses, response => response.StatusCode == HttpStatusCode.Conflict);
        foreach (var response in responses) response.Dispose();
        Assert.Equal(1, await db.SourceRepairReceipts.CountAsync(receipt => receipt.SupplierId == supplier.Id && receipt.NormalizedInvoiceNumber == "CONCURRENT"));
    }

    private static async Task<HttpResponseMessage> Submit(HttpClient client, Guid supplierId, byte[] original, params RepairReceiptBatchEntry[] entries)
    {
        using var form = new MultipartFormDataContent();
        form.Add(JsonContent.Create(new CreateRepairReceiptBatchRequest(supplierId, entries)), "batch");
        for (var index = 0; index < entries.Length; index++)
            AddPdf(form, original, "files", $"receipt-{index}.pdf");
        return await client.PostAsync("/api/repairs/receipt-batch", form);
    }

    private static void AddPdf(MultipartFormDataContent form, byte[] original, string name, string fileName)
    {
        var file = new ByteArrayContent(original);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(file, name, fileName);
    }

    private static byte[] CreatePdf()
    {
        var builder = new PdfDocumentBuilder();
        builder.AddPage(100, 100);
        return builder.Build();
    }

    private sealed class RepairFactory(string connectionString) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("ConnectionStrings:Default", connectionString);
            builder.UseSetting("SeedData:Enabled", "true");
            builder.UseSetting("SeedAdmin:Email", "repair-admin@example.test");
            builder.UseSetting("SeedAdmin:Password", "Synthetic-CI-123!");
            builder.UseSetting("Worker:Enabled", "false");
            builder.UseSetting("WhatsApp:SendingEnabled", "false");
            builder.UseSetting("WhatsApp:CaptureEnabled", "false");
            builder.ConfigureLogging(logging => logging.ClearProviders());
            builder.ConfigureTestServices(services => services.AddScoped<IOcrExtractor, SyntheticReceiptExtractor>());
        }
    }

    private sealed class SyntheticReceiptExtractor : IOcrExtractor
    {
        public Task<OcrExtractionResult> AnalyzeAsync(DocumentBlob document, IEnumerable<Vehicle> vehicles, CancellationToken cancellationToken = default)
        {
            if (document.FileName == "fail-preview.pdf") throw new InvalidOperationException("Synthetic OCR failure");
            var fields = Enumerable.Range(0, 25).ToDictionary(index => $"field{index}", index => (string?)$"value{index}");
            fields["documentDate"] = "2026-11-02";
            if (document.FileName == "oversize-preview.pdf") fields["longField"] = new string('x', 50_000);
            var lines = Enumerable.Range(0, 25).Select(index => new OcrLineItem($"Item {index}", "1", "1", "1", 1m, "raw line")).ToArray();
            return Task.FromResult(new OcrExtractionResult(FileCategory.RepairInvoice, 1m, [], fields, "TST1001\nTST 1002", [], lines));
        }
    }

    private sealed class RepairPostgresFactAttribute : FactAttribute
    {
        public RepairPostgresFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("WHATSAPP_TEST_POSTGRES")))
                Skip = "Set WHATSAPP_TEST_POSTGRES to an isolated local whatsapp_ci database.";
        }
    }
}
