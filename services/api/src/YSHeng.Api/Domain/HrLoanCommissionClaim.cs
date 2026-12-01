namespace YSHeng.Api.Domain;

public enum HrLoanClaimStatus { Pending = 0, Approved = 1, Rejected = 2 }

public sealed record HrLoanCommissionClaim
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid LoanId { get; init; }
    public string VehiclePlate { get; init; } = "";
    public string StaffUserId { get; init; } = "";
    public Guid PayPeriodId { get; init; }
    // Legacy claims predate the explicit marker and remain eligible. New claims
    // must be submitted through the special-case flow.
    public bool IsSpecialCase { get; init; } = true;
    public decimal Amount { get; init; } = 100m;
    public HrLoanClaimStatus Status { get; init; }
    public DateTime SubmittedAt { get; init; } = DateTime.UtcNow;
    public DateTime? ReviewedAt { get; init; }
    public string? ReviewedBy { get; init; }
    public string? ReviewNote { get; init; }
}
