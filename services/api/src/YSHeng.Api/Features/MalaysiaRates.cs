namespace YSHeng.Api.Features;

/// <summary>
/// Standard rates for Malaysian employees under 60, eligible for EIS, SOCSO category one,
/// and participating in LINDUNG 24 Jam phase one. Callers must establish eligibility,
/// contribution wage bases, and the applicable payroll period before using these rates.
/// </summary>
public static class MalaysiaRates
{
    private readonly record struct Band(decimal Upper, decimal EmployerSocso, decimal EmployeeSocso, decimal Eis);

    // PERKESO employer circular 2/2026, appendix 1, first category and phase one.
    // SOCSO amounts include the employee's LINDUNG 24 Jam contribution.
    // https://www.perkeso.gov.my/images/arahan/290426-PEKELILING%20MAJIKAN%20BIL.%2002-2026%20-%20PERLUASAN%20PERLINDUNGAN%20SKIM%20LINDUNG%2024%20JAM.pdf
    // EIS Act 800 second schedule; wage ceiling RM6,000 from October 2024.
    // https://www.perkeso.gov.my/images/dokumen/risalah/2025-BOOKLET_PERKESO_BI.pdf
    private static readonly Band[] Bands =
    [
        new(30m, 0.4m, 0.3m, 0.05m),
        new(50m, 0.7m, 0.5m, 0.1m),
        new(70m, 1.1m, 0.8m, 0.15m),
        new(100m, 1.5m, 1.05m, 0.2m),
        new(140m, 2.1m, 1.5m, 0.25m),
        new(200m, 2.95m, 2.1m, 0.35m),
        new(300m, 4.35m, 3.1m, 0.5m),
        new(400m, 6.15m, 4.4m, 0.7m),
        new(500m, 7.85m, 5.6m, 0.9m),
        new(600m, 9.65m, 6.9m, 1.1m),
        new(700m, 11.35m, 8.1m, 1.3m),
        new(800m, 13.15m, 9.4m, 1.5m),
        new(900m, 14.85m, 10.6m, 1.7m),
        new(1000m, 16.65m, 11.9m, 1.9m),
        new(1100m, 18.35m, 13.1m, 2.1m),
        new(1200m, 20.15m, 14.4m, 2.3m),
        new(1300m, 21.85m, 15.6m, 2.5m),
        new(1400m, 23.65m, 16.9m, 2.7m),
        new(1500m, 25.35m, 18.1m, 2.9m),
        new(1600m, 27.15m, 19.4m, 3.1m),
        new(1700m, 28.85m, 20.6m, 3.3m),
        new(1800m, 30.65m, 21.9m, 3.5m),
        new(1900m, 32.35m, 23.1m, 3.7m),
        new(2000m, 34.15m, 24.4m, 3.9m),
        new(2100m, 35.85m, 25.6m, 4.1m),
        new(2200m, 37.65m, 26.9m, 4.3m),
        new(2300m, 39.35m, 28.1m, 4.5m),
        new(2400m, 41.15m, 29.4m, 4.7m),
        new(2500m, 42.85m, 30.6m, 4.9m),
        new(2600m, 44.65m, 31.9m, 5.1m),
        new(2700m, 46.35m, 33.1m, 5.3m),
        new(2800m, 48.15m, 34.4m, 5.5m),
        new(2900m, 49.85m, 35.6m, 5.7m),
        new(3000m, 51.65m, 36.9m, 5.9m),
        new(3100m, 53.35m, 38.1m, 6.1m),
        new(3200m, 55.15m, 39.4m, 6.3m),
        new(3300m, 56.85m, 40.6m, 6.5m),
        new(3400m, 58.65m, 41.9m, 6.7m),
        new(3500m, 60.35m, 43.1m, 6.9m),
        new(3600m, 62.15m, 44.4m, 7.1m),
        new(3700m, 63.85m, 45.6m, 7.3m),
        new(3800m, 65.65m, 46.9m, 7.5m),
        new(3900m, 67.35m, 48.1m, 7.7m),
        new(4000m, 69.15m, 49.4m, 7.9m),
        new(4100m, 70.85m, 50.6m, 8.1m),
        new(4200m, 72.65m, 51.9m, 8.3m),
        new(4300m, 74.35m, 53.1m, 8.5m),
        new(4400m, 76.15m, 54.4m, 8.7m),
        new(4500m, 77.85m, 55.6m, 8.9m),
        new(4600m, 79.65m, 56.9m, 9.1m),
        new(4700m, 81.35m, 58.1m, 9.3m),
        new(4800m, 83.15m, 59.4m, 9.5m),
        new(4900m, 84.85m, 60.6m, 9.7m),
        new(5000m, 86.65m, 61.9m, 9.9m),
        new(5100m, 88.35m, 63.1m, 10.1m),
        new(5200m, 90.15m, 64.4m, 10.3m),
        new(5300m, 91.85m, 65.6m, 10.5m),
        new(5400m, 93.65m, 66.9m, 10.7m),
        new(5500m, 95.35m, 68.1m, 10.9m),
        new(5600m, 97.15m, 69.4m, 11.1m),
        new(5700m, 98.85m, 70.6m, 11.3m),
        new(5800m, 100.65m, 71.9m, 11.5m),
        new(5900m, 102.35m, 73.1m, 11.7m),
        new(6000m, 104.15m, 74.4m, 11.9m),
        new(decimal.MaxValue, 104.15m, 74.4m, 11.9m),
    ];

    /// <summary>
    /// Looks up contributions using separately determined EPF and SOCSO/EIS wage bases.
    /// Supported inputs are nonnegative amounts with at most two decimal places.
    /// This schedule is applicable from June 2026 to May 2028, subject to legislative changes.
    /// </summary>
    public static (decimal EmployeeEpf, decimal EmployerEpf, decimal EmployeeSocso,
        decimal EmployerSocso, decimal EmployeeEis, decimal EmployerEis) Lookup(decimal epfWages, decimal socsoWages)
    {
        ValidateWages(epfWages, nameof(epfWages));
        ValidateWages(socsoWages, nameof(socsoWages));

        // KWSP Third Schedule, Part A, effective October 2025.
        // https://www.kwsp.gov.my/documents/d/guest/third_schedule_from_-1-october-2025
        var epfBase = epfWages <= 10m ? 0m : epfWages <= 5000m
            ? decimal.Ceiling(epfWages / 20m) * 20m
            : epfWages <= 20000m ? decimal.Ceiling(epfWages / 100m) * 100m : epfWages;
        var employerEpf = decimal.Ceiling(epfBase * (epfWages <= 5000m ? 0.13m : 0.12m));
        var employeeEpf = decimal.Ceiling(epfBase * 0.11m);

        if (socsoWages == 0m)
            return (employeeEpf, employerEpf, 0m, 0m, 0m, 0m);
        var band = Bands.First(row => socsoWages <= row.Upper);
        return (employeeEpf, employerEpf, band.EmployeeSocso, band.EmployerSocso, band.Eis, band.Eis);
    }

    private static void ValidateWages(decimal wages, string name)
    {
        if (wages < 0m || decimal.Round(wages, 2) != wages)
            throw new ArgumentOutOfRangeException(name, "Wages must be nonnegative and rounded to sen.");
    }
}
