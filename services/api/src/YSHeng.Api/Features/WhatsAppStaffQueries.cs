using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using YSHeng.Api.Data;
using YSHeng.Api.Domain;

namespace YSHeng.Api.Features;

public sealed record WhatsAppStaffIntent(string Name, string Argument = "");

public static class WhatsAppStaffQueries
{
    public static WhatsAppStaffIntent? Parse(string text)
    {
        text = text.Trim();
        if (WhatsAppStaffDisbursementCommands.IsCommand(text)) return new("usage", WhatsAppStaffDisbursementCommands.Name);
        if (text.Equals("create-vehicle", StringComparison.OrdinalIgnoreCase)) return new("create-vehicle");
        if (text.StartsWith("create-vehicle\n", StringComparison.OrdinalIgnoreCase) || text.StartsWith("create-vehicle\r\n", StringComparison.OrdinalIgnoreCase))
            return WhatsAppVehicleIntake.TryParse(text[14..].Trim(), out _) ? new("create-vehicle", text[14..].Trim()) : new("create-vehicle");
        if (text.StartsWith("create-vehicle ", StringComparison.OrdinalIgnoreCase))
        {
            var command = text[15..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return command.Length == 2 && command[0] is "preview" or "confirm" && Guid.TryParse(command[1], out var id)
                ? new("create-vehicle", $"{command[0]} {id:D}") : new("create-vehicle");
        }
        if (text.StartsWith("insurance-pay ", StringComparison.OrdinalIgnoreCase))
        {
            var value = text[14..].Trim();
            return value.StartsWith("confirm ", StringComparison.OrdinalIgnoreCase) && Guid.TryParse(value[8..], out _) ||
                WhatsAppInsurance.TryParsePayment(value, out _, out _) ? new("insurance-pay", value) : null;
        }
        if (text.Length is 0 or > 120 || text.Any(char.IsControl)) return null;
        var parts = text.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
        var name = parts[0].ToLowerInvariant();
        var argument = parts.Length == 2 ? parts[1].Trim() : "";
        if (name is "help" or "menu" or "test" or "stop" or "berhenti")
            return argument.Length == 0 ? new(name == "berhenti" ? "stop" : name) : null;
        if (name == "link") return Regex.IsMatch(argument, @"\A[A-Fa-f0-9]{32}\z") ? new(name, argument.ToUpperInvariant()) : null;
        if (name == "language") return argument.ToLowerInvariant() switch { "en" => new(name, "en_US"), "ms" => new(name, "ms"), _ => null };
        if (name == "price")
        {
            if (argument.StartsWith("confirm ", StringComparison.OrdinalIgnoreCase) && WhatsAppStaffPriceCommands.TryParseConfirmation(argument[8..], out var draftId))
                return new(name, $"confirm {draftId:D}");
            return WhatsAppStaffPriceCommands.TryParsePreview(argument, out _, out _) ? new(name, argument) : null;
        }
        if (name == "settlement-update")
        {
            if (argument.StartsWith("confirm ", StringComparison.OrdinalIgnoreCase) && WhatsAppStaffSettlementCommands.TryParseConfirmation(argument[8..], out var draftId))
                return new(name, $"confirm {draftId:D}");
            return WhatsAppStaffSettlementCommands.TryParsePreview(argument, out _, out _, out _, out _, out _) ? new(name, argument) : null;
        }
        if (name == "due")
        {
            if (argument.Length == 0) return new(name, "1");
            var match = Regex.Match(argument, @"\Apage ([1-9][0-9]{0,8})\z", RegexOptions.IgnoreCase);
            return match.Success && int.TryParse(match.Groups[1].Value, out var page) && page <= int.MaxValue / WhatsAppDueDigest.PageSize
                ? new(name, page.ToString(CultureInfo.InvariantCulture)) : null;
        }
        if (name == "stock") return WhatsAppStaffSalesQueries.TryParseStock(argument, out var stock) ? new(name, stock.CommandArgument) : null;
        if (name == "deliveries") return WhatsAppStaffSalesQueries.TryParseDeliveries(argument, out var deliveries) ? new(name, deliveries.CommandArgument) : null;
        if (name is "vehicle" or "share" or "loan" or "delivery" or "collections" or "settlement")
        {
            var plate = argument.ToUpperInvariant().Replace(" ", "").Replace("-", "");
            return Regex.IsMatch(plate, @"\A[A-Z0-9]{1,20}\z") ? new(name, plate) : null;
        }
        if (name is "profit" or "dashboard")
        {
            var period = string.Join(' ', argument.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries));
            return Regex.IsMatch(period, @"\A(?:|today|month|past ?month|\d{4}-\d{2}|\d{4}-\d{2}-\d{2} \d{4}-\d{2}-\d{2})\z") ? new(name, period) : null;
        }
        return null;
    }

    public static bool Permitted(WhatsAppStaffIntent intent, IReadOnlyCollection<string> roles) =>
        roles.Any(SeedData.OperationalRoles.Contains) && (intent.Name switch
        {
            "collections" => roles.Contains("Finance") || roles.Contains("BossAdmin"),
            "settlement" => roles.Contains("BossAdmin"),
            "profit" or "dashboard" => roles.Contains("BossAdmin"),
            "price" or "create-vehicle" or "intake-file" => roles.Contains("BossAdmin"),
            "settlement-update" or "insurance-pay" or "insurance-evidence" or WhatsAppStaffDisbursementCommands.Name => roles.Contains("BossAdmin"),
            "due" => roles.Contains("BossAdmin") || roles.Contains("Sales"),
            "service" => WhatsAppStaffCommandHelp.Services.Any(item => item.Name == intent.Argument &&
                Permitted(new(item.Name), roles)),
            "loan" when roles.Contains("OfficeAdmin") => roles.Contains("BossAdmin") || roles.Contains("Loan") || roles.Contains("Sales"),
            "delivery" or "deliveries" when roles.Contains("OfficeAdmin") => roles.Contains("BossAdmin") || roles.Contains("Delivery") || roles.Contains("Sales"),
            "stock" or "vehicle" or "share" or "loan" or "delivery" or "deliveries" or
                "help" or "menu" or "linked" or "test" or "language" or "usage" => true,
            _ => false
        });

    public static string Text(string language, string english, string malay) => language == "ms" ? malay : english;
    private static string Clean(string value) => WhatsAppStaffSalesQueries.Clean(value);
    private static string Label(WhatsAppVehicleSummary vehicle) => $"{Clean(vehicle.Plate)} | {vehicle.Year} {Clean(vehicle.Make)} {Clean(vehicle.Model)}";
    private static string Status(string value, string language) => language == "ms" ? value switch
    {
        "Available" => "Tersedia", "LoanProcessing" => "Pinjaman dalam proses", "Sold" => "Dijual",
        "Draft" => "Draf", "Pending" => "Menunggu", "Approved" => "Diluluskan", "Rejected" => "Ditolak", "Done" => "Selesai",
        "BookingInspection" => "Pemeriksaan dirancang", "Scheduled" => "Dijadualkan", "Inspection" => "Pemeriksaan",
        "PreparingDocuments" => "Penyediaan dokumen", "CarPreparation" => "Penyediaan kenderaan",
        "ReadyForRelease" => "Sedia untuk penyerahan", "Released" => "Diserahkan", "Cancelled" => "Dibatalkan",
        _ => value
    } : Regex.Replace(value, "([a-z])([A-Z])", "$1 $2");

    public static async Task<string> ReplyAsync(AppDbContext db, WhatsAppStaffIntent intent, string language, long now,
        CancellationToken ct = default, string? publicSiteUrl = null, IReadOnlyCollection<string>? roles = null,
        string? staffUserId = null, Guid? bindingId = null, Guid? requestId = null, WhatsAppAssistantOptions? assistantOptions = null)
    {
        if (intent.Name == "create-vehicle")
            return bindingId is { } binding && requestId is { } request && assistantOptions is not null
                ? await WhatsAppVehicleIntake.ReplyAsync(db, intent.Argument, binding, request, assistantOptions, now, ct)
                : "A verified Boss/Admin connection is required.";
        if (intent.Name == "insurance-pay")
            return bindingId is { } insuranceBinding && requestId is { } insuranceRequest && staffUserId is not null && assistantOptions is not null
                ? await WhatsAppInsurance.PaymentReplyAsync(db, intent.Argument, insuranceBinding, insuranceRequest, staffUserId, assistantOptions, now, ct)
                : "A verified Boss/Admin connection is required.";
        var bm = language == "ms";
        var culture = CultureInfo.GetCultureInfo(bm ? "ms-MY" : "en-MY");
        if (intent.Name == "linked") return Text(language, "WhatsApp connected.\n\n", "WhatsApp disambungkan.\n\n") + Help(language, roles ?? []);
        if (intent.Name == "test") return Text(language, "YS Heng staff connection is working.", "Sambungan kakitangan YS Heng berfungsi.");
        if (intent.Name == "language") return "Staff WhatsApp uses English.";
        if (intent.Name is "help" or "menu") return Help(language, roles ?? []);
        if (intent.Name == "service") return WhatsAppStaffCommandHelp.ServiceGuide(intent.Argument, language, roles ?? []);
        if (intent.Name == "due")
        {
            var role = roles?.Contains("BossAdmin") == true ? "BossAdmin" : roles?.Contains("Sales") == true ? "Sales" : null;
            if (role is null || string.IsNullOrWhiteSpace(staffUserId) ||
                !int.TryParse(intent.Argument, NumberStyles.None, CultureInfo.InvariantCulture, out var page) ||
                page < 1 || page > int.MaxValue / WhatsAppDueDigest.PageSize)
                return Text(language, "Your role cannot access this query.", "Peranan anda tidak dibenarkan mengakses pertanyaan ini.");
            try
            {
                var today = WhatsAppStaffNotifications.LocalDate(now);
                var policy = await db.WhatsAppStaffNotificationPolicies.AsNoTracking()
                    .SingleOrDefaultAsync(item => item.Category == "OutstandingDigest", ct);
                var leadDays = policy?.LeadDays is >= 1 and <= 30 ? policy.LeadDays : 3;
                var sources = await WhatsAppDueDigest.LoadAsync(db, today, leadDays, ct);
                var snapshot = WhatsAppDueDigest.Project(sources, today, leadDays, staffUserId, role, language: language);
                return WhatsAppDueDigest.FormatPage(snapshot, today, page, language);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception) { return Text(language, "Due items are temporarily unavailable. Try again later.",
                "Urusan tertunggak tidak tersedia buat sementara waktu. Cuba lagi kemudian."); }
        }
        if (intent.Name is "collections" or "settlement" or "profit" or "dashboard")
        {
            try { return await WhatsAppStaffFinanceQueries.ReplyAsync(db, intent, roles ?? [], language, now, ct); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception) { return Text(language, "Finance data is temporarily unavailable. Try again later.", "Data kewangan tidak tersedia buat sementara waktu. Cuba lagi kemudian."); }
        }
        if (intent.Name == "price")
        {
            if (!bindingId.HasValue || string.IsNullOrWhiteSpace(staffUserId) || roles?.Contains("BossAdmin") != true || assistantOptions is null)
                return Text(language, "Only Boss/Admin can update a stock asking price.", "Hanya Boss/Admin boleh mengemas kini harga jualan stok.");
            return await WhatsAppStaffPriceCommands.ReplyAsync(db, intent, language, now, bindingId.Value, staffUserId, assistantOptions, ct, requestId);
        }
        if (intent.Name == "settlement-update")
        {
            if (!bindingId.HasValue || string.IsNullOrWhiteSpace(staffUserId) || roles?.Contains("BossAdmin") != true || assistantOptions is null)
                return Text(language, "Only Boss/Admin can update bank settlement details.", "Hanya Boss/Admin boleh mengemas kini butiran settlement bank.");
            return await WhatsAppStaffSettlementCommands.ReplyAsync(db, intent, language, now, bindingId.Value, staffUserId, assistantOptions, ct, requestId);
        }
        var vehicles = db.Vehicles.AsNoTracking();
        if (intent.Name == "stock")
        {
            if (!WhatsAppStaffSalesQueries.TryParseStock(intent.Argument, out var filter))
                return Text(language, "Unsupported stock query. Send help.", "Pertanyaan stok tidak disokong. Hantar help.");
            var available = vehicles.Where(item => item.BossConfirmed && item.IsPublic && item.Status == VehicleStatus.Available);
            var filtered = WhatsAppStaffSalesQueries.ApplyStockFilter(available, filter);
            var count = await filtered.CountAsync(ct);
            var rows = await filtered.OrderBy(item => item.PlateNumber).ThenBy(item => item.Id)
                .Skip((filter.Page - 1) * WhatsAppStockFilter.PageSize).Take(WhatsAppStockFilter.PageSize)
                .Select(item => new WhatsAppVehicleSummary(item.Id, item.PlateNumber, item.Year, item.Make, item.Model, item.Status,
                    item.SellingPrice, item.StockLocation, item.IntakeDate, item.IsPublic, item.BossConfirmed))
                .ToListAsync(ct);
            if (rows.Count == 0)
                return count == 0 ? Text(language, "No matching public stock.", "Tiada stok awam yang sepadan.") :
                    Text(language, $"No public stock on page {filter.Page}. There are {count} matching vehicles.", $"Tiada stok awam pada halaman {filter.Page}. Terdapat {count} kenderaan yang sepadan.");
            var first = (filter.Page - 1) * WhatsAppStockFilter.PageSize + 1;
            var last = first + rows.Count - 1;
            var reply = Text(language, $"Public stock ({first}-{last} of {count}):", $"Stok awam ({first}-{last} daripada {count}):") + "\n" +
                string.Join("\n", rows.Select(item => StockLabel(item, language)));
            if (last < count)
                reply += filter.Page < 1000
                    ? "\n" + Text(language, "Next: ", "Seterusnya: ") + "stock " + new WhatsAppStockFilter(filter.Search, filter.MaximumPrice, filter.Page + 1).CommandArgument
                    : "\n" + Text(language, "More matches remain; narrow the search.", "Masih ada padanan; kecilkan carian.");
            return reply;
        }
        if (intent.Name == "deliveries")
        {
            if (!WhatsAppStaffSalesQueries.TryParseDeliveries(intent.Argument, out var filter))
                return Text(language, "Unsupported deliveries query. Send help.", "Pertanyaan penyerahan tidak disokong. Hantar help.");
            var today = BusinessClock.SingaporeDate(DateTimeOffset.FromUnixTimeSeconds(now));
            var end = filter.Period switch
            {
                "today" => today,
                "tomorrow" => today.AddDays(1),
                _ => today.AddDays(6)
            };
            var start = filter.Period == "tomorrow" ? today.AddDays(1) : today;
            var query = db.DeliverySchedules.AsNoTracking().Where(item => item.ScheduledDate >= start && item.ScheduledDate <= end &&
                item.Status != DeliveryStatus.BookingInspection && item.Status != DeliveryStatus.Cancelled && item.Status != DeliveryStatus.Released);
            var summaries = query.Join(vehicles, delivery => delivery.VehicleId, vehicle => vehicle.Id, (delivery, vehicle) => new
                { delivery.Id, vehicle.PlateNumber, delivery.ScheduledDate, delivery.ScheduledTime, delivery.Status });
            var count = await summaries.CountAsync(ct);
            var rows = await summaries.OrderBy(item => item.ScheduledDate).ThenBy(item => item.ScheduledTime).ThenBy(item => item.Id)
                .Skip((filter.Page - 1) * WhatsAppDeliveryFilter.PageSize).Take(WhatsAppDeliveryFilter.PageSize).ToListAsync(ct);
            if (rows.Count == 0)
                return count == 0 ? Text(language, "No scheduled handovers in this period.", "Tiada penyerahan dijadualkan dalam tempoh ini.") :
                    Text(language, $"No handovers on page {filter.Page}. There are {count} matching handovers.", $"Tiada penyerahan pada halaman {filter.Page}. Terdapat {count} penyerahan yang sepadan.");
            var first = (filter.Page - 1) * WhatsAppDeliveryFilter.PageSize + 1;
            var last = first + rows.Count - 1;
            var reply = Text(language, $"Scheduled handovers ({first}-{last} of {count}, Malaysia time):", $"Penyerahan dijadualkan ({first}-{last} daripada {count}, waktu Malaysia):") + "\n" +
                string.Join("\n", rows.Select(item => $"{Clean(item.PlateNumber)} | {item.ScheduledDate.ToString("dd MMM yyyy", culture)} | {item.ScheduledTime?.ToString("HH:mm", culture) ?? Text(language, "Time not set", "Masa belum ditetapkan")} | {Status(item.Status.ToString(), language)}"));
            if (last < count)
                reply += filter.Page < 1000
                    ? "\n" + Text(language, "Next: ", "Seterusnya: ") + "deliveries " + new WhatsAppDeliveryFilter(filter.Period, filter.Page + 1).CommandArgument
                    : "\n" + Text(language, "More handovers remain; narrow the period.", "Masih ada penyerahan; kecilkan tempoh.");
            return reply;
        }
        if (intent.Name == "share")
        {
            var shared = await vehicles.Where(item => item.BossConfirmed && item.IsPublic && item.Status == VehicleStatus.Available &&
                    item.PlateNumber.ToUpper().Replace(" ", "").Replace("-", "") == intent.Argument)
                .Select(item => new WhatsAppPublicVehicleSummary(item.Id, item.PlateNumber, item.Year, item.Make, item.Model, item.SellingPrice))
                .Take(2).ToListAsync(ct);
            if (shared.Count == 0) return Text(language, "No matching public vehicle.", "Tiada kenderaan awam yang sepadan.");
            if (shared.Count > 1) return Text(language, "Multiple public vehicles match. Check the vehicle workboard.", "Beberapa kenderaan awam sepadan. Semak papan kerja kenderaan.");
            var vehicle = shared[0];
            var listing = WhatsAppStaffSalesQueries.TryBuildPublicListingUrl(publicSiteUrl, vehicle.Id, out var url)
                ? Text(language, "Public listing: ", "Senarai awam: ") + url
                : Text(language, "Public listing link is unavailable.", "Pautan senarai awam tidak tersedia.");
            return Text(language, "Share-ready vehicle\n", "Kenderaan sedia untuk dikongsi\n") +
                $"{Clean(vehicle.Plate)} | {vehicle.Year} {Clean(vehicle.Make)} {Clean(vehicle.Model)}\n" +
                Text(language, "Asking price: ", "Harga jualan: ") + WhatsAppStaffSalesQueries.Price(vehicle.SellingPrice, language) + "\n" + listing;
        }
        var matches = await vehicles.Where(item => item.PlateNumber.ToUpper().Replace(" ", "").Replace("-", "") == intent.Argument).Take(2)
            .Select(item => new WhatsAppVehicleSummary(item.Id, item.PlateNumber, item.Year, item.Make, item.Model, item.Status,
                item.SellingPrice, item.StockLocation, item.IntakeDate, item.IsPublic, item.BossConfirmed)).ToListAsync(ct);
        if (matches.Count == 0) return Text(language, "No matching vehicle.", "Tiada kenderaan yang sepadan.");
        if (matches.Count > 1) return Text(language, "Multiple vehicles match. Check the vehicle workboard.", "Beberapa kenderaan sepadan. Semak papan kerja kenderaan.");
        var found = matches[0];
        var heading = Label(found) + "\n";
        if (intent.Name == "vehicle")
        {
            var listing = found.IsPublic && found.BossConfirmed && found.Status == VehicleStatus.Available
                ? "\n" + (WhatsAppStaffSalesQueries.TryBuildPublicListingUrl(publicSiteUrl, found.Id, out var publicUrl)
                    ? Text(language, "Public listing: ", "Senarai awam: ") + publicUrl
                    : Text(language, "Public listing link is unavailable.", "Pautan senarai awam tidak tersedia.")) +
                    "\n" + Text(language, "Next: share ", "Seterusnya: share ") + Clean(found.Plate)
                : "\n" + Text(language, "Next: loan ", "Seterusnya: loan ") + Clean(found.Plate) +
                    Text(language, " or delivery ", " atau delivery ") + Clean(found.Plate);
            var intakeDate = found.IntakeDate == default
                ? Text(language, "Not recorded", "Belum direkodkan")
                : found.IntakeDate.ToString("dd MMM yyyy", culture);
            return heading + Text(language, "Status: ", "Status: ") + Status(found.Status.ToString(), language) + "\n" +
                Text(language, "Asking price: ", "Harga jualan: ") + WhatsAppStaffSalesQueries.Price(found.SellingPrice, language) + "\n" +
                Text(language, "Stock location: ", "Lokasi stok: ") + WhatsAppStaffSalesQueries.Location(found.StockLocation, language) + "\n" +
                Text(language, "Recorded intake date: ", "Tarikh kemasukan direkodkan: ") + intakeDate + listing;
        }
        if (intent.Name == "loan")
            return heading + await WhatsAppStaffProgressQueries.ReplyLoanAsync(db, found.Id, language, ct);
        if (intent.Name == "delivery")
            return heading + await WhatsAppStaffProgressQueries.ReplyDeliveryAsync(db, found.Id, language, now, ct);
        return Text(language, "Unsupported query. Send help.", "Pertanyaan tidak disokong. Hantar help.");
    }

    public static string Help(string language, IReadOnlyCollection<string> roles) =>
        WhatsAppStaffCommandHelp.Guide(language, roles);

    private static string StockLabel(WhatsAppVehicleSummary vehicle, string language) =>
        $"{Clean(vehicle.Plate)} | {vehicle.Year} {Clean(vehicle.Make)} {Clean(vehicle.Model)} | " +
        Text(language, "Asking price: ", "Harga jualan: ") + WhatsAppStaffSalesQueries.Price(vehicle.SellingPrice, language) +
        (string.IsNullOrWhiteSpace(vehicle.StockLocation) ? "" : " | " + Text(language, "Location: ", "Lokasi: ") + Clean(vehicle.StockLocation)) +
        "\n  " + Text(language, "Details: vehicle ", "Butiran: vehicle ") + Clean(vehicle.Plate);

    public static string FormatDelivery(IReadOnlyList<WhatsAppDeliverySummary> rows, string language)
    {
        var active = rows.Where(item => item.Status is not (DeliveryStatus.Cancelled or DeliveryStatus.Released)).ToArray();
        var released = rows.Where(item => item.Status == DeliveryStatus.Released).ToArray();
        if (active.Length > 1 || active.Length == 0 && released.Length > 1)
            return Text(language, "Multiple delivery records. Check the delivery workboard.", "Beberapa rekod penyerahan. Semak papan kerja penyerahan.");
        var row = active.SingleOrDefault() ?? released.SingleOrDefault();
        if (row is null) return rows.Count == 0 ? Text(language, "Delivery date not set.", "Tarikh penyerahan belum ditetapkan.") :
            Text(language, "No active delivery. Previous plan cancelled.", "Tiada penyerahan aktif. Pelan terdahulu dibatalkan.");
        var culture = CultureInfo.GetCultureInfo(language == "ms" ? "ms-MY" : "en-MY");
        if (row.Status == DeliveryStatus.Released)
            return row.ReleasedAt is { } actual ? Text(language, "Released on: ", "Diserahkan pada: ") +
                new DateTimeOffset(DateTime.SpecifyKind(actual, DateTimeKind.Utc)).ToOffset(TimeSpan.FromHours(8)).ToString("dd MMM yyyy HH:mm", culture) + Text(language, " (Malaysia time)", " (waktu Malaysia)") :
                Text(language, "Status: Released; actual release time not recorded.", "Status: Diserahkan; masa penyerahan sebenar tidak direkodkan.");
        var status = "Status: " + Status(row.Status.ToString(), language);
        if (row.ScheduledDate == default) return status + "\n" + Text(language, "Delivery date not set.", "Tarikh penyerahan belum ditetapkan.");
        var label = row.Status == DeliveryStatus.BookingInspection ? Text(language, "Planned date: ", "Tarikh dirancang: ") : Text(language, "Scheduled date: ", "Tarikh dijadualkan: ");
        return status + "\n" + label + row.ScheduledDate.ToString("dd MMM yyyy", culture) + "\n" +
            (row.ScheduledTime is { } time ? Text(language, "Time: ", "Masa: ") + time.ToString("HH:mm", culture) + Text(language, " (Malaysia time)", " (waktu Malaysia)") : Text(language, "Time not set.", "Masa belum ditetapkan."));
    }
}

public sealed record WhatsAppVehicleSummary(Guid Id, string Plate, int Year, string Make, string Model, VehicleStatus Status,
    decimal SellingPrice, string StockLocation, DateOnly IntakeDate, bool IsPublic, bool BossConfirmed);
public sealed record WhatsAppPublicVehicleSummary(Guid Id, string Plate, int Year, string Make, string Model, decimal SellingPrice);
public sealed record WhatsAppDeliverySummary(DateOnly ScheduledDate, TimeOnly? ScheduledTime, DeliveryStatus Status, DateTime? ReleasedAt);
