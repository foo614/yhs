using Microsoft.EntityFrameworkCore;
using YSHeng.Api.Data;
using YSHeng.Api.Domain;

namespace YSHeng.Api.Features;

public sealed record TradeInOption(
    Guid TradeInVehicleId,
    string PlateNumber,
    Guid PurchaseInvoiceId,
    string PurchaseInvoiceNumber,
    decimal SellerPayableAmount,
    decimal AvailableAmount,
    InspectionCompany? SalesAccountingBook,
    InspectionCompany? PurchaseAccountingBook);

internal sealed record TradeInSource(Vehicle Vehicle, PurchaseInvoice Invoice, string SellerName, decimal SellerPayable, decimal Posted, decimal Pending)
{
    public decimal Remaining => Math.Max(0, SellerPayable - Posted);
    public decimal Available => Math.Max(0, Remaining - Pending);
}

internal static class TradeInCredits
{
    public static async Task<List<TradeInOption>> OptionsAsync(AppDbContext db, Guid paymentId)
    {
        var payment = await db.PaymentRecords.AsNoTracking().FirstOrDefaultAsync(item => item.Id == paymentId);
        if (payment is null || payment.FinanceWorkflowVersion != 2 || !FinanceV2Rules.HasApprovedVariance(payment)) return [];
        var invoice = await db.FinanceInvoices.AsNoTracking().FirstOrDefaultAsync(item => item.PaymentRecordId == paymentId);
        var sale = await db.Vehicles.AsNoTracking().FirstOrDefaultAsync(item => item.Id == payment.VehicleId);
        if (!FinanceV2Rules.ValidateCanonicalBuyer(payment, invoice, sale).IsValid ||
            invoice is null || sale is null || !HasMatchingSalesInvoice(payment, invoice)) return [];
        var buyer = await db.Customers.AsNoTracking().SingleOrDefaultAsync(item => item.Id == invoice.CustomerId);
        var buyerIc = ContactRules.NormalizeIcNumber(buyer?.IcNumber);
        if (buyerIc.Length != 12) return [];
        var collections = await db.CollectionTransactions.AsNoTracking().Where(item => item.PaymentRecordId == paymentId).ToListAsync();
        var saleAvailable = FinanceV2Rules.AvailableToAllocate(payment, collections);
        if (saleAvailable <= 0) return [];
        var salesAccountingBook = collections.FirstOrDefault(item => item.Status != CollectionStatus.Reversed && item.SalesAccountingBook.HasValue)?.SalesAccountingBook;

        // Owner writes store a normalized IC. Handle older formatted values as well.
        var owners = await db.Owners.AsNoTracking().Select(owner => new { owner.Id, owner.IcNumber }).ToListAsync();
        var ownerIds = owners.Where(owner => ContactRules.NormalizeIcNumber(owner.IcNumber) == buyerIc).Select(owner => owner.Id).ToArray();
        var vehicles = await db.Vehicles.AsNoTracking().Where(vehicle => vehicle.Id != sale.Id &&
            vehicle.OwnerId.HasValue && ownerIds.Contains(vehicle.OwnerId.Value)).OrderBy(vehicle => vehicle.PlateNumber).ToListAsync();
        var options = new List<TradeInOption>();
        foreach (var vehicle in vehicles)
        {
            var source = await FindSourceAsync(db, vehicle, buyerIc);
            if (source is { Available: > 0 })
            {
                var purchaseAccountingBook = await db.CollectionTransactions.AsNoTracking()
                    .Where(item => item.Status != CollectionStatus.Reversed && item.TradeInVehicleId == vehicle.Id && item.PurchaseAccountingBook.HasValue)
                    .Select(item => item.PurchaseAccountingBook).FirstOrDefaultAsync();
                options.Add(new TradeInOption(vehicle.Id, source.Vehicle.PlateNumber, source.Invoice.Id, source.Invoice.InvoiceNumber,
                    source.Remaining, Math.Min(source.Available, saleAvailable), salesAccountingBook, purchaseAccountingBook));
            }
        }
        return options;
    }

    public static async Task<TradeInSource?> LoadForAllocationAsync(
        AppDbContext db, Vehicle sale, FinanceInvoice salesInvoice, Guid tradeInVehicleId,
        InspectionCompany salesAccountingBook, InspectionCompany purchaseAccountingBook, Guid? existingCollectionId = null)
    {
        if (sale.Id == tradeInVehicleId || !Enum.IsDefined(sale.StockOwner)) return null;
        var vehicle = await db.Vehicles.AsNoTracking().FirstOrDefaultAsync(item => item.Id == tradeInVehicleId);
        if (vehicle is null || !vehicle.OwnerId.HasValue) return null;
        var buyer = await db.Customers.FromSqlInterpolated($"SELECT * FROM \"Customers\" WHERE \"Id\" = {salesInvoice.CustomerId} FOR SHARE").AsNoTracking().SingleOrDefaultAsync();
        var buyerIc = ContactRules.NormalizeIcNumber(buyer?.IcNumber);
        if (buyerIc.Length != 12) return null;
        var owner = await db.Owners.FromSqlInterpolated($"SELECT * FROM \"Owners\" WHERE \"Id\" = {vehicle.OwnerId.Value} FOR SHARE").AsNoTracking().SingleOrDefaultAsync();
        if (ContactRules.NormalizeIcNumber(owner?.IcNumber) != buyerIc) return null;
        var purchaseInvoiceId = await db.PurchaseInvoices.AsNoTracking()
            .Where(item => item.VehicleId == tradeInVehicleId && item.SourceType == PurchaseInvoiceSourceType.OwnerAcquisition)
            .Select(item => (Guid?)item.Id).SingleOrDefaultAsync();
        if (!purchaseInvoiceId.HasValue) return null;
        await PurchaseInvoiceConcurrencyLock.AcquireAsync(db, purchaseInvoiceId.Value);
        if (await db.CollectionTransactions.AsNoTracking().AnyAsync(item => item.Status != CollectionStatus.Reversed &&
            ((item.PaymentRecordId == salesInvoice.PaymentRecordId && item.SalesAccountingBook.HasValue && item.SalesAccountingBook != salesAccountingBook) ||
             (item.TradeInVehicleId == tradeInVehicleId && item.PurchaseAccountingBook.HasValue && item.PurchaseAccountingBook != purchaseAccountingBook))))
            return null;
        return await FindSourceAsync(db, vehicle, buyerIc, existingCollectionId);
    }

    public static TradeInAllocation Post(CollectionTransaction collection, FinanceInvoice invoice, TradeInSource source, DateTime at, string actorUserId) => new()
    {
        CollectionTransactionId = collection.Id,
        PaymentRecordId = invoice.PaymentRecordId,
        FinanceInvoiceId = invoice.Id,
        SalesInvoiceNumber = invoice.InvoiceNumber,
        SalesVehicleId = invoice.VehicleId,
        SalesPlateNumber = invoice.VehiclePlateNumber,
        BuyerCustomerId = invoice.CustomerId,
        BuyerName = invoice.CustomerName,
        TradeInVehicleId = source.Vehicle.Id,
        TradeInPlateNumber = source.Vehicle.PlateNumber,
        PurchaseInvoiceId = source.Invoice.Id,
        PurchaseInvoiceNumber = source.Invoice.InvoiceNumber,
        PurchaseInvoiceRevisionNumber = source.Invoice.CurrentRevisionNumber,
        AutoCountPurchaseInvoiceNumber = source.Invoice.AutoCountInvoiceNumber,
        SellerOwnerId = source.Invoice.OwnerId!.Value,
        SellerName = source.SellerName,
        StockOwner = source.Vehicle.StockOwner,
        SalesAccountingBook = collection.SalesAccountingBook!.Value,
        PurchaseAccountingBook = collection.PurchaseAccountingBook!.Value,
        Amount = collection.Amount,
        SellerPayableBefore = source.Remaining,
        SellerPayableAfter = source.Remaining - collection.Amount,
        PostedAt = at,
        PostedBy = actorUserId
    };

    public static async Task<TradeInSource?> FindSourceAsync(AppDbContext db, Vehicle vehicle, string? buyerIc = null,
        Guid? existingCollectionId = null, Guid? existingVoucherId = null)
    {
        if (vehicle.OwnerId is not { } ownerId || vehicle.PurchaseSource != VehiclePurchaseSource.YSHeng) return null;
        var invoice = await db.PurchaseInvoices.AsNoTracking().SingleOrDefaultAsync(item => item.VehicleId == vehicle.Id &&
            item.SourceType == PurchaseInvoiceSourceType.OwnerAcquisition);
        if (invoice is null || invoice.OwnerId != ownerId || invoice.SupplierId.HasValue ||
            invoice.AccountingStatus != AccountingConfirmationStatus.FinanceConfirmed || invoice.CurrentRevisionNumber <= 0 ||
            invoice.Amount <= 0 || string.IsNullOrWhiteSpace(invoice.InvoiceNumber)) return null;
        var revision = await db.PurchaseInvoiceRevisions.AsNoTracking()
            .Where(item => item.PurchaseInvoiceId == invoice.Id && item.RevisionNumber == invoice.CurrentRevisionNumber)
            .Select(item => new { item.SellerIcNumber, item.SellerName, item.SellerType, item.AccountingStatus, item.SourceOwnerId,
                item.SourceVehicleId, item.Amount, item.PaymentReference, Issued = item.Content.Length > 0 }).SingleOrDefaultAsync();
        if (revision is null || !revision.Issued || revision.SellerType != PurchaseInvoiceSellerType.Private ||
            revision.AccountingStatus != AccountingConfirmationStatus.FinanceConfirmed ||
            revision.SourceOwnerId != ownerId || revision.SourceVehicleId != vehicle.Id || revision.Amount != invoice.Amount ||
            string.IsNullOrWhiteSpace(revision.SellerName) || (buyerIc is not null && ContactRules.NormalizeIcNumber(revision.SellerIcNumber) != buyerIc))
            return null;
        var settlements = await db.SettlementReminders.AsNoTracking().Where(item => item.VehicleId == vehicle.Id).ToListAsync();
        var payable = SellerPayable(vehicle, invoice, revision.PaymentReference, settlements);
        if (!payable.HasValue) return null;

        // Vouchers do not have a seller ID. A voucher for this vehicle and its named seller
        // may already reserve the payable, so include matching pending and paid vouchers.
        var ownerName = await db.Owners.AsNoTracking().Where(item => item.Id == ownerId).Select(item => item.Name).SingleOrDefaultAsync();
        if (ownerName is null) return null;
        var vouchers = await db.PaymentVouchers.AsNoTracking().Where(item => item.VehicleId == vehicle.Id && item.Id != existingVoucherId)
            .Select(item => new { item.PayeeName, item.Amount, item.Status }).ToListAsync();
        var matchingVouchers = vouchers.Where(item => SellerNameMatches(item.PayeeName, revision.SellerName, ownerName)).ToList();
        if (matchingVouchers.Any(item => item.Amount < 0)) return null;
        var externallyPaid = matchingVouchers.Where(item => item.Status == PaymentVoucherStatus.Paid).Sum(item => item.Amount);
        var voucherReserved = matchingVouchers.Where(item => item.Status is PaymentVoucherStatus.Pending or PaymentVoucherStatus.Approved).Sum(item => item.Amount);
        var posted = await db.TradeInAllocations.AsNoTracking()
            .Where(item => item.PurchaseInvoiceId == invoice.Id && item.ReversedAt == null).SumAsync(item => item.Amount);
        var pending = await db.CollectionTransactions.AsNoTracking().Where(item => item.TradeInVehicleId == vehicle.Id &&
            item.Method == CollectionMethod.TradeInCredit && item.Status == CollectionStatus.Pending && item.Id != existingCollectionId)
            .SumAsync(item => item.Amount);
        return new TradeInSource(vehicle, invoice, revision.SellerName, Math.Max(0, payable.Value - externallyPaid), posted, pending + voucherReserved);
    }

    public static decimal? SellerPayable(Vehicle vehicle, PurchaseInvoice invoice, string? revisionPaymentReference, IReadOnlyList<SettlementReminder> settlements)
    {
        // A payment reference or a closed historical seller settlement gives no verified outstanding amount.
        if (!string.IsNullOrWhiteSpace(invoice.PaymentReference) || !string.IsNullOrWhiteSpace(revisionPaymentReference) ||
            settlements.Any(item => item.IsPaid && (item.Direction is SettlementDirection.PaySeller or SettlementDirection.LegacyPaySeller)))
            return 0;
        var active = settlements.Where(item => item.SupersededById == null).ToList();
        if (active.Any(item => item.OwnerId.HasValue && item.OwnerId != vehicle.OwnerId)) return null;
        var bank = active.Where(item => item.Direction == SettlementDirection.PayBank).ToList();
        var seller = active.Where(item => item.Direction != SettlementDirection.PayBank).ToList();
        if (bank.Count > 1 || seller.Count > 1) return null;
        var bankDebt = bank.SingleOrDefault()?.BankDebtAmount ?? seller.SingleOrDefault()?.BankDebtAmount;
        if (bank.Count == 1 && (bank[0].BankDebtAmount is not > 0 || bank[0].BankDebtAmount != bank[0].Amount)) return null;
        if (bankDebt is < 0 || (bankDebt is null && vehicle.HasBankDebt != false) ||
            (bankDebt is > 0 && vehicle.HasBankDebt == false) || (bankDebt is 0 && vehicle.HasBankDebt == true)) return null;
        if (seller.SingleOrDefault() is { } reminder)
        {
            if (reminder.BankDebtAmount.HasValue && reminder.BankDebtAmount != bankDebt) return null;
            if (reminder.Direction is SettlementDirection.InternalOffset or SettlementDirection.CollectFromSeller) return 0;
            return decimal.Round(Math.Max(0, Math.Min(reminder.Amount, invoice.Amount - (bankDebt ?? 0))), 2, MidpointRounding.ToZero);
        }
        return decimal.Round(Math.Max(0, invoice.Amount - (bankDebt ?? 0)), 2, MidpointRounding.ToZero);
    }

    public static bool SellerNameMatches(string payeeName, string invoiceSellerName, string currentSellerName)
    {
        static string Normalize(string value) => string.Concat(value.Where(char.IsLetterOrDigit)).ToUpperInvariant();
        var payee = Normalize(payeeName);
        return payee.Length > 0 && (payee == Normalize(invoiceSellerName) || payee == Normalize(currentSellerName));
    }

    public static bool HasMatchingSalesInvoice(PaymentRecord payment, FinanceInvoice invoice) =>
        invoice.Amount == payment.NettPrice && !string.IsNullOrWhiteSpace(invoice.InvoiceNumber);

    public static Task<bool> HasActiveReservationsAsync(AppDbContext db, Guid vehicleId) =>
        db.CollectionTransactions.AnyAsync(item => item.TradeInVehicleId == vehicleId && item.Status != CollectionStatus.Reversed);

    public static async Task<bool> VoucherFitsAsync(AppDbContext db, PaymentVoucher voucher, Guid? existingVoucherId = null)
    {
        if (!await HasActiveReservationsAsync(db, voucher.VehicleId)) return true;
        var vehicle = await db.Vehicles.AsNoTracking().SingleAsync(item => item.Id == voucher.VehicleId);
        var ownerName = await db.Owners.AsNoTracking().Where(item => item.Id == vehicle.OwnerId).Select(item => item.Name).SingleOrDefaultAsync();
        var invoiceSeller = await db.PurchaseInvoices.AsNoTracking()
            .Where(item => item.VehicleId == vehicle.Id && item.SourceType == PurchaseInvoiceSourceType.OwnerAcquisition)
            .Join(db.PurchaseInvoiceRevisions.AsNoTracking(), item => new { Id = item.Id, Revision = item.CurrentRevisionNumber },
                revision => new { Id = revision.PurchaseInvoiceId, Revision = revision.RevisionNumber }, (_, revision) => revision.SellerName)
            .SingleOrDefaultAsync();
        if (!SellerNameMatches(voucher.PayeeName, invoiceSeller ?? "", ownerName ?? "")) return true;
        var source = await FindSourceAsync(db, vehicle, existingVoucherId: existingVoucherId);
        return source is not null && voucher.Amount <= source.Available;
    }

    public static ValidationResult Unavailable() => new([
        new("collection_trade_in_unavailable", "Select a trade-in with the same verified buyer and seller and an unpaid owner purchase invoice. Check that both company selections match the companies already confirmed for those invoices.")
    ]);

    public static ValidationResult ExcessAmount() => new([
        new("collection_trade_in_exceeds_payable", "The trade-in credit exceeds the available seller payable. Refresh and review both invoice balances.")
    ]);
}
