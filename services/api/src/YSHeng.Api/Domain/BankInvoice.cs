using System.ComponentModel.DataAnnotations.Schema;

namespace YSHeng.Api.Domain;

public sealed record BankInvoice
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid LoanId { get; init; }
    public Guid VehicleId { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public Guid CustomerId { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public Guid? PaymentRecordId { get; init; }
    public int Version { get; init; } = 1;
    public string? InvoiceNumber { get; init; }
    public DateOnly InvoiceDate { get; init; }
    public string IssuerName { get; init; } = "YS Heng Automotive Sdn. Bhd.";
    public string? IssuerAddress { get; init; }
    public string BankName { get; init; } = "";
    public string? BankAddress { get; init; }
    public string? BankReference { get; init; }
    public string BuyerName { get; init; } = "";
    public string? BuyerAddress { get; init; }
    public string? BuyerPhone { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public string? BuyerIdentityNumber { get; init; }
    public string PlateNumber { get; init; } = "";
    public string VehicleDescription { get; init; } = "";
    public int? VehicleYear { get; init; }
    public string? ChassisNumber { get; init; }
    public string? EngineNumber { get; init; }
    public decimal SalesPrice { get; init; }
    public decimal LoanAmount { get; init; }
    public decimal DepositAmount { get; init; }
    public decimal DownPaymentAmount { get; init; }
    public decimal DiscountAmount { get; init; }
    public decimal RegistrationFee { get; init; }
    public decimal InsuranceAmount { get; init; }
    public bool InsuranceIncludedInPrice { get; init; } = true;
    public decimal RoadTaxAmount { get; init; }
    public bool RoadTaxIncludedInPrice { get; init; } = true;
    public decimal OtherCharges { get; init; }
    public string? Remarks { get; init; }
    public DateOnly? PostedDate { get; init; }
    public DateOnly? FollowUpDate { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public DateTime? IssuedAt { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public byte[]? IssuedPdf { get; init; }
    [NotMapped]
    public string Status { get; init; } = "Draft";
    [NotMapped]
    public bool IsFollowUpDue { get; init; }
    [NotMapped]
    public decimal TotalAmount => SalesPrice - DiscountAmount + RegistrationFee + OtherCharges +
        (InsuranceIncludedInPrice ? 0 : InsuranceAmount) + (RoadTaxIncludedInPrice ? 0 : RoadTaxAmount);
    [NotMapped]
    public decimal BalanceAmount => TotalAmount - DepositAmount - DownPaymentAmount - LoanAmount;
}
