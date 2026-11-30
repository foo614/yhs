using YSHeng.Api.Domain;

namespace YSHeng.Api.Features;

public static class DealerFeeEvidence
{
    public static ValidationResult Validate(Vehicle vehicle, Vehicle? previous, IEnumerable<DocumentBlob> documents)
    {
        var validIds = documents.Where(d => d.VehicleId == vehicle.Id && d.Category == FileCategory.PurchaseInvoice).Select(d => d.Id).ToHashSet();
        var errors = new List<ValidationError>();
        void Check(string name, decimal? amount, Guid? documentId, decimal? oldAmount, Guid? oldDocumentId)
        {
            if (documentId.HasValue && !validIds.Contains(documentId.Value))
                errors.Add(new ValidationError("dealer_fee_document_invalid", $"{name} evidence must be a purchase document for this vehicle."));
            if (amount > 0 && !documentId.HasValue && (previous is null || amount != oldAmount || documentId != oldDocumentId))
                errors.Add(new ValidationError("dealer_fee_document_required", $"{name} requires supporting evidence."));
        }
        Check("Trailer fee", vehicle.DealerTrailerFee, vehicle.DealerTrailerFeeDocumentId, previous?.DealerTrailerFee, previous?.DealerTrailerFeeDocumentId);
        Check("Parking fee", vehicle.DealerParkingFee, vehicle.DealerParkingFeeDocumentId, previous?.DealerParkingFee, previous?.DealerParkingFeeDocumentId);
        Check("Late charge", vehicle.DealerLateCharge, vehicle.DealerLateChargeDocumentId, previous?.DealerLateCharge, previous?.DealerLateChargeDocumentId);
        Check("Discount", vehicle.DealerDiscount, vehicle.DealerDiscountDocumentId, previous?.DealerDiscount, previous?.DealerDiscountDocumentId);
        return new ValidationResult(errors);
    }
}
