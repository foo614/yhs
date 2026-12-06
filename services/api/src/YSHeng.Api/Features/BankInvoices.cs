using Microsoft.EntityFrameworkCore;
using YSHeng.Api.Data;
using YSHeng.Api.Domain;

namespace YSHeng.Api.Features;

public sealed record BankInvoiceVersion(int Version);
public sealed record BankInvoicePostRequest(int Version, DateOnly PostedDate);

public static class BankInvoices
{
    private static readonly string[] PdfFieldNames = ["Invoice issuer", "Issuer address", "Bank name", "Bank address", "Bank reference", "Buyer name", "Buyer address",
        "Buyer phone", "Buyer identity", "Vehicle plate", "Vehicle description", "Chassis number", "Engine number", "Remarks"];

    public static void MapBankInvoices(this RouteGroupBuilder backOffice)
    {
        var group = backOffice.MapGroup("/bank-invoices").RequireAuthorization("Finance");
        group.MapGet("", RegisterAsync);
        group.MapGet("/defaults", DefaultsAsync);
        group.MapGet("/eligible-loans", EligibleLoansAsync);
        group.MapGet("/sales-status", SalesStatusAsync);
        group.MapPost("", SaveAsync);
        group.MapPost("/{id:guid}/issue", IssueAsync);
        group.MapPost("/{id:guid}/post", PostAsync);
        group.MapGet("/{id:guid}/content", DownloadAsync);
    }

    public static DateOnly FollowUpDate(DateOnly posted, IReadOnlySet<DateOnly> holidays)
    {
        var day = posted;
        for (var workingDays = 0; workingDays < 3;)
        {
            day = day.AddDays(1);
            if (day.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday) && !holidays.Contains(day))
                workingDays++;
        }
        return day;
    }

    private static async Task<Dictionary<Guid, DateTime>> FullDisbursementsAsync(
        AppDbContext db, Guid[] invoiceIds, CancellationToken ct)
    {
        if (invoiceIds.Length == 0) return [];
        var funding = await (from invoice in db.BankInvoices.AsNoTracking()
            from payment in db.PaymentRecords
            join collection in db.CollectionTransactions on payment.Id equals collection.PaymentRecordId
            where invoiceIds.Contains(invoice.Id) && invoice.IssuedAt.HasValue && invoice.LoanAmount > 0 &&
                payment.FinanceWorkflowVersion == 2 && payment.VehicleId == invoice.VehicleId &&
                payment.CustomerId == invoice.CustomerId &&
                (invoice.PaymentRecordId == payment.Id || (!invoice.PaymentRecordId.HasValue &&
                    !db.LoanApplications.Any(other => other.Id != invoice.LoanId && other.VehicleId == invoice.VehicleId &&
                        other.CustomerId == invoice.CustomerId && (other.Status == LoanStatus.Approved || other.Status == LoanStatus.Done)))) &&
                (invoice.BankReference == null || invoice.BankReference == "" || payment.LoanBankReference == null ||
                     payment.LoanBankReference == "" || payment.LoanBankReference.ToUpper() == invoice.BankReference.ToUpper()) &&
                (payment.BankName == null || payment.BankName == "" || payment.BankName.ToUpper() == invoice.BankName.ToUpper()) &&
                collection.Method == CollectionMethod.BankDisbursement &&
                collection.FinancingStatus == FinancingStatus.Disbursed && collection.Status == CollectionStatus.Reconciled &&
                collection.ReconciledAt.HasValue && collection.ReconciledAt >= invoice.IssuedAt &&
                collection.ReceivedDate >= invoice.InvoiceDate && collection.CreatedAt >= invoice.IssuedAt
            select new { InvoiceId = invoice.Id, invoice.LoanAmount, collection.Amount, ConfirmedAt = collection.ReconciledAt!.Value })
            .ToListAsync(ct);
        return funding.GroupBy(row => new { row.InvoiceId, row.LoanAmount })
            .Where(group => group.Sum(row => row.Amount) >= group.Key.LoanAmount)
            .ToDictionary(group => group.Key.InvoiceId, group => group.Max(row => row.ConfirmedAt));
    }

    public static async Task<List<ReminderItem>> RemindersAsync(AppDbContext db, DateOnly through, CancellationToken ct)
    {
        var invoices = await db.BankInvoices.AsNoTracking()
            .Where(item => item.PostedDate.HasValue && item.FollowUpDate.HasValue &&
                item.FollowUpDate <= through)
            .Select(item => new { item.Id, item.VehicleId, item.PlateNumber, item.FollowUpDate, item.LoanAmount })
            .ToListAsync(ct);
        var disbursed = await FullDisbursementsAsync(db, invoices.Select(item => item.Id).ToArray(), ct);
        return invoices.Where(item => !disbursed.ContainsKey(item.Id)).Select(item => new ReminderItem("PaymentBankFollowUp", "Bank invoice awaiting disbursement",
            item.PlateNumber, item.VehicleId, item.FollowUpDate!.Value, item.LoanAmount, "BankInvoice", item.Id)).ToList();
    }

    private static async Task<IResult> RegisterAsync(AppDbContext db, CancellationToken ct)
    {
        var records = await ReadRegister(db).OrderByDescending(item => item.InvoiceDate).ThenByDescending(item => item.Id).ToListAsync(ct);
        var disbursed = await FullDisbursementsAsync(db, records.Select(item => item.Id).ToArray(), ct);
        var today = BusinessClock.Today();
        return Results.Ok(records.Select(item => ReadStatus(item, disbursed.ContainsKey(item.Id), today)));
    }

    private static IQueryable<BankInvoice> ReadRegister(AppDbContext db) =>
        db.BankInvoices.AsNoTracking().Select(item => new BankInvoice
        {
            Id = item.Id, LoanId = item.LoanId, VehicleId = item.VehicleId, CustomerId = item.CustomerId, PaymentRecordId = item.PaymentRecordId,
            Version = item.Version, InvoiceNumber = item.InvoiceNumber, InvoiceDate = item.InvoiceDate,
            IssuerName = item.IssuerName, IssuerAddress = item.IssuerAddress,
            BankName = item.BankName, BankAddress = item.BankAddress, BankReference = item.BankReference,
            BuyerName = item.BuyerName, BuyerAddress = item.BuyerAddress, BuyerPhone = item.BuyerPhone,
            PlateNumber = item.PlateNumber, VehicleDescription = item.VehicleDescription, VehicleYear = item.VehicleYear,
            ChassisNumber = item.ChassisNumber, EngineNumber = item.EngineNumber,
            SalesPrice = item.SalesPrice, LoanAmount = item.LoanAmount, DepositAmount = item.DepositAmount, DownPaymentAmount = item.DownPaymentAmount,
            DiscountAmount = item.DiscountAmount, RegistrationFee = item.RegistrationFee, InsuranceAmount = item.InsuranceAmount,
            InsuranceIncludedInPrice = item.InsuranceIncludedInPrice, RoadTaxIncludedInPrice = item.RoadTaxIncludedInPrice,
            RoadTaxAmount = item.RoadTaxAmount, OtherCharges = item.OtherCharges, Remarks = item.Remarks,
            PostedDate = item.PostedDate, FollowUpDate = item.FollowUpDate, IssuedAt = item.IssuedAt
        });

    private static async Task<IResult> EligibleLoansAsync(AppDbContext db, CancellationToken ct)
    {
        var options = await (from loan in db.LoanApplications.AsNoTracking()
            join vehicle in db.Vehicles on loan.VehicleId equals vehicle.Id
            where (loan.Status == LoanStatus.Approved || loan.Status == LoanStatus.Done) &&
                vehicle.CustomerId == loan.CustomerId && !db.BankInvoices.Any(invoice => invoice.LoanId == loan.Id)
            orderby vehicle.PlateNumber
            select new
            {
                LoanId = loan.Id, vehicle.PlateNumber,
                BankName = db.LoanBankOptions.Where(bank => bank.LoanApplicationId == loan.Id && bank.IsSelected &&
                    bank.Status == LoanBankOptionStatus.Approved).Select(bank => bank.BankName).FirstOrDefault() ?? loan.LoanBank,
                LoanAmount = db.LoanBankOptions.Where(bank => bank.LoanApplicationId == loan.Id && bank.IsSelected &&
                    bank.Status == LoanBankOptionStatus.Approved).Select(bank => bank.LoanAmount).FirstOrDefault() ?? loan.LoanAmount
            }).ToListAsync(ct);
        return Results.Ok(options);
    }

    private sealed record SalesBankStatus(Guid PaymentRecordId, string? BankName, decimal? LoanAmount, string? Status, DateOnly? StatusDate, string Source);

    private static async Task<IResult> SalesStatusAsync(AppDbContext db, CancellationToken ct)
    {
        var paymentHistory = await db.PaymentRecords.AsNoTracking()
            .Select(item => new { item.Id, item.VehicleId, item.CustomerId, item.FinanceWorkflowVersion }).ToListAsync(ct);
        var payments = paymentHistory.Where(item => item.FinanceWorkflowVersion == 2).ToArray();
        var salesInvoices = await db.FinanceInvoices.AsNoTracking()
            .Select(item => new { item.PaymentRecordId, item.VehicleId, item.CustomerId, item.LoanBankName }).ToListAsync(ct);
        var loans = await db.LoanApplications.AsNoTracking()
            .Where(item => item.Status == LoanStatus.Pending || item.Status == LoanStatus.Submitted || item.Status == LoanStatus.Approved || item.Status == LoanStatus.Done)
            .Select(item => new { item.Id, item.VehicleId, item.CustomerId, item.Status, item.LouApproved, item.LoanBank, item.LoanAmount, item.FinalLouDocumentId }).ToListAsync(ct);
        var loanIds = loans.Select(item => item.Id).ToArray();
        var options = await db.LoanBankOptions.AsNoTracking().Where(item => loanIds.Contains(item.LoanApplicationId))
            .Select(item => new { item.Id, item.LoanApplicationId, item.Status, item.IsSelected, item.BankName, item.LoanAmount }).ToListAsync(ct);
        var finalDocuments = loans.Where(item => item.FinalLouDocumentId.HasValue).Select(item => item.FinalLouDocumentId!.Value).ToArray();
        var louReviews = await db.LoanBankLouDocuments.AsNoTracking().Where(item => finalDocuments.Contains(item.DocumentId))
            .Select(item => new { item.DocumentId, item.BankOptionId, item.ReviewedAt, item.BankName, item.LoanAmount }).ToListAsync(ct);
        var bankInvoices = await db.BankInvoices.AsNoTracking().Where(item => item.IssuedAt.HasValue)
            .Select(item => new { item.Id, item.LoanId, item.VehicleId, item.CustomerId, item.PaymentRecordId, item.BankName, item.LoanAmount, item.PostedDate })
            .ToListAsync(ct);
        var funding = await FullDisbursementsAsync(db, bankInvoices.Select(item => item.Id).ToArray(), ct);
        var paymentsByVehicle = paymentHistory.ToLookup(item => item.VehicleId);
        var salesByPayment = salesInvoices.ToDictionary(item => item.PaymentRecordId);
        var salesByVehicle = salesInvoices.ToLookup(item => item.VehicleId);
        var loansByDeal = loans.ToLookup(item => (item.VehicleId, item.CustomerId));
        var optionsByLoan = options.ToLookup(item => item.LoanApplicationId);
        var reviewsByDocument = louReviews.ToDictionary(item => item.DocumentId);
        var invoicesByPayment = bankInvoices.Where(item => item.PaymentRecordId.HasValue).ToLookup(item => item.PaymentRecordId!.Value);
        var invoicesByLoan = bankInvoices.ToLookup(item => item.LoanId);

        var result = new List<SalesBankStatus>();
        foreach (var payment in payments)
        {
            var sale = salesByPayment.GetValueOrDefault(payment.Id);
            if (!payment.CustomerId.HasValue || sale is not null && (sale.VehicleId != payment.VehicleId || sale.CustomerId != payment.CustomerId))
            {
                result.Add(new(payment.Id, null, null, null, null, "Unavailable"));
                continue;
            }
            var snapshot = string.IsNullOrWhiteSpace(sale?.LoanBankName) ? null : sale.LoanBankName.Trim();
            SalesBankStatus Unknown(string reason) => snapshot is not null
                ? new(payment.Id, snapshot, null, null, null, "InvoiceSnapshot")
                : new(payment.Id, null, null, null, null, reason);
            var direct = invoicesByPayment[payment.Id].Where(item => item.VehicleId == payment.VehicleId && item.CustomerId == payment.CustomerId).ToArray();
            if (direct.Length > 1) { result.Add(Unknown("Ambiguous")); continue; }
            var bankInvoice = direct.SingleOrDefault();
            if (bankInvoice is null)
            {
                // A vehicle can be sold more than once. An unlinked loan or bank invoice cannot safely identify the sale in that case.
                if (paymentsByVehicle[payment.VehicleId].Skip(1).Any() ||
                    salesByVehicle[payment.VehicleId].Count() > (sale is null ? 0 : 1))
                { result.Add(Unknown("Ambiguous")); continue; }
                var candidates = loansByDeal[(payment.VehicleId, payment.CustomerId.Value)].ToArray();
                if (candidates.Length > 1) { result.Add(Unknown("Ambiguous")); continue; }
                var loan = candidates.SingleOrDefault();
                if (loan is null || loan.Status is not (LoanStatus.Approved or LoanStatus.Done))
                { result.Add(Unknown("Unavailable")); continue; }
                var invoiceCandidates = invoicesByLoan[loan.Id].Where(item => item.VehicleId == payment.VehicleId && item.CustomerId == payment.CustomerId).ToArray();
                if (invoiceCandidates.Any(item => item.PaymentRecordId.HasValue && item.PaymentRecordId != payment.Id) || invoiceCandidates.Length > 1)
                { result.Add(Unknown("Ambiguous")); continue; }
                bankInvoice = invoiceCandidates.SingleOrDefault(item => !item.PaymentRecordId.HasValue);
                if (bankInvoice is null)
                {
                    var selected = optionsByLoan[loan.Id].Where(item => item.IsSelected && item.Status == LoanBankOptionStatus.Approved).ToArray();
                    if (selected.Length > 1) { result.Add(Unknown("Ambiguous")); continue; }
                    var bank = selected.SingleOrDefault();
                    string? bankName;
                    decimal? amount;
                    if (loan.FinalLouDocumentId.HasValue)
                    {
                        var review = reviewsByDocument.GetValueOrDefault(loan.FinalLouDocumentId.Value);
                        if (review?.BankOptionId != bank?.Id || review?.ReviewedAt is null) review = null;
                        if (review is null) { result.Add(Unknown("Unavailable")); continue; }
                        bankName = review.BankName;
                        amount = review.LoanAmount;
                    }
                    else if (bank is not null) { bankName = bank.BankName; amount = bank.LoanAmount; }
                    else if (loan.LouApproved && !optionsByLoan[loan.Id].Any()) { bankName = loan.LoanBank; amount = loan.LoanAmount; }
                    else { result.Add(Unknown("Unavailable")); continue; }
                    bankName = string.IsNullOrWhiteSpace(bankName) ? null : bankName.Trim();
                    if (amount is not > 0) amount = null;
                    if (snapshot is not null && !string.Equals(snapshot, bankName, StringComparison.OrdinalIgnoreCase))
                    { result.Add(Unknown("Ambiguous")); continue; }
                    if (bankName is null && amount is null) { result.Add(Unknown("Unavailable")); continue; }
                    result.Add(new(payment.Id, bankName, amount, "Pending", null, "Loan"));
                    continue;
                }
            }
            if (funding.TryGetValue(bankInvoice.Id, out var disbursedDate))
                result.Add(new(payment.Id, bankInvoice.BankName, bankInvoice.LoanAmount, "Disbursed", AutoCountDateRules.SingaporeAccountingDate(disbursedDate), "BankInvoice"));
            else
                result.Add(new(payment.Id, bankInvoice.BankName, bankInvoice.LoanAmount,
                    bankInvoice.PostedDate.HasValue ? "Posted" : "Pending", bankInvoice.PostedDate, "BankInvoice"));
        }
        return Results.Ok(result);
    }

    private static async Task<IResult> DefaultsAsync(Guid loanId, AppDbContext db, CancellationToken ct)
    {
        var existing = await ReadRegister(db).SingleOrDefaultAsync(item => item.LoanId == loanId, ct);
        if (existing is not null) return await ResponseAsync(db, existing, ct);
        var defaults = await FromLoanAsync(db, loanId, ct);
        return defaults is null ? Results.NotFound(new ApiError("Select an approved loan with a linked vehicle and buyer.")) : Results.Ok(defaults);
    }

    private static async Task<BankInvoice?> FromLoanAsync(AppDbContext db, Guid loanId, CancellationToken ct)
    {
        var loan = await db.LoanApplications.AsNoTracking().FirstOrDefaultAsync(item => item.Id == loanId, ct);
        if (loan is null || loan.Status is not (LoanStatus.Approved or LoanStatus.Done)) return null;
        var vehicle = await db.Vehicles.AsNoTracking().SingleOrDefaultAsync(item => item.Id == loan.VehicleId, ct);
        if (vehicle is null || vehicle.CustomerId != loan.CustomerId) return null;
        var buyer = await db.Customers.AsNoTracking().SingleOrDefaultAsync(item => item.Id == loan.CustomerId, ct);
        if (buyer is null) return null;
        var selectedBank = await db.LoanBankOptions.AsNoTracking()
            .FirstOrDefaultAsync(item => item.LoanApplicationId == loan.Id && item.IsSelected && item.Status == LoanBankOptionStatus.Approved, ct);
        var payment = await db.PaymentRecords.AsNoTracking().Where(item => item.FinanceWorkflowVersion == 2 && item.VehicleId == vehicle.Id && item.CustomerId == buyer.Id)
            .OrderByDescending(item => item.CreatedAt).FirstOrDefaultAsync(ct);

        return new BankInvoice
        {
            Id = Guid.Empty, Version = 0, LoanId = loan.Id, VehicleId = vehicle.Id, CustomerId = buyer.Id, PaymentRecordId = payment?.Id, InvoiceDate = BusinessClock.Today(),
            BankName = selectedBank?.BankName ?? loan.LoanBank ?? "", BankReference = payment?.LoanBankReference,
            BuyerName = buyer.Name, BuyerAddress = buyer.Address, BuyerPhone = buyer.Phone, BuyerIdentityNumber = buyer.IcNumber,
            PlateNumber = vehicle.PlateNumber, VehicleDescription = $"{vehicle.Make} {vehicle.Model}".Trim(),
            VehicleYear = vehicle.Year, ChassisNumber = vehicle.ChassisNumber, EngineNumber = vehicle.EngineNumber,
            SalesPrice = loan.FinalSellingPrice ?? vehicle.SellingPrice,
            LoanAmount = selectedBank?.LoanAmount ?? loan.LoanAmount ?? 0, DepositAmount = loan.DepositAmount ?? 0,
            DiscountAmount = loan.NcdAmount ?? 0, InsuranceAmount = payment?.InsurancePaidOnBehalfAmount ?? 0,
            RoadTaxAmount = payment?.RoadTaxPaidOnBehalfAmount ?? 0, OtherCharges = payment?.AdvancePaidOnBehalfAmount ?? 0
        };
    }

    private static async Task<IResult> SaveAsync(BankInvoice request, AppDbContext db, HttpContext context, CancellationToken ct)
    {
        var existing = await db.BankInvoices.SingleOrDefaultAsync(item => item.LoanId == request.LoanId, ct);
        if (existing?.IssuedAt is not null) return Results.Conflict(new ApiError("The issued bank invoice is locked."));
        if ((existing?.Version ?? 0) != request.Version) return Stale();
        var defaults = existing is null ? await FromLoanAsync(db, request.LoanId, ct) : null;
        if (existing is null && defaults is null) return Results.NotFound(new ApiError("Select an approved loan with a linked vehicle and buyer."));
        var saved = request with
        {
            Id = existing?.Id ?? Guid.NewGuid(), VehicleId = existing?.VehicleId ?? defaults!.VehicleId,
            CustomerId = existing?.CustomerId ?? defaults!.CustomerId,
            PaymentRecordId = existing is not null ? existing.PaymentRecordId : defaults!.PaymentRecordId,
            Version = (existing?.Version ?? 0) + 1,
            InvoiceNumber = null, PostedDate = null, FollowUpDate = null, IssuedPdf = null, IssuedAt = null,
            IssuerName = request.IssuerName?.Trim() ?? "", IssuerAddress = request.IssuerAddress?.Trim(),
            BankName = request.BankName?.Trim() ?? "", BuyerName = request.BuyerName?.Trim() ?? "",
            PlateNumber = defaults?.PlateNumber ?? existing!.PlateNumber,
            VehicleDescription = request.VehicleDescription?.Trim() ?? "",
            BankAddress = request.BankAddress?.Trim(), BankReference = request.BankReference?.Trim(),
            BuyerAddress = request.BuyerAddress?.Trim(), BuyerPhone = request.BuyerPhone?.Trim(),
            BuyerIdentityNumber = existing is not null ? existing.BuyerIdentityNumber : defaults!.BuyerIdentityNumber,
            ChassisNumber = request.ChassisNumber?.Trim(), EngineNumber = request.EngineNumber?.Trim(), Remarks = request.Remarks?.Trim()
        };
        var error = Validate(saved, false);
        if (error is not null) return Results.BadRequest(new ApiError(error));

        if (existing is null) db.BankInvoices.Add(saved);
        else db.Entry(existing).CurrentValues.SetValues(saved);
        ApiAudit.Add(db, context.User, existing is null ? "bankInvoice.draftCreated" : "bankInvoice.draftUpdated", nameof(BankInvoice), saved.Id);
        return await SaveChangesAsync(db, ct) is { } conflict ? conflict : await ResponseAsync(db, saved, ct);
    }

    private static async Task<IResult> IssueAsync(Guid id, BankInvoiceVersion request, AppDbContext db, HttpContext context, CancellationToken ct)
    {
        var invoice = await db.BankInvoices.SingleOrDefaultAsync(item => item.Id == id, ct);
        if (invoice is null) return Results.NotFound();
        if (invoice.IssuedAt.HasValue && (request.Version == invoice.Version || request.Version == invoice.Version - 1))
            return await ResponseAsync(db, invoice, ct);
        if (invoice.Version != request.Version) return Stale();
        var currentLoan = await db.LoanApplications.AsNoTracking().AnyAsync(item => item.Id == invoice.LoanId &&
            item.VehicleId == invoice.VehicleId && item.CustomerId == invoice.CustomerId &&
            (item.Status == LoanStatus.Approved || item.Status == LoanStatus.Done), ct);
        var currentBuyer = await db.Vehicles.AsNoTracking().AnyAsync(item => item.Id == invoice.VehicleId && item.CustomerId == invoice.CustomerId, ct);
        if (!currentLoan || !currentBuyer)
            return Results.Conflict(new ApiError("The loan must remain approved and linked to the same vehicle and buyer before issuing."));
        var error = Validate(invoice, true);
        if (error is not null) return Results.BadRequest(new ApiError(error));

        var saved = invoice with
        {
            InvoiceNumber = $"YSH-BI-{invoice.InvoiceDate.Year}-{invoice.Id.ToString("N")[..12].ToUpperInvariant()}",
            IssuedAt = DateTime.UtcNow, Version = invoice.Version + 1
        };
        saved = saved with { IssuedPdf = BankInvoicePdf.Create(saved) };
        db.Entry(invoice).CurrentValues.SetValues(saved);
        ApiAudit.Add(db, context.User, "bankInvoice.issued", nameof(BankInvoice), saved.Id);
        return await SaveChangesAsync(db, ct) is { } conflict ? conflict : await ResponseAsync(db, saved, ct);
    }

    private static async Task<IResult> PostAsync(Guid id, BankInvoicePostRequest request, AppDbContext db, HttpContext context, CancellationToken ct)
    {
        var invoice = await db.BankInvoices.SingleOrDefaultAsync(item => item.Id == id, ct);
        if (invoice is null) return Results.NotFound();
        if (invoice.PostedDate == request.PostedDate && (request.Version == invoice.Version || request.Version == invoice.Version - 1))
            return await ResponseAsync(db, invoice, ct);
        if (invoice.Version != request.Version || invoice.PostedDate.HasValue) return Stale();
        if (!invoice.IssuedAt.HasValue || request.PostedDate < invoice.InvoiceDate || request.PostedDate > BusinessClock.Today())
            return Results.BadRequest(new ApiError("Use an issued invoice and a posting date between the invoice date and today."));
        var holidays = (await db.HrPublicHolidays.AsNoTracking()
            .Where(item => item.StateCode == "JHR" && item.Date > request.PostedDate).Select(item => item.Date).ToListAsync(ct)).ToHashSet();
        var saved = invoice with { PostedDate = request.PostedDate, FollowUpDate = FollowUpDate(request.PostedDate, holidays), Version = invoice.Version + 1 };
        db.Entry(invoice).CurrentValues.SetValues(saved);
        ApiAudit.Add(db, context.User, "bankInvoice.posted", nameof(BankInvoice), saved.Id);
        return await SaveChangesAsync(db, ct) is { } conflict ? conflict : await ResponseAsync(db, saved, ct);
    }

    private static async Task<IResult> DownloadAsync(Guid id, AppDbContext db, HttpContext context, CancellationToken ct)
    {
        var invoice = await db.BankInvoices.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, ct);
        if (invoice is null) return Results.NotFound();
        if (invoice.IssuedAt.HasValue && invoice.IssuedPdf is not { Length: > 0 }) return Results.Conflict(new ApiError("The issued PDF is unavailable."));
        ApiAudit.Add(db, context.User, invoice.IssuedAt.HasValue ? "bankInvoice.pdfDownloaded" : "bankInvoice.draftPreviewed", nameof(BankInvoice), invoice.Id);
        await db.SaveChangesAsync(ct);
        return Results.File(invoice.IssuedPdf ?? BankInvoicePdf.Create(invoice), "application/pdf", $"{invoice.InvoiceNumber ?? "bank-invoice-draft"}.pdf");
    }

    public static string? Validate(BankInvoice invoice, bool issuing)
    {
        if (invoice.InvoiceDate == default || invoice.InvoiceDate > BusinessClock.Today())
            return "Enter an invoice date no later than today.";
        var text = new[] { invoice.IssuerName, invoice.IssuerAddress, invoice.BankName, invoice.BankAddress, invoice.BankReference, invoice.BuyerName,
            invoice.BuyerAddress, invoice.BuyerPhone, invoice.BuyerIdentityNumber, invoice.PlateNumber, invoice.VehicleDescription, invoice.ChassisNumber, invoice.EngineNumber, invoice.Remarks };
        var maxLengths = new[] { 85, 100, 90, 145, 100, 90, 145, 40, 40, 20, 96, 60, 60, 260 };
        for (var index = 0; index < text.Length; index++)
            if (text[index]?.Length > maxLengths[index] || !OwnerPurchaseInvoiceRules.IsPdfTextSupported(text[index]))
                return $"{PdfFieldNames[index]} is too long or contains characters the PDF cannot print.";
        var amounts = new[] { invoice.SalesPrice, invoice.LoanAmount, invoice.DepositAmount, invoice.DownPaymentAmount, invoice.DiscountAmount,
            invoice.RegistrationFee, invoice.InsuranceAmount, invoice.RoadTaxAmount, invoice.OtherCharges };
        if (amounts.Any(amount => amount < 0 || amount > 999_999_999.99m || amount != decimal.Round(amount, 2)))
            return "Enter non-negative MYR amounts up to two decimal places.";
        if (invoice.VehicleYear is < 1900 or > 2200) return "Enter a valid vehicle year.";
        if (!issuing) return null;
        if (string.IsNullOrWhiteSpace(invoice.IssuerName) || string.IsNullOrWhiteSpace(invoice.BankName) || string.IsNullOrWhiteSpace(invoice.BuyerName) ||
            string.IsNullOrWhiteSpace(invoice.VehicleDescription) || string.IsNullOrWhiteSpace(invoice.PlateNumber) ||
            string.IsNullOrWhiteSpace(invoice.ChassisNumber) || string.IsNullOrWhiteSpace(invoice.EngineNumber) || !invoice.VehicleYear.HasValue)
            return "Complete the bank, buyer, and vehicle identification before issuing.";
        if (invoice.SalesPrice <= 0 || invoice.LoanAmount <= 0 || invoice.DiscountAmount > invoice.SalesPrice || invoice.BalanceAmount < 0)
            return "Sales price and financing must be positive. The discount cannot exceed the price, and deposit, down payment and financing cannot exceed the total.";
        return null;
    }

    public static BankInvoice ReadStatus(BankInvoice invoice, bool disbursed, DateOnly today) => invoice with
    {
        Status = !invoice.IssuedAt.HasValue ? "Draft" : disbursed ? "Disbursed" : invoice.PostedDate.HasValue ? "Posted" : "Issued",
        IsFollowUpDue = invoice.PostedDate.HasValue && !disbursed && invoice.FollowUpDate <= today
    };

    private static async Task<IResult> ResponseAsync(AppDbContext db, BankInvoice invoice, CancellationToken ct) =>
        Results.Ok(ReadStatus(invoice, (await FullDisbursementsAsync(db, [invoice.Id], ct)).ContainsKey(invoice.Id), BusinessClock.Today()));

    private static async Task<IResult?> SaveChangesAsync(AppDbContext db, CancellationToken ct)
    {
        try { await db.SaveChangesAsync(ct); return null; }
        catch (DbUpdateConcurrencyException) { return Stale(); }
        catch (DbUpdateException exception) when (exception.InnerException is Npgsql.PostgresException { SqlState: Npgsql.PostgresErrorCodes.UniqueViolation })
        {
            return Stale();
        }
    }

    private static IResult Stale() => Results.Conflict(new ApiError("The bank invoice changed. Reload it before continuing."));
}
