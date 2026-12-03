using Microsoft.EntityFrameworkCore;
using YSHeng.Api.Data;

namespace YSHeng.Api.Features;

public sealed class FacebookReelSyncWorker(IServiceScopeFactory scopes, ILogger<FacebookReelSyncWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(5));
        do
        {
            try
            {
                using var scope = scopes.CreateScope();
                await SyncAsync(scope.ServiceProvider.GetRequiredService<AppDbContext>(),
                    scope.ServiceProvider.GetRequiredService<FacebookReelClient>(), stoppingToken);
            }
            catch (Exception) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning("Facebook Reel sync could not complete its database pass.");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    public static async Task SyncAsync(AppDbContext db, FacebookReelClient client, CancellationToken ct)
    {
        if (!client.Configured) return;

        var now = DateTimeOffset.UtcNow;
        var cutoff = now.AddHours(-6);
        var retryCutoff = now.AddMinutes(-30);
        var due = await db.FacebookReelMappings
            .Where(reel => reel.LastAttemptAt == null || reel.LastAttemptAt < cutoff ||
                reel.LastAttemptAt < retryCutoff && (reel.SyncStatus == "AuthorizationFailed" || reel.SyncStatus == "RateLimited"))
            .OrderBy(reel => reel.LastAttemptAt != null).ThenBy(reel => reel.LastAttemptAt)
            .Take(50).ToListAsync(ct);

        foreach (var reel in due)
        {
            reel.LastAttemptAt = DateTimeOffset.UtcNow;
            try
            {
                if (reel.PageId != client.PageId) throw new FacebookReelException("PageChanged");
                reel.LifetimePlays = await client.GetLifetimePlaysAsync(reel.VideoId, ct);
                reel.LastSuccessAt = DateTimeOffset.UtcNow;
                reel.SyncStatus = "Synced";
            }
            catch (Exception ex) when (FacebookReelClient.IsProviderError(ex, ct))
            {
                reel.SyncStatus = (ex as FacebookReelException)?.Status ?? "ProviderUnavailable";
            }
            await db.SaveChangesAsync(ct);
            if (reel.SyncStatus is "AuthorizationFailed" or "RateLimited")
            {
                // Apply Page-wide failures to the configured Page only and preserve last good values.
                await db.FacebookReelMappings.Where(row => row.PageId == client.PageId)
                    .ExecuteUpdateAsync(update => update.SetProperty(row => row.SyncStatus, reel.SyncStatus)
                        .SetProperty(row => row.LastAttemptAt, reel.LastAttemptAt), ct);
                break;
            }
        }
    }
}
