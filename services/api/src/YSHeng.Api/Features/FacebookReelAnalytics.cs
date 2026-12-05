using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using YSHeng.Api.Data;
using YSHeng.Api.Domain;

namespace YSHeng.Api.Features;

public sealed class FacebookReelClient(HttpClient http, IConfiguration config)
{
    public const string Metric = "fb_reels_total_plays";
    public string PageId => config["FacebookReels:PageId"]?.Trim() ?? "";
    private string Token => config["FacebookReels:PageAccessToken"]?.Trim() ?? "";
    public bool Configured => IsNumericId(PageId) && !string.IsNullOrEmpty(Token);

    public static bool IsNumericId(string value) =>
        value.Length is >= 1 and <= 30 && value.All(char.IsAsciiDigit);

    public static string? ParseId(string? input)
    {
        var value = input?.Trim() ?? "";
        if (IsNumericId(value)) return value;
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps ||
            !uri.IsDefaultPort || uri.UserInfo != "" ||
            uri.Host is not ("facebook.com" or "www.facebook.com" or "m.facebook.com"))
            return null;

        var path = uri.AbsolutePath.TrimEnd('/').Split('/');
        return path is ["", "reel", var id] && IsNumericId(id) ? id : null;
    }

    public async Task<bool> IsPublishedPageReelAsync(string videoId, CancellationToken ct)
    {
        var path = $"{PageId}/video_reels?fields=id&limit=100";
        var next = path;
        for (var page = 0; page < 20; page++)
        {
            using var json = await GetAsync(next, ct);
            if (json.RootElement.GetProperty("data").EnumerateArray().Any(row => row.GetProperty("id").GetString() == videoId))
                return true;

            if (!json.RootElement.TryGetProperty("paging", out var paging) || !paging.TryGetProperty("next", out _))
                return false;

            var after = paging.GetProperty("cursors").GetProperty("after").GetString();
            next = $"{path}&after={Uri.EscapeDataString(after ?? throw new JsonException("Missing cursor."))}";
        }
        throw new FacebookReelException("CatalogueLimit");
    }

    public async Task<long> GetLifetimePlaysAsync(string videoId, CancellationToken ct)
    {
        using var json = await GetAsync($"{videoId}/video_insights?metric={Metric}&period=lifetime", ct);
        foreach (var row in json.RootElement.GetProperty("data").EnumerateArray())
        {
            if (row.GetProperty("name").GetString() != Metric || row.GetProperty("period").GetString() != "lifetime")
                continue;

            var values = row.GetProperty("values");
            if (values.GetArrayLength() == 1 && values[0].TryGetProperty("value", out var value) &&
                value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var plays) && plays >= 0)
                return plays;
        }
        throw new FacebookReelException("MetricUnavailable");
    }

    private async Task<JsonDocument> GetAsync(string path, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"https://graph.facebook.com/v27.0/{path}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token);
        using var response = await http.SendAsync(request, ct);
        if (response.IsSuccessStatusCode)
            return await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);

        var status = response.StatusCode switch
        {
            HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => "AuthorizationFailed",
            HttpStatusCode.TooManyRequests => "RateLimited",
            _ => "ProviderUnavailable"
        };
        try
        {
            using var error = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            status = error.RootElement.GetProperty("error").GetProperty("code").GetInt32() switch
            {
                10 or 190 or 200 or 283 => "AuthorizationFailed",
                4 or 17 or 32 or 613 or 80001 => "RateLimited",
                100 => "ReelUnavailable",
                _ => status
            };
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            // Meta can return non-JSON errors. Retain the HTTP status classification.
        }
        throw new FacebookReelException(status);
    }

    public static bool IsProviderError(Exception ex, CancellationToken ct) =>
        ex is FacebookReelException or HttpRequestException or JsonException or KeyNotFoundException or InvalidOperationException ||
        ex is OperationCanceledException && !ct.IsCancellationRequested;
}

public sealed class FacebookReelException(string status) : Exception(status)
{
    public string Status => Message;
}

public sealed record MapFacebookReelRequest(string? Reel, Guid ModelId);

public static class FacebookReelAnalytics
{
    public static async Task EnsureSchemaAsync(WebApplication app)
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.ExecuteSqlRawAsync("""
            BEGIN;
            SELECT pg_advisory_xact_lock(1584726931);
            CREATE TABLE IF NOT EXISTS "FacebookReelMappings" (
                "Id" uuid PRIMARY KEY,
                "VideoId" text NOT NULL,
                "PageId" text NOT NULL,
                "VehicleCatalogModelId" uuid NOT NULL REFERENCES "VehicleCatalogModels" ("Id") ON DELETE RESTRICT,
                "LifetimePlays" bigint NULL,
                "LastSuccessAt" timestamp with time zone NULL,
                "LastAttemptAt" timestamp with time zone NULL,
                "SyncStatus" text NOT NULL
            );
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_FacebookReelMappings_VideoId" ON "FacebookReelMappings" ("VideoId");
            CREATE INDEX IF NOT EXISTS "IX_FacebookReelMappings_VehicleCatalogModelId" ON "FacebookReelMappings" ("VehicleCatalogModelId");
            COMMIT;
            """);
    }

    public static async Task<IResult> CreateMappingAsync(MapFacebookReelRequest request, FacebookReelClient client,
        AppDbContext db, HttpContext context, CancellationToken ct)
    {
        var videoId = FacebookReelClient.ParseId(request.Reel);
        if (videoId is null)
            return Results.BadRequest(new { message = "Enter a numeric Reel ID or a direct facebook.com/reel/ link." });

        if (!await db.VehicleCatalogModels.AnyAsync(model => model.Id == request.ModelId && model.IsActive, ct))
            return Results.BadRequest(new { message = "Choose an active make and model from the vehicle catalogue." });

        if (await db.FacebookReelMappings.AnyAsync(item => item.VideoId == videoId, ct))
            return Results.Conflict(new { message = "This Facebook Reel is already mapped to a model." });

        if (!client.Configured)
            return Results.Json(new { message = "Facebook Reel sync is not configured." }, statusCode: 503);

        try
        {
            if (!await client.IsPublishedPageReelAsync(videoId, ct))
                return Results.BadRequest(new { message = "This Reel was not found among the official Facebook Page’s published Reels." });
        }
        catch (Exception ex) when (FacebookReelClient.IsProviderError(ex, ct))
        {
            var message = ex is FacebookReelException { Status: "AuthorizationFailed" }
                ? "Meta rejected the Facebook Page credentials. Contact your administrator."
                : "Meta could not verify this Reel. Please try again later.";
            return Results.Json(new { message }, statusCode: 503);
        }

        var mapping = new FacebookReelMapping
        {
            VideoId = videoId, PageId = client.PageId, VehicleCatalogModelId = request.ModelId
        };
        db.FacebookReelMappings.Add(mapping);
        ApiAudit.Add(db, context.User, "facebookReel.mapped", nameof(FacebookReelMapping), mapping.Id);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "IX_FacebookReelMappings_VideoId" })
        {
            return Results.Conflict(new { message = "This Facebook Reel is already mapped to a model." });
        }

        return Results.Ok(new { message = "Reel mapped. Its lifetime plays will appear after the first successful sync." });
    }
}
