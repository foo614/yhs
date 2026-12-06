using Microsoft.EntityFrameworkCore;
using YSHeng.Api.Data;
using YSHeng.Api.Domain;

namespace YSHeng.Api.Features;

internal static class FinanceInvoiceLender
{
    private static IQueryable<BankInvoice> IssuedFinancingInvoices(AppDbContext db) =>
        db.BankInvoices.AsNoTracking().Where(bank => bank.IssuedAt.HasValue && bank.PaymentRecordId.HasValue &&
            bank.LoanAmount > 0 && bank.BankName.Trim() != "");

    public static async Task<string?> FindAtIssueAsync(AppDbContext db, PaymentRecord payment, Guid customerId, DateTime issuedAt)
    {
        var linked = await IssuedFinancingInvoices(db)
            .Where(bank => bank.PaymentRecordId == payment.Id && bank.VehicleId == payment.VehicleId &&
                bank.CustomerId == customerId && bank.IssuedAt <= issuedAt)
            .Select(bank => bank.BankName).Take(2).ToListAsync();
        if (linked.Count != 0) return linked.Count == 1 ? linked[0].Trim() : null;

        // A loan without a payment link cannot identify a subsequent sale of the same vehicle.
        if (await db.FinanceInvoices.AnyAsync(invoice => invoice.VehicleId == payment.VehicleId)) return null;

        var loans = await db.LoanApplications.AsNoTracking()
            .Where(loan => loan.VehicleId == payment.VehicleId && loan.CustomerId == customerId &&
                (loan.Status == LoanStatus.Pending || loan.Status == LoanStatus.Submitted ||
                    loan.Status == LoanStatus.Approved || loan.Status == LoanStatus.Done))
            .Select(loan => new { loan.Id, loan.Status }).Take(2).ToListAsync();
        if (loans.Count != 1 || loans[0].Status is not (LoanStatus.Approved or LoanStatus.Done)) return null;

        var selected = await db.LoanBankOptions.AsNoTracking()
            .Where(bank => bank.LoanApplicationId == loans[0].Id && bank.IsSelected &&
                bank.Status == LoanBankOptionStatus.Approved && bank.LoanAmount > 0 && bank.BankName.Trim() != "")
            .Select(bank => bank.BankName).Take(2).ToListAsync();
        return selected.Count == 1 ? selected[0].Trim() : null;
    }

    public static async Task<IReadOnlyList<FinanceInvoice>> ReadForExportAsync(AppDbContext db, DateOnly? from, DateOnly? to)
    {
        // Collection review needs invoice identities outside the selected export period too.
        var invoices = await db.FinanceInvoices.AsNoTracking().ToListAsync();
        var legacy = invoices.Where(invoice => string.IsNullOrWhiteSpace(invoice.LoanBankName) &&
            (!from.HasValue || invoice.InvoiceDate >= from.Value) &&
            (!to.HasValue || invoice.InvoiceDate <= to.Value)).ToList();
        if (legacy.Count == 0) return invoices;

        var payments = legacy.Select(invoice => invoice.PaymentRecordId).Distinct().ToArray();
        var issued = await IssuedFinancingInvoices(db)
            .Where(bank => payments.Contains(bank.PaymentRecordId!.Value))
            .Select(bank => new { bank.PaymentRecordId, bank.VehicleId, bank.CustomerId, bank.IssuedAt, bank.BankName })
            .ToListAsync();
        var byDeal = issued.ToLookup(bank => (bank.PaymentRecordId!.Value, bank.VehicleId, bank.CustomerId));
        var lenderById = new Dictionary<Guid, string>();
        foreach (var invoice in legacy)
        {
            var linked = byDeal[(invoice.PaymentRecordId, invoice.VehicleId, invoice.CustomerId)]
                .Where(bank => bank.IssuedAt <= invoice.CreatedAt).Take(2).ToList();
            if (linked.Count == 1) lenderById[invoice.Id] = linked[0].BankName.Trim();
        }

        return invoices.Select(invoice => lenderById.TryGetValue(invoice.Id, out var lender)
            ? invoice with { LoanBankName = lender } : invoice).ToList();
    }
}
