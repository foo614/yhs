using YSHeng.Api.Features;
using Xunit;

namespace YSHeng.Api.Tests;

public sealed class MalaysiaRatesTests
{
    [Theory]
    [InlineData(0, 0, 0, 0, 0, 0, 0)]
    [InlineData(10, 0, 0, 0.30, 0.40, 0.05, 0.05)]
    [InlineData(10.01, 3, 3, 0.30, 0.40, 0.05, 0.05)]
    [InlineData(1700, 187, 221, 20.60, 28.85, 3.30, 3.30)]
    [InlineData(2400, 264, 312, 29.40, 41.15, 4.70, 4.70)]
    [InlineData(2400.01, 267, 315, 30.60, 42.85, 4.90, 4.90)]
    [InlineData(2500, 275, 325, 30.60, 42.85, 4.90, 4.90)]
    [InlineData(2500.01, 278, 328, 31.90, 44.65, 5.10, 5.10)]
    [InlineData(5000, 550, 650, 61.90, 86.65, 9.90, 9.90)]
    [InlineData(5000.01, 561, 612, 63.10, 88.35, 10.10, 10.10)]
    [InlineData(6000, 660, 720, 74.40, 104.15, 11.90, 11.90)]
    [InlineData(6000.01, 671, 732, 74.40, 104.15, 11.90, 11.90)]
    [InlineData(20000.01, 2201, 2401, 74.40, 104.15, 11.90, 11.90)]
    public void Official_schedules_apply_salary_bands(
        double salaryValue, double employeeEpf, double employerEpf, double employeeSocso,
        double employerSocso, double employeeEis, double employerEis)
    {
        var salary = (decimal)salaryValue;
        var actual = MalaysiaRates.Lookup(salary, salary);
        Assert.Equal(((decimal)employeeEpf, (decimal)employerEpf, (decimal)employeeSocso,
            (decimal)employerSocso, (decimal)employeeEis, (decimal)employerEis), actual);
    }

    [Fact]
    public void Separate_contribution_bases_are_respected()
    {
        var actual = MalaysiaRates.Lookup(2500m, 2400m);
        Assert.Equal((275m, 325m, 29.40m, 41.15m, 4.70m, 4.70m), actual);
    }

    [Theory]
    [InlineData(-0.01, 0)]
    [InlineData(0, -0.01)]
    [InlineData(1.001, 0)]
    [InlineData(0, 1.001)]
    public void Rejects_invalid_wage_amounts(double epf, double socso) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => MalaysiaRates.Lookup((decimal)epf, (decimal)socso));
}
