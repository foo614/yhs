using System.Diagnostics;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using YSHeng.Api.Data;
using YSHeng.Api.Domain;

namespace YSHeng.Api.Features;

public sealed record WhatsAppDisbursementDetails(string InvoiceNumber, decimal Amount, string BankReference, DateOnly PaymentDate);

public enum DisbursementPostingCode
{
    Posted,
    AlreadyPosted,
    Unauthorized,
    Expired,
    InvalidDetails,
    InvalidEvidence,
    EvidenceConflict,
    InvoiceNotFound,
    InvoiceMismatch,
    ReferenceConflict,
    Reversed,
    PendingAmbiguous,
    OverAllocation,
    RequiresPortal
}

public sealed record WhatsAppDisbursementResult(
    DisbursementPostingCode Code,
    Guid? CollectionId = null,
    string? ReceiptNumber = null,
    decimal? Balance = null,
    string? VehiclePlate = null);

public static class WhatsAppDisbursementPosting
{
    private const CollectionMethod Method = CollectionMethod.BankDisbursement;

    public static async Task<WhatsAppDisbursementResult> PostAsync(
        AppDbContext db, WhatsAppAssistantOptions options, Guid bindingId, string staffUserId, long now,
        Guid requestId, WhatsAppDisbursementDetails details, WhatsAppDownloadedMedia receipt,
        bool whatsappCaptureEnabled, CancellationToken ct = default, long? expiresAt = null)
    {
        var started = Stopwatch.GetTimestamp();
        if (!await IsBossAdminAsync(db, options, bindingId, staffUserId, now, ct))
            return new(DisbursementPostingCode.Unauthorized);

        var invoiceNumber = details.InvoiceNumber.Trim();
        var normalizedReference = FinanceV2Rules.NormalizeReference(details.BankReference);
        var accountingDate = AutoCountDateRules.SingaporeAccountingDate(DateTimeOffset.FromUnixTimeSeconds(now).UtcDateTime);
        if (requestId == Guid.Empty || invoiceNumber.Length is 0 or > 100 || details.InvoiceNumber.Any(char.IsControl) ||
            details.Amount <= 0 || decimal.Round(details.Amount, 2) != details.Amount ||
            normalizedReference is null || normalizedReference.Length > 200 || details.BankReference.Any(char.IsControl) ||
            details.PaymentDate == default || details.PaymentDate > accountingDate)
            return new(DisbursementPostingCode.InvalidDetails);

        var extension = receipt.MimeType switch
        {
            "application/pdf" => ".pdf",
            "image/jpeg" => ".jpg",
            "image/png" => ".png",
            _ => null
        };
        if (extension is null || receipt.Content.LongLength is 0 or > UploadPolicy.DocumentLimit ||
            !UploadPolicy.ValidateCollectionEvidenceContent(receipt.FileName, receipt.MimeType, receipt.Content).Result.IsValid)
            return new(DisbursementPostingCode.InvalidEvidence);
        var checksum = Convert.ToHexString(SHA256.HashData(receipt.Content));

        var invoiceIds = await db.FinanceInvoices.AsNoTracking().Where(item => item.InvoiceNumber == invoiceNumber)
            .Select(item => new { item.Id, item.VehicleId, item.PaymentRecordId }).Take(2).ToListAsync(ct);
        if (invoiceIds.Count == 0) return new(DisbursementPostingCode.InvoiceNotFound);
        if (invoiceIds.Count != 1) return new(DisbursementPostingCode.InvoiceMismatch);

        var target = invoiceIds[0];
        // Share the vehicle and bank-reference locks with Portal collection, document and reversal actions.
        await using var transaction = await DeliveryConcurrencyLock.BeginVehiclesAsync(db, [target.VehicleId]);
        var payment = await FinanceApi.LockPaymentAsync(db, target.PaymentRecordId);
        var vehicle = await FinanceApi.LockVehicleAsync(db, target.VehicleId);
        var invoice = await db.FinanceInvoices.AsNoTracking().SingleOrDefaultAsync(item =>
            item.Id == target.Id && item.InvoiceNumber == invoiceNumber, ct);
        if (payment is null || invoice is null || vehicle is null ||
            invoice.Amount != payment.NettPrice || payment.InvoiceNumber != invoiceNumber ||
            !FinanceV2Rules.ValidateCanonicalBuyer(payment, invoice, vehicle).IsValid)
            return new(DisbursementPostingCode.InvoiceMismatch);

        await FinanceApi.LockCollectionReferenceAsync(db, Method, normalizedReference);
        var currentTime = now + (long)Stopwatch.GetElapsedTime(started).TotalSeconds;
        if (expiresAt <= currentTime) return new(DisbursementPostingCode.Expired);
        if (!await IsBossAdminAsync(db, options, bindingId, staffUserId, currentTime, ct))
            return new(DisbursementPostingCode.Unauthorized);

        var collections = await db.CollectionTransactions.Where(item => item.PaymentRecordId == payment.Id).ToListAsync(ct);
        var priorRequest = collections.SingleOrDefault(item => item.IdempotencyKey == requestId);
        if (priorRequest is { Status: CollectionStatus.Reversed }) return new(DisbursementPostingCode.Reversed);
        if (priorRequest is not null && (priorRequest.Method != Method || priorRequest.NormalizedReference != normalizedReference))
            return new(DisbursementPostingCode.ReferenceConflict);

        var referenceQuery = db.CollectionTransactions.AsNoTracking().Where(item =>
            item.Method == Method && item.NormalizedReference == normalizedReference);
        var activeReferences = await referenceQuery.Where(item => item.Status != CollectionStatus.Reversed).Take(2).ToListAsync(ct);
        if (activeReferences.Count > 1) return new(DisbursementPostingCode.PendingAmbiguous);
        if (activeReferences.SingleOrDefault() is { } reference && reference.PaymentRecordId != payment.Id)
            return new(DisbursementPostingCode.ReferenceConflict);
        if (activeReferences.Count == 0 && await referenceQuery.AnyAsync(item => item.Status == CollectionStatus.Reversed, ct))
            return new(DisbursementPostingCode.Reversed);

        var existing = activeReferences.Count == 0 ? null : collections.Single(item => item.Id == activeReferences[0].Id);
        if (existing is not null && (existing.Amount != details.Amount || existing.ReceivedDate != details.PaymentDate))
            return new(DisbursementPostingCode.ReferenceConflict);

        var existingId = existing?.Id;
        var linkedEvidence = db.DocumentBlobs.AsNoTracking().Where(item =>
            item.CollectionTransactionId == existingId && item.PaymentRecordId == payment.Id && item.VehicleId == vehicle.Id &&
            (item.Category == FileCategory.PaymentReceipt || item.Category == FileCategory.PaymentInvoice));
        var recordedReceipt = existing is null ? null : await db.OfficialReceipts.AsNoTracking()
            .SingleOrDefaultAsync(item => item.CollectionTransactionId == existing.Id, ct);
        if (existing is { Status: CollectionStatus.Reconciled })
        {
            if (recordedReceipt is null || recordedReceipt.IsVoided || existing.OfficialReceiptVoided ||
                recordedReceipt.Id != existing.OfficialReceiptId || recordedReceipt.PaymentRecordId != payment.Id ||
                recordedReceipt.FinanceInvoiceId != invoice.Id || recordedReceipt.Amount != details.Amount)
                return new(DisbursementPostingCode.RequiresPortal);
            if (!await linkedEvidence.AnyAsync(item => item.Id == recordedReceipt.EvidenceDocumentId && item.Checksum == checksum, ct))
                return new(DisbursementPostingCode.ReferenceConflict);
            return new(DisbursementPostingCode.AlreadyPosted, existing.Id, recordedReceipt.ReceiptNumber,
                FinanceV2Rules.Balance(payment, collections), vehicle.PlateNumber);
        }
        if (recordedReceipt is not null || existing is { Status: not CollectionStatus.Pending } ||
            existing is { OfficialReceiptId: not null } || existing is { OfficialReceiptVoided: true })
            return new(DisbursementPostingCode.RequiresPortal);

        var evidenceUsedForOtherReference = await (
            from evidenceDocument in db.DocumentBlobs.AsNoTracking()
            join linkedCollection in db.CollectionTransactions.AsNoTracking()
                on evidenceDocument.CollectionTransactionId equals (Guid?)linkedCollection.Id
            where evidenceDocument.PaymentRecordId == payment.Id && evidenceDocument.VehicleId == vehicle.Id &&
                evidenceDocument.Checksum == checksum && linkedCollection.PaymentRecordId == payment.Id &&
                linkedCollection.NormalizedReference != normalizedReference &&
                (evidenceDocument.Category == FileCategory.PaymentReceipt || evidenceDocument.Category == FileCategory.PaymentInvoice)
            select evidenceDocument.Id).AnyAsync(ct);
        if (evidenceUsedForOtherReference) return new(DisbursementPostingCode.EvidenceConflict);

        var request = new CreateCollectionRequest(details.Amount, Method, details.BankReference, details.PaymentDate,
            Notes: null, FinancingStatus: null, IdempotencyKey: requestId);
        var validation = FinanceV2Rules.ValidateCollectionCreate(payment, invoice, request, collections.Where(item => item.Id != existingId));
        if (!validation.IsValid)
            return new(validation.Errors.Any(error => error.Code == "collection_over_allocation")
                ? DisbursementPostingCode.OverAllocation : DisbursementPostingCode.RequiresPortal);
        var reserved = await BookingDeposits.UnlinkedAmountAsync(db, vehicle.Id, ct);
        if (reserved > 0 && details.Amount > FinanceV2Rules.AvailableToAllocate(payment, collections.Where(item => item.Id != existingId)) - reserved)
            return new(DisbursementPostingCode.OverAllocation);

        var postedAt = DateTimeOffset.FromUnixTimeSeconds(currentTime).UtcDateTime;
        var collection = existing ?? FinanceV2Rules.CreateCollection(payment.Id, request, staffUserId, postedAt);
        if (!FinanceV2Rules.ValidateCollectionDocumentUpload(payment, collection, vehicle.Id, payment.Id).IsValid)
            return new(DisbursementPostingCode.RequiresPortal);
        if (collection.FinancingStatus == FinancingStatus.Pending)
        {
            if (!FinanceV2Rules.ValidateFinancingTransition(collection, FinancingStatus.Approved).IsValid)
                return new(DisbursementPostingCode.RequiresPortal);
            collection = collection with { FinancingStatus = FinancingStatus.Approved };
        }
        if (!FinanceV2Rules.ValidateFinancingTransition(collection, FinancingStatus.Disbursed).IsValid)
            return new(DisbursementPostingCode.RequiresPortal);
        collection = collection with { FinancingStatus = FinancingStatus.Disbursed };
        if (!FinanceV2Rules.ValidateReconcile(payment, collection, staffUserId, hasLinkedEvidence: true).IsValid)
            return new(DisbursementPostingCode.RequiresPortal);

        var evidence = existing is null ? null : await linkedEvidence
            .Where(item => item.Checksum == checksum).OrderBy(item => item.UploadedAt).FirstOrDefaultAsync(ct);
        if (!await TryLockPostingAuthorityAsync(db, bindingId, staffUserId, ct))
            return new(DisbursementPostingCode.Unauthorized);
        var mutationTime = now + (long)Stopwatch.GetElapsedTime(started).TotalSeconds;
        if (expiresAt <= mutationTime) return new(DisbursementPostingCode.Expired);
        if (!await IsBossAdminAsync(db, options, bindingId, staffUserId, mutationTime, ct))
            return new(DisbursementPostingCode.Unauthorized);

        if (evidence is null)
        {
            evidence = new DocumentBlob
            {
                VehicleId = vehicle.Id,
                PaymentRecordId = payment.Id,
                CollectionTransactionId = collection.Id,
                Category = FileCategory.PaymentReceipt,
                FileName = "bank-receipt" + extension,
                MimeType = receipt.MimeType,
                Content = receipt.Content,
                Checksum = checksum,
                UploadedBy = staffUserId,
                UploadedAt = postedAt
            };
            db.DocumentBlobs.Add(evidence);
            ApiAudit.Add(db, staffUserId, "vehicle.document.uploaded", nameof(DocumentBlob), evidence.Id);
        }

        var officialReceipt = OfficialReceiptFactory.CreateForCollection(collection, payment, invoice, evidence, staffUserId, postedAt);
        db.OfficialReceipts.Add(officialReceipt);
        var posted = collection with
        {
            Status = CollectionStatus.Reconciled,
            ReconciledBy = staffUserId,
            ReconciledAt = postedAt,
            OfficialReceiptId = officialReceipt.Id,
            OfficialReceiptNumber = officialReceipt.ReceiptNumber
        };
        if (existing is null)
        {
            db.CollectionTransactions.Add(posted);
            ApiAudit.Add(db, staffUserId, "finance.collectionRecorded", nameof(CollectionTransaction), posted.Id);
        }
        else
        {
            db.Entry(existing).CurrentValues.SetValues(posted);
        }

        if (existing?.FinancingStatus != FinancingStatus.Disbursed)
            ApiAudit.Add(db, staffUserId, "finance.collectionFinancingStatusUpdated", nameof(CollectionTransaction), posted.Id);
        ApiAudit.Add(db, staffUserId, "finance.collectionReconciled", nameof(CollectionTransaction), posted.Id);
        ApiAudit.Add(db, staffUserId, "finance.collectionDisbursedByWhatsApp", nameof(CollectionTransaction), posted.Id);
        ApiAudit.Add(db, staffUserId, "officialReceipt.generated", nameof(OfficialReceipt), officialReceipt.Id);
        await WhatsAppBusinessEvents.StageReceiptAsync(db, officialReceipt, whatsappCaptureEnabled, staffUserId, ct);
        await WhatsAppWorkflowEvents.StageAsync(db, WhatsAppWorkflowEvents.OfficialReceiptIssued, officialReceipt.Id,
            1, vehicle, staffUserId, mutationTime, ct);
        await FinanceApi.ApplyCollectionMutationAsync(db, posted);

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return new(DisbursementPostingCode.Posted, posted.Id, officialReceipt.ReceiptNumber,
            FinanceV2Rules.Balance(payment, collections.Where(item => item.Id != posted.Id).Append(posted)), vehicle.PlateNumber);
    }

    private static async Task<bool> IsBossAdminAsync(
        AppDbContext db, WhatsAppAssistantOptions options, Guid bindingId, string staffUserId, long now, CancellationToken ct) =>
        await WhatsAppStaffBindings.ResolveAsync(db, options, bindingId, now, ct) is { } identity &&
        identity.Binding.StaffUserId == staffUserId && identity.Binding.VerifiedAt > 0 && identity.Roles.Contains("BossAdmin");

    private static async Task<bool> TryLockPostingAuthorityAsync(AppDbContext db, Guid bindingId, string staffUserId, CancellationToken ct)
    {
        try
        {
            // Hold the live authorization rows until commit. NOWAIT lets ongoing STOP or Identity changes
            // finish without waiting for a lock another writer may already hold in its own transaction.
            var matches = await db.Database.SqlQuery<int>($"""
                SELECT 1 AS "Value" FROM "WhatsAppStaffBindings" AS binding
                JOIN "AspNetUsers" AS staff ON staff."Id" = binding."StaffUserId"
                JOIN "AspNetUserRoles" AS membership ON membership."UserId" = staff."Id"
                JOIN "AspNetRoles" AS role ON role."Id" = membership."RoleId"
                WHERE binding."Id" = {bindingId} AND staff."Id" = {staffUserId}
                    AND binding."RevokedAt" IS NULL AND role."Name" = 'BossAdmin'
                FOR SHARE OF binding, staff, membership, role NOWAIT
                """).ToListAsync(ct);
            return matches.Count == 1;
        }
        catch (Exception exception) when (exception.GetBaseException() is PostgresException { SqlState: PostgresErrorCodes.LockNotAvailable })
        {
            // Leaving the posting transaction rolls it back before any financial changes are tracked.
            return false;
        }
    }
}
