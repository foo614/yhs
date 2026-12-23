using System.Globalization;
using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;
using YSHeng.Api.Domain;
using SkiaSharp;
using UglyToad.PdfPig;

namespace YSHeng.Api.Features;

public sealed record LeadRequest(Guid VehicleId, string CustomerName, string Phone, string? Message, string? SourcePage = null, string? SourceReferrer = null, string? SourceCampaign = null);
public sealed record ContactEnquiryRequest(string CustomerName, string Phone, string? Message, string? SourcePage = null, string? SourceReferrer = null, string? SourceCampaign = null, Guid? BudgetSearchId = null, int? VehicleBudget = null);
public sealed record BudgetSearchRequest(int VehicleBudget);
public sealed record ShowroomEnquiryRequest(string VehicleType, string? PreferredBrand, string? PreferredModel, string BudgetRange, string CustomerName, string Phone, string? Email);
public sealed record HrLeaveAdjustmentRequest(string StaffUserId, HrLeaveAdjustmentType Type, HrLeaveAdjustmentDirection Direction, decimal Days, string Reason);
public sealed record HrAttendanceQrChallengeResponse(Guid Id, string Token, DateTime ExpiresAt);
public sealed record HrAttendanceQrRedemptionRequest(string Token, HrAttendanceAction Action, bool ConfirmEarly = false, string? Reason = null);
public sealed record HrCheckOutRequest(bool ConfirmEarly = false, string? Reason = null);
public sealed record HrCheckInRequest(string? Reason = null);
public sealed record HrCorrectionRequest(Guid? AttendanceRecordId, string StaffUserId, DateOnly AttendanceDate, DateTime CheckInAt, DateTime? CheckOutAt, string Reason);
public sealed record HrCorrectionDecision(bool Approve, string? Notes);
public sealed record HrBonusInput(int Version, decimal Amount);
public sealed record HrStatutoryInput(int Version, decimal? EmployeeEpf, decimal? EmployerEpf, decimal? EmployeeSocso, decimal? EmployerSocso, decimal? EmployeeEis, decimal? EmployerEis, decimal? Pcb, string Reference);
public sealed record HrPayrollDecision(int Version, string Action, string? Notes);
public sealed record HrPayrollSelection(string StaffUserId, string Action, string PreviewToken);
public sealed record HrPayrollDayReviewRequest(decimal? CreditedDays, string? Notes);
public sealed record HrPayrollProfileRequest(Guid Id, string StaffUserId, HrEmploymentType EmploymentType, HrMonthlyPayrollMethod? MonthlyPayrollMethod, decimal MonthlyBaseSalary, decimal HourlyRate, decimal OvertimeHours, decimal OvertimeRate, decimal Allowances, decimal ManualDeductions, string? Notes);
public sealed record HrPayrollPreparationRequest(List<HrPayrollSelection>? Selections);
public sealed record HrPayrollCandidate(string StaffUserId, string StaffName, HrPayslip? ExistingPayslip, HrPayslip? Draft, string? Action, string? BlockingReason, string? PreviewToken);
public sealed record HrBusinessTripDecisionRequest(HrBusinessTripStatus Status, string? DecisionNotes = null);
public sealed record HrOutstationAttendanceRequest(Guid BusinessTripId);
public sealed record HrAttendanceDashboardPerson(
    string StaffUserId,
    string StaffDisplayName,
    bool CheckedIn,
    bool CheckedOut,
    bool FullDayLeave,
    bool Outstation,
    bool NeedsCheckInReview,
    DateTime? FirstCheckInAt,
    DateTime? LastCheckOutAt,
    DateTime? ScheduledStartAt,
    DateTime? ScheduledEndAt,
    HrAttendanceVerificationMethod? VerificationMethod);
public sealed record HrAttendanceDashboardDay(
    DateOnly Date,
    int CheckedIn,
    int FullDayLeave,
    int Outstation,
    int ScheduledReview,
    IReadOnlyList<HrAttendanceDashboardPerson> People);
public sealed record HrAttendanceDashboardSummary(
    DateOnly Today,
    int CheckedInToday,
    int CheckedOutToday,
    int OpenSessionsToday,
    int OfficeQrSessionsToday,
    int ManualSessionsToday,
    int OutstationSessionsToday,
    int PendingBusinessTripRequests,
    int ActiveOutstationToday,
    int UpcomingApprovedTrips,
    int FullDayLeaveToday,
    int OutstationToday,
    int ScheduledReviewToday,
    IReadOnlyList<HrAttendanceDashboardDay> Days);
public sealed record HrAvailabilityCalendarItem(
    string StaffUserId,
    string StaffDisplayName,
    DateOnly StartDate,
    DateOnly EndDate,
    string Kind,
    string Status,
    string? Location,
    string? Purpose,
    Guid RequestId,
    string? StartSession = null,
    string? EndSession = null);
public sealed record HrAttendanceReminderPolicyRequest(bool IsEnabled, int LeadHours);
public sealed record HrAttendanceReminderItem(HrAttendanceReminderType Type, string StaffUserId, string Message, DateOnly DueDate);
public sealed record HrAttendanceNotificationItem(Guid Id, HrAttendanceReminderType Type, Guid? AttendanceCorrectionId, string Message, DateTime CreatedAt, DateTime? ReadAt);
public sealed record PublicVehicleResponse(Guid Id, string PlateNumber, string Make, string Model, int Year, StockOwner StockOwner, VehicleStatus Status, decimal SellingPrice);
public sealed record PublicVehicleDetailResponse(Guid Id, string PlateNumber, string Make, string Model, int Year, StockOwner StockOwner, VehicleStatus Status, decimal SellingPrice, string? DescriptionMarkdown);
public sealed record PublicVehicleCatalogModelResponse(string Make, string Model);
public sealed record VehicleCatalogModelRequest(string Make, string Model, bool IsActive = true);
public sealed record BackOfficeVehicleResponse(
    Guid Id,
    string PlateNumber,
    string? ChassisNumber,
    string? EngineNumber,
    string Make,
    string Model,
    int Year,
    StockOwner StockOwner,
    VehiclePurchaseSource PurchaseSource,
    string StockLocation,
    VehicleStatus Status,
    bool IsPublic,
    string? PublicDescriptionMarkdown,
    decimal SellingPrice,
    decimal ContraRangePrice,
    string? UcdStatus,
    Guid? CustomerId,
    Guid? OwnerId,
    bool? HasSpareKey,
    DateOnly IntakeDate,
    DateTime? IntakeAt,
    DateTime? SoldAt,
    decimal? PurchasePrice = null,
    decimal? ModifiedPurchasePrice = null,
    decimal? AdditionalCharges = null,
    decimal? RefurbishmentTotal = null,
    decimal? RepairCost = null,
    decimal? CommissionTotal = null,
    decimal? OutstationPickupAllowance = null,
    DateTime? OutstationPickupScheduledAt = null,
    string? OutstationPickupBookingSlip = null,
    bool? BossConfirmed = null,
    decimal? DealerProcessingFee = null,
    decimal? DealerTrailerFee = null,
    decimal? DealerParkingFee = null,
    decimal? DealerLateCharge = null,
    decimal? DealerDiscount = null,
    Guid? DealerTrailerFeeDocumentId = null,
    Guid? DealerParkingFeeDocumentId = null,
    Guid? DealerLateChargeDocumentId = null,
    Guid? DealerDiscountDocumentId = null,
    string? SaleKind = null);

public static class BackOfficeVehicleResponses
{
    public static BackOfficeVehicleResponse ToResponse(Vehicle vehicle, bool canViewPrivateFields, decimal? repairCost = null) =>
        new(
            vehicle.Id,
            vehicle.PlateNumber,
            vehicle.ChassisNumber,
            vehicle.EngineNumber,
            vehicle.Make,
            vehicle.Model,
            vehicle.Year,
            vehicle.StockOwner,
            vehicle.PurchaseSource,
            vehicle.StockLocation,
            vehicle.Status,
            vehicle.IsPublic,
            vehicle.PublicDescriptionMarkdown,
            vehicle.SellingPrice,
            vehicle.ContraRangePrice,
            vehicle.UcdStatus,
            vehicle.CustomerId,
            vehicle.OwnerId,
            vehicle.HasSpareKey,
            vehicle.IntakeDate,
            vehicle.IntakeAt,
            vehicle.SoldAt,
            canViewPrivateFields ? vehicle.PurchasePrice : null,
            canViewPrivateFields ? vehicle.ModifiedPurchasePrice : null,
            canViewPrivateFields ? vehicle.AdditionalCharges : null,
            canViewPrivateFields ? vehicle.RefurbishmentTotal : null,
            canViewPrivateFields ? repairCost : null,
            canViewPrivateFields ? vehicle.CommissionTotal : null,
            canViewPrivateFields ? vehicle.OutstationPickupAllowance : null,
            canViewPrivateFields ? vehicle.OutstationPickupScheduledAt : null,
            canViewPrivateFields ? vehicle.OutstationPickupBookingSlip : null,
            canViewPrivateFields ? vehicle.BossConfirmed : null,
            canViewPrivateFields ? vehicle.DealerProcessingFee : null,
            canViewPrivateFields ? vehicle.DealerTrailerFee : null,
            canViewPrivateFields ? vehicle.DealerParkingFee : null,
            canViewPrivateFields ? vehicle.DealerLateCharge : null,
            canViewPrivateFields ? vehicle.DealerDiscount : null,
            canViewPrivateFields ? vehicle.DealerTrailerFeeDocumentId : null,
            canViewPrivateFields ? vehicle.DealerParkingFeeDocumentId : null,
            canViewPrivateFields ? vehicle.DealerLateChargeDocumentId : null,
            canViewPrivateFields ? vehicle.DealerDiscountDocumentId : null,
            vehicle.CustomerId.HasValue && vehicle.SaleKindCustomerId == vehicle.CustomerId ? vehicle.SaleKind : null);
}
public sealed record RepairApprovalRequest(string? Notes, decimal? ExpectedCost = null);
public sealed record CashSaleRequest(Guid CustomerId);
public sealed record LoanAgreementSigningBackfillRequest(DateOnly? AgreementSignedAt, string? Reason);
public sealed record BackOfficeVehicleLookupResponse(Guid Id, string PlateNumber, string Make, string Model, int Year, StockOwner StockOwner, VehicleStatus Status, Guid? CustomerId, decimal SellingPrice, decimal AdditionalCharges, string? SalesAgentUserId, string? SaleKind = null, bool? DeliveryEligible = null);
public sealed record SettlementDraftResponse(Guid VehicleId, Guid? OwnerId, decimal PurchasePrice);
public sealed record VehicleIntakeSettlementRequest(decimal BankDebtAmount, decimal? ExpectedPurchasePrice = null, DateOnly? Deadline = null, string? BankName = null, string? BankAccountNumber = null, bool HasDebt = true);
public sealed record SettlementCreateRequest(Guid VehicleId, decimal BankDebtAmount, decimal? ExpectedPurchasePrice = null, DateOnly? Deadline = null);
public sealed record SettlementUpdateRequest(
    decimal? BankDebtAmount,
    DateOnly? Deadline,
    decimal ExpectedAmount,
    SettlementDirection ExpectedDirection,
    decimal? ExpectedBankDebtAmount,
    DateOnly ExpectedDeadline,
    bool ExpectedIsPaid,
    Guid? Id = null);
public sealed record SettlementStatusUpdateRequest(
    bool IsPaid,
    decimal ExpectedAmount,
    SettlementDirection ExpectedDirection,
    decimal? ExpectedBankDebtAmount,
    DateOnly ExpectedDeadline,
    bool ExpectedIsPaid,
    Guid? Id = null);
public sealed record VehicleIntakeRequest(Vehicle Vehicle, VehicleIntakeSettlementRequest? Settlement, Owner? NewOwner = null);
public sealed record VehicleIntakeResponse(BackOfficeVehicleResponse Vehicle, SettlementReminder? Settlement, Owner? CreatedOwner = null);
public sealed record OwnerIdentityCardPreviewResponse(OcrExtractionResult Result, Owner? ExistingOwner);
public sealed record DashboardSummary(
    int TotalStock,
    decimal PurchaseCost,
    int PendingLoan,
    decimal OutstandingPayment,
    int SettlementDue,
    decimal RepairCost,
    decimal EstimatedProfit,
    decimal TotalProfit,
    int VehicleAging,
    DashboardAgingBucket[] AgingBuckets,
    string TopSupplier,
    int SalesPerformance,
    DashboardCountSlice[] StockStatusMix,
    DashboardCountSlice[] StockOwnerMix,
    DashboardAmountSlice[] MoneyRiskBreakdown,
    DashboardWorkflowBlockers WorkflowBlockers,
    DashboardSalesFunnel SalesFunnel,
    DashboardCountSlice[] TopEnquiredVehicles,
    DashboardAmountSlice[] RepairCostByVehicle,
    DashboardCountSlice[] TopSellingModels,
    DashboardCountSlice[] LeadTrend,
    int LeadsAwaitingFirstResponse,
    DashboardCountSlice[] RepairWorkInProgress,
    decimal RealisedProfit,
    DashboardProfitTrendSlice[] MonthlyProfitTrend,
    DashboardAmountSlice[] ProfitBreakdown,
    DashboardAmountSlice[] SupplierSpendTop,
    int TotalSales,
    decimal ActualProfit,
    decimal OutstandingCollection,
    decimal SettlementDueAmount,
    DashboardRefurbishmentSummary Refurbishment)
{
    public DashboardAiDocumentProcessing AiDocumentProcessing { get; init; } = DashboardAiDocumentProcessing.Empty;
    public BudgetSearchAnalytics? BudgetSearchAnalytics { get; init; }
}

public sealed record BudgetSearchAnalytics(int Searches, int NoMatches, int Enquiries, List<BudgetSearchBand> Bands);
public sealed record BudgetSearchBand(int Minimum, int NoMatches);

public sealed record DashboardAgingBucket(string Label, int Count);
public sealed record DashboardCountSlice(string Label, int Count);
public sealed record DashboardAmountSlice(string Label, decimal Amount);
public sealed record DashboardProfitTrendSlice(string Label, decimal EstimatedProfit, decimal SoldProfit, int SoldCount);
public sealed record DashboardAnalyticsPeriod(DateOnly? From, DateOnly? To);
public sealed record DashboardRefurbishmentSummary(
    decimal FinalRepairSpend,
    int VehicleCount,
    decimal AverageSpendPerVehicle,
    int WorkInProgressCount,
    int OverdueWorkCount,
    DashboardAmountSlice[] HighestCostVehicles);

public static class DashboardSummaryPrivacy
{
    public static DashboardSummary ForRole(DashboardSummary summary, bool canViewPrivateFinancials) => canViewPrivateFinancials
        ? summary
        : summary with
        {
            PurchaseCost = 0m,
            OutstandingPayment = 0m,
            SettlementDue = 0,
            RepairCost = 0m,
            EstimatedProfit = 0m,
            TotalProfit = 0m,
            MoneyRiskBreakdown = [],
            RepairCostByVehicle = [],
            RealisedProfit = 0m,
            ProfitBreakdown = [],
            ActualProfit = 0m,
            OutstandingCollection = 0m,
            SettlementDueAmount = 0m,
            SupplierSpendTop = [],
            Refurbishment = summary.Refurbishment with
            {
                FinalRepairSpend = 0m,
                AverageSpendPerVehicle = 0m,
                HighestCostVehicles = []
            }
        };
}
public sealed record DashboardWorkflowBlockers(DashboardCountSlice[] ByType, DashboardCountSlice[] DueBuckets);
public sealed record DashboardSalesFunnel(DashboardCountSlice[] Stages, decimal ConversionRate);
public sealed record DashboardAiDocumentCategory(
    string Category,
    string Label,
    int ScanCount,
    int AcceptedCount,
    int RejectedCount,
    int ReviewedCount,
    int ComparedFieldCount,
    int CorrectFieldCount,
    int CorrectedFieldCount,
    decimal? AccuracyPercent,
    int LowConfidenceCount,
    int FailedCount);
public sealed record DashboardAiDocumentProcessing(
    int ScanCount,
    int AcceptedCount,
    int RejectedCount,
    int ReviewedCount,
    int ComparedFieldCount,
    int CorrectFieldCount,
    int CorrectedFieldCount,
    decimal? AccuracyPercent,
    int LowConfidenceCount,
    int FailedCount,
    int PendingReviewCount,
    int UsedThisMonth,
    int MonthlyRequestLimit,
    int RemainingThisMonth,
    DashboardAiDocumentCategory[] Categories)
{
    public static readonly DashboardAiDocumentProcessing Empty = new(0, 0, 0, 0, 0, 0, 0, null, 0, 0, 0, 0, 0, 0, []);
}
public sealed record SupplierSummary(string SupplierName, int InvoiceCount, decimal TotalAmount);
public sealed record SupplierInvoiceAgingView(Guid InvoiceId, string SupplierName, string InvoiceNumber, Guid VehicleId, SupplierInvoiceAgingStatus Status, DateOnly? DueDate, DateOnly? PaidAt, decimal Amount);
public sealed record ReminderItem(string Type, string Title, string VehiclePlate, Guid VehicleId, DateOnly DueDate, decimal? Amount, string? SourceType = null, Guid? SourceId = null);
public sealed record PriorityActionItem(string Type, string Title, string Target, DateOnly DueDate, string? Subject = null, decimal? Amount = null, string? SourceType = null, Guid? SourceId = null, Guid? VehicleId = null);
public sealed record OperationsCalendarCustomerContext(string Name, string? Contact, string Access);
public sealed record CalendarLeaveRange(Guid Id, string StaffUserId, DateOnly StartDate, DateOnly EndDate);

public static class CalendarLeaveRules
{
    public static IEnumerable<CalendarLeaveRange> MergeOverlapping(IEnumerable<HrLeaveRequest> approvedLeaves)
    {
        foreach (var staffLeaves in approvedLeaves.GroupBy(leave => leave.StaffUserId))
        {
            CalendarLeaveRange? range = null;
            foreach (var leave in staffLeaves.OrderBy(leave => leave.StartDate).ThenByDescending(leave => leave.EndDate).ThenBy(leave => leave.Id))
            {
                if (range is null || leave.StartDate > range.EndDate)
                {
                    if (range is not null) yield return range;
                    range = new CalendarLeaveRange(leave.Id, leave.StaffUserId, leave.StartDate, leave.EndDate);
                }
                else if (leave.EndDate > range.EndDate)
                {
                    range = range with { EndDate = leave.EndDate };
                }
            }
            if (range is not null) yield return range;
        }
    }
}

public static class OperationsCalendarPrivacy
{
    public static OperationsCalendarCustomerContext CustomerContext(Customer? customer, IEnumerable<string> roles)
    {
        if (customer is null) return new("No customer linked", null, "NotLinked");
        if (roles.Intersect(DepartmentAccess.CustomerReaders).Any()) return new(customer.Name, customer.Phone, "Full");
        return new("Customer linked", null, "Hidden");
    }
}
public sealed record ValidationError(string Code, string Message);
public sealed record ApiError(string Message);
public sealed record ValidationResult(IReadOnlyList<ValidationError> Errors)
{
    public bool IsValid => Errors.Count == 0;
}
public sealed record LoanDocumentCheck(bool IsComplete, IReadOnlyList<FileCategory> MissingCategories,
    int OriginalDocumentCount = 0, int EditedDocumentCount = 0, int LouDocumentCount = 0, bool HasExplicitOriginal = false);
public sealed record DeliveryEvidenceItem(
    FileCategory Category,
    bool IsPresent,
    Guid? DocumentId,
    string? FileName,
    string? MimeType,
    string? Checksum,
    string? UploadedBy,
    DateTime? UploadedAt);
public sealed record DeliveryDocumentCheck(bool IsComplete, IReadOnlyList<FileCategory> MissingCategories, IReadOnlyList<DeliveryEvidenceItem> Evidence);
public sealed record HealthPayload(string Service, string Status, DateTimeOffset CheckedAt);
public sealed record PublicPhotoPayload(Guid Id, string MimeType, byte[] Bytes);
public sealed record PublicPhotoSummary(Guid Id, string FileName, string MimeType, DateTime UploadedAt, bool IsRepresentativeImage, string? SourceName, string? SourceUrl, string? CreatorAttribution, string? LicenseName, string? LicenseUrl);
public sealed record PhotoThumbnailResult(bool IsValid, byte[]? Thumbnail, ValidationError? Error);

public static class DepartmentAccess
{
    public static readonly string[] VehicleReaders = ["BossAdmin", "Sales", "Loan", "Delivery", "Finance", "Repair"];
    public static readonly string[] VehicleWriters = ["BossAdmin", "Sales"];
    public static readonly string[] CustomerReaders = ["BossAdmin", "Sales", "Loan", "Finance"];
    public static readonly string[] CustomerProfileReaders = ["BossAdmin", "Sales", "Loan", "Delivery", "Finance"];
    public static readonly string[] OwnerReaders = ["BossAdmin", "Sales", "Finance"];
    public static readonly string[] HrManagers = ["BossAdmin", "HrSalary"];

    public static bool CanReadFullVehicleRecords(string role) =>
        VehicleWriters.Contains(role);

    public static bool CanUploadDocument(IEnumerable<string> roles, FileCategory category)
    {
        var roleSet = roles.ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (roleSet.Contains("BossAdmin")) return true;

        return category switch
        {
            FileCategory.PurchaseInvoice => false,
            FileCategory.Voc or FileCategory.IdentityCard or FileCategory.ApDocument or FileCategory.StatusReceipt => roleSet.Contains("Sales"),
            FileCategory.LoanOriginalDocument => roleSet.Contains("Sales"),
            FileCategory.LoanEditedDocument or FileCategory.LoanDocument => roleSet.Contains("Loan"),
            FileCategory.DeliveryDocument or FileCategory.InspectionReceipt or FileCategory.InspectionAppointmentConfirmation or FileCategory.InspectionReport or FileCategory.HandoverPhoto or FileCategory.SignedHandover or FileCategory.Policy or FileCategory.RoadTaxReceipt or FileCategory.WindscreenPolicy => roleSet.Contains("Delivery"),
            FileCategory.RepairInvoice => roleSet.Contains("Repair"),
            FileCategory.PaymentReceipt or FileCategory.PaymentInvoice => roleSet.Contains("Finance"),
            FileCategory.MedicalCertificate => roleSet.Contains("HrSalary"),
            _ => false
        };
    }

    public static bool CanViewDocument(IEnumerable<string> roles, FileCategory category)
    {
        var roleSet = roles.ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (roleSet.Contains("BossAdmin")) return true;
        if (category == FileCategory.PurchaseInvoice) return false;
        if (category is FileCategory.Voc or FileCategory.ApDocument or FileCategory.StatusReceipt or FileCategory.LoanOriginalDocument)
            return roleSet.Contains("Sales") || roleSet.Contains("Loan");
        if (category is FileCategory.LoanEditedDocument or FileCategory.LoanDocument)
            return roleSet.Contains("Loan");
        return CanUploadDocument(roleSet, category);
    }

    public static bool IsHrManager(ClaimsPrincipal principal) =>
        principal.IsInRole("BossAdmin") || principal.IsInRole("HrSalary");

    public static bool IsBossAdmin(ClaimsPrincipal principal) => principal.IsInRole("BossAdmin");

    public static bool CanAccessHrStaff(ClaimsPrincipal principal, string staffUserId) =>
        IsHrManager(principal) || string.Equals(principal.FindFirstValue(ClaimTypes.NameIdentifier), staffUserId, StringComparison.Ordinal);
}

public static class HrRosterRules
{
    public static bool IsValidRange(DateOnly start, DateOnly end)
    {
        if (start == default || end < start || end.Year > 2100) return false;
        // A roster starting on leap day can include 28 February the following year.
        var anniversary = new DateOnly(start.Year + 1, start.Month, 1).AddDays(start.Day - 1);
        return end < anniversary;
    }

    public static DateOnly WeekStart(DateOnly date) => date.AddDays(-((int)date.DayOfWeek + 6) % 7);

    public static (IReadOnlyList<(string StaffId, DateOnly Date)> Generated, IReadOnlyList<DateOnly> UncoveredDates) Generate(
        DateOnly start, DateOnly end, IReadOnlyList<string> brokerIds,
        IReadOnlySet<(string StaffId, DateOnly Date)> existing, Func<string, DateOnly, bool> available)
    {
        var generated = new List<(string StaffId, DateOnly Date)>();
        var uncovered = new List<DateOnly>();
        var history = brokerIds.ToDictionary(id => id, id => existing.Count(item => item.StaffId == id && item.Date < WeekStart(start)));
        for (var week = WeekStart(start); week <= end; week = week.AddDays(7))
        {
            var weekEnd = week.AddDays(6);
            var dates = Enumerable.Range(0, 7).Select(week.AddDays).Where(date => date >= start && date <= end).ToArray();
            var counts = brokerIds.ToDictionary(id => id, id => existing.Count(item => item.StaffId == id && item.Date >= week && item.Date <= weekEnd));
            var daily = dates.ToDictionary(date => date, date => brokerIds.Where(id => existing.Contains((id, date))).ToHashSet());

            foreach (var date in dates)
            {
                var candidates = brokerIds.Where(id => !existing.Contains((id, date)) && available(id, date))
                    .OrderBy(id => counts[id]).ThenBy(id => history[id]).ThenBy(id => id, StringComparer.Ordinal);
                foreach (var id in candidates.Take(Math.Max(0, 3 - daily[date].Count)).ToArray())
                {
                    daily[date].Add(id);
                    generated.Add((id, date));
                    counts[id]++;
                }
                if (daily[date].Count < 3) uncovered.Add(date);
            }

            var weeklyTarget = dates.Length == 7 ? 2 : 0;
            foreach (var id in brokerIds.Where(id => counts[id] < weeklyTarget).OrderBy(id => counts[id]).ThenBy(id => history[id]))
            {
                var candidates = dates.Where(date => !daily[date].Contains(id) && !existing.Contains((id, date)) && available(id, date))
                    .OrderBy(date => daily[date].Count).ThenBy(date => date).Take(weeklyTarget - counts[id]).ToArray();
                foreach (var date in candidates)
                {
                    daily[date].Add(id);
                    generated.Add((id, date));
                    counts[id]++;
                }
            }
            foreach (var id in brokerIds) history[id] += counts[id];
        }
        return (generated, uncovered);
    }
}

public static class DashboardAnalyticsPeriodRules
{
    public static bool TryParse(string? from, string? to, out DashboardAnalyticsPeriod period, out string? error)
    {
        period = new DashboardAnalyticsPeriod(null, null);
        error = null;

        if (string.IsNullOrWhiteSpace(from) && string.IsNullOrWhiteSpace(to)) return true;
        if (string.IsNullOrWhiteSpace(from) || string.IsNullOrWhiteSpace(to))
        {
            error = "Dashboard analytics require both from and to dates in YYYY-MM-DD format.";
            return false;
        }

        if (!DateOnly.TryParseExact(from, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsedFrom)
            || !DateOnly.TryParseExact(to, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsedTo))
        {
            error = "Dashboard analytics dates must use YYYY-MM-DD format.";
            return false;
        }

        if (parsedFrom > parsedTo)
        {
            error = "Dashboard analytics from date must not be after the to date.";
            return false;
        }

        period = new DashboardAnalyticsPeriod(parsedFrom, parsedTo);
        return true;
    }
}

public static class DocumentOwnershipRules
{
    private static readonly FileCategory[] PersonOwnedCategories =
    [
        FileCategory.PurchaseInvoice,
        FileCategory.Voc,
        FileCategory.IdentityCard,
        FileCategory.ApDocument,
        FileCategory.LoanOriginalDocument,
        FileCategory.LoanEditedDocument,
        FileCategory.LoanDocument,
        FileCategory.DeliveryDocument,
        FileCategory.InspectionReport,
        FileCategory.HandoverPhoto,
        FileCategory.SignedHandover,
        FileCategory.Policy,
        FileCategory.RoadTaxReceipt,
        FileCategory.WindscreenPolicy
    ];

    public static DocumentOwnershipType DefaultFor(FileCategory category) => category switch
    {
        FileCategory.PurchaseInvoice or FileCategory.Voc or FileCategory.ApDocument => DocumentOwnershipType.Seller,
        FileCategory.IdentityCard => DocumentOwnershipType.Buyer,
        FileCategory.LoanOriginalDocument or
        FileCategory.LoanEditedDocument or
        FileCategory.LoanDocument or
        FileCategory.DeliveryDocument or
        FileCategory.InspectionReport or
        FileCategory.HandoverPhoto or
        FileCategory.SignedHandover or
        FileCategory.Policy or
        FileCategory.RoadTaxReceipt or
        FileCategory.WindscreenPolicy => DocumentOwnershipType.Buyer,
        _ => DocumentOwnershipType.Vehicle
    };

    public static bool AllowsPersonSelection(FileCategory category) => PersonOwnedCategories.Contains(category);

    public static ValidationResult Validate(FileCategory category, Guid? repairJobId, Guid? paymentRecordId)
        => Validate(category, repairJobId, paymentRecordId, null, null, null);

    public static ValidationResult Validate(
        FileCategory category,
        Guid? repairJobId,
        Guid? paymentRecordId,
        DocumentOwnershipType? ownershipType,
        Guid? customerId,
        Guid? ownerId)
    {
        var errors = new List<ValidationError>();
        if (repairJobId.HasValue && paymentRecordId.HasValue)
        {
            errors.Add(new("document_owner_conflict", "A document can be linked to either a repair job or a payment record, not both."));
        }

        if (repairJobId.HasValue && category != FileCategory.RepairInvoice)
        {
            errors.Add(new("repair_document_category_invalid", "Repair job documents must use the RepairInvoice category."));
        }

        if (paymentRecordId.HasValue && category is not (FileCategory.PaymentReceipt or FileCategory.PaymentInvoice))
        {
            errors.Add(new("payment_document_category_invalid", "Payment documents must use the PaymentReceipt or PaymentInvoice category."));
        }

        if (customerId.HasValue && ownerId.HasValue)
        {
            errors.Add(new("document_person_conflict", "A document can be linked to either a seller or a buyer, not both."));
        }

        var resolvedOwnership = ownershipType ?? DefaultFor(category);
        if (resolvedOwnership is DocumentOwnershipType.Seller or DocumentOwnershipType.Buyer && !AllowsPersonSelection(category))
        {
            errors.Add(new("document_person_ownership_invalid", "This document category is owned by the vehicle and cannot be linked to a seller or buyer."));
        }

        if (resolvedOwnership == DocumentOwnershipType.Seller && customerId.HasValue)
        {
            errors.Add(new("document_seller_link_invalid", "Seller-owned documents must link to the selected original owner."));
        }

        if (resolvedOwnership == DocumentOwnershipType.Buyer && ownerId.HasValue)
        {
            errors.Add(new("document_buyer_link_invalid", "Buyer-owned documents must link to the selected customer."));
        }

        if (resolvedOwnership == DocumentOwnershipType.Vehicle && (customerId.HasValue || ownerId.HasValue))
        {
            errors.Add(new("document_vehicle_link_invalid", "Vehicle-owned documents cannot link to a seller or buyer."));
        }

        if (resolvedOwnership == DocumentOwnershipType.Seller && !ownerId.HasValue && ownershipType.HasValue)
        {
            errors.Add(new("document_seller_required", "Select the seller or original owner for this document."));
        }

        if (resolvedOwnership == DocumentOwnershipType.Buyer && !customerId.HasValue && ownershipType.HasValue)
        {
            errors.Add(new("document_buyer_required", "Select the buyer or customer for this document."));
        }

        return new ValidationResult(errors);
    }
}

public static class ApiErrors
{
    public static ApiError RouteIdMismatch(string entityLabel) =>
        new($"Route id and {entityLabel} id do not match.");
}

public static class PublicInventory
{
    public static IEnumerable<Vehicle> Filter(IEnumerable<Vehicle> vehicles) =>
        vehicles.Where(vehicle => vehicle.BossConfirmed && vehicle.IsPublic && vehicle.Status == VehicleStatus.Available);

    public static PublicVehicleResponse ToResponse(Vehicle vehicle) =>
        new(
            vehicle.Id,
            vehicle.PlateNumber,
            vehicle.Make,
            vehicle.Model,
            vehicle.Year,
            vehicle.StockOwner,
            vehicle.Status,
            vehicle.SellingPrice);

    public static PublicVehicleDetailResponse ToDetailResponse(Vehicle vehicle) =>
        new(
            vehicle.Id,
            vehicle.PlateNumber,
            vehicle.Make,
            vehicle.Model,
            vehicle.Year,
            vehicle.StockOwner,
            vehicle.Status,
            vehicle.SellingPrice,
            vehicle.PublicDescriptionMarkdown);
}

public static class VehicleApprovalRules
{
    public static ValidationResult ValidateCreate(Vehicle vehicle, bool canApprove) =>
        vehicle.BossConfirmed && !canApprove
            ? AdminApprovalRequired()
            : new ValidationResult([]);

    public static ValidationResult ValidateUpdate(Vehicle existing, Vehicle update, bool canApprove)
    {
        if (!canApprove && existing.BossConfirmed && IsSellingPriceChange(existing, update))
        {
            return new ValidationResult([new ValidationError(
                "vehicle_repricing_admin_required",
                "Only Admin can change the selling price after a vehicle has been approved.")]);
        }

        return !IsSellingPriceChange(existing, update) &&
            existing.BossConfirmed != update.BossConfirmed &&
            !canApprove
                ? AdminApprovalRequired()
                : new ValidationResult([]);
    }

    public static bool IsSellingPriceChange(Vehicle existing, Vehicle update) =>
        existing.SellingPrice != update.SellingPrice;

    public static Vehicle EnforceRepricingApproval(Vehicle existing, Vehicle update) =>
        IsSellingPriceChange(existing, update)
            ? update with { BossConfirmed = false, IsPublic = false }
            : update;

    public static ValidationResult ValidateRepricingReceivableLock(Vehicle existing, Vehicle update, IEnumerable<PaymentRecord> payments) =>
        IsSellingPriceChange(existing, update) && payments.Any(payment => payment.VehicleId == existing.Id)
            ? new ValidationResult([new ValidationError(
                "vehicle_selling_price_locked_by_receivable",
                "Selling price cannot change after a Finance receivable exists. Non-price vehicle details can still be updated.")])
            : new ValidationResult([]);

    public static Vehicle EnforceVisibility(Vehicle vehicle) =>
        vehicle.BossConfirmed ? vehicle : vehicle with { IsPublic = false };

    private static ValidationResult AdminApprovalRequired() =>
        new([new ValidationError("vehicle_approval_admin_required", "Only Admin can approve or revoke vehicle approval.")]);
}

public static class VehicleWorkflowRules
{
    public static ValidationResult ValidateCreate(Vehicle vehicle) =>
        vehicle.Status == VehicleStatus.Available
            ? new ValidationResult([])
            : WorkflowOwnedStatus();

    public static ValidationResult ValidateUpdate(Vehicle existing, Vehicle update) =>
        existing.Status == update.Status
            ? new ValidationResult([])
            : WorkflowOwnedStatus();

    private static ValidationResult WorkflowOwnedStatus() =>
        new([new ValidationError("vehicle_status_workflow_owned", "Vehicle status is set by loan and payment workflows, not vehicle intake edits.")]);
}

public static class VehicleCatalogRules
{
    public static VehicleCatalogModel Create(VehicleCatalogModelRequest request) =>
        new()
        {
            Make = request.Make?.Trim() ?? "",
            Model = request.Model?.Trim() ?? "",
            IsActive = request.IsActive
        };

    public static VehicleCatalogModel Update(VehicleCatalogModel existing, VehicleCatalogModelRequest request) =>
        existing with
        {
            Make = request.Make?.Trim() ?? "",
            Model = request.Model?.Trim() ?? "",
            IsActive = request.IsActive
        };

    public static ValidationResult Validate(VehicleCatalogModel item)
    {
        var errors = new List<ValidationError>();
        if (string.IsNullOrWhiteSpace(item.Make)) errors.Add(new("catalog_make_required", "Make is required."));
        if (string.IsNullOrWhiteSpace(item.Model)) errors.Add(new("catalog_model_required", "Model is required."));
        if (item.Make.Length > 80) errors.Add(new("catalog_make_too_long", "Make must be 80 characters or fewer."));
        if (item.Model.Length > 80) errors.Add(new("catalog_model_too_long", "Model must be 80 characters or fewer."));
        return new ValidationResult(errors);
    }

    public static bool IsDuplicate(VehicleCatalogModel candidate, IEnumerable<VehicleCatalogModel> existing) =>
        existing.Any(item => item.Id != candidate.Id
            && string.Equals(item.Make, candidate.Make, StringComparison.OrdinalIgnoreCase)
            && string.Equals(item.Model, candidate.Model, StringComparison.OrdinalIgnoreCase));

    public static VehicleCatalogModel? FindActiveSelection(
        string? make,
        string? model,
        IEnumerable<VehicleCatalogModel> catalogModels) =>
        catalogModels.FirstOrDefault(item => item.IsActive
            && string.Equals(item.Make, make?.Trim(), StringComparison.OrdinalIgnoreCase)
            && string.Equals(item.Model, model?.Trim(), StringComparison.OrdinalIgnoreCase));

    public static ValidationResult ValidateSelection(VehicleCatalogModel? selection) =>
        selection is not null
            ? new ValidationResult([])
            : new ValidationResult([new ValidationError(
                "vehicle_catalog_selection_required",
                "Select an active Make and Model from the vehicle catalogue, or add the option through the governed catalogue flow first.")]);

    public static bool HasSelectionChanged(Vehicle existing, Vehicle update) =>
        !string.Equals(existing.Make, update.Make, StringComparison.Ordinal)
        || !string.Equals(existing.Model, update.Model, StringComparison.Ordinal);

    public static Vehicle ApplyCanonicalSelection(Vehicle vehicle, VehicleCatalogModel selection) =>
        vehicle with { Make = selection.Make, Model = selection.Model };

    public static PublicVehicleCatalogModelResponse ToPublicResponse(VehicleCatalogModel item) =>
        new(item.Make, item.Model);
}

public static class BackOfficeVehicleLookup
{
    public static BackOfficeVehicleLookupResponse ToResponse(Vehicle vehicle, bool canViewPrivateFields = true) =>
        new(
            vehicle.Id,
            vehicle.PlateNumber,
            vehicle.Make,
            vehicle.Model,
            vehicle.Year,
            vehicle.StockOwner,
            vehicle.Status,
            vehicle.CustomerId,
            vehicle.SellingPrice,
            canViewPrivateFields ? vehicle.AdditionalCharges : 0m,
            vehicle.SalesAgentUserId,
            vehicle.CustomerId.HasValue && vehicle.SaleKindCustomerId == vehicle.CustomerId ? vehicle.SaleKind : null);
}

public static class FinanceSettlementDraft
{
    public static SettlementDraftResponse ToResponse(Vehicle vehicle) =>
        new(vehicle.Id, vehicle.OwnerId, vehicle.PurchasePrice);
}

public static class SettlementRules
{
    public static ValidationResult ValidateCreate(Vehicle vehicle, decimal bankDebtAmount, decimal? expectedPurchasePrice)
    {
        var errors = new List<ValidationError>();
        if (!vehicle.OwnerId.HasValue)
        {
            errors.Add(new ValidationError("settlement_owner_required", "Select the previous owner before preparing a seller settlement."));
        }

        if (vehicle.PurchasePrice <= 0)
        {
            errors.Add(new ValidationError("settlement_purchase_price_required", "Set a positive purchase price before preparing a seller settlement."));
        }

        if (bankDebtAmount < 0)
        {
            errors.Add(new ValidationError("settlement_bank_debt_invalid", "Bank debt cannot be negative."));
        }

        if (expectedPurchasePrice.HasValue && expectedPurchasePrice.Value != vehicle.PurchasePrice)
        {
            errors.Add(new ValidationError("settlement_purchase_price_changed", "The purchase price changed. Review the settlement again before saving."));
        }

        return new ValidationResult(errors);
    }

    public static SettlementReminder Create(Vehicle vehicle, decimal bankDebtAmount, DateOnly deadline)
    {
        var difference = vehicle.PurchasePrice - bankDebtAmount;
        var direction = difference switch
        {
            > 0 => SettlementDirection.PaySeller,
            < 0 => SettlementDirection.CollectFromSeller,
            _ => SettlementDirection.InternalOffset
        };

        return new SettlementReminder
        {
            VehicleId = vehicle.Id,
            OwnerId = vehicle.OwnerId,
            Direction = direction,
            PurchasePriceSnapshot = vehicle.PurchasePrice,
            BankDebtAmount = bankDebtAmount,
            Amount = decimal.Abs(difference),
            Deadline = deadline,
            IsPaid = false
        };
    }

    public static bool IsLegacy(SettlementReminder reminder) => reminder.Direction == SettlementDirection.LegacyPaySeller;

    public static bool RequiresReminder(SettlementReminder reminder) =>
        !reminder.SupersededById.HasValue && reminder.Direction != SettlementDirection.InternalOffset;

    public static bool IsPayable(SettlementReminder reminder) =>
        !reminder.SupersededById.HasValue && reminder.Direction is SettlementDirection.LegacyPaySeller or SettlementDirection.PaySeller or SettlementDirection.PayBank;

    public static decimal SignedAmount(SettlementReminder reminder) => reminder.Direction switch
    {
        SettlementDirection.CollectFromSeller => -reminder.Amount,
        SettlementDirection.InternalOffset => 0m,
        _ => reminder.Amount
    };

    public static SettlementReminder Complete(SettlementReminder reminder) => reminder with { IsPaid = true };

    public static bool MatchesExpectedSnapshot(
        SettlementReminder existing,
        decimal expectedAmount,
        SettlementDirection expectedDirection,
        decimal? expectedBankDebtAmount,
        DateOnly expectedDeadline,
        bool expectedIsPaid) =>
        existing.Amount == expectedAmount &&
        existing.Direction == expectedDirection &&
        existing.BankDebtAmount == expectedBankDebtAmount &&
        existing.Deadline == expectedDeadline &&
        existing.IsPaid == expectedIsPaid;

    public static bool CanUpdateClosedWithoutRecalculation(SettlementReminder existing, decimal? bankDebtAmount, DateOnly? deadline)
    {
        if (!existing.IsPaid || (deadline.HasValue && deadline.Value != existing.Deadline)) return false;
        if (IsLegacy(existing)) return !bankDebtAmount.HasValue;
        return !bankDebtAmount.HasValue || (existing.BankDebtAmount.HasValue && bankDebtAmount.Value == existing.BankDebtAmount.Value);
    }

    public static string UpdateAuditAction(SettlementReminder existing, SettlementReminder updated) =>
        existing.IsPaid && !updated.IsPaid
            ? "settlementReminder.reopened"
            : existing.Direction == SettlementDirection.InternalOffset && !existing.IsPaid && updated.Direction == SettlementDirection.InternalOffset && updated.IsPaid
                ? "settlementReminder.internalOffsetCompleted"
                : "settlementReminder.updated";
}

public static class VehicleIntakeSettlementRules
{
    public static ValidationResult Validate(Vehicle vehicle, SettlementReminder settlement)
    {
        var errors = new List<ValidationError>();
        if (settlement.VehicleId != vehicle.Id)
        {
            errors.Add(new ValidationError("settlement_vehicle_mismatch", "Settlement must reference the vehicle being created."));
        }

        if (settlement.OwnerId != vehicle.OwnerId)
        {
            errors.Add(new ValidationError("settlement_owner_mismatch", "Settlement must reference the previous owner selected during vehicle intake."));
        }

        if (settlement.IsPaid)
        {
            errors.Add(new ValidationError("settlement_paid_during_intake", "Vehicle intake can prepare a settlement reminder but cannot mark it paid."));
        }

        return new ValidationResult(errors);
    }
}

public static class VehicleIntakeOwnerRules
{
    public static ValidationResult Validate(Vehicle vehicle, Owner? newOwner, IEnumerable<Owner> existingOwners, bool requireIc = true)
    {
        if (newOwner is null) return new ValidationResult([]);

        var errors = new List<ValidationError>();
        if (vehicle.OwnerId != newOwner.Id)
        {
            errors.Add(new ValidationError("intake_owner_mismatch", "The new owner must match the previous owner selected for this vehicle."));
        }

        if (requireIc && string.IsNullOrWhiteSpace(newOwner.IcNumber))
        {
            errors.Add(new ValidationError("owner_ic_required", "Confirm the seller IC number before creating a new owner from the identity card."));
        }
        else if (!string.IsNullOrWhiteSpace(newOwner.IcNumber) && ContactRules.NormalizeIcNumber(newOwner.IcNumber).Length != 12)
        {
            errors.Add(new ValidationError("owner_ic_invalid", "Seller IC number must contain 12 digits."));
        }

        errors.AddRange(ContactRules.ValidateOwner(newOwner).Errors);
        errors.AddRange(ContactRules.ValidateUniqueOwnerPhone(newOwner, existingOwners).Errors);
        errors.AddRange(ContactRules.ValidateUniqueOwnerIcNumber(newOwner, existingOwners).Errors);
        return new ValidationResult(errors);
    }
}

public static class PublicVehiclePhotos
{
    public static IReadOnlyList<PublicPhotoSummary> SelectGallery(Guid vehicleId, IEnumerable<VehiclePhoto> photos) =>
        photos
            .Where(item => item.VehicleId == vehicleId)
            .OrderBy(item => item.SortOrder ?? int.MaxValue)
            .ThenByDescending(item => item.UploadedAt)
            .Select(item => new PublicPhotoSummary(item.Id, item.FileName, item.MimeType, item.UploadedAt, item.IsRepresentativeImage, item.SourceName, item.SourceUrl, item.CreatorAttribution, item.LicenseName, item.LicenseUrl))
            .ToList();

    public static PublicPhotoPayload? SelectPrimary(Guid vehicleId, IEnumerable<VehiclePhoto> photos)
    {
        var photo = photos
            .Where(item => item.VehicleId == vehicleId)
            .OrderBy(item => item.SortOrder ?? int.MaxValue)
            .ThenByDescending(item => item.UploadedAt)
            .FirstOrDefault();
        if (photo is null) return null;

        return new PublicPhotoPayload(
            photo.Id,
            photo.MimeType,
            photo.Thumbnail is { Length: > 0 } ? photo.Thumbnail : photo.Content);
    }
}

public static class VehicleRules
{
    private static readonly Regex MalaysiaRegistrationPattern = new(
        "^(?:[A-Z]+(?:_[A-Z]+)*[1-9][0-9]{0,3}[A-Z]?|[0-9]{1,3}-[0-9]{1,3}-[A-Z]{2,4})$",
        RegexOptions.CultureInvariant);

    public static Vehicle NormalizeDateTimes(Vehicle vehicle)
    {
        var normalized = vehicle with
        {
            PlateNumber = NormalizeMalaysiaPlate(vehicle.PlateNumber),
            PublicDescriptionMarkdown = string.IsNullOrWhiteSpace(vehicle.PublicDescriptionMarkdown)
                ? null
                : vehicle.PublicDescriptionMarkdown.Trim()
        };

        if (normalized.IntakeAt is { } intakeAt)
        {
            var normalizedIntakeAt = NormalizeDateTime(intakeAt);
            normalized = normalized with
            {
                IntakeAt = normalizedIntakeAt,
                IntakeDate = BusinessClock.SingaporeDate(new DateTimeOffset(normalizedIntakeAt))
            };
        }

        return normalized.OutstationPickupScheduledAt is { } pickupAt
            ? normalized with { OutstationPickupScheduledAt = NormalizeDateTime(pickupAt) }
            : normalized;
    }

    public static Vehicle NormalizeModifiedPurchasePrice(Vehicle vehicle) =>
        vehicle with { ModifiedPurchasePrice = vehicle.ModifiedPurchasePrice ?? vehicle.PurchasePrice };

    public static bool AllowsDealerFees(VehiclePurchaseSource source) =>
        source is VehiclePurchaseSource.Carsome or VehiclePurchaseSource.Carro;

    public static bool HasDealerCharges(Vehicle vehicle) =>
        vehicle.DealerProcessingFee.HasValue || vehicle.DealerTrailerFee.HasValue || vehicle.DealerParkingFee.HasValue
        || vehicle.DealerLateCharge.HasValue || vehicle.DealerDiscount.HasValue;

    public static ValidationResult ValidateDealerCharges(Vehicle vehicle, Vehicle? existing = null)
    {
        var errors = new List<ValidationError>();
        var charges = new[]
        {
            ("dealer_processing_fee", vehicle.DealerProcessingFee),
            ("dealer_trailer_fee", vehicle.DealerTrailerFee),
            ("dealer_parking_fee", vehicle.DealerParkingFee),
            ("dealer_late_charge", vehicle.DealerLateCharge),
            ("dealer_discount", vehicle.DealerDiscount)
        };
        foreach (var (name, value) in charges)
        {
            if (value.HasValue && value.Value < 0)
                errors.Add(new ValidationError($"{name}_invalid", "Dealer charges cannot be negative."));
        }

        var unchangedLegacyFees = vehicle.PurchaseSource == VehiclePurchaseSource.KSA
            && existing?.PurchaseSource == VehiclePurchaseSource.KSA
            && (vehicle.DealerProcessingFee, vehicle.DealerTrailerFee, vehicle.DealerParkingFee, vehicle.DealerLateCharge, vehicle.DealerDiscount)
                == (existing.DealerProcessingFee, existing.DealerTrailerFee, existing.DealerParkingFee, existing.DealerLateCharge, existing.DealerDiscount);
        if (!AllowsDealerFees(vehicle.PurchaseSource) && HasDealerCharges(vehicle) && !unchangedLegacyFees)
            errors.Add(new ValidationError("dealer_charges_source_invalid", "Dealer charges are only available for Carsome or Carro vehicles."));
        return new ValidationResult(errors);
    }

    public static Vehicle PreserveDealerChargesForNonManagement(Vehicle incoming, Vehicle existing) => incoming with
    {
        DealerProcessingFee = existing.DealerProcessingFee,
        DealerTrailerFee = existing.DealerTrailerFee,
        DealerParkingFee = existing.DealerParkingFee,
        DealerLateCharge = existing.DealerLateCharge,
        DealerDiscount = existing.DealerDiscount
    };

    public static ValidationResult ValidateIntake(Vehicle vehicle, Vehicle? existing = null)
    {
        var errors = new List<ValidationError>();
        if (string.IsNullOrWhiteSpace(vehicle.PlateNumber))
        {
            errors.Add(new ValidationError("plate_required", "Car plate is required."));
        }
        else if (!IsMalaysiaPlateFormat(vehicle.PlateNumber))
        {
            errors.Add(new ValidationError("invalid_plate_format", "Enter a valid Malaysia registration number, for example BKC3003 or MALAYSIA1."));
        }

        if (string.IsNullOrWhiteSpace(vehicle.Make))
        {
            errors.Add(new ValidationError("make_required", "Vehicle make is required."));
        }

        if (string.IsNullOrWhiteSpace(vehicle.Model))
        {
            errors.Add(new ValidationError("model_required", "Vehicle model is required."));
        }

        if (vehicle.Year is < 1900 or > 2100)
        {
            errors.Add(new ValidationError("invalid_year", "Vehicle year must be between 1900 and 2100."));
        }

        if (!Enum.IsDefined(vehicle.PurchaseSource))
        {
            errors.Add(new ValidationError("invalid_purchase_source", "Select a supported vehicle purchase source."));
        }

        if (vehicle.PurchasePrice < 0)
        {
            errors.Add(new ValidationError("invalid_purchase_price", "Purchase price cannot be negative."));
        }

        if (vehicle.ModifiedPurchasePrice < 0)
        {
            errors.Add(new ValidationError("invalid_modified_purchase_price", "Modified purchase price cannot be negative."));
        }

        if (vehicle.SellingPrice <= 0)
        {
            errors.Add(new ValidationError("invalid_selling_price", "Selling price must be greater than zero."));
        }

        if (vehicle.AdditionalCharges < 0)
        {
            errors.Add(new ValidationError("invalid_additional_charges", "Additional charges cannot be negative."));
        }

        if (vehicle.RefurbishmentTotal < 0)
        {
            errors.Add(new ValidationError("invalid_refurbishment_total", "Refurbishment total cannot be negative."));
        }

        if (vehicle.CommissionTotal < 0)
        {
            errors.Add(new ValidationError("invalid_commission_total", "Commission total cannot be negative."));
        }

        if (vehicle.ContraRangePrice < 0)
        {
            errors.Add(new ValidationError("invalid_contra_range_price", "Contra range price cannot be negative."));
        }

        if (vehicle.OutstationPickupAllowance < 0)
        {
            errors.Add(new ValidationError("invalid_outstation_pickup_allowance", "Outstation pickup allowance cannot be negative."));
        }

        if (vehicle.PublicDescriptionMarkdown?.Length > 6000)
        {
            errors.Add(new ValidationError("public_description_too_long", "Public vehicle description must be 6,000 characters or fewer."));
        }

        errors.AddRange(ValidateDealerCharges(vehicle, existing).Errors);

        return new ValidationResult(errors);
    }

    public static ValidationResult ValidateCreate(Vehicle vehicle)
    {
        var errors = ValidateIntake(vehicle).Errors.ToList();
        if (string.IsNullOrWhiteSpace(vehicle.ChassisNumber))
        {
            errors.Add(new ValidationError("chassis_number_required", "Chassis number is required."));
        }

        if (string.IsNullOrWhiteSpace(vehicle.EngineNumber))
        {
            errors.Add(new ValidationError("engine_number_required", "Engine number is required."));
        }

        return new ValidationResult(errors);
    }

    public static ValidationResult ValidateUniquePlate(Vehicle incoming, IEnumerable<Vehicle> existing)
    {
        var normalizedPlate = NormalizeMalaysiaPlate(incoming.PlateNumber);
        var isDuplicate = existing.Any(vehicle =>
            vehicle.Id != incoming.Id &&
            NormalizeMalaysiaPlate(vehicle.PlateNumber).Equals(normalizedPlate, StringComparison.Ordinal));

        return isDuplicate
            ? new ValidationResult([new ValidationError("duplicate_plate", "Car plate already exists in inventory.")])
            : new ValidationResult([]);
    }

    public static string NormalizeMalaysiaPlate(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? string.Empty
            : Regex.Replace(value.Trim().ToUpperInvariant().Replace('–', '-').Replace('—', '-'), "\\s+", string.Empty);

    public static bool IsMalaysiaPlateFormat(string? value)
    {
        var normalized = NormalizeMalaysiaPlate(value);
        return normalized.Length <= 16 && MalaysiaRegistrationPattern.IsMatch(normalized);
    }

    public static ValidationResult ValidateContactLinks(Vehicle vehicle, IEnumerable<Customer> customers, IEnumerable<Owner> owners, IEnumerable<LoanApplication>? loans = null, bool requireOwner = false)
    {
        var errors = new List<ValidationError>();
        var activeLoans = (loans ?? []).Where(loan => loan.VehicleId == vehicle.Id && WorkflowStatusRules.IsActiveLoan(loan)).ToList();
        if (vehicle.CustomerId is { } customerId && !customers.Any(customer => customer.Id == customerId))
        {
            errors.Add(new ValidationError("customer_not_found", "Vehicle customer must be an existing customer record."));
        }
        else if (activeLoans.Count > 0 && vehicle.CustomerId is null)
        {
            errors.Add(new ValidationError("vehicle_customer_active_loan_required", "Vehicle customer cannot be cleared while an active loan exists."));
        }
        else if (vehicle.CustomerId is { } linkedCustomerId && activeLoans.Any(loan => loan.CustomerId != linkedCustomerId))
        {
            errors.Add(new ValidationError("vehicle_customer_loan_mismatch", "Vehicle customer must match every active loan customer for this vehicle."));
        }

        if (vehicle.OwnerId is { } ownerId && !owners.Any(owner => owner.Id == ownerId))
        {
            errors.Add(new ValidationError("owner_not_found", "Vehicle owner must be an existing owner record."));
        }
        else if (requireOwner && vehicle.OwnerId is null)
        {
            errors.Add(new ValidationError("vehicle_owner_required", "Vehicle owner is required before completing new intake."));
        }

        return new ValidationResult(errors);
    }

    private static DateTime NormalizeDateTime(DateTime value) =>
        value.Kind switch
        {
            DateTimeKind.Utc => value,
            DateTimeKind.Local => value.ToUniversalTime(),
            _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
        };
}

public static class HealthStatus
{
    public static HealthPayload Create(DateTimeOffset checkedAt) =>
        new("YS Heng API", "ok", checkedAt);

    public static ReadinessPayload CreateReadiness(bool databaseConnected, DateTimeOffset checkedAt) =>
        new("YS Heng API", databaseConnected ? "ready" : "degraded", databaseConnected, checkedAt);
}

public sealed record ReadinessPayload(string Service, string Status, bool DatabaseConnected, DateTimeOffset CheckedAt);

public static class SecurityHeaders
{
    public const string ContentTypeOptions = "nosniff";
    public const string FrameOptions = "DENY";
    public const string ReferrerPolicy = "no-referrer";
    public const string PermissionsPolicy = "camera=(), microphone=(), geolocation=()";

    public static void Apply(IHeaderDictionary headers)
    {
        headers["X-Content-Type-Options"] = ContentTypeOptions;
        headers["X-Frame-Options"] = FrameOptions;
        headers["Referrer-Policy"] = ReferrerPolicy;
        headers["Permissions-Policy"] = PermissionsPolicy;
    }
}

public static class RuntimeMode
{
    public static bool ShouldSeed(bool workerEnabled, bool seedEnabled) => seedEnabled && !workerEnabled;
}

public static class LeadCapture
{
    public static readonly Guid GeneralContactVehicleId = Guid.Empty;
    public const string InStoreQrSource = "in-store-qr";

    public static Lead Create(LeadRequest request)
    {
        if (request.VehicleId == Guid.Empty) throw new ArgumentException("Vehicle is required.", nameof(request));
        if (string.IsNullOrWhiteSpace(request.CustomerName)) throw new ArgumentException("Customer name is required.", nameof(request));
        if (string.IsNullOrWhiteSpace(request.Phone)) throw new ArgumentException("Phone is required.", nameof(request));

        return new Lead
        {
            VehicleId = request.VehicleId,
            CustomerName = request.CustomerName.Trim(),
            Phone = request.Phone.Trim(),
            Message = request.Message?.Trim(),
            SourcePage = TrimToNull(request.SourcePage, 500),
            SourceReferrer = TrimToNull(request.SourceReferrer, 500),
            SourceCampaign = TrimToNull(request.SourceCampaign, 500),
            Status = LeadStatus.New
        };
    }

    public static Lead CreateContactEnquiry(ContactEnquiryRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.CustomerName)) throw new ArgumentException("Customer name is required.", nameof(request));
        if (string.IsNullOrWhiteSpace(request.Phone)) throw new ArgumentException("Phone is required.", nameof(request));
        if (string.IsNullOrWhiteSpace(request.Message)) throw new ArgumentException("Message is required.", nameof(request));

        return new Lead
        {
            VehicleId = GeneralContactVehicleId,
            CustomerName = request.CustomerName.Trim(),
            Phone = request.Phone.Trim(),
            Message = TrimToNull(request.Message, 2000),
            SourcePage = TrimToNull(request.SourcePage, 500),
            SourceReferrer = TrimToNull(request.SourceReferrer, 500),
            SourceCampaign = TrimToNull(request.SourceCampaign, 500),
            Status = LeadStatus.New
        };
    }

    public static Lead CreateShowroomEnquiry(ShowroomEnquiryRequest request) => new()
    {
        VehicleId = GeneralContactVehicleId,
        CustomerName = request.CustomerName.Trim(),
        Phone = request.Phone.Trim(),
        Message = $"In-store QR enquiry\nVehicle type: {request.VehicleType.Trim()}\nPreferred brand: {DisplayValue(request.PreferredBrand)}\nPreferred model: {DisplayValue(request.PreferredModel)}\nBudget: {request.BudgetRange.Trim()}\nEmail: {DisplayValue(request.Email)}",
        SourcePage = "/showroom-enquiry",
        SourceCampaign = InStoreQrSource,
        Status = LeadStatus.New
    };

    private static string? TrimToNull(string? value, int maxLength)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrWhiteSpace(trimmed)) return null;
        return trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength];
    }

    private static string DisplayValue(string? value) => string.IsNullOrWhiteSpace(value) ? "Not specified" : value.Trim();
}

public static class LeadRules
{
    public static ValidationResult ValidateBackOfficeLead(Lead lead, IEnumerable<Vehicle> vehicles, IEnumerable<Customer> customers)
    {
        var errors = new List<ValidationError>();
        if (string.IsNullOrWhiteSpace(lead.CustomerName))
        {
            errors.Add(new ValidationError("customer_name_required", "Customer name is required."));
        }

        if (string.IsNullOrWhiteSpace(lead.Phone))
        {
            errors.Add(new ValidationError("phone_required", "Phone is required."));
        }

        if (lead.VehicleId != LeadCapture.GeneralContactVehicleId && !vehicles.Any(vehicle => vehicle.Id == lead.VehicleId))
        {
            errors.Add(new ValidationError("vehicle_not_found", "Lead must be linked to an existing vehicle."));
        }

        if (lead.CustomerId is { } customerId && !customers.Any(customer => customer.Id == customerId))
        {
            errors.Add(new ValidationError("customer_not_found", "Lead customer link must reference an existing customer."));
        }

        if (lead.Status == LeadStatus.Closed && lead.ClosureOutcome == LeadClosureOutcome.Sold)
        {
            var vehicle = vehicles.FirstOrDefault(item => item.Id == lead.VehicleId);
            if (lead.CustomerId is null || vehicle?.CustomerId is null || lead.CustomerId != vehicle.CustomerId)
            {
                errors.Add(new ValidationError("lead_buyer_mismatch", "A Sold lead must match the vehicle's confirmed buyer. Confirm the buyer in Vehicle Details first."));
            }
        }

        if (lead.Status == LeadStatus.Closed && lead.ClosureOutcome is null)
        {
            errors.Add(new ValidationError("lead_closure_outcome_required", "Choose Sold, Lost, or Invalid before closing a lead."));
        }

        if (lead.Status != LeadStatus.Closed && lead.ClosureOutcome is not null)
        {
            errors.Add(new ValidationError("lead_closure_outcome_invalid", "A closure outcome is allowed only when the lead is closed."));
        }

        return new ValidationResult(errors);
    }

    public static ValidationResult ValidateStatusOwner(Lead existing, Lead incoming, string currentUserId, bool canManageAll = false)
    {
        if (string.IsNullOrWhiteSpace(currentUserId))
        {
            return new ValidationResult([new ValidationError("lead_user_required", "A signed-in staff user is required to update a lead.")]);
        }

        if (!string.IsNullOrWhiteSpace(existing.TakenByUserId) &&
            !string.Equals(existing.TakenByUserId, currentUserId, StringComparison.Ordinal) &&
            !canManageAll)
        {
            return new ValidationResult([new ValidationError("lead_assignee_required", "Only the assigned sales agent or Admin can update this lead.")]);
        }

        return new ValidationResult([]);
    }

    public static Lead ApplyBackOfficeUpdate(Lead existing, Lead incoming, string currentUserId, string currentUserName, DateTime now)
    {
        var takenByUserId = existing.TakenByUserId;
        var takenByName = existing.TakenByName;
        var takenAt = existing.TakenAt;
        if (incoming.Status == LeadStatus.New)
        {
            takenByUserId = null;
            takenByName = null;
            takenAt = null;
        }
        else if (string.IsNullOrWhiteSpace(takenByUserId))
        {
            takenByUserId = currentUserId;
            takenByName = string.IsNullOrWhiteSpace(currentUserName) ? currentUserId : currentUserName.Trim();
            takenAt = now;
        }

        return incoming with
        {
            VehicleId = existing.VehicleId,
            CreatedAt = existing.CreatedAt,
            SourcePage = existing.SourcePage,
            SourceReferrer = existing.SourceReferrer,
            SourceCampaign = existing.SourceCampaign,
            VehicleBudget = existing.VehicleBudget,
            BudgetSearchDate = existing.BudgetSearchDate,
            ClosureOutcome = incoming.Status == LeadStatus.Closed ? incoming.ClosureOutcome : null,
            TakenByUserId = takenByUserId,
            TakenByName = takenByName,
            TakenAt = takenAt
        };
    }
}

public static class ContactRules
{
    public static ValidationResult ValidateCustomer(Customer customer)
    {
        var errors = new List<ValidationError>();
        if (string.IsNullOrWhiteSpace(customer.Name))
        {
            errors.Add(new ValidationError("customer_name_required", "Customer name is required."));
        }

        if (string.IsNullOrWhiteSpace(customer.Phone))
        {
            errors.Add(new ValidationError("customer_phone_required", "Customer phone is required."));
        }

        return new ValidationResult(errors);
    }

    public static ValidationResult ValidateUniqueCustomerPhone(Customer incoming, IEnumerable<Customer> existing)
    {
        return existing.Any(customer => customer.Id != incoming.Id && SamePhone(customer.Phone, incoming.Phone))
            ? new ValidationResult([new ValidationError("duplicate_customer_phone", "Customer phone already exists.")])
            : new ValidationResult([]);
    }

    public static ValidationResult ValidateUniqueCustomerIcNumber(Customer incoming, IEnumerable<Customer> existing)
    {
        var normalizedIncoming = NormalizeIcNumber(incoming.IcNumber);
        return normalizedIncoming.Length > 0 && existing.Any(customer =>
                customer.Id != incoming.Id &&
                string.Equals(NormalizeIcNumber(customer.IcNumber), normalizedIncoming, StringComparison.Ordinal))
            ? new ValidationResult([new ValidationError("duplicate_customer_ic", "A customer with this IC number already exists.")])
            : new ValidationResult([]);
    }

    public static ValidationResult ValidateOwner(Owner owner)
    {
        var errors = new List<ValidationError>();
        if (string.IsNullOrWhiteSpace(owner.Name))
        {
            errors.Add(new ValidationError("owner_name_required", "Owner name is required."));
        }

        if (string.IsNullOrWhiteSpace(owner.Phone))
        {
            errors.Add(new ValidationError("owner_phone_required", "Owner phone is required."));
        }

        return new ValidationResult(errors);
    }

    public static ValidationResult ValidateUniqueOwnerPhone(Owner incoming, IEnumerable<Owner> existing)
    {
        return existing.Any(owner => owner.Id != incoming.Id && SamePhone(owner.Phone, incoming.Phone))
            ? new ValidationResult([new ValidationError("duplicate_owner_phone", "Owner phone already exists.")])
            : new ValidationResult([]);
    }

    public static ValidationResult ValidateUniqueOwnerIcNumber(Owner incoming, IEnumerable<Owner> existing)
    {
        var normalizedIncoming = NormalizeIcNumber(incoming.IcNumber);
        return normalizedIncoming.Length > 0 && existing.Any(owner =>
                owner.Id != incoming.Id &&
                string.Equals(NormalizeIcNumber(owner.IcNumber), normalizedIncoming, StringComparison.Ordinal))
            ? new ValidationResult([new ValidationError("duplicate_owner_ic", "An owner with this IC number already exists.")])
            : new ValidationResult([]);
    }

    public static Owner? FindOwnerByIcNumber(string? icNumber, IEnumerable<Owner> owners)
    {
        var normalized = NormalizeIcNumber(icNumber);
        return normalized.Length != 12
            ? null
            : owners.FirstOrDefault(owner => string.Equals(NormalizeIcNumber(owner.IcNumber), normalized, StringComparison.Ordinal));
    }

    public static string NormalizeIcNumber(string? icNumber) =>
        string.IsNullOrWhiteSpace(icNumber) ? "" : new(icNumber.Where(char.IsDigit).ToArray());

    private static bool SamePhone(string left, string right)
    {
        var normalizedLeft = NormalizePhone(left);
        var normalizedRight = NormalizePhone(right);
        return normalizedLeft.Length > 0 &&
            string.Equals(normalizedLeft, normalizedRight, StringComparison.OrdinalIgnoreCase);
    }

    public static string NormalizePhone(string? phone) =>
        string.IsNullOrWhiteSpace(phone) ? "" : new string(phone.Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
}

public static class StaffUserRules
{
    public static ValidationResult ValidateCreate(CreateStaffUserRequest request, IEnumerable<string> allowedRoles)
    {
        var errors = new List<ValidationError>();
        if (string.IsNullOrWhiteSpace(request.Email))
        {
            errors.Add(new ValidationError("staff_email_required", "Staff email is required."));
        }

        if (string.IsNullOrWhiteSpace(request.DisplayName))
        {
            errors.Add(new ValidationError("staff_display_name_required", "Staff display name is required."));
        }

        if (string.IsNullOrWhiteSpace(request.Password))
        {
            errors.Add(new ValidationError("staff_password_required", "Initial password is required."));
        }

        if (!allowedRoles.Contains(request.Role))
        {
            errors.Add(new ValidationError("staff_role_invalid", "Staff role must be one of the configured department roles."));
        }

        return new ValidationResult(errors);
    }

    public static ValidationResult ValidateRoleUpdate(UpdateStaffUserRolesRequest request, IEnumerable<string> allowedRoles)
    {
        var errors = new List<ValidationError>();
        var roles = request.Roles ?? [];
        if (roles.Length == 0)
        {
            errors.Add(new ValidationError("staff_roles_required", "At least one staff role is required."));
        }

        if (roles.Any(role => !allowedRoles.Contains(role)))
        {
            errors.Add(new ValidationError("staff_role_invalid", "Staff roles must be configured department roles."));
        }

        return new ValidationResult(errors);
    }

    public static ValidationResult ValidateUpdate(UpdateStaffUserRequest request)
    {
        var errors = new List<ValidationError>();
        if (string.IsNullOrWhiteSpace(request.DisplayName))
        {
            errors.Add(new ValidationError("staff_display_name_required", "Staff display name is required."));
        }

        return new ValidationResult(errors);
    }

    public static ValidationResult ValidatePasswordReset(ResetStaffPasswordRequest request)
    {
        var errors = new List<ValidationError>();
        if (string.IsNullOrWhiteSpace(request.Password))
        {
            errors.Add(new ValidationError("staff_password_required", "New password is required."));
        }
        else if (request.Password.Trim().Length < 8)
        {
            errors.Add(new ValidationError("staff_password_too_short", "New password must be at least 8 characters."));
        }

        return new ValidationResult(errors);
    }
}

public static class HrRules
{
    public static decimal CalculateLeaveDays(
        DateOnly startDate,
        DateOnly endDate,
        string startSession,
        string endSession,
        IEnumerable<DateOnly> scheduledDates,
        IEnumerable<DateOnly> holidayDates)
    {
        if (endDate < startDate) return 0;
        var scheduled = scheduledDates.ToHashSet();
        var holidays = holidayDates.ToHashSet();
        var days = 0m;
        for (var date = startDate; ; date = date.AddDays(1))
        {
            if (!holidays.Contains(date) && (scheduled.Count == 0 ? IsWeekday(date) : scheduled.Contains(date)))
            {
                var isStart = date == startDate;
                var isEnd = date == endDate;
                if (isStart && isEnd) days += SessionValue(startSession, endSession);
                else if (isStart) days += string.Equals(startSession, "AM", StringComparison.OrdinalIgnoreCase) ? 1m : 0.5m;
                else if (isEnd) days += string.Equals(endSession, "PM", StringComparison.OrdinalIgnoreCase) ? 1m : 0.5m;
                else days += 1m;
            }
            if (date == endDate) break;
        }
        return days;
    }

    public static ValidationResult ValidateLeaveCalculationInput(DateOnly startDate, DateOnly endDate, string? startSession, string? endSession)
    {
        var errors = new List<ValidationError>();
        if (startDate.Year is < 2000 or > 2100 || endDate.Year is < 2000 or > 2100)
            errors.Add(new("leave_year_invalid", "Leave dates must be between 2000 and 2100."));
        if (endDate < startDate)
            errors.Add(new("leave_date_range_invalid", "Leave end date cannot be before the start date."));
        else if (endDate.DayNumber - startDate.DayNumber > 366)
            errors.Add(new("leave_date_range_too_long", "Leave calculations are limited to 367 calendar days."));
        if (!string.Equals(startSession, "AM", StringComparison.OrdinalIgnoreCase) && !string.Equals(startSession, "PM", StringComparison.OrdinalIgnoreCase))
            errors.Add(new("leave_start_session_invalid", "Leave start session must be AM or PM."));
        if (!string.Equals(endSession, "AM", StringComparison.OrdinalIgnoreCase) && !string.Equals(endSession, "PM", StringComparison.OrdinalIgnoreCase))
            errors.Add(new("leave_end_session_invalid", "Leave end session must be AM or PM."));
        return new ValidationResult(errors);
    }

    public static ValidationResult ValidatePublicHoliday(HrPublicHoliday holiday)
    {
        var errors = new List<ValidationError>();
        if (!string.Equals(holiday.StateCode, "JHR", StringComparison.OrdinalIgnoreCase)) errors.Add(new("holiday_state_invalid", "Only Johor (JHR) holidays are supported."));
        if (holiday.Year < 2000 || holiday.Year > 2100 || holiday.Date.Year != holiday.Year) errors.Add(new("holiday_year_invalid", "Holiday year must match the date and be between 2000 and 2100."));
        if (string.IsNullOrWhiteSpace(holiday.Name)) errors.Add(new("holiday_name_required", "Holiday name is required."));
        if (holiday.Name.Length > 200) errors.Add(new("holiday_name_too_long", "Holiday name must be 200 characters or fewer."));
        if (string.IsNullOrWhiteSpace(holiday.SourceTitle)) errors.Add(new("holiday_source_title_required", "Provide the official notice title for this holiday."));
        if (!Uri.TryCreate(holiday.SourceUrl, UriKind.Absolute, out var source) || source.Scheme is not ("https" or "http")) errors.Add(new("holiday_source_required", "Provide the official notice URL for this holiday."));
        return new ValidationResult(errors);
    }

    private static decimal SessionValue(string startSession, string endSession) =>
        string.Equals(startSession, "AM", StringComparison.OrdinalIgnoreCase) && string.Equals(endSession, "PM", StringComparison.OrdinalIgnoreCase) ? 1m :
        string.Equals(startSession, endSession, StringComparison.OrdinalIgnoreCase) ? 0.5m : 0m;

    private static bool IsWeekday(DateOnly date) => date.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday);

    public static ValidationResult ValidateAttendanceReminderPolicy(HrAttendanceReminderPolicyRequest request)
    {
        var errors = new List<ValidationError>();
        if (request.LeadHours < 0 || request.LeadHours > 720) errors.Add(new ValidationError("attendance_reminder_lead_hours_invalid", "Reminder lead hours must be between 0 and 720."));
        return new ValidationResult(errors);
    }
    public static ValidationResult ValidateBusinessTrip(HrBusinessTrip trip)
    {
        var errors = new List<ValidationError>();
        if (string.IsNullOrWhiteSpace(trip.StaffUserId)) errors.Add(new ValidationError("staff_user_required", "Staff user is required."));
        if (trip.EndDate < trip.StartDate) errors.Add(new ValidationError("business_trip_date_range_invalid", "Business trip end date cannot be before start date."));
        if (string.IsNullOrWhiteSpace(trip.Location)) errors.Add(new ValidationError("business_trip_location_required", "Business trip location is required."));
        if (string.IsNullOrWhiteSpace(trip.Purpose)) errors.Add(new ValidationError("business_trip_purpose_required", "Business trip purpose is required."));
        return new ValidationResult(errors);
    }

    public static ValidationResult ValidateBusinessTripCancellation(HrBusinessTrip trip, DateOnly today)
    {
        var errors = new List<ValidationError>();
        if (trip.Status is not (HrBusinessTripStatus.Pending or HrBusinessTripStatus.Approved))
        {
            errors.Add(new ValidationError("business_trip_cancellation_status_invalid", "Only pending or approved business trips can be cancelled."));
        }

        if (trip.EndDate < today)
        {
            errors.Add(new ValidationError("business_trip_cancellation_past", "Business trips cannot be cancelled after their end date."));
        }

        return new ValidationResult(errors);
    }

    public static bool BusinessTripCoversDate(HrBusinessTrip trip, DateOnly date) => trip.Status == HrBusinessTripStatus.Approved && trip.StartDate <= date && trip.EndDate >= date;

    public static bool DatesOverlap(DateOnly firstStart, DateOnly firstEnd, DateOnly secondStart, DateOnly secondEnd) => firstStart <= secondEnd && secondStart <= firstEnd;

    public static string CreateAttendanceQrToken() => Base64Url(RandomNumberGenerator.GetBytes(32));

    public static string HashAttendanceQrToken(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static ValidationResult ValidateAttendanceQrRedemption(HrAttendanceQrRedemptionRequest request)
    {
        var errors = new List<ValidationError>();
        if (string.IsNullOrWhiteSpace(request.Token))
        {
            errors.Add(new ValidationError("attendance_qr_token_required", "Attendance QR token is required."));
        }

        if (!Enum.IsDefined(request.Action))
        {
            errors.Add(new ValidationError("attendance_qr_action_invalid", "Attendance QR action is invalid."));
        }

        return new ValidationResult(errors);
    }

    public static ValidationResult ValidateCheckIn(HrAttendanceRecord? openSession)
    {
        var errors = new List<ValidationError>();
        if (openSession is not null)
        {
            errors.Add(new ValidationError("attendance_open_session_exists", "Check out before starting another attendance session."));
        }

        return new ValidationResult(errors);
    }

    public static ValidationResult ValidateCheckOut(HrAttendanceRecord? openSession)
    {
        var errors = new List<ValidationError>();
        if (openSession?.CheckInAt is null)
        {
            errors.Add(new ValidationError("attendance_open_session_required", "Check in before checking out."));
        }

        return new ValidationResult(errors);
    }

    public static ValidationResult ValidateAttendance(HrAttendanceRecord attendance)
    {
        var errors = new List<ValidationError>();
        if (string.IsNullOrWhiteSpace(attendance.StaffUserId))
        {
            errors.Add(new ValidationError("staff_user_required", "Staff user is required."));
        }

        if (attendance.CheckOutAt is not null && attendance.CheckInAt is not null && attendance.CheckOutAt < attendance.CheckInAt)
        {
            errors.Add(new ValidationError("attendance_checkout_before_checkin", "Check-out cannot be before check-in."));
        }

        return new ValidationResult(errors);
    }

    public static ValidationResult ValidateLeaveRequest(HrLeaveRequest request)
    {
        var errors = new List<ValidationError>();
        if (string.IsNullOrWhiteSpace(request.StaffUserId))
        {
            errors.Add(new ValidationError("staff_user_required", "Staff user is required."));
        }

        if (request.EndDate < request.StartDate)
        {
            errors.Add(new ValidationError("leave_date_range_invalid", "Leave end date cannot be before start date."));
        }

        if (request.Days <= 0)
        {
            errors.Add(new ValidationError("leave_days_invalid", "Leave days must be greater than zero."));
        }

        if (request.StartSession is not ("AM" or "PM") || request.EndSession is not ("AM" or "PM"))
        {
            errors.Add(new ValidationError("leave_session_invalid", "Leave sessions must be AM or PM."));
        }

        return new ValidationResult(errors);
    }

    public static ValidationResult ValidateLeaveDecision(HrLeaveRequest request, HrLeaveStatus? proposedStatus = null)
    {
        var errors = new List<ValidationError>();
        if (request.Status != HrLeaveStatus.Pending)
        {
            errors.Add(new ValidationError("leave_already_decided", "Leave request has already been decided."));
        }

        if (proposedStatus is not null && proposedStatus is not HrLeaveStatus.Approved and not HrLeaveStatus.Rejected)
        {
            errors.Add(new ValidationError("leave_decision_invalid", "Leave requests can only be approved or rejected."));
        }

        return new ValidationResult(errors);
    }

    public static ValidationResult ValidateLeaveCancellation(HrLeaveRequest request)
    {
        var errors = new List<ValidationError>();
        if (request.Status != HrLeaveStatus.Pending)
        {
            errors.Add(new ValidationError("leave_cancel_not_pending", "Only pending leave requests can be cancelled."));
        }

        return new ValidationResult(errors);
    }

    public static ValidationResult ValidateMedicalCertificateUpload(HrLeaveRequest request)
    {
        var errors = new List<ValidationError>();
        if (request.Type != HrLeaveType.MedicalLeave)
        {
            errors.Add(new ValidationError("mc_only_for_medical_leave", "Medical certificate upload is only available for medical leave."));
        }

        return new ValidationResult(errors);
    }

    public static ValidationResult ValidateLeaveBalance(HrLeaveBalance balance)
    {
        var errors = new List<ValidationError>();
        if (string.IsNullOrWhiteSpace(balance.StaffUserId))
        {
            errors.Add(new ValidationError("staff_user_required", "Staff user is required."));
        }

        if (balance.AnnualLeaveDays < 0 || balance.MedicalLeaveDays < 0)
        {
            errors.Add(new ValidationError("leave_balance_negative", "Leave balances cannot be negative."));
        }

        return new ValidationResult(errors);
    }

    public static ValidationResult ValidateLeavePolicy(HrLeavePolicy policy)
    {
        var errors = new List<ValidationError>();
        if (string.IsNullOrWhiteSpace(policy.Role))
        {
            errors.Add(new ValidationError("leave_policy_role_required", "Leave policy role is required."));
        }

        if (policy.AnnualLeaveDays < 0 || policy.MedicalLeaveDays < 0)
        {
            errors.Add(new ValidationError("leave_policy_negative", "Leave policy days cannot be negative."));
        }

        return new ValidationResult(errors);
    }

    public static ValidationResult ValidateLeaveAdjustment(HrLeaveAdjustment adjustment)
    {
        var errors = new List<ValidationError>();
        if (string.IsNullOrWhiteSpace(adjustment.StaffUserId))
        {
            errors.Add(new ValidationError("staff_user_required", "Staff user is required."));
        }

        if (adjustment.Days <= 0)
        {
            errors.Add(new ValidationError("leave_adjustment_days_invalid", "Adjustment days must be greater than zero."));
        }

        if (string.IsNullOrWhiteSpace(adjustment.Reason))
        {
            errors.Add(new ValidationError("leave_adjustment_reason_required", "Adjustment reason is required."));
        }

        if (adjustment.AnnualLeaveAfter < 0 || adjustment.MedicalLeaveAfter < 0)
        {
            errors.Add(new ValidationError("leave_adjustment_negative_balance", "Adjustment cannot make leave balance negative."));
        }

        return new ValidationResult(errors);
    }

    public static HrLeaveAdjustment BuildLeaveAdjustment(HrLeaveBalance balance, HrLeaveAdjustmentRequest request, string actor)
    {
        var annualAfter = balance.AnnualLeaveDays;
        var medicalAfter = balance.MedicalLeaveDays;
        var signedDays = request.Direction == HrLeaveAdjustmentDirection.Increase ? request.Days : -request.Days;
        if (request.Type == HrLeaveAdjustmentType.AnnualLeave)
        {
            annualAfter += signedDays;
        }
        else
        {
            medicalAfter += signedDays;
        }

        return new HrLeaveAdjustment
        {
            StaffUserId = request.StaffUserId,
            Type = request.Type,
            Direction = request.Direction,
            Days = request.Days,
            AnnualLeaveBefore = balance.AnnualLeaveDays,
            MedicalLeaveBefore = balance.MedicalLeaveDays,
            AnnualLeaveAfter = annualAfter,
            MedicalLeaveAfter = medicalAfter,
            Reason = request.Reason,
            AdjustedBy = actor,
            CreatedAt = DateTime.UtcNow
        };
    }

    public static ValidationResult ValidatePayrollProfile(HrPayrollProfile profile)
    {
        var errors = new List<ValidationError>();
        if (string.IsNullOrWhiteSpace(profile.StaffUserId))
        {
            errors.Add(new ValidationError("staff_user_required", "Staff user is required."));
        }

        if (profile.MonthlyBaseSalary < 0 || profile.HourlyRate < 0 || profile.OvertimeHours < 0 || profile.OvertimeRate < 0 || profile.Allowances < 0 || profile.ManualDeductions < 0)
        {
            errors.Add(new ValidationError("payroll_amount_negative", "Payroll amounts cannot be negative."));
        }

        if (!Enum.IsDefined(profile.EmploymentType) || !Enum.IsDefined(profile.MonthlyPayrollMethod) || (profile.EmploymentType == HrEmploymentType.Hourly && profile.MonthlyPayrollMethod != HrMonthlyPayrollMethod.Legacy))
            errors.Add(new ValidationError("payroll_method_invalid", "Select a valid monthly method for monthly staff only."));

        if (profile.EmploymentType == HrEmploymentType.Hourly && profile.HourlyRate <= 0)
        {
            errors.Add(new ValidationError("hourly_rate_required", "Hourly workers need an hourly rate greater than zero."));
        }

        return new ValidationResult(errors);
    }

    public static ValidationResult ValidatePayPeriod(HrPayPeriod period)
    {
        var errors = new List<ValidationError>();
        if (string.IsNullOrWhiteSpace(period.Name))
        {
            errors.Add(new ValidationError("pay_period_name_required", "Pay period name is required."));
        }

        if (period.EndDate < period.StartDate)
        {
            errors.Add(new ValidationError("pay_period_date_range_invalid", "Pay period end date cannot be before start date."));
        }

        if (period.WorkingDays <= 0)
        {
            errors.Add(new ValidationError("working_days_invalid", "Working days must be greater than zero."));
        }

        return new ValidationResult(errors);
    }

    public static decimal ApprovedLeaveDays(IEnumerable<HrLeaveRequest> leaves, string staffUserId, HrLeaveType type, HrPayPeriod period) =>
        leaves
            .Where(leave => leave.StaffUserId == staffUserId && leave.Type == type && leave.Status == HrLeaveStatus.Approved)
            .Where(leave => leave.StartDate <= period.EndDate && leave.EndDate >= period.StartDate)
            .Sum(leave => leave.Days);

    public static HrLeaveBalance ApplyApprovedLeave(HrLeaveBalance balance, HrLeaveRequest request)
    {
        if (request.Status != HrLeaveStatus.Approved)
        {
            return balance;
        }

        return request.Type switch
        {
            HrLeaveType.AnnualLeave => balance with { AnnualLeaveDays = Math.Max(0, balance.AnnualLeaveDays - request.Days) },
            HrLeaveType.MedicalLeave => balance with { MedicalLeaveDays = Math.Max(0, balance.MedicalLeaveDays - request.Days) },
            _ => balance
        };
    }

    public static HrLeaveRequest ResolveMedicalLeaveApproval(HrLeaveRequest request, HrLeaveBalance? balance, bool hasMedicalCertificate)
    {
        if (request.Status != HrLeaveStatus.Approved || request.Type != HrLeaveType.MedicalLeave || hasMedicalCertificate)
            return request;

        var type = balance?.AnnualLeaveDays >= request.Days ? HrLeaveType.AnnualLeave : HrLeaveType.UnpaidLeave;
        var explanation = $"Medical leave approved without an MC document; treated as {type}.";
        return request with { Type = type, DecisionNotes = string.IsNullOrWhiteSpace(request.DecisionNotes) ? explanation : $"{request.DecisionNotes}\n{explanation}" };
    }

    public static HrPayslip GeneratePayslip(HrPayrollProfile profile, HrPayPeriod period, IEnumerable<HrLeaveRequest> leaveRequests, Guid? id = null) =>
        GeneratePayslip(profile, period, leaveRequests, [], id);

    public static HrPayslip GeneratePayslip(HrPayrollProfile profile, HrPayPeriod period, IEnumerable<HrLeaveRequest> leaveRequests, IEnumerable<HrAttendanceRecord> attendanceRecords, Guid? id = null, HrPayrollDayReview? dayReview = null, decimal existingOvertime = 0m)
    {
        if (profile.EmploymentType == HrEmploymentType.Hourly)
        {
            var workedHours = Math.Round(CompletedWorkedHours(attendanceRecords, profile.StaffUserId, period), 2, MidpointRounding.AwayFromZero);
            var attendancePay = Math.Round(workedHours * profile.HourlyRate, 2, MidpointRounding.AwayFromZero);
            var hourlyGross = Math.Round(attendancePay + profile.Allowances, 2, MidpointRounding.AwayFromZero);
            var hourlyNet = Math.Round(hourlyGross - profile.ManualDeductions, 2, MidpointRounding.AwayFromZero);
            return new HrPayslip
            {
                Id = id ?? Guid.NewGuid(),
                StaffUserId = profile.StaffUserId,
                PayPeriodId = period.Id,
                Status = HrPayslipStatus.Generated,
                EmploymentType = HrEmploymentType.Hourly,
                HourlyRate = profile.HourlyRate,
                WorkedHours = workedHours,
                AttendancePay = attendancePay,
                Allowances = profile.Allowances,
                ManualDeductions = profile.ManualDeductions,
                GrossPay = hourlyGross,
                NetPay = hourlyNet,
                GeneratedAt = DateTime.UtcNow
            };
        }

        if (profile.MonthlyPayrollMethod == HrMonthlyPayrollMethod.Worker26 && dayReview is null)
            throw new InvalidOperationException("Worker payroll requires reviewed credited days.");

        var divisor = profile.MonthlyPayrollMethod switch
        {
            HrMonthlyPayrollMethod.Worker26 => 26,
            HrMonthlyPayrollMethod.ClericalCalendar => period.EndDate.DayNumber - period.StartDate.DayNumber + 1,
            _ => period.WorkingDays
        };
        var dailySalary = Math.Round(profile.MonthlyBaseSalary / divisor, 2, MidpointRounding.AwayFromZero);
        var unpaidLeaveDays = ApprovedLeaveDays(leaveRequests, profile.StaffUserId, HrLeaveType.UnpaidLeave, period);
        var unpaidLeaveDeduction = profile.MonthlyPayrollMethod switch
        {
            HrMonthlyPayrollMethod.Worker26 => 0m,
            HrMonthlyPayrollMethod.ClericalCalendar => Math.Round(profile.MonthlyBaseSalary * unpaidLeaveDays / divisor, 2, MidpointRounding.AwayFromZero),
            _ => Math.Round(dailySalary * unpaidLeaveDays, 2, MidpointRounding.AwayFromZero)
        };
        var workerDifference = profile.MonthlyPayrollMethod == HrMonthlyPayrollMethod.Worker26
            ? Math.Round((dayReview?.CreditedDays ?? 0m) - 26m, 2, MidpointRounding.AwayFromZero) : 0m;
        var workerExtraPay = Math.Round(Math.Max(0m, workerDifference) * profile.MonthlyBaseSalary / 26m, 2, MidpointRounding.AwayFromZero);
        var workerDeduction = Math.Round(Math.Max(0m, -workerDifference) * profile.MonthlyBaseSalary / DateTime.DaysInMonth(period.StartDate.Year, period.StartDate.Month), 2, MidpointRounding.AwayFromZero);
        // Legacy profile OT must not carry forward into a newly prepared slip.
        var overtimePay = period.EndDate < WeeklyHours.EffectiveFrom
            ? Math.Round(profile.OvertimeHours * profile.OvertimeRate, 2, MidpointRounding.AwayFromZero)
            : period.StartDate < WeeklyHours.EffectiveFrom ? existingOvertime : 0m;
        var gross = Math.Round(profile.MonthlyBaseSalary + overtimePay + profile.Allowances + workerExtraPay, 2, MidpointRounding.AwayFromZero);
        var net = Math.Round(gross - unpaidLeaveDeduction - workerDeduction - profile.ManualDeductions, 2, MidpointRounding.AwayFromZero);

        return new HrPayslip
        {
            Id = id ?? Guid.NewGuid(),
            StaffUserId = profile.StaffUserId,
            PayPeriodId = period.Id,
            Status = HrPayslipStatus.Generated,
            EmploymentType = HrEmploymentType.Monthly,
            BaseSalary = profile.MonthlyBaseSalary,
            WorkingDays = divisor,
            MonthlyPayrollMethod = profile.MonthlyPayrollMethod,
            ReviewedCreditedDays = profile.MonthlyPayrollMethod == HrMonthlyPayrollMethod.Worker26 ? dayReview?.CreditedDays : null,
            WorkerExtraDayPay = workerExtraPay, WorkerDayDeduction = workerDeduction,
            DayReviewNotes = profile.MonthlyPayrollMethod == HrMonthlyPayrollMethod.Worker26 ? dayReview?.Notes : null,
            DayReviewSourceHash = profile.MonthlyPayrollMethod == HrMonthlyPayrollMethod.Worker26 ? dayReview?.SourceHash : null,
            DailySalary = dailySalary,
            UnpaidLeaveDays = unpaidLeaveDays,
            UnpaidLeaveDeduction = unpaidLeaveDeduction,
            OvertimePay = overtimePay,
            Allowances = profile.Allowances,
            ManualDeductions = profile.ManualDeductions,
            GrossPay = gross,
            NetPay = net,
            GeneratedAt = DateTime.UtcNow
        };
    }

    public static ValidationResult ValidateAttendanceNetwork(HrAttendanceNetwork network)
    {
        var errors = new List<ValidationError>();
        if (string.IsNullOrWhiteSpace(network.Label)) errors.Add(new ValidationError("attendance_network_label_required", "Office network label is required."));
        if (!TryParseCidr(network.Cidr, out _, out _)) errors.Add(new ValidationError("attendance_network_cidr_invalid", "Office network must use a valid CIDR range."));
        return new ValidationResult(errors);
    }

    public static HrAttendanceNetwork? FindMatchingAttendanceNetwork(IPAddress? clientAddress, IEnumerable<HrAttendanceNetwork> networks)
    {
        if (clientAddress is null) return null;
        var normalizedClientAddress = clientAddress.IsIPv4MappedToIPv6 ? clientAddress.MapToIPv4() : clientAddress;
        return networks.FirstOrDefault(network => network.IsActive && TryParseCidr(network.Cidr, out var networkAddress, out var prefixLength) && IsWithinCidr(normalizedClientAddress, networkAddress, prefixLength));
    }

    public static decimal CompletedWorkedHours(IEnumerable<HrAttendanceRecord> attendance, string staffUserId, HrPayPeriod period) =>
        attendance
            .Where(record => record.StaffUserId == staffUserId && record.AttendanceDate >= period.StartDate && record.AttendanceDate <= period.EndDate)
            .Where(record => record.Status != HrAttendanceStatus.Absent && record.CheckInAt is not null && record.CheckOutAt is not null)
            .Sum(record => (decimal)(record.CheckOutAt!.Value - record.CheckInAt!.Value).TotalHours);

    private static bool TryParseCidr(string? value, out IPAddress networkAddress, out int prefixLength)
    {
        networkAddress = IPAddress.None;
        prefixLength = 0;
        var parts = value?.Trim().Split('/', StringSplitOptions.TrimEntries) ?? [];
        if (parts.Length != 2 || !IPAddress.TryParse(parts[0], out var parsedNetworkAddress) || !int.TryParse(parts[1], out prefixLength)) return false;
        networkAddress = parsedNetworkAddress;
        return prefixLength >= 0 && prefixLength <= networkAddress.GetAddressBytes().Length * 8;
    }

    private static bool IsWithinCidr(IPAddress candidate, IPAddress networkAddress, int prefixLength)
    {
        if (candidate.AddressFamily != networkAddress.AddressFamily) return false;
        var candidateBytes = candidate.GetAddressBytes();
        var networkBytes = networkAddress.GetAddressBytes();
        for (var bit = 0; bit < prefixLength; bit++)
        {
            var byteIndex = bit / 8;
            var bitMask = 1 << (7 - bit % 8);
            if ((candidateBytes[byteIndex] & bitMask) != (networkBytes[byteIndex] & bitMask)) return false;
        }
        return true;
    }
}

public static class WorkflowReferenceRules
{
    private static readonly HashSet<string> ShowroomVehicleTypes = ["Sedan", "SUV", "MPV", "Pickup"];
    private static readonly HashSet<string> ShowroomBudgetRanges = ["Under RM30k", "RM30k–RM50k", "RM50k–RM80k", "RM80k+"];
    private static readonly EmailAddressAttribute EmailAddressValidator = new();
    public static ValidationResult ValidatePublicLead(LeadRequest request, IEnumerable<Vehicle> vehicles)
    {
        var errors = new List<ValidationError>();
        if (string.IsNullOrWhiteSpace(request.CustomerName))
        {
            errors.Add(new ValidationError("customer_name_required", "Customer name is required."));
        }

        if (string.IsNullOrWhiteSpace(request.Phone))
        {
            errors.Add(new ValidationError("phone_required", "Phone is required."));
        }

        var vehicle = vehicles.FirstOrDefault(item => item.Id == request.VehicleId);
        if (vehicle is null)
        {
            errors.Add(new ValidationError("vehicle_not_found", "Lead must be linked to an existing vehicle."));
            return new ValidationResult(errors);
        }

        if (vehicle is not { BossConfirmed: true, IsPublic: true, Status: VehicleStatus.Available })
        {
            errors.Add(new ValidationError("vehicle_not_public", "Lead vehicle is not available on the public website."));
        }

        return new ValidationResult(errors);
    }

    public static ValidationResult ValidatePublicContactEnquiry(ContactEnquiryRequest request)
    {
        var errors = new List<ValidationError>();
        if (string.IsNullOrWhiteSpace(request.CustomerName))
        {
            errors.Add(new ValidationError("customer_name_required", "Customer name is required."));
        }

        if (string.IsNullOrWhiteSpace(request.Phone))
        {
            errors.Add(new ValidationError("phone_required", "Phone is required."));
        }

        if (string.IsNullOrWhiteSpace(request.Message))
        {
            errors.Add(new ValidationError("message_required", "Message is required."));
        }
        else if (request.Message.Trim().Length > 2000)
        {
            errors.Add(new ValidationError("message_too_long", "Message must be 2,000 characters or fewer."));
        }

        return new ValidationResult(errors);
    }

    public static ValidationResult ValidateShowroomEnquiry(ShowroomEnquiryRequest request)
    {
        var errors = new List<ValidationError>();
        if (!ShowroomVehicleTypes.Contains(request.VehicleType?.Trim() ?? "")) errors.Add(new ValidationError("vehicle_type_invalid", "Choose a valid vehicle type."));
        if (!ShowroomBudgetRanges.Contains(request.BudgetRange?.Trim() ?? "")) errors.Add(new ValidationError("budget_range_invalid", "Choose a valid budget range."));
        if (string.IsNullOrWhiteSpace(request.CustomerName)) errors.Add(new ValidationError("customer_name_required", "Customer name is required."));
        else if (request.CustomerName.Trim().Length > 120) errors.Add(new ValidationError("customer_name_too_long", "Customer name must be 120 characters or fewer."));
        if (string.IsNullOrWhiteSpace(request.Phone)) errors.Add(new ValidationError("phone_required", "Phone is required."));
        else if (request.Phone.Trim().Length > 64) errors.Add(new ValidationError("phone_too_long", "Phone must be 64 characters or fewer."));
        if (!string.IsNullOrWhiteSpace(request.PreferredBrand) && request.PreferredBrand.Trim().Length > 80) errors.Add(new ValidationError("preferred_brand_too_long", "Preferred brand must be 80 characters or fewer."));
        if (!string.IsNullOrWhiteSpace(request.PreferredModel) && request.PreferredModel.Trim().Length > 100) errors.Add(new ValidationError("preferred_model_too_long", "Preferred model must be 100 characters or fewer."));
        if (!string.IsNullOrWhiteSpace(request.Email) && (request.Email.Trim().Length > 320 || !EmailAddressValidator.IsValid(request.Email.Trim()))) errors.Add(new ValidationError("email_invalid", "Enter a valid email address."));
        return new ValidationResult(errors);
    }

    public static ValidationResult ValidateLoan(LoanApplication loan, IEnumerable<Vehicle> vehicles, IEnumerable<Customer> customers, IEnumerable<LoanApplication>? existingLoans = null)
    {
        var errors = new List<ValidationError>();
        var linkedVehicle = vehicles.FirstOrDefault(vehicle => vehicle.Id == loan.VehicleId);
        if (linkedVehicle is null)
        {
            errors.Add(new ValidationError("vehicle_not_found", "Loan must be linked to an existing car plate."));
        }
        else if (linkedVehicle.CustomerId is { } vehicleCustomerId && vehicleCustomerId != loan.CustomerId)
        {
            errors.Add(new ValidationError("vehicle_customer_mismatch", "Loan customer must match the customer linked to the selected vehicle."));
        }
        else if (linkedVehicle.CustomerId is null && (existingLoans ?? []).Any(existingLoan =>
            existingLoan.Id != loan.Id &&
            existingLoan.VehicleId == loan.VehicleId &&
            WorkflowStatusRules.IsActiveLoan(existingLoan) &&
            existingLoan.CustomerId != loan.CustomerId))
        {
            errors.Add(new ValidationError("legacy_vehicle_customer_conflict", "Unassigned vehicle already has a loan for another customer."));
        }

        if (!customers.Any(customer => customer.Id == loan.CustomerId))
        {
            errors.Add(new ValidationError("customer_not_found", "Loan must be linked to an existing customer."));
        }

        if (loan.Status is (LoanStatus.Pending or LoanStatus.Submitted or LoanStatus.Approved or LoanStatus.Done) && loan.SubmittedAt is null)
        {
            errors.Add(new ValidationError("loan_submitted_date_required", "Created date is required for active loan follow-up."));
        }

        if ((loan.LouDone || loan.Status is LoanStatus.Approved or LoanStatus.Done) && !loan.LouApproved)
        {
            errors.Add(new ValidationError("lou_approval_required", "LOU must be approved before the loan can be approved."));
        }

        if (loan.Status is LoanStatus.Done && !loan.LouDone)
        {
            errors.Add(new ValidationError("lou_done_required", "LOU must be marked done before the loan can be completed."));
        }

        return new ValidationResult(errors);
    }

    public static ValidationResult ValidateVehicleLink(Guid vehicleId, IEnumerable<Vehicle> vehicles)
    {
        return vehicles.Any(vehicle => vehicle.Id == vehicleId)
            ? new ValidationResult([])
            : new ValidationResult([new ValidationError("vehicle_not_found", "Record must be linked to an existing car plate.")]);
    }

    public static ValidationResult ValidateCanonicalBuyer(Guid vehicleId, IEnumerable<Vehicle> vehicles, IEnumerable<Customer> customers, string workflow)
    {
        var vehicle = vehicles.FirstOrDefault(item => item.Id == vehicleId);
        if (vehicle is null)
        {
            return new ValidationResult([new ValidationError("vehicle_not_found", $"{workflow} must be linked to an existing car plate.")]);
        }

        if (vehicle.CustomerId is not { } customerId)
        {
            return new ValidationResult([new ValidationError("vehicle_customer_required", $"{workflow} requires a confirmed buyer on the vehicle.")]);
        }

        return customers.Any(customer => customer.Id == customerId)
            ? new ValidationResult([])
            : new ValidationResult([new ValidationError("customer_not_found", $"{workflow} buyer must be an existing customer.")]);
    }
}

public static class LoanMutationRules
{
    public static ValidationResult ValidateIdentity(LoanApplication existing, LoanApplication update) =>
        existing.VehicleId == update.VehicleId
            ? new ValidationResult([])
            : new ValidationResult([new ValidationError(
                "loan_vehicle_locked",
                "Loan vehicle identity cannot be changed after the loan is created.")]);
}

public static class LoanDecisionRules
{
    public static LoanApplication WithApprovedBanks(LoanApplication loan, IEnumerable<LoanBankOption> banks) =>
        loan with
        {
            ApprovedBanks = banks
                .Where(bank => bank.LoanApplicationId == loan.Id && bank.Status == LoanBankOptionStatus.Approved)
                .OrderByDescending(bank => bank.IsSelected).ThenBy(bank => bank.BankName)
                .Select(bank => new LoanApprovedBank(bank.Id, bank.BankName, bank.IsSelected)).ToList()
        };

    public static LoanApplication WithCreationHistory(LoanApplication loan, IEnumerable<AuditLog> history)
    {
        var creation = history
            .Where(entry => entry.EntityName == nameof(LoanApplication) && entry.EntityId == loan.Id &&
                (entry.Action == "loan.created" || entry.Action == "loan.buyerIntakeCreated"))
            .OrderBy(entry => entry.CreatedAt)
            .FirstOrDefault();
        return loan with { CreatedBy = creation?.Actor, CreatedAt = creation?.CreatedAt };
    }

    public const int RejectionReasonMaxLength = 500;
    public static string LoanAdvisoryLockKey(Guid loanId) => $"loan:{loanId:N}";

    public static bool CanProcess(LoanApplication loan, ClaimsPrincipal user, string currentUserId) =>
        user.IsInRole("BossAdmin") ||
        (user.IsInRole("Loan") && !string.IsNullOrWhiteSpace(currentUserId) && string.Equals(loan.TakenByUserId, currentUserId, StringComparison.Ordinal));

    public static bool CanBrokerEdit(LoanApplication loan, Vehicle vehicle, ClaimsPrincipal user, string currentUserId) =>
        user.IsInRole("Sales") &&
        !user.IsInRole("BossAdmin") &&
        !string.IsNullOrWhiteSpace(currentUserId) &&
        string.Equals(vehicle.SalesAgentUserId, currentUserId, StringComparison.Ordinal) &&
        vehicle.Id == loan.VehicleId &&
        vehicle.CustomerId == loan.CustomerId &&
        loan.Status is not (LoanStatus.Rejected or LoanStatus.Done);

    public static bool CanEditLoan(LoanApplication loan, Vehicle vehicle, ClaimsPrincipal user, string currentUserId) =>
        CanProcess(loan, user, currentUserId) || CanBrokerEdit(loan, vehicle, user, currentUserId);

    public static bool CanBrokerViewLoanDocument(LoanApplication loan, Vehicle vehicle, ClaimsPrincipal user, string currentUserId) =>
        user.IsInRole("Sales") &&
        !user.IsInRole("BossAdmin") &&
        !user.IsInRole("Loan") &&
        !string.IsNullOrWhiteSpace(currentUserId) &&
        string.Equals(vehicle.SalesAgentUserId, currentUserId, StringComparison.Ordinal) &&
        vehicle.Id == loan.VehicleId &&
        vehicle.CustomerId == loan.CustomerId;

    public static ValidationResult ValidateApprovalEvidence(
        LoanApplication loan,
        IEnumerable<LoanBankOption> bankOptions)
    {
        var selected = bankOptions.FirstOrDefault(option => option.IsSelected);
        var errors = new List<ValidationError>();
        if (selected is null)
        {
            errors.Add(new("loan_selected_bank_required", "Select the final bank option before approving the loan."));
        }

        if (loan.LoanAmount is null || loan.InterestRate is null || loan.LoanTenureMonths is null || string.IsNullOrWhiteSpace(loan.LoanBank))
        {
            errors.Add(new("loan_lou_terms_required", "Record the selected LOU amount, bank, interest rate and tenure before approving the loan."));
        }
        else if (selected is not null &&
            (loan.LoanAmount != selected.LoanAmount ||
             !string.Equals(loan.LoanBank.Trim(), selected.BankName.Trim(), StringComparison.OrdinalIgnoreCase) ||
             loan.InterestRate != selected.InterestRate ||
             loan.LoanTenureMonths != selected.TenureMonths ||
             !string.Equals(loan.LoanTerms?.Trim(), selected.Terms?.Trim(), StringComparison.Ordinal)))
        {
            errors.Add(new("loan_lou_terms_not_selected", "The canonical LOU terms must match the selected bank option before approval."));
        }

        return new ValidationResult(errors);
    }

    public static LoanApplication PrepareBrokerCreate(LoanApplication loan, DateOnly submittedAt) => loan with
    {
        Status = LoanStatus.Pending,
        LouApproved = false,
        LouDone = false,
        SubmittedAt = submittedAt,
        TakenByUserId = null,
        TakenByName = null,
        TakenAt = null,
        LoanAmount = null,
        LoanBank = null,
        InterestRate = null,
        LoanTenureMonths = null,
        LoanTerms = null,
        FinalSellingPrice = null,
        NcdAmount = null,
        NcdPercentage = null,
        NcdVehiclePlate = null,
        NcdInsurer = null,
        WindscreenCovered = null,
        WindscreenCover = null,
        WarrantyInsurance = null,
        AgreementSignedAt = null,
        DecisionBy = null,
        DecisionAt = null,
        RejectionReason = null
    };

    public static LoanApplication PrepareBrokerUpdate(LoanApplication existing, LoanApplication incoming) => existing with
    {
        FinalSellingPrice = incoming.FinalSellingPrice,
        DepositAmount = incoming.DepositAmount,
        ContraAmount = incoming.ContraAmount,
        TradeInPlateNumber = string.IsNullOrWhiteSpace(incoming.TradeInPlateNumber) ? null : incoming.TradeInPlateNumber.Trim(),
        NcdAmount = incoming.NcdAmount,
        NcdPercentage = incoming.NcdPercentage,
        NcdVehiclePlate = string.IsNullOrWhiteSpace(incoming.NcdVehiclePlate) ? null : incoming.NcdVehiclePlate.Trim(),
        NcdInsurer = string.IsNullOrWhiteSpace(incoming.NcdInsurer) ? null : incoming.NcdInsurer.Trim(),
        WindscreenCovered = incoming.WindscreenCovered,
        WindscreenCover = incoming.WindscreenCover,
        WarrantyInsurance = incoming.WarrantyInsurance,
        WarrantyInsuranceSelected = incoming.WarrantyInsuranceSelected,
        AgreementSignedAt = incoming.AgreementSignedAt
    };

    public static ValidationResult ValidateDealFields(LoanApplication loan)
    {
        var errors = new List<ValidationError>();
        if (loan.WarrantyInsurance is < 0) errors.Add(new("loan_warranty_amount_invalid", "Warranty insurance cannot be negative."));
        if (loan.DepositAmount is < 0) errors.Add(new("loan_deposit_invalid", "Deposit cannot be negative."));
        if (loan.ContraAmount is < 0) errors.Add(new("loan_contra_invalid", "Contra amount cannot be negative."));
        if (loan.NcdAmount is < 0 || loan.NcdPercentage is < 0 or > 100) errors.Add(new("loan_ncd_invalid", "NCD amount cannot be negative and NCD percentage must be between 0 and 100."));
        if (loan.WindscreenCover is < 0) errors.Add(new("loan_windscreen_amount_invalid", "Windscreen cover cannot be negative."));
        if (loan.WindscreenCovered == true && loan.WindscreenCover is null) errors.Add(new("loan_windscreen_amount_required", "Enter the windscreen amount when windscreen cover is selected."));
        if (loan.LoanAmount is <= 0 || loan.InterestRate is <= 0 || loan.LoanTenureMonths is <= 0) errors.Add(new("loan_finance_terms_invalid", "Loan amount, interest rate and tenure must be valid positive values."));
        return new ValidationResult(errors);
    }

    public static ValidationResult ValidateBankOption(LoanBankOption option)
    {
        var errors = new List<ValidationError>();
        if (string.IsNullOrWhiteSpace(option.BankName)) errors.Add(new("loan_bank_name_required", "Bank name is required."));
        if (option.LoanAmount is <= 0) errors.Add(new("loan_bank_amount_invalid", "Loan amount must be greater than zero."));
        if (option.InterestRate is <= 0) errors.Add(new("loan_bank_interest_invalid", "Interest rate must be greater than zero."));
        if (option.TenureMonths is <= 0) errors.Add(new("loan_bank_tenure_invalid", "Tenure must be greater than zero."));
        if (option.IsSelected && option.LoanAmount is null) errors.Add(new("loan_bank_amount_required", "Enter the loan amount before selecting this bank."));
        if (option.IsSelected && option.InterestRate is null) errors.Add(new("loan_bank_interest_required", "Enter the interest rate before selecting this bank."));
        if (option.IsSelected && option.TenureMonths is null) errors.Add(new("loan_bank_tenure_required", "Enter the tenure before selecting this bank."));
        return new ValidationResult(errors);
    }

    public static ValidationResult ValidateCreate(LoanApplication loan)
    {
        if (loan.Status != LoanStatus.Rejected)
        {
            return new ValidationResult([]);
        }

        return ValidateRejectionReason(loan.RejectionReason);
    }

    public static ValidationResult ValidateDecision(LoanApplication loan, LoanDecisionRequest request)
    {
        var errors = new List<ValidationError>();
        var submittedRejection = loan.Status == LoanStatus.Submitted && request.Status == LoanStatus.Rejected;
        if (loan.Status != LoanStatus.Pending && !submittedRejection)
        {
            var message = request.Status == LoanStatus.Rejected
                ? "Only pending or submitted loans can be rejected."
                : "Only pending loans can receive this decision.";
            errors.Add(new ValidationError("loan_decision_pending_required", message));
        }

        if (request.Status is not (LoanStatus.Approved or LoanStatus.Rejected))
        {
            errors.Add(new ValidationError("loan_decision_status_invalid", "Choose Approved or Rejected for the loan decision."));
        }

        if (request.Status == LoanStatus.Rejected)
        {
            errors.AddRange(ValidateRejectionReason(request.RejectionReason).Errors);
        }

        return new ValidationResult(errors);
    }

    public static ValidationResult ValidateGenericUpdate(LoanApplication existing, LoanApplication update)
    {
        if (existing.Status is LoanStatus.Rejected or LoanStatus.Done)
        {
            return new ValidationResult([new ValidationError(
                "loan_terminal_status_locked",
                "Rejected and completed loans are review-only and cannot be changed through the general update action.")]);
        }

        if (existing.Status == update.Status)
        {
            return new ValidationResult([]);
        }

        if (update.Status is LoanStatus.Approved or LoanStatus.Rejected)
        {
            return new ValidationResult([new ValidationError(
                "loan_decision_action_required",
                "Use the bank workflow for approval or Record rejection for a pending or submitted loan.")]);
        }

        if ((existing.Status == LoanStatus.Draft && update.Status == LoanStatus.Pending) ||
            (existing.Status == LoanStatus.Approved && update.Status == LoanStatus.Done))
        {
            return new ValidationResult([]);
        }

        return new ValidationResult([new ValidationError(
            "loan_status_transition_invalid",
            "Use Submit for Draft loans, the decision action for Pending loans, and Mark Done for Approved loans.")]);
    }

    public static LoanApplication PreserveDecisionMetadata(LoanApplication existing, LoanApplication update) =>
        update with
        {
            DecisionBy = existing.DecisionBy,
            DecisionAt = existing.DecisionAt,
            RejectionReason = existing.RejectionReason,
            TakenByUserId = existing.TakenByUserId,
            TakenByName = existing.TakenByName,
            TakenAt = existing.TakenAt
        };

    public static LoanApplication PrepareForCreate(LoanApplication loan, string actor, DateTime createdAt)
    {
        var prepared = loan with { SubmittedAt = loan.SubmittedAt ?? DateOnly.FromDateTime(createdAt), TakenByUserId = null, TakenByName = null, TakenAt = null };
        return prepared.Status switch
        {
            LoanStatus.Approved => ApplyDecision(
                prepared with { Status = LoanStatus.Pending },
                new LoanDecisionRequest(LoanStatus.Approved, null),
                actor,
                createdAt),
            LoanStatus.Rejected => ApplyDecision(
                prepared with { Status = LoanStatus.Pending },
                new LoanDecisionRequest(LoanStatus.Rejected, prepared.RejectionReason),
                actor,
                createdAt),
            _ => prepared with { DecisionBy = null, DecisionAt = null, RejectionReason = null }
        };
    }

    public static LoanApplication ApplyDecision(LoanApplication loan, LoanDecisionRequest request, string actor, DateTime decidedAt) =>
        request.Status == LoanStatus.Approved
            ? loan with
            {
                Status = LoanStatus.Approved,
                LouApproved = true,
                LouDone = false,
                DecisionBy = actor,
                DecisionAt = decidedAt,
                LastUpdatedAt = decidedAt,
                RejectionReason = null
            }
            : loan with
            {
                Status = LoanStatus.Rejected,
                LouApproved = false,
                LouDone = false,
                DecisionBy = actor,
                DecisionAt = decidedAt,
                LastUpdatedAt = decidedAt,
                RejectionReason = request.RejectionReason!.Trim()
            };

    private static ValidationResult ValidateRejectionReason(string? rejectionReason)
    {
        var reason = rejectionReason?.Trim();
        if (string.IsNullOrWhiteSpace(reason))
        {
            return new ValidationResult([new ValidationError("loan_rejection_reason_required", "Enter a rejection reason before rejecting the loan.")]);
        }

        return reason.Length > RejectionReasonMaxLength
            ? new ValidationResult([new ValidationError("loan_rejection_reason_too_long", $"Rejection reason must be {RejectionReasonMaxLength} characters or fewer.")])
            : new ValidationResult([]);
    }

}

public static class FinanceClearanceRules
{
    public static bool IsPaymentCleared(
        PaymentRecord payment,
        FinanceInvoice? invoice,
        IEnumerable<CollectionTransaction> collections) =>
        payment.FinanceWorkflowVersion == 2
            ? FinanceV2Rules.IsReceivableSettled(payment, invoice, collections)
            : payment.Status == PaymentStatus.Reconciled;

    public static HashSet<Guid> ClearedVehicleIds(
        IEnumerable<PaymentRecord> payments,
        IEnumerable<FinanceInvoice> invoices,
        IEnumerable<CollectionTransaction> collections)
    {
        var paymentList = payments.ToList();
        var invoiceByPayment = invoices.ToLookup(invoice => invoice.PaymentRecordId);
        var collectionsByPayment = collections.ToLookup(collection => collection.PaymentRecordId);
        return paymentList
            .GroupBy(payment => payment.VehicleId)
            .Where(group =>
            {
                IEnumerable<PaymentRecord> authoritativePayments = group.Any(payment => payment.FinanceWorkflowVersion == 2)
                    ? group.Where(payment => payment.FinanceWorkflowVersion == 2)
                    : group;
                return authoritativePayments.Any(payment =>
                    IsPaymentCleared(payment, invoiceByPayment[payment.Id].FirstOrDefault(), collectionsByPayment[payment.Id]));
            })
            .Select(group => group.Key)
            .ToHashSet();
    }

    public static bool IsVehicleCleared(
        Guid vehicleId,
        IEnumerable<PaymentRecord> payments,
        IEnumerable<FinanceInvoice> invoices,
        IEnumerable<CollectionTransaction> collections) =>
        ClearedVehicleIds(payments, invoices, collections).Contains(vehicleId);
}

public static class WorkflowStatusRules
{
    public static bool IsActiveLoan(LoanApplication loan) =>
        loan.Status is LoanStatus.Pending or LoanStatus.Submitted or LoanStatus.Approved or LoanStatus.Done;

    public static Vehicle ApplyLoanStatus(Vehicle vehicle, LoanApplication loan)
    {
        if (IsActiveLoan(loan))
        {
            return vehicle with { CustomerId = vehicle.CustomerId ?? loan.CustomerId, Status = VehicleStatus.LoanProcessing, IsPublic = false };
        }

        return vehicle;
    }

    public static Vehicle ApplyWorkflowStatus(
        Vehicle vehicle,
        IEnumerable<LoanApplication> loans,
        IEnumerable<PaymentRecord> payments,
        IEnumerable<DeliverySchedule>? deliveries = null,
        IEnumerable<FinanceInvoice>? financeInvoices = null,
        IEnumerable<CollectionTransaction>? collections = null)
    {
        var deliveryList = (deliveries ?? []).ToList();
        var financeCleared = FinanceClearanceRules.IsVehicleCleared(vehicle.Id, payments, financeInvoices ?? [], collections ?? []);
        var releasedAt = deliveryList
            .Where(delivery => delivery.VehicleId == vehicle.Id && delivery.Status == DeliveryStatus.Released)
            .Select(delivery => delivery.ReleasedAt)
            .Where(timestamp => timestamp.HasValue)
            .OrderBy(timestamp => timestamp)
            .FirstOrDefault();
        var released = deliveryList.Any(delivery => delivery.VehicleId == vehicle.Id && delivery.Status == DeliveryStatus.Released);
        if (financeCleared && released)
        {
            return vehicle with { Status = VehicleStatus.Sold, IsPublic = false, SoldAt = vehicle.SoldAt ?? releasedAt ?? DateTime.UtcNow };
        }

        var activeLoan = loans.FirstOrDefault(loan => loan.VehicleId == vehicle.Id && IsActiveLoan(loan));
        if (activeLoan is not null)
        {
            return ApplyLoanStatus(vehicle, activeLoan);
        }

        return vehicle.Status is VehicleStatus.LoanProcessing or VehicleStatus.Sold
            ? vehicle with { Status = VehicleStatus.Available, IsPublic = false }
            : vehicle;
    }

    public static Vehicle ApplyPaymentStatus(
        Vehicle vehicle,
        PaymentRecord payment,
        IEnumerable<DeliverySchedule>? deliveries = null,
        IEnumerable<FinanceInvoice>? financeInvoices = null,
        IEnumerable<CollectionTransaction>? collections = null)
    {
        return ApplyPaymentStatus(vehicle, [payment], deliveries, financeInvoices, collections);
    }

    public static Vehicle ApplyPaymentStatus(
        Vehicle vehicle,
        IEnumerable<PaymentRecord> payments,
        IEnumerable<DeliverySchedule>? deliveries = null,
        IEnumerable<FinanceInvoice>? financeInvoices = null,
        IEnumerable<CollectionTransaction>? collections = null)
    {
        var deliveryList = (deliveries ?? []).ToList();
        var releasedAt = deliveryList
            .Where(delivery => delivery.VehicleId == vehicle.Id && delivery.Status == DeliveryStatus.Released)
            .Select(delivery => delivery.ReleasedAt)
            .Where(timestamp => timestamp.HasValue)
            .OrderBy(timestamp => timestamp)
            .FirstOrDefault();
        if (FinanceClearanceRules.IsVehicleCleared(vehicle.Id, payments, financeInvoices ?? [], collections ?? []) &&
            deliveryList.Any(delivery => delivery.VehicleId == vehicle.Id && delivery.Status == DeliveryStatus.Released))
        {
            return vehicle with { Status = VehicleStatus.Sold, IsPublic = false, SoldAt = vehicle.SoldAt ?? releasedAt ?? DateTime.UtcNow };
        }

        return vehicle.Status == VehicleStatus.Sold
            ? vehicle with { Status = VehicleStatus.LoanProcessing, IsPublic = false }
            : vehicle;
    }
}

public static class AuditTrail
{
    public static string ActorFrom(ClaimsPrincipal principal) =>
        string.IsNullOrWhiteSpace(principal.Identity?.Name)
            ? "system"
            : principal.Identity.Name.Trim();

    public static AuditLog Record(string actor, string action, string entityName, Guid entityId, DateTime createdAt) =>
        new()
        {
            Actor = string.IsNullOrWhiteSpace(actor) ? "system" : actor.Trim(),
            Action = action.Trim(),
            EntityName = entityName.Trim(),
            EntityId = entityId,
            CreatedAt = createdAt
        };
}

public static class ReminderRules
{
    public static DateOnly LoanFollowUpDate(LoanApplication loan) =>
        loan.LastUpdatedAt is { } updatedAt
            ? DateOnly.FromDateTime(updatedAt.ToUniversalTime())
            : loan.SubmittedAt!.Value;

    public static bool IsLoanFollowUpDue(LoanApplication loan, DateOnly today) =>
        loan is { Status: LoanStatus.Pending or LoanStatus.Submitted, SubmittedAt: not null } &&
        LoanFollowUpDate(loan).AddDays(2) <= today;

    public static bool IsSettlementDue(SettlementReminder reminder, DateOnly today) =>
        !reminder.IsPaid && SettlementRules.RequiresReminder(reminder) && reminder.Deadline <= today;

    public static bool IsDailySpendDue(DailySpend spend, DateOnly today) =>
        !spend.IsPaid && spend.DueDate <= today;

    // The former two-day customer notice was removed from the approved Delivery flow.
    // Keep the compatibility method for existing callers without creating reminders.
    public static bool IsDeliveryPreparationDue(DeliverySchedule delivery, DateOnly today) => false;

    public static bool IsPaymentBankFollowUpDue(PaymentRecord payment, DateOnly today) =>
        payment.Status != PaymentStatus.Reconciled &&
        payment.BankFollowUpDate is { } followUpDate &&
        followUpDate <= today;

    public static bool IsPaymentStatusFollowUpDue(PaymentRecord payment, DateOnly today) =>
        payment.Status is PaymentStatus.Pending or PaymentStatus.Approved or PaymentStatus.Disbursed &&
        DateOnly.FromDateTime(payment.CreatedAt.ToUniversalTime()) <= today;

    public static bool IsDebtRecoveryFollowUpDue(DebtRecoveryCase debt, DateOnly today) =>
        debt.Status is (DebtRecoveryStatus.Open or DebtRecoveryStatus.FollowedUp) &&
        debt.BalanceAmount > 0 &&
        debt.FollowUpDate <= today;

    public static bool IsPaymentVoucherFollowUpDue(PaymentVoucher voucher, DateOnly today) =>
        voucher.Status is PaymentVoucherStatus.Pending or PaymentVoucherStatus.Approved &&
        voucher.IssuedDate <= today;
}

public static class ReminderInbox
{
    public const int DailySpendDueSoonDays = 10;

    private static readonly HashSet<string> DueFilters = new(StringComparer.OrdinalIgnoreCase)
    {
        "All",
        "Overdue",
        "DueToday",
        "DueSoon",
        "Upcoming"
    };

    public static IReadOnlyList<ReminderItem> Create(
        IEnumerable<LoanApplication> loans,
        IEnumerable<DeliverySchedule> deliveries,
        IEnumerable<SettlementReminder> settlements,
        IEnumerable<PaymentRecord> payments,
        IEnumerable<DailySpend> dailySpends,
        IEnumerable<DebtRecoveryCase> debtRecoveries,
        IEnumerable<PaymentVoucher> paymentVouchers,
        IEnumerable<Vehicle> vehicles,
        DateOnly today)
    {
        var vehicleById = vehicles.ToDictionary(vehicle => vehicle.Id);
        var reminders = new List<ReminderItem>();

        foreach (var loan in loans.Where(loan => ReminderRules.IsLoanFollowUpDue(loan, today)))
        {
            reminders.Add(new ReminderItem(
                "LoanFollowUp",
                "2-day loan follow-up",
                PlateFor(vehicleById, loan.VehicleId),
                loan.VehicleId,
                ReminderRules.LoanFollowUpDate(loan).AddDays(2),
                null, nameof(LoanApplication), loan.Id));
        }

        foreach (var settlement in settlements.Where(settlement => ReminderRules.IsSettlementDue(settlement, today)))
        {
            var isCollection = settlement.Direction == SettlementDirection.CollectFromSeller;
            reminders.Add(new ReminderItem(
                isCollection ? "SettlementCollectionDue" : "SettlementDue",
                isCollection ? "Seller collection deadline due" : "Settlement deadline due",
                PlateFor(vehicleById, settlement.VehicleId),
                settlement.VehicleId,
                settlement.Deadline,
                settlement.Amount, nameof(SettlementReminder), settlement.Id));
        }

        foreach (var payment in payments.Where(payment => ReminderRules.IsPaymentBankFollowUpDue(payment, today)))
        {
            reminders.Add(new ReminderItem(
                "PaymentBankFollowUp",
                "Bank payment follow-up",
                PlateFor(vehicleById, payment.VehicleId),
                payment.VehicleId,
                payment.BankFollowUpDate!.Value,
                payment.NettPrice, nameof(PaymentRecord), payment.Id));
        }

        foreach (var payment in payments.Where(payment => ReminderRules.IsPaymentStatusFollowUpDue(payment, today)))
        {
            reminders.Add(new ReminderItem(
                "PaymentStatusFollowUp",
                $"Payment status follow-up: {payment.Status}",
                PlateFor(vehicleById, payment.VehicleId),
                payment.VehicleId,
                DateOnly.FromDateTime(payment.CreatedAt.ToUniversalTime()),
                payment.NettPrice, nameof(PaymentRecord), payment.Id));
        }

        foreach (var spend in dailySpends.Where(spend => ReminderRules.IsDailySpendDue(spend, today) || IsDailySpendDueSoon(spend, today)))
        {
            reminders.Add(new ReminderItem(
                "DailySpendDue",
                $"Daily spend due: {spend.Description}",
                "General",
                Guid.Empty,
                spend.DueDate,
                spend.Amount, nameof(DailySpend), spend.Id));
        }

        foreach (var debt in debtRecoveries.Where(debt => ReminderRules.IsDebtRecoveryFollowUpDue(debt, today)))
        {
            reminders.Add(new ReminderItem(
                "DebtRecoveryFollowUp",
                "Customer balance follow-up",
                PlateFor(vehicleById, debt.VehicleId),
                debt.VehicleId,
                debt.FollowUpDate,
                debt.BalanceAmount, nameof(DebtRecoveryCase), debt.Id));
        }

        foreach (var voucher in paymentVouchers.Where(voucher => ReminderRules.IsPaymentVoucherFollowUpDue(voucher, today)))
        {
            reminders.Add(new ReminderItem(
                "PaymentVoucherFollowUp",
                $"Payment voucher follow-up: {voucher.Status}",
                PlateFor(vehicleById, voucher.VehicleId),
                voucher.VehicleId,
                voucher.IssuedDate,
                voucher.Amount, nameof(PaymentVoucher), voucher.Id));
        }

        return reminders.OrderBy(reminder => reminder.DueDate).ThenBy(reminder => reminder.Type).ToList();
    }

    public static bool IsValidDueFilter(string? due) =>
        string.IsNullOrWhiteSpace(due) || DueFilters.Contains(due);

    public static bool IsDailySpendDueSoon(DailySpend spend, DateOnly today) =>
        !spend.IsPaid &&
        spend.DueDate > today &&
        spend.DueDate <= today.AddDays(DailySpendDueSoonDays);

    public static bool IsDueSoon(ReminderItem reminder, DateOnly today) =>
        reminder.Type == "DailySpendDue" &&
        reminder.DueDate > today &&
        reminder.DueDate <= today.AddDays(DailySpendDueSoonDays);

    public static IReadOnlyList<ReminderItem> Filter(IEnumerable<ReminderItem> reminders, string? type, string? due, DateOnly today)
    {
        var normalizedType = string.IsNullOrWhiteSpace(type) || string.Equals(type, "All", StringComparison.OrdinalIgnoreCase)
            ? null
            : type.Trim();
        var normalizedDue = string.IsNullOrWhiteSpace(due) ? "All" : due.Trim();

        return reminders
            .Where(reminder => normalizedType is null || string.Equals(reminder.Type, normalizedType, StringComparison.OrdinalIgnoreCase))
            .Where(reminder => normalizedDue.ToUpperInvariant() switch
            {
                "OVERDUE" => reminder.DueDate < today,
                "DUETODAY" => reminder.DueDate == today,
                "DUESOON" => IsDueSoon(reminder, today),
                "UPCOMING" => reminder.DueDate > today && !IsDueSoon(reminder, today),
                _ => true
            })
            .OrderBy(reminder => reminder.DueDate)
            .ThenBy(reminder => reminder.Type)
            .ToList();
    }

    private static string PlateFor(IReadOnlyDictionary<Guid, Vehicle> vehicles, Guid vehicleId) =>
        vehicles.TryGetValue(vehicleId, out var vehicle) ? vehicle.PlateNumber : "Unknown";
}

public static class FinanceRules
{
    public static ValidationResult ValidatePayment(PaymentRecord payment)
    {
        return ValidatePayment(payment, []);
    }

    public static ValidationResult ValidatePayment(
        PaymentRecord payment,
        IEnumerable<PaymentRecord> existing)
    {
        var errors = new List<ValidationError>();
        if (payment.NettPrice <= 0)
        {
            errors.Add(new ValidationError("invalid_nett_price", "Payment nett price must be greater than zero."));
        }

        if (payment.SalesPrice < 0)
        {
            errors.Add(new ValidationError("invalid_sales_price", "Payment sales price cannot be negative."));
        }

        if (payment.InterestAdditionalCharges < 0)
        {
            errors.Add(new ValidationError("invalid_interest_additional_charges", "Interest and additional charges cannot be negative."));
        }

        if (payment.NcdAmount < 0)
        {
            errors.Add(new ValidationError("invalid_ncd_amount", "NCD amount cannot be negative."));
        }

        if (payment.WindscreenCharges < 0)
        {
            errors.Add(new ValidationError("invalid_windscreen_charges", "Windscreen charges cannot be negative."));
        }

        if (payment.Status == PaymentStatus.Reconciled)
        {
            if (!payment.BossChecked)
            {
                errors.Add(new ValidationError("payment_boss_check_required", "Boss check is required before payment reconciliation."));
            }

            if (!payment.DocumentsPrepared)
            {
                errors.Add(new ValidationError("payment_documents_prepared_required", "Finance documents must be prepared before payment reconciliation."));
            }

            if (!payment.ChecklistValidated)
            {
                errors.Add(new ValidationError("payment_checklist_validated_required", "Finance checklist must be validated before payment reconciliation."));
            }

            if (string.IsNullOrWhiteSpace(payment.ReceiptNumber))
            {
                errors.Add(new ValidationError("receipt_number_required", "Receipt number is required before payment reconciliation."));
            }

            if (string.IsNullOrWhiteSpace(payment.InvoiceNumber))
            {
                errors.Add(new ValidationError("payment_invoice_number_required", "Invoice number is required before payment reconciliation."));
            }

            if (!string.IsNullOrWhiteSpace(payment.ReceiptNumber))
            {
                var receiptNumber = payment.ReceiptNumber.Trim();
                if (existing.Any(item =>
                    item.Id != payment.Id &&
                    !string.IsNullOrWhiteSpace(item.ReceiptNumber) &&
                    item.ReceiptNumber.Trim().Equals(receiptNumber, StringComparison.OrdinalIgnoreCase)))
                {
                    errors.Add(new ValidationError("duplicate_receipt_number", "Receipt number already exists on another payment."));
                }
            }

            if (!string.IsNullOrWhiteSpace(payment.InvoiceNumber))
            {
                var invoiceNumber = payment.InvoiceNumber.Trim();
                if (existing.Any(item =>
                    item.Id != payment.Id &&
                    !string.IsNullOrWhiteSpace(item.InvoiceNumber) &&
                    item.InvoiceNumber.Trim().Equals(invoiceNumber, StringComparison.OrdinalIgnoreCase)))
                {
                    errors.Add(new ValidationError("duplicate_payment_invoice_number", "Payment invoice number already exists on another payment."));
                }
            }

        }

        return new ValidationResult(errors);
    }

    public static ValidationResult ValidateLegacyReceivableCreate(PaymentRecord payment, Vehicle vehicle)
    {
        var errors = new List<ValidationError>();
        if (!vehicle.BossConfirmed)
        {
            errors.Add(new ValidationError("finance_vehicle_not_approved", "Admin must approve the vehicle selling price before Finance creates a receivable."));
        }

        if (payment.NettPrice != vehicle.SellingPrice)
        {
            errors.Add(new ValidationError("finance_legacy_nett_price_mismatch", "Legacy collection total must exactly match the approved vehicle selling price. Use Finance V2 for charges or controlled price adjustments."));
        }

        if (payment.InterestAdditionalCharges != 0 ||
            payment.NcdAmount != 0 ||
            payment.WindscreenCharges != 0 ||
            payment.InsurancePaidOnBehalfAmount != 0 ||
            payment.RoadTaxPaidOnBehalfAmount != 0 ||
            payment.AdvancePaidOnBehalfAmount != 0)
        {
            errors.Add(new ValidationError("finance_legacy_price_components_require_v2", "Charges, NCD, and paid-on-behalf amounts must use Finance V2."));
        }

        return new ValidationResult(errors);
    }

    public static PaymentRecord ApplyLegacyCanonicalSalesPrice(PaymentRecord payment, Vehicle vehicle) =>
        payment with { SalesPrice = vehicle.SellingPrice };

    public static ValidationResult ValidateLegacyPricingUpdate(PaymentRecord existing, PaymentRecord update)
    {
        var changed = existing.NettPrice != update.NettPrice ||
            existing.SalesPrice != update.SalesPrice ||
            existing.InterestAdditionalCharges != update.InterestAdditionalCharges ||
            existing.NcdAmount != update.NcdAmount ||
            existing.WindscreenCharges != update.WindscreenCharges ||
            existing.InsurancePaidOnBehalfAmount != update.InsurancePaidOnBehalfAmount ||
            existing.RoadTaxPaidOnBehalfAmount != update.RoadTaxPaidOnBehalfAmount ||
            existing.AdvancePaidOnBehalfAmount != update.AdvancePaidOnBehalfAmount;
        return changed
            ? new ValidationResult([new ValidationError(
                "finance_legacy_price_immutable",
                "Legacy payment financial terms cannot be changed after creation. Create controlled price adjustments through Finance V2.")])
            : new ValidationResult([]);
    }

    public static ValidationResult ValidateSettlement(SettlementReminder settlement) =>
        ValidateSettlement(settlement, []);

    public static ValidationResult ValidateSettlement(SettlementReminder settlement, IEnumerable<Owner> owners)
    {
        if (settlement.Direction == SettlementDirection.PayBank) return BankSettlementRules.Validate(settlement);
        var errors = new List<ValidationError>();
        if (SettlementRules.IsLegacy(settlement))
        {
            if (settlement.Amount <= 0)
            {
                errors.Add(new ValidationError("invalid_settlement_amount", "Settlement amount must be greater than zero."));
            }

            if (settlement.Deadline == default)
            {
                errors.Add(new ValidationError("settlement_deadline_required", "Settlement deadline is required."));
            }

            if (settlement.OwnerId is { } legacyOwnerId && !owners.Any(owner => owner.Id == legacyOwnerId))
            {
                errors.Add(new ValidationError("unknown_settlement_owner", "Settlement owner must reference an existing previous owner."));
            }

            return new ValidationResult(errors);
        }

        if (!Enum.IsDefined(typeof(SettlementDirection), settlement.Direction))
        {
            errors.Add(new ValidationError("settlement_direction_invalid", "Settlement direction is invalid."));
        }

        if (!settlement.OwnerId.HasValue)
        {
            errors.Add(new ValidationError("settlement_owner_required", "Seller settlements must reference the selected previous owner."));
        }

        if (settlement.PurchasePriceSnapshot is null || settlement.PurchasePriceSnapshot.Value < 0)
        {
            errors.Add(new ValidationError("settlement_purchase_price_snapshot_required", "Settlement must retain a non-negative purchase price snapshot."));
        }

        if (settlement.BankDebtAmount is null || settlement.BankDebtAmount.Value < 0)
        {
            errors.Add(new ValidationError("settlement_bank_debt_snapshot_required", "Settlement must retain a non-negative bank debt snapshot."));
        }

        if (settlement.Deadline == default)
        {
            errors.Add(new ValidationError("settlement_deadline_required", "Settlement deadline is required."));
        }

        if (settlement.OwnerId is { } ownerId && !owners.Any(owner => owner.Id == ownerId))
        {
            errors.Add(new ValidationError("unknown_settlement_owner", "Settlement owner must reference an existing previous owner."));
        }

        if (settlement.PurchasePriceSnapshot is { } purchasePrice && settlement.BankDebtAmount is { } bankDebt)
        {
            var calculated = SettlementRules.Create(
                new Vehicle { Id = settlement.VehicleId, OwnerId = settlement.OwnerId, PurchasePrice = purchasePrice },
                bankDebt,
                settlement.Deadline);
            if (settlement.Direction != calculated.Direction || settlement.Amount != calculated.Amount)
            {
                errors.Add(new ValidationError("settlement_calculation_mismatch", "Settlement amount and direction must match the saved purchase price and bank debt."));
            }
        }

        return new ValidationResult(errors);
    }

    public static ValidationResult ValidateDailySpend(DailySpend spend)
    {
        var errors = new List<ValidationError>();
        if (string.IsNullOrWhiteSpace(spend.Description))
        {
            errors.Add(new ValidationError("daily_spend_description_required", "Daily spend description is required."));
        }

        if (spend.Amount <= 0)
        {
            errors.Add(new ValidationError("invalid_daily_spend_amount", "Daily spend amount must be greater than zero."));
        }

        if (spend.DueDate == default)
        {
            errors.Add(new ValidationError("daily_spend_due_date_required", "Daily spend due date is required."));
        }

        return new ValidationResult(errors);
    }

    public static ValidationResult ValidateBrokerCommission(BrokerCommission commission, IEnumerable<Vehicle> vehicles)
    {
        var errors = new List<ValidationError>();
        if (commission.DueDate == DateOnly.MinValue)
        {
            errors.Add(new ValidationError("invalid_commission_due_date", "Choose a valid commission due date or leave it empty."));
        }
        if (!vehicles.Any(vehicle => vehicle.Id == commission.VehicleId))
        {
            errors.Add(new ValidationError("vehicle_not_found", "Broker commission must be linked to an existing car plate."));
        }

        if (string.IsNullOrWhiteSpace(commission.BrokerName))
        {
            errors.Add(new ValidationError("broker_name_required", "Broker name is required."));
        }

        if (commission.Amount <= 0)
        {
            errors.Add(new ValidationError("invalid_broker_commission_amount", "Broker commission amount must be greater than zero."));
        }

        if (commission.Cp58Prepared && !commission.Cp58Required)
        {
            errors.Add(new ValidationError("cp58_required_missing", "CP58 cannot be marked prepared unless CP58 is required."));
        }

        return new ValidationResult(errors);
    }

    public static ValidationResult ValidateDebtRecovery(DebtRecoveryCase debt, IEnumerable<Vehicle> vehicles, IEnumerable<Customer> customers)
    {
        var errors = new List<ValidationError>();
        if (!Enum.IsDefined(debt.Status))
        {
            errors.Add(new ValidationError("invalid_debt_status", "Debt recovery status is invalid."));
        }

        if (!vehicles.Any(vehicle => vehicle.Id == debt.VehicleId))
        {
            errors.Add(new ValidationError("vehicle_not_found", "Debt recovery case must be linked to an existing car plate."));
        }

        if (!customers.Any(customer => customer.Id == debt.CustomerId))
        {
            errors.Add(new ValidationError("customer_not_found", "Debt recovery case must be linked to an existing customer."));
        }

        if (debt.PaymentRecordId is null && debt.BalanceAmount <= 0)
        {
            errors.Add(new ValidationError("invalid_debt_balance_amount", "Debt recovery balance amount must be greater than zero."));
        }

        if (debt.FollowUpDate == default)
        {
            errors.Add(new ValidationError("debt_follow_up_date_required", "Debt recovery follow-up date is required."));
        }

        return new ValidationResult(errors);
    }

    public static ValidationResult ValidatePaymentVoucher(PaymentVoucher voucher, IEnumerable<Vehicle> vehicles)
    {
        var errors = new List<ValidationError>();
        if (!vehicles.Any(vehicle => vehicle.Id == voucher.VehicleId))
        {
            errors.Add(new ValidationError("vehicle_not_found", "Payment voucher must be linked to an existing car plate."));
        }

        if (string.IsNullOrWhiteSpace(voucher.PayeeName))
        {
            errors.Add(new ValidationError("payment_voucher_payee_required", "Payment voucher payee is required."));
        }

        if (voucher.Amount <= 0)
        {
            errors.Add(new ValidationError("invalid_payment_voucher_amount", "Payment voucher amount must be greater than zero."));
        }

        if (string.IsNullOrWhiteSpace(voucher.Purpose))
        {
            errors.Add(new ValidationError("payment_voucher_purpose_required", "Payment voucher purpose is required."));
        }

        if (voucher.IssuedDate == default)
        {
            errors.Add(new ValidationError("payment_voucher_issued_date_required", "Payment voucher issued date is required."));
        }

        if (string.IsNullOrWhiteSpace(voucher.SourceAccountCode))
        {
            errors.Add(new ValidationError("payment_voucher_source_account_required", "Payment voucher source bank or cash account is required."));
        }

        if (string.IsNullOrWhiteSpace(voucher.AccountingAccountCode))
        {
            errors.Add(new ValidationError("payment_voucher_account_required", "Payment voucher accounting account is required."));
        }

        if (voucher.PaymentMethod == DisbursementMethod.Cheque && string.IsNullOrWhiteSpace(voucher.ChequeNumber))
        {
            errors.Add(new ValidationError("payment_voucher_cheque_number_required", "Cheque number is required for cheque payments."));
        }

        if (voucher.BankChargeAmount < 0)
        {
            errors.Add(new ValidationError("invalid_payment_voucher_bank_charge", "Bank charge cannot be negative."));
        }

        if (voucher.BankChargeAmount > 0 && string.IsNullOrWhiteSpace(voucher.BankChargeAccountCode))
        {
            errors.Add(new ValidationError("payment_voucher_bank_charge_account_required", "Bank charge account is required when a bank charge is entered."));
        }

        return new ValidationResult(errors);
    }
}

public static class PaymentVoucherWorkflowRules
{
    public static ValidationResult ValidateApproval(PaymentVoucher voucher, string actor)
    {
        var errors = new List<ValidationError>();
        if (voucher.Status != PaymentVoucherStatus.Pending)
        {
            errors.Add(new ValidationError("payment_voucher_not_pending", "Only a pending payment voucher can be approved."));
        }
        if (string.Equals(voucher.CreatedBy, actor, StringComparison.Ordinal))
        {
            errors.Add(new ValidationError("payment_voucher_self_approval", "The voucher creator cannot approve the same voucher."));
        }
        return new ValidationResult(errors);
    }

    public static ValidationResult ValidatePaid(PaymentVoucher voucher, string actor, string? evidenceReference)
    {
        var errors = new List<ValidationError>();
        if (voucher.Status != PaymentVoucherStatus.Approved)
        {
            errors.Add(new ValidationError("payment_voucher_not_approved", "Only an approved payment voucher can be marked paid."));
        }
        if (string.Equals(voucher.ApprovedBy, actor, StringComparison.Ordinal))
        {
            errors.Add(new ValidationError("payment_voucher_approver_cannot_pay", "The voucher approver cannot mark the same voucher as paid."));
        }
        if (string.IsNullOrWhiteSpace(evidenceReference))
        {
            errors.Add(new ValidationError("payment_voucher_evidence_required", "Payment evidence reference is required before marking a voucher paid."));
        }
        return new ValidationResult(errors);
    }
}

public static class PriorityActionQueue
{
    public static IReadOnlyList<PriorityActionItem> Create(
        IEnumerable<string> roles,
        IEnumerable<LoanApplication> loans,
        IEnumerable<DeliverySchedule> deliveries,
        IEnumerable<SettlementReminder> settlements,
        IEnumerable<PaymentRecord> payments,
        IEnumerable<DailySpend> dailySpends,
        IEnumerable<DebtRecoveryCase> debtRecoveries,
        IEnumerable<PaymentVoucher> paymentVouchers,
        IEnumerable<RepairJob> repairs,
        IEnumerable<Lead> leads,
        IEnumerable<HrLeaveRequest> leaveRequests,
        IEnumerable<Vehicle> vehicles,
        DateOnly today,
        string? currentUserId = null,
        IEnumerable<ReminderItem>? bankInvoiceReminders = null)
    {
        var roleSet = roles.ToHashSet(StringComparer.Ordinal);
        var isBoss = roleSet.Contains("BossAdmin");
        var vehicleById = vehicles.ToDictionary(vehicle => vehicle.Id);
        var items = new List<PriorityActionItem>();
        var reminders = ReminderInbox.Create(loans, deliveries, settlements, payments, dailySpends, debtRecoveries, paymentVouchers, vehicles, today);

        void AddReminders(IEnumerable<ReminderItem> source, string target) =>
            items.AddRange(source.Select(item => new PriorityActionItem(item.Type, item.Title, target, item.DueDate, item.VehiclePlate, item.Amount, item.SourceType, item.SourceId, item.VehicleId == Guid.Empty ? null : item.VehicleId)));

        if (isBoss && bankInvoiceReminders is not null)
            AddReminders(bankInvoiceReminders, "Finance");

        if (isBoss || roleSet.Contains("Loan"))
        {
            var loanReminders = reminders.Where(item => item.Type == "LoanFollowUp");
            if (!isBoss && !string.IsNullOrWhiteSpace(currentUserId))
            {
                var loanById = loans.ToDictionary(loan => loan.Id);
                loanReminders = loanReminders.Where(item => item.SourceId is { } sourceId &&
                    loanById.TryGetValue(sourceId, out var loan) &&
                    string.Equals(loan.TakenByUserId, currentUserId, StringComparison.Ordinal));
            }
            AddReminders(loanReminders, "Loans");
        }
        if (isBoss || roleSet.Contains("Delivery")) AddReminders(reminders.Where(item => item.Type == "DeliveryPreparation"), "Delivery");
        if (isBoss || roleSet.Contains("Finance")) AddReminders(reminders.Where(item => item.Type is "SettlementDue" or "SettlementCollectionDue" or "PaymentBankFollowUp" or "PaymentStatusFollowUp" or "DailySpendDue" or "DebtRecoveryFollowUp" or "PaymentVoucherFollowUp"), "Finance");
        if (isBoss || roleSet.Contains("Finance"))
        {
            items.AddRange(deliveries
                .Where(DeliveryWorkboardRules.HasOpenInvoiceUpdateRequest)
                .Select(delivery => new PriorityActionItem(
                    "DeliveryInvoiceUpdate",
                    "Delivery requested an invoice update",
                    "Finance",
                    delivery.InvoiceUpdateRequestedAt.HasValue
                        ? BusinessClock.SingaporeDate(new DateTimeOffset(DateTime.SpecifyKind(delivery.InvoiceUpdateRequestedAt.Value, DateTimeKind.Utc)))
                        : today,
                    vehicleById.TryGetValue(delivery.VehicleId, out var vehicle)
                        ? $"{vehicle.PlateNumber}: {delivery.InvoiceUpdateRequestReason}"
                        : delivery.InvoiceUpdateRequestReason,
                    SourceType: nameof(DeliverySchedule), SourceId: delivery.Id, VehicleId: delivery.VehicleId)));
        }

        if (isBoss || roleSet.Contains("Sales"))
        {
            items.AddRange(leads.Where(lead => lead.Status == LeadStatus.New)
                .Select(lead => new PriorityActionItem("LeadFollowUp", "New enquiry needs first contact", "Leads", DateOnly.FromDateTime(lead.CreatedAt.ToUniversalTime()), lead.CustomerName, SourceType: nameof(Lead), SourceId: lead.Id, VehicleId: lead.VehicleId)));
        }

        if (isBoss || roleSet.Contains("Repair"))
        {
            items.AddRange(repairs.Where(repair => !repair.ChecklistDone)
                .Select(repair => new PriorityActionItem(
                    "RepairWorkInProgress",
                    repair.ExpectedCompletionDate is { } expected && expected < today ? "Repair work overdue" : "Repair work in progress",
                    "Repairs",
                    repair.ExpectedCompletionDate ?? DateOnly.FromDateTime(repair.CreatedAt.ToUniversalTime()),
                    vehicleById.TryGetValue(repair.VehicleId, out var vehicle) ? vehicle.PlateNumber : "Unknown",
                    SourceType: nameof(RepairJob), SourceId: repair.Id, VehicleId: repair.VehicleId)));
        }

        if (isBoss || roleSet.Contains("HrSalary"))
        {
            items.AddRange(leaveRequests.Where(request => request.Status == HrLeaveStatus.Pending)
                .Select(request => new PriorityActionItem("LeaveApproval", "Leave request awaiting decision", "HrSalary", request.StartDate, request.Type.ToString(), SourceType: nameof(HrLeaveRequest), SourceId: request.Id)));
        }

        return items.OrderBy(item => item.DueDate).ThenBy(item => item.Type).ToList();
    }
}

public static class PaymentManagementReviewRules
{
    public static PaymentRecord PrepareForCreate(PaymentRecord payment) =>
        payment with { BossChecked = false };

    public static PaymentRecord ApplyManagementReview(PaymentRecord payment) =>
        payment with { BossChecked = true };

    public static PaymentRecord PrepareForUpdate(PaymentRecord existing, PaymentRecord update) =>
        update with
        {
            BossChecked = HasMaterialChanges(existing, update) ? false : existing.BossChecked,
            CreatedAt = existing.CreatedAt
        };

    public static bool HasMaterialChanges(PaymentRecord existing, PaymentRecord update) =>
        existing.VehicleId != update.VehicleId ||
        existing.NettPrice != update.NettPrice ||
        !string.Equals(existing.ReceiptNumber?.Trim(), update.ReceiptNumber?.Trim(), StringComparison.Ordinal) ||
        !string.Equals(existing.InvoiceNumber?.Trim(), update.InvoiceNumber?.Trim(), StringComparison.Ordinal) ||
        existing.SalesPrice != update.SalesPrice ||
        existing.InterestAdditionalCharges != update.InterestAdditionalCharges ||
        existing.NcdAmount != update.NcdAmount ||
        existing.WindscreenCharges != update.WindscreenCharges ||
        existing.OutstationDeliveryDate != update.OutstationDeliveryDate ||
        !string.Equals(existing.BankName?.Trim(), update.BankName?.Trim(), StringComparison.Ordinal) ||
        existing.BankFollowUpDate != update.BankFollowUpDate ||
        existing.DocumentsPrepared != update.DocumentsPrepared ||
        existing.ChecklistValidated != update.ChecklistValidated;

    public static bool HasInvoiceRelatedChanges(PaymentRecord existing, PaymentRecord update) =>
        existing.NettPrice != update.NettPrice ||
        !string.Equals(existing.InvoiceNumber?.Trim(), update.InvoiceNumber?.Trim(), StringComparison.Ordinal) ||
        existing.SalesPrice != update.SalesPrice ||
        existing.InterestAdditionalCharges != update.InterestAdditionalCharges ||
        existing.NcdAmount != update.NcdAmount ||
        existing.WindscreenCharges != update.WindscreenCharges;

    public static ValidationResult ValidateIdentity(PaymentRecord existing, PaymentRecord update) =>
        existing.VehicleId == update.VehicleId
            ? new ValidationResult([])
            : new ValidationResult([new ValidationError(
                "payment_vehicle_locked",
                "Payment vehicle identity cannot be changed after the payment is created.")]);
}

public static class UploadPolicy
{
    public const long VehiclePhotoLimit = 5 * 1024 * 1024;
    public const long DocumentLimit = 10 * 1024 * 1024;
    public const long MultipartBodyLimit = DocumentLimit + 1024 * 1024;

    public static bool IsAllowed(FileCategory category, long byteLength) =>
        byteLength > 0 && byteLength <= LimitFor(category);

    public static ValidationResult ValidateDocumentCategory(FileCategory category) =>
        category == FileCategory.VehiclePhoto
            ? new ValidationResult([new ValidationError("invalid_document_category", "Vehicle photos must be uploaded through the photo endpoint.")])
            : new ValidationResult([]);

    public static (ValidationResult Result, string? MimeType) ValidateOcrImageContent(
        string fileName,
        string? declaredMimeType,
        ReadOnlySpan<byte> bytes)
    {
        var detectedMimeType = DetectCollectionEvidenceMimeType(bytes);
        if (detectedMimeType is not ("image/jpeg" or "image/png" or "image/webp") || !IsDecodableReceiptImage(detectedMimeType, bytes))
        {
            return (new ValidationResult([new ValidationError(
                "ocr_image_content_invalid",
                "Identity card OCR requires a valid JPEG, PNG, or WebP image.")]), null);
        }

        var normalizedDeclaredMimeType = declaredMimeType?.Split(';', 2)[0].Trim().ToLowerInvariant() switch
        {
            "image/jpg" => "image/jpeg",
            { Length: > 0 } value => value,
            _ => null
        };
        if (!string.Equals(normalizedDeclaredMimeType, detectedMimeType, StringComparison.Ordinal))
        {
            return (new ValidationResult([new ValidationError(
                "ocr_image_mime_mismatch",
                "The identity card image content does not match its declared file type.")]), null);
        }

        var extension = Path.GetExtension(fileName).ToLowerInvariant();
        var extensionMatches = detectedMimeType switch
        {
            "image/jpeg" => extension is ".jpg" or ".jpeg",
            "image/png" => extension == ".png",
            "image/webp" => extension == ".webp",
            _ => false
        };
        if (!extensionMatches)
        {
            return (new ValidationResult([new ValidationError(
                "ocr_image_extension_mismatch",
                "The identity card filename does not match its verified image type.")]), null);
        }

        return (new ValidationResult([]), detectedMimeType);
    }

    public static (ValidationResult Result, string? MimeType) ValidateCollectionEvidenceContent(
        string fileName,
        string? declaredMimeType,
        ReadOnlySpan<byte> bytes)
    {
        var detectedMimeType = DetectCollectionEvidenceMimeType(bytes);
        if (detectedMimeType is null || !IsStructurallyValidCollectionEvidence(detectedMimeType, bytes))
        {
            return (new ValidationResult([new ValidationError(
                "collection_evidence_content_invalid",
                "Collection evidence must be a valid PDF, JPEG, PNG, or WebP file.")]), null);
        }

        var normalizedDeclaredMimeType = declaredMimeType?.Split(';', 2)[0].Trim().ToLowerInvariant() switch
        {
            "image/jpg" => "image/jpeg",
            { Length: > 0 } value => value,
            _ => null
        };
        if (!string.Equals(normalizedDeclaredMimeType, detectedMimeType, StringComparison.Ordinal))
        {
            return (new ValidationResult([new ValidationError(
                "collection_evidence_mime_mismatch",
                "The uploaded evidence content does not match its declared file type.")]), null);
        }

        var extension = Path.GetExtension(fileName).ToLowerInvariant();
        var extensionMatches = detectedMimeType switch
        {
            "application/pdf" => extension == ".pdf",
            "image/jpeg" => extension is ".jpg" or ".jpeg",
            "image/png" => extension == ".png",
            "image/webp" => extension == ".webp",
            _ => false
        };
        if (!extensionMatches)
        {
            return (new ValidationResult([new ValidationError(
                "collection_evidence_extension_mismatch",
                "The uploaded evidence filename does not match its verified file type.")]), null);
        }

        return (new ValidationResult([]), detectedMimeType);
    }

    public static (ValidationResult Result, string? MimeType) ValidateVehicleIntakeVocContent(
        string fileName,
        string? declaredMimeType,
        ReadOnlySpan<byte> bytes)
    {
        var detectedMimeType = DetectCollectionEvidenceMimeType(bytes);
        if (detectedMimeType is not "application/pdf")
        {
            // Keep the existing, stricter image validation used by the new-intake OCR flow.
            return ValidateOcrImageContent(fileName, declaredMimeType, bytes);
        }

        if (bytes.Length == 0 || bytes.Length > DocumentLimit)
        {
            return (new ValidationResult([new ValidationError(
                "voc_size_invalid",
                "VOC files must be between 1 byte and 10 MB.")]), null);
        }

        var normalizedDeclaredMimeType = declaredMimeType?.Split(';', 2)[0].Trim().ToLowerInvariant();
        if (!string.Equals(normalizedDeclaredMimeType, detectedMimeType, StringComparison.Ordinal))
        {
            return (new ValidationResult([new ValidationError(
                "voc_mime_mismatch",
                "The uploaded VOC content does not match its declared file type.")]), null);
        }

        if (Path.GetExtension(fileName).ToLowerInvariant() != ".pdf")
        {
            return (new ValidationResult([new ValidationError(
                "voc_extension_mismatch",
                "The uploaded VOC filename does not match its verified PDF file type.")]), null);
        }

        return ValidateVehicleIntakeVocPdf(bytes);
    }

    public static long LimitFor(FileCategory category) =>
        category == FileCategory.VehiclePhoto ? VehiclePhotoLimit : DocumentLimit;

    private static string? DetectCollectionEvidenceMimeType(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length >= 5 && bytes[..5].SequenceEqual("%PDF-"u8)) return "application/pdf";
        if (bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF) return "image/jpeg";
        if (bytes.Length >= 8 && bytes[..8].SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A })) return "image/png";
        if (bytes.Length >= 12 && bytes[..4].SequenceEqual("RIFF"u8) && bytes.Slice(8, 4).SequenceEqual("WEBP"u8)) return "image/webp";
        return null;
    }

    private static bool IsStructurallyValidCollectionEvidence(string mimeType, ReadOnlySpan<byte> bytes) =>
        mimeType == "application/pdf" ? IsStructurallyValidPdf(bytes) : IsDecodableReceiptImage(mimeType, bytes);

    private static bool IsDecodableReceiptImage(string mimeType, ReadOnlySpan<byte> bytes)
    {
        try
        {
            using var data = SKData.CreateCopy(bytes.ToArray());
            using var codec = SKCodec.Create(data);
            if (codec is null) return false;
            SKEncodedImageFormat? expectedFormat = mimeType switch
            {
                "image/jpeg" => SKEncodedImageFormat.Jpeg,
                "image/png" => SKEncodedImageFormat.Png,
                "image/webp" => SKEncodedImageFormat.Webp,
                _ => null
            };
            var info = codec.Info;
            if (expectedFormat is null || codec.EncodedFormat != expectedFormat.Value || info.Width <= 0 || info.Height <= 0 || info.Width > 10_000 || info.Height > 10_000 || (long)info.Width * info.Height > 40_000_000)
            {
                return false;
            }

            using var bitmap = new SKBitmap(info);
            return codec.GetPixels(info, bitmap.GetPixels()) == SKCodecResult.Success;
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or OverflowException)
        {
            return false;
        }
    }

    private static bool IsStructurallyValidPdf(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < 8 || bytes.Length > DocumentLimit ||
            !bytes[..5].SequenceEqual("%PDF-"u8) || bytes[5] is < (byte)'1' or > (byte)'2' ||
            bytes[6] != (byte)'.' || bytes[7] is < (byte)'0' or > (byte)'9')
        {
            return false;
        }

        try
        {
            using var document = PdfDocument.Open(bytes.ToArray(), ParsingOptions.LenientParsingOff);
            if (document.NumberOfPages is < 1 or > 100) return false;

            for (var pageNumber = 1; pageNumber <= document.NumberOfPages; pageNumber++)
            {
                _ = document.GetPage(pageNumber);
            }

            return true;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            return false;
        }
    }

    private static (ValidationResult Result, string? MimeType) ValidateVehicleIntakeVocPdf(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < 8 || !bytes[..5].SequenceEqual("%PDF-"u8) ||
            bytes[5] is < (byte)'1' or > (byte)'2' || bytes[6] != (byte)'.' || bytes[7] is < (byte)'0' or > (byte)'9')
        {
            return (new ValidationResult([new ValidationError(
                "voc_pdf_malformed",
                "The VOC PDF is malformed or unreadable.")]), null);
        }

        try
        {
            using var document = PdfDocument.Open(bytes.ToArray(), ParsingOptions.LenientParsingOff);
            if (document.IsEncrypted)
            {
                return (new ValidationResult([new ValidationError(
                    "voc_pdf_encrypted",
                    "The VOC PDF is encrypted. Upload an unencrypted PDF instead.")]), null);
            }

            if (document.NumberOfPages == 0)
            {
                return (new ValidationResult([new ValidationError(
                    "voc_pdf_page_count_invalid",
                    "The VOC PDF must contain at least one page.")]), null);
            }

            if (document.NumberOfPages > 15)
            {
                return (new ValidationResult([new ValidationError(
                    "voc_pdf_page_limit_exceeded",
                    "The VOC PDF must not exceed 15 pages.")]), null);
            }

            for (var pageNumber = 1; pageNumber <= document.NumberOfPages; pageNumber++)
            {
                _ = document.GetPage(pageNumber);
            }

            return (new ValidationResult([]), "application/pdf");
        }
        catch (UglyToad.PdfPig.Exceptions.PdfDocumentEncryptedException)
        {
            return (new ValidationResult([new ValidationError(
                "voc_pdf_encrypted",
                "The VOC PDF is encrypted. Upload an unencrypted PDF instead.")]), null);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            return (new ValidationResult([new ValidationError(
                "voc_pdf_malformed",
                "The VOC PDF is malformed or unreadable.")]), null);
        }
    }
}

public static class UploadMetadata
{
    public static string UploaderFrom(ClaimsPrincipal principal) =>
        AuditTrail.ActorFrom(principal);
}

public static class PhotoUploadRules
{
    public static PhotoThumbnailResult CreateThumbnail(byte[] bytes)
    {
        try
        {
            using var bitmap = SKBitmap.Decode(bytes);
            if (bitmap is null)
            {
                return UnsupportedImage();
            }

            var scale = Math.Min(420d / bitmap.Width, 280d / bitmap.Height);
            scale = Math.Min(scale, 1d);
            var width = Math.Max(1, (int)Math.Round(bitmap.Width * scale));
            var height = Math.Max(1, (int)Math.Round(bitmap.Height * scale));
            using var resized = bitmap.Resize(new SKImageInfo(width, height), SKSamplingOptions.Default);
            using var image = SKImage.FromBitmap(resized ?? bitmap);
            using var encoded = image.Encode(SKEncodedImageFormat.Jpeg, 82);
            return encoded is null
                ? UnsupportedImage()
                : new PhotoThumbnailResult(true, encoded.ToArray(), null);
        }
        catch (ArgumentException)
        {
            return UnsupportedImage();
        }
        catch (InvalidOperationException)
        {
            return UnsupportedImage();
        }
    }

    private static PhotoThumbnailResult UnsupportedImage() =>
        new(false, null, new ValidationError("unsupported_image", "Vehicle photo must be a supported image file."));
}

public static class ProfitCalculator
{
    public static decimal EffectivePurchaseCost(Vehicle vehicle) => vehicle.ModifiedPurchasePrice ?? vehicle.PurchasePrice;

    public static decimal EstimatedProfit(Vehicle vehicle) =>
        EstimatedProfit(vehicle, vehicle.RefurbishmentTotal, vehicle.CommissionTotal, vehicle.OutstationPickupAllowance);

    public static decimal EstimatedProfit(Vehicle vehicle, decimal repairCost) =>
        EstimatedProfit(vehicle, repairCost, vehicle.CommissionTotal, vehicle.OutstationPickupAllowance);

    public static decimal EstimatedProfit(Vehicle vehicle, decimal repairCost, decimal commissionCost) =>
        EstimatedProfit(vehicle, repairCost, commissionCost, vehicle.OutstationPickupAllowance);

    public static decimal EstimatedProfit(Vehicle vehicle, decimal repairCost, decimal commissionCost, decimal pickupAllowanceCost) =>
        vehicle.SellingPrice + vehicle.AdditionalCharges - EffectivePurchaseCost(vehicle) - repairCost - commissionCost - pickupAllowanceCost;
}

public static class RepairRules
{
    public const decimal ApprovalThreshold = 1000m;

    public static ValidationResult Validate(RepairJob repair)
    {
        var errors = new List<ValidationError>();
        if (string.IsNullOrWhiteSpace(repair.WhatToDo))
        {
            errors.Add(new ValidationError("repair_task_required", "Repair task is required."));
        }

        if (repair.Cost < 0)
        {
            errors.Add(new ValidationError("invalid_repair_cost", "Repair cost cannot be negative."));
        }

        if (repair.StartedOn is { } startedOn && repair.ExpectedCompletionDate is { } expectedCompletionDate && expectedCompletionDate < startedOn)
        {
            errors.Add(new ValidationError("repair_completion_date_invalid", "Expected completion date cannot be before the repair start date."));
        }

        if (repair.Cost >= ApprovalThreshold && repair.ChecklistDone && repair.ApprovalStatus != RepairApprovalStatus.Approved)
        {
            errors.Add(new ValidationError("repair_approval_required", "High-cost repair must be approved before it is completed or treated as final."));
        }

        return new ValidationResult(errors);
    }

    public static bool IsCostFinal(RepairJob repair) =>
        repair.Cost < ApprovalThreshold || repair.ApprovalStatus == RepairApprovalStatus.Approved;
}

public static class VehicleRepairCosts
{
    public static IReadOnlyDictionary<Guid, decimal> ByVehicle(IEnumerable<RepairJob> repairs) =>
        repairs
            .Where(RepairRules.IsCostFinal)
            .GroupBy(repair => repair.VehicleId)
            .ToDictionary(group => group.Key, group => group.Sum(repair => repair.Cost));

    public static decimal EffectiveCost(Vehicle vehicle, IReadOnlyDictionary<Guid, decimal> costsByVehicle) =>
        costsByVehicle.TryGetValue(vehicle.Id, out var repairJobCost)
            ? repairJobCost
            : vehicle.RefurbishmentTotal;
}

public static class RepairReceiptRules
{
    public static ValidationResult Validate(ConfirmRepairReceiptRequest receipt)
    {
        if (receipt.Items is null || receipt.Items.Count == 0 || receipt.Items.Any(item => string.IsNullOrWhiteSpace(item.Description) || item.Amount < 0 || item.UnitPrice is < 0))
        {
            return new ValidationResult([new ValidationError("repair_receipt_items_invalid", "Add at least one repair receipt item with a description and non-negative amount.")]);
        }

        return new ValidationResult([]);
    }

    public static bool MatchesSavedReceipt(
        RepairReceipt saved,
        IReadOnlyList<RepairReceiptItem> savedItems,
        ConfirmRepairReceiptRequest retry)
    {
        if (saved.DocumentId != retry.DocumentId ||
            !TextMatches(saved.SupplierName, retry.SupplierName) ||
            !TextMatches(saved.InvoiceNumber, retry.InvoiceNumber) ||
            saved.TotalAmount != retry.TotalAmount ||
            retry.Items is null ||
            savedItems.Count != retry.Items.Count)
        {
            return false;
        }

        var orderedSaved = savedItems
            .OrderBy(item => item.SortOrder)
            .ThenBy(item => Normalize(item.Description), StringComparer.Ordinal)
            .ThenBy(item => Normalize(item.RepairPart), StringComparer.Ordinal)
            .ToList();
        var orderedRetry = retry.Items
            .OrderBy(item => item.SortOrder)
            .ThenBy(item => Normalize(item.Description), StringComparer.Ordinal)
            .ThenBy(item => Normalize(item.RepairPart), StringComparer.Ordinal)
            .ToList();

        return orderedSaved.Zip(orderedRetry).All(pair =>
            TextMatches(pair.First.Description, pair.Second.Description) &&
            TextMatches(pair.First.RepairPart, pair.Second.RepairPart) &&
            TextMatches(pair.First.Quantity, pair.Second.Quantity) &&
            TextMatches(pair.First.Unit, pair.Second.Unit) &&
            pair.First.UnitPrice == pair.Second.UnitPrice &&
            pair.First.Amount == pair.Second.Amount &&
            pair.First.SortOrder == pair.Second.SortOrder);
    }

    public static bool MatchesSavedCreate(
        RepairJob savedRepair,
        SupplierInvoice savedInvoice,
        RepairReceipt savedReceipt,
        IReadOnlyList<RepairReceiptItem> savedItems,
        CreateRepairWithReceiptRequest retry)
    {
        var retryRepair = RepairApprovalRules.PrepareForCreate(retry.Repair);
        return savedReceipt.RepairJobId == savedRepair.Id &&
            RepairMatches(savedRepair, retryRepair) &&
            InvoiceMatches(savedInvoice, retry.Invoice) &&
            MatchesSavedReceipt(savedReceipt, savedItems, retry.Receipt);
    }

    private static bool RepairMatches(RepairJob saved, RepairJob retry) =>
        saved.VehicleId == retry.VehicleId &&
        TextMatches(saved.RepairPart, retry.RepairPart) &&
        TextMatches(saved.WhatToDo, retry.WhatToDo) &&
        saved.Cost == retry.Cost &&
        saved.ChecklistDone == retry.ChecklistDone &&
        TextMatches(saved.AssignedTo, retry.AssignedTo) &&
        saved.StartedOn == retry.StartedOn &&
        saved.ExpectedCompletionDate == retry.ExpectedCompletionDate &&
        saved.ApprovalStatus == retry.ApprovalStatus &&
        TextMatches(saved.ApprovalNotes, retry.ApprovalNotes) &&
        TextMatches(saved.ApprovedBy, retry.ApprovedBy) &&
        saved.ApprovedAt == retry.ApprovedAt;

    private static bool InvoiceMatches(SupplierInvoice saved, SupplierInvoice retry) =>
        saved.VehicleId == retry.VehicleId &&
        saved.SupplierId == retry.SupplierId &&
        TextMatches(saved.SupplierName, retry.SupplierName) &&
        TextMatches(saved.InvoiceNumber, retry.InvoiceNumber) &&
        TextMatches(saved.PlateNumberOnInvoice, retry.PlateNumberOnInvoice) &&
        saved.InvoiceDate == retry.InvoiceDate &&
        saved.Amount == retry.Amount &&
        saved.DueDate == retry.DueDate &&
        saved.PaidAt == retry.PaidAt;

    private static bool TextMatches(string? left, string? right) =>
        string.Equals(Normalize(left), Normalize(right), StringComparison.OrdinalIgnoreCase);

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? null
            : string.Join(" ", value.Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}

public static class RepairApprovalRules
{
    public static RepairJob PrepareForCreate(RepairJob repair) =>
        repair with
        {
            ApprovalStatus = RepairApprovalStatus.Pending,
            ApprovalNotes = null,
            ApprovedBy = null,
            ApprovedAt = null
        };

    public static RepairJob PrepareForUpdate(RepairJob existing, RepairJob update)
    {
        var changed = HasMaterialChanges(existing, update);
        return update with
        {
            ApprovalStatus = changed ? RepairApprovalStatus.Pending : existing.ApprovalStatus,
            ApprovalNotes = changed ? null : existing.ApprovalNotes,
            ApprovedBy = changed ? null : existing.ApprovedBy,
            ApprovedAt = changed ? null : existing.ApprovedAt
        };
    }

    public static RepairJob Approve(RepairJob repair, RepairApprovalRequest request, ClaimsPrincipal actor) =>
        repair with
        {
            ApprovalStatus = RepairApprovalStatus.Approved,
            ApprovalNotes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim(),
            ApprovedBy = AuditTrail.ActorFrom(actor),
            ApprovedAt = DateTime.UtcNow
        };

    public static bool HasMaterialChanges(RepairJob existing, RepairJob update) =>
        existing.VehicleId != update.VehicleId ||
        !string.Equals(existing.RepairPart?.Trim(), update.RepairPart?.Trim(), StringComparison.Ordinal) ||
        !string.Equals(existing.WhatToDo?.Trim(), update.WhatToDo?.Trim(), StringComparison.Ordinal) ||
        existing.Cost != update.Cost;
}

public static class SupplierInvoiceRules
{
    public static ValidationResult Validate(SupplierInvoice incoming, IEnumerable<SupplierInvoice> existing, IEnumerable<Vehicle> vehicles)
    {
        var errors = new List<ValidationError>();
        var linkedVehicle = vehicles.FirstOrDefault(vehicle => vehicle.Id == incoming.VehicleId);
        if (linkedVehicle is null)
        {
            errors.Add(new ValidationError("vehicle_not_found", "Supplier invoice must be linked to an existing car plate."));
        }

        if (string.IsNullOrWhiteSpace(incoming.SupplierName))
        {
            errors.Add(new ValidationError("supplier_name_required", "Supplier name is required."));
        }

        if (string.IsNullOrWhiteSpace(incoming.InvoiceNumber))
        {
            errors.Add(new ValidationError("invoice_number_required", "Supplier invoice number is required."));
        }

        var supplierName = incoming.SupplierName.Trim();
        var invoiceNumber = incoming.InvoiceNumber.Trim();
        var isDuplicate = existing.Any(invoice =>
            invoice.Id != incoming.Id &&
            invoice.SupplierName.Trim().Equals(supplierName, StringComparison.OrdinalIgnoreCase) &&
            invoice.InvoiceNumber.Trim().Equals(invoiceNumber, StringComparison.OrdinalIgnoreCase));
        if (isDuplicate)
        {
            errors.Add(new ValidationError("duplicate_invoice", "Supplier invoice number already exists for this supplier."));
        }

        if (incoming.Amount <= 0)
        {
            errors.Add(new ValidationError("invalid_amount", "Supplier invoice amount must be greater than zero."));
        }

        if (decimal.Round(incoming.Amount, 2, MidpointRounding.AwayFromZero) != incoming.Amount)
        {
            errors.Add(new ValidationError("invalid_amount_precision", "Supplier invoice amount cannot have more than two decimal places."));
        }

        if (incoming.InvoiceDate is not null && incoming.DueDate is not null && incoming.DueDate < incoming.InvoiceDate)
        {
            errors.Add(new ValidationError("due_date_before_invoice_date", "Payment due date cannot be before the invoice date."));
        }

        if (incoming.InvoiceDate is not null && incoming.PaidAt is not null && incoming.PaidAt < incoming.InvoiceDate)
        {
            errors.Add(new ValidationError("paid_date_before_invoice_date", "Paid date cannot be before the invoice date."));
        }

        if (linkedVehicle is not null &&
            !string.IsNullOrWhiteSpace(incoming.PlateNumberOnInvoice) &&
            !NormalizePlate(incoming.PlateNumberOnInvoice).Equals(NormalizePlate(linkedVehicle.PlateNumber), StringComparison.OrdinalIgnoreCase))
        {
            errors.Add(new ValidationError("supplier_invoice_plate_mismatch", "Supplier invoice plate does not match the selected car plate."));
        }

        return new ValidationResult(errors);
    }

    public static IEnumerable<SupplierSummary> CreateSupplierSummaries(IEnumerable<SupplierInvoice> invoices) =>
        invoices
            .Where(invoice => !string.IsNullOrWhiteSpace(invoice.SupplierName))
            .GroupBy(invoice => invoice.SupplierName.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(group => new SupplierSummary(group.First().SupplierName.Trim(), group.Count(), group.Sum(invoice => invoice.Amount)))
            .OrderBy(item => item.SupplierName);

    public static SupplierInvoiceAgingView CreateAgingView(SupplierInvoice invoice, DateOnly today) =>
        new(
            invoice.Id,
            invoice.SupplierName,
            invoice.InvoiceNumber,
            invoice.VehicleId,
            AgingStatus(invoice, today),
            invoice.DueDate,
            invoice.PaidAt,
            invoice.Amount);

    public static SupplierInvoiceAgingStatus AgingStatus(SupplierInvoice invoice, DateOnly today)
    {
        if (invoice.PaidAt is not null) return SupplierInvoiceAgingStatus.Paid;
        if (invoice.DueDate is null) return SupplierInvoiceAgingStatus.Unmatched;
        if (invoice.DueDate < today) return SupplierInvoiceAgingStatus.Overdue;
        return invoice.DueDate.Value.DayNumber - today.DayNumber <= 7
            ? SupplierInvoiceAgingStatus.DueSoon
            : SupplierInvoiceAgingStatus.Unmatched;
    }

    private static string NormalizePlate(string value) =>
        new(value.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());
}

public static class SupplierRules
{
    public static bool IsUsableForOperations(Supplier? supplier) =>
        supplier?.Status == SupplierStatus.Active;

    public static bool IsAllowedForOperationalWrite(Supplier? supplier, Guid? incomingSupplierId, Guid? existingSupplierId = null) =>
        supplier is not null &&
        incomingSupplierId.HasValue &&
        supplier.Id == incomingSupplierId.Value &&
        (IsUsableForOperations(supplier) || incomingSupplierId == existingSupplierId);

    public static ValidationResult Validate(Supplier incoming, IEnumerable<Supplier> existing)
    {
        var errors = new List<ValidationError>();
        if (!Enum.IsDefined(incoming.Status)) errors.Add(new ValidationError("supplier_status_invalid", "Supplier status must be Active or Inactive."));
        if (string.IsNullOrWhiteSpace(incoming.CompanyName)) errors.Add(new ValidationError("supplier_company_name_required", "Supplier company name is required."));
        if (string.IsNullOrWhiteSpace(incoming.Address)) errors.Add(new ValidationError("supplier_address_required", "Supplier address is required."));
        if (string.IsNullOrWhiteSpace(incoming.Phone)) errors.Add(new ValidationError("supplier_phone_required", "Supplier phone is required."));
        if (existing.Any(item => item.Id != incoming.Id && item.CompanyName.Trim().Equals(incoming.CompanyName.Trim(), StringComparison.OrdinalIgnoreCase)))
        {
            errors.Add(new ValidationError("duplicate_supplier", "A supplier with this company name already exists."));
        }
        if (!string.IsNullOrWhiteSpace(incoming.AutoCountCreditorCode) && existing.Any(item => item.Id != incoming.Id && string.Equals(item.AutoCountCreditorCode?.Trim(), incoming.AutoCountCreditorCode.Trim(), StringComparison.OrdinalIgnoreCase)))
        {
            errors.Add(new ValidationError("duplicate_autocount_creditor_code", "This AutoCount creditor code is already assigned to another supplier."));
        }
        return new ValidationResult(errors);
    }
}

public static class DeliveryAccountingChargeRules
{
    public static ValidationResult Validate(DeliveryAccountingCharge charge, DeliverySchedule? delivery, Supplier? supplier)
    {
        var errors = new List<ValidationError>();
        if (delivery is null || delivery.VehicleId != charge.VehicleId) errors.Add(new ValidationError("delivery_charge_delivery_invalid", "Accounting charge must match an existing delivery and car plate."));
        if (charge.SupplierId.HasValue && supplier is null) errors.Add(new ValidationError("delivery_charge_supplier_not_found", "Selected supplier was not found."));
        if (string.IsNullOrWhiteSpace(charge.ProviderName)) errors.Add(new ValidationError("delivery_charge_provider_required", "Insurance or road-tax provider is required."));
        if (charge.InvoiceDate == default) errors.Add(new ValidationError("delivery_charge_invoice_date_required", "Invoice date is required."));
        if (charge.Amount <= 0) errors.Add(new ValidationError("delivery_charge_amount_invalid", "Amount must be greater than zero."));
        return new ValidationResult(errors);
    }
}

public static class FinanceCsv
{
    public static string ExportPayments(IEnumerable<PaymentRecord> payments, IEnumerable<Vehicle> vehicles)
    {
        var vehicleLookup = vehicles.ToDictionary(vehicle => vehicle.Id, vehicle => vehicle.PlateNumber);
        var rows = new List<string>
        {
            "PaymentId,CarPlate,Status,NettPrice,ReceiptNumber,InvoiceNumber,SalesPrice,InterestAdditionalCharges,NcdAmount,WindscreenCharges,OutstationDeliveryDate,BankName,BankFollowUpDate,CreatedAt"
        };

        rows.AddRange(payments
            .OrderByDescending(payment => payment.CreatedAt)
            .Select(payment => string.Join(",", new[]
            {
                Csv(payment.Id.ToString()),
                Csv(vehicleLookup.TryGetValue(payment.VehicleId, out var plate) ? plate : ""),
                Csv(payment.Status.ToString()),
                Csv(payment.NettPrice.ToString("0.00", CultureInfo.InvariantCulture)),
                Csv(payment.ReceiptNumber),
                Csv(payment.InvoiceNumber),
                Csv(payment.SalesPrice.ToString("0.00", CultureInfo.InvariantCulture)),
                Csv(payment.InterestAdditionalCharges.ToString("0.00", CultureInfo.InvariantCulture)),
                Csv(payment.NcdAmount.ToString("0.00", CultureInfo.InvariantCulture)),
                Csv(payment.WindscreenCharges.ToString("0.00", CultureInfo.InvariantCulture)),
                Csv(payment.OutstationDeliveryDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
                Csv(payment.BankName),
                Csv(payment.BankFollowUpDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
                Csv(payment.CreatedAt.ToString("O", CultureInfo.InvariantCulture))
            })));

        return string.Join(Environment.NewLine, rows) + Environment.NewLine;
    }

    private static string Csv(string? value)
    {
        var text = value ?? "";
        return text.Contains(',') || text.Contains('"') || text.Contains('\n') || text.Contains('\r')
            ? $"\"{text.Replace("\"", "\"\"", StringComparison.Ordinal)}\""
            : text;
    }
}

public static class PurchaseInvoiceRules
{
    public static ValidationResult Validate(PurchaseInvoice incoming, IEnumerable<PurchaseInvoice> existing, IEnumerable<Vehicle> vehicles)
    {
        var errors = new List<ValidationError>();
        if (!vehicles.Any(vehicle => vehicle.Id == incoming.VehicleId))
        {
            errors.Add(new ValidationError("vehicle_not_found", "Purchase invoice must be linked to an existing car plate."));
        }

        if (string.IsNullOrWhiteSpace(incoming.InvoiceNumber))
        {
            errors.Add(new ValidationError("purchase_invoice_number_required", "Purchase invoice number is required."));
        }

        var invoiceNumber = incoming.InvoiceNumber.Trim();
        var isDuplicate = existing.Any(invoice =>
            invoice.Id != incoming.Id &&
            invoice.InvoiceNumber.Trim().Equals(invoiceNumber, StringComparison.OrdinalIgnoreCase));
        if (isDuplicate)
        {
            errors.Add(new ValidationError("duplicate_purchase_invoice", "Purchase invoice number already exists."));
        }

        if (incoming.Amount <= 0)
        {
            errors.Add(new ValidationError("invalid_purchase_invoice_amount", "Purchase invoice amount must be greater than zero."));
        }

        if (incoming.InvoiceDate == default)
        {
            errors.Add(new ValidationError("purchase_invoice_date_required", "Purchase invoice date is required."));
        }

        if (incoming.Lines.Count == 0)
        {
            errors.Add(new ValidationError("purchase_invoice_lines_required", "Add at least one classified purchase invoice line."));
        }
        else
        {
            if (incoming.Lines.Any(line => string.IsNullOrWhiteSpace(line.Description) || line.Amount <= 0))
            {
                errors.Add(new ValidationError("purchase_invoice_line_invalid", "Every purchase invoice line needs a description and amount greater than zero."));
            }
            if (incoming.Lines.Sum(line => line.Amount) != incoming.Amount)
            {
                errors.Add(new ValidationError("purchase_invoice_line_total_mismatch", "Purchase invoice line amounts must equal the invoice total."));
            }
        }

        return new ValidationResult(errors);
    }
}

public static class LoanDeliveryEligibilityRules
{
    public static ValidationResult ValidateForCreate(Vehicle vehicle, IEnumerable<LoanApplication> loans)
    {
        var active = loans.Where(loan => loan.VehicleId == vehicle.Id && loan.Status is LoanStatus.Draft or LoanStatus.Pending or LoanStatus.Submitted or LoanStatus.Approved or LoanStatus.Done).ToList();
        if (vehicle.CustomerId.HasValue && active.Count == 1 && active[0].CustomerId == vehicle.CustomerId && active[0].Status == LoanStatus.Done && !(vehicle.SaleKind == "Cash" && vehicle.SaleKindCustomerId == vehicle.CustomerId)) return new ValidationResult([]);
        if (vehicle.CustomerId.HasValue && active.Count == 0 && vehicle.SaleKind == "Cash" && vehicle.SaleKindCustomerId == vehicle.CustomerId) return new ValidationResult([]);
        return new ValidationResult([new ValidationError("delivery_sale_not_ready", "Complete the buyer's loan or register the confirmed buyer's cash sale before creating delivery.")]);
    }
}

public static class SaleIdentificationRules
{
    public static (string? Kind, ValidationResult Validation) Identify(Vehicle vehicle, Guid customerId, IEnumerable<LoanApplication> loans, bool requireKnown)
    {
        var active = loans.Where(loan => loan.VehicleId == vehicle.Id && loan.Status is LoanStatus.Draft or LoanStatus.Pending or LoanStatus.Submitted or LoanStatus.Approved or LoanStatus.Done).ToList();
        var cash = vehicle.SaleKind == "Cash" && vehicle.SaleKindCustomerId == customerId;
        if (active.Count > 1 || active.Any(loan => loan.CustomerId != customerId) || (cash && active.Count > 0))
            return (null, new ValidationResult([new ValidationError("sale_identity_ambiguous", "Resolve the existing loan or cash sale before continuing.")]));
        if (cash) return ("Cash", new ValidationResult([]));
        if (active.Count == 1) return ("Financed", new ValidationResult([]));
        return requireKnown
            ? (null, new ValidationResult([new ValidationError("sale_identity_required", "Register the confirmed buyer's cash sale or create the matching loan before preparing the invoice.")]))
            : (null, new ValidationResult([]));
    }

    public static ValidationResult ValidateSigning(IEnumerable<LoanApplication> loans, Guid vehicleId, Guid customerId, DateOnly today)
    {
        var active = loans.Where(loan => loan.VehicleId == vehicleId && loan.CustomerId == customerId && loan.Status is LoanStatus.Draft or LoanStatus.Pending or LoanStatus.Submitted or LoanStatus.Approved or LoanStatus.Done).ToList();
        return active.Count == 1 && active[0].AgreementSignedAt is { } date && date != default && date <= today
            ? new ValidationResult([])
            : new ValidationResult([new ValidationError("finance_loan_signature_required", "Record the agreement signing date on the matching loan before issuing the sales invoice.")]);
    }
}

public static class LoanDocumentRules
{
    private static readonly FileCategory[] LegacyOriginalCategories =
    [
        FileCategory.StatusReceipt,
        FileCategory.Voc,
        FileCategory.ApDocument
    ];
    private static readonly FileCategory[] OriginalCategories = [FileCategory.LoanOriginalDocument];
    private static readonly FileCategory[] EditedCategories = [FileCategory.LoanEditedDocument];
    private static readonly FileCategory[] AllowedCategories = [.. LegacyOriginalCategories, .. OriginalCategories, .. EditedCategories, FileCategory.LoanDocument];

    public static bool IsLoanCategory(FileCategory category) => AllowedCategories.Contains(category);

    public static bool RequiresLinkedLoan(FileCategory category) =>
        category is FileCategory.LoanOriginalDocument or FileCategory.LoanEditedDocument or FileCategory.LoanDocument;

    public static bool CanAccessLinkedLoan(LoanApplication loan, Vehicle vehicle, ClaimsPrincipal user, string currentUserId) =>
        user.IsInRole("BossAdmin") ||
        LoanDecisionRules.CanProcess(loan, user, currentUserId) ||
        LoanDecisionRules.CanBrokerViewLoanDocument(loan, vehicle, user, currentUserId);

    // Legacy VOC/AP/status files may be shared vehicle-intake evidence when they
    // have no buyer or loan link. Once a legacy file carries buyer/case identity,
    // apply the same case privacy gate as the new explicit Loan categories.
    public static bool CanAccessDocument(
        DocumentBlob document,
        Vehicle vehicle,
        IEnumerable<LoanApplication> loans,
        ClaimsPrincipal user,
        string currentUserId)
    {
        if (!IsLoanCategory(document.Category)) return true;
        if (user.IsInRole("BossAdmin")) return true;
        if (document.LoanApplicationId is { } loanId)
        {
            var linkedLoan = loans.FirstOrDefault(loan => loan.Id == loanId);
            return linkedLoan is not null && CanAccessLinkedLoan(linkedLoan, vehicle, user, currentUserId);
        }

        // Delivery's own buyer-locked VOC remains delivery evidence, even when
        // the buyer also has a completed loan. Explicit loan links stay private.
        if (document.Category == FileCategory.Voc && document.DeliveryScheduleId.HasValue &&
            document.VehicleId == vehicle.Id && document.OwnershipType == DocumentOwnershipType.Buyer &&
            document.CustomerId.HasValue && document.CustomerId == vehicle.CustomerId && user.IsInRole("Delivery"))
            return true;

        if (document.CustomerId is null) return !RequiresLinkedLoan(document.Category);
        return loans
            .Where(loan => loan.VehicleId == vehicle.Id && loan.CustomerId == document.CustomerId)
            .Any(loan => CanAccessLinkedLoan(loan, vehicle, user, currentUserId));
    }

    public static ValidationResult ValidateUpload(LoanApplication? loan, Guid vehicleId, Guid? canonicalCustomerId, FileCategory category)
    {
        var errors = new List<ValidationError>();
        if (loan is null)
        {
            errors.Add(new("loan_document_loan_invalid", "Select an existing loan before uploading its document."));
        }
        else
        {
            if (loan.VehicleId != vehicleId) errors.Add(new("loan_document_vehicle_mismatch", "The selected loan is not linked to this vehicle."));
            if (canonicalCustomerId != loan.CustomerId) errors.Add(new("loan_document_buyer_mismatch", "The selected loan buyer is no longer the vehicle's confirmed buyer."));
        }
        if (!AllowedCategories.Contains(category)) errors.Add(new("loan_document_category_invalid", "This category is not part of the loan document checklist."));
        return new ValidationResult(errors);
    }

    public static LoanDocumentCheck CheckCompleteness(LoanApplication loan, IEnumerable<DocumentBlob> documents)
    {
        var matchingDocuments = documents.Where(document => document.VehicleId == loan.VehicleId &&
            (document.LoanApplicationId == loan.Id || (document.LoanApplicationId == null && document.CustomerId == loan.CustomerId))).ToList();
        var explicitCount = matchingDocuments.Count(document => OriginalCategories.Contains(document.Category));
        var originalCount = explicitCount + (loan.RequiresExplicitOriginal ? 0 : matchingDocuments.Count(document => LegacyOriginalCategories.Contains(document.Category)));
        var editedCount = matchingDocuments.Count(document => EditedCategories.Contains(document.Category));
        var louCount = matchingDocuments.Count(document => document.Category == FileCategory.LoanDocument);
        var missing = originalCount > 0 || louCount > 0 ? [] : OriginalCategories.ToList();
        return new LoanDocumentCheck(missing.Count == 0, missing, originalCount, editedCount, louCount, explicitCount > 0);
    }

    public static ValidationResult ValidateCompletion(LoanApplication loan, IEnumerable<DocumentBlob> documents)
    {
        if (loan.FinalSellingPrice is not > 0 || loan.DepositAmount is null || loan.ContraAmount is null ||
            loan.NcdPercentage is null || loan.WindscreenCovered is null || loan.WarrantyInsuranceSelected is null)
            return new ValidationResult([new ValidationError("loan_deal_fields_required", "Complete the final selling price, deposit, contra, NCD, windscreen and warranty insurance before marking Done.")]);
        var check = CheckCompleteness(loan, documents);
        return check.IsComplete
            ? new ValidationResult([])
            : new ValidationResult([new ValidationError(
                "loan_documents_incomplete",
                $"Loan cannot be marked done until a valid LOU or an accepted original loan document is linked to this loan: {string.Join(", ", check.MissingCategories)}.")]);
    }
}

public static class DeliveryRules
{
    public static bool IsReadyForRelease(DeliverySchedule delivery, DateOnly? releaseDate = null) =>
        delivery.DocumentsPrepared &&
        delivery.InsuranceHandled &&
        delivery.RoadTaxHandled &&
        delivery.CustomerAcknowledged &&
        delivery.FinalChecklistConfirmed &&
        ExpiredDeliveryDocuments(delivery, releaseDate).Count == 0;

    public static IReadOnlyList<string> ExpiredDeliveryDocuments(DeliverySchedule delivery, DateOnly? releaseDate = null)
    {
        var issues = new List<string>();
        var comparisonDate = releaseDate.HasValue && releaseDate.Value > delivery.ScheduledDate ? releaseDate.Value : delivery.ScheduledDate;
        AddExpiryIssue(issues, delivery.InsuranceExpiryDate, comparisonDate, "Insurance policy");
        AddExpiryIssue(issues, delivery.RoadTaxExpiryDate, comparisonDate, "Road tax");
        return issues;
    }

    public static ValidationResult Validate(DeliverySchedule delivery)
    {
        var errors = new List<ValidationError>();
        if (string.IsNullOrWhiteSpace(delivery.Pic))
        {
            errors.Add(new ValidationError("delivery_pic_required", "Delivery PIC is required."));
        }

        if (delivery.ScheduledDate == default)
        {
            errors.Add(new ValidationError("delivery_schedule_required", "Delivery schedule date is required."));
        }

        if (delivery.Status == DeliveryStatus.Cancelled && string.IsNullOrWhiteSpace(delivery.CancellationReason))
        {
            errors.Add(new ValidationError("delivery_cancellation_reason_required", "Give a cancellation reason before cancelling delivery."));
        }

        if (delivery.DeliveryType == DeliveryType.Outstation)
        {
            if (string.IsNullOrWhiteSpace(delivery.DeliveryAddress))
            {
                errors.Add(new ValidationError("outstation_delivery_address_required", "Outstation delivery requires the destination address."));
            }

            if (string.IsNullOrWhiteSpace(delivery.TransportMethod))
            {
                errors.Add(new ValidationError("outstation_transport_required", "Outstation delivery requires the transport method."));
            }
        }

        return new ValidationResult(errors);
    }

    public static ValidationResult ValidateTransition(DeliverySchedule existing, DeliverySchedule update)
    {
        if (existing.Status == DeliveryStatus.Released)
        {
            return new ValidationResult([new ValidationError("delivery_terminal_status", "Released delivery is read-only and cannot be changed.")]);
        }
        if (existing.Status == DeliveryStatus.Cancelled)
        {
            return new ValidationResult([new ValidationError("delivery_terminal_status", "Cancelled delivery cannot be changed. Create a new delivery schedule instead.")]);
        }
        if (existing.Status == update.Status) return new ValidationResult([]);

        if (update.Status == DeliveryStatus.Cancelled) return new ValidationResult([]);
        var statuses = new[]
        {
            DeliveryStatus.BookingInspection,
            DeliveryStatus.Scheduled,
            DeliveryStatus.Inspection,
            DeliveryStatus.PreparingDocuments,
            DeliveryStatus.CarPreparation,
            DeliveryStatus.ReadyForRelease,
            DeliveryStatus.Released
        };
        var existingIndex = Array.IndexOf(statuses, existing.Status);
        var updateIndex = Array.IndexOf(statuses, update.Status);
        if (updateIndex == existingIndex + 1) return new ValidationResult([]);
        if (updateIndex < existingIndex && !string.IsNullOrWhiteSpace(update.RescheduleReason)) return new ValidationResult([]);
        return new ValidationResult([new ValidationError("delivery_transition_invalid", "Move delivery one stage at a time. Give a reschedule/rework reason when moving it back.")]);
    }

    public static ValidationResult ValidateRelease(DeliverySchedule delivery)
    {
        if (delivery.Status != DeliveryStatus.Released)
        {
            return new ValidationResult([]);
        }

        var readyVersion = delivery with { Status = DeliveryStatus.ReadyForRelease };
        return IsReadyForRelease(readyVersion)
            ? new ValidationResult([])
            : new ValidationResult([new ValidationError("delivery_not_ready", DeliveryReleaseBlockedMessage)]);
    }

    private static void AddExpiryIssue(ICollection<string> issues, DateOnly? expiryDate, DateOnly scheduledDate, string label)
    {
        if (expiryDate is null)
        {
            issues.Add($"{label} expiry date missing");
            return;
        }

        if (expiryDate < scheduledDate)
        {
            issues.Add($"{label} expired before scheduled delivery");
        }
    }

    public const string DeliveryNotReadyMessage = "Delivery cannot be marked ready until documents, insurance, road tax, handover acknowledgement, and current expiry dates are complete.";
    public const string DeliveryReleaseBlockedMessage = "Delivery cannot be released until documents, insurance, road tax, handover acknowledgement, and current expiry dates are complete.";
}

public static class DeliveryDocumentRules
{
    private static readonly FileCategory[] RequiredCategories =
    [
        FileCategory.DeliveryDocument,
        FileCategory.HandoverPhoto,
        FileCategory.SignedHandover,
        FileCategory.Policy,
        FileCategory.RoadTaxReceipt
    ];

    private static readonly FileCategory[] EvidenceCategories =
    [
        FileCategory.Voc,
        ..RequiredCategories
    ];

    public static DeliveryDocumentCheck CheckCompleteness(DeliverySchedule delivery, IEnumerable<DocumentBlob> documents)
    {
        var requiredCategories = RequiredCategoriesFor(delivery);
        var deliveryDocuments = documents
            .Where(document =>
                document.VehicleId == delivery.VehicleId &&
                document.DeliveryScheduleId == delivery.Id &&
                document.CustomerId == delivery.CustomerId)
            .ToList();
        var latestEvidence = EvidenceCategories
            .Select(category =>
            {
                var document = deliveryDocuments
                    .Where(item => item.Category == category)
                    .OrderByDescending(item => item.UploadedAt)
                    .FirstOrDefault();
                return new DeliveryEvidenceItem(
                    category,
                    document is not null,
                    document?.Id,
                    document?.FileName,
                    document?.MimeType,
                    document?.Checksum,
                    document?.UploadedBy,
                    document?.UploadedAt);
            })
            .ToList();
        var latestDocumentIds = latestEvidence
            .Where(item => item.DocumentId.HasValue)
            .Select(item => item.DocumentId!.Value)
            .ToHashSet();
        var history = deliveryDocuments
            .Where(document => EvidenceCategories.Contains(document.Category) && !latestDocumentIds.Contains(document.Id))
            .OrderByDescending(document => document.UploadedAt)
            .Select(document => new DeliveryEvidenceItem(
                document.Category,
                true,
                document.Id,
                document.FileName,
                document.MimeType,
                document.Checksum,
                document.UploadedBy,
                document.UploadedAt));
        var evidence = latestEvidence.Concat(history).ToList();
        var missing = latestEvidence
            .Where(item => requiredCategories.Contains(item.Category) && !item.IsPresent)
            .Select(item => item.Category)
            .ToList();
        return new DeliveryDocumentCheck(missing.Count == 0, missing, evidence);
    }

    private static IReadOnlyList<FileCategory> RequiredCategoriesFor(DeliverySchedule delivery) =>
        delivery.RoadTaxPaidViaEAuto == true
            ? RequiredCategories.Where(category => category != FileCategory.RoadTaxReceipt).ToArray()
            : RequiredCategories;

    public static ValidationResult ValidateRoadTaxConfirmation(DeliverySchedule existing, DeliverySchedule update, IEnumerable<DocumentBlob> documents)
    {
        var confirming = update.RoadTaxHandled && (!existing.RoadTaxHandled || existing.RoadTaxPaidViaEAuto == true);
        if (!confirming || update.RoadTaxPaidViaEAuto == true) return new ValidationResult([]);
        var check = CheckCompleteness(update, documents);
        return check.MissingCategories.Contains(FileCategory.RoadTaxReceipt)
            ? new ValidationResult([new ValidationError("delivery_road_tax_receipt_required", "Upload a JPJ receipt for this delivery and buyer before confirming road tax, or select renewed via eAuto.")])
            : new ValidationResult([]);
    }

    public static ValidationResult ValidateReadyDocuments(DeliverySchedule delivery, IEnumerable<DocumentBlob> documents)
    {
        if (delivery.Status is not (DeliveryStatus.ReadyForRelease or DeliveryStatus.Released))
        {
            return new ValidationResult([]);
        }

        var check = CheckCompleteness(delivery, documents);
        return check.IsComplete
            ? new ValidationResult([])
            : new ValidationResult([new ValidationError("delivery_documents_incomplete", "Delivery requires delivery documents, handover evidence, insurance policy, and road tax uploaded for this delivery and buyer before release.")]);
    }
}

public sealed record CollectionAgeingRecord(string SourceType, Guid SourceId, Guid VehicleId, decimal Amount, DateOnly? DueDate);
public sealed record CollectionAgeingBucket(string Key, decimal Amount, int Count);
public sealed record CollectionAgeingSummary(DateOnly AsOfDate, string TimeZone, decimal TotalAmount, int TotalCount, IReadOnlyList<CollectionAgeingBucket> Buckets);
public sealed record CollectionAgeingRecords(DateOnly AsOfDate, string Bucket, decimal TotalAmount, IReadOnlyList<CollectionAgeingRecord> Records);

public static class CollectionAgeingRules
{
    public static readonly string[] BucketKeys = ["NotYetDue", "Overdue1To7", "Overdue8To30", "OverdueOver30", "UnknownDueDate"];

    public static string Bucket(DateOnly? dueDate, DateOnly asOfDate) => dueDate is null ? "UnknownDueDate"
        : (asOfDate.DayNumber - dueDate.Value.DayNumber) switch
        {
            <= 0 => "NotYetDue",
            <= 7 => "Overdue1To7",
            <= 30 => "Overdue8To30",
            _ => "OverdueOver30"
        };

    public static CollectionAgeingSummary Summarize(IReadOnlyList<CollectionAgeingRecord> records, DateOnly asOfDate) =>
        new(asOfDate, "Asia/Singapore", records.Sum(record => record.Amount), records.Count,
            BucketKeys.Select(key =>
            {
                var matching = records.Where(record => Bucket(record.DueDate, asOfDate) == key).ToArray();
                return new CollectionAgeingBucket(key, matching.Sum(record => record.Amount), matching.Length);
            }).ToArray());
}

public static class BusinessClock
{
    private static readonly TimeZoneInfo SingaporeTimeZone = FindSingaporeTimeZone();

    public static DateOnly Today() => SingaporeDate(DateTimeOffset.UtcNow);

    public static DateTime SingaporeDayStartUtc(DateOnly date) =>
        date == DateOnly.MinValue ? DateTime.SpecifyKind(DateTime.MinValue, DateTimeKind.Utc)
            : TimeZoneInfo.ConvertTimeToUtc(date.ToDateTime(TimeOnly.MinValue), SingaporeTimeZone);

    public static DateOnly SingaporeDate(DateTimeOffset instant) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, SingaporeTimeZone).DateTime);

    private static TimeZoneInfo FindSingaporeTimeZone()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById("Asia/Singapore");
        }
        catch (TimeZoneNotFoundException)
        {
            return TimeZoneInfo.FindSystemTimeZoneById("Singapore Standard Time");
        }
    }
}

public static class OcrReviewAccuracy
{
    private static readonly (string Name, Func<OcrLineItem?, string?> Value)[] LineItemFields =
    [
        ("description", item => item?.Description),
        ("quantity", item => item?.Quantity),
        ("unit", item => item?.Unit),
        ("unitPrice", item => item?.UnitPrice),
        ("amount", item => item?.Amount)
    ];

    public static OcrReviewComparison Compare(OcrExtractionResult extracted, OcrReviewedResult reviewed)
    {
        var changes = new List<OcrReviewChange>();
        var comparedFieldCount = 0;
        var correctFieldCount = 0;
        var extractedFields = new Dictionary<string, string?>(extracted.Fields, StringComparer.OrdinalIgnoreCase);
        var reviewedFields = new Dictionary<string, string?>(reviewed.Fields ?? [], StringComparer.OrdinalIgnoreCase);

        foreach (var field in extractedFields.Keys.Union(reviewedFields.Keys, StringComparer.OrdinalIgnoreCase).OrderBy(field => field, StringComparer.OrdinalIgnoreCase))
        {
            extractedFields.TryGetValue(field, out var extractedValue);
            reviewedFields.TryGetValue(field, out var reviewedValue);
            CompareValue(field, extractedValue, reviewedValue, changes, ref comparedFieldCount, ref correctFieldCount);
        }

        var extractedLines = extracted.LineItems ?? [];
        var reviewedLines = reviewed.LineItems ?? [];
        var lineCount = Math.Max(extractedLines.Count, reviewedLines.Count);
        for (var index = 0; index < lineCount; index++)
        {
            var extractedLine = index < extractedLines.Count ? extractedLines[index] : null;
            var reviewedLine = index < reviewedLines.Count ? reviewedLines[index] : null;
            foreach (var lineField in LineItemFields)
            {
                CompareValue($"lineItems[{index}].{lineField.Name}", lineField.Value(extractedLine), lineField.Value(reviewedLine), changes, ref comparedFieldCount, ref correctFieldCount);
            }
        }

        return new OcrReviewComparison(changes, comparedFieldCount, correctFieldCount);
    }

    private static void CompareValue(
        string field,
        string? extractedValue,
        string? reviewedValue,
        ICollection<OcrReviewChange> changes,
        ref int comparedFieldCount,
        ref int correctFieldCount)
    {
        if (string.IsNullOrWhiteSpace(extractedValue) && string.IsNullOrWhiteSpace(reviewedValue)) return;

        comparedFieldCount++;
        if (ValuesMatch(extractedValue, reviewedValue))
        {
            correctFieldCount++;
            return;
        }

        changes.Add(new OcrReviewChange(field, NullIfWhiteSpace(extractedValue), NullIfWhiteSpace(reviewedValue)));
    }

    private static bool ValuesMatch(string? left, string? right) =>
        string.Equals(Normalize(left), Normalize(right), StringComparison.OrdinalIgnoreCase);

    private static string Normalize(string? value) =>
        string.Join(" ", (value ?? "").Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static string? NullIfWhiteSpace(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

public static class OcrReviewRetryRules
{
    public static bool MatchesSavedReview(string? savedResultJson, string? savedNotes, OcrReviewedResult? retryResult, string? retryNotes)
    {
        if (retryResult is null || !TextMatches(savedNotes, retryNotes) || string.IsNullOrWhiteSpace(savedResultJson))
        {
            return false;
        }

        try
        {
            var savedResult = JsonSerializer.Deserialize<OcrReviewedResult>(savedResultJson);
            return savedResult is not null && FieldsMatch(savedResult.Fields, retryResult.Fields) && LinesMatch(savedResult.LineItems, retryResult.LineItems);
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static bool FieldsMatch(IReadOnlyDictionary<string, string?>? left, IReadOnlyDictionary<string, string?>? right)
    {
        if (left is null || right is null) return false;

        var canonicalLeft = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var field in left)
        {
            if (!canonicalLeft.TryAdd(Normalize(field.Key), Normalize(field.Value))) return false;
        }
        var canonicalRight = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var field in right)
        {
            if (!canonicalRight.TryAdd(Normalize(field.Key), Normalize(field.Value))) return false;
        }

        if (canonicalLeft.Count != canonicalRight.Count) return false;

        foreach (var field in canonicalLeft)
        {
            if (!canonicalRight.TryGetValue(field.Key, out var retryValue) || !TextMatches(field.Value, retryValue)) return false;
        }

        return true;
    }

    private static bool LinesMatch(IReadOnlyList<OcrLineItem>? left, IReadOnlyList<OcrLineItem>? right)
    {
        var savedLines = left ?? [];
        var retryLines = right ?? [];
        if (savedLines.Count != retryLines.Count) return false;

        return savedLines.Zip(retryLines).All(pair =>
            TextMatches(pair.First.Description, pair.Second.Description) &&
            TextMatches(pair.First.Quantity, pair.Second.Quantity) &&
            TextMatches(pair.First.UnitPrice, pair.Second.UnitPrice) &&
            TextMatches(pair.First.Amount, pair.Second.Amount) &&
            pair.First.Confidence == pair.Second.Confidence &&
            TextMatches(pair.First.RawText, pair.Second.RawText) &&
            TextMatches(pair.First.Unit, pair.Second.Unit));
    }

    private static bool TextMatches(string? left, string? right) =>
        string.Equals(Normalize(left), Normalize(right), StringComparison.OrdinalIgnoreCase);

    private static string Normalize(string? value) =>
        string.Join(" ", (value ?? "").Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}

public static class AiDocumentProcessingMetrics
{
    private const decimal CheckCarefullyConfidenceThreshold = 0.75m;

    private static readonly (string Category, string Label)[] Categories =
    [
        ("IdentityCard", "IC"),
        ("Voc", "VOC"),
        ("InvoicesAndReceipts", "Invoices & receipts"),
        ("SupportingDocuments", "Supporting documents")
    ];

    public static DashboardAiDocumentProcessing Create(
        IEnumerable<OcrJob> jobs,
        AiUsageLimitSnapshot usage,
        DateOnly? analyticsFrom = null,
        DateOnly? analyticsTo = null)
    {
        var jobList = jobs.ToList();
        var periodJobs = jobList
            .Where(job => IsInAnalyticsRange(BusinessClock.SingaporeDate(new DateTimeOffset(DateTime.SpecifyKind(job.CreatedAt, DateTimeKind.Utc))), analyticsFrom, analyticsTo))
            .ToList();
        var categories = Categories
            .Select(category => CreateCategory(category.Category, category.Label, periodJobs))
            .ToArray();
        var reviewedJobs = periodJobs.Where(IsReviewed).ToList();
        var comparedFieldCount = reviewedJobs.Sum(job => job.ComparedFieldCount);
        var correctFieldCount = reviewedJobs.Sum(job => job.CorrectFieldCount);

        return new DashboardAiDocumentProcessing(
            ScanCount: periodJobs.Count,
            AcceptedCount: periodJobs.Count(job => job.ReviewDecision == OcrReviewDecision.Accepted),
            RejectedCount: periodJobs.Count(job => job.ReviewDecision == OcrReviewDecision.Rejected),
            ReviewedCount: reviewedJobs.Count,
            ComparedFieldCount: comparedFieldCount,
            CorrectFieldCount: correctFieldCount,
            CorrectedFieldCount: comparedFieldCount - correctFieldCount,
            AccuracyPercent: AccuracyPercent(comparedFieldCount, correctFieldCount),
            LowConfidenceCount: periodJobs.Count(IsLowConfidence),
            FailedCount: periodJobs.Count(job => job.Status == OcrJobStatus.Failed),
            PendingReviewCount: jobList.Count(job => job.Status == OcrJobStatus.NeedsReview && job.ReviewDecision == OcrReviewDecision.Pending),
            UsedThisMonth: usage.UsedThisMonth,
            MonthlyRequestLimit: usage.Limit.MonthlyRequestLimit,
            RemainingThisMonth: usage.RemainingThisMonth,
            Categories: categories);
    }

    private static DashboardAiDocumentCategory CreateCategory(string category, string label, IEnumerable<OcrJob> jobs)
    {
        var categoryJobs = jobs.Where(job => CategoryFor(job.Category) == category).ToList();
        var reviewedJobs = categoryJobs.Where(IsReviewed).ToList();
        var comparedFieldCount = reviewedJobs.Sum(job => job.ComparedFieldCount);
        var correctFieldCount = reviewedJobs.Sum(job => job.CorrectFieldCount);
        return new DashboardAiDocumentCategory(
            Category: category,
            Label: label,
            ScanCount: categoryJobs.Count,
            AcceptedCount: categoryJobs.Count(job => job.ReviewDecision == OcrReviewDecision.Accepted),
            RejectedCount: categoryJobs.Count(job => job.ReviewDecision == OcrReviewDecision.Rejected),
            ReviewedCount: reviewedJobs.Count,
            ComparedFieldCount: comparedFieldCount,
            CorrectFieldCount: correctFieldCount,
            CorrectedFieldCount: comparedFieldCount - correctFieldCount,
            AccuracyPercent: AccuracyPercent(comparedFieldCount, correctFieldCount),
            LowConfidenceCount: categoryJobs.Count(IsLowConfidence),
            FailedCount: categoryJobs.Count(job => job.Status == OcrJobStatus.Failed));
    }

    private static string CategoryFor(FileCategory category) => category switch
    {
        FileCategory.IdentityCard => "IdentityCard",
        FileCategory.Voc => "Voc",
        FileCategory.PurchaseInvoice or FileCategory.RepairInvoice or FileCategory.PaymentReceipt or FileCategory.PaymentInvoice => "InvoicesAndReceipts",
        _ => "SupportingDocuments"
    };

    private static bool IsLowConfidence(OcrJob job)
    {
        if (string.IsNullOrWhiteSpace(job.ResultJson)) return false;
        try
        {
            return JsonSerializer.Deserialize<OcrExtractionResult>(job.ResultJson)?.Confidence < CheckCarefullyConfidenceThreshold;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static bool IsReviewed(OcrJob job) =>
        job.ReviewDecision == OcrReviewDecision.Reviewed ||
        job.Status == OcrJobStatus.Reviewed ||
        job.ReviewedAt is not null;

    private static decimal? AccuracyPercent(int comparedFieldCount, int correctFieldCount) =>
        comparedFieldCount == 0 ? null : Math.Round(correctFieldCount * 100m / comparedFieldCount, 1);

    private static bool IsInAnalyticsRange(DateOnly value, DateOnly? from, DateOnly? to) =>
        (from is null || value >= from) && (to is null || value <= to);
}

public static class DashboardMetrics
{
    public static DashboardSummary Create(
        IEnumerable<Vehicle> vehicles,
        IEnumerable<LoanApplication> loans,
        IEnumerable<DeliverySchedule> deliveries,
        IEnumerable<PaymentRecord> payments,
        IEnumerable<SettlementReminder> settlements,
        IEnumerable<RepairJob> repairs,
        IEnumerable<SupplierInvoice> supplierInvoices,
        IEnumerable<BrokerCommission> brokerCommissions,
        IEnumerable<PaymentVoucher> paymentVouchers,
        IEnumerable<DailySpend> dailySpends,
        IEnumerable<DebtRecoveryCase> debtRecoveries,
        IEnumerable<Lead> leads,
        DateOnly today,
        DateOnly? analyticsFrom = null,
        DateOnly? analyticsTo = null,
        IEnumerable<CollectionTransaction>? collections = null)
    {
        var vehicleList = vehicles.ToList();
        var loanList = loans.ToList();
        var deliveryList = deliveries.ToList();
        var paymentList = payments.ToList();
        var collectionsByPayment = (collections ?? [])
            .GroupBy(collection => collection.PaymentRecordId)
            .ToDictionary(group => group.Key, group => (IReadOnlyList<CollectionTransaction>)group.ToList());
        var settlementList = settlements.ToList();
        var repairList = repairs.ToList();
        var supplierInvoiceList = supplierInvoices.ToList();
        // Pending sales claims are not approved costs and must not change
        // dashboard profit or other financial projections.
        var brokerCommissionList = brokerCommissions.Where(BrokerCommissionClaimRules.IsFinanciallyEffective).ToList();
        var paymentVoucherList = paymentVouchers.ToList();
        var dailySpendList = dailySpends.ToList();
        var debtRecoveryList = debtRecoveries.ToList();
        var leadList = leads.ToList();
        var vehicleById = vehicleList.ToDictionary(vehicle => vehicle.Id);
        var analyticsLeadList = leadList.Where(lead => IsInAnalyticsRange(LeadDate(lead), analyticsFrom, analyticsTo)).ToList();
        var analyticsRepairList = repairList.Where(repair => IsInAnalyticsRange(RepairDate(repair), analyticsFrom, analyticsTo)).ToList();
        var analyticsSoldVehicles = vehicleList
            .Where(vehicle => vehicle.Status == VehicleStatus.Sold && !IsDashboardSmokeTestVehicle(vehicle))
            .Where(vehicle => analyticsFrom is null && analyticsTo is null || SoldDate(vehicle) is { } soldDate && IsInAnalyticsRange(soldDate, analyticsFrom, analyticsTo))
            .ToList();
        var trendStart = new DateOnly((analyticsFrom ?? today.AddMonths(-5)).Year, (analyticsFrom ?? today.AddMonths(-5)).Month, 1);
        var trendEnd = new DateOnly((analyticsTo ?? today).Year, (analyticsTo ?? today).Month, 1);
        var trendMonths = Enumerable.Range(0, ((trendEnd.Year - trendStart.Year) * 12) + trendEnd.Month - trendStart.Month + 1)
            .Select(offset => trendStart.AddMonths(offset))
            .ToArray();
        var supplierSpendTop = supplierInvoiceList
            .Where(invoice => !string.IsNullOrWhiteSpace(invoice.SupplierName))
            .GroupBy(invoice => invoice.SupplierName.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(group => new DashboardAmountSlice(group.First().SupplierName.Trim(), group.Sum(invoice => invoice.Amount)))
            .OrderByDescending(item => item.Amount)
            .ThenBy(item => item.Label)
            .Take(5)
            .ToArray();
        var topSupplier = supplierSpendTop.FirstOrDefault()?.Label ?? "-";
        var repairCostsByVehicle = VehicleRepairCosts.ByVehicle(repairList);
        var topEnquiredVehicles = analyticsLeadList
            .Where(lead => vehicleById.ContainsKey(lead.VehicleId))
            .GroupBy(lead => lead.VehicleId)
            .Select(group => new DashboardCountSlice(VehicleLabel(vehicleById[group.Key]), group.Count()))
            .OrderByDescending(item => item.Count)
            .ThenBy(item => item.Label)
            .Take(5)
            .ToArray();
        var topSellingModels = analyticsSoldVehicles
            .GroupBy(VehicleModelLabel, StringComparer.OrdinalIgnoreCase)
            .Select(group => new DashboardCountSlice(group.Key, group.Count()))
            .OrderByDescending(item => item.Count)
            .ThenBy(item => item.Label)
            .Take(5)
            .ToArray();
        var leadTrend = trendMonths
            .Select(month => new DashboardCountSlice(
                month.ToString("MMM yy", CultureInfo.InvariantCulture),
                analyticsLeadList.Count(lead => LeadDate(lead) >= month && LeadDate(lead) < month.AddMonths(1))))
            .ToArray();
        var leadsAwaitingFirstResponse = analyticsLeadList.Count(lead =>
            lead.Status == LeadStatus.New && lead.CreatedAt <= DateTime.UtcNow.AddHours(-24));
        var repairWorkInProgress = repairList
            .Where(repair => !repair.ChecklistDone && vehicleById.ContainsKey(repair.VehicleId))
            .GroupBy(repair => repair.VehicleId)
            .Select(group => new DashboardCountSlice(VehicleLabel(vehicleById[group.Key]), group.Count()))
            .OrderByDescending(item => item.Count)
            .ThenBy(item => item.Label)
            .Take(5)
            .ToArray();
        var commissionsByVehicle = brokerCommissionList
            .GroupBy(commission => commission.VehicleId)
            .ToDictionary(group => group.Key, group => group.Sum(commission => commission.Amount));
        var pickupAllowancesByVehicle = paymentVoucherList
            .GroupBy(voucher => voucher.VehicleId)
            .ToDictionary(group => group.Key, group => group.Sum(voucher => voucher.Amount));

        decimal EffectiveRepairCost(Vehicle vehicle) =>
            VehicleRepairCosts.EffectiveCost(vehicle, repairCostsByVehicle);

        decimal EffectiveCommissionCost(Vehicle vehicle) =>
            commissionsByVehicle.TryGetValue(vehicle.Id, out var commissionCost)
                ? commissionCost
                : vehicle.CommissionTotal;

        decimal EffectivePickupAllowanceCost(Vehicle vehicle) =>
            pickupAllowancesByVehicle.TryGetValue(vehicle.Id, out var pickupAllowanceCost)
                ? pickupAllowanceCost
                : vehicle.OutstationPickupAllowance;

        var unsoldVehicles = vehicleList.Where(vehicle => vehicle.Status != VehicleStatus.Sold).ToList();
        var repairCostByVehicle = unsoldVehicles
            .Select(vehicle => new DashboardAmountSlice(VehicleLabel(vehicle), EffectiveRepairCost(vehicle)))
            .Where(item => item.Amount > 0)
            .OrderByDescending(item => item.Amount)
            .ThenBy(item => item.Label)
            .Take(5)
            .ToArray();
        var finalRepairCostsInPeriod = analyticsRepairList
            .Where(RepairRules.IsCostFinal)
            .GroupBy(repair => repair.VehicleId)
            .ToDictionary(group => group.Key, group => group.Sum(repair => repair.Cost));
        var refurbishmentHighestCostVehicles = finalRepairCostsInPeriod
            .Where(item => vehicleById.ContainsKey(item.Key))
            .Select(item => new DashboardAmountSlice(VehicleLabel(vehicleById[item.Key]), item.Value))
            .OrderByDescending(item => item.Amount)
            .ThenBy(item => item.Label)
            .Take(5)
            .ToArray();
        var refurbishmentFinalRepairSpend = finalRepairCostsInPeriod.Values.Sum();
        var refurbishment = new DashboardRefurbishmentSummary(
            FinalRepairSpend: refurbishmentFinalRepairSpend,
            VehicleCount: finalRepairCostsInPeriod.Count,
            AverageSpendPerVehicle: finalRepairCostsInPeriod.Count == 0 ? 0m : decimal.Round(refurbishmentFinalRepairSpend / finalRepairCostsInPeriod.Count, 2),
            WorkInProgressCount: analyticsRepairList.Count(repair => !repair.ChecklistDone),
            OverdueWorkCount: analyticsRepairList.Count(repair => !repair.ChecklistDone && repair.ExpectedCompletionDate is { } expectedCompletion && expectedCompletion < today),
            HighestCostVehicles: refurbishmentHighestCostVehicles);

        var agingBuckets = new[]
        {
            new DashboardAgingBucket("0-30", unsoldVehicles.Count(vehicle => AgeInDays(vehicle, today) <= 30)),
            new DashboardAgingBucket("31-60", unsoldVehicles.Count(vehicle => AgeInDays(vehicle, today) is > 30 and <= 60)),
            new DashboardAgingBucket("61+", unsoldVehicles.Count(vehicle => AgeInDays(vehicle, today) > 60))
        };

        var totalProfit = unsoldVehicles.Sum(vehicle => ProfitCalculator.EstimatedProfit(vehicle, EffectiveRepairCost(vehicle), EffectiveCommissionCost(vehicle), EffectivePickupAllowanceCost(vehicle)));
        var realisedProfit = vehicleList.Where(vehicle => vehicle.Status == VehicleStatus.Sold).Sum(vehicle => ProfitCalculator.EstimatedProfit(vehicle, EffectiveRepairCost(vehicle), EffectiveCommissionCost(vehicle), EffectivePickupAllowanceCost(vehicle)));
        var actualProfit = analyticsSoldVehicles.Sum(vehicle => ProfitCalculator.EstimatedProfit(vehicle, EffectiveRepairCost(vehicle), EffectiveCommissionCost(vehicle), EffectivePickupAllowanceCost(vehicle)));
        var monthlyProfitTrend = trendMonths
            .Select(month =>
            {
                var soldVehicles = analyticsSoldVehicles.Where(vehicle => SoldMonth(vehicle) == month).ToArray();
                var stockIntroduced = vehicleList.Where(vehicle => vehicle.Status != VehicleStatus.Sold && IsInAnalyticsRange(vehicle.IntakeDate, analyticsFrom, analyticsTo) && vehicle.IntakeDate >= month && vehicle.IntakeDate < month.AddMonths(1));
                return new DashboardProfitTrendSlice(
                    month.ToString("MMM yy", CultureInfo.InvariantCulture),
                    stockIntroduced.Sum(vehicle => ProfitCalculator.EstimatedProfit(vehicle, EffectiveRepairCost(vehicle), EffectiveCommissionCost(vehicle), EffectivePickupAllowanceCost(vehicle))),
                    soldVehicles.Sum(vehicle => ProfitCalculator.EstimatedProfit(vehicle, EffectiveRepairCost(vehicle), EffectiveCommissionCost(vehicle), EffectivePickupAllowanceCost(vehicle))),
                    soldVehicles.Length);
            })
            .ToArray();
        var outstandingPayment = paymentList.Sum(payment => payment.FinanceWorkflowVersion == 2
            ? FinanceV2Rules.Balance(payment, collectionsByPayment.GetValueOrDefault(payment.Id) ?? [])
            : payment.Status != PaymentStatus.Reconciled ? payment.NettPrice : 0m);
        var representedReceivables = paymentList.Where(payment => payment.FinanceWorkflowVersion == 2).Select(payment => payment.Id).ToHashSet();
        var openDebtRecovery = debtRecoveryList.Where(debt => debt.Status is (DebtRecoveryStatus.Open or DebtRecoveryStatus.FollowedUp) &&
            (debt.PaymentRecordId is not { } paymentId || !representedReceivables.Contains(paymentId))).Sum(debt => debt.BalanceAmount);
        var dueSettlements = settlementList
            .Where(settlement => ReminderRules.IsSettlementDue(settlement, today) && SettlementRules.IsPayable(settlement))
            .ToArray();
        var settlementDue = dueSettlements.Length;
        var settlementDueAmount = dueSettlements.Sum(settlement => settlement.Amount);
        var reminderItems = ReminderInbox.Create(
            loanList,
            deliveryList,
            settlementList,
            paymentList,
            dailySpendList,
            debtRecoveryList,
            paymentVoucherList,
            vehicleList,
            today);
        var stockStatusMix = Enum.GetValues<VehicleStatus>()
            .Select(status => new DashboardCountSlice(status.ToString(), vehicleList.Count(vehicle => vehicle.Status == status)))
            .ToArray();
        var stockOwnerMix = Enum.GetValues<StockOwner>()
            .Select(owner => new DashboardCountSlice(owner.ToString(), vehicleList.Count(vehicle => vehicle.StockOwner == owner)))
            .ToArray();
        var moneyRiskBreakdown = new[]
        {
            new DashboardAmountSlice("Outstanding Payment", outstandingPayment),
            new DashboardAmountSlice("Unpaid Settlement", settlementList.Where(settlement => !settlement.IsPaid && SettlementRules.IsPayable(settlement)).Sum(settlement => settlement.Amount)),
            new DashboardAmountSlice("Open Debt Recovery", openDebtRecovery),
            new DashboardAmountSlice("Unpaid Daily Spend", dailySpendList.Where(spend => !spend.IsPaid).Sum(spend => spend.Amount)),
            new DashboardAmountSlice("Open Payment Voucher", paymentVoucherList.Where(voucher => voucher.Status != PaymentVoucherStatus.Paid).Sum(voucher => voucher.Amount))
        };
        var workflowBlockers = new DashboardWorkflowBlockers(
            ByType: reminderItems
                .GroupBy(reminder => reminder.Type)
                .Select(group => new DashboardCountSlice(group.Key, group.Count()))
                .OrderByDescending(item => item.Count)
                .ThenBy(item => item.Label)
                .ToArray(),
            DueBuckets:
            [
                new DashboardCountSlice("Overdue", ReminderInbox.Filter(reminderItems, null, "Overdue", today).Count),
                new DashboardCountSlice("DueToday", ReminderInbox.Filter(reminderItems, null, "DueToday", today).Count),
                new DashboardCountSlice("DueSoon", ReminderInbox.Filter(reminderItems, null, "DueSoon", today).Count),
                new DashboardCountSlice("Upcoming", ReminderInbox.Filter(reminderItems, null, "Upcoming", today).Count)
            ]);
        var salesStages = Enum.GetValues<LeadStatus>()
            .Select(status => new DashboardCountSlice(status.ToString(), analyticsLeadList.Count(lead => lead.Status == status)))
            .ToArray();
        var salesFunnel = new DashboardSalesFunnel(
            salesStages,
            analyticsLeadList.Count == 0 ? 0m : decimal.Round(analyticsLeadList.Count(lead => lead.Status == LeadStatus.Closed) * 100m / analyticsLeadList.Count, 1));
        var totalRevenue = unsoldVehicles.Sum(vehicle => vehicle.SellingPrice + vehicle.AdditionalCharges);
        var purchaseCost = unsoldVehicles.Sum(ProfitCalculator.EffectivePurchaseCost);
        var repairCost = unsoldVehicles.Sum(EffectiveRepairCost);
        var commissionCost = unsoldVehicles.Sum(EffectiveCommissionCost);
        var pickupAllowanceCost = unsoldVehicles.Sum(EffectivePickupAllowanceCost);
        var profitBreakdown = new[]
        {
            new DashboardAmountSlice("Selling + Charges", totalRevenue),
            new DashboardAmountSlice("Purchase Cost", purchaseCost),
            new DashboardAmountSlice("Repair Cost", repairCost),
            new DashboardAmountSlice("Commission", commissionCost),
            new DashboardAmountSlice("Pickup Allowance", pickupAllowanceCost),
            new DashboardAmountSlice("Estimated Profit", totalProfit)
        };

        return new DashboardSummary(
            TotalStock: unsoldVehicles.Count,
            PurchaseCost: purchaseCost,
            PendingLoan: loanList.Count(loan => loan.Status is LoanStatus.Pending or LoanStatus.Submitted),
            OutstandingPayment: outstandingPayment,
            SettlementDue: settlementDue,
            RepairCost: repairCost,
            EstimatedProfit: totalProfit,
            TotalProfit: totalProfit,
            VehicleAging: agingBuckets.First(bucket => bucket.Label == "61+").Count,
            AgingBuckets: agingBuckets,
            TopSupplier: topSupplier,
            SalesPerformance: leadList.Count(lead => lead.Status == LeadStatus.Closed),
            StockStatusMix: stockStatusMix,
            StockOwnerMix: stockOwnerMix,
            MoneyRiskBreakdown: moneyRiskBreakdown,
            WorkflowBlockers: workflowBlockers,
            SalesFunnel: salesFunnel,
            TopEnquiredVehicles: topEnquiredVehicles,
            RepairCostByVehicle: repairCostByVehicle,
            TopSellingModels: topSellingModels,
            LeadTrend: leadTrend,
            LeadsAwaitingFirstResponse: leadsAwaitingFirstResponse,
            RepairWorkInProgress: repairWorkInProgress,
            RealisedProfit: realisedProfit,
            MonthlyProfitTrend: monthlyProfitTrend,
            ProfitBreakdown: profitBreakdown,
            SupplierSpendTop: supplierSpendTop,
            TotalSales: analyticsSoldVehicles.Count,
            ActualProfit: actualProfit,
            OutstandingCollection: outstandingPayment + openDebtRecovery,
            SettlementDueAmount: settlementDueAmount,
            Refurbishment: refurbishment);
    }

    private static string VehicleLabel(Vehicle vehicle) => $"{vehicle.PlateNumber} · {VehicleModelLabel(vehicle)}";

    private static bool IsDashboardSmokeTestVehicle(Vehicle vehicle) =>
        string.Equals(vehicle.Make, "Smoke", StringComparison.OrdinalIgnoreCase)
        || vehicle.Model.StartsWith("Workflow", StringComparison.OrdinalIgnoreCase);

    private static string VehicleModelLabel(Vehicle vehicle) => $"{vehicle.Make.Trim()} {vehicle.Model.Trim()}".Trim();

    private static DateOnly LeadDate(Lead lead)
    {
        var createdAtUtc = lead.CreatedAt.Kind switch
        {
            DateTimeKind.Utc => lead.CreatedAt,
            DateTimeKind.Local => lead.CreatedAt.ToUniversalTime(),
            _ => DateTime.SpecifyKind(lead.CreatedAt, DateTimeKind.Utc)
        };
        return BusinessClock.SingaporeDate(new DateTimeOffset(createdAtUtc));
    }

    private static bool IsInAnalyticsRange(DateOnly value, DateOnly? from, DateOnly? to) =>
        (!from.HasValue || value >= from.Value) && (!to.HasValue || value <= to.Value);

    private static DateOnly RepairDate(RepairJob repair) => SingaporeDate(repair.CreatedAt);

    private static DateOnly? SoldDate(Vehicle vehicle) => vehicle.SoldAt is { } soldAt
        ? SingaporeDate(soldAt)
        : null;

    private static DateOnly? SoldMonth(Vehicle vehicle) => SoldDate(vehicle) is { } soldDate
        ? new DateOnly(soldDate.Year, soldDate.Month, 1)
        : null;

    private static DateOnly SingaporeDate(DateTime value)
    {
        var utcValue = value.Kind switch
        {
            DateTimeKind.Utc => value,
            DateTimeKind.Local => value.ToUniversalTime(),
            _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
        };
        return BusinessClock.SingaporeDate(new DateTimeOffset(utcValue));
    }

    private static int AgeInDays(Vehicle vehicle, DateOnly today) => Math.Max(0, today.DayNumber - vehicle.IntakeDate.DayNumber);
}

public static class HrAttendanceAnalytics
{
    public static HrAttendanceDashboardDay BuildDay(
        DateOnly date,
        DateOnly today,
        DateTime nowUtc,
        IReadOnlyList<HrAttendanceRecord> attendance,
        IReadOnlyList<HrWorkSchedule> schedules,
        IReadOnlyList<HrLeaveRequest> approvedLeaves,
        IReadOnlyList<HrBusinessTrip> approvedTrips,
        IReadOnlyDictionary<string, string> staffNames)
    {
        var staffIds = attendance.Where(item => item.AttendanceDate == date).Select(item => item.StaffUserId)
            .Concat(schedules.Where(item => item.AttendanceDate == date).Select(item => item.StaffUserId))
            .Concat(approvedLeaves.Where(item => Covers(item, date)).Select(item => item.StaffUserId))
            .Concat(approvedTrips.Where(item => item.StartDate <= date && item.EndDate >= date).Select(item => item.StaffUserId))
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        var people = staffIds.Select(staffUserId =>
        {
            var sessions = attendance.Where(item => item.AttendanceDate == date && item.StaffUserId == staffUserId).ToArray();
            var schedule = schedules.FirstOrDefault(item => item.AttendanceDate == date && item.StaffUserId == staffUserId);
            var fullDayLeave = approvedLeaves.Any(item => item.StaffUserId == staffUserId && CoversFullDay(item, date));
            var outstation = approvedTrips.Any(item => item.StaffUserId == staffUserId && item.StartDate <= date && item.EndDate >= date)
                || sessions.Any(item => item.VerificationMethod == HrAttendanceVerificationMethod.Outstation);
            var checkedIn = sessions.Any(item => item.CheckInAt.HasValue);
            var checkedOut = sessions.Any(item => item.CheckOutAt.HasValue);
            var needsReview = schedule is not null
                && date <= today
                && !checkedIn
                && !fullDayLeave
                && !outstation
                && (date < today || schedule.StartAt <= nowUtc);

            return new HrAttendanceDashboardPerson(
                staffUserId,
                staffNames.GetValueOrDefault(staffUserId, "Staff"),
                checkedIn,
                checkedOut,
                fullDayLeave,
                outstation,
                needsReview,
                sessions.Where(item => item.CheckInAt.HasValue).Min(item => item.CheckInAt),
                sessions.Where(item => item.CheckOutAt.HasValue).Max(item => item.CheckOutAt),
                schedule?.StartAt,
                schedule?.EndAt,
                sessions.OrderBy(item => item.CheckInAt).Select(item => (HrAttendanceVerificationMethod?)item.VerificationMethod).FirstOrDefault());
        }).OrderBy(item => item.StaffDisplayName, StringComparer.OrdinalIgnoreCase).ToArray();

        return new HrAttendanceDashboardDay(
            date,
            people.Count(item => item.CheckedIn),
            people.Count(item => item.FullDayLeave),
            people.Count(item => item.Outstation),
            people.Count(item => item.NeedsCheckInReview),
            people);
    }

    private static bool Covers(HrLeaveRequest leave, DateOnly date) =>
        leave.Status == HrLeaveStatus.Approved && leave.StartDate <= date && leave.EndDate >= date;

    private static bool CoversFullDay(HrLeaveRequest leave, DateOnly date) =>
        Covers(leave, date)
        && (date > leave.StartDate || leave.StartSession == "AM")
        && (date < leave.EndDate || leave.EndSession == "PM");
}

public static class HrWorkflowRules
{
    public static DateOnly LocalDate(DateTime utc) => DateOnly.FromDateTime(utc.AddHours(8));
    public static bool CanReviewPayroll(ClaimsPrincipal user) => DepartmentAccess.IsHrManager(user) || user.IsInRole("Finance");
    public static bool IsLocked(HrPayslip slip) => slip.Status is HrPayslipStatus.PendingFinance or HrPayslipStatus.PendingBoss or HrPayslipStatus.Published;
    public static decimal StatutoryDeductions(HrPayslip slip) => (slip.EmployeeEpf ?? 0) + (slip.EmployeeSocso ?? 0) + (slip.EmployeeEis ?? 0) + (slip.Pcb ?? 0);
    public static string? ValidateTimes(DateOnly date, DateTime start, DateTime? end, DateTime now) =>
        start.Kind != DateTimeKind.Utc || (end is not null && end.Value.Kind != DateTimeKind.Utc) ? "Use UTC timestamps for attendance times." :
        LocalDate(start) != date ? "The attendance date must match the Malaysian check-in date." :
        start > now || (end is not null && (end.Value <= start || end.Value - start > TimeSpan.FromHours(24))) ? "Attendance cannot be recorded in the future, and end time must follow start time within 24 hours." :
        end is not null && end.Value > now ? "Attendance cannot be recorded in the future." : null;

    public static string CorrectionPendingMessage(DateOnly date) => $"Manual attendance correction needs review: {date:yyyy-MM-dd}";
    public static string CorrectionDecisionMessage(DateOnly date, HrCorrectionStatus status) => $"Manual attendance correction {(status == HrCorrectionStatus.Approved ? "approved" : "rejected")}: {date:yyyy-MM-dd}";
    public static int LateMinutes(DateTime now, string category) => category == "Broker" ? 0 :
        Math.Max(0, (int)(now.AddHours(8).TimeOfDay - (category == "GeneralWorker" ? new TimeSpan(9, 0, 0) : new TimeSpan(9, 30, 0))).TotalMinutes);
    public static bool IsLateCheckIn(DateTime now) => LateMinutes(now, "OfficeAdmin") > 30;
    public static DateTime ScheduledFinish(DateOnly date) => DateTime.SpecifyKind(date.ToDateTime(new TimeOnly(10, 0)), DateTimeKind.Utc);
    public static DateTime ScheduledFinish(DateOnly date, string category) => date.ToDateTime(new TimeOnly(10, category == "GeneralWorker" ? 0 : 30), DateTimeKind.Utc);
    public static bool IsEarlyCheckOut(HrAttendanceRecord record, DateTime now) => now < (record.ScheduledEndAt ?? ScheduledFinish(record.AttendanceDate, record.EmploymentCategory ?? "OfficeAdmin")).AddMinutes(-15);
    public static string? ValidateLateCheckIn(DateTime now, string? reason) =>
        IsLateCheckIn(now) && string.IsNullOrWhiteSpace(reason) ? "Enter a reason for late check-in." : null;
    public static string? ValidateEarlyCheckOut(HrAttendanceRecord record, DateTime now, HrCheckOutRequest? request) =>
        IsEarlyCheckOut(record, now) && (request?.ConfirmEarly != true || string.IsNullOrWhiteSpace(request.Reason))
            ? "You are leaving more than 15 minutes before your scheduled finish. Confirm early check-out and enter a reason." : null;
    public static string? ValidateStatutory(HrStatutoryInput input)
    {
        decimal?[] amounts = [input.EmployeeEpf, input.EmployerEpf, input.EmployeeSocso, input.EmployerSocso, input.EmployeeEis, input.EmployerEis, input.Pcb];
        if (amounts.Any(amount => amount is null || amount < 0 || decimal.Round(amount.Value, 2) != amount))
            return "Enter all seven statutory amounts to two decimal places, including an explicit zero where applicable.";
        return string.IsNullOrWhiteSpace(input.Reference) ? "Record the calculation source and payroll month, including a reason for any exemption." : null;
    }
    public static HrPayslip WithBonus(HrPayslip slip, decimal amount) => slip with
    {
        Bonus = amount,
        GrossPay = slip.GrossPay - slip.Bonus + amount,
        NetPay = slip.NetPay - slip.Bonus + amount
    };

    public static HrPayslip ApplyStatutory(HrPayslip slip, HrStatutoryInput input, string actor) => slip with
    {
        EmployeeEpf = input.EmployeeEpf, EmployerEpf = input.EmployerEpf,
        EmployeeSocso = input.EmployeeSocso, EmployerSocso = input.EmployerSocso,
        EmployeeEis = input.EmployeeEis, EmployerEis = input.EmployerEis, Pcb = input.Pcb,
        StatutoryReference = input.Reference.Trim(), PreparedBy = actor,
        NetPay = slip.GrossPay - slip.UnpaidLeaveDeduction - slip.WorkerDayDeduction - slip.ManualDeductions
            - input.EmployeeEpf!.Value - input.EmployeeSocso!.Value - input.EmployeeEis!.Value - input.Pcb!.Value,
        Version = slip.Version + 1
    };
    public static string? ValidateDecision(HrPayslip slip, HrPayrollDecision decision, ClaimsPrincipal user, string actor)
    {
        if (slip.Version != decision.Version) return "Payroll has changed. Refresh before reviewing.";
        if (decision.Action == "Submit")
        {
            if (!DepartmentAccess.IsHrManager(user) || slip.Status != HrPayslipStatus.Draft) return "Only HR can submit a draft payroll.";
            if (ValidateStatutory(new(slip.Version, slip.EmployeeEpf, slip.EmployerEpf, slip.EmployeeSocso, slip.EmployerSocso, slip.EmployeeEis, slip.EmployerEis, slip.Pcb, slip.StatutoryReference ?? "")) is { } error) return error;
            return slip.NetPay < 0 ? "Resolve negative net pay before submission." : null;
        }
        if (decision.Action == "FinanceApprove")
            return !user.IsInRole("Finance") || slip.Status != HrPayslipStatus.PendingFinance || actor == slip.PreparedBy || actor == slip.SubmittedBy || actor == slip.StaffUserId
                ? "A separate Finance reviewer must approve this payroll." : null;
        if (decision.Action == "BossApprove")
            return !user.IsInRole("BossAdmin") || slip.Status != HrPayslipStatus.PendingBoss || actor == slip.PreparedBy || actor == slip.SubmittedBy || actor == slip.FinanceApprovedBy || actor == slip.StaffUserId
                ? "A separate Boss reviewer must give final approval." : null;
        if (decision.Action == "Return")
            return string.IsNullOrWhiteSpace(decision.Notes) || !(slip.Status == HrPayslipStatus.PendingFinance && user.IsInRole("Finance") || slip.Status == HrPayslipStatus.PendingBoss && user.IsInRole("BossAdmin"))
                ? "The current reviewer must provide a reason to return payroll to HR." : null;
        return "Unknown payroll action.";
    }
    public static HrPayslip Decide(HrPayslip slip, HrPayrollDecision decision, string actor, DateTime now) => decision.Action switch
    {
        "Submit" => slip with { Status = HrPayslipStatus.PendingFinance, SubmittedBy = actor, SubmittedAt = now, Version = slip.Version + 1, ReviewNotes = null },
        "FinanceApprove" => slip with { Status = HrPayslipStatus.PendingBoss, FinanceApprovedBy = actor, FinanceApprovedAt = now, Version = slip.Version + 1 },
        "BossApprove" => slip with { Status = HrPayslipStatus.Published, BossApprovedBy = actor, BossApprovedAt = now, Version = slip.Version + 1 },
        "Return" => slip with { Status = HrPayslipStatus.Draft, SubmittedBy = null, SubmittedAt = null, FinanceApprovedBy = null, FinanceApprovedAt = null, BossApprovedBy = null, BossApprovedAt = null, ReviewNotes = decision.Notes, Version = slip.Version + 1 },
        _ => throw new InvalidOperationException("Validate the payroll action before applying it.")
    };
}
