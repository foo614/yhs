using Microsoft.EntityFrameworkCore;
using YSHeng.Api.Data;
using YSHeng.Api.Domain;

namespace YSHeng.Api.Features;

internal static class RepairReceiptList
{
    public static async Task<IResult> ReadAsync(Guid id, AppDbContext db, CancellationToken ct)
    {
        var repair = await db.RepairJobs.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id, ct);
        if (repair is null) return Results.NotFound();
        var selectedReceipts = await db.RepairReceipts.AsNoTracking().Where(item => item.RepairJobId == id).ToListAsync(ct);
        var sourceIds = selectedReceipts.Where(item => item.SourceRepairReceiptId.HasValue)
            .Select(item => item.SourceRepairReceiptId!.Value).Distinct().ToArray();
        var sources = await db.SourceRepairReceipts.AsNoTracking().Where(item => sourceIds.Contains(item.Id)).ToListAsync(ct);
        var supplierIds = sources.Select(item => item.SupplierId).Distinct().ToArray();
        var suppliers = await db.Suppliers.AsNoTracking().Where(item => supplierIds.Contains(item.Id))
            .Select(item => new { item.Id, item.CompanyName }).ToDictionaryAsync(item => item.Id, item => item.CompanyName, ct);
        var linked = await db.RepairReceipts.AsNoTracking().Where(item => item.SourceRepairReceiptId.HasValue && sourceIds.Contains(item.SourceRepairReceiptId.Value)).ToListAsync(ct);
        var receipts = selectedReceipts.Concat(linked).DistinctBy(item => item.Id).ToList();
        var receiptIds = receipts.Select(item => item.Id).ToArray();
        var items = await db.RepairReceiptItems.AsNoTracking().Where(item => receiptIds.Contains(item.RepairReceiptId))
            .OrderBy(item => item.SortOrder).ThenBy(item => item.Id).ToListAsync(ct);
        var jobIds = receipts.Select(item => item.RepairJobId).Append(id).Distinct().ToArray();
        var repairs = await db.RepairJobs.AsNoTracking().Where(item => jobIds.Contains(item.Id)).ToDictionaryAsync(item => item.Id, ct);
        var vehicleIds = repairs.Values.Select(item => item.VehicleId).Distinct().ToArray();
        var vehicles = await db.Vehicles.AsNoTracking().Where(item => vehicleIds.Contains(item.Id))
            .Select(item => new { item.Id, item.PlateNumber }).ToDictionaryAsync(item => item.Id, item => item.PlateNumber, ct);
        var documentIds = receipts.Select(item => item.DocumentId).Concat(sources.Select(item => item.DocumentId)).Distinct().ToArray();
        var documents = await db.DocumentBlobs.AsNoTracking()
            .Where(item => item.Category == FileCategory.RepairInvoice && (documentIds.Contains(item.Id) || item.RepairJobId == id))
            .Select(item => new DocumentBlob { Id = item.Id, VehicleId = item.VehicleId, RepairJobId = item.RepairJobId,
                OriginalRepairDocumentId = item.OriginalRepairDocumentId, FileName = item.FileName, MimeType = item.MimeType,
                Checksum = item.Checksum, UploadedAt = item.UploadedAt, Category = item.Category }).ToListAsync(ct);
        var validDocuments = documents.Where(document => document.RepairJobId is { } jobId && repairs.TryGetValue(jobId, out var job)
            && document.VehicleId == job.VehicleId).ToDictionary(document => document.Id);
        var validDocumentIds = validDocuments.Keys.ToArray();
        var jobs = await db.OcrJobs.AsNoTracking().Where(item => item.Category == FileCategory.RepairInvoice && validDocumentIds.Contains(item.DocumentId))
            .OrderByDescending(item => item.CreatedAt).ToListAsync(ct);

        object? File(Guid documentId) => validDocuments.TryGetValue(documentId, out var document) && document.VehicleId.HasValue
            && document.OriginalRepairDocumentId is null
            ? new { document.Id, VehicleId = document.VehicleId.Value, document.FileName, document.MimeType } : null;
        object[] Attempts(IEnumerable<Guid> ids)
        {
            var exact = ids.ToHashSet();
            return jobs.Where(job => exact.Contains(job.DocumentId)).Select(OcrJobResponses.ToResponse).ToArray();
        }
        IEnumerable<Guid> LinkedDocuments(IEnumerable<RepairReceipt> group) => group
            .Where(item => validDocuments.TryGetValue(item.DocumentId, out var document) && document.RepairJobId == item.RepairJobId)
            .Select(item => item.DocumentId);
        object[] Allocations(IEnumerable<RepairReceipt> group) => group.Where(item => repairs.ContainsKey(item.RepairJobId))
            .Select(item => new { ReceiptId = item.Id, RepairId = item.RepairJobId, VehicleId = repairs[item.RepairJobId].VehicleId,
                PlateNumber = vehicles.GetValueOrDefault(repairs[item.RepairJobId].VehicleId), item.InvoiceNumber, Amount = item.TotalAmount,
                Items = items.Where(line => line.RepairReceiptId == item.Id).ToArray() }).Cast<object>().ToArray();

        var rows = new List<(DateTime CreatedAt, string Id, object Row)>();
        foreach (var source in sources)
        {
            var group = receipts.Where(item => item.SourceRepairReceiptId == source.Id).ToArray();
            var warnings = new List<string>();
            if (group.Any(item => !repairs.ContainsKey(item.RepairJobId))) warnings.Add("A linked repair is unavailable.");
            var linkedDocuments = LinkedDocuments(group).ToArray();
            var file = linkedDocuments.Contains(source.DocumentId) ? File(source.DocumentId) : null;
            if (file is null) warnings.Add("The original receipt file is unavailable.");
            rows.Add((source.CreatedAt, $"source:{source.Id}", new { Id = $"source:{source.Id}", SourceReceiptId = (Guid?)source.Id,
                SupplierName = suppliers.GetValueOrDefault(source.SupplierId) ?? group.Select(item => item.SupplierName).FirstOrDefault(name => !string.IsNullOrWhiteSpace(name)),
                source.InvoiceNumber, InvoiceDate = (DateOnly?)source.InvoiceDate, TotalAmount = (decimal?)source.TotalAmount,
                source.CreatedAt, Document = file, Allocations = Allocations(group),
                OcrJobs = Attempts(linkedDocuments), Warnings = warnings }));
        }

        var knownSources = sources.Select(item => item.Id).ToHashSet();
        var legacy = selectedReceipts.Where(item => !item.SourceRepairReceiptId.HasValue || !knownSources.Contains(item.SourceRepairReceiptId.Value));
        foreach (var group in legacy.GroupBy(item => item.DocumentId))
        {
            var first = group.First();
            var warnings = new List<string>();
            if (first.SourceRepairReceiptId.HasValue) warnings.Add("The original receipt record is unavailable.");
            var linkedDocuments = LinkedDocuments(group).ToArray();
            var file = linkedDocuments.Contains(first.DocumentId) ? File(first.DocumentId) : null;
            if (file is null) warnings.Add("The original receipt file is unavailable.");
            if (group.Count() > 1) warnings.Add("Original receipt total is unavailable.");
            rows.Add((first.CreatedAt, $"legacy:{first.DocumentId}", new { Id = $"legacy:{first.DocumentId}", SourceReceiptId = first.SourceRepairReceiptId,
                first.SupplierName, first.InvoiceNumber, InvoiceDate = (DateOnly?)null,
                TotalAmount = !first.SourceRepairReceiptId.HasValue && group.Count() == 1 ? first.TotalAmount : null, first.CreatedAt, Document = file,
                Allocations = Allocations(group), OcrJobs = Attempts(linkedDocuments), Warnings = warnings }));
        }

        var usedDocuments = selectedReceipts.Select(item => item.DocumentId).ToHashSet();
        foreach (var document in documents.Where(item => item.RepairJobId == id && !usedDocuments.Contains(item.Id)))
        {
            var file = File(document.Id);
            rows.Add((document.UploadedAt, $"document:{document.Id}", new { Id = $"document:{document.Id}", SourceReceiptId = (Guid?)null, SupplierName = (string?)null,
                InvoiceNumber = (string?)null, InvoiceDate = (DateOnly?)null, TotalAmount = (decimal?)null,
                CreatedAt = document.UploadedAt, Document = file, Allocations = Array.Empty<object>(),
                OcrJobs = Attempts([document.Id]), Warnings = file is null ? new[] { "The original receipt file is unavailable." } : Array.Empty<string>() }));
        }
        return Results.Ok(rows.OrderByDescending(row => row.CreatedAt).ThenBy(row => row.Id, StringComparer.Ordinal).Select(row => row.Row));
    }
}
