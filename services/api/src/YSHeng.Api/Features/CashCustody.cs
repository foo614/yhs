using System.Globalization;
using System.Text;
using YSHeng.Api.Domain;

namespace YSHeng.Api.Features;

public sealed record CashHandoverCreateRequest(Guid PaymentRecordId, decimal Amount, string? Notes, Guid? IdempotencyKey = null);
public sealed record CashHandoverRejectionRequest(string Reason);
public sealed record CashHandoverPaymentLookup(
    Guid PaymentRecordId,
    Guid VehicleId,
    Guid CustomerId,
    string CustomerName,
    string PlateNumber,
    string? InvoiceNumber,
    decimal NettPrice,
    decimal AvailableAmount,
    int FinanceWorkflowVersion);

public sealed record CashHandoverRegisterItem(
    Guid Id,
    Guid? PaymentRecordId,
    Guid? CollectionTransactionId,
    Guid VehicleId,
    Guid CustomerId,
    decimal Amount,
    CashHandoverStatus Status,
    long Version,
    string PlateNumber,
    string CustomerName,
    string? PaymentInvoiceNumber,
    decimal? PaymentNettPrice,
    PaymentStatus? PaymentStatus,
    CollectionStatus? CollectionStatus,
    bool TransactionMatches,
    bool CanRejectTransaction,
    string? RejectBlockReason,
    string CollectedByUserId,
    string CollectedByName,
    DateTime CollectedAt,
    DateTime? HandoverRequestedAt,
    string? HandedOverByUserId,
    string? HandedOverByName,
    string? HandedOverToUserId,
    string? HandedOverToName,
    DateTime? HandedOverAt,
    string? AcceptedByUserId,
    string? AcceptedByName,
    DateTime? AcceptedAt,
    string? RejectedByUserId,
    string? RejectedByName,
    DateTime? RejectedAt,
    string? RejectionReason,
    string? Notes,
    Guid? OfficialReceiptId,
    string? OfficialReceiptNumber,
    Guid? BookingDepositId = null, bool OfficialReceiptVoided = false);

public static class CashHandoverRegisterFactory
{
    public static CashHandoverRegisterItem Create(
        CashHandover handover,
        PaymentRecord? payment,
        CollectionTransaction? collection,
        Vehicle? vehicle,
        Customer? customer,
        IReadOnlyDictionary<string, string> actorNames)
    {
        string ActorName(string? userId) =>
            string.IsNullOrWhiteSpace(userId)
                ? ""
                : actorNames.TryGetValue(userId, out var displayName) && !string.IsNullOrWhiteSpace(displayName)
                    ? displayName
                    : userId;

        var bookingCustody = handover.BookingDepositId.HasValue;
        var rejectValidation = bookingCustody ? new ValidationResult([]) : payment is null
            ? new ValidationResult([new ValidationError("cash_handover_payment_unavailable", "The linked payment is unavailable. Escalate this custody record without changing Finance totals.")])
            : CashCustodyRules.ValidateRejectTransaction(handover, payment, collection);

        return new CashHandoverRegisterItem(
            handover.Id,
            handover.PaymentRecordId,
            handover.CollectionTransactionId,
            handover.VehicleId,
            handover.CustomerId,
            handover.Amount,
            handover.Status,
            handover.Version,
            vehicle?.PlateNumber ?? handover.VehicleId.ToString(),
            customer?.Name ?? handover.CustomerId.ToString(),
            payment?.InvoiceNumber,
            payment?.NettPrice,
            payment?.Status,
            collection?.Status,
            bookingCustody
                ? vehicle?.CustomerId == handover.CustomerId
                : payment is not null && vehicle is not null && CashCustodyRules.ValidateRecordedTransaction(handover, payment, vehicle, collection).IsValid,
            rejectValidation.IsValid,
            rejectValidation.Errors.FirstOrDefault()?.Message,
            handover.CollectedByUserId,
            ActorName(handover.CollectedByUserId),
            handover.CollectedAt,
            handover.HandoverRequestedAt,
            handover.HandedOverByUserId,
            string.IsNullOrWhiteSpace(handover.HandedOverByUserId) ? null : ActorName(handover.HandedOverByUserId),
            handover.HandedOverToUserId,
            ActorName(handover.HandedOverToUserId),
            handover.HandedOverAt,
            handover.AcceptedByUserId,
            ActorName(handover.AcceptedByUserId),
            handover.AcceptedAt,
            handover.RejectedByUserId,
            ActorName(handover.RejectedByUserId),
            handover.RejectedAt,
            handover.RejectionReason,
            handover.Notes,
            handover.OfficialReceiptId,
            handover.OfficialReceiptNumber,
            handover.BookingDepositId);
    }
}

public static class CashCustodyRules
{
    public static ValidationResult ValidateCreate(
        CashHandoverCreateRequest request,
        PaymentRecord? payment,
        Vehicle? vehicle,
        FinanceInvoice? invoice = null,
        IEnumerable<CollectionTransaction>? collections = null)
    {
        var errors = new List<ValidationError>();
        if (payment is null) errors.Add(new("payment_not_found", "Cash handover must reference an existing payment."));
        if (vehicle is null) errors.Add(new("vehicle_not_found", "Cash handover payment must reference an existing vehicle."));
        else if (vehicle.CustomerId is null) errors.Add(new("customer_required", "Cash handover vehicle must be linked to a customer."));
        if (request.Amount <= 0) errors.Add(new("cash_handover_amount_invalid", "Cash handover amount must be greater than zero."));
        if (request.Amount != decimal.Round(request.Amount, 2, MidpointRounding.AwayFromZero)) errors.Add(new("cash_handover_amount_precision_invalid", "Cash handover amount must use no more than two decimal places."));
        if (request.Notes?.Trim().Length > 1000) errors.Add(new("cash_handover_notes_too_long", "Cash handover notes must be 1,000 characters or fewer."));
        if (payment is null) return new ValidationResult(errors);

        if (payment.FinanceWorkflowVersion == 2)
        {
            if (request.IdempotencyKey is null || request.IdempotencyKey == Guid.Empty)
            {
                errors.Add(new("cash_handover_idempotency_key_required", "Finance V2 cash collection requires a non-empty retry key."));
            }
            errors.AddRange(FinanceV2Rules.ValidateCanonicalBuyer(payment, invoice, vehicle).Errors);
            if (!FinanceV2Rules.HasApprovedVariance(payment))
            {
                errors.Add(new("finance_variance_approval_required", "Admin approval is required before recording cash for an NCD or adjusted nett price."));
            }
            if (request.Amount > FinanceV2Rules.AvailableToAllocate(payment, collections ?? []))
            {
                errors.Add(new("cash_handover_over_allocation", "Cash amount exceeds the remaining invoice balance available to collect."));
            }
        }
        else
        {
            if (payment.Status == PaymentStatus.Reconciled) errors.Add(new("cash_handover_payment_reconciled", "Cash custody cannot start after the payment is already reconciled."));
            if (request.Amount != payment.NettPrice) errors.Add(new("cash_handover_amount_mismatch", "Legacy cash handover amount must match the payment nett price."));
        }
        return new ValidationResult(errors);
    }

    public static ValidationResult ValidateResponsibleSales(PaymentRecord payment, string actorUserId) =>
        payment.FinanceWorkflowVersion != 2 || string.Equals(payment.SalesAgentUserId, actorUserId, StringComparison.Ordinal)
            ? new ValidationResult([])
            : new ValidationResult([new ValidationError("cash_handover_responsible_sales_required", "Only the Broker assigned to this Finance V2 sale can record its physical cash.")]);

    public static ValidationResult ValidateRejectTransaction(CashHandover handover, PaymentRecord payment, CollectionTransaction? collection)
    {
        if (payment.FinanceWorkflowVersion != 2) return new ValidationResult([]);
        var valid = handover.PaymentRecordId == payment.Id &&
            handover.CollectionTransactionId is not null &&
            collection is not null &&
            collection.Id == handover.CollectionTransactionId &&
            collection.PaymentRecordId == payment.Id &&
            collection.Method == CollectionMethod.Cash &&
            collection.Status == CollectionStatus.Pending;
        return valid
            ? new ValidationResult([])
            : new ValidationResult([new ValidationError("cash_handover_collection_link_mismatch", "The linked pending cash collection is unavailable. Escalate this custody record without changing Finance totals.")]);
    }

    public static CollectionTransaction CreateV2Collection(CashHandoverCreateRequest request, string actorUserId, DateTime now) =>
        FinanceV2Rules.CreateCollection(
            request.PaymentRecordId,
            new CreateCollectionRequest(request.Amount, CollectionMethod.Cash, null, AutoCountDateRules.SingaporeAccountingDate(now), request.Notes, FinancingStatus.NotApplicable, request.IdempotencyKey),
            actorUserId,
            now);

    public static bool IsExactV2Retry(CollectionTransaction collection, CashHandoverCreateRequest request) =>
        collection.Method == CollectionMethod.Cash &&
        collection.Amount == decimal.Round(request.Amount, 2, MidpointRounding.AwayFromZero) &&
        string.Equals(collection.Notes ?? "", request.Notes?.Trim() ?? "", StringComparison.Ordinal);

    public static ValidationResult ValidateRequestHandover(CashHandover handover, string actorUserId) =>
        ValidateCollectorAction(handover, actorUserId, CashHandoverStatus.ReceivedBySales, "cash_handover_request_invalid", "Only the recorded collector can request this cash handover.");

    public static ValidationResult ValidateHandOver(CashHandover handover, string actorUserId) =>
        ValidateFinanceAction(handover, actorUserId, CashHandoverStatus.PendingHandover, "cash_handover_transfer_invalid", "Cash handover must be pending before Finance records physical receipt.");

    public static ValidationResult ValidateAccept(CashHandover handover, string actorUserId) =>
        ValidateFinanceAction(handover, actorUserId, CashHandoverStatus.HandedOver, "cash_handover_accept_invalid", "Cash handover must be handed over before it can be accepted.", requireIndependentChecker: true);

    public static ValidationResult ValidateRecordedTransaction(CashHandover handover, PaymentRecord payment, Vehicle vehicle, CollectionTransaction? collection)
    {
        var errors = new List<ValidationError>();
        if (handover.PaymentRecordId != payment.Id || handover.VehicleId != payment.VehicleId)
        {
            errors.Add(new("cash_handover_payment_link_mismatch", "Cash handover no longer matches the recorded payment and vehicle."));
        }
        if (vehicle.Id != handover.VehicleId || vehicle.CustomerId != handover.CustomerId || payment.CustomerId is { } paymentCustomerId && paymentCustomerId != handover.CustomerId)
        {
            errors.Add(new("cash_handover_customer_link_mismatch", "Cash handover no longer matches the vehicle's confirmed customer."));
        }
        if (payment.FinanceWorkflowVersion == 2)
        {
            if (handover.CollectionTransactionId is null || collection is null || collection.Id != handover.CollectionTransactionId || collection.PaymentRecordId != payment.Id || collection.Method != CollectionMethod.Cash)
            {
                errors.Add(new("cash_handover_collection_link_mismatch", "Finance V2 cash handover no longer matches its collection transaction."));
            }
            else
            {
                if (collection.Amount != handover.Amount) errors.Add(new("cash_handover_amount_mismatch", "Cash handover amount no longer matches the linked collection."));
                var expectedStatus = handover.Status switch
                {
                    CashHandoverStatus.Receipted => CollectionStatus.Reconciled,
                    CashHandoverStatus.Rejected => CollectionStatus.Reversed,
                    _ => CollectionStatus.Pending
                };
                if (collection.Status != expectedStatus) errors.Add(new("cash_handover_collection_status_mismatch", "Cash custody and Finance V2 collection states no longer match."));
            }
        }
        else if (handover.Amount != payment.NettPrice)
        {
            errors.Add(new("cash_handover_amount_mismatch", "Cash handover amount no longer matches the legacy payment nett price."));
        }
        return new ValidationResult(errors);
    }

    public static ValidationResult ValidateReject(CashHandover handover, string actorUserId, string? reason)
    {
        var result = ValidateFinanceAction(handover, actorUserId, CashHandoverStatus.HandedOver, "cash_handover_reject_invalid", "Cash handover must be handed over before it can be rejected.", requireIndependentChecker: true);
        var errors = result.Errors.ToList();
        if (string.IsNullOrWhiteSpace(reason)) errors.Add(new("cash_handover_rejection_reason_required", "A rejection reason is required."));
        else if (reason.Trim().Length > 1000) errors.Add(new("cash_handover_rejection_reason_too_long", "Rejection reason must be 1,000 characters or fewer."));
        return new ValidationResult(errors);
    }

    public static ValidationResult ValidateLegacyPaymentUpdate(PaymentRecord existing, PaymentRecord update, CashHandover? handover)
    {
        if (handover is null) return new ValidationResult([]);
        var errors = new List<ValidationError>();
        if (existing.VehicleId != update.VehicleId) errors.Add(new("cash_handover_payment_vehicle_locked", "Payment vehicle cannot change after physical cash has been recorded."));
        if (existing.NettPrice != update.NettPrice) errors.Add(new("cash_handover_payment_amount_locked", "Payment nett price cannot change after physical cash has been recorded."));
        if (update.Status == PaymentStatus.Reconciled && handover.Status != CashHandoverStatus.Receipted) errors.Add(new("cash_handover_custody_incomplete", "Physical cash must be accepted into Finance custody before this payment can be reconciled."));
        return new ValidationResult(errors);
    }

    public static ValidationResult ValidateVehicleUpdate(Vehicle existing, Vehicle update, CashHandover? handover) =>
        handover is null || existing.CustomerId == update.CustomerId
            ? new ValidationResult([])
            : new ValidationResult([new ValidationError("cash_handover_customer_locked", "Vehicle customer cannot change after physical cash has been recorded.")]);

    private static ValidationResult ValidateCollectorAction(CashHandover handover, string actorUserId, CashHandoverStatus expectedStatus, string code, string message)
    {
        var errors = new List<ValidationError>();
        if (handover.Status != expectedStatus) errors.Add(new(code, message));
        if (!string.Equals(handover.CollectedByUserId, actorUserId, StringComparison.Ordinal)) errors.Add(new("cash_handover_collector_required", "Only the recorded collector can perform this action."));
        return new ValidationResult(errors);
    }

    private static ValidationResult ValidateFinanceAction(CashHandover handover, string actorUserId, CashHandoverStatus expectedStatus, string code, string message, bool requireIndependentChecker = false)
    {
        var errors = new List<ValidationError>();
        if (handover.Status != expectedStatus) errors.Add(new(code, message));
        if (string.Equals(handover.CollectedByUserId, actorUserId, StringComparison.Ordinal)) errors.Add(new("cash_handover_self_approval_forbidden", "The collector cannot receive, accept, or reject their own cash handover."));
        if (requireIndependentChecker && string.IsNullOrWhiteSpace(handover.HandedOverToUserId)) errors.Add(new("cash_handover_receiver_required", "Finance receipt must identify the receiving user before custody can be accepted or rejected."));
        if (requireIndependentChecker && string.Equals(handover.HandedOverToUserId, actorUserId, StringComparison.Ordinal)) errors.Add(new("cash_handover_checker_required", "A different Finance or Admin user must accept or reject custody."));
        return new ValidationResult(errors);
    }
}

public static class OfficialReceiptFactory
{
    public static OfficialReceipt CreateForBookingDeposit(BookingDeposit deposit, Vehicle vehicle, Customer customer,
        CashHandover? handover, string createdBy, DateTime now)
    {
        var receipt = new OfficialReceipt
        {
            BookingDepositId = deposit.Id,
            CashHandoverId = handover?.Id,
            EvidenceDocumentId = deposit.EvidenceDocumentId,
            ReceiptNumber = $"YSB-{deposit.ReceivedDate:yyyyMMdd}-{deposit.Id:N}",
            Amount = deposit.Amount,
            CreatedBy = createdBy,
            CreatedAt = now
        };
        var issuer = deposit.AccountingBook == InspectionCompany.YSHengAuto ? "YS Heng Auto" : "YS Heng Automotive";
        return receipt with
        {
            Content = CreatePdf(receipt, $"{deposit.PlateNumber} {vehicle.Make} {vehicle.Model} {vehicle.Year}".Trim(),
                deposit.CustomerName, customer.Phone, deposit.Method == CollectionMethod.Cash ? "Cash" : "Bank transfer",
                deposit.Reference, createdBy, bookingIssuer: issuer, receivedDate: deposit.ReceivedDate)
        };
    }

    public static OfficialReceipt Create(CashHandover handover, Vehicle vehicle, Customer customer, string createdBy, DateTime now)
    {
        var receiptNumber = $"YSR-{now:yyyyMMdd}-{handover.Id.ToString("N")[..6].ToUpperInvariant()}";
        var receipt = new OfficialReceipt
        {
            CashHandoverId = handover.Id,
            PaymentRecordId = handover.PaymentRecordId,
            ReceiptNumber = receiptNumber,
            Amount = handover.Amount,
            CreatedBy = createdBy,
            CreatedAt = now
        };

        return receipt with { Content = CreatePdf(receipt, $"{vehicle.PlateNumber} {vehicle.Make} {vehicle.Model} {vehicle.Year}".Trim(), customer.Name, customer.Phone, "Cash", handover.Notes, createdBy) };
    }

    public static OfficialReceipt CreateForCollection(
        CollectionTransaction collection,
        PaymentRecord payment,
        FinanceInvoice invoice,
        DocumentBlob evidence,
        string createdBy,
        DateTime now,
        TradeInAllocation? tradeIn = null)
    {
        var receipt = new OfficialReceipt
        {
            CollectionTransactionId = collection.Id,
            FinanceInvoiceId = invoice.Id,
            EvidenceDocumentId = evidence.Id,
            PaymentRecordId = payment.Id,
            ReceiptNumber = $"YSR-{collection.ReceivedDate:yyyyMMdd}-{collection.Id.ToString("N")[..6].ToUpperInvariant()}",
            Amount = collection.Amount,
            CreatedBy = createdBy,
            CreatedAt = now
        };
        var evidenceReference = string.IsNullOrWhiteSpace(collection.Reference)
            ? evidence.FileName
            : $"{collection.Reference.Trim()} / {evidence.FileName}";
        if (tradeIn is not null)
            evidenceReference = $"{tradeIn.TradeInPlateNumber} / {tradeIn.PurchaseInvoiceNumber} / {evidenceReference}";
        return receipt with
        {
            Content = CreatePdf(receipt, $"{invoice.VehiclePlateNumber} {invoice.VehicleDescription}".Trim(), invoice.CustomerName, invoice.CustomerPhone,
                tradeIn is null ? collection.Method.ToString() : "Trade-in credit (noncash)", evidenceReference, createdBy, tradeIn is not null)
        };
    }

    private static byte[] CreatePdf(OfficialReceipt receipt, string vehicle, string customer, string? customerPhone, string method,
        string? evidenceReference, string acceptedBy, bool isTradeIn = false, string? bookingIssuer = null, DateOnly? receivedDate = null)
    {
        var customerName = Clean(customer);
        var customerContact = Clean(customerPhone, "Not provided");
        var vehicleDescription = Clean(vehicle);
        var paymentMethod = Clean(method);
        var evidence = Clean(evidenceReference, "Verified payment evidence");
        var checker = Clean(acceptedBy);
        var continuationLines = ContinuationLines(
            ("CUSTOMER", customerName, 220d, 11d, 2),
            ("CONTACT", customerContact, 220d, 11d, 2),
            ("VEHICLE", vehicleDescription, 220d, 11d, 2),
            ("PAYMENT METHOD", paymentMethod, 220d, 11d, 2),
            ("EVIDENCE REFERENCE", evidence, 470d, 10d, 2),
            ("CONFIRMED BY", checker, 220d, 11d, 2));
        var continuationChunks = continuationLines.Chunk(34).ToList();
        var pageCount = 1 + continuationChunks.Count;
        var page = new StringBuilder();
        BrandedPdf.Header(page, "OFFICIAL RECEIPT", receipt.ReceiptNumber, bookingIssuer is not null ? "BOOKING DEPOSIT" : isTradeIn ? "TRADE-IN CREDIT" : "PAID");
        BrandedPdf.Text(page, 36, 696, 19, bookingIssuer is not null ? "Booking Deposit Receipt" : "Official Receipt", bold: true, color: BrandedPdf.Dark);
        BrandedPdf.Text(page, 36, 678, 10, bookingIssuer is not null ? $"Issued by {bookingIssuer} for a verified booking deposit." : isTradeIn
            ? "Issued after Finance verified and applied the trade-in credit."
            : "Issued after Finance verified and reconciled the received payment.", color: BrandedPdf.Muted);

        BrandedPdf.Fill(page, 36, 564, 523, 88, BrandedPdf.PaleGray);
        Field(page, 56, 626, "RECEIPT NUMBER", receipt.ReceiptNumber, bookingIssuer is null ? 11 : 8.5);
        Field(page, 315, 626, bookingIssuer is not null ? "PAYMENT DATE" : "RECEIPT DATE",
            receivedDate?.ToString("dd MMMM yyyy", CultureInfo.InvariantCulture) ?? receipt.CreatedAt.ToString("dd MMMM yyyy", CultureInfo.InvariantCulture));
        Field(page, 56, 590, "CUSTOMER", Fit(customerName, 220, 11, 2));
        Field(page, 315, 590, "CONTACT", Fit(customerContact, 220, 11, 2));

        BrandedPdf.Text(page, 36, 536, 9, "PAYMENT DETAILS", bold: true, color: BrandedPdf.Navy);
        BrandedPdf.Fill(page, 36, 414, 523, 102, "0.99 0.99 0.99");
        Field(page, 56, 491, "VEHICLE", Fit(vehicleDescription, 220, 11, 2));
        Field(page, 315, 491, "PAYMENT METHOD", Fit(paymentMethod, 220, 11, 2));
        BrandedPdf.Text(page, 56, 451, 8, "EVIDENCE REFERENCE", bold: true, color: BrandedPdf.Muted);
        BrandedPdf.TextBlock(page, 56, 434, 10, Fit(evidence, 470, 10, 2), 470, 14, 2, BrandedPdf.Dark);

        BrandedPdf.Fill(page, 36, 292, 523, 92, BrandedPdf.PaleBlue);
        BrandedPdf.Text(page, 56, 352, 9, isTradeIn ? "AMOUNT OFFSET" : "AMOUNT RECEIVED", bold: true, color: BrandedPdf.Blue);
        BrandedPdf.Text(page, 56, 319, 25, $"RM {receipt.Amount:N2}", bold: true, color: BrandedPdf.Navy);
        BrandedPdf.Text(page, 315, 352, 9, "CONFIRMED BY", bold: true, color: BrandedPdf.Blue);
        BrandedPdf.TextBlock(page, 315, 329, 11, Fit(checker, 220, 11, 2), 220, 15, 2, BrandedPdf.Dark);

        BrandedPdf.Line(page, 36, 258, 559, 258, BrandedPdf.Rule);
        BrandedPdf.Text(page, 36, 232, 10, "PAYMENT ACKNOWLEDGEMENT", bold: true, color: BrandedPdf.Navy);
        BrandedPdf.TextBlock(page, 36, 211, 9, bookingIssuer is not null
            ? "This receipt acknowledges the booking deposit for the vehicle shown above. Keep this receipt for reference when your sales invoice is issued."
            : isTradeIn
            ? "This receipt acknowledges the trade-in credit applied to the sale shown above. Keep it with the related Sales Invoice for your records."
            : "This receipt acknowledges the amount received for the vehicle shown above. Keep it with the related Sales Invoice for your records.", 523, 14, 3, BrandedPdf.Muted);
        BrandedPdf.Footer(page, receipt.ReceiptNumber, 1, pageCount, "YS Heng - Customer copy");

        var searchable = new[] { receipt.ReceiptNumber, customer, customerPhone ?? "", vehicle, method, evidenceReference ?? "", acceptedBy, bookingIssuer ?? "" };
        var pages = new List<string> { page.ToString() };
        foreach (var (chunk, index) in continuationChunks.Select((chunk, index) => (chunk, index)))
        {
            var continuation = new StringBuilder();
            BrandedPdf.Header(continuation, "OFFICIAL RECEIPT", receipt.ReceiptNumber, continued: true);
            BrandedPdf.Text(continuation, 36, 696, 16, "Full receipt details", bold: true, color: BrandedPdf.Dark);
            var y = 664d;
            foreach (var line in chunk)
            {
                BrandedPdf.Text(continuation, 46, y, 9.5, line, color: BrandedPdf.Dark);
                y -= 17;
            }
            BrandedPdf.Footer(continuation, receipt.ReceiptNumber, index + 2, pageCount, "YS Heng - Customer copy");
            pages.Add(continuation.ToString());
        }
        return BrandedPdf.Create(pages, searchable);
    }

    private static void Field(StringBuilder page, double x, double y, string label, string value, double size = 11)
    {
        BrandedPdf.Text(page, x, y, 8, label, bold: true, color: BrandedPdf.Muted);
        BrandedPdf.TextBlock(page, x, y - 17, size, value, 220, 14, 2, BrandedPdf.Dark);
    }

    private static string Clean(string? value, string fallback = "") =>
        string.IsNullOrWhiteSpace(value) ? fallback : value.Replace('\r', ' ').Replace('\n', ' ').Trim();

    private static string Fit(string value, double width, double size, int maximumLines)
    {
        var lines = BrandedPdf.WrapToWidth(value, size, width).ToList();
        if (lines.Count <= maximumLines) return value;
        var candidate = string.Join(' ', lines.Take(maximumLines)).TrimEnd('.', ' ') + "...";
        while (candidate.Length > 3 && BrandedPdf.WrapToWidth(candidate, size, width).Count() > maximumLines)
            candidate = candidate[..^4].TrimEnd() + "...";
        return candidate;
    }

    private static IReadOnlyList<string> ContinuationLines(params (string Label, string Value, double Width, double Size, int MaximumLines)[] fields)
    {
        var result = new List<string>();
        foreach (var field in fields)
        {
            var wrapped = BrandedPdf.WrapToWidth(field.Value, field.Size, field.Width).ToList();
            if (wrapped.Count <= field.MaximumLines) continue;
            result.Add(field.Label);
            result.AddRange(BrandedPdf.WrapToWidth(field.Value, 9.5, 500));
            result.Add("");
        }
        return result;
    }
}
