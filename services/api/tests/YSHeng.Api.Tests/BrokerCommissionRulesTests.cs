using YSHeng.Api.Domain;
using YSHeng.Api.Features;
using Xunit;

namespace YSHeng.Api.Tests;

public sealed class BrokerCommissionRulesTests
{
    [Fact]
    public void MonthlyRestDayCalculation_KeepsUnknownSeparateFromConfirmedZero()
    {
        var unknown = BrokerMonthlyCompensation.CalculateWithRestDays(3, null);
        var confirmedZero = BrokerMonthlyCompensation.CalculateWithRestDays(3, 0);

        Assert.False(unknown.RestDaysConfirmed);
        Assert.Null(unknown.RestDayDeduction);
        Assert.Null(unknown.NetBasicSalary);
        Assert.True(confirmedZero.RestDaysConfirmed);
        Assert.Equal(0m, confirmedZero.RestDayDeduction);
        Assert.Equal(1700m, confirmedZero.NetBasicSalary);
    }

    [Theory]
    [InlineData(3, 1, 0, 1700, 50, 1650)]
    [InlineData(5, 2, 500, 1700, 100, 1600)]
    [InlineData(8, 40, 1000, 1700, 1700, 0)]
    [InlineData(2, 40, 0, 0, 0, 0)]
    public void MonthlyRestDayCalculation_DeductsOnlyFromEligibleBasicSalary(int soldCount, int restDays, decimal targetBonus, decimal basicSalary, decimal deduction, decimal netBasicSalary)
    {
        var result = BrokerMonthlyCompensation.CalculateWithRestDays(soldCount, restDays);

        Assert.Equal(basicSalary, result.BasicSalary);
        Assert.Equal(targetBonus, result.TargetBonus);
        Assert.Equal(restDays, result.ConfirmedRestDays);
        Assert.Equal(deduction, result.RestDayDeduction);
        Assert.Equal(netBasicSalary, result.NetBasicSalary);
    }

    [Fact]
    public void MonthlyRestDayCalculation_RejectsNegativeConfirmedDays()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => BrokerMonthlyCompensation.CalculateWithRestDays(3, -1));
    }

    [Theory]
    [InlineData(BrokerGrade.Senior, 50_000, 52_000, 1_000, 1_000, 2_000)]
    [InlineData(BrokerGrade.Senior, 40_000, 41_000, 800, 500, 1_300)]
    [InlineData(BrokerGrade.Senior, 30_000, 31_000, 600, 500, 1_100)]
    [InlineData(BrokerGrade.Senior, 29_999, 30_999, 400, 500, 900)]
    [InlineData(BrokerGrade.Senior, 29_999.99, 29_999.99, 400, 0, 400)]
    [InlineData(BrokerGrade.Senior, 39_999.99, 39_999.99, 600, 0, 600)]
    [InlineData(BrokerGrade.Senior, 49_999.99, 49_999.99, 800, 0, 800)]
    [InlineData(BrokerGrade.Junior, 40_000, 41_000, 600, 500, 1_100)]
    [InlineData(BrokerGrade.Junior, 30_000, 31_000, 500, 500, 1_000)]
    [InlineData(BrokerGrade.Junior, 29_999, 30_999, 400, 500, 900)]
    [InlineData(BrokerGrade.Junior, 29_999.99, 29_999.99, 400, 0, 400)]
    [InlineData(BrokerGrade.Junior, 39_999.99, 39_999.99, 500, 0, 500)]
    [InlineData(BrokerGrade.SuperJunior, 50_000, 51_000, 400, 300, 700)]
    [InlineData(BrokerGrade.Senior, 50_001, 50_002.01, 1_000, 0.51, 1_000.51)]
    public void CalculatesPerCarBaseAndPositiveMarkup(BrokerGrade grade, decimal bossPrice, decimal actualPrice, decimal baseCommission, decimal markupCommission, decimal total)
    {
        var estimate = BrokerCommissionRules.Calculate(grade, bossPrice, actualPrice);

        Assert.Equal(grade, estimate.Grade);
        Assert.Equal(actualPrice - bossPrice, estimate.MarkupAmount);
        Assert.Equal(baseCommission, estimate.BaseCommission);
        Assert.Equal(markupCommission, estimate.MarkupCommission);
        Assert.Equal(total, estimate.Total);
    }

    [Fact]
    public void UnknownGradeAndMissingPricesDoNotSuggestZeroPayout()
    {
        var unknown = BrokerCommissionRules.Calculate(null, 50_000m, 52_000m);
        var missingActual = BrokerCommissionRules.Calculate(BrokerGrade.Senior, 50_001m, null);
        var missingBoss = BrokerCommissionRules.Calculate(BrokerGrade.Senior, null, 52_000m);
        var zeroBoss = BrokerCommissionRules.Calculate(BrokerGrade.Senior, 0m, 52_000m);
        var zeroActual = BrokerCommissionRules.Calculate(BrokerGrade.Senior, 50_000m, 0m);
        var noMarkup = BrokerCommissionRules.Calculate(BrokerGrade.Junior, 50_000m, 49_000m);

        Assert.Equal(2_000m, unknown.MarkupAmount);
        Assert.Null(unknown.BaseCommission);
        Assert.Null(unknown.MarkupCommission);
        Assert.Null(unknown.Total);
        Assert.Equal(1_000m, missingActual.BaseCommission);
        Assert.Null(missingActual.MarkupAmount);
        Assert.Null(missingActual.MarkupCommission);
        Assert.Null(missingActual.Total);
        Assert.Null(missingBoss.MarkupAmount);
        Assert.Null(missingBoss.BaseCommission);
        Assert.Null(missingBoss.Total);
        Assert.Null(zeroBoss.MarkupAmount);
        Assert.Null(zeroBoss.BaseCommission);
        Assert.Null(zeroBoss.Total);
        Assert.Null(zeroActual.MarkupAmount);
        Assert.Null(zeroActual.MarkupCommission);
        Assert.Null(zeroActual.Total);
        Assert.Equal(0m, noMarkup.MarkupAmount);
        Assert.Equal(0m, noMarkup.MarkupCommission);
        Assert.Equal(600m, noMarkup.Total);
    }

    [Fact]
    public void RestDayReview_ClassifiesAttendanceAndApprovedExclusionsWithoutInferringMissingDays()
    {
        var expected = new[] { new DateOnly(2026, 11, 2), new DateOnly(2026, 11, 3), new DateOnly(2026, 11, 4), new DateOnly(2026, 11, 5) };
        var attendance = new[] { new HrAttendanceRecord { AttendanceDate = expected[0], CheckInAt = DateTime.UtcNow, CheckOutAt = DateTime.UtcNow.AddHours(8) } };
        var leaves = new[] { new HrLeaveRequest { StartDate = expected[1], EndDate = expected[1], Status = HrLeaveStatus.Approved } };
        var trips = new[] { new HrBusinessTrip { StartDate = expected[2], EndDate = expected[2], Status = HrBusinessTripStatus.Approved } };
        var corrections = new[] { new HrAttendanceCorrection { AttendanceDate = expected[3], Status = HrCorrectionStatus.Approved } };

        var (details, quality) = BrokerRestDayRules.BuildDetails(expected, attendance, leaves, trips, corrections);

        Assert.Equal(BrokerRestDayDataQuality.ReadyForReview, quality);
        Assert.Equal(new[] { "Worked", "ApprovedLeave", "ApprovedTrip", "ApprovedCorrection" }, details.Select(item => item.Classification));
        Assert.DoesNotContain(details, item => item.Classification == "CandidateRestDay");
        Assert.Equal("A check-in and check-out were recorded; this day is not a rest day.", details[0].Explanation);
    }

    [Fact]
    public void RestDayReview_PendingEvidenceRequiresReview()
    {
        var (details, quality) = BrokerRestDayRules.BuildDetails(
            new[] { new DateOnly(2026, 11, 2) }, [], [], [], [], hasPendingRecords: true);

        Assert.Equal(BrokerRestDayDataQuality.Incomplete, quality);
        Assert.Single(details);
        Assert.Equal("CandidateRestDay", details[0].Classification);
    }

    [Fact]
    public void RestDayReview_OnePunchNeedsCorrectionAndIsNotDeducted()
    {
        var date = new DateOnly(2026, 11, 3);
        var (details, quality) = BrokerRestDayRules.BuildDetails(
            new[] { date }, new[] { new HrAttendanceRecord { AttendanceDate = date, CheckInAt = DateTime.UtcNow } }, [], [], []);

        Assert.Equal(BrokerRestDayDataQuality.Incomplete, quality);
        Assert.Equal("NeedsCorrection", Assert.Single(details).Classification);
        Assert.True(details[0].Excluded);
    }
}
