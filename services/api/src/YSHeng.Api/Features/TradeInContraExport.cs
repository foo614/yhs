using YSHeng.Api.Domain;

namespace YSHeng.Api.Features;

public static partial class AutoCountExcel
{
    private static IReadOnlyList<IReadOnlyList<string>> TradeInContraRows(
        IEnumerable<CollectionTransaction> collections, DateOnly? from, DateOnly? to)
    {
        var rows = new List<IReadOnlyList<string>>
        {
            new[] { "ContraReference", "Event", "AccountingDate", "AccountingBook", "AccountRole", "Party",
                "Debit", "Credit", "SalesInvoiceNumber", "SalesPlate", "PurchaseInvoiceNumber",
                "PurchaseRevision", "AutoCountPurchaseInvoiceNumber", "TradeInPlate", "CustomerReceipt",
                "AgreementReference", "SourceCollectionId", "ReversalReason" }
        };
        var events = new List<(CollectionTransaction Collection, TradeInAllocation Allocation, DateTime At, bool Reversed)>();
        foreach (var collection in collections)
        {
            if (collection.Method != CollectionMethod.TradeInCredit || collection.TradeInAllocation is not { } allocation) continue;
            events.Add((collection, allocation, allocation.PostedAt, false));
            if (allocation.ReversedAt is { } reversedAt) events.Add((collection, allocation, reversedAt, true));
        }
        foreach (var (collection, allocation, at, reversed) in events.OrderBy(item => item.At).ThenBy(item => item.Allocation.Id).ThenBy(item => item.Reversed))
        {
            var date = AutoCountDateRules.SingaporeAccountingDate(at);
            if (!InPeriod(date, from, to)) continue;
            var saleBook = allocation.SalesAccountingBook;
            var purchaseBook = allocation.PurchaseAccountingBook;
            var reference = $"TC-{allocation.Id:N}";
            void Add(InspectionCompany book, string account, string party, bool debitOnPosting)
            {
                var debit = debitOnPosting != reversed;
                rows.Add([reference, reversed ? "Reversal" : "Posting", Date(date), BookName(book), account,
                    party, Money(debit ? allocation.Amount : 0m), Money(debit ? 0m : allocation.Amount),
                    allocation.SalesInvoiceNumber, allocation.SalesPlateNumber, allocation.PurchaseInvoiceNumber,
                    allocation.PurchaseInvoiceRevisionNumber.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    allocation.AutoCountPurchaseInvoiceNumber ?? "", allocation.TradeInPlateNumber,
                    collection.OfficialReceiptNumber ?? "", collection.Reference ?? "", collection.Id.ToString(),
                    reversed ? collection.ReversalReason ?? "" : ""]);
            }

            Add(purchaseBook, "A/P - trade-in seller", allocation.SellerName, true);
            if (saleBook != purchaseBook)
            {
                Add(purchaseBook, "Intercompany payable", BookName(saleBook), false);
                Add(saleBook, "Intercompany receivable", BookName(purchaseBook), true);
            }
            Add(saleBook, "A/R - vehicle buyer", allocation.BuyerName, false);
        }
        return rows;
    }

    private static string BookName(InspectionCompany book) => book switch
    {
        InspectionCompany.YSHengAuto => "YS Heng Auto",
        InspectionCompany.YSHengAutomotive => "YS Heng Automotive",
        _ => throw new ArgumentOutOfRangeException(nameof(book))
    };
}
