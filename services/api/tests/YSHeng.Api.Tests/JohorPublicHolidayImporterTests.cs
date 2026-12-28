using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using System.Net;
using YSHeng.Api.Domain;
using YSHeng.Api.Features;
using YSHeng.Api.Data;
using Xunit;

namespace YSHeng.Api.Tests;

public sealed class JohorPublicHolidayImporterTests
{
    [Fact]
    public void Parser_accepts_named_current_year_table_and_derives_sunday_replacements()
    {
        var html = Page(2027, Verified2027Rows());
        var document = JohorPublicHolidayParser.Parse(html, 2027, JohorPublicHolidayImporter.SourceUrlForYear(2027)!);
        var imported = JohorPublicHolidayImportRules.ExpandSubstitutes(document.Holidays);

        Assert.Equal(18, document.Holidays.Count);
        Assert.Equal(22, imported.Count);
        Assert.Contains(document.Holidays, item => item.Name == "Hari Thaipusam" && item.Date == new DateOnly(2027, 1, 22));
        Assert.Equal(new[] { new DateOnly(2027, 2, 9), new DateOnly(2027, 6, 8), new DateOnly(2027, 7, 12), new DateOnly(2027, 8, 16) }, imported.Where(item => item.IsSubstitute).Select(item => item.Date));
        Assert.DoesNotContain(imported, item => item.Date == new DateOnly(2027, 1, 1));
        var holidayDates = imported.Select(item => item.Date);
        var jan21 = new DateOnly(2027, 1, 21);
        var jan22 = new DateOnly(2027, 1, 22);
        var feb9 = new DateOnly(2027, 2, 9);
        Assert.Equal(1m, HrRules.CalculateLeaveDays(jan21, jan22, "AM", "PM", [jan21, jan22], holidayDates));
        Assert.Equal(0m, HrRules.CalculateLeaveDays(feb9, feb9, "AM", "PM", [feb9], holidayDates));
    }

    [Fact]
    public void Parser_rejects_wrong_year_empty_partial_and_duplicate_source_data()
    {
        var rows = Enumerable.Range(1, 10).Select(index => ($"Holiday {index}", $"{index:00}/01/2026")).ToArray();
        Assert.Throws<FormatException>(() => JohorPublicHolidayParser.Parse(Page(2026, rows), 2027, JohorPublicHolidayImporter.SourceUrlForYear(2027)!));
        Assert.Throws<FormatException>(() => JohorPublicHolidayParser.Parse(Page(2027, rows[..9]), 2027, JohorPublicHolidayImporter.SourceUrlForYear(2027)!));

        var source2027 = JohorPublicHolidayImporter.SourceUrlForYear(2027)!;
        var verified2027 = Page(2027, Verified2027Rows());
        Assert.Throws<FormatException>(() => JohorPublicHolidayParser.Parse(Page(2027, Verified2027Rows()[..17]), 2027, source2027));
        Assert.Throws<FormatException>(() => JohorPublicHolidayParser.Parse(verified2027.Replace("22/01/2027", "22/02/2027"), 2027, source2027));
        Assert.Throws<FormatException>(() => JohorPublicHolidayParser.Parse("<html><title>Please verify your browser</title></html>", 2027, source2027));

        var duplicate = rows[..9].Append(("Duplicate", "01/01/2026")).ToArray();
        Assert.Throws<FormatException>(() => JohorPublicHolidayParser.Parse(Page(2026, duplicate), 2026, JohorPublicHolidayImporter.SourceUrlForYear(2026)!));
    }

    [Fact]
    public void Import_rules_preserve_manual_rows_and_retry_failed_runs_daily_then_recheck_success_weekly()
    {
        var manual = new HrPublicHoliday { CreatedBy = "boss-1", UpdatedBy = "boss-1" };
        var managed = new HrPublicHoliday { CreatedBy = "system", UpdatedBy = "system" };
        var now = new DateTime(2026, 11, 19, 12, 0, 0, DateTimeKind.Utc);
        var failed = new HrPublicHolidayImportStatus { Status = "Failed", NextAttemptAt = now.AddHours(1) };
        var succeeded = new HrPublicHolidayImportStatus { Status = "Succeeded", NextAttemptAt = now.AddDays(7) };

        Assert.False(JohorPublicHolidayImportRules.CanAutoUpdate(manual));
        Assert.True(JohorPublicHolidayImportRules.CanAutoUpdate(managed));
        Assert.False(JohorPublicHolidayImportRules.IsDue(failed, now));
        Assert.True(JohorPublicHolidayImportRules.IsDue(failed, now.AddDays(1)));
        Assert.False(JohorPublicHolidayImportRules.IsDue(succeeded, now.AddDays(6)));
        Assert.True(JohorPublicHolidayImportRules.IsDue(succeeded, now.AddDays(7)));
    }

    [Fact]
    public void Leave_calculation_input_is_bounded_and_safe_at_date_range_edges()
    {
        Assert.False(HrRules.ValidateLeaveCalculationInput(new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 2), "NOPE", "PM").IsValid);
        Assert.False(HrRules.ValidateLeaveCalculationInput(new DateOnly(2026, 1, 1), new DateOnly(2027, 1, 3), "AM", "PM").IsValid);
        Assert.True(HrRules.ValidateLeaveCalculationInput(new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 2), "AM", "PM").IsValid);
        var days = HrRules.CalculateLeaveDays(DateOnly.MaxValue, DateOnly.MaxValue, "AM", "PM", [], []);
        Assert.Equal(1m, days);
    }

    [Theory]
    [InlineData(2026)]
    [InlineData(2027)]
    public async Task Live_official_johor_page_matches_verified_shape_when_enabled(int year)
    {
        if (Environment.GetEnvironmentVariable("JOHOR_LIVE_IMPORT_TEST") != "1") return;
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("YSHeng-HR-Holiday-Importer-Test/1.0");
        var sourceUrl = JohorPublicHolidayImporter.SourceUrlForYear(year)!;
        var html = await client.GetStringAsync(sourceUrl);
        var document = JohorPublicHolidayParser.Parse(html, year, sourceUrl);
        Assert.Equal(18, document.Holidays.Count);
        Assert.Equal($"Cuti Umum Johor {year}", document.SourceTitle);
    }

    [PostgresFact]
    public async Task Postgres_import_is_idempotent_preserves_manual_rows_and_records_failure()
    {
        var config = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("WHATSAPP_TEST_POSTGRES")) { Pooling = false };
        Assert.Contains(config.Host, new[] { "127.0.0.1", "localhost" });
        Assert.Equal("whatsapp_ci", config.Database);
        var database = "johor_holiday_check_" + Guid.NewGuid().ToString("N");
        await using var admin = new NpgsqlConnection(config.ConnectionString);
        await admin.OpenAsync();
        await using (var create = new NpgsqlCommand($"CREATE DATABASE \"{database}\"", admin)) await create.ExecuteNonQueryAsync();
        config.Database = database;
        var options = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(config.ConnectionString).Options;
        try
        {
            await using (var setup = new AppDbContext(options))
            {
                await setup.Database.EnsureCreatedAsync();
                await setup.Database.ExecuteSqlRawAsync("ALTER TABLE \"HrPublicHolidayImportStatuses\" DROP COLUMN IF EXISTS \"LastAttemptId\";");
                await SeedData.EnsureHrSchemaAsync(setup);
                await SeedData.EnsureHrSchemaAsync(setup);
                var existing = await setup.HrPublicHolidays.SingleAsync(item => item.Date == new DateOnly(2026, 2, 1) && !item.IsSubstitute);
                setup.Entry(existing).CurrentValues.SetValues(existing with
                {
                    Name = "Boss override", SourceTitle = "Boss notice", SourceUrl = "https://example.invalid/manual",
                    CreatedBy = "boss-1", UpdatedBy = "boss-1"
                });
                await setup.SaveChangesAsync();
            }

            var beforeRollover = new FixedTimeProvider(new DateTimeOffset(2026, 12, 31, 15, 59, 0, TimeSpan.Zero));
            using var successClient = new HttpClient(new StubHttpHandler(Page(2026, Verified2026Rows()), HttpStatusCode.OK, JohorPublicHolidayImporter.SourceUrlForYear(2026)));
            await using (var db = new AppDbContext(options))
            {
                var importer = new JohorPublicHolidayImporter(db, successClient, NullLogger<JohorPublicHolidayImporter>.Instance, beforeRollover);
                var result = await importer.RunIfDueAsync(default);
                Assert.NotNull(result);
                Assert.Equal("Succeeded", result.Status);
                Assert.Equal(1, result.SkippedManualCount);
                Assert.Equal(22, await db.HrPublicHolidays.CountAsync());
                var manual = await db.HrPublicHolidays.SingleAsync(item => item.Date == new DateOnly(2026, 2, 1) && !item.IsSubstitute);
                Assert.Equal("Boss override", manual.Name);

                var status = await db.HrPublicHolidayImportStatuses.SingleAsync();
                db.Entry(status).CurrentValues.SetValues(status with { NextAttemptAt = beforeRollover.GetUtcNow().UtcDateTime.AddMinutes(-1) });
                await db.SaveChangesAsync();
                result = await importer.RunIfDueAsync(default);
                Assert.Equal("Succeeded", result?.Status);
                Assert.Equal(22, await db.HrPublicHolidays.CountAsync());
            }

            using var failureClient = new HttpClient(new StubHttpHandler("", HttpStatusCode.ServiceUnavailable));
            await using (var db = new AppDbContext(options))
            {
                var status = await db.HrPublicHolidayImportStatuses.SingleAsync();
                db.Entry(status).CurrentValues.SetValues(status with { NextAttemptAt = beforeRollover.GetUtcNow().UtcDateTime.AddMinutes(-1) });
                await db.SaveChangesAsync();
                var importer = new JohorPublicHolidayImporter(db, failureClient, NullLogger<JohorPublicHolidayImporter>.Instance, beforeRollover);
                var result = await importer.RunIfDueAsync(default);
                Assert.Equal("Failed", result?.Status);
                Assert.Equal(22, await db.HrPublicHolidays.CountAsync());
            }

            // The first MYT tick in 2027 must claim a separate status, request the 2027 notice and preserve existing data.
            var afterRollover = new FixedTimeProvider(new DateTimeOffset(2026, 12, 31, 16, 5, 0, TimeSpan.Zero));
            var source2027 = JohorPublicHolidayImporter.SourceUrlForYear(2027)!;
            await using (var db = new AppDbContext(options))
            {
                db.HrPublicHolidays.Add(new HrPublicHoliday { Year = 2027, Date = new DateOnly(2027, 1, 22), Name = "Boss override 2027", SourceTitle = "Manual", SourceUrl = "https://example.invalid/manual", CreatedBy = "boss-1", UpdatedBy = "boss-1" });
                await db.SaveChangesAsync();
                using var client = new HttpClient(new StubHttpHandler(Page(2027, Verified2027Rows()), HttpStatusCode.OK, source2027));
                var importer = new JohorPublicHolidayImporter(db, client, NullLogger<JohorPublicHolidayImporter>.Instance, afterRollover);
                var result = await importer.RunIfDueAsync(default);
                Assert.Equal("Succeeded", result?.Status);
                Assert.Equal(21, result?.ImportedCount);
                Assert.Equal(1, result?.SkippedManualCount);
                Assert.Equal(22, await db.HrPublicHolidays.CountAsync(item => item.Year == 2026));
                Assert.Equal(22, await db.HrPublicHolidays.CountAsync(item => item.Year == 2027));
                Assert.Equal("Boss override 2027", (await db.HrPublicHolidays.SingleAsync(item => item.Date == new DateOnly(2027, 1, 22))).Name);
                var status = await db.HrPublicHolidayImportStatuses.SingleAsync(item => item.Year == 2027);
                Assert.Equal(source2027, status.SourceUrl);
                Assert.Equal("Succeeded", status.Status);
                Assert.Equal("Failed", (await db.HrPublicHolidayImportStatuses.SingleAsync(item => item.Year == 2026)).Status);
                Assert.Null(await importer.RunIfDueAsync(default));
                db.Entry(status).CurrentValues.SetValues(status with { NextAttemptAt = afterRollover.GetUtcNow().UtcDateTime.AddMinutes(-1) });
                await db.SaveChangesAsync();
            }
            await using (var db = new AppDbContext(options))
            {
                using var client = new HttpClient(new StubHttpHandler(Page(2026, Verified2026Rows()), HttpStatusCode.OK, source2027));
                var importer = new JohorPublicHolidayImporter(db, client, NullLogger<JohorPublicHolidayImporter>.Instance, afterRollover);
                Assert.Equal("Failed", (await importer.RunIfDueAsync(default))?.Status);
                Assert.Equal(22, await db.HrPublicHolidays.CountAsync(item => item.Year == 2027));
                Assert.Equal("Boss override 2027", (await db.HrPublicHolidays.SingleAsync(item => item.Date == new DateOnly(2027, 1, 22))).Name);
            }
        }
        finally
        {
            await using var drop = new NpgsqlCommand($"DROP DATABASE \"{database}\" WITH (FORCE)", admin);
            await drop.ExecuteNonQueryAsync();
        }
    }

    private static string Page(int year, IEnumerable<(string Name, string Date)> rows) =>
        $"<html><head><title>Cuti Umum Johor {year}</title></head><body><table><thead><tr><th>Bil</th><th>Hari Kelepasan Am</th><th>Tarikh</th><th>Hari</th></tr></thead><tbody>{string.Join("", rows.Select((row, index) => $"<tr><td>{index + 1}.</td><td>{row.Name}</td><td>{row.Date}</td><td>{System.Globalization.CultureInfo.GetCultureInfo("ms-MY").DateTimeFormat.GetDayName(DateOnly.ParseExact(row.Date, "dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture).DayOfWeek)}</td></tr>"))}</tbody></table><p>Apabila Hari Kelepasan jatuh pada Hari Kelepasan Mingguan (Ahad), maka hari tersebut digantikan dengan hari bekerja berikutnya.</p><p>Jika Hari Kelepasan Am jatuh pada hari Sabtu ianya tidak diganti.</p><p>Rujukan: Surat edaran rasmi cuti umum negeri.</p></body></html>";

    private static (string Name, string Date)[] Verified2026Rows() =>
    [
        ("Hari Thaipusam", "01/02/2026"), ("Tahun Baru Cina", "17/02/2026"), ("Tahun Baru Cina Hari Kedua", "18/02/2026"),
        ("Awal Ramadhan", "19/02/2026"), ("Hari Raya Puasa", "21/03/2026"), ("Hari Raya Puasa Hari Kedua", "22/03/2026"),
        ("Hari Keputeraan Rasmi DYMM Sultan Johor", "23/03/2026"), ("Hari Pekerja", "01/05/2026"), ("Hari Raya Qurban", "27/05/2026"),
        ("Hari Wesak", "31/05/2026"), ("Hari Keputeraan Agong", "01/06/2026"), ("Awal Muharram", "17/06/2026"),
        ("Hari Hol", "21/07/2026"), ("Maulidur Rasul", "25/08/2026"), ("Hari Kebangsaan", "31/08/2026"),
        ("Hari Malaysia", "16/09/2026"), ("Hari Deepavali", "08/11/2026"), ("Hari Krismas", "25/12/2026")
    ];

    private static (string Name, string Date)[] Verified2027Rows() =>
    [
        ("Hari Thaipusam **", "22/01/2027"), ("Tahun Baru Cina", "06/02/2027"), ("Tahun Baru Cina (Hari Kedua)", "07/02/2027"),
        ("Awal Ramadhan **", "08/02/2027"), ("Hari Raya Puasa *", "10/03/2027"), ("Hari Raya Puasa (Hari Kedua) *", "11/03/2027"),
        ("Hari Keputeraan Rasmi DYMM Sultan Johor **", "23/03/2027"), ("Hari Pekerja", "01/05/2027"), ("Hari Raya Qurban *", "17/05/2027"),
        ("Hari Wesak", "20/05/2027"), ("Awal Muharram (Ma’al Hijrah)", "06/06/2027"), ("Hari Keputeraan Seri Paduka Baginda Yang di-Pertuan Agong", "07/06/2027"),
        ("Hari Hol Almarhum Sultan Iskandar **", "11/07/2027"), ("Hari Keputeraan Nabi Muhammad S.A.W. (Maulidur Rasul)", "15/08/2027"), ("Hari Kebangsaan", "31/08/2027"),
        ("Hari Malaysia", "16/09/2027"), ("Hari Deepavali *", "28/10/2027"), ("Hari Krismas", "25/12/2027")
    ];

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private sealed class StubHttpHandler(string body, HttpStatusCode status, string? expectedUrl = null) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (expectedUrl is not null) Assert.Equal(expectedUrl, request.RequestUri?.ToString());
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) });
        }
    }

    private sealed class PostgresFactAttribute : FactAttribute
    {
        public PostgresFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("WHATSAPP_TEST_POSTGRES")))
                Skip = "Requires the isolated PostgreSQL CI service; never uses an application database.";
        }
    }
}
