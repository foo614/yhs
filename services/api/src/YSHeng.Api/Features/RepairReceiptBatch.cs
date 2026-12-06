using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using YSHeng.Api.Data;
using YSHeng.Api.Domain;

namespace YSHeng.Api.Features;

public sealed record CreateRepairReceiptBatchRequest(Guid SupplierId, IReadOnlyList<RepairReceiptBatchEntry> Receipts);
public sealed record RepairReceiptBatchEntry(string? InvoiceNumber, DateOnly? InvoiceDate, decimal TotalAmount,
    IReadOnlyList<RepairReceiptAllocation> Allocations, DateOnly? DueDate = null, string? OcrPreviewToken = null);
public sealed record RepairReceiptAllocation(Guid VehicleId, decimal Amount, string? RepairPart = null,
    string? WhatToDo = null, string? PlateNumberOnInvoice = null, IReadOnlyList<ConfirmRepairReceiptItemRequest>? Items = null);
public sealed record SavedSourceRepairReceipt(SourceRepairReceipt Source, IReadOnlyList<CreateRepairWithReceiptResponse> Allocations);

internal static class RepairReceiptBatch
{
    private const int MaximumReceipts = 20;
    private const int MaximumAllocations = 40;
    private const int MaximumInvoiceNumberLength = 160;
    private const long MaximumBatchFileBytes = 25L * 1024 * 1024;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private const int MaximumPreviewTokenLength = 64_000;
    private sealed record OcrPreview(string ActorId, string Checksum, DateTime CapturedAt, OcrExtractionResult Result);

    public static async Task<IResult> CreateAsync(AppDbContext db, HttpContext context, IDataProtectionProvider protection, CancellationToken ct)
    {
        if (!context.Request.HasFormContentType)
            return Results.BadRequest(new ApiError("Upload the receipt batch as a multipart form."));

        IFormCollection form;
        try
        {
            form = await context.Request.ReadFormAsync(ct);
        }
        catch (InvalidDataException)
        {
            return Results.BadRequest(new ApiError("The receipt upload is invalid or exceeds the file size limit."));
        }

        CreateRepairReceiptBatchRequest? request;
        try
        {
            request = JsonSerializer.Deserialize<CreateRepairReceiptBatchRequest>(form["batch"].ToString(), JsonOptions);
        }
        catch (JsonException)
        {
            return Results.BadRequest(new ApiError("The receipt batch details are invalid."));
        }

        if (request?.Receipts is not { Count: > 0 and <= MaximumReceipts } ||
            request.Receipts.Any(receipt => receipt is null || receipt.Allocations is not { Count: > 0 and <= MaximumAllocations }
                || receipt.Allocations.Any(allocation => allocation is null)))
            return Results.BadRequest(new ApiError($"Add 1 to {MaximumReceipts} receipts and 1 to {MaximumAllocations} vehicle allocations per receipt."));

        var files = form.Files.GetFiles("files");
        if (files.Count != request.Receipts.Count || files.Count != form.Files.Count)
            return Results.BadRequest(new ApiError("Attach one original file for each receipt."));
        if (files.Sum(file => file.Length) > MaximumBatchFileBytes)
            return Results.BadRequest(new ApiError("The total size of receipt files must be 25 MB or less."));

        var originals = new List<DocumentBlob>(files.Count);
        foreach (var file in files)
        {
            var (document, error) = await ReadOriginalAsync(file, context, ct);
            if (document is null) return Results.BadRequest(new ApiError(error!));
            originals.Add(document);
        }

        var previews = new List<OcrPreview?>(originals.Count);
        var protector = protection.CreateProtector("YSHeng.RepairReceipt.OcrPreview.v1");
        var actor = StaffIdentity.CurrentUserId(context);
        for (var index = 0; index < originals.Count; index++)
        {
            var token = request.Receipts[index].OcrPreviewToken;
            if (string.IsNullOrEmpty(token)) { previews.Add(null); continue; }
            if (token.Length > MaximumPreviewTokenLength) return Results.BadRequest(new ApiError("The OCR preview is invalid. Scan the receipt again or continue manually."));
            OcrPreview? preview;
            try { preview = JsonSerializer.Deserialize<OcrPreview>(protector.Unprotect(token)); }
            catch (Exception exception) when (exception is CryptographicException or FormatException or JsonException)
            { return Results.BadRequest(new ApiError("The OCR preview is invalid. Scan the receipt again or continue manually.")); }
            if (preview is null || preview.Result is null || preview.ActorId != actor || preview.Checksum != originals[index].Checksum || preview.Result.DocumentCategory != FileCategory.RepairInvoice)
                return Results.BadRequest(new ApiError("The OCR preview does not match this receipt or staff member. Scan again or continue manually."));
            previews.Add(preview);
        }

        var vehicleIds = request.Receipts.SelectMany(receipt => receipt.Allocations).Select(allocation => allocation.VehicleId).Distinct().ToArray();
        await using var transaction = await DeliveryConcurrencyLock.BeginVehiclesAsync(db, vehicleIds);
        await DeliveryConcurrencyLock.AcquireSupplierInvoiceReferencesAsync(db);
        var supplier = await db.Suppliers.AsNoTracking().FirstOrDefaultAsync(item => item.Id == request.SupplierId && item.Status == SupplierStatus.Active, ct);
        if (supplier is null) return Results.BadRequest(new ApiError("Select an active supplier master record."));

        var vehicles = await db.Vehicles.AsNoTracking().Where(vehicle => vehicleIds.Contains(vehicle.Id)).ToListAsync(ct);
        var usedReferences = await ReferencesAsync(db, supplier, ct: ct);
        var saved = new List<SavedSourceRepairReceipt>(request.Receipts.Count);
        for (var index = 0; index < request.Receipts.Count; index++)
        {
            var input = request.Receipts[index];
            var original = originals[index];
            var invoiceNumber = input.InvoiceNumber?.Trim();
            if (string.IsNullOrEmpty(invoiceNumber) || invoiceNumber.Length > MaximumInvoiceNumberLength || invoiceNumber.Any(char.IsControl))
                return Results.BadRequest(new ApiError($"Receipt {index + 1} requires a valid invoice number of up to {MaximumInvoiceNumberLength} characters."));
            if (!input.InvoiceDate.HasValue || input.InvoiceDate == DateOnly.MinValue)
                return Results.BadRequest(new ApiError($"Enter the invoice date for {invoiceNumber}."));
            if (input.TotalAmount <= 0 || decimal.Round(input.TotalAmount, 2) != input.TotalAmount
                || !AmountsReconcile(input.TotalAmount, input.Allocations.Select(allocation => allocation.Amount)))
                return Results.BadRequest(new ApiError($"Vehicle allocations for {invoiceNumber} must be positive amounts in cents and add up to the receipt total."));
            if (input.Allocations.Select(allocation => allocation.VehicleId).Distinct().Count() != input.Allocations.Count)
                return Results.BadRequest(new ApiError($"Select each registered vehicle at most once for {invoiceNumber}."));

            var references = ReferencesFor(invoiceNumber, input.Allocations.Count);
            foreach (var reference in references)
            {
                if (!usedReferences.Add(NormalizeReference(reference)))
                    return Results.Conflict(new ApiError($"Invoice reference {reference} already exists for this supplier."));
            }

            var source = new SourceRepairReceipt
            {
                SupplierId = supplier.Id,
                DocumentId = original.Id,
                InvoiceNumber = invoiceNumber,
                NormalizedInvoiceNumber = NormalizeReference(invoiceNumber),
                InvoiceDate = input.InvoiceDate.Value,
                TotalAmount = input.TotalAmount
            };
            var allocations = new List<CreateRepairWithReceiptResponse>(input.Allocations.Count);
            var allocatedPlates = new HashSet<string>(StringComparer.Ordinal);
            for (var allocationIndex = 0; allocationIndex < input.Allocations.Count; allocationIndex++)
            {
                var allocation = input.Allocations[allocationIndex];
                var allocatedReference = input.Allocations.Count == 1 ? invoiceNumber : references[allocationIndex + 1];
                var vehicle = vehicles.FirstOrDefault(vehicle => vehicle.Id == allocation.VehicleId);
                if (vehicle is null || string.IsNullOrWhiteSpace(vehicle.PlateNumber))
                    return Results.BadRequest(new ApiError($"Select a registered vehicle plate for {allocatedReference}."));
                if (!allocatedPlates.Add(VehicleRules.NormalizeMalaysiaPlate(vehicle.PlateNumber)))
                    return Results.BadRequest(new ApiError($"Select each registered plate at most once for {invoiceNumber}."));

                var invoice = new SupplierInvoice
                {
                    VehicleId = allocation.VehicleId,
                    SupplierId = supplier.Id,
                    SupplierName = supplier.CompanyName,
                    InvoiceNumber = allocatedReference,
                    OriginalInvoiceNumber = invoiceNumber,
                    SourceRepairReceiptId = source.Id,
                    PlateNumberOnInvoice = string.IsNullOrWhiteSpace(allocation.PlateNumberOnInvoice) ? null : allocation.PlateNumberOnInvoice.Trim(),
                    InvoiceDate = input.InvoiceDate,
                    Amount = allocation.Amount,
                    DueDate = input.DueDate
                };
                var validation = SupplierInvoiceRules.Validate(invoice, [], [vehicle]);
                if (!validation.IsValid) return Results.BadRequest(validation);

                var whatToDo = string.IsNullOrWhiteSpace(allocation.WhatToDo) ? "Refurbishment" : allocation.WhatToDo.Trim();
                var repair = RepairApprovalRules.PrepareForCreate(new RepairJob
                {
                    VehicleId = vehicle.Id,
                    RepairPart = allocation.RepairPart?.Trim() ?? "",
                    WhatToDo = whatToDo,
                    Cost = allocation.Amount
                });
                var document = original with
                {
                    Id = allocationIndex == 0 ? original.Id : Guid.NewGuid(),
                    VehicleId = vehicle.Id,
                    RepairJobId = repair.Id,
                    OriginalRepairDocumentId = allocationIndex == 0 ? null : original.Id,
                    Content = allocationIndex == 0 ? original.Content : []
                };
                IReadOnlyList<ConfirmRepairReceiptItemRequest> submittedItems = allocation.Items is { Count: > 0 }
                    ? allocation.Items
                    : [new(whatToDo, allocation.RepairPart?.Trim(), allocation.Amount, 0, "1", "UNIT", allocation.Amount)];
                if (submittedItems.Any(item => item is null || string.IsNullOrWhiteSpace(item.Description) || item.UnitPrice is < 0)
                    || !AmountsReconcile(allocation.Amount, submittedItems.Select(item => item.Amount), allowZero: true))
                    return Results.BadRequest(new ApiError($"The line items for {allocatedReference} must have descriptions and add up to the allocated amount."));

                var receipt = new RepairReceipt
                {
                    RepairJobId = repair.Id,
                    DocumentId = document.Id,
                    SupplierName = invoice.SupplierName,
                    InvoiceNumber = invoice.InvoiceNumber,
                    TotalAmount = invoice.Amount,
                    SourceRepairReceiptId = source.Id
                };
                var items = submittedItems.Select(item => new RepairReceiptItem
                {
                    RepairReceiptId = receipt.Id,
                    Description = item.Description.Trim(),
                    RepairPart = item.RepairPart?.Trim(),
                    Quantity = item.Quantity?.Trim(),
                    Unit = item.Unit?.Trim(),
                    UnitPrice = item.UnitPrice,
                    Amount = item.Amount,
                    SortOrder = item.SortOrder
                }).ToList();
                db.RepairJobs.Add(repair);
                db.DocumentBlobs.Add(document);
                db.SupplierInvoices.Add(invoice);
                db.RepairReceipts.Add(receipt);
                db.RepairReceiptItems.AddRange(items);
                ApiAudit.Add(db, context.User, "repair.created", nameof(RepairJob), repair.Id);
                ApiAudit.Add(db, context.User, "vehicle.document.uploaded", nameof(DocumentBlob), document.Id);
                ApiAudit.Add(db, context.User, "supplierInvoice.created", nameof(SupplierInvoice), invoice.Id);
                ApiAudit.Add(db, context.User, "repairReceipt.confirmed", nameof(RepairReceipt), receipt.Id);
                allocations.Add(new CreateRepairWithReceiptResponse(repair, invoice, receipt, items));
            }

            db.SourceRepairReceipts.Add(source);
            if (previews[index] is { } preview)
            {
                var reviewed = new OcrReviewedResult(new Dictionary<string, string?>
                {
                    ["supplierName"] = supplier.CompanyName, ["invoiceNumber"] = invoiceNumber,
                    ["invoiceDate"] = input.InvoiceDate.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    ["totalAmount"] = input.TotalAmount.ToString(CultureInfo.InvariantCulture),
                    ["plates"] = string.Join(", ", input.Allocations.Select(allocation => vehicles.Single(vehicle => vehicle.Id == allocation.VehicleId).PlateNumber))
                });
                var job = new OcrJob
                {
                    DocumentId = original.Id, Category = FileCategory.RepairInvoice, Status = OcrJobStatus.Reviewed,
                    Progress = 100, ResultJson = JsonSerializer.Serialize(preview.Result), Warnings = preview.Result.Warnings.ToArray(),
                    CreatedAt = preview.CapturedAt, CompletedAt = preview.CapturedAt, ReviewDecision = OcrReviewDecision.Reviewed,
                    ReviewedResultJson = JsonSerializer.Serialize(reviewed), ReviewedBy = actor, ReviewedAt = DateTime.UtcNow,
                    ReviewNotes = "Receipt and vehicle allocations confirmed by staff."
                };
                db.OcrJobs.Add(job);
                ApiAudit.Add(db, context.User, "document.ocr.analyzed", nameof(OcrJob), job.Id);
            }
            ApiAudit.Add(db, context.User, "repairReceipt.sourceRecorded", nameof(SourceRepairReceipt), source.Id);
            saved.Add(new SavedSourceRepairReceipt(source, allocations));
        }

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return Results.Created("/api/repairs", new { Receipts = saved });
    }

    public static async Task<IResult> CheckAvailabilityAsync(Guid supplierId, string invoiceNumber, int? allocationCount,
        AppDbContext db, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(invoiceNumber) || invoiceNumber.Length > MaximumInvoiceNumberLength
            || allocationCount is < 1 or > MaximumAllocations)
            return Results.BadRequest(new ApiError("Enter a valid invoice reference and allocation count."));

        var supplier = await db.Suppliers.AsNoTracking().FirstOrDefaultAsync(item => item.Id == supplierId && item.Status == SupplierStatus.Active, ct);
        if (supplier is null) return Results.BadRequest(new ApiError("Select an active supplier master record."));
        var usedReferences = await ReferencesAsync(db, supplier, ct: ct);
        var references = ReferencesFor(invoiceNumber.Trim(), allocationCount ?? 1);
        return Results.Ok(new { Available = references.All(reference => !usedReferences.Contains(NormalizeReference(reference))) });
    }

    public static async Task<IResult> PreviewOcrAsync(IFormFile file, AppDbContext db, HttpContext context, IOcrExtractor extractor,
        AiUsageQuotaService quota, IDataProtectionProvider protection, CancellationToken ct)
    {
        var (document, error) = await ReadOriginalAsync(file, context, ct);
        if (document is null) return Results.BadRequest(new ApiError(error!));
        var reservation = await quota.ReserveOcrAsync(document.Id, StaffIdentity.CurrentUserId(context), ct);
        if (!reservation.IsAllowed)
            return Results.Json(new ApiError(reservation.Message ?? "OCR is unavailable."), statusCode: StatusCodes.Status429TooManyRequests);

        OcrExtractionResult extraction;
        try
        {
            var vehicles = await db.Vehicles.AsNoTracking().ToListAsync(ct);
            extraction = await extractor.AnalyzeAsync(document, vehicles, ct);
            extraction.Fields["invoiceDate"] = extraction.Fields.GetValueOrDefault("documentDate");
            var knownPlates = OcrExtractionParser.RegisteredRepairPlates(extraction.RawText, vehicles).Order(StringComparer.Ordinal);
            extraction.Fields["plates"] = string.Join(", ", knownPlates);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            await quota.MarkCompletedAsync(reservation.UsageRecordId!.Value, false, CancellationToken.None);
            throw;
        }
        catch (Exception)
        {
            await quota.MarkCompletedAsync(reservation.UsageRecordId!.Value, false, ct);
            ApiAudit.Add(db, context.User, "repairReceipt.previewFailed", nameof(SourceRepairReceipt), document.Id);
            await db.SaveChangesAsync(ct);
            return Results.UnprocessableEntity(new ApiError("Automatic reading was unavailable. Enter the receipt details manually."));
        }

        await quota.MarkCompletedAsync(reservation.UsageRecordId!.Value, true, ct);
        var compact = extraction with { RawText = "", LineItems = extraction.LineItems?.Select(line => line with { RawText = null }).ToArray() };
        var payload = JsonSerializer.Serialize(new OcrPreview(StaffIdentity.CurrentUserId(context), document.Checksum, DateTime.UtcNow, compact));
        var token = payload.Length <= 45_000 ? protection.CreateProtector("YSHeng.RepairReceipt.OcrPreview.v1").Protect(payload) : null;
        if (token?.Length > MaximumPreviewTokenLength) token = null;
        var warnings = token is null ? extraction.Warnings.Append("This OCR preview is too large to retain in receipt history.").ToArray() : extraction.Warnings;
        ApiAudit.Add(db, context.User, "repairReceipt.previewed", nameof(SourceRepairReceipt), document.Id);
        await db.SaveChangesAsync(ct);
        return Results.Ok(new { extraction.Fields, extraction.LineItems, Warnings = warnings, OcrPreviewToken = token });
    }

    public static async Task<byte[]?> ReadDocumentContentAsync(AppDbContext db, DocumentBlob document, CancellationToken ct)
    {
        if (document.OriginalRepairDocumentId is not { } originalId) return document.Content;
        return await db.DocumentBlobs.AsNoTracking()
            .Where(original => original.Id == originalId && original.Category == FileCategory.RepairInvoice
                && original.OriginalRepairDocumentId == null && original.Checksum == document.Checksum)
            .Select(original => original.Content).FirstOrDefaultAsync(ct);
    }

    public static async Task<HashSet<string>> ReferencesAsync(AppDbContext db, Supplier supplier, Guid? excludedInvoiceId = null, CancellationToken ct = default)
    {
        var name = supplier.CompanyName.Trim();
        var historical = await db.SupplierInvoices.AsNoTracking()
            .Where(invoice => invoice.Id != excludedInvoiceId && (invoice.SupplierId == supplier.Id || invoice.SupplierId == null))
            .Select(invoice => new { invoice.SupplierId, invoice.SupplierName, invoice.InvoiceNumber })
            .ToListAsync(ct);
        var references = historical.Where(invoice => invoice.SupplierId == supplier.Id ||
                string.Equals(invoice.SupplierName.Trim(), name, StringComparison.OrdinalIgnoreCase))
            .Select(invoice => NormalizeReference(invoice.InvoiceNumber)).ToHashSet(StringComparer.Ordinal);
        references.UnionWith(await db.SourceRepairReceipts.AsNoTracking().Where(receipt => receipt.SupplierId == supplier.Id)
            .Select(receipt => receipt.NormalizedInvoiceNumber).ToListAsync(ct));
        return references;
    }

    public static string NormalizeReference(string number) =>
        string.Join(" ", number.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToUpperInvariant();

    private static string[] ReferencesFor(string invoiceNumber, int allocationCount) =>
        allocationCount == 1
            ? [invoiceNumber]
            : [invoiceNumber, .. Enumerable.Range(1, allocationCount).Select(index => $"{invoiceNumber} ({index.ToString(CultureInfo.InvariantCulture)})")];

    private static bool AmountsReconcile(decimal total, IEnumerable<decimal> amounts, bool allowZero = false)
    {
        foreach (var amount in amounts)
        {
            if (amount < 0 || (!allowZero && amount == 0) || amount > total || decimal.Round(amount, 2) != amount)
                return false;
            total -= amount;
        }
        return total == 0;
    }

    private static async Task<(DocumentBlob? Document, string? Error)> ReadOriginalAsync(IFormFile file, HttpContext context, CancellationToken ct)
    {
        if (!UploadPolicy.IsAllowed(FileCategory.RepairInvoice, file.Length))
            return (null, "Each receipt file must be between 1 byte and 10 MB.");
        var filename = Path.GetFileName(file.FileName.Replace('\\', '/'));
        using var stream = new MemoryStream((int)file.Length);
        await file.CopyToAsync(stream, ct);
        var bytes = stream.ToArray();
        var validation = UploadPolicy.ValidateCollectionEvidenceContent(filename, file.ContentType, bytes);
        if (!validation.Result.IsValid)
            return (null, $"Upload {filename} as a valid PDF, JPEG, PNG, or WebP file with a matching extension and file type.");
        return (new DocumentBlob
        {
            Category = FileCategory.RepairInvoice,
            FileName = filename,
            MimeType = validation.MimeType!,
            Content = bytes,
            Checksum = Convert.ToHexString(SHA256.HashData(bytes)),
            UploadedBy = UploadMetadata.UploaderFrom(context.User)
        }, null);
    }
}
