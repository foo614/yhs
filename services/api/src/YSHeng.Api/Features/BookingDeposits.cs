using System.Globalization;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using YSHeng.Api.Data;
using YSHeng.Api.Domain;

namespace YSHeng.Api.Features;

internal sealed record LinkBookingDepositRequest(Guid PaymentRecordId, InspectionCompany? AccountingBook);
internal sealed record CancelBookingDepositRequest(string Outcome, bool? AlreadyPosted, string Reference, string Reason);

internal static class BookingDeposits
{
    private const string Route = "/booking-deposits";

    public static void MapRoutes(RouteGroupBuilder backOffice)
    {
        var loanLinks = backOffice.MapGroup("/loan-booking-deposits").RequireAuthorization(policy => policy.RequireRole("BossAdmin", "Sales", "Loan"));
        loanLinks.MapGet("/{loanId:guid}", LoanLinkOptionsAsync);
        loanLinks.MapPost("/{loanId:guid}/{id:guid}/link", LinkFromLoanAsync);
        var vehicleLinks = backOffice.MapGroup("/vehicle-booking-deposits").RequireAuthorization(policy => policy.RequireRole("BossAdmin", "Sales"));
        vehicleLinks.MapGet("/{vehicleId:guid}", VehicleLinkOptionsAsync);
        vehicleLinks.MapPost("/{vehicleId:guid}/{id:guid}/link", LinkFromVehicleAsync);
        var group = backOffice.MapGroup(Route).RequireAuthorization("CashCustody");
        group.MapGet("", async (AppDbContext db, HttpContext context, CancellationToken ct) =>
        {
            var actor = StaffIdentity.CurrentUserId(context);
            var rows = db.BookingDeposits.AsNoTracking();
            if (!CanFinance(context)) rows = rows.Where(row => row.CreatedBy == actor);
            return Results.Ok(await LoadResponsesAsync(db, await rows.OrderByDescending(row => row.CreatedAt).ToListAsync(ct), ct));
        });
        group.MapPost("", CreateAsync).DisableAntiforgery();
        group.MapPost("/{id:guid}/confirm", ConfirmBankAsync).RequireAuthorization("BossAdmin");
        group.MapPost("/{id:guid}/link", LinkAsync).RequireAuthorization("Finance");
        group.MapPost("/{id:guid}/reverse", ReverseAsync).RequireAuthorization("BossAdmin");
        group.MapPost("/{id:guid}/cancel", CancelAsync).RequireAuthorization("BossAdmin");
        group.MapGet("/{id:guid}/receipt/content", DownloadReceiptAsync);
        group.MapGet("/{id:guid}/evidence/content", DownloadEvidenceAsync);
    }

    private static async Task<LoanApplication?> AuthorizedLoanAsync(Guid loanId, AppDbContext db, HttpContext context, CancellationToken ct)
    {
        var loan = await db.LoanApplications.AsNoTracking().SingleOrDefaultAsync(item => item.Id == loanId, ct);
        if (loan is null || loan.Status is not (LoanStatus.Draft or LoanStatus.Pending or LoanStatus.Submitted or LoanStatus.Approved or LoanStatus.Done)) return null;
        var vehicle = await db.Vehicles.AsNoTracking().SingleOrDefaultAsync(item => item.Id == loan.VehicleId, ct);
        if (vehicle?.CustomerId != loan.CustomerId || (vehicle.SaleKind == "Cash" && vehicle.SaleKindCustomerId == loan.CustomerId)) return null;
        var activeLoanIds = await db.LoanApplications.AsNoTracking().Where(item => item.VehicleId == loan.VehicleId &&
            (item.Status == LoanStatus.Draft || item.Status == LoanStatus.Pending || item.Status == LoanStatus.Submitted || item.Status == LoanStatus.Approved || item.Status == LoanStatus.Done))
            .Select(item => item.Id).Take(2).ToListAsync(ct);
        if (activeLoanIds.Count != 1 || activeLoanIds[0] != loan.Id) return null;
        var actor = StaffIdentity.CurrentUserId(context);
        if (context.User.IsInRole("BossAdmin") ||
            (context.User.IsInRole("Loan") && loan.TakenByUserId == actor)) return loan;
        if (context.User.IsInRole("Sales") && vehicle.SalesAgentUserId == actor) return loan;
        return null;
    }

    private static async Task<bool> IsLoanInvoiceAsync(LoanApplication loan, Guid paymentId, AppDbContext db, CancellationToken ct)
    {
        var sales = await db.PaymentRecords.AsNoTracking().Where(item => item.VehicleId == loan.VehicleId && item.FinanceWorkflowVersion == 2).ToListAsync(ct);
        if (sales.Count != 1 || sales[0].Id != paymentId || sales[0].CustomerId != loan.CustomerId || sales[0].SaleKind is not (null or "Financed")) return false;
        var invoice = await db.FinanceInvoices.AsNoTracking().SingleOrDefaultAsync(item => item.PaymentRecordId == paymentId, ct);
        var vehicle = await db.Vehicles.AsNoTracking().SingleOrDefaultAsync(item => item.Id == loan.VehicleId, ct);
        if (sales[0].SaleKind is null && !await db.BankInvoices.AsNoTracking().AnyAsync(item => item.PaymentRecordId == paymentId && item.LoanId == loan.Id && item.VehicleId == loan.VehicleId && item.CustomerId == loan.CustomerId && item.IssuedAt != null, ct)) return false;
        if (loan.SubmittedAt is { } submitted && invoice is not null && invoice.InvoiceDate < submitted) return false;
        return invoice is not null && invoice.CustomerId == loan.CustomerId &&
            FinanceV2Rules.ValidateCanonicalBuyer(sales[0], invoice, vehicle).IsValid && TradeInCredits.HasMatchingSalesInvoice(sales[0], invoice);
    }

    private static async Task<IResult> LoanLinkOptionsAsync(Guid loanId, AppDbContext db, HttpContext context, CancellationToken ct)
    {
        var loan = await AuthorizedLoanAsync(loanId, db, context, ct);
        if (loan is null) return Results.NotFound();
        var deposits = await db.BookingDeposits.AsNoTracking().Where(item => item.VehicleId == loan.VehicleId && item.CustomerId == loan.CustomerId && item.Status == BookingDepositStatus.Confirmed)
            .Select(item => new { item.Id, item.Amount, item.ReceivedDate, item.AccountingBook }).ToListAsync(ct);
        var candidates = await (from invoice in db.FinanceInvoices.AsNoTracking()
                              join payment in db.PaymentRecords.AsNoTracking() on invoice.PaymentRecordId equals payment.Id
                              where invoice.VehicleId == loan.VehicleId && invoice.CustomerId == loan.CustomerId && payment.VehicleId == loan.VehicleId && payment.FinanceWorkflowVersion == 2
                              select new { paymentRecordId = payment.Id, invoice.InvoiceNumber, invoice.AccountingBook }).ToListAsync(ct);
        var invoices = new List<object>();
        foreach (var candidate in candidates)
            if (await IsLoanInvoiceAsync(loan, candidate.paymentRecordId, db, ct)) invoices.Add(candidate);
        return Results.Ok(new { deposits, invoices });
    }

    private static async Task<IResult> LinkFromLoanAsync(Guid loanId, Guid id, LinkBookingDepositRequest request, AppDbContext db, HttpContext context, CancellationToken ct)
    {
        var loan = await AuthorizedLoanAsync(loanId, db, context, ct);
        if (loan is null) return Results.NotFound();
        if (!await db.BookingDeposits.AsNoTracking().AnyAsync(item => item.Id == id && item.VehicleId == loan.VehicleId && item.CustomerId == loan.CustomerId, ct)) return Results.NotFound();
        return await LinkCoreAsync(id, request, db, context, ct, loanId, null);
    }

    private static async Task<Vehicle?> AuthorizedCashVehicleAsync(Guid vehicleId, AppDbContext db, HttpContext context, CancellationToken ct)
    {
        var vehicle = await db.Vehicles.AsNoTracking().SingleOrDefaultAsync(item => item.Id == vehicleId, ct);
        if (vehicle?.CustomerId is null || vehicle.SaleKind != "Cash" || vehicle.SaleKindCustomerId != vehicle.CustomerId) return null;
        return context.User.IsInRole("BossAdmin") || (context.User.IsInRole("Sales") && vehicle.SalesAgentUserId == StaffIdentity.CurrentUserId(context)) ? vehicle : null;
    }

    private static async Task<IResult> VehicleLinkOptionsAsync(Guid vehicleId, AppDbContext db, HttpContext context, CancellationToken ct)
    {
        var vehicle = await AuthorizedCashVehicleAsync(vehicleId, db, context, ct);
        if (vehicle is null) return Results.NotFound();
        var deposits = await db.BookingDeposits.AsNoTracking().Where(item => item.VehicleId == vehicle.Id && item.CustomerId == vehicle.CustomerId && item.Status == BookingDepositStatus.Confirmed)
            .Select(item => new { item.Id, item.Amount, item.ReceivedDate, item.AccountingBook }).ToListAsync(ct);
        var invoices = await (from invoice in db.FinanceInvoices.AsNoTracking()
                              join payment in db.PaymentRecords.AsNoTracking() on invoice.PaymentRecordId equals payment.Id
                              where invoice.VehicleId == vehicle.Id && invoice.CustomerId == vehicle.CustomerId && payment.VehicleId == vehicle.Id && payment.FinanceWorkflowVersion == 2 && payment.SaleKind == "Cash"
                              select new { paymentRecordId = payment.Id, invoice.InvoiceNumber, invoice.AccountingBook }).ToListAsync(ct);
        return Results.Ok(new { deposits, invoices });
    }

    private static async Task<IResult> LinkFromVehicleAsync(Guid vehicleId, Guid id, LinkBookingDepositRequest request, AppDbContext db, HttpContext context, CancellationToken ct)
    {
        var vehicle = await AuthorizedCashVehicleAsync(vehicleId, db, context, ct);
        if (vehicle is null || !await db.BookingDeposits.AsNoTracking().AnyAsync(item => item.Id == id && item.VehicleId == vehicle.Id && item.CustomerId == vehicle.CustomerId, ct)) return Results.NotFound();
        return await LinkCoreAsync(id, request, db, context, ct, null, vehicleId);
    }

    private static async Task<IResult> CreateAsync(HttpRequest request, AppDbContext db, HttpContext context, CancellationToken ct)
    {
        if (!request.HasFormContentType) return Invalid("Upload a multipart booking deposit request.");
        var form = await request.ReadFormAsync(ct);
        if (!Guid.TryParse(form["vehicleId"], out var vehicleId) || vehicleId == Guid.Empty ||
            !Guid.TryParse(form["customerId"], out var customerId) || customerId == Guid.Empty ||
            !Guid.TryParse(form["idempotencyKey"], out var requestKey) || requestKey == Guid.Empty ||
            !Enum.TryParse<CollectionMethod>(form["method"], true, out var method) || method is not (CollectionMethod.Cash or CollectionMethod.BankTransfer) ||
            !Enum.TryParse<InspectionCompany>(form["accountingBook"], true, out var book) || !Enum.IsDefined(book) ||
            !decimal.TryParse(form["amount"], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount) ||
            amount <= 0 || amount != decimal.Round(amount, 2) ||
            !DateOnly.TryParseExact(form["receivedDate"], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var receivedDate) ||
            receivedDate == default || receivedDate > AutoCountDateRules.SingaporeAccountingDate(DateTime.UtcNow))
            return Invalid("Select a vehicle, confirmed buyer, company, payment method, positive amount to the nearest sen, payment date and retry key.");
        var cash = method == CollectionMethod.Cash;
        var sales = context.User.IsInRole("Sales");
        if (cash ? !sales && !context.User.IsInRole("BossAdmin") : !sales && !CanFinance(context))
            return Results.Forbid();
        var reference = form["reference"].ToString().Trim();
        if (reference.Length > 200 || reference.Any(char.IsControl) || (!cash && reference.Length == 0))
            return Invalid("Enter a bank transaction reference up to 200 characters.");
        var normalizedReference = cash ? null : FinanceV2Rules.NormalizeReference(reference);
        var (evidence, evidenceError) = await ReadEvidenceAsync(form.Files.GetFile("evidence"), context, cash, ct);
        if (evidenceError is not null) return Invalid(evidenceError);

        var actor = StaffIdentity.CurrentUserId(context);
        await using var transaction = await DeliveryConcurrencyLock.BeginVehiclesAsync(db, [vehicleId]);
        var prior = await db.BookingDeposits.AsNoTracking().SingleOrDefaultAsync(item => item.IdempotencyKey == requestKey, ct);
        if (prior is not null)
        {
            if (!CanRead(prior, context)) return Results.Forbid();
            var priorChecksum = prior.EvidenceDocumentId is { } documentId
                ? await db.DocumentBlobs.AsNoTracking().Where(item => item.Id == documentId).Select(item => item.Checksum).SingleOrDefaultAsync(ct) : null;
            if (prior.CreatedBy != actor || prior.VehicleId != vehicleId || prior.CustomerId != customerId || prior.AccountingBook != book ||
                prior.Amount != amount || prior.Method != method || prior.ReceivedDate != receivedDate ||
                prior.Reference != (reference.Length == 0 ? null : reference) || priorChecksum != evidence?.Checksum)
                return Conflict("This retry key was already used with different booking deposit details.");
            return Results.Ok(await ResponseAsync(db, prior, ct));
        }
        var vehicle = await FinanceApi.LockVehicleAsync(db, vehicleId);
        if (vehicle is null || vehicle.CustomerId != customerId || vehicle.Status == VehicleStatus.Sold)
            return Invalid("Select a vehicle and its confirmed buyer before the sale is invoiced.");
        if (!CanFinance(context) && !string.Equals(vehicle.SalesAgentUserId, actor, StringComparison.Ordinal))
            return Results.Forbid();
        var buyer = await db.Customers.AsNoTracking().SingleOrDefaultAsync(item => item.Id == customerId, ct);
        var buyerEvidence = await BuyerEvidenceAsync(db, vehicleId, customerId, null, ct);
        if (!HasBuyerDetails(buyer) || buyerEvidence is null)
            return Invalid("The confirmed buyer needs a valid saved phone number and a buyer identity-card attachment for this vehicle.");
        if (await db.FinanceInvoices.AnyAsync(item => item.VehicleId == vehicleId, ct) ||
            await db.PaymentRecords.AnyAsync(item => item.VehicleId == vehicleId && item.FinanceWorkflowVersion != 2, ct))
            return Conflict("This vehicle already has a finance sale. Record its payment through the existing collection or cash custody workflow.");
        if (await db.BookingDeposits.AnyAsync(item => item.VehicleId == vehicleId && item.Status != BookingDepositStatus.Reversed && item.Status != BookingDepositStatus.Cancelled &&
                (item.CustomerId != customerId || item.AccountingBook != book), ct))
            return Conflict("All active booking deposits for a vehicle must match its confirmed buyer and receiving company.");
        if (normalizedReference is not null)
        {
            await LockBankReferenceAsync(db, normalizedReference);
            if (await ReferenceUsedAsync(db, normalizedReference, ct) ||
                await db.CollectionTransactions.AnyAsync(item => item.Status != CollectionStatus.Reversed &&
                    (item.Method == CollectionMethod.BookingDeposit || item.Method == CollectionMethod.BankTransfer) &&
                    item.NormalizedReference == normalizedReference, ct))
                return Conflict("This bank transaction reference is already recorded.");
        }

        var deposit = new BookingDeposit
        {
            VehicleId = vehicleId, CustomerId = customerId, PlateNumber = vehicle.PlateNumber, CustomerName = buyer!.Name,
            AccountingBook = book, Method = method, Amount = amount, ReceivedDate = receivedDate,
            Reference = reference.Length == 0 ? null : reference, NormalizedReference = normalizedReference, IdempotencyKey = requestKey,
            BuyerEvidenceDocumentId = buyerEvidence.Value, EvidenceDocumentId = evidence?.Id, CreatedBy = actor
        };
        db.BookingDeposits.Add(deposit);
        if (evidence is not null)
        {
            db.DocumentBlobs.Add(evidence);
            ApiAudit.Add(db, context.User, "bookingDeposit.evidenceUploaded", nameof(DocumentBlob), evidence.Id);
        }
        if (cash)
        {
            var handover = new CashHandover
            {
                BookingDepositId = deposit.Id, VehicleId = vehicleId, CustomerId = customerId, Amount = amount,
                CollectedByUserId = actor, Notes = deposit.Reference
            };
            db.CashHandovers.Add(handover);
            ApiAudit.Add(db, context.User, "cashHandover.receivedBySales", nameof(CashHandover), handover.Id);
        }
        ApiAudit.Add(db, context.User, "bookingDeposit.recorded", nameof(BookingDeposit), deposit.Id);
        try
        {
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }
        catch (DbUpdateException exception) when (FinanceApi.IsUniqueViolation(exception))
        {
            return Conflict("This booking deposit or reference was recorded concurrently. Refresh before retrying.");
        }
        return Results.Created($"/api{Route}/{deposit.Id}", await ResponseAsync(db, deposit, ct));
    }

    private static async Task<(DocumentBlob? File, string? Error)> ReadEvidenceAsync(
        IFormFile? file, HttpContext context, bool cash, CancellationToken ct)
    {
        if (cash && file is null) return (null, null);
        if (file is null || !UploadPolicy.IsAllowed(FileCategory.PaymentReceipt, file.Length))
            return (null, cash ? "Upload a cash payment photo up to 10 MB." : "Upload bank payment evidence as a supported image or PDF up to 10 MB.");
        using var content = new MemoryStream();
        await file.CopyToAsync(content, ct);
        var bytes = content.ToArray();
        var name = Path.GetFileName(file.FileName);
        var validated = UploadPolicy.ValidateCollectionEvidenceContent(name, file.ContentType, bytes);
        if (!validated.Result.IsValid) return (null, validated.Result.Errors.First().Message);
        if (cash && validated.MimeType is not ("image/jpeg" or "image/png" or "image/webp"))
            return (null, "Upload a JPEG, PNG or WebP photo for cash payment evidence.");
        return (new DocumentBlob
        {
            // Private booking evidence is deliberately not indexed on the general vehicle document routes.
            Category = FileCategory.PaymentReceipt, FileName = name, MimeType = validated.MimeType!, Content = bytes,
            Checksum = Convert.ToHexString(SHA256.HashData(bytes)), UploadedBy = UploadMetadata.UploaderFrom(context.User)
        }, null);
    }

    private static async Task<IResult> ConfirmBankAsync(Guid id, AppDbContext db, HttpContext context, CancellationToken ct)
    {
        var vehicleId = await VehicleIdAsync(db, id, ct);
        if (!vehicleId.HasValue) return Results.NotFound();
        await using var transaction = await DeliveryConcurrencyLock.BeginVehiclesAsync(db, [vehicleId.Value]);
        var deposit = await db.BookingDeposits.SingleAsync(item => item.Id == id, ct);
        if (deposit.Method != CollectionMethod.BankTransfer) return Conflict("Confirm physical cash through Cash Custody.");
        if (deposit.Status is BookingDepositStatus.Confirmed or BookingDepositStatus.Linked)
            return Results.Ok(await ResponseAsync(db, deposit, ct));
        if (deposit.Status != BookingDepositStatus.Pending) return Conflict("Only a pending booking deposit can be confirmed.");
        if (deposit.CreatedBy == StaffIdentity.CurrentUserId(context))
            return Conflict("A different Boss Admin must confirm the bank booking deposit.");
        if (deposit.EvidenceDocumentId is not { } evidenceId ||
            !await db.DocumentBlobs.AnyAsync(item => item.Id == evidenceId && item.Category == FileCategory.PaymentReceipt, ct))
            return Conflict("The original bank payment evidence is unavailable.");
        var confirmed = await StageConfirmationAsync(db, deposit, null, context, ct);
        if (confirmed is null) return Conflict("Verify the buyer and original identity-card evidence before confirming payment.");
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return Results.Ok(await ResponseAsync(db, confirmed, ct));
    }

    public static async Task<CashHandover?> StageCashAcceptanceAsync(AppDbContext db, CashHandover handover, HttpContext context, CancellationToken ct)
    {
        var deposit = await db.BookingDeposits.SingleOrDefaultAsync(item => item.Id == handover.BookingDepositId, ct);
        if (!MatchesCash(deposit, handover)) return null;
        var confirmed = await StageConfirmationAsync(db, deposit!, handover, context, ct);
        if (confirmed is null) return null;
        var receipt = db.OfficialReceipts.Local.Single(item => item.BookingDepositId == deposit!.Id);
        var updated = handover with
        {
            Status = CashHandoverStatus.Receipted, AcceptedByUserId = receipt.CreatedBy, AcceptedAt = receipt.CreatedAt,
            OfficialReceiptId = receipt.Id, OfficialReceiptNumber = receipt.ReceiptNumber, Version = handover.Version + 1
        };
        db.Entry(handover).CurrentValues.SetValues(updated);
        ApiAudit.Add(db, context.User, "cashHandover.accepted", nameof(CashHandover), handover.Id);
        return updated;
    }

    public static async Task<bool> StageCashRejectionAsync(AppDbContext db, CashHandover handover, string reason, HttpContext context, CancellationToken ct)
    {
        var deposit = await db.BookingDeposits.SingleOrDefaultAsync(item => item.Id == handover.BookingDepositId, ct);
        if (!MatchesCash(deposit, handover)) return false;
        var update = Reverse(deposit!, StaffIdentity.CurrentUserId(context), DateTime.UtcNow, reason);
        db.Entry(deposit!).CurrentValues.SetValues(update);
        ApiAudit.Add(db, context.User, "bookingDeposit.reversed", nameof(BookingDeposit), update.Id);
        return true;
    }

    private static async Task<BookingDeposit?> StageConfirmationAsync(AppDbContext db, BookingDeposit deposit, CashHandover? handover,
        HttpContext context, CancellationToken ct)
    {
        var vehicle = await FinanceApi.LockVehicleAsync(db, deposit.VehicleId);
        var customer = await db.Customers.AsNoTracking().SingleOrDefaultAsync(item => item.Id == deposit.CustomerId, ct);
        if (vehicle?.CustomerId != deposit.CustomerId || !HasBuyerDetails(customer) ||
            await BuyerEvidenceAsync(db, deposit.VehicleId, deposit.CustomerId, deposit.BuyerEvidenceDocumentId, ct) is null)
            return null;
        var actor = StaffIdentity.CurrentUserId(context);
        var now = DateTime.UtcNow;
        var issued = OfficialReceiptFactory.CreateForBookingDeposit(deposit, vehicle!, customer!, handover, actor, now);
        db.OfficialReceipts.Add(issued);
        var confirmed = deposit with { Status = BookingDepositStatus.Confirmed, ConfirmedBy = actor, ConfirmedAt = now };
        db.Entry(deposit).CurrentValues.SetValues(confirmed);
        ApiAudit.Add(db, context.User, "bookingDeposit.confirmed", nameof(BookingDeposit), deposit.Id);
        ApiAudit.Add(db, context.User, "officialReceipt.generated", nameof(OfficialReceipt), issued.Id);
        return confirmed;
    }

    private static Task<IResult> LinkAsync(Guid id, LinkBookingDepositRequest request, AppDbContext db, HttpContext context, CancellationToken ct) =>
        LinkCoreAsync(id, request, db, context, ct, null, null);

    private static async Task<IResult> LinkCoreAsync(Guid id, LinkBookingDepositRequest request, AppDbContext db, HttpContext context, CancellationToken ct, Guid? loanId, Guid? scopedVehicleId)
    {
        if (request.PaymentRecordId == Guid.Empty || request.AccountingBook is not { } book || !Enum.IsDefined(book))
            return Invalid("Select the issued sales invoice and verify its actual issuing company.");
        var vehicleId = await VehicleIdAsync(db, id, ct);
        if (!vehicleId.HasValue) return Results.NotFound();
        await using var transaction = await DeliveryConcurrencyLock.BeginVehiclesAsync(db, [vehicleId.Value]);
        var deposit = await db.BookingDeposits.SingleAsync(item => item.Id == id, ct);
        if (loanId.HasValue)
        {
            var loan = await AuthorizedLoanAsync(loanId.Value, db, context, ct);
            if (loan is null || loan.VehicleId != deposit.VehicleId || loan.CustomerId != deposit.CustomerId) return Results.NotFound();
            if (!await IsLoanInvoiceAsync(loan, request.PaymentRecordId, db, ct)) return Conflict("Select the issued invoice for this active financed sale.");
        }
        if (scopedVehicleId.HasValue)
        {
            var scopedVehicle = await AuthorizedCashVehicleAsync(scopedVehicleId.Value, db, context, ct);
            if (scopedVehicle is null || scopedVehicle.Id != deposit.VehicleId || scopedVehicle.CustomerId != deposit.CustomerId) return Results.NotFound();
        }
        if (deposit.AccountingBook != book) return Conflict("The sales invoice and booking deposit must belong to the same issuing company.");
        if (deposit.Status == BookingDepositStatus.Linked && deposit.PaymentRecordId == request.PaymentRecordId)
            return Results.Ok(await ResponseAsync(db, deposit, ct));
        if (deposit.Status != BookingDepositStatus.Confirmed)
            return Conflict("Only a confirmed, unapplied booking deposit can be credited to a sales invoice.");
        // Resolve only a payment on the locked booking vehicle. A different vehicle is never locked or joined into this allocation.
        if (!await db.PaymentRecords.AnyAsync(item => item.Id == request.PaymentRecordId && item.VehicleId == vehicleId.Value, ct))
            return Conflict("Select the issued Finance V2 invoice for this vehicle and buyer.");
        var payment = await FinanceApi.LockPaymentAsync(db, request.PaymentRecordId);
        var invoice = await db.FinanceInvoices.SingleOrDefaultAsync(item => item.PaymentRecordId == request.PaymentRecordId, ct);
        var vehicle = await FinanceApi.LockVehicleAsync(db, deposit.VehicleId);
        if (scopedVehicleId.HasValue && payment?.SaleKind != "Cash") return Conflict("Select a cash-sale invoice for this buyer.");
        if (payment is null || payment.FinanceWorkflowVersion != 2 || !FinanceV2Rules.HasApprovedVariance(payment) ||
            invoice is null || invoice.CustomerId != deposit.CustomerId ||
            !FinanceV2Rules.ValidateCanonicalBuyer(payment, invoice, vehicle).IsValid || !TradeInCredits.HasMatchingSalesInvoice(payment, invoice))
            return Conflict("Select the issued Finance V2 invoice for this vehicle and buyer.");
        var collections = await db.CollectionTransactions.AsNoTracking().Where(item => item.PaymentRecordId == payment.Id).ToListAsync(ct);
        if ((invoice.AccountingBook.HasValue && invoice.AccountingBook != book) ||
            collections.Any(item => item.Status != CollectionStatus.Reversed && item.SalesAccountingBook.HasValue && item.SalesAccountingBook != book))
            return Conflict("The selected company conflicts with the company already recorded for this sales invoice.");
        if (deposit.Amount > FinanceV2Rules.AvailableToAllocate(payment, collections))
            return Conflict("The booking deposit exceeds the unallocated amount on this sales invoice.");

        var receipt = await db.OfficialReceipts.SingleOrDefaultAsync(item => item.BookingDepositId == id, ct);
        if (receipt is null || receipt.IsVoided || receipt.CollectionTransactionId.HasValue)
            return Conflict("The valid original booking receipt is unavailable or already linked.");
        var handover = await db.CashHandovers.SingleOrDefaultAsync(item => item.BookingDepositId == id, ct);
        if (deposit.Method == CollectionMethod.Cash && (handover?.Status != CashHandoverStatus.Receipted || handover.OfficialReceiptId != receipt.Id))
            return Conflict("The accepted physical cash custody record is unavailable.");

        var actor = StaffIdentity.CurrentUserId(context);
        var now = DateTime.UtcNow;
        var method = deposit.Method == CollectionMethod.Cash ? CollectionMethod.Cash : CollectionMethod.BookingDeposit;
        var collection = FinanceV2Rules.CreateCollection(payment.Id, new CreateCollectionRequest(deposit.Amount, method,
            deposit.Reference, deposit.ReceivedDate, null, null), deposit.CreatedBy, deposit.CreatedAt) with
        {
            BookingDepositId = id, Status = CollectionStatus.Reconciled, ReconciledAt = now, ReconciledBy = actor,
            OfficialReceiptId = receipt.Id, OfficialReceiptNumber = receipt.ReceiptNumber, SalesAccountingBook = book
        };
        db.CollectionTransactions.Add(collection);
        db.Entry(receipt).CurrentValues.SetValues(receipt with
        {
            PaymentRecordId = payment.Id, FinanceInvoiceId = invoice.Id, CollectionTransactionId = collection.Id
        });
        if (handover is not null)
            db.Entry(handover).CurrentValues.SetValues(handover with
            {
                PaymentRecordId = payment.Id, CollectionTransactionId = collection.Id, Version = handover.Version + 1
            });
        if (!invoice.AccountingBook.HasValue)
        {
            db.Entry(invoice).Property(item => item.AccountingBook).CurrentValue = book;
            ApiAudit.Add(db, context.User, "finance.invoiceAccountingBookConfirmed", nameof(FinanceInvoice), invoice.Id);
        }
        var linked = deposit with
        {
            Status = BookingDepositStatus.Linked, PaymentRecordId = payment.Id, FinanceInvoiceId = invoice.Id,
            LinkedBy = actor, LinkedAt = now
        };
        db.Entry(deposit).CurrentValues.SetValues(linked);
        await FinanceApi.ApplyCollectionMutationAsync(db, collection);
        ApiAudit.Add(db, context.User, "bookingDeposit.linked", nameof(BookingDeposit), id);
        ApiAudit.Add(db, context.User, "finance.bookingDepositApplied", nameof(CollectionTransaction), collection.Id);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return Results.Ok(await ResponseAsync(db, linked, ct));
    }

    private static async Task<IResult> CancelAsync(Guid id, CancelBookingDepositRequest request, AppDbContext db, HttpContext context, CancellationToken ct)
    {
        var outcome = request.Outcome?.Trim();
        var reference = request.Reference?.Trim();
        var reason = request.Reason?.Trim();
        if (outcome is not ("Refunded" or "Forfeited") || request.AlreadyPosted is null || string.IsNullOrWhiteSpace(reference) || reference.Length > 200 ||
            string.IsNullOrWhiteSpace(reason) || reason.Length > 500)
            return Invalid("Select the completed refund or forfeiture and enter its reference and reason.");
        var vehicleId = await VehicleIdAsync(db, id, ct);
        if (!vehicleId.HasValue) return Results.NotFound();
        await using var transaction = await DeliveryConcurrencyLock.BeginVehiclesAsync(db, [vehicleId.Value]);
        var deposit = await db.BookingDeposits.SingleAsync(item => item.Id == id, ct);
        if (deposit.Status == BookingDepositStatus.Cancelled)
            return deposit.CancellationOutcome == outcome && deposit.CancellationAlreadyPosted == request.AlreadyPosted &&
                   deposit.CancellationReference == reference && deposit.CancellationReason == reason
                ? Results.Ok(await ResponseAsync(db, deposit, ct)) : Conflict("A different cancellation was already recorded.");
        if (deposit.Status is not (BookingDepositStatus.Confirmed or BookingDepositStatus.Linked))
            return Conflict("Only a confirmed booking deposit can be cancelled this way.");
        var receipt = await db.OfficialReceipts.SingleOrDefaultAsync(item => item.BookingDepositId == id, ct);
        if (receipt is null || receipt.IsVoided) return Conflict("The original valid deposit receipt is unavailable.");
        var actor = StaffIdentity.CurrentUserId(context);
        var now = DateTime.UtcNow;
        if (deposit.Status == BookingDepositStatus.Linked)
        {
            var payment = deposit.PaymentRecordId.HasValue ? await FinanceApi.LockPaymentAsync(db, deposit.PaymentRecordId.Value) : null;
            var invoice = deposit.FinanceInvoiceId.HasValue ? await db.FinanceInvoices.AsNoTracking().SingleOrDefaultAsync(item => item.Id == deposit.FinanceInvoiceId, ct) : null;
            if (payment is null || invoice is null || payment.Id != invoice.PaymentRecordId || payment.VehicleId != deposit.VehicleId ||
                payment.CustomerId != deposit.CustomerId || invoice.VehicleId != deposit.VehicleId || invoice.CustomerId != deposit.CustomerId ||
                payment.NettPrice < deposit.Amount) return Conflict("The linked sales invoice no longer matches this deposit.");
            var collection = await db.CollectionTransactions.SingleOrDefaultAsync(item => item.BookingDepositId == id, ct);
            if (collection is null || collection.Status != CollectionStatus.Reconciled || receipt.CollectionTransactionId != collection.Id ||
                collection.PaymentRecordId != deposit.PaymentRecordId) return Conflict("The linked sales credit is unavailable.");
            var unapplied = collection with { Status = CollectionStatus.Reversed, ReversedBy = actor, ReversedAt = now,
                ReversalReason = $"Booking cancelled: {outcome}; {reason}", OfficialReceiptVoided = false };
            db.Entry(collection).CurrentValues.SetValues(unapplied);
            await FinanceApi.ApplyCollectionMutationAsync(db, unapplied);
            ApiAudit.Add(db, context.User, "finance.bookingDepositUnapplied", nameof(CollectionTransaction), collection.Id);
        }
        var cancelled = deposit with { Status = BookingDepositStatus.Cancelled, CancellationOutcome = outcome,
            CancellationAlreadyPosted = request.AlreadyPosted, CancellationReference = reference, CancellationReason = reason,
            CancellationRecordedBy = actor, CancellationRecordedAt = now };
        db.Entry(deposit).CurrentValues.SetValues(cancelled);
        ApiAudit.Add(db, context.User, "bookingDeposit.cancellationRecorded", nameof(BookingDeposit), id);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return Results.Ok(await ResponseAsync(db, cancelled, ct));
    }

    private static async Task<IResult> ReverseAsync(Guid id, ReverseCollectionRequest request, AppDbContext db, HttpContext context, CancellationToken ct)
    {
        var reason = request.Reason?.Trim();
        if (string.IsNullOrWhiteSpace(reason) || reason.Length > 500) return Invalid("Enter a reversal reason up to 500 characters.");
        var vehicleId = await VehicleIdAsync(db, id, ct);
        if (!vehicleId.HasValue) return Results.NotFound();
        await using var transaction = await DeliveryConcurrencyLock.BeginVehiclesAsync(db, [vehicleId.Value]);
        var deposit = await db.BookingDeposits.SingleAsync(item => item.Id == id, ct);
        if (deposit.Status == BookingDepositStatus.Reversed)
            return deposit.ReversalReason == reason ? Results.Ok(await ResponseAsync(db, deposit, ct)) : Conflict("This booking deposit was already reversed.");
        if (deposit.Status == BookingDepositStatus.Cancelled) return Conflict("This cancelled deposit retains its original receipt and cannot be reversed as an error.");
        if (deposit.Status == BookingDepositStatus.Pending && deposit.Method == CollectionMethod.Cash)
            return Conflict("Reject pending physical cash through Cash Custody to preserve its chain of custody.");
        var receipt = await db.OfficialReceipts.SingleOrDefaultAsync(item => item.BookingDepositId == id, ct);
        if (deposit.Status != BookingDepositStatus.Pending && (receipt is null || receipt.IsVoided))
            return Conflict("The original booking receipt is unavailable for reversal.");

        var actor = StaffIdentity.CurrentUserId(context);
        var now = DateTime.UtcNow;
        if (deposit.Status == BookingDepositStatus.Linked)
        {
            var collection = await db.CollectionTransactions.SingleOrDefaultAsync(item => item.BookingDepositId == id, ct);
            if (collection is null || collection.Status != CollectionStatus.Reconciled || receipt?.CollectionTransactionId != collection.Id ||
                collection.PaymentRecordId != deposit.PaymentRecordId)
                return Conflict("The linked sales credit is unavailable for reversal.");
            var reversedCollection = collection with
            {
                Status = CollectionStatus.Reversed, ReversedBy = actor, ReversedAt = now, ReversalReason = reason, OfficialReceiptVoided = true
            };
            db.Entry(collection).CurrentValues.SetValues(reversedCollection);
            await FinanceApi.ApplyCollectionMutationAsync(db, reversedCollection);
            ApiAudit.Add(db, context.User, "finance.bookingDepositUnapplied", nameof(CollectionTransaction), collection.Id);
        }
        if (receipt is not null)
        {
            db.Entry(receipt).CurrentValues.SetValues(receipt with { IsVoided = true, VoidedBy = actor, VoidedAt = now, VoidReason = reason });
            ApiAudit.Add(db, context.User, "officialReceipt.voided", nameof(OfficialReceipt), receipt.Id);
        }
        var reversed = Reverse(deposit, actor, now, reason);
        db.Entry(deposit).CurrentValues.SetValues(reversed);
        ApiAudit.Add(db, context.User, "bookingDeposit.reversed", nameof(BookingDeposit), id);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return Results.Ok(await ResponseAsync(db, reversed, ct));
    }

    private static async Task<IResult> DownloadReceiptAsync(Guid id, AppDbContext db, HttpContext context, CancellationToken ct)
    {
        var deposit = await db.BookingDeposits.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, ct);
        if (deposit is null) return Results.NotFound();
        if (!CanRead(deposit, context)) return Results.Forbid();
        var receipt = await db.OfficialReceipts.AsNoTracking().SingleOrDefaultAsync(item => item.BookingDepositId == id, ct);
        if (receipt is null) return Results.NotFound();
        if (receipt.IsVoided) return Conflict("This booking deposit receipt was voided.");
        ApiAudit.Add(db, context.User, "bookingDeposit.receiptDownloaded", nameof(OfficialReceipt), receipt.Id);
        await db.SaveChangesAsync(ct);
        context.Response.Headers.CacheControl = "no-store";
        return Results.File(receipt.Content, receipt.ContentMimeType, $"{receipt.ReceiptNumber}.pdf");
    }

    private static async Task<IResult> DownloadEvidenceAsync(Guid id, AppDbContext db, HttpContext context, CancellationToken ct)
    {
        var deposit = await db.BookingDeposits.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, ct);
        if (deposit is null) return Results.NotFound();
        if (!CanRead(deposit, context)) return Results.Forbid();
        var file = await db.DocumentBlobs.AsNoTracking().SingleOrDefaultAsync(item => item.Id == deposit.EvidenceDocumentId, ct);
        if (file is null) return Results.NotFound();
        ApiAudit.Add(db, context.User, "bookingDeposit.evidenceDownloaded", nameof(DocumentBlob), file.Id);
        await db.SaveChangesAsync(ct);
        context.Response.Headers.CacheControl = "no-store";
        return Results.File(file.Content, file.MimeType, file.FileName);
    }

    public static Task<bool> HasActiveAsync(AppDbContext db, Guid vehicleId, CancellationToken ct = default) =>
        db.BookingDeposits.AnyAsync(item => item.VehicleId == vehicleId && item.Status != BookingDepositStatus.Reversed && item.Status != BookingDepositStatus.Cancelled, ct);

    public static async Task<ValidationResult> ValidateFinancedInvoiceAsync(AppDbContext db, Guid vehicleId, Guid customerId, DateTime utcNow)
    {
        if (!await HasActiveAsync(db, vehicleId)) return new ValidationResult([]);

        var matchingLoans = await db.LoanApplications.AsNoTracking()
            .Where(loan => loan.VehicleId == vehicleId && loan.CustomerId == customerId &&
                (loan.Status == LoanStatus.Pending || loan.Status == LoanStatus.Submitted || loan.Status == LoanStatus.Approved || loan.Status == LoanStatus.Done))
            .Select(loan => loan.AgreementSignedAt).Take(2).ToListAsync();
        if (matchingLoans.Count == 0) return new ValidationResult([]);
        if (matchingLoans.Count != 1)
            return new ValidationResult([new ValidationError("booking_loan_ambiguous", "Resolve the matching active loan before issuing the sales invoice.")]);
        if (matchingLoans[0] is not { } signedAt || signedAt == default || signedAt > AutoCountDateRules.SingaporeAccountingDate(utcNow))
            return new ValidationResult([new ValidationError("booking_loan_signature_required", "Record the agreement signing date on the matching loan before issuing the sales invoice.")]);
        return new ValidationResult([]);
    }

    public static Task<decimal> UnlinkedAmountAsync(AppDbContext db, Guid vehicleId, CancellationToken ct = default) =>
        db.BookingDeposits.Where(item => item.VehicleId == vehicleId &&
            (item.Status == BookingDepositStatus.Pending || item.Status == BookingDepositStatus.Confirmed)).SumAsync(item => item.Amount, ct);

    public static Task LockBankReferenceAsync(AppDbContext db, string normalizedReference) =>
        FinanceApi.LockCollectionReferenceAsync(db, CollectionMethod.BankTransfer, normalizedReference);

    public static Task<bool> ReferenceUsedAsync(AppDbContext db, string normalizedReference, CancellationToken ct = default) =>
        db.BookingDeposits.AnyAsync(item => item.NormalizedReference == normalizedReference, ct);

    private static bool HasBuyerDetails(Customer? buyer) =>
        buyer is not null && !string.IsNullOrWhiteSpace(buyer.Name) && ContactRules.NormalizePhone(buyer.Phone).Length is >= 8 and <= 15;

    private static async Task<Guid?> BuyerEvidenceAsync(AppDbContext db, Guid vehicleId, Guid customerId, Guid? evidenceId, CancellationToken ct)
    {
        var evidence = await db.DocumentBlobs.AsNoTracking().Where(item => item.VehicleId == vehicleId && item.CustomerId == customerId &&
                item.OwnershipType == DocumentOwnershipType.Buyer && item.Category == FileCategory.IdentityCard &&
                (!evidenceId.HasValue || item.Id == evidenceId.Value))
            .OrderByDescending(item => item.UploadedAt).Select(item => new { item.Id, item.Content }).FirstOrDefaultAsync(ct);
        return evidence?.Content.Length > 0 ? evidence.Id : null;
    }

    private static bool MatchesCash(BookingDeposit? deposit, CashHandover handover) =>
        deposit is { Method: CollectionMethod.Cash, Status: BookingDepositStatus.Pending } &&
        deposit.Id == handover.BookingDepositId && deposit.VehicleId == handover.VehicleId &&
        deposit.CustomerId == handover.CustomerId && deposit.Amount == handover.Amount &&
        !handover.PaymentRecordId.HasValue && !handover.CollectionTransactionId.HasValue;

    private static Task<Guid?> VehicleIdAsync(AppDbContext db, Guid id, CancellationToken ct) =>
        db.BookingDeposits.AsNoTracking().Where(item => item.Id == id).Select(item => (Guid?)item.VehicleId).SingleOrDefaultAsync(ct);

    private static BookingDeposit Reverse(BookingDeposit deposit, string actor, DateTime at, string reason) =>
        deposit with { Status = BookingDepositStatus.Reversed, ReversedBy = actor, ReversedAt = at, ReversalReason = reason };

    private static bool CanFinance(HttpContext context) => context.User.IsInRole("Finance") || context.User.IsInRole("BossAdmin");
    private static bool CanRead(BookingDeposit deposit, HttpContext context) =>
        CanFinance(context) || deposit.CreatedBy == StaffIdentity.CurrentUserId(context);

    private static IResult Invalid(string message) => Results.BadRequest(new ApiError(message));
    private static IResult Conflict(string message) => Results.Conflict(new ApiError(message));

    private static async Task<object> ResponseAsync(AppDbContext db, BookingDeposit deposit, CancellationToken ct) =>
        (await LoadResponsesAsync(db, [deposit], ct)).Single();

    private static async Task<IReadOnlyList<object>> LoadResponsesAsync(AppDbContext db, IReadOnlyList<BookingDeposit> deposits, CancellationToken ct)
    {
        var ids = deposits.Select(item => item.Id).ToArray();
        var cash = await db.CashHandovers.AsNoTracking().Where(item => item.BookingDepositId.HasValue && ids.Contains(item.BookingDepositId.Value))
            .Select(item => new { item.Id, item.BookingDepositId, item.Status, item.HandedOverToUserId }).ToDictionaryAsync(item => item.BookingDepositId!.Value, ct);
        var receipts = await db.OfficialReceipts.AsNoTracking().Where(item => item.BookingDepositId.HasValue && ids.Contains(item.BookingDepositId.Value))
            .Select(item => new { item.Id, item.BookingDepositId, item.ReceiptNumber, item.IsVoided }).ToDictionaryAsync(item => item.BookingDepositId!.Value, ct);
        return deposits.Select(item =>
        {
            var handover = cash.GetValueOrDefault(item.Id);
            var receipt = receipts.GetValueOrDefault(item.Id);
            return (object)new
            {
                item.Id, item.VehicleId, item.PlateNumber, item.CustomerId, item.CustomerName, item.AccountingBook,
                item.Method, item.Amount, item.ReceivedDate, item.Reference, item.Status, item.CreatedBy, item.CreatedAt,
                item.CancellationOutcome, item.CancellationAlreadyPosted, item.CancellationReference, item.CancellationReason, item.CancellationRecordedBy, item.CancellationRecordedAt,
                item.ConfirmedBy, item.ConfirmedAt, item.PaymentRecordId, item.FinanceInvoiceId, item.LinkedAt,
                item.ReversalReason, item.ReversedAt, HasEvidence = item.EvidenceDocumentId.HasValue,
                CashHandoverId = handover?.Id, CashHandoverStatus = handover?.Status, CashReceivedBy = handover?.HandedOverToUserId,
                OfficialReceiptId = receipt?.Id, OfficialReceiptNumber = receipt?.ReceiptNumber, OfficialReceiptVoided = receipt?.IsVoided ?? false
            };
        }).ToList();
    }
}
