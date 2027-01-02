using System.Security.Cryptography;
using System.Security.Claims;
using System.Data;
using System.Net;
using System.Globalization;
using System.Threading.RateLimiting;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using YSHeng.Api.Data;
using YSHeng.Api.Domain;
using YSHeng.Api.Features;

var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();
var workerEnabled = builder.Configuration.GetValue("Worker:Enabled", false);
var whatsappCaptureEnabled = builder.Configuration.GetValue("WhatsApp:CaptureEnabled", false);
var whatsappDispatch = builder.Configuration.GetSection("WhatsApp").Get<WhatsAppDispatchOptions>() ?? new();
var whatsappAssistant = WhatsAppAssistantOptions.Load(builder.Configuration);
builder.Services.AddSingleton(whatsappAssistant);
if (whatsappAssistant.Ready)
{
    builder.Services.AddSingleton<WhatsAppStaffSender>();
    builder.Services.AddSingleton<WhatsAppMediaClient>();
    builder.Services.AddHostedService<WhatsAppStaffWorker>();
    builder.Services.AddHostedService<WhatsAppStaffProactiveWorker>();
}
builder.Services.AddSingleton(whatsappDispatch);
if (whatsappDispatch.DispatchConfigured)
{
    builder.Services.AddSingleton<WhatsAppTemplateSender>();
    builder.Services.AddHostedService<WhatsAppNotificationWorker>();
}

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("Default")));
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor;
    options.ForwardLimit = 1;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
    options.KnownIPNetworks.Add(new System.Net.IPNetwork(IPAddress.Parse("172.16.0.0"), 12));
});
builder.Services.Configure<GoogleDocumentAiOptions>(builder.Configuration.GetSection("Ocr:GoogleDocumentAi"));
builder.Services.AddSingleton<IGoogleAccessTokenProvider, GoogleApplicationDefaultAccessTokenProvider>();
builder.Services.AddHttpClient<GoogleDocumentAiClient>();
builder.Services.AddHttpClient<FacebookReelClient>(client => client.Timeout = TimeSpan.FromSeconds(20))
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false })
    .RemoveAllLoggers();
builder.Services.AddHttpClient<JohorPublicHolidayImporter>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(20);
});
builder.Services.AddScoped<GoogleDocumentAiExtractor>();
builder.Services.AddScoped<AiUsageQuotaService>();
builder.Services.AddScoped<IOcrExtractor>(services => services.GetRequiredService<GoogleDocumentAiExtractor>());
builder.Services.Configure<FormOptions>(options =>
{
    options.MultipartBodyLengthLimit = UploadPolicy.MultipartBodyLimit;
});
builder.Services.AddIdentityApiEndpoints<AppUser>()
    .AddRoles<IdentityRole>()
    .AddEntityFrameworkStores<AppDbContext>();
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("BackOffice", policy => policy.RequireAssertion(context =>
        SeedData.OperationalRoles.Any(context.User.IsInRole) ||
        context.User.IsInRole("OfficeAdmin") && context.Resource is HttpContext http &&
        OfficeAdminAccess.Allows(http.Request.Method, (http.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText)));
    options.AddPolicy("Dashboard", policy => policy.RequireRole("BossAdmin"));
    options.AddPolicy("VehicleRead", policy => policy.RequireRole(DepartmentAccess.VehicleReaders));
    options.AddPolicy("Vehicles", policy => policy.RequireRole(DepartmentAccess.VehicleWriters));
    options.AddPolicy("Repairs", policy => policy.RequireRole("BossAdmin", "Repair"));
    options.AddPolicy("Loans", policy => policy.RequireRole("BossAdmin", "Loan"));
    options.AddPolicy("LoanRead", policy => policy.RequireRole("BossAdmin", "Loan", "Sales"));
    options.AddPolicy("LoanCreate", policy => policy.RequireRole("BossAdmin", "Loan", "Sales"));
    options.AddPolicy("Deliveries", policy => policy.RequireRole("BossAdmin", "Delivery"));
    options.AddPolicy("Finance", policy => policy.RequireRole("BossAdmin", "Finance"));
    options.AddPolicy("DebtRecoveryReminderRead", policy => policy.RequireRole("BossAdmin", "Finance", "Loan"));
    options.AddPolicy("HrSalary", policy => policy.RequireRole(DepartmentAccess.HrManagers));
    options.AddPolicy("Sales", policy => policy.RequireRole("BossAdmin", "Sales"));
    options.AddPolicy("CashCustody", policy => policy.RequireRole("BossAdmin", "Sales", "Finance"));
    options.AddPolicy("CustomerRead", policy => policy.RequireRole(DepartmentAccess.CustomerReaders));
    options.AddPolicy("CustomerProfile", policy => policy.RequireRole(DepartmentAccess.CustomerProfileReaders));
    options.AddPolicy("OwnerRead", policy => policy.RequireRole(DepartmentAccess.OwnerReaders));
    options.AddPolicy("SupplierRead", policy => policy.RequireRole("BossAdmin", "Sales", "Repair", "Finance"));
    options.AddPolicy("DeliveryAccountingRead", policy => policy.RequireRole("BossAdmin", "Delivery", "Finance"));
    options.AddPolicy("PurchaseAccountingRead", policy => policy.RequireRole("BossAdmin", "Sales", "Finance"));
    options.AddPolicy("BossAdmin", policy => policy.RequireRole("BossAdmin"));
});
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
    {
        var origins = builder.Configuration.GetSection("AllowedOrigins").Get<string[]>() ?? [];
        policy.WithOrigins(origins).AllowAnyHeader().AllowAnyMethod().AllowCredentials();
    });
});
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("BudgetSearch", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 30, Window = TimeSpan.FromMinutes(1) }));
});
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
if (workerEnabled)
{
    builder.Services.AddHostedService<ReminderWorker>();
    builder.Services.AddHostedService<FacebookReelSyncWorker>();
    builder.Services.AddHostedService<JohorPublicHolidayImportWorker>();
    builder.Services.AddHostedService<HrAttendanceAutoCheckoutWorker>();
}

var app = builder.Build();

app.UseForwardedHeaders();
app.Use(async (context, next) =>
{
    SecurityHeaders.Apply(context.Response.Headers);
    await next();
});
app.UseCors();
app.UseRateLimiter();
app.UseAuthentication();
app.Use(async (context, next) =>
{
    var endpoint = context.GetEndpoint();
    if (context.User.Identity?.IsAuthenticated == true && endpoint?.Metadata.GetMetadata<IAuthorizeData>() is not null
        && endpoint.Metadata.GetMetadata<IAllowAnonymous>() is null && context.Request.Path != "/api/auth/logout")
    {
        var signIn = context.RequestServices.GetRequiredService<SignInManager<AppUser>>();
        if (await signIn.ValidateSecurityStampAsync(context.User) is null)
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }
    }
    await next();
});
app.UseAuthorization();

app.MapGet("/health", () => HealthStatus.Create(DateTimeOffset.UtcNow));
app.MapGet("/api/whatsapp/webhook", (HttpRequest request) => WhatsAppNotificationWebhook.Challenge(whatsappDispatch,
    request.Query["hub.mode"], request.Query["hub.verify_token"], request.Query["hub.challenge"]));
app.MapPost("/api/whatsapp/webhook", (HttpRequest request, AppDbContext db, CancellationToken ct) =>
    WhatsAppNotificationWebhook.ReceiveAsync(request, db, whatsappDispatch, ct));
app.MapGet("/api/whatsapp/assistant/webhook", (HttpRequest request) => WhatsAppStaffWebhook.Challenge(whatsappAssistant,
    request.Query["hub.mode"], request.Query["hub.verify_token"], request.Query["hub.challenge"]));
app.MapPost("/api/whatsapp/assistant/webhook", (HttpRequest request, AppDbContext db, CancellationToken ct) =>
    WhatsAppStaffWebhook.ReceiveAsync(request, db, whatsappAssistant, ct));
app.MapGet("/health/ready", async (AppDbContext db) =>
{
    var databaseConnected = await db.Database.CanConnectAsync();
    var payload = HealthStatus.CreateReadiness(databaseConnected, DateTimeOffset.UtcNow);
    return databaseConnected ? Results.Ok(payload) : Results.Json(payload, statusCode: StatusCodes.Status503ServiceUnavailable);
});

app.MapGroup("/api/auth").MapIdentityApi<AppUser>();
app.MapPost("/api/auth/logout", async (SignInManager<AppUser> signInManager) =>
{
    await signInManager.SignOutAsync();
    return Results.Ok(new { message = "Logged out." });
}).RequireAuthorization();
app.MapGet("/api/auth/me", async (HttpContext context, UserManager<AppUser> userManager) =>
{
    var userId = StaffIdentity.CurrentUserId(context);
    var appUser = string.IsNullOrWhiteSpace(userId) ? null : await userManager.FindByIdAsync(userId);
    return Results.Ok(new
    {
        isAuthenticated = context.User.Identity?.IsAuthenticated ?? false,
        id = userId,
        name = string.IsNullOrWhiteSpace(appUser?.DisplayName) ? context.User.Identity?.Name : appUser.DisplayName,
        roles = context.User.Claims.Where(claim => claim.Type.EndsWith("/role") || claim.Type == "role").Select(claim => claim.Value)
    });
}).RequireAuthorization();

app.MapGet("/api/public/vehicles", async (AppDbContext db) =>
{
    var vehicles = await db.Vehicles.AsNoTracking().ToListAsync();
    return Results.Ok(PublicInventory.Filter(vehicles).Select(PublicInventory.ToResponse));
});

app.MapGet("/api/public/vehicle-catalog/models", async (AppDbContext db) =>
{
    var catalogModels = await db.VehicleCatalogModels.AsNoTracking()
        .Where(item => item.IsActive)
        .OrderBy(item => item.Make)
        .ThenBy(item => item.Model)
        .ToListAsync();
    return Results.Ok(catalogModels.Select(VehicleCatalogRules.ToPublicResponse));
});

app.MapGet("/api/public/vehicles/{id:guid}", async (Guid id, AppDbContext db) =>
{
    var vehicle = await db.Vehicles.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id && item.BossConfirmed && item.IsPublic && item.Status == VehicleStatus.Available);
    return vehicle is null ? Results.NotFound() : Results.Ok(PublicInventory.ToDetailResponse(vehicle));
});

app.MapGet("/api/public/vehicles/{id:guid}/photo", async (Guid id, AppDbContext db) =>
{
    var isPublicVehicle = await db.Vehicles.AsNoTracking().AnyAsync(item => item.Id == id && item.BossConfirmed && item.IsPublic && item.Status == VehicleStatus.Available);
    if (!isPublicVehicle) return Results.NotFound();

    var photo = PublicVehiclePhotos.SelectPrimary(id, await db.VehiclePhotos.AsNoTracking().ToListAsync());
    return photo is null ? Results.NotFound() : Results.File(photo.Bytes, photo.MimeType);
});

app.MapGet("/api/public/vehicles/{id:guid}/photos", async (Guid id, AppDbContext db) =>
{
    var isPublicVehicle = await db.Vehicles.AsNoTracking().AnyAsync(item => item.Id == id && item.BossConfirmed && item.IsPublic && item.Status == VehicleStatus.Available);
    if (!isPublicVehicle) return Results.NotFound();

    var photos = PublicVehiclePhotos.SelectGallery(id, await db.VehiclePhotos.AsNoTracking().ToListAsync());
    return Results.Ok(photos);
});

app.MapGet("/api/public/vehicles/{id:guid}/photos/{photoId:guid}", async (Guid id, Guid photoId, AppDbContext db) =>
{
    var isPublicVehicle = await db.Vehicles.AsNoTracking().AnyAsync(item => item.Id == id && item.BossConfirmed && item.IsPublic && item.Status == VehicleStatus.Available);
    if (!isPublicVehicle) return Results.NotFound();

    var photo = await db.VehiclePhotos.AsNoTracking().FirstOrDefaultAsync(item => item.Id == photoId && item.VehicleId == id);
    return photo is null ? Results.NotFound() : Results.File(photo.Content, photo.MimeType);
});

app.MapPost("/api/public/leads", async (LeadRequest request, AppDbContext db) =>
{
    var validation = WorkflowReferenceRules.ValidatePublicLead(request, await db.Vehicles.AsNoTracking().ToListAsync());
    if (!validation.IsValid) return Results.BadRequest(validation);

    var lead = LeadCapture.Create(request);
    await using var notificationTransaction = await db.Database.BeginTransactionAsync();
    db.Leads.Add(lead);
    ApiAudit.Add(db, "public", "lead.created", nameof(Lead), lead.Id);
    await WhatsAppBusinessEvents.StageEnquiryAsync(db, lead, whatsappCaptureEnabled);
    await db.SaveChangesAsync();
    await notificationTransaction.CommitAsync();
    return Results.Created($"/api/leads/{lead.Id}", lead);
});

app.MapPost("/api/public/budget-searches", async (BudgetSearchRequest request, AppDbContext db) =>
{
    if (request.VehicleBudget is < 1 or > 2_000_000)
        return Results.BadRequest(new { message = "Enter a vehicle budget between RM1 and RM2,000,000." });

    var hasMatch = await db.Vehicles.AnyAsync(vehicle =>
        vehicle.BossConfirmed && vehicle.IsPublic && vehicle.Status == VehicleStatus.Available &&
        vehicle.SellingPrice <= request.VehicleBudget);
    var search = new BudgetSearch
    {
        BudgetBand = request.VehicleBudget / 10000 * 10000,
        NoMatch = !hasMatch
    };
    db.BudgetSearches.Add(search);
    await db.SaveChangesAsync();
    return Results.Ok(new { hasMatch, searchId = search.NoMatch ? (Guid?)search.Id : null });
}).RequireRateLimiting("BudgetSearch");

app.MapPost("/api/public/contact-enquiries", async (ContactEnquiryRequest request, AppDbContext db) =>
{
    var validation = WorkflowReferenceRules.ValidatePublicContactEnquiry(request);
    if (!validation.IsValid) return Results.BadRequest(validation);

    var lead = LeadCapture.CreateContactEnquiry(request);
    await using var notificationTransaction = await db.Database.BeginTransactionAsync();
    if (request.BudgetSearchId is Guid searchId)
    {
        if (request.VehicleBudget is not (>= 1 and <= 2_000_000))
            return Results.BadRequest(new { code = "invalid_budget", message = "Enter a vehicle budget between RM1 and RM2,000,000." });

        var cutoff = DateTime.UtcNow.AddHours(-24);
        var eligible = db.BudgetSearches.Where(search => search.Id == searchId && search.NoMatch && search.CreatedAt >= cutoff);
        var linked = await eligible.Where(search => search.LeadId == null)
            .ExecuteUpdateAsync(update => update.SetProperty(search => search.LeadId, (Guid?)lead.Id));
        if (linked == 0)
        {
            var existingLeadId = await eligible.Select(search => search.LeadId).SingleOrDefaultAsync();
            if (existingLeadId is Guid submittedId)
                return Results.Ok(new { id = submittedId });
            return Results.BadRequest(new { code = "budget_search_expired", message = "Run the budget search again to refresh your enquiry." });
        }
        var searchedAt = await eligible.Select(search => search.CreatedAt).SingleAsync();
        lead = lead with
        {
            VehicleBudget = request.VehicleBudget,
            BudgetSearchDate = BusinessClock.SingaporeDate(searchedAt),
            SourcePage = "/contact",
            SourceCampaign = "faq-budget-no-match"
        };
    }
    db.Leads.Add(lead);
    ApiAudit.Add(db, "public", "contactEnquiry.created", nameof(Lead), lead.Id);
    await WhatsAppBusinessEvents.StageEnquiryAsync(db, lead, whatsappCaptureEnabled);
    await db.SaveChangesAsync();
    await notificationTransaction.CommitAsync();
    return Results.Created($"/api/public/contact-enquiries/{lead.Id}", new { id = lead.Id });
});

app.MapPost("/api/public/showroom-enquiries", async (ShowroomEnquiryRequest request, AppDbContext db) =>
{
    var validation = WorkflowReferenceRules.ValidateShowroomEnquiry(request);
    if (!validation.IsValid) return Results.BadRequest(validation);

    var lead = LeadCapture.CreateShowroomEnquiry(request);
    await using var notificationTransaction = await db.Database.BeginTransactionAsync();
    db.Leads.Add(lead);
    ApiAudit.Add(db, "public", "showroomEnquiry.created", nameof(Lead), lead.Id);
    await WhatsAppBusinessEvents.StageEnquiryAsync(db, lead, whatsappCaptureEnabled);
    await db.SaveChangesAsync();
    await notificationTransaction.CommitAsync();
    return Results.Created($"/api/public/showroom-enquiries/{lead.Id}", new { id = lead.Id });
});

var backOffice = app.MapGroup("/api").RequireAuthorization("BackOffice");
backOffice.MapGet("/facebook-reels/mapping-options", async (FacebookReelClient client, AppDbContext db, CancellationToken ct) =>
    Results.Ok(new
    {
        configured = client.Configured,
        models = await db.VehicleCatalogModels.AsNoTracking().Where(model => model.IsActive)
            .OrderBy(model => model.Make).ThenBy(model => model.Model)
            .Select(model => new { model.Id, model.Make, model.Model }).ToListAsync(ct)
    })).RequireAuthorization("Sales");

backOffice.MapPost("/facebook-reels/mappings", FacebookReelAnalytics.CreateMappingAsync).RequireAuthorization("Sales");

backOffice.MapGet("/dashboard/facebook-reels", async (FacebookReelClient client, AppDbContext db, CancellationToken ct) =>
{
    var rows = await (from reel in db.FacebookReelMappings.AsNoTracking()
                      join model in db.VehicleCatalogModels.AsNoTracking() on reel.VehicleCatalogModelId equals model.Id
                      select new
                      {
                          model.Id, model.Make, model.Model, reel.VideoId, reel.LifetimePlays,
                          reel.LastSuccessAt, reel.LastAttemptAt, reel.SyncStatus
                      }).ToListAsync(ct);

    var models = rows.GroupBy(row => new { row.Id, row.Make, row.Model }).Select(group => new
    {
        group.Key.Id,
        group.Key.Make,
        group.Key.Model,
        reelCount = group.Count(),
        reportedCount = group.Count(row => row.LifetimePlays.HasValue),
        lifetimePlays = group.Any(row => row.LifetimePlays.HasValue)
            ? group.Sum(row => row.LifetimePlays) : null,
        reels = group.OrderByDescending(row => row.LifetimePlays).ThenBy(row => row.VideoId)
            .Select(row => new { row.VideoId, row.LifetimePlays, row.LastSuccessAt, row.LastAttemptAt, row.SyncStatus })
    }).OrderByDescending(model => model.lifetimePlays).ThenBy(model => model.Make).ThenBy(model => model.Model);

    return Results.Ok(new { configured = client.Configured, models });
}).RequireAuthorization("Dashboard");

InsuranceModule.MapRoutes(backOffice);
InsuranceAutoCount.MapRoutes(backOffice);
WhatsAppInsurance.MapRoutes(backOffice);
backOffice.MapLoanBuyerIntake();
backOffice.MapGet("/whatsapp/assistant/connection", async (HttpContext context, AppDbContext db, string? staffUserId, CancellationToken ct) =>
    await WhatsAppStaffApi.StatusAsync(context, db, whatsappAssistant, await WhatsAppDispatchBudget.OptionsAsync(db, whatsappDispatch, ct), staffUserId, ct));
backOffice.MapPost("/whatsapp/assistant/connection", async (HttpContext context, AppDbContext db, WhatsAppStaffConnectRequest request, CancellationToken ct) =>
    await WhatsAppStaffApi.ConnectAsync(context, db, whatsappAssistant, await WhatsAppDispatchBudget.OptionsAsync(db, whatsappDispatch, ct), request, ct));
backOffice.MapPost("/whatsapp/assistant/connection/invitation/resend", async (HttpContext context, AppDbContext db, WhatsAppStaffDisconnectRequest request, CancellationToken ct) =>
    await WhatsAppStaffApi.ResendInvitationAsync(context, db, whatsappAssistant, await WhatsAppDispatchBudget.OptionsAsync(db, whatsappDispatch, ct), request, ct));
backOffice.MapPost("/whatsapp/assistant/disconnect", (HttpContext context, AppDbContext db, WhatsAppStaffDisconnectRequest request, CancellationToken ct) =>
    WhatsAppStaffApi.DisconnectAsync(context, db, whatsappAssistant, request, ct));

backOffice.MapGet("/whatsapp/staff/connections", (HttpContext context, AppDbContext db, CancellationToken ct) =>
    WhatsAppStaffApi.ConnectionsAsync(context, db, whatsappAssistant, ct)).RequireAuthorization("BossAdmin");
backOffice.MapGet("/whatsapp/staff/policies", async (AppDbContext db, HttpContext context, CancellationToken ct) =>
{
    context.Response.Headers.CacheControl = "no-store";
    return Results.Ok(await WhatsAppStaffNotifications.PoliciesAsync(db, await WhatsAppDispatchBudget.OptionsAsync(db, whatsappDispatch, ct), ct));
}).RequireAuthorization("BossAdmin");
backOffice.MapGet("/whatsapp/staff/diagnostics", async (AppDbContext db, HttpContext context, CancellationToken ct) =>
{
    context.Response.Headers.CacheControl = "no-store";
    return Results.Ok(await WhatsAppStaffNotifications.DiagnosticsAsync(db, whatsappAssistant,
        DateTimeOffset.UtcNow.ToUnixTimeSeconds(), ct));
}).RequireAuthorization("BossAdmin");
backOffice.MapGet("/whatsapp/staff/stock-listing", async (AppDbContext db, HttpContext context, CancellationToken ct) =>
{
    context.Response.Headers.CacheControl = "no-store";
    return Results.Ok(await WhatsAppStockListingPreferencesStore.ReadAsync(db, whatsappAssistant,
        DateTimeOffset.UtcNow.ToUnixTimeSeconds(), ct));
}).RequireAuthorization("BossAdmin");
backOffice.MapPut("/whatsapp/staff/stock-listing", async (WhatsAppStockListingPreferencesInput request,
    AppDbContext db, HttpContext context, CancellationToken ct) =>
{
    context.Response.Headers.CacheControl = "no-store";
    var saved = await WhatsAppStockListingPreferencesStore.UpdateAsync(db, whatsappAssistant, request,
        AuditTrail.ActorFrom(context.User), DateTimeOffset.UtcNow.ToUnixTimeSeconds(), ct);
    return saved is null
        ? Results.BadRequest(new ApiError("Choose a valid weekday, Malaysia time and verified stock-export recipients."))
        : Results.Ok(saved);
}).RequireAuthorization("BossAdmin");
backOffice.MapGet("/whatsapp/staff/limits", async (AppDbContext db, HttpContext context, CancellationToken ct) =>
{
    context.Response.Headers.CacheControl = "no-store";
    return Results.Ok(await WhatsAppDispatchBudget.ViewAsync(db, whatsappDispatch,
        DateTimeOffset.UtcNow.ToUnixTimeSeconds(), ct));
}).RequireAuthorization("BossAdmin");
backOffice.MapPut("/whatsapp/staff/limits", async (WhatsAppDispatchLimitsUpdate request,
    AppDbContext db, HttpContext context, CancellationToken ct) =>
{
    var updated = await WhatsAppDispatchBudget.UpdateAsync(db, request, AuditTrail.ActorFrom(context.User),
        DateTimeOffset.UtcNow.ToUnixTimeSeconds(), ct);
    return updated ? Results.Ok(new { message = "WhatsApp daily provider-attempt limit saved." })
        : Results.BadRequest(new ApiError("Daily provider-attempt limit must be positive."));
}).RequireAuthorization("BossAdmin");
backOffice.MapPut("/whatsapp/staff/policies/{category}", async (string category, WhatsAppStaffPolicyUpdate request,
    AppDbContext db, HttpContext context, CancellationToken ct) =>
{
    var updated = await WhatsAppStaffNotifications.UpdatePolicyAsync(db, category, request,
        AuditTrail.ActorFrom(context.User), DateTimeOffset.UtcNow.ToUnixTimeSeconds(), ct);
    return updated ? Results.Ok(new { message = "Staff WhatsApp policy saved." })
        : Results.BadRequest(new ApiError("Invalid category or settings."));
}).RequireAuthorization("BossAdmin");
backOffice.MapGet("/whatsapp/staff/history", async (DateOnly? from, DateOnly? to, string? staffUserId,
    string? category, string? status, int? page, AppDbContext db, HttpContext context, CancellationToken ct) =>
{
    context.Response.Headers.CacheControl = "no-store";
    try
    {
        return Results.Ok(await WhatsAppStaffNotifications.HistoryAsync(db, from, to, staffUserId, category, status,
            page ?? 1, DateTimeOffset.UtcNow.ToUnixTimeSeconds(), ct, whatsappDispatch, whatsappAssistant));
    }
    catch (ArgumentException) { return Results.BadRequest(new ApiError("Invalid staff history filters.")); }
}).RequireAuthorization("BossAdmin");

backOffice.MapGet("/whatsapp/queue", async (AppDbContext db, string? state, int? page, int? pageSize) =>
{
    var effectiveDispatch = await WhatsAppDispatchBudget.OptionsAsync(db, whatsappDispatch);
    var items = whatsappCaptureEnabled
        ? await WhatsAppAdministration.ListAsync(db, state, page ?? 1, app.Configuration["WhatsApp:TestRecipient"], options: effectiveDispatch, pageSize: pageSize ?? 10)
        : Array.Empty<WhatsAppQueueItem>();
    var totalCount = whatsappCaptureEnabled ? await db.WhatsAppOutbox.CountAsync(row => row.Audience == "Customer" && (string.IsNullOrWhiteSpace(state) || row.State == state)) : 0;
    return Results.Ok(new { captureEnabled = whatsappCaptureEnabled, sendingEnabled = effectiveDispatch.Ready, items, totalCount });
}).RequireAuthorization("BossAdmin");

backOffice.MapPost("/whatsapp/consent", async (WhatsAppConsentRequest request, AppDbContext db, HttpContext context) =>
{
    if (!whatsappCaptureEnabled) return Results.Conflict(new ApiError("WhatsApp event capture is disabled."));
    try
    {
        await WhatsAppOutboxStore.SetConsentAsync(db, request.Recipient, request.OptedIn, request.Evidence,
            DateTimeOffset.UtcNow.ToUnixTimeSeconds(), context.RequestAborted, request.Language, AuditTrail.ActorFrom(context.User));
        return Results.Ok(new { message = "WhatsApp consent and language recorded." });
    }
    catch (ArgumentException) { return Results.BadRequest(new ApiError("Use an international phone number, ms or en_US language, and consent evidence of at most 160 characters.")); }
}).RequireAuthorization("BossAdmin");

backOffice.MapPost("/whatsapp/queue/{id:guid}/retry", async (Guid id, AppDbContext db, HttpContext context) =>
{
    if (await WhatsAppAdministration.RetryBusinessAsync(db, id, await WhatsAppDispatchBudget.OptionsAsync(db, whatsappDispatch, context.RequestAborted), AuditTrail.ActorFrom(context.User),
        DateTimeOffset.UtcNow.ToUnixTimeSeconds(), context.RequestAborted))
        return Results.Ok(new { message = "Eligible notification queued within existing consent, approval and sending limits." });
    var testRecipient = WhatsAppAdministration.ConfiguredTestRecipient(app.Configuration["WhatsApp:TestRecipient"]);
    if (!whatsappCaptureEnabled || string.IsNullOrWhiteSpace(testRecipient)) return Results.Conflict(new ApiError("Test notification retry is unavailable."));
    var changed = await WhatsAppOutboxStore.RetryDeadLetterTestAsync(db, id, testRecipient,
        DateTimeOffset.UtcNow.ToUnixTimeSeconds(), context.RequestAborted, AuditTrail.ActorFrom(context.User));
    return changed ? Results.Ok(new { message = "Eligible test notification queued in the separate test flow." })
        : Results.Conflict(new ApiError("Retry requires an unexpired, consented test-recipient dead letter with no provider acceptance. Business drafts and unknown outcomes cannot be retried."));
}).RequireAuthorization("BossAdmin");

backOffice.MapPost("/whatsapp/queue/{id:guid}/suppress", async (Guid id, AppDbContext db, HttpContext context) =>
{
    if (!whatsappCaptureEnabled) return Results.Conflict(new ApiError("WhatsApp event capture is disabled."));
    return await WhatsAppAdministration.SuppressAsync(db, id, AuditTrail.ActorFrom(context.User), context.RequestAborted)
        ? Results.Ok(new { message = "Pending notification suppressed." })
        : Results.Conflict(new ApiError("Only pending notifications can be suppressed. A submitted message cannot be recalled."));
}).RequireAuthorization("BossAdmin");

// Shared staff calendar excludes finance, leave reason and trip details; customer contact remains role-scoped.
backOffice.MapPost("/operations-calendar/tasks", async (CalendarTaskRequest request, AppDbContext db, UserManager<AppUser> userManager, HttpContext context, CancellationToken cancellationToken) =>
{
    if (!CalendarTaskRules.CanManage(context.User)) return Results.Forbid();
    var validationError = CalendarTaskRules.Validate(request);
    if (validationError is not null) return Results.BadRequest(new ApiError(validationError));

    var assignee = await CalendarTaskRules.ResolveActiveAssigneeAsync(userManager, request.AssignedToUserId);
    if (assignee is null) return Results.BadRequest(new ApiError("Select an existing active staff member."));

    var actorUserId = StaffIdentity.CurrentUserId(context);
    var task = new CalendarTask
    {
        Title = request.Title.Trim(),
        Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim(),
        StartDate = request.StartDate,
        EndDate = request.EndDate,
        StartTime = request.StartTime,
        EndTime = request.EndTime,
        AssignedToUserId = assignee.Id,
        AssignedToName = assignee.DisplayName,
        CreatedByUserId = actorUserId,
        CreatedByName = AuditTrail.ActorFrom(context.User),
        CreatedAt = DateTime.UtcNow
    };
    db.CalendarTasks.Add(task);
    ApiAudit.Add(db, context.User, "calendarTask.created", nameof(CalendarTask), task.Id);
    await db.SaveChangesAsync(cancellationToken);
    return Results.Created($"/api/operations-calendar/tasks/{task.Id}", new { task, notificationEvent = CalendarTaskRules.ToNotificationEvent(task) });
}).RequireAuthorization("BossAdmin");

backOffice.MapPut("/operations-calendar/tasks/{id:guid}/status", async (Guid id, CalendarTaskStatusRequest request, AppDbContext db, HttpContext context, CancellationToken cancellationToken) =>
{
    if (!CalendarTaskRules.CanManage(context.User)) return Results.Forbid();
    if (!CalendarTaskRules.IsSupportedStatus(request.Status)) return Results.BadRequest(new ApiError("Unsupported calendar task status."));

    var existing = await db.CalendarTasks.FirstOrDefaultAsync(task => task.Id == id, cancellationToken);
    if (existing is null) return Results.NotFound();
    var updated = existing with
    {
        Status = request.Status,
        CompletedAt = request.Status == CalendarTaskStatus.Done ? DateTime.UtcNow : null,
        CompletedByUserId = request.Status == CalendarTaskStatus.Done ? StaffIdentity.CurrentUserId(context) : null
    };
    db.Entry(existing).CurrentValues.SetValues(updated);
    ApiAudit.Add(db, context.User, "calendarTask.statusUpdated", nameof(CalendarTask), existing.Id);
    await db.SaveChangesAsync(cancellationToken);
    return Results.Ok(updated);
}).RequireAuthorization("BossAdmin");

backOffice.MapGet("/operations-calendar", async (DateOnly from, DateOnly to, AppDbContext db, UserManager<AppUser> userManager, HttpContext context) =>
{
    if (to < from || to.DayNumber - from.DayNumber > 92)
        return Results.BadRequest(new ApiError("Calendar range must be valid and no longer than 93 days."));
    var deliveries = await (from delivery in db.DeliverySchedules.AsNoTracking()
                            join vehicle in db.Vehicles.AsNoTracking() on delivery.VehicleId equals vehicle.Id
                            where delivery.ScheduledDate >= @from && delivery.ScheduledDate <= to && delivery.Status != DeliveryStatus.Cancelled
                            select new { delivery.Id, delivery.CustomerId, vehicle.PlateNumber, vehicle.Year, vehicle.Make, vehicle.Model, delivery.ScheduledDate, delivery.ScheduledTime, delivery.Status }).ToListAsync();
    var inspections = await (from inspection in db.InspectionRecords.AsNoTracking()
                             join vehicle in db.Vehicles.AsNoTracking() on inspection.VehicleId equals vehicle.Id
                             where inspection.AppointmentDate >= @from && inspection.AppointmentDate <= to && inspection.Status == InspectionStatus.Booked
                             select new { inspection.Id, inspection.AppointmentDate, inspection.AppointmentTime, inspection.Status, vehicle.PlateNumber, vehicle.Year, vehicle.Make, vehicle.Model }).ToListAsync();
    var customerIds = deliveries.Where(item => item.CustomerId.HasValue).Select(item => item.CustomerId!.Value).Distinct().ToList();
    var customers = await db.Customers.AsNoTracking().Where(customer => customerIds.Contains(customer.Id)).ToDictionaryAsync(customer => customer.Id);
    var roles = SeedData.Roles.Where(context.User.IsInRole).ToArray();
    var staff = await userManager.Users.AsNoTracking().ToDictionaryAsync(user => user.Id, user => user.DisplayName);
    var leaves = await db.HrLeaveRequests.AsNoTracking().Where(item => item.Status == HrLeaveStatus.Approved && item.StartDate <= to && item.EndDate >= from).ToListAsync();
    var trips = await db.HrBusinessTrips.AsNoTracking().Where(item => item.Status == HrBusinessTripStatus.Approved && item.StartDate <= to && item.EndDate >= from).ToListAsync();
    var holidays = await db.HrPublicHolidays.AsNoTracking().Where(item => item.StateCode == "JHR" && item.Date >= from && item.Date <= to).ToListAsync();
    var taskQuery = db.CalendarTasks.AsNoTracking().Where(item => item.StartDate <= to && item.EndDate >= from);
    if (!context.User.IsInRole("BossAdmin"))
    {
        var currentUserId = StaffIdentity.CurrentUserId(context);
        taskQuery = taskQuery.Where(item => item.AssignedToUserId == currentUserId);
    }
    var tasks = await taskQuery.ToListAsync();
    var events = deliveries.Select(item => { var customer = OperationsCalendarPrivacy.CustomerContext(item.CustomerId.HasValue ? customers.GetValueOrDefault(item.CustomerId.Value) : null, roles); return new { Id = item.Id.ToString(), Kind = "Delivery", AvailabilityKind = (string?)null, Title = item.PlateNumber, VehicleYear = (int?)item.Year, VehicleMake = (string?)item.Make, VehicleModel = (string?)item.Model, StartDate = item.ScheduledDate, EndDate = item.ScheduledDate, Time = item.ScheduledTime?.ToString("HH:mm"), StartTime = item.ScheduledTime?.ToString("HH:mm"), EndTime = (string?)null, Status = (string?)item.Status.ToString(), CustomerName = (string?)customer.Name, CustomerContact = customer.Contact, CustomerAccess = (string?)customer.Access, AssignedToUserId = (string?)null, AssignedToName = (string?)null, Description = (string?)null }; }).ToList();
    events.AddRange(inspections.Select(item => new { Id = item.Id.ToString(), Kind = "Inspection", AvailabilityKind = (string?)null, Title = item.PlateNumber, VehicleYear = (int?)item.Year, VehicleMake = (string?)item.Make, VehicleModel = (string?)item.Model, StartDate = item.AppointmentDate, EndDate = item.AppointmentDate, Time = item.AppointmentTime?.ToString("HH:mm"), StartTime = item.AppointmentTime?.ToString("HH:mm"), EndTime = (string?)null, Status = (string?)item.Status.ToString(), CustomerName = (string?)null, CustomerContact = (string?)null, CustomerAccess = (string?)null, AssignedToUserId = (string?)null, AssignedToName = (string?)null, Description = (string?)null }));
    events.AddRange(CalendarLeaveRules.MergeOverlapping(leaves).Select(item => new { Id = item.Id.ToString(), Kind = "Busy", AvailabilityKind = (string?)"Leave", Title = staff.GetValueOrDefault(item.StaffUserId, "Staff"), VehicleYear = (int?)null, VehicleMake = (string?)null, VehicleModel = (string?)null, StartDate = item.StartDate < from ? from : item.StartDate, EndDate = item.EndDate > to ? to : item.EndDate, Time = (string?)null, StartTime = (string?)null, EndTime = (string?)null, Status = (string?)null, CustomerName = (string?)null, CustomerContact = (string?)null, CustomerAccess = (string?)null, AssignedToUserId = (string?)null, AssignedToName = (string?)null, Description = (string?)null }));
    events.AddRange(trips.Select(item => new { Id = item.Id.ToString(), Kind = "Busy", AvailabilityKind = (string?)"BusinessTrip", Title = staff.GetValueOrDefault(item.StaffUserId, "Staff"), VehicleYear = (int?)null, VehicleMake = (string?)null, VehicleModel = (string?)null, StartDate = item.StartDate < from ? from : item.StartDate, EndDate = item.EndDate > to ? to : item.EndDate, Time = (string?)null, StartTime = (string?)null, EndTime = (string?)null, Status = (string?)null, CustomerName = (string?)null, CustomerContact = (string?)null, CustomerAccess = (string?)null, AssignedToUserId = (string?)null, AssignedToName = (string?)null, Description = (string?)null }));
    events.AddRange(holidays.Select(item => new { Id = $"holiday-{item.Id}", Kind = "Holiday", AvailabilityKind = (string?)null, Title = item.Name, VehicleYear = (int?)null, VehicleMake = (string?)null, VehicleModel = (string?)null, StartDate = item.Date, EndDate = item.Date, Time = (string?)null, StartTime = (string?)null, EndTime = (string?)null, Status = (string?)null, CustomerName = (string?)null, CustomerContact = (string?)null, CustomerAccess = (string?)null, AssignedToUserId = (string?)null, AssignedToName = (string?)null, Description = (string?)(item.IsSubstitute ? $"Replacement day · {item.SourceTitle}" : item.SourceTitle) }));
    events.AddRange(tasks.Select(item => new { Id = item.Id.ToString(), Kind = "Task", AvailabilityKind = (string?)null, Title = item.Title, VehicleYear = (int?)null, VehicleMake = (string?)null, VehicleModel = (string?)null, StartDate = item.StartDate, EndDate = item.EndDate, Time = item.StartTime?.ToString("HH:mm"), StartTime = item.StartTime?.ToString("HH:mm"), EndTime = item.EndTime?.ToString("HH:mm"), Status = (string?)item.Status.ToString(), CustomerName = (string?)null, CustomerContact = (string?)null, CustomerAccess = (string?)null, AssignedToUserId = (string?)item.AssignedToUserId, AssignedToName = (string?)item.AssignedToName, Description = item.Description }));
    var officeDays = await HrOfficeAdminDutyEndpoints.ReadSharedDaysAsync(from, to, db, context.RequestAborted);
    events.AddRange(officeDays.Select(day => new
    {
        Id = $"office-{day.DutyId}-{day.Date:yyyyMMdd}", Kind = day.IsRest ? "Busy" : "OfficeAdminDuty",
        AvailabilityKind = day.IsRest ? "CompensatoryRest" : (string?)null, Title = staff.GetValueOrDefault(day.StaffUserId, "Staff"),
        VehicleYear = (int?)null, VehicleMake = (string?)null, VehicleModel = (string?)null,
        StartDate = day.Date, EndDate = day.Date, Time = (string?)null, StartTime = (string?)null, EndTime = (string?)null,
        Status = day.NeedsReview ? "CheckRoster" : (string?)null, CustomerName = (string?)null, CustomerContact = (string?)null, CustomerAccess = (string?)null,
        AssignedToUserId = (string?)null, AssignedToName = (string?)null, Description = (string?)null
    }));
    return Results.Ok(events.OrderBy(item => item.StartDate).ThenBy(item => item.Time).ThenBy(item => item.Title));
});

backOffice.MapGet("/vehicles", async (AppDbContext db, HttpContext context) =>
{
    var vehicles = await db.Vehicles.AsNoTracking()
        .OrderBy(vehicle => vehicle.IntakeAt == null)
        .ThenByDescending(vehicle => vehicle.IntakeAt)
        .ThenByDescending(vehicle => vehicle.IntakeDate)
        .ThenByDescending(vehicle => vehicle.Id)
        .ToListAsync();
    var repairCostsByVehicle = VehicleRepairCosts.ByVehicle(await db.RepairJobs.AsNoTracking().ToListAsync());
    var canViewPrivateFields = context.User.IsInRole("BossAdmin");
    return Results.Ok(vehicles.Select(vehicle => BackOfficeVehicleResponses.ToResponse(
        vehicle,
        canViewPrivateFields,
        VehicleRepairCosts.EffectiveCost(vehicle, repairCostsByVehicle))));
}).RequireAuthorization("VehicleRead");
backOffice.MapGet("/vehicles/stock-export", async (string? source, bool? includeSold, string? format, AppDbContext db, HttpContext context) =>
{
    if (format is not (null or "xlsx" or "pdf")) return Results.BadRequest(new ApiError("Select Excel or PDF."));
    VehiclePurchaseSource? purchaseSource = null;
    if (!string.IsNullOrWhiteSpace(source) && !string.Equals(source, "all", StringComparison.OrdinalIgnoreCase))
    {
        purchaseSource = source.Trim().ToUpperInvariant() switch
        {
            "MY" => VehiclePurchaseSource.Carro,
            "CAR" => VehiclePurchaseSource.Carsome,
            "YS" => VehiclePurchaseSource.YSHeng,
            "KLG" => VehiclePurchaseSource.KSA,
            _ when Enum.TryParse<VehiclePurchaseSource>(source, true, out var parsed) => parsed,
            _ => null
        };
        if (!purchaseSource.HasValue) return Results.BadRequest(new ApiError("Select a supported purchase source: all, MY, CAR, YS, or KLG."));
    }

    var vehicles = await db.Vehicles.AsNoTracking().ToListAsync();
    var settlements = await db.SettlementReminders.AsNoTracking().ToListAsync();
    var filter = new StockListExportFilter(purchaseSource, includeSold == true);
    var reportDate = BusinessClock.Today();
    var pdf = format == "pdf";
    var content = pdf ? StockListPdf.Export(vehicles, settlements, filter, reportDate) : StockListExport.Export(vehicles, settlements, filter);
    var filterLabel = purchaseSource.HasValue ? StockListExport.SourceCode(purchaseSource.Value).ToLowerInvariant() : "all";
    ApiAudit.Add(db, context.User, pdf ? "vehicle.stockListPdfExported" : "vehicle.stockListExported", $"StockListExport[{filterLabel}]", Guid.Empty);
    await db.SaveChangesAsync();
    if (pdf) return Results.File(content, "application/pdf", $"stock-list-{filterLabel}-{reportDate:yyyyMMdd}.pdf");
    return Results.File(content, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"stock-list-{filterLabel}-{reportDate:yyyyMMdd}.xlsx");
}).RequireAuthorization("BossAdmin");
backOffice.MapGet("/vehicle-catalog/models", async (AppDbContext db) =>
    await db.VehicleCatalogModels.AsNoTracking()
        .OrderBy(item => item.Make)
        .ThenBy(item => item.Model)
        .ToListAsync()).RequireAuthorization("Vehicles");
backOffice.MapPost("/vehicle-catalog/models", async (VehicleCatalogModelRequest request, AppDbContext db, HttpContext context) =>
{
    var item = VehicleCatalogRules.Create(request);
    var validation = VehicleCatalogRules.Validate(item);
    if (!validation.IsValid) return Results.BadRequest(validation);
    if (VehicleCatalogRules.IsDuplicate(item, await db.VehicleCatalogModels.AsNoTracking().ToListAsync()))
    {
        return Results.BadRequest(new ValidationResult([new("catalog_model_duplicate", "This make and model already exists in the catalogue.")]));
    }

    db.VehicleCatalogModels.Add(item);
    ApiAudit.Add(db, context.User, "vehicleCatalogModel.created", nameof(VehicleCatalogModel), item.Id);
    await db.SaveChangesAsync();
    return Results.Created($"/api/vehicle-catalog/models/{item.Id}", item);
}).RequireAuthorization("Vehicles");
backOffice.MapPut("/vehicle-catalog/models/{id:guid}", async (Guid id, VehicleCatalogModelRequest request, AppDbContext db, HttpContext context) =>
{
    var existing = await db.VehicleCatalogModels.FirstOrDefaultAsync(item => item.Id == id);
    if (existing is null) return Results.NotFound();

    var item = VehicleCatalogRules.Update(existing, request);
    var validation = VehicleCatalogRules.Validate(item);
    if (!validation.IsValid) return Results.BadRequest(validation);
    if (VehicleCatalogRules.IsDuplicate(item, await db.VehicleCatalogModels.AsNoTracking().ToListAsync()))
    {
        return Results.BadRequest(new ValidationResult([new("catalog_model_duplicate", "This make and model already exists in the catalogue.")]));
    }

    db.VehicleCatalogModels.Update(item);
    ApiAudit.Add(db, context.User, "vehicleCatalogModel.updated", nameof(VehicleCatalogModel), item.Id);
    await db.SaveChangesAsync();
    return Results.Ok(item);
}).RequireAuthorization("Vehicles");
backOffice.MapGet("/vehicle-lookup", async (AppDbContext db, HttpContext context) =>
{
    var vehicles = await db.Vehicles.AsNoTracking().OrderBy(vehicle => vehicle.PlateNumber).ToListAsync();
    var loans = await db.LoanApplications.AsNoTracking().ToListAsync();
    return vehicles.Select(vehicle => BackOfficeVehicleLookup.ToResponse(vehicle, context.User.IsInRole("BossAdmin")) with
    {
        DeliveryEligible = LoanDeliveryEligibilityRules.ValidateForCreate(vehicle, loans).IsValid
    });
}).RequireAuthorization("VehicleRead");
backOffice.MapGet("/finance/vehicle-options", async (AppDbContext db) =>
    (await db.Vehicles.AsNoTracking().Where(vehicle => vehicle.BossConfirmed).OrderBy(vehicle => vehicle.PlateNumber).ToListAsync())
        .Select(FinanceVehicleOptions.ToResponse)).RequireAuthorization("Finance");
backOffice.MapPost("/owner-intakes/identity-card-preview", async (IFormFile file, AppDbContext db, HttpContext context, IOcrExtractor extractor, AiUsageQuotaService aiUsageQuota, CancellationToken cancellationToken) =>
{
    var roles = SeedData.Roles.Where(context.User.IsInRole);
    if (!DepartmentAccess.CanUploadDocument(roles, FileCategory.IdentityCard)) return Results.Forbid();
    if (!UploadPolicy.IsAllowed(FileCategory.IdentityCard, file.Length))
    {
        return Results.BadRequest(new ValidationResult([new ValidationError("identity_card_size_invalid", "Identity card photo must be between 1 byte and 10 MB.")]));
    }

    await using var stream = file.OpenReadStream();
    using var memory = new MemoryStream();
    await stream.CopyToAsync(memory, cancellationToken);
    var bytes = memory.ToArray();
    var contentValidation = UploadPolicy.ValidateOcrImageContent(file.FileName, file.ContentType, bytes);
    if (!contentValidation.Result.IsValid) return Results.BadRequest(contentValidation.Result);

    var previewDocument = new DocumentBlob
    {
        Category = FileCategory.IdentityCard,
        OwnershipType = DocumentOwnershipType.Seller,
        FileName = file.FileName,
        MimeType = contentValidation.MimeType!,
        Content = bytes,
        Checksum = Convert.ToHexString(SHA256.HashData(bytes)),
        UploadedBy = UploadMetadata.UploaderFrom(context.User)
    };
    var reservation = await aiUsageQuota.ReserveOcrAsync(previewDocument.Id, StaffIdentity.CurrentUserId(context), cancellationToken);
    if (!reservation.IsAllowed)
    {
        return Results.Json(new ApiError(reservation.Message ?? "OCR is unavailable."), statusCode: StatusCodes.Status429TooManyRequests);
    }

    try
    {
        var extraction = await extractor.AnalyzeAsync(previewDocument, await db.Vehicles.AsNoTracking().ToListAsync(), cancellationToken);
        await aiUsageQuota.MarkCompletedAsync(reservation.UsageRecordId!.Value, true, cancellationToken);
        var existingOwner = ContactRules.FindOwnerByIcNumber(
            extraction.Fields.GetValueOrDefault("icNumber"),
            await db.Owners.AsNoTracking().ToListAsync());
        ApiAudit.Add(db, context.User, "owner.identityCard.previewed", "OwnerIdentityCardPreview", previewDocument.Id);
        await db.SaveChangesAsync(cancellationToken);
        return Results.Ok(new OwnerIdentityCardPreviewResponse(extraction, existingOwner));
    }
    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
    {
        await aiUsageQuota.MarkCompletedAsync(reservation.UsageRecordId!.Value, false, CancellationToken.None);
        throw;
    }
    catch (Exception)
    {
        await aiUsageQuota.MarkCompletedAsync(reservation.UsageRecordId!.Value, false, cancellationToken);
        var fallback = new OcrExtractionResult(
            FileCategory.IdentityCard,
            0m,
            [],
            [],
            "",
            ["Automatic reading was unavailable. Enter and confirm the previous owner details manually."]);
        ApiAudit.Add(db, context.User, "owner.identityCard.previewFailed", "OwnerIdentityCardPreview", previewDocument.Id);
        await db.SaveChangesAsync(cancellationToken);
        return Results.Ok(new OwnerIdentityCardPreviewResponse(fallback, null));
    }
}).DisableAntiforgery().RequireAuthorization("Vehicles");
backOffice.MapPost("/vehicle-intakes/voc-preview", async (IFormFile file, AppDbContext db, HttpContext context, IOcrExtractor extractor, AiUsageQuotaService aiUsageQuota, CancellationToken cancellationToken) =>
{
    var roles = SeedData.Roles.Where(context.User.IsInRole);
    if (!DepartmentAccess.CanUploadDocument(roles, FileCategory.Voc)) return Results.Forbid();
    if (!UploadPolicy.IsAllowed(FileCategory.Voc, file.Length))
    {
        return Results.BadRequest(new ValidationResult([new ValidationError("voc_size_invalid", "VOC files must be between 1 byte and 10 MB.")]));
    }

    await using var stream = file.OpenReadStream();
    using var memory = new MemoryStream();
    await stream.CopyToAsync(memory, cancellationToken);
    var bytes = memory.ToArray();
    var contentValidation = UploadPolicy.ValidateVehicleIntakeVocContent(file.FileName, file.ContentType, bytes);
    if (!contentValidation.Result.IsValid) return Results.BadRequest(contentValidation.Result);

    var previewDocument = new DocumentBlob
    {
        Category = FileCategory.Voc,
        OwnershipType = DocumentOwnershipType.Seller,
        FileName = file.FileName,
        MimeType = contentValidation.MimeType!,
        Content = bytes,
        Checksum = Convert.ToHexString(SHA256.HashData(bytes)),
        UploadedBy = UploadMetadata.UploaderFrom(context.User)
    };
    var reservation = await aiUsageQuota.ReserveOcrAsync(previewDocument.Id, StaffIdentity.CurrentUserId(context), cancellationToken);
    if (!reservation.IsAllowed)
    {
        return Results.Json(new ApiError(reservation.Message ?? "OCR is unavailable."), statusCode: StatusCodes.Status429TooManyRequests);
    }

    try
    {
        var extraction = await extractor.AnalyzeAsync(previewDocument, await db.Vehicles.AsNoTracking().ToListAsync(), cancellationToken);
        await aiUsageQuota.MarkCompletedAsync(reservation.UsageRecordId!.Value, true, cancellationToken);
        ApiAudit.Add(db, context.User, "vehicleIntake.voc.previewed", "VehicleIntakeVocPreview", previewDocument.Id);
        await db.SaveChangesAsync(cancellationToken);
        return Results.Ok(new { result = extraction });
    }
    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
    {
        await aiUsageQuota.MarkCompletedAsync(reservation.UsageRecordId!.Value, false, CancellationToken.None);
        throw;
    }
    catch (Exception)
    {
        await aiUsageQuota.MarkCompletedAsync(reservation.UsageRecordId!.Value, false, cancellationToken);
        var fallback = new OcrExtractionResult(
            FileCategory.Voc,
            0m,
            [],
            [],
            "",
            ["Automatic reading was unavailable. Enter or keep the vehicle details manually."]);
        ApiAudit.Add(db, context.User, "vehicleIntake.voc.previewFailed", "VehicleIntakeVocPreview", previewDocument.Id);
        await db.SaveChangesAsync(cancellationToken);
        return Results.Ok(new { result = fallback });
    }
}).DisableAntiforgery().RequireAuthorization("Vehicles");
backOffice.MapPost("/vehicle-intakes", VehicleIntake.CreateAsync)
    .DisableAntiforgery().RequireAuthorization("Vehicles");
backOffice.MapPost("/vehicles", async (Vehicle vehicle, AppDbContext db, HttpContext context) =>
{
    var canViewPrivateFields = context.User.IsInRole("BossAdmin");
    if (!canViewPrivateFields)
    {
        vehicle = vehicle with
        {
            PurchasePrice = 0,
            ModifiedPurchasePrice = null,
            AdditionalCharges = 0,
            RefurbishmentTotal = 0,
            CommissionTotal = 0,
            OutstationPickupAllowance = 0,
            OutstationPickupScheduledAt = null,
            OutstationPickupBookingSlip = null,
            DealerProcessingFee = null,
            DealerTrailerFee = null,
            DealerParkingFee = null,
            DealerLateCharge = null,
            DealerDiscount = null,
            DealerTrailerFeeDocumentId = null, DealerParkingFeeDocumentId = null,
            DealerLateChargeDocumentId = null, DealerDiscountDocumentId = null,
            BossConfirmed = false
        };
    }
    vehicle = vehicle with { RepairCost = null, SalesAgentUserId = null, SalesAgentName = null, HasBankDebt = null, SaleKind = null, SaleKindCustomerId = null };
    vehicle = VehicleRules.NormalizeDateTimes(vehicle with { IntakeAt = vehicle.IntakeAt ?? DateTime.UtcNow });
    vehicle = VehicleRules.NormalizeModifiedPurchasePrice(vehicle);
    var workflowStatusValidation = VehicleWorkflowRules.ValidateCreate(vehicle);
    if (!workflowStatusValidation.IsValid) return Results.BadRequest(workflowStatusValidation);
    var approvalValidation = VehicleApprovalRules.ValidateCreate(vehicle, context.User.IsInRole("BossAdmin"));
    if (!approvalValidation.IsValid) return Results.Json(approvalValidation, statusCode: StatusCodes.Status403Forbidden);
    vehicle = VehicleApprovalRules.EnforceVisibility(vehicle);
    var validation = VehicleRules.ValidateCreate(vehicle);
    if (!validation.IsValid) return Results.BadRequest(validation);
    var catalogSelection = VehicleCatalogRules.FindActiveSelection(
        vehicle.Make,
        vehicle.Model,
        await db.VehicleCatalogModels.AsNoTracking().ToListAsync());
    var catalogSelectionValidation = VehicleCatalogRules.ValidateSelection(catalogSelection);
    if (!catalogSelectionValidation.IsValid) return Results.BadRequest(catalogSelectionValidation);
    vehicle = VehicleCatalogRules.ApplyCanonicalSelection(vehicle, catalogSelection!);
    var contactLinkValidation = VehicleRules.ValidateContactLinks(
        vehicle,
         await db.Customers.AsNoTracking().ToListAsync(),
         await db.Owners.AsNoTracking().ToListAsync(),
         await db.LoanApplications.AsNoTracking().ToListAsync(),
         requireOwner: true);
    if (!contactLinkValidation.IsValid) return Results.BadRequest(contactLinkValidation);
    var uniquePlateValidation = VehicleRules.ValidateUniquePlate(vehicle, await db.Vehicles.AsNoTracking().ToListAsync());
    if (!uniquePlateValidation.IsValid) return Results.BadRequest(uniquePlateValidation);
    var feeEvidenceValidation = DealerFeeEvidence.Validate(vehicle, null, []);
    if (!feeEvidenceValidation.IsValid) return Results.BadRequest(feeEvidenceValidation);
    db.Vehicles.Add(vehicle);
    StockMovementAudit.AddInitial(db, vehicle, context.User, "Vehicle intake created");
    ApiAudit.Add(db, context.User, "vehicle.created", nameof(Vehicle), vehicle.Id);
    if (vehicle.BossConfirmed)
    {
        ApiAudit.Add(db, context.User, "vehicle.approved", nameof(Vehicle), vehicle.Id);
    }
    await WhatsAppWorkflowEvents.StageAsync(db, WhatsAppWorkflowEvents.Intake, vehicle.Id, 1, vehicle,
        AuditTrail.ActorFrom(context.User), DateTimeOffset.UtcNow.ToUnixTimeSeconds());
    await db.SaveChangesAsync();
    return Results.Created($"/api/vehicles/{vehicle.Id}", BackOfficeVehicleResponses.ToResponse(vehicle, canViewPrivateFields));
}).RequireAuthorization("Vehicles");
backOffice.MapPut("/vehicles/{id:guid}", async (Guid id, Vehicle update, AppDbContext db, HttpContext context) =>
{
    update = update with { RepairCost = null };
    update = VehicleRules.NormalizeDateTimes(update);
    if (id != update.Id) return Results.BadRequest(ApiErrors.RouteIdMismatch("vehicle"));
    await using var vehicleTransaction = await DeliveryConcurrencyLock.BeginVehiclesAsync(db, [id]);
    var existingVehicle = await db.Vehicles.FirstOrDefaultAsync(item => item.Id == id);
    if (existingVehicle is null) return Results.NotFound();
    var existingSnapshot = existingVehicle with { };
    update = update with { SaleKind = existingSnapshot.CustomerId == update.CustomerId ? existingSnapshot.SaleKind : null, SaleKindCustomerId = existingSnapshot.CustomerId == update.CustomerId ? existingSnapshot.SaleKindCustomerId : null };
    if ((existingSnapshot.CustomerId != update.CustomerId || existingSnapshot.PlateNumber != update.PlateNumber ||
         existingSnapshot.StockOwner != update.StockOwner) && await BookingDeposits.HasActiveAsync(db, id))
        return Results.Conflict(new ApiError("Reverse the active booking deposit before changing its confirmed buyer, plate or stock owner."));
    if ((existingSnapshot.OwnerId != update.OwnerId || existingSnapshot.PurchaseSource != update.PurchaseSource ||
         existingSnapshot.StockOwner != update.StockOwner || existingSnapshot.PlateNumber != update.PlateNumber) &&
        await TradeInCredits.HasActiveReservationsAsync(db, id))
        return Results.Conflict(new ApiError("Reverse the active trade-in credit before changing the trade-in vehicle's seller, acquisition source, owner company, or plate."));
    var canViewPrivateFields = context.User.IsInRole("BossAdmin");
    if (!canViewPrivateFields)
    {
        update = update with
        {
            PurchasePrice = existingSnapshot.PurchasePrice,
            ModifiedPurchasePrice = existingSnapshot.ModifiedPurchasePrice,
            AdditionalCharges = existingSnapshot.AdditionalCharges,
            RefurbishmentTotal = existingSnapshot.RefurbishmentTotal,
            CommissionTotal = existingSnapshot.CommissionTotal,
            OutstationPickupAllowance = existingSnapshot.OutstationPickupAllowance,
            OutstationPickupScheduledAt = existingSnapshot.OutstationPickupScheduledAt,
            OutstationPickupBookingSlip = existingSnapshot.OutstationPickupBookingSlip,
            DealerProcessingFee = existingSnapshot.DealerProcessingFee,
            DealerTrailerFee = existingSnapshot.DealerTrailerFee,
            DealerParkingFee = existingSnapshot.DealerParkingFee,
            DealerLateCharge = existingSnapshot.DealerLateCharge,
            DealerDiscount = existingSnapshot.DealerDiscount,
            DealerTrailerFeeDocumentId = existingSnapshot.DealerTrailerFeeDocumentId,
            DealerParkingFeeDocumentId = existingSnapshot.DealerParkingFeeDocumentId,
            DealerLateChargeDocumentId = existingSnapshot.DealerLateChargeDocumentId,
            DealerDiscountDocumentId = existingSnapshot.DealerDiscountDocumentId,
            BossConfirmed = existingSnapshot.BossConfirmed
        };
    }
    update = update with
    {
        HasBankDebt = existingSnapshot.HasBankDebt,
        IntakeAt = update.IntakeAt ?? existingSnapshot.IntakeAt,
        IntakeDate = update.IntakeAt is null ? existingSnapshot.IntakeDate : update.IntakeDate
    };
    update = VehicleRules.NormalizeModifiedPurchasePrice(update with
    {
        ModifiedPurchasePrice = update.ModifiedPurchasePrice ?? existingSnapshot.ModifiedPurchasePrice
    });
    var cashHandover = await db.CashHandovers.AsNoTracking().FirstOrDefaultAsync(item => item.VehicleId == id && item.BookingDepositId == null);
    var cashCustomerLockValidation = CashCustodyRules.ValidateVehicleUpdate(existingSnapshot, update, cashHandover);
    if (!cashCustomerLockValidation.IsValid) return Results.BadRequest(cashCustomerLockValidation);
    var sellingPriceChanged = VehicleApprovalRules.IsSellingPriceChange(existingSnapshot, update);
    var vehiclePayments = await db.PaymentRecords.AsNoTracking().Where(payment => payment.VehicleId == id).ToListAsync();
    var repricingLockValidation = VehicleApprovalRules.ValidateRepricingReceivableLock(existingSnapshot, update, vehiclePayments);
    if (!repricingLockValidation.IsValid) return Results.Conflict(repricingLockValidation);
    if (existingSnapshot.CustomerId != update.CustomerId &&
        vehiclePayments.Any(item => item.FinanceWorkflowVersion == 2))
    {
        return Results.BadRequest(new ValidationResult([new ValidationError(
            "finance_v2_buyer_locked",
            "The confirmed buyer cannot be changed after a Finance V2 receivable has been prepared.")]));
    }
    var receivableBuyerValidation = FinanceV2Rules.ValidateReceivableBuyer(
        update.CustomerId,
        vehiclePayments);
    if (!receivableBuyerValidation.IsValid) return Results.Conflict(receivableBuyerValidation);
    var customerLockValidation = DeliveryMutationRules.ValidateVehicleCustomerChange(
        existingSnapshot,
        update,
        await db.DeliverySchedules.AsNoTracking().Where(delivery => delivery.VehicleId == id).ToListAsync());
    if (!customerLockValidation.IsValid) return Results.BadRequest(customerLockValidation);
    var workflowStatusValidation = VehicleWorkflowRules.ValidateUpdate(existingSnapshot, update);
    if (!workflowStatusValidation.IsValid) return Results.BadRequest(workflowStatusValidation);
    var canApprove = context.User.IsInRole("BossAdmin");
    var approvalValidation = VehicleApprovalRules.ValidateUpdate(existingSnapshot, update, canApprove);
    if (!approvalValidation.IsValid) return Results.Json(approvalValidation, statusCode: StatusCodes.Status403Forbidden);
    update = VehicleApprovalRules.EnforceRepricingApproval(existingSnapshot, update);
    update = VehicleApprovalRules.EnforceVisibility(update);
    var validation = VehicleRules.ValidateIntake(update, existingSnapshot);
    if (!validation.IsValid) return Results.BadRequest(validation);
    if (VehicleCatalogRules.HasSelectionChanged(existingSnapshot, update))
    {
        var catalogSelection = VehicleCatalogRules.FindActiveSelection(
            update.Make,
            update.Model,
            await db.VehicleCatalogModels.AsNoTracking().ToListAsync());
        var catalogSelectionValidation = VehicleCatalogRules.ValidateSelection(catalogSelection);
        if (!catalogSelectionValidation.IsValid) return Results.BadRequest(catalogSelectionValidation);
        update = VehicleCatalogRules.ApplyCanonicalSelection(update, catalogSelection!);
    }
    var contactLinkValidation = VehicleRules.ValidateContactLinks(
        update,
        await db.Customers.AsNoTracking().ToListAsync(),
        await db.Owners.AsNoTracking().ToListAsync(),
        await db.LoanApplications.AsNoTracking().ToListAsync());
    if (!contactLinkValidation.IsValid) return Results.BadRequest(contactLinkValidation);
    var uniquePlateValidation = VehicleRules.ValidateUniquePlate(update, await db.Vehicles.AsNoTracking().ToListAsync());
    if (!uniquePlateValidation.IsValid) return Results.BadRequest(uniquePlateValidation);
    var feeEvidence = await db.DocumentBlobs.AsNoTracking().Where(document => document.VehicleId == id && document.Category == FileCategory.PurchaseInvoice)
        .Select(document => new DocumentBlob { Id = document.Id, VehicleId = document.VehicleId, Category = document.Category }).ToListAsync();
    var feeEvidenceValidation = DealerFeeEvidence.Validate(update, existingSnapshot, feeEvidence);
    if (!feeEvidenceValidation.IsValid) return Results.BadRequest(feeEvidenceValidation);
    var changedFeeDocumentIds = new[]
    {
        (update.DealerTrailerFee, update.DealerTrailerFeeDocumentId, existingSnapshot.DealerTrailerFee, existingSnapshot.DealerTrailerFeeDocumentId),
        (update.DealerParkingFee, update.DealerParkingFeeDocumentId, existingSnapshot.DealerParkingFee, existingSnapshot.DealerParkingFeeDocumentId),
        (update.DealerLateCharge, update.DealerLateChargeDocumentId, existingSnapshot.DealerLateCharge, existingSnapshot.DealerLateChargeDocumentId),
        (update.DealerDiscount, update.DealerDiscountDocumentId, existingSnapshot.DealerDiscount, existingSnapshot.DealerDiscountDocumentId)
    }.Where(item => item.Item1 > 0 && item.Item2.HasValue && (item.Item1 != item.Item3 || item.Item2 != item.Item4))
        .Select(item => item.Item2!.Value).Distinct().ToArray();
    var changedFeeDocuments = await db.DocumentBlobs.AsNoTracking()
        .Where(document => document.VehicleId == id && changedFeeDocumentIds.Contains(document.Id)).ToListAsync();
    foreach (var document in changedFeeDocuments)
    {
        var contentValidation = UploadPolicy.ValidateVehicleIntakeVocContent(document.FileName, document.MimeType, document.Content);
        if (!contentValidation.Result.IsValid) return Results.BadRequest(contentValidation.Result);
    }
    db.Entry(existingVehicle).CurrentValues.SetValues(update);
    db.Entry(existingVehicle).Property(vehicle => vehicle.SalesAgentUserId).IsModified = false;
    db.Entry(existingVehicle).Property(vehicle => vehicle.SalesAgentName).IsModified = false;
    if (!canApprove && !sellingPriceChanged)
    {
        db.Entry(existingVehicle).Property(vehicle => vehicle.BossConfirmed).IsModified = false;
    }
    StockMovementAudit.AddChanges(db, existingSnapshot, update, context.User, "Vehicle record updated");
    ApiAudit.Add(db, context.User, "vehicle.updated", nameof(Vehicle), update.Id);
    if (existingSnapshot.BossConfirmed != update.BossConfirmed)
    {
        ApiAudit.Add(db, context.User, update.BossConfirmed ? "vehicle.approved" : "vehicle.approvalRevoked", nameof(Vehicle), update.Id);
    }
    await db.SaveChangesAsync();
    if (existingSnapshot.BossConfirmed != update.BossConfirmed && update.BossConfirmed)
        await WhatsAppWorkflowEvents.ResolvePublicationAsync(db, id, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
    await db.Vehicles
        .Where(vehicle => vehicle.Id == id && !vehicle.BossConfirmed && vehicle.IsPublic)
        .ExecuteUpdateAsync(setters => setters.SetProperty(vehicle => vehicle.IsPublic, false));
    await db.Entry(existingVehicle).ReloadAsync();
    await vehicleTransaction.CommitAsync();
    return Results.Ok(BackOfficeVehicleResponses.ToResponse(existingVehicle, canViewPrivateFields));
}).RequireAuthorization("Vehicles");

backOffice.MapPost("/vehicles/{id:guid}/cash-sale", async (Guid id, CashSaleRequest request, AppDbContext db, HttpContext context) =>
{
    await using var transaction = await DeliveryConcurrencyLock.BeginVehiclesAsync(db, [id]);
    var vehicle = await db.Vehicles.FirstOrDefaultAsync(item => item.Id == id);
    if (vehicle is null) return Results.NotFound();
    if (vehicle.CustomerId != request.CustomerId || vehicle.CustomerId is null || vehicle.Status == VehicleStatus.Sold)
        return Results.Conflict(new ApiError("Confirm the current buyer on an available vehicle before registering a cash sale."));
    if (!context.User.IsInRole("BossAdmin") && vehicle.SalesAgentUserId != StaffIdentity.CurrentUserId(context)) return Results.Forbid();
    if (await db.LoanApplications.AnyAsync(item => item.VehicleId == id && (item.Status == LoanStatus.Draft || item.Status == LoanStatus.Pending || item.Status == LoanStatus.Submitted || item.Status == LoanStatus.Approved || item.Status == LoanStatus.Done)))
        return Results.Conflict(new ApiError("An existing loan must be resolved before registering a cash sale."));
    var existingSales = await db.PaymentRecords.Where(item => item.VehicleId == id && item.FinanceWorkflowVersion == 2).ToListAsync();
    var existingSaleIds = existingSales.Select(item => item.Id).ToArray();
    if (existingSales.Count > 1 || existingSales.Any(item => item.CustomerId != request.CustomerId || item.SaleKind == "Financed" || !string.IsNullOrWhiteSpace(item.LoanBankReference)) ||
        await db.BankInvoices.AnyAsync(item => item.VehicleId == id) ||
        await db.FinanceInvoices.AnyAsync(item => item.VehicleId == id && ((item.LoanBankName != null && item.LoanBankName != "") || (item.LoanBankReference != null && item.LoanBankReference != ""))) ||
        await db.CollectionTransactions.AnyAsync(item => existingSaleIds.Contains(item.PaymentRecordId) && item.Method == CollectionMethod.BankDisbursement && item.Status != CollectionStatus.Reversed))
        return Results.Conflict(new ApiError("The existing sale or bank evidence must be reviewed before registering a cash sale."));
    foreach (var sale in existingSales.Where(item => item.SaleKind is null))
        db.Entry(sale).Property(item => item.SaleKind).CurrentValue = "Cash";
    var updated = vehicle with { SaleKind = "Cash", SaleKindCustomerId = request.CustomerId };
    db.Entry(vehicle).CurrentValues.SetValues(updated);
    ApiAudit.Add(db, context.User, "vehicle.cashSaleRegistered", nameof(Vehicle), id);
    await db.SaveChangesAsync();
    await transaction.CommitAsync();
    return Results.Ok(BackOfficeVehicleResponses.ToResponse(updated, context.User.IsInRole("BossAdmin")));
}).RequireAuthorization("Vehicles");

backOffice.MapPost("/vehicles/{id:guid}/request-publication-approval", async (Guid id, AppDbContext db, HttpContext context) =>
{
    await using var transaction = await DeliveryConcurrencyLock.BeginVehiclesAsync(db, [id]);
    var vehicle = await db.Vehicles.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id);
    if (vehicle is null) return Results.NotFound();
    if (vehicle.Status != VehicleStatus.Available || vehicle.BossConfirmed || vehicle.IsPublic)
        return Results.Conflict(new ApiError("Only an available, unpublished vehicle awaiting management approval can request listing approval."));
    var requestedAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    if (await WhatsAppWorkflowEvents.HasOpenPublicationRequestAsync(db, id, requestedAt))
        return Results.Conflict(new ApiError("A listing approval request is already open for this vehicle."));
    var version = await WhatsAppWorkflowEvents.NextVersionAsync(db, WhatsAppWorkflowEvents.PublicationRequest, id);
    await WhatsAppWorkflowEvents.StageAsync(db, WhatsAppWorkflowEvents.PublicationRequest, id, version, vehicle,
        AuditTrail.ActorFrom(context.User), requestedAt);
    ApiAudit.Add(db, context.User, "vehicle.publicationApprovalRequested", nameof(Vehicle), id);
    await db.SaveChangesAsync();
    await transaction.CommitAsync();
    return Results.Ok(new { message = "Listing approval requested for Admin review." });
}).RequireAuthorization("Vehicles");

backOffice.MapGet("/vehicles/{id:guid}/stock-movements", async (Guid id, AppDbContext db) =>
{
    var exists = await db.Vehicles.AsNoTracking().AnyAsync(item => item.Id == id);
    if (!exists) return Results.NotFound();

    return Results.Ok(await db.StockMovements.AsNoTracking()
        .Where(movement => movement.VehicleId == id)
        .OrderByDescending(movement => movement.CreatedAt)
        .ToListAsync());
}).RequireAuthorization("VehicleRead");

backOffice.MapPost("/vehicles/{id:guid}/photos", async (Guid id, [FromForm] IFormFile file, [FromForm] bool isRepresentativeImage, [FromForm] string? sourceName, [FromForm] string? sourceUrl, [FromForm] string? creatorAttribution, [FromForm] string? licenseName, [FromForm] string? licenseUrl, AppDbContext db, HttpContext context) =>
{
    var validation = WorkflowReferenceRules.ValidateVehicleLink(id, await db.Vehicles.AsNoTracking().ToListAsync());
    if (!validation.IsValid) return Results.BadRequest(validation);
    if (!UploadPolicy.IsAllowed(FileCategory.VehiclePhoto, file.Length)) return Results.BadRequest(new { message = "Vehicle photo exceeds 5MB limit." });
    await using var stream = file.OpenReadStream();
    using var memory = new MemoryStream();
    await stream.CopyToAsync(memory);
    var bytes = memory.ToArray();
    var thumbnail = PhotoUploadRules.CreateThumbnail(bytes);
    if (!thumbnail.IsValid) return Results.BadRequest(new ValidationResult([thumbnail.Error!]));

    var photo = new VehiclePhoto
    {
        VehicleId = id,
        FileName = file.FileName,
        MimeType = file.ContentType,
        Content = bytes,
        Thumbnail = thumbnail.Thumbnail!,
        Checksum = Convert.ToHexString(SHA256.HashData(bytes)),
        UploadedBy = UploadMetadata.UploaderFrom(context.User),
        SortOrder = (await db.VehiclePhotos.Where(item => item.VehicleId == id).MaxAsync(item => (int?)item.SortOrder) ?? -1) + 1,
        IsRepresentativeImage = isRepresentativeImage,
        SourceName = sourceName?.Trim(),
        SourceUrl = sourceUrl?.Trim(),
        CreatorAttribution = creatorAttribution?.Trim(),
        LicenseName = licenseName?.Trim(),
        LicenseUrl = licenseUrl?.Trim()
    };
    db.VehiclePhotos.Add(photo);
    ApiAudit.Add(db, context.User, "vehicle.photo.uploaded", nameof(VehiclePhoto), photo.Id);
    await db.SaveChangesAsync();
    return Results.Created($"/api/vehicles/{id}/photos/{photo.Id}", new { photo.Id, photo.FileName, photo.MimeType, photo.Checksum, photo.UploadedBy });
}).RequireAuthorization("Vehicles").DisableAntiforgery();

backOffice.MapDelete("/vehicles/{id:guid}/photos/{photoId:guid}", async (Guid id, Guid photoId, AppDbContext db, HttpContext context) =>
{
    var photo = await db.VehiclePhotos.FirstOrDefaultAsync(item => item.VehicleId == id && item.Id == photoId);
    if (photo is null)
    {
        return Results.NotFound(new ValidationResult([new ValidationError("vehicle_photo_not_found", "Vehicle photo was not found for this vehicle.")]));
    }

    db.VehiclePhotos.Remove(photo);
    ApiAudit.Add(db, context.User, "vehicle.photo.deleted", nameof(VehiclePhoto), photo.Id);
    try
    {
        await db.SaveChangesAsync();
    }
    catch (DbUpdateConcurrencyException)
    {
        return Results.NotFound(new ValidationResult([new ValidationError("vehicle_photo_not_found", "Vehicle photo was not found for this vehicle.")]));
    }

    return Results.NoContent();
}).RequireAuthorization("Vehicles");

backOffice.MapGet("/vehicles/{id:guid}/photos", async (Guid id, AppDbContext db) =>
    await db.VehiclePhotos.AsNoTracking()
        .Where(photo => photo.VehicleId == id)
        .OrderBy(photo => photo.SortOrder ?? int.MaxValue)
        .ThenByDescending(photo => photo.UploadedAt)
        .Select(photo => new { photo.Id, photo.FileName, photo.MimeType, photo.Checksum, photo.UploadedBy, photo.UploadedAt, photo.SortOrder })
        .ToListAsync());

backOffice.MapPut("/vehicles/{id:guid}/photos/order", async (Guid id, VehiclePhotoOrderRequest request, AppDbContext db, HttpContext context) =>
{
    var photos = await db.VehiclePhotos.Where(photo => photo.VehicleId == id).ToListAsync();
    if (request.PhotoIds is null || request.PhotoIds.Length != photos.Count || request.PhotoIds.Distinct().Count() != photos.Count || photos.Any(photo => !request.PhotoIds.Contains(photo.Id)))
        return Results.BadRequest(new ValidationResult([new ValidationError("vehicle_photo_order_invalid", "Photo order must include every saved photo exactly once.")]));
    for (var index = 0; index < request.PhotoIds.Length; index++)
    {
        var photo = photos.Single(item => item.Id == request.PhotoIds[index]);
        db.Entry(photo).Property(item => item.SortOrder).CurrentValue = index;
    }
    ApiAudit.Add(db, context.User, "vehicle.photos.reordered", nameof(VehiclePhoto), id);
    await db.SaveChangesAsync();
    return Results.NoContent();
}).RequireAuthorization("Vehicles");

backOffice.MapGet("/vehicles/{id:guid}/photos/{photoId:guid}/content", async (Guid id, Guid photoId, AppDbContext db) =>
{
    var photo = await db.VehiclePhotos.AsNoTracking().FirstOrDefaultAsync(item => item.Id == photoId && item.VehicleId == id);
    return photo is null ? Results.NotFound() : Results.File(photo.Content, photo.MimeType);
});

backOffice.MapPost("/vehicles/{id:guid}/documents", async (Guid id, IFormFile file, FileCategory category, Guid? repairJobId, Guid? paymentRecordId, Guid? collectionTransactionId, Guid? deliveryScheduleId, Guid? loanApplicationId, Guid? loanBankOptionId, bool? louPreview, bool? louEdited, Guid? bankSettlementId, Guid? inspectionId, DocumentOwnershipType? ownershipType, Guid? customerId, Guid? ownerId, AppDbContext db, HttpContext context) =>
{
    var categoryValidation = UploadPolicy.ValidateDocumentCategory(category);
    if (!categoryValidation.IsValid) return Results.BadRequest(categoryValidation);
    if (louPreview == true && category != FileCategory.LoanDocument)
        return Results.BadRequest(new ApiError("LOU preview must be a loan-scoped LOU document."));
    if (louEdited == true && (category != FileCategory.LoanDocument || !loanBankOptionId.HasValue || louPreview == true))
        return Results.BadRequest(new ApiError("An edited LOU must identify its existing bank option."));
    var isBankEvidence = category == FileCategory.BankSettlementPayment;
    if (isBankEvidence != bankSettlementId.HasValue)
        return Results.BadRequest(new ApiError("Bank payment evidence must identify its bank settlement."));
    if (isBankEvidence && (repairJobId.HasValue || paymentRecordId.HasValue || collectionTransactionId.HasValue || deliveryScheduleId.HasValue || loanApplicationId.HasValue || customerId.HasValue || ownerId.HasValue || inspectionId.HasValue))
        return Results.BadRequest(new ApiError("Bank payment evidence cannot be linked to another workflow."));
    var isInspectionEvidence = InspectionRules.IsInspectionCategory(category);
    var isDeliveryEvidence = (DeliveryEvidenceUploadRules.IsDeliveryCategory(category) || (category == FileCategory.Voc && deliveryScheduleId.HasValue)) && !isInspectionEvidence;
    if (isDeliveryEvidence && !deliveryScheduleId.HasValue)
    {
        return Results.BadRequest(new ValidationResult([new ValidationError("delivery_document_owner_required", "Select the active delivery for this evidence.")]));
    }
    if (isInspectionEvidence && !inspectionId.HasValue)
    {
        return Results.BadRequest(new ValidationResult([new ValidationError("inspection_document_owner_required", "Select the inspection record for this evidence.")]));
    }
    if (!isInspectionEvidence && inspectionId.HasValue)
    {
        return Results.BadRequest(new ValidationResult([new ValidationError("inspection_document_category_invalid", "Only inspection evidence categories can link to an inspection.")]));
    }
    await using var deliveryTransaction = isDeliveryEvidence
        ? await DeliveryConcurrencyLock.BeginDeliveryAsync(db, id, deliveryScheduleId!.Value)
        : isBankEvidence ? await DeliveryConcurrencyLock.BeginVehiclesAsync(db, [id]) : null;
    var vehicle = await db.Vehicles.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id);
    if (vehicle is null)
    {
        return Results.BadRequest(new ValidationResult([new ValidationError("vehicle_not_found", "Record must be linked to an existing car plate.")]));
    }
    var resolvedOwnership = ownershipType ?? (ownerId.HasValue
        ? DocumentOwnershipType.Seller
        : customerId.HasValue
            ? DocumentOwnershipType.Buyer
            : DocumentOwnershipRules.DefaultFor(category));
    var selectedCustomerId = customerId;
    var selectedOwnerId = ownerId;
    if (!ownershipType.HasValue)
    {
        selectedCustomerId ??= resolvedOwnership == DocumentOwnershipType.Buyer ? vehicle.CustomerId : null;
        selectedOwnerId ??= resolvedOwnership == DocumentOwnershipType.Seller ? vehicle.OwnerId : null;
    }

    DeliverySchedule? linkedDelivery = null;
    InspectionRecord? linkedInspection = null;
    if (isInspectionEvidence)
    {
        linkedInspection = await db.InspectionRecords.FirstOrDefaultAsync(item => item.Id == inspectionId!.Value);
        if (linkedInspection is null || linkedInspection.VehicleId != id)
        {
            return Results.BadRequest(new ValidationResult([new ValidationError("inspection_document_owner_invalid", "Selected inspection is not linked to this vehicle.")]));
        }
        if (linkedInspection.Status == InspectionStatus.Cancelled)
        {
            return Results.BadRequest(new ValidationResult([new ValidationError("inspection_cancelled", "Cancelled inspection evidence cannot be changed.")]));
        }
        if (deliveryScheduleId.HasValue || repairJobId.HasValue || paymentRecordId.HasValue || collectionTransactionId.HasValue || ownerId.HasValue || customerId.HasValue)
        {
            return Results.BadRequest(new ValidationResult([new ValidationError("inspection_document_owner_conflict", "Inspection evidence can only link to its inspection record and vehicle.")]));
        }
        resolvedOwnership = DocumentOwnershipType.Vehicle;
        ownershipType = DocumentOwnershipType.Vehicle;
    }
    else if (isDeliveryEvidence)
    {
        linkedDelivery = await db.DeliverySchedules.FirstOrDefaultAsync(item => item.Id == deliveryScheduleId!.Value);
        if (linkedDelivery is null || linkedDelivery.VehicleId != id)
        {
            return Results.BadRequest(new ValidationResult([new ValidationError("delivery_document_owner_invalid", "Selected delivery is not linked to this vehicle.")]));
        }
        if (!DeliveryWorkboardRules.IsActive(linkedDelivery))
        {
            return Results.BadRequest(new ValidationResult([new ValidationError("delivery_terminal_status", "Released or cancelled delivery evidence cannot be changed.")]));
        }
        if (!linkedDelivery.CustomerId.HasValue)
        {
            return Results.BadRequest(new ValidationResult([new ValidationError("delivery_customer_required", "Delivery evidence requires the locked delivery buyer.")]));
        }
        if (vehicle.CustomerId != linkedDelivery.CustomerId)
        {
            return Results.BadRequest(new ValidationResult([new ValidationError("delivery_buyer_not_canonical", "Vehicle buyer and locked delivery buyer must match before uploading evidence.")]));
        }
        if (customerId.HasValue && customerId != linkedDelivery.CustomerId)
        {
            return Results.BadRequest(new ValidationResult([new ValidationError("delivery_document_customer_mismatch", "Delivery evidence must use the delivery's locked buyer.")]));
        }
        if (repairJobId.HasValue || paymentRecordId.HasValue || collectionTransactionId.HasValue || ownerId.HasValue)
        {
            return Results.BadRequest(new ValidationResult([new ValidationError("delivery_document_owner_conflict", "Delivery evidence can only be linked to its delivery and buyer.")]));
        }

        selectedCustomerId = linkedDelivery.CustomerId;
        selectedOwnerId = null;
        resolvedOwnership = DocumentOwnershipType.Buyer;
        ownershipType = DocumentOwnershipType.Buyer;
    }
    else if (deliveryScheduleId.HasValue)
    {
        return Results.BadRequest(new ValidationResult([new ValidationError("delivery_document_category_invalid", "Only delivery evidence categories can link to a delivery.")]));
    }

    LoanApplication? linkedLoan = null;
    if (LoanDocumentRules.RequiresLinkedLoan(category) && !loanApplicationId.HasValue)
    {
        return Results.BadRequest(new ValidationResult([new ValidationError("loan_document_loan_required", "This Loan document must be linked to its Loan case.")]));
    }
    if (loanApplicationId.HasValue)
    {
        linkedLoan = await db.LoanApplications.AsNoTracking().FirstOrDefaultAsync(item => item.Id == loanApplicationId.Value);
        if (linkedLoan is not null && !LoanDecisionRules.CanEditLoan(linkedLoan, vehicle, context.User, StaffIdentity.CurrentUserId(context))) return Results.Forbid();
        var loanDocumentValidation = LoanDocumentRules.ValidateUpload(linkedLoan, id, vehicle.CustomerId, category);
        if (!loanDocumentValidation.IsValid) return Results.BadRequest(loanDocumentValidation);
    }
    else if (LoanDocumentRules.IsLoanCategory(category) && selectedCustomerId.HasValue && !isDeliveryEvidence)
    {
        // Keep unlinked vehicle-intake evidence usable, but do not let a Broker
        // edit a legacy customer-owned file once a matching loan case exists.
        var vehicleLoans = await db.LoanApplications.AsNoTracking()
            .Where(item => item.VehicleId == id && item.CustomerId == selectedCustomerId.Value)
            .ToListAsync();
        if (vehicleLoans.Count > 0)
        {
            var legacyDocument = new DocumentBlob
            {
                VehicleId = id,
                CustomerId = selectedCustomerId,
                Category = category
            };
            if (!LoanDocumentRules.CanAccessDocument(legacyDocument, vehicle, vehicleLoans, context.User, StaffIdentity.CurrentUserId(context))) return Results.Forbid();
        }
    }

    if (isBankEvidence && !await db.SettlementReminders.AnyAsync(row => row.Id == bankSettlementId && row.VehicleId == id && row.Direction == SettlementDirection.PayBank && !row.IsPaid && row.SupersededById == null))
        return Results.Conflict(new ApiError("Upload evidence only to the outstanding bank settlement for this vehicle."));
    var ownershipValidation = DocumentOwnershipRules.Validate(category, repairJobId, paymentRecordId, ownershipType, selectedCustomerId, selectedOwnerId);
    if (!ownershipValidation.IsValid) return Results.BadRequest(ownershipValidation);
    var roles = SeedData.Roles.Where(context.User.IsInRole);
    var canUploadDeliveryVoc = category == FileCategory.Voc && deliveryScheduleId.HasValue && roles.Contains("Delivery");
    if (!DepartmentAccess.CanUploadDocument(roles, category) && !canUploadDeliveryVoc) return Results.Forbid();
    if (!UploadPolicy.IsAllowed(category, file.Length)) return Results.BadRequest(new { message = "Document exceeds 10MB limit." });

    if (repairJobId.HasValue)
    {
        var repair = await db.RepairJobs.AsNoTracking().FirstOrDefaultAsync(item => item.Id == repairJobId.Value);
        if (repair is null) return Results.BadRequest(new { message = "Selected repair job does not exist." });
        if (repair.VehicleId != id) return Results.BadRequest(new { message = "Selected repair job is not linked to this vehicle." });
    }

    if (paymentRecordId.HasValue)
    {
        var payment = await db.PaymentRecords.AsNoTracking().FirstOrDefaultAsync(item => item.Id == paymentRecordId.Value);
        if (payment is null) return Results.BadRequest(new { message = "Selected payment record does not exist." });
        if (payment.VehicleId != id) return Results.BadRequest(new { message = "Selected payment record is not linked to this vehicle." });
    }

    if (collectionTransactionId.HasValue)
    {
        if (!paymentRecordId.HasValue)
        {
            return Results.BadRequest(new ValidationResult([new ValidationError(
                "collection_document_payment_required",
                "A collection-linked document must also identify its payment record.")]));
        }
        if (category is not (FileCategory.PaymentReceipt or FileCategory.PaymentInvoice))
        {
            return Results.BadRequest(new ValidationResult([new ValidationError(
                "collection_document_category_invalid",
                "Collection evidence must use the PaymentReceipt or PaymentInvoice category.")]));
        }
        var collection = await db.CollectionTransactions.AsNoTracking().FirstOrDefaultAsync(item => item.Id == collectionTransactionId.Value);
        if (collection is null || collection.PaymentRecordId != paymentRecordId.Value)
        {
            return Results.BadRequest(new ValidationResult([new ValidationError(
                "collection_document_link_invalid",
                "The selected collection must belong to the supplied payment and vehicle.")]));
        }
    }

    if (selectedOwnerId.HasValue)
    {
        if (vehicle.OwnerId != selectedOwnerId.Value) return Results.BadRequest(new { message = "Selected previous owner is not linked to this vehicle." });
        if (!await db.Owners.AsNoTracking().AnyAsync(item => item.Id == selectedOwnerId.Value)) return Results.BadRequest(new { message = "Selected previous owner does not exist." });
    }

    if (selectedCustomerId.HasValue)
    {
        var expectedCustomerId = linkedDelivery?.CustomerId ?? vehicle.CustomerId;
        if (expectedCustomerId != selectedCustomerId.Value) return Results.BadRequest(new { message = "Selected customer is not linked to this workflow." });
        if (!await db.Customers.AsNoTracking().AnyAsync(item => item.Id == selectedCustomerId.Value)) return Results.BadRequest(new { message = "Selected customer does not exist." });
    }

    await using var stream = file.OpenReadStream();
    using var memory = new MemoryStream();
    await stream.CopyToAsync(memory);
    var bytes = memory.ToArray();
    ValidationResult contentValidation;
    string? detectedMimeType;
    if (category == FileCategory.IdentityCard)
    {
        var identityContentValidation = UploadPolicy.ValidateOcrImageContent(file.FileName, file.ContentType, bytes);
        contentValidation = identityContentValidation.Result;
        detectedMimeType = identityContentValidation.MimeType;
    }
    else if (category is FileCategory.Voc or FileCategory.BankSettlementPayment || louPreview == true)
    {
        var vocContentValidation = UploadPolicy.ValidateVehicleIntakeVocContent(file.FileName, file.ContentType, bytes);
        contentValidation = vocContentValidation.Result;
        detectedMimeType = vocContentValidation.MimeType;
    }
    else if (collectionTransactionId.HasValue)
    {
        var collectionEvidenceValidation = UploadPolicy.ValidateCollectionEvidenceContent(file.FileName, file.ContentType, bytes);
        contentValidation = collectionEvidenceValidation.Result;
        detectedMimeType = collectionEvidenceValidation.MimeType;
    }
    else if (isInspectionEvidence)
    {
        var inspectionEvidenceValidation = DeliveryEvidenceUploadRules.ValidateAndDetect(FileCategory.InspectionReport, bytes);
        contentValidation = inspectionEvidenceValidation.IsValid
            ? new ValidationResult([])
            : new ValidationResult([inspectionEvidenceValidation.Error!]);
        detectedMimeType = inspectionEvidenceValidation.MimeType;
    }
    else
    {
        var deliveryEvidenceValidation = DeliveryEvidenceUploadRules.ValidateAndDetect(category, bytes);
        contentValidation = deliveryEvidenceValidation.IsValid
            ? new ValidationResult([])
            : new ValidationResult([deliveryEvidenceValidation.Error!]);
        detectedMimeType = deliveryEvidenceValidation.MimeType;
    }
    if (!contentValidation.IsValid) return Results.BadRequest(contentValidation);

    // Match collection mutations: vehicle advisory transaction, then collection and payment row locks.
    await using var collectionUploadTransaction = collectionTransactionId.HasValue
        ? await DeliveryConcurrencyLock.BeginVehiclesAsync(db, [id])
        : null;
    if (collectionTransactionId.HasValue)
    {
        var lockedCollection = await FinanceApi.LockCollectionAsync(db, collectionTransactionId.Value);
        if (lockedCollection is null)
        {
            return Results.Conflict(new ValidationResult([new ValidationError(
                "collection_document_link_changed",
                "The selected collection no longer belongs to the supplied payment and vehicle. Refresh and try again.")]));
        }

        var lockedPayment = await FinanceApi.LockPaymentAsync(db, lockedCollection.PaymentRecordId);
        if (lockedPayment is null)
        {
            return Results.Conflict(new ValidationResult([new ValidationError(
                "collection_document_link_changed",
                "The selected collection no longer belongs to the supplied payment and vehicle. Refresh and try again.")]));
        }

        var collectionUploadValidation = FinanceV2Rules.ValidateCollectionDocumentUpload(
            lockedPayment,
            lockedCollection,
            id,
            paymentRecordId!.Value);
        if (!collectionUploadValidation.IsValid) return Results.Conflict(collectionUploadValidation);
    }

    await using var loanUploadTransaction = linkedLoan is not null
        ? await DeliveryConcurrencyLock.BeginLoanAsync(db, id, linkedLoan.Id)
        : null;
    if (linkedLoan is not null && category is (FileCategory.LoanOriginalDocument or FileCategory.LoanEditedDocument))
    {
        var evidence = await db.DocumentBlobs.AsNoTracking()
            .Where(row => row.VehicleId == id && (row.LoanApplicationId == linkedLoan.Id ||
                (row.LoanApplicationId == null && row.CustomerId == linkedLoan.CustomerId)))
            .Select(row => new DocumentBlob { VehicleId = row.VehicleId, LoanApplicationId = row.LoanApplicationId,
                CustomerId = row.CustomerId, Category = row.Category })
            .ToListAsync();
        var hasOriginal = LoanDocumentRules.CheckCompleteness(linkedLoan, evidence).HasExplicitOriginal;
        var expectedCategory = hasOriginal ? FileCategory.LoanEditedDocument : FileCategory.LoanOriginalDocument;
        if (category != expectedCategory)
            return Results.Conflict(new ApiError("Loan evidence has changed. Refresh the loan before uploading the document."));
    }
    LoanBankOption? louBank = null;
    if (loanBankOptionId.HasValue || category == FileCategory.LoanDocument)
    {
        if (linkedLoan is null || category != FileCategory.LoanDocument || (!loanBankOptionId.HasValue && louPreview != true))
            return Results.BadRequest(new ApiError("LOU upload requires its loan case and bank option or preview review."));
        linkedLoan = await db.LoanApplications.FirstAsync(row => row.Id == linkedLoan.Id);
        if (!LoanDecisionRules.CanProcess(linkedLoan, context.User, StaffIdentity.CurrentUserId(context))) return Results.Forbid();
        if (louPreview == true && linkedLoan.Status is LoanStatus.Draft or LoanStatus.Done or LoanStatus.Rejected)
            return Results.BadRequest(new ApiError("This loan cannot accept a new LOU preview."));
        if (loanBankOptionId.HasValue)
        {
            louBank = await db.LoanBankOptions.FirstOrDefaultAsync(row => row.Id == loanBankOptionId && row.LoanApplicationId == linkedLoan.Id);
            if (louBank is null) return Results.BadRequest(new ApiError("Select a bank belonging to this loan."));
            if (linkedLoan.Status is LoanStatus.Draft or LoanStatus.Done or LoanStatus.Rejected || louBank.Status == LoanBankOptionStatus.Rejected ||
                (louPreview != true && (louBank.IsSelected || louBank.Status is not (LoanBankOptionStatus.Submitted or LoanBankOptionStatus.Approved))))
                return Results.BadRequest(new ApiError("Upload LOU only to an active submitted bank before final selection."));
            if (louEdited == true && !await LoanBankWorkflow.HasOriginalLouAsync(db, linkedLoan, louBank))
                return Results.BadRequest(new ApiError("Upload the bank's original LOU before adding an optional edited LOU."));
            if (louPreview != true && louEdited != true && louBank.LouDocumentId.HasValue)
                return Results.Conflict(new ApiError("This bank already has its original LOU. Upload an optional edited LOU to retain both versions."));
        }
    }
    var document = new DocumentBlob
    {
        VehicleId = id,
        CustomerId = selectedCustomerId,
        OwnerId = selectedOwnerId,
        RepairJobId = repairJobId,
        PaymentRecordId = paymentRecordId,
        CollectionTransactionId = collectionTransactionId,
        BankSettlementId = bankSettlementId,
        DeliveryScheduleId = deliveryScheduleId,
        InspectionId = inspectionId,
        LoanApplicationId = linkedLoan?.Id,
        OwnershipType = resolvedOwnership,
        Category = category,
        FileName = file.FileName,
        MimeType = detectedMimeType ?? file.ContentType,
        Content = bytes,
        Checksum = Convert.ToHexString(SHA256.HashData(bytes)),
        UploadedBy = UploadMetadata.UploaderFrom(context.User)
    };
    db.DocumentBlobs.Add(document);
    if (linkedLoan is not null)
    {
        var trackedLoan = await db.LoanApplications.FirstAsync(item => item.Id == linkedLoan.Id);
        if (louBank is not null)
        {
            db.LoanBankLouDocuments.Add(new LoanBankLouDocument { DocumentId = document.Id, BankOptionId = louBank.Id });
            var savedBank = louPreview == true
                ? louBank with { LouDocumentId = louBank.LouDocumentId ?? document.Id }
                : louEdited == true
                ? louBank with { EditedLouDocumentId = document.Id, UpdatedAt = DateTime.UtcNow }
                : louBank with { LouDocumentId = document.Id, Status = LoanBankOptionStatus.Submitted, RejectionReason = null, UpdatedAt = DateTime.UtcNow };
            db.Entry(louBank).CurrentValues.SetValues(savedBank);
            if (louPreview != true) await LoanBankWorkflow.RefreshLoanAsync(db, trackedLoan, savedBank, context.User, whatsappCaptureEnabled);
        }
        else if (louPreview != true) db.Entry(trackedLoan).CurrentValues.SetValues(trackedLoan with { LastUpdatedAt = DateTime.UtcNow });
    }
    if (linkedDelivery is not null)
    {
        var evidenceUpdatedDelivery = category switch
        {
            FileCategory.HandoverPhoto => linkedDelivery with { HandoverPhotoCaptured = true },
            FileCategory.SignedHandover => linkedDelivery with { SignedHandoverReceived = true },
            _ => linkedDelivery
        };
        if (!ReferenceEquals(evidenceUpdatedDelivery, linkedDelivery))
        {
            db.Entry(linkedDelivery).CurrentValues.SetValues(evidenceUpdatedDelivery);
        }
        db.DeliveryActivities.Add(DeliveryActivityAudit.Create(linkedDelivery.Id, context, $"Uploaded {category} evidence", "EvidenceUploaded"));
    }
    ApiAudit.Add(db, context.User, "vehicle.document.uploaded", nameof(DocumentBlob), document.Id);
    if (paymentRecordId.HasValue && category is FileCategory.PaymentReceipt or FileCategory.PaymentInvoice)
        await WhatsAppWorkflowEvents.StageAsync(db, WhatsAppWorkflowEvents.ReceiptEvidence, document.Id, 1, vehicle,
            AuditTrail.ActorFrom(context.User), DateTimeOffset.UtcNow.ToUnixTimeSeconds());
    await db.SaveChangesAsync();
    if (deliveryTransaction is not null) await deliveryTransaction.CommitAsync();
    if (collectionUploadTransaction is not null) await collectionUploadTransaction.CommitAsync();
    if (loanUploadTransaction is not null) await loanUploadTransaction.CommitAsync();
    return Results.Created($"/api/documents/{document.Id}", new { document.Id, document.FileName, document.MimeType, document.Category, document.OwnershipType, document.CustomerId, document.OwnerId, document.RepairJobId, document.PaymentRecordId, document.CollectionTransactionId, document.BankSettlementId, document.DeliveryScheduleId, document.InspectionId, document.LoanApplicationId, document.Checksum, document.UploadedBy, document.UploadedAt });
}).DisableAntiforgery();

backOffice.MapGet("/vehicles/{id:guid}/documents", async (Guid id, AppDbContext db, HttpContext context) =>
{
    var roles = SeedData.Roles.Where(context.User.IsInRole);
    var vehicle = await db.Vehicles.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id);
    if (vehicle is null) return Results.NotFound();
    var actorId = StaffIdentity.CurrentUserId(context);
    var loanById = await db.LoanApplications.AsNoTracking().Where(item => item.VehicleId == id).ToDictionaryAsync(item => item.Id);
    var vehicleLoans = loanById.Values.ToList();
    var documents = await db.DocumentBlobs.AsNoTracking()
        .Where(document => document.VehicleId == id)
        .OrderByDescending(document => document.UploadedAt)
        .ToListAsync();
    return Results.Ok(documents
        .Where(document => DepartmentAccess.CanViewDocument(roles, document.Category)
            || (document.Category == FileCategory.Voc && document.DeliveryScheduleId.HasValue && roles.Contains("Delivery")))
        .Where(document => LoanDocumentRules.CanAccessDocument(document, vehicle, vehicleLoans, context.User, actorId))
        .Select(document => new { document.Id, document.FileName, document.MimeType, document.Category, document.OwnershipType, document.CustomerId, document.OwnerId, document.RepairJobId, document.PaymentRecordId, document.CollectionTransactionId, document.BankSettlementId, document.DeliveryScheduleId, document.InspectionId, document.LoanApplicationId, document.Checksum, document.UploadedBy, document.UploadedAt }));
});

backOffice.MapDelete("/vehicles/{id:guid}/loan-documents/{documentId:guid}", async (Guid id, Guid documentId, AppDbContext db, HttpContext context) =>
{
    var document = await db.DocumentBlobs.FirstOrDefaultAsync(item => item.Id == documentId && item.VehicleId == id);
    if (document is null)
    {
        return Results.NotFound(new ValidationResult([new ValidationError("loan_document_not_found", "Loan document was not found for this vehicle.")]));
    }

    FileCategory[] loanCategories = [FileCategory.Voc, FileCategory.ApDocument, FileCategory.StatusReceipt, FileCategory.LoanOriginalDocument, FileCategory.LoanEditedDocument, FileCategory.LoanDocument];
    if (!loanCategories.Contains(document.Category))
    {
        return Results.BadRequest(new ValidationResult([new ValidationError("loan_document_category_required", "Only files from the Loan document checklist can be removed here.")]));
    }
    if (LoanDocumentRules.RequiresLinkedLoan(document.Category) && !document.LoanApplicationId.HasValue)
        return Results.Forbid();

    var documentVehicle = await db.Vehicles.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id);
    if (documentVehicle is null) return Results.NotFound();
    var documentLoans = await db.LoanApplications.AsNoTracking().Where(item => item.VehicleId == id).ToListAsync();
    if (!LoanDocumentRules.CanAccessDocument(document, documentVehicle, documentLoans, context.User, StaffIdentity.CurrentUserId(context))) return Results.Forbid();

    var roles = SeedData.Roles.Where(context.User.IsInRole);
    if (!DepartmentAccess.CanUploadDocument(roles, document.Category)) return Results.Forbid();
    if (document.LoanApplicationId is { } documentLoanId)
    {
        var documentLoan = await db.LoanApplications.AsNoTracking().FirstOrDefaultAsync(item => item.Id == documentLoanId);
        if (documentLoan is not null && !LoanDecisionRules.CanEditLoan(documentLoan, documentVehicle, context.User, StaffIdentity.CurrentUserId(context))) return Results.Forbid();
    }

    await using var deletionTransaction = document.LoanApplicationId is { } deletingLoanId
        ? await DeliveryConcurrencyLock.BeginLoanAsync(db, id, deletingLoanId) : null;
    if (document.Category == FileCategory.LoanOriginalDocument && document.LoanApplicationId is { } originalLoanId)
        await db.LoanApplications.Where(row => row.Id == originalLoanId)
            .ExecuteUpdateAsync(update => update.SetProperty(row => row.RequiresExplicitOriginal, true));
    if (await db.LoanBankOptions.AnyAsync(bank => bank.LouDocumentId == document.Id || bank.EditedLouDocumentId == document.Id) ||
        await db.LoanBankLouDocuments.AnyAsync(lou => lou.DocumentId == document.Id))
        return Results.BadRequest(new ApiError("Bank LOU evidence cannot be removed while linked to a bank option."));
    var ocrJobs = await db.OcrJobs.Where(job => job.DocumentId == document.Id).ToListAsync();
    db.OcrJobs.RemoveRange(ocrJobs);
    db.DocumentBlobs.Remove(document);
    ApiAudit.Add(db, context.User, "loan.document.deleted", nameof(DocumentBlob), document.Id);
    await db.SaveChangesAsync();
    if (deletionTransaction is not null) await deletionTransaction.CommitAsync();
    return Results.NoContent();
});

backOffice.MapGet("/vehicles/{id:guid}/documents/{documentId:guid}/content", async (Guid id, Guid documentId, AppDbContext db, HttpContext context) =>
{
    var document = await db.DocumentBlobs.AsNoTracking().FirstOrDefaultAsync(item => item.Id == documentId && item.VehicleId == id);
    if (document is null) return Results.NotFound();
    var roles = SeedData.Roles.Where(context.User.IsInRole);
    if (!DepartmentAccess.CanViewDocument(roles, document.Category)
        && !(document.Category == FileCategory.Voc && document.DeliveryScheduleId.HasValue && roles.Contains("Delivery"))) return Results.Forbid();
    var vehicle = await db.Vehicles.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id);
    if (vehicle is null) return Results.NotFound();
    var vehicleLoans = await db.LoanApplications.AsNoTracking().Where(item => item.VehicleId == id).ToListAsync();
    if (!LoanDocumentRules.CanAccessDocument(document, vehicle, vehicleLoans, context.User, StaffIdentity.CurrentUserId(context))) return Results.Forbid();
    var content = await RepairReceiptBatch.ReadDocumentContentAsync(db, document, context.RequestAborted);
    return content is null ? Results.NotFound() : Results.File(content, document.MimeType, document.FileName);
});

backOffice.MapPost("/documents/{documentId:guid}/ocr-jobs", async (Guid documentId, AppDbContext db, HttpContext context, IOcrExtractor extractor, AiUsageQuotaService aiUsageQuota, CancellationToken cancellationToken) =>
{
    var document = await db.DocumentBlobs.FirstOrDefaultAsync(item => item.Id == documentId);
    if (document is null) return Results.NotFound();
    var roles = SeedData.Roles.Where(context.User.IsInRole);
    if (!DepartmentAccess.CanUploadDocument(roles, document.Category)) return Results.Forbid();
    var vehicle = document.VehicleId is { } vehicleId
        ? await db.Vehicles.AsNoTracking().FirstOrDefaultAsync(item => item.Id == vehicleId)
        : null;
    if (vehicle is null) return Results.Forbid();
    var vehicleLoans = await db.LoanApplications.AsNoTracking().Where(item => item.VehicleId == vehicle.Id).ToListAsync();
    if (!LoanDocumentRules.CanAccessDocument(document, vehicle, vehicleLoans, context.User, StaffIdentity.CurrentUserId(context))) return Results.Forbid();
    if (document.OriginalRepairDocumentId.HasValue)
    {
        var content = await RepairReceiptBatch.ReadDocumentContentAsync(db, document, cancellationToken);
        if (content is null) return Results.NotFound();
        document = document with { Content = content };
    }

    // Historical evidence remains downloadable, but must pass the same VOC
    // content checks as new uploads before being sent to the OCR provider.
    if (document.Category == FileCategory.Voc)
    {
        var validation = UploadPolicy.ValidateVehicleIntakeVocContent(document.FileName, document.MimeType, document.Content);
        if (!validation.Result.IsValid) return Results.BadRequest(validation.Result);
    }

    var reservation = await aiUsageQuota.ReserveOcrAsync(document.Id, StaffIdentity.CurrentUserId(context), cancellationToken);
    if (!reservation.IsAllowed)
    {
        return Results.Json(new { message = reservation.Message }, statusCode: StatusCodes.Status429TooManyRequests);
    }

    OcrExtractionResult? extraction = null;
    OcrJobStatus status;
    string[] warnings;
    var analysisSucceeded = false;
    try
    {
        extraction = await extractor.AnalyzeAsync(document, await db.Vehicles.AsNoTracking().ToListAsync(), cancellationToken);
        status = OcrJobStatus.NeedsReview;
        warnings = extraction.Warnings.ToArray();
        analysisSucceeded = true;
    }
    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
    {
        await aiUsageQuota.MarkCompletedAsync(reservation.UsageRecordId!.Value, false, CancellationToken.None);
        throw;
    }
    catch (Exception ex)
    {
        status = OcrJobStatus.Failed;
        warnings = [$"OCR analysis failed: {ex.Message}"];
    }

    await aiUsageQuota.MarkCompletedAsync(reservation.UsageRecordId!.Value, analysisSucceeded, cancellationToken);

    var job = new OcrJob
    {
        DocumentId = document.Id,
        Category = document.Category,
        Status = status,
        Progress = 100,
        ResultJson = extraction is null ? "" : JsonSerializer.Serialize(extraction),
        Warnings = warnings,
        CompletedAt = DateTime.UtcNow
    };
    db.OcrJobs.Add(job);
    ApiAudit.Add(db, context.User, status == OcrJobStatus.Failed ? "document.ocr.failed" : "document.ocr.analyzed", nameof(OcrJob), job.Id);
    await db.SaveChangesAsync();
    return Results.Created($"/api/ocr-jobs/{job.Id}", OcrJobResponses.ToResponse(job));
});

backOffice.MapGet("/ocr-jobs/{jobId:guid}", async (Guid jobId, AppDbContext db, HttpContext context) =>
{
    var job = await db.OcrJobs.AsNoTracking().FirstOrDefaultAsync(item => item.Id == jobId);
    if (job is null) return Results.NotFound();
    var document = await db.DocumentBlobs.AsNoTracking().FirstOrDefaultAsync(item => item.Id == job.DocumentId);
    if (document is null) return Results.NotFound();
    var roles = SeedData.Roles.Where(context.User.IsInRole);
    if (!DepartmentAccess.CanUploadDocument(roles, document.Category)) return Results.Forbid();
    var vehicle = document.VehicleId is { } vehicleId
        ? await db.Vehicles.AsNoTracking().FirstOrDefaultAsync(item => item.Id == vehicleId)
        : null;
    if (vehicle is null) return Results.Forbid();
    var vehicleLoans = await db.LoanApplications.AsNoTracking().Where(item => item.VehicleId == vehicle.Id).ToListAsync();
    if (!LoanDocumentRules.CanAccessDocument(document, vehicle, vehicleLoans, context.User, StaffIdentity.CurrentUserId(context))) return Results.Forbid();

    return Results.Ok(OcrJobResponses.ToResponse(job));
});

backOffice.MapPut("/ocr-jobs/{jobId:guid}/review", async (Guid jobId, OcrReviewRequest request, AppDbContext db, HttpContext context) =>
{
    var initialJob = await db.OcrJobs.AsNoTracking().FirstOrDefaultAsync(item => item.Id == jobId);
    if (initialJob is null) return Results.NotFound();
    var document = await db.DocumentBlobs.AsNoTracking().FirstOrDefaultAsync(item => item.Id == initialJob.DocumentId);
    if (document is null) return Results.NotFound();
    var roles = SeedData.Roles.Where(context.User.IsInRole);
    if (!DepartmentAccess.CanUploadDocument(roles, document.Category)) return Results.Forbid();
    if (LoanDocumentRules.RequiresLinkedLoan(document.Category) && !document.LoanApplicationId.HasValue) return Results.Forbid();
    if (document.LoanApplicationId.HasValue && LoanDocumentRules.IsLoanCategory(document.Category) && !context.User.IsInRole("BossAdmin"))
    {
        var vehicle = await db.Vehicles.AsNoTracking().FirstOrDefaultAsync(item => item.Id == document.VehicleId);
        var loan = document.LoanApplicationId is { } loanId
            ? await db.LoanApplications.AsNoTracking().FirstOrDefaultAsync(item => item.Id == loanId)
            : null;
        if (vehicle is null || loan is null || !LoanDocumentRules.CanAccessLinkedLoan(loan, vehicle, context.User, StaffIdentity.CurrentUserId(context))) return Results.Forbid();
    }

    await using var transaction = await DeliveryConcurrencyLock.BeginOcrJobAsync(db, jobId);
    var job = await db.OcrJobs.FirstOrDefaultAsync(item => item.Id == jobId);
    if (job is null) return Results.NotFound();
    if (job.ReviewDecision != OcrReviewDecision.Pending)
    {
        if (job.ReviewDecision == OcrReviewDecision.Reviewed &&
            OcrReviewRetryRules.MatchesSavedReview(job.ReviewedResultJson, job.ReviewNotes, request.Result, request.Notes))
        {
            return Results.Ok(OcrJobResponses.ToResponse(job));
        }

        return Results.Conflict(new { message = "This OCR result has already been reviewed with different values." });
    }
    if (request.Result is null) return Results.BadRequest(new { message = "Reviewed OCR values are required." });

    var extracted = string.IsNullOrWhiteSpace(job.ResultJson) ? null : JsonSerializer.Deserialize<OcrExtractionResult>(job.ResultJson);
    if (extracted is null) return Results.BadRequest(new { message = "The original OCR result is unavailable for comparison." });
    var comparison = OcrReviewAccuracy.Compare(extracted, request.Result);

    var reviewed = job with
    {
        Status = OcrJobStatus.Reviewed,
        ReviewDecision = OcrReviewDecision.Reviewed,
        ReviewNotes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim(),
        ReviewedBy = AuditTrail.ActorFrom(context.User),
        ReviewedAt = DateTime.UtcNow,
        ReviewedResultJson = JsonSerializer.Serialize(request.Result),
        ReviewChangesJson = JsonSerializer.Serialize(comparison.Changes),
        ComparedFieldCount = comparison.ComparedFieldCount,
        CorrectFieldCount = comparison.CorrectFieldCount
    };
    db.Entry(job).CurrentValues.SetValues(reviewed);
    ApiAudit.Add(db, context.User, "document.ocr.reviewed", nameof(OcrJob), job.Id);
    await db.SaveChangesAsync();
    await transaction.CommitAsync();
    return Results.Ok(OcrJobResponses.ToResponse(reviewed));
});

backOffice.MapGet("/vehicles/{id:guid}/ocr-jobs", async (Guid id, AppDbContext db, HttpContext context) =>
{
    var vehicle = await db.Vehicles.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id);
    if (vehicle is null) return Results.NotFound();

    var roles = SeedData.Roles.Where(context.User.IsInRole);
    var documents = await db.DocumentBlobs.AsNoTracking()
        .Where(document => document.VehicleId == id)
        .ToListAsync();
    var vehicleLoans = await db.LoanApplications.AsNoTracking().Where(item => item.VehicleId == id).ToListAsync();
    var visibleDocuments = documents
        .Where(document => DepartmentAccess.CanViewDocument(roles, document.Category))
        .Where(document => LoanDocumentRules.CanAccessDocument(document, vehicle, vehicleLoans, context.User, StaffIdentity.CurrentUserId(context)))
        .ToDictionary(document => document.Id);
    var documentIds = visibleDocuments.Keys.ToList();
    var jobs = await db.OcrJobs.AsNoTracking()
        .Where(job => documentIds.Contains(job.DocumentId))
        .OrderByDescending(job => job.CreatedAt)
        .ToListAsync();

    return Results.Ok(jobs.Select(job => OcrJobResponses.ToVehicleResponse(job, visibleDocuments[job.DocumentId])));
});

backOffice.MapGet("/customers", async (AppDbContext db) => await db.Customers.AsNoTracking().OrderBy(customer => customer.Name).ToListAsync()).RequireAuthorization("CustomerRead");
backOffice.MapGet("/sales-agents", async (UserManager<AppUser> userManager) =>
{
    var users = await userManager.GetUsersInRoleAsync("Sales");
    return users
        .Where(user => user.LockoutEnd is null || user.LockoutEnd <= DateTimeOffset.UtcNow)
        .OrderBy(user => user.DisplayName)
        .Select(user => new StaffUserResponse(user.Id, user.Email ?? "", user.DisplayName, ["Sales"], true))
        .ToList();
}).RequireAuthorization("Finance");
backOffice.MapGet("/customers/profile-options", async (AppDbContext db, HttpContext context) =>
{
    var roles = SeedData.Roles.Where(context.User.IsInRole).ToArray();
    var query = db.Customers.AsNoTracking();
    if (!roles.Intersect(DepartmentAccess.CustomerReaders).Any())
    {
        query = query.Where(customer =>
            db.DeliverySchedules.Any(delivery => delivery.CustomerId == customer.Id) ||
            db.Vehicles.Any(vehicle =>
                vehicle.CustomerId == customer.Id &&
                db.DeliverySchedules.Any(delivery => delivery.VehicleId == vehicle.Id && delivery.CustomerId == null)) ||
            db.LoanApplications.Any(loan =>
                loan.CustomerId == customer.Id &&
                db.Vehicles.Any(vehicle =>
                    vehicle.Id == loan.VehicleId &&
                    vehicle.CustomerId == null &&
                    db.DeliverySchedules.Any(delivery => delivery.VehicleId == vehicle.Id) &&
                    !db.LoanApplications.Any(otherLoan => otherLoan.VehicleId == vehicle.Id && otherLoan.CustomerId != customer.Id))));
    }

    return CustomerProfileFactory.CreateOptions(await query.ToListAsync());
}).RequireAuthorization("CustomerProfile");
backOffice.MapGet("/customers/{id:guid}/profile", async (Guid id, AppDbContext db, HttpContext context) =>
{
    var customer = await db.Customers.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id);
    if (customer is null) return Results.NotFound();

    var roles = SeedData.Roles.Where(context.User.IsInRole).ToArray();
    var deliveries = await db.DeliverySchedules.AsNoTracking().Where(delivery => delivery.CustomerId == id).ToListAsync();
    var legacyDeliveries = await db.DeliverySchedules.AsNoTracking()
        .Where(delivery =>
            delivery.CustomerId == null &&
            db.Vehicles.Any(vehicle => vehicle.Id == delivery.VehicleId && vehicle.CustomerId == id) &&
            !db.LoanApplications.Any(loan => loan.VehicleId == delivery.VehicleId && loan.CustomerId != id))
        .ToListAsync();
    deliveries.AddRange(legacyDeliveries);
    var deliveryVehicleIds = deliveries.Select(delivery => delivery.VehicleId).ToList();
    var customerLoans = await db.LoanApplications.AsNoTracking().Where(loan => loan.CustomerId == id).ToListAsync();
    var customerLoanVehicleIds = customerLoans.Select(loan => loan.VehicleId).ToList();
    var loans = customerLoanVehicleIds.Count == 0
        ? customerLoans
        : await db.LoanApplications.AsNoTracking().Where(loan => customerLoanVehicleIds.Contains(loan.VehicleId)).ToListAsync();
    var unambiguousLegacyVehicleIds = loans
        .Where(loan => customerLoanVehicleIds.Contains(loan.VehicleId))
        .GroupBy(loan => loan.VehicleId)
        .Where(group => group.All(loan => loan.CustomerId == id))
        .Select(group => group.Key)
        .ToList();
    var vehicles = await db.Vehicles.AsNoTracking()
        .Where(vehicle => vehicle.CustomerId == id || deliveryVehicleIds.Contains(vehicle.Id) || (vehicle.CustomerId == null && unambiguousLegacyVehicleIds.Contains(vehicle.Id)))
        .ToListAsync();
    var vehicleIds = vehicles.Select(vehicle => vehicle.Id).ToList();
    if (!roles.Intersect(DepartmentAccess.CustomerReaders).Any() && deliveries.Count == 0) return Results.NotFound();
    var invoices = await db.FinanceInvoices.AsNoTracking()
        .Where(invoice => invoice.CustomerId == id || vehicleIds.Contains(invoice.VehicleId))
        .ToListAsync();
    var payments = await CustomerProfileFinanceRules.QueryPaymentCandidates(
        db.PaymentRecords.AsNoTracking(),
        db.FinanceInvoices.AsNoTracking(),
        id,
        vehicleIds).ToListAsync();
    var handovers = await db.CashHandovers.AsNoTracking().Where(handover => handover.CustomerId == id).ToListAsync();
    var handoverIds = handovers.Select(handover => handover.Id).ToList();
    var paymentIds = payments.Select(payment => payment.Id).ToList();
    var collections = await db.CollectionTransactions.AsNoTracking()
        .Where(collection => paymentIds.Contains(collection.PaymentRecordId))
        .ToListAsync();
    var collectionIds = collections.Select(collection => collection.Id).ToList();
    var receiptCandidates = await db.OfficialReceipts.AsNoTracking()
        .Where(receipt =>
            (receipt.CashHandoverId.HasValue && handoverIds.Contains(receipt.CashHandoverId.Value)) ||
            (receipt.CollectionTransactionId.HasValue && collectionIds.Contains(receipt.CollectionTransactionId.Value)))
        .ToListAsync();
    var handoverById = handovers.ToDictionary(handover => handover.Id);
    var collectionById = collections.ToDictionary(collection => collection.Id);
    var receipts = receiptCandidates.Where(receipt =>
        (receipt.CashHandoverId is { } handoverId &&
         handoverById.TryGetValue(handoverId, out var handover) &&
         handover.PaymentRecordId == receipt.PaymentRecordId) ||
        (receipt.CollectionTransactionId is { } collectionId &&
         collectionById.TryGetValue(collectionId, out var collection) &&
         paymentIds.Contains(collection.PaymentRecordId) &&
         collection.PaymentRecordId == receipt.PaymentRecordId)).ToList();
    var deliveryIds = deliveries.Select(delivery => delivery.Id).ToHashSet();
    var profileDocuments = await db.DocumentBlobs.AsNoTracking()
        .Where(document => document.VehicleId.HasValue && vehicleIds.Contains(document.VehicleId.Value))
        .ToListAsync();
    var documents = profileDocuments.Where(document =>
        DepartmentAccess.CanViewDocument(roles, document.Category) &&
        (DeliveryEvidenceUploadRules.IsDeliveryCategory(document.Category)
            ? document.CustomerId == id && document.DeliveryScheduleId.HasValue && deliveryIds.Contains(document.DeliveryScheduleId.Value)
            : document.OwnershipType == DocumentOwnershipType.Buyer
                ? document.CustomerId == id
                : !document.CustomerId.HasValue)).ToList();
    var leads = roles.Any(role => role is "BossAdmin" or "Sales")
        ? await db.Leads.AsNoTracking().Where(lead => lead.CustomerId == id).ToListAsync()
        : [];

    return Results.Ok(CustomerProfileFactory.Create(customer, roles, vehicles, loans, deliveries, payments, invoices, handovers, receipts, documents, leads, collections));
}).RequireAuthorization("CustomerProfile");
backOffice.MapPost("/customers", async (Customer customer, AppDbContext db, HttpContext context) =>
{
    var validation = ContactRules.ValidateCustomer(customer);
    if (!validation.IsValid) return Results.BadRequest(validation);
    await using var transaction = await CustomerIdentityConcurrencyLock.BeginAsync(db, customer);
    var customers = await db.Customers.AsNoTracking().ToListAsync();
    var uniquePhoneValidation = ContactRules.ValidateUniqueCustomerPhone(customer, customers);
    if (!uniquePhoneValidation.IsValid) return Results.BadRequest(uniquePhoneValidation);
    var uniqueIcValidation = ContactRules.ValidateUniqueCustomerIcNumber(customer, customers);
    if (!uniqueIcValidation.IsValid) return Results.BadRequest(uniqueIcValidation);
    db.Customers.Add(customer);
    ApiAudit.Add(db, context.User, "customer.created", nameof(Customer), customer.Id);
    await db.SaveChangesAsync();
    await transaction.CommitAsync();
    return Results.Created($"/api/customers/{customer.Id}", customer);
}).RequireAuthorization("Vehicles");
backOffice.MapPut("/customers/{id:guid}", async (Guid id, Customer customer, AppDbContext db, HttpContext context) =>
{
    if (id != customer.Id) return Results.BadRequest(ApiErrors.RouteIdMismatch("customer"));
    if (!await db.Customers.AnyAsync(item => item.Id == id)) return Results.NotFound();
    var validation = ContactRules.ValidateCustomer(customer);
    if (!validation.IsValid) return Results.BadRequest(validation);
    await using var transaction = await CustomerIdentityConcurrencyLock.BeginAsync(db, customer);
    var customers = await db.Customers.AsNoTracking().ToListAsync();
    var uniquePhoneValidation = ContactRules.ValidateUniqueCustomerPhone(customer, customers);
    if (!uniquePhoneValidation.IsValid) return Results.BadRequest(uniquePhoneValidation);
    var uniqueIcValidation = ContactRules.ValidateUniqueCustomerIcNumber(customer, customers);
    if (!uniqueIcValidation.IsValid) return Results.BadRequest(uniqueIcValidation);
    db.Customers.Update(customer);
    ApiAudit.Add(db, context.User, "customer.updated", nameof(Customer), customer.Id);
    await db.SaveChangesAsync();
    await transaction.CommitAsync();
    return Results.Ok(customer);
}).RequireAuthorization("Vehicles");

backOffice.MapGet("/owners", async (AppDbContext db) => await db.Owners.AsNoTracking().OrderBy(owner => owner.Name).ToListAsync()).RequireAuthorization("OwnerRead");
backOffice.MapPost("/owners", async (Owner owner, AppDbContext db, HttpContext context) =>
{
    owner = owner with
    {
        IcNumber = ContactRules.NormalizeIcNumber(owner.IcNumber),
        TinNumber = string.IsNullOrWhiteSpace(owner.TinNumber) ? null : owner.TinNumber.Trim()
    };
    var validation = ContactRules.ValidateOwner(owner);
    if (!validation.IsValid) return Results.BadRequest(validation);
    var owners = await db.Owners.AsNoTracking().ToListAsync();
    var uniquePhoneValidation = ContactRules.ValidateUniqueOwnerPhone(owner, owners);
    if (!uniquePhoneValidation.IsValid) return Results.BadRequest(uniquePhoneValidation);
    var uniqueIcValidation = ContactRules.ValidateUniqueOwnerIcNumber(owner, owners);
    if (!uniqueIcValidation.IsValid) return Results.BadRequest(uniqueIcValidation);
    db.Owners.Add(owner);
    ApiAudit.Add(db, context.User, "owner.created", nameof(Owner), owner.Id);
    try
    {
        await db.SaveChangesAsync();
    }
    catch (DbUpdateException exception) when (FinanceApi.IsUniqueViolation(exception, "UX_Owners_NormalizedIcNumber"))
    {
        return Results.Conflict(new ValidationResult([new ValidationError("duplicate_owner_ic", "An owner with this IC number already exists.")]));
    }
    return Results.Created($"/api/owners/{owner.Id}", owner);
}).RequireAuthorization("Vehicles");
backOffice.MapPut("/owners/{id:guid}", async (Guid id, Owner owner, AppDbContext db, HttpContext context) =>
{
    if (id != owner.Id) return Results.BadRequest(ApiErrors.RouteIdMismatch("owner"));
    if (!await db.Owners.AnyAsync(item => item.Id == id)) return Results.NotFound();
    owner = owner with
    {
        IcNumber = ContactRules.NormalizeIcNumber(owner.IcNumber),
        TinNumber = string.IsNullOrWhiteSpace(owner.TinNumber) ? null : owner.TinNumber.Trim()
    };
    var validation = ContactRules.ValidateOwner(owner);
    if (!validation.IsValid) return Results.BadRequest(validation);
    var owners = await db.Owners.AsNoTracking().ToListAsync();
    var uniquePhoneValidation = ContactRules.ValidateUniqueOwnerPhone(owner, owners);
    if (!uniquePhoneValidation.IsValid) return Results.BadRequest(uniquePhoneValidation);
    var uniqueIcValidation = ContactRules.ValidateUniqueOwnerIcNumber(owner, owners);
    if (!uniqueIcValidation.IsValid) return Results.BadRequest(uniqueIcValidation);
    db.Owners.Update(owner);
    ApiAudit.Add(db, context.User, "owner.updated", nameof(Owner), owner.Id);
    try
    {
        await db.SaveChangesAsync();
    }
    catch (DbUpdateException exception) when (FinanceApi.IsUniqueViolation(exception, "UX_Owners_NormalizedIcNumber"))
    {
        return Results.Conflict(new ValidationResult([new ValidationError("duplicate_owner_ic", "An owner with this IC number already exists.")]));
    }
    return Results.Ok(owner);
}).RequireAuthorization("Vehicles");

backOffice.MapGet("/purchase-invoices", async (AppDbContext db) =>
{
    var invoices = await db.PurchaseInvoices.AsNoTracking().OrderBy(invoice => invoice.InvoiceNumber).ToListAsync();
    var hydrated = await OwnerPurchaseInvoiceReader.HydrateAsync(db, invoices);
    var affected = await db.TradeInAllocations.AsNoTracking().Select(item => item.PurchaseInvoiceId).Distinct().ToListAsync();
    var invoiceIds = affected.ToHashSet();
    var items = new List<PurchaseInvoice>(hydrated.Count);
    foreach (var invoice in hydrated)
    {
        if (!invoiceIds.Contains(invoice.Id))
        {
            items.Add(invoice);
            continue;
        }
        var vehicle = await db.Vehicles.AsNoTracking().SingleOrDefaultAsync(item => item.Id == invoice.VehicleId);
        var source = vehicle is null ? null : await TradeInCredits.FindSourceAsync(db, vehicle);
        var posted = source?.Posted ?? await db.TradeInAllocations.AsNoTracking()
            .Where(item => item.PurchaseInvoiceId == invoice.Id && item.ReversedAt == null).SumAsync(item => item.Amount);
        items.Add(invoice with { TradeInOffsetTotal = posted, RemainingSellerPayable = source?.Remaining });
    }
    return Results.Ok(items);
}).RequireAuthorization("BossAdmin");
backOffice.MapPost("/purchase-invoices", async (PurchaseInvoice invoice, AppDbContext db, HttpContext context) =>
{
    var workflowValidation = OwnerPurchaseInvoiceRules.ValidateLegacyWrite(invoice);
    if (!workflowValidation.IsValid) return Results.BadRequest(workflowValidation);
    invoice = invoice with { AccountingStatus = AccountingConfirmationStatus.Draft, AccountingConfirmedBy = null, AccountingConfirmedByUserId = null, AccountingConfirmedAt = null };
    var validation = PurchaseInvoiceRules.Validate(
        invoice,
        await db.PurchaseInvoices.AsNoTracking().ToListAsync(),
        await db.Vehicles.AsNoTracking().ToListAsync());
    if (!validation.IsValid) return Results.BadRequest(validation);
    if (!invoice.SupplierId.HasValue || !await db.Suppliers.AnyAsync(supplier => supplier.Id == invoice.SupplierId && supplier.Status == SupplierStatus.Active))
        return Results.BadRequest(new ApiError("Select an active supplier for this purchase invoice."));
    var lines = invoice.Lines.Select(line => line with { Id = Guid.NewGuid(), PurchaseInvoiceId = invoice.Id }).ToList();
    db.PurchaseInvoices.Add(invoice with { Lines = [] });
    db.PurchaseInvoiceLines.AddRange(lines);
    ApiAudit.Add(db, context.User, "purchaseInvoice.created", nameof(PurchaseInvoice), invoice.Id);
    await db.SaveChangesAsync();
    return Results.Created($"/api/purchase-invoices/{invoice.Id}", invoice with { Lines = lines });
}).RequireAuthorization("BossAdmin");
backOffice.MapPut("/purchase-invoices/{id:guid}", async (Guid id, PurchaseInvoice invoice, AppDbContext db, HttpContext context) =>
{
    if (id != invoice.Id) return Results.BadRequest(ApiErrors.RouteIdMismatch("purchase invoice"));
    var existingInvoice = await db.PurchaseInvoices.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id);
    if (existingInvoice is null) return Results.NotFound();
    if (existingInvoice.SourceType == PurchaseInvoiceSourceType.OwnerAcquisition)
        return Results.Conflict(new ApiError("System-generated owner purchase invoices can only be corrected through a numbered revision."));
    var workflowValidation = OwnerPurchaseInvoiceRules.ValidateLegacyWrite(invoice, existingInvoice.InvoiceNumber);
    if (!workflowValidation.IsValid) return Results.BadRequest(workflowValidation);
    if (existingInvoice.AccountingStatus == AccountingConfirmationStatus.FinanceConfirmed) return Results.Conflict(new ApiError("Finance-confirmed purchase invoices cannot be edited."));
    invoice = invoice with { AccountingStatus = AccountingConfirmationStatus.Draft, AccountingConfirmedBy = null, AccountingConfirmedByUserId = null, AccountingConfirmedAt = null };
    var validation = PurchaseInvoiceRules.Validate(
        invoice,
        await db.PurchaseInvoices.AsNoTracking().ToListAsync(),
        await db.Vehicles.AsNoTracking().ToListAsync());
    if (!validation.IsValid) return Results.BadRequest(validation);
    var supplier = invoice.SupplierId.HasValue ? await db.Suppliers.AsNoTracking().FirstOrDefaultAsync(supplier => supplier.Id == invoice.SupplierId) : null;
    if (!SupplierRules.IsAllowedForOperationalWrite(supplier, invoice.SupplierId, existingInvoice.SupplierId))
        return Results.BadRequest(new ApiError("Select an active supplier for this purchase invoice."));
    var existingLines = await db.PurchaseInvoiceLines.Where(line => line.PurchaseInvoiceId == id).ToListAsync();
    db.PurchaseInvoiceLines.RemoveRange(existingLines);
    var lines = invoice.Lines.Select(line => line with { Id = Guid.NewGuid(), PurchaseInvoiceId = invoice.Id }).ToList();
    db.PurchaseInvoices.Update(invoice with { Lines = [] });
    db.PurchaseInvoiceLines.AddRange(lines);
    ApiAudit.Add(db, context.User, "purchaseInvoice.updated", nameof(PurchaseInvoice), invoice.Id);
    await db.SaveChangesAsync();
    return Results.Ok(invoice with { Lines = lines });
}).RequireAuthorization("BossAdmin");

backOffice.MapPost("/vehicles/{vehicleId:guid}/purchase-invoice/generate", async (Guid vehicleId, GenerateOwnerPurchaseInvoiceRequest request, AppDbContext db, HttpContext context) =>
{
    await using var transaction = await DeliveryConcurrencyLock.BeginVehiclesAsync(db, [vehicleId]);
    var existing = await db.PurchaseInvoices.AsNoTracking()
        .FirstOrDefaultAsync(invoice => invoice.VehicleId == vehicleId && invoice.SourceType == PurchaseInvoiceSourceType.OwnerAcquisition);
    if (existing is not null)
    {
        var response = (await OwnerPurchaseInvoiceReader.HydrateAsync(db, [existing])).Single();
        await transaction.CommitAsync();
        return Results.Ok(response);
    }

    var vehicle = await db.Vehicles.AsNoTracking().FirstOrDefaultAsync(item => item.Id == vehicleId);
    var owner = vehicle?.OwnerId is { } ownerId
        ? await db.Owners.AsNoTracking().FirstOrDefaultAsync(item => item.Id == ownerId)
        : null;
    var supplier = request.ExpectedSupplierId is { } supplierId
        ? await db.Suppliers.AsNoTracking().FirstOrDefaultAsync(item => item.Id == supplierId)
        : null;
    var validation = OwnerPurchaseInvoiceRules.ValidateGeneration(request, vehicle, owner, supplier);
    if (!validation.IsValid)
        return OwnerPurchaseInvoiceRules.IsGenerationSourceStale(validation) ? Results.Conflict(validation) : Results.BadRequest(validation);

    var now = DateTime.UtcNow;
    var issueDate = BusinessClock.Today();
    var draft = OwnerPurchaseInvoiceFactory.CreateInitial(
        vehicle!,
        owner,
        supplier,
        await OwnerPurchaseInvoiceNumbering.AllocateAsync(db, issueDate),
        issueDate,
        AuditTrail.ActorFrom(context.User),
        now,
        StaffIdentity.CurrentUserId(context),
        request.SupplierInvoiceNumber,
        request.SupplierInvoiceDate,
        request.DiscountVoucherReference);
    db.PurchaseInvoices.Add(draft.Invoice);
    db.PurchaseInvoiceRevisions.Add(draft.Revision);
    db.PurchaseInvoiceRevisionLines.AddRange(draft.Lines);
    ApiAudit.Add(db, context.User, "purchaseInvoice.ownerIssued", nameof(PurchaseInvoice), draft.Invoice.Id);
    try
    {
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
    }
    catch (DbUpdateException exception) when (FinanceApi.IsUniqueViolation(exception))
    {
        await transaction.RollbackAsync();
        db.ChangeTracker.Clear();
        var concurrentInvoice = await db.PurchaseInvoices.AsNoTracking()
            .FirstOrDefaultAsync(invoice => invoice.VehicleId == vehicleId && invoice.SourceType == PurchaseInvoiceSourceType.OwnerAcquisition);
        if (concurrentInvoice is not null)
        {
            return Results.Ok((await OwnerPurchaseInvoiceReader.HydrateAsync(db, [concurrentInvoice])).Single());
        }
        return Results.Conflict(new ApiError("A formal owner purchase invoice was created concurrently. Refresh and try again."));
    }

    return Results.Created($"/api/purchase-invoices/{draft.Invoice.Id}", (await OwnerPurchaseInvoiceReader.HydrateAsync(db, [draft.Invoice])).Single());
}).RequireAuthorization("BossAdmin");

backOffice.MapPost("/purchase-invoices/{id:guid}/record-autocount", async (Guid id, RecordAutoCountKeyRequest request, AppDbContext db, HttpContext context) =>
{
    await using var transaction = await PurchaseInvoiceConcurrencyLock.BeginAsync(db, id);
    var invoice = await db.PurchaseInvoices.FirstOrDefaultAsync(item => item.Id == id);
    if (invoice is null) return Results.NotFound();
    var validation = OwnerPurchaseInvoiceRules.ValidateAutoCountKey(invoice, request);
    if (!validation.IsValid) return Results.BadRequest(validation);

    var autoCountNumber = request.AutoCountInvoiceNumber!.Trim();
    if (invoice.AutoCountKeyed)
    {
        return string.Equals(invoice.AutoCountInvoiceNumber, autoCountNumber, StringComparison.OrdinalIgnoreCase)
            ? Results.Ok((await OwnerPurchaseInvoiceReader.HydrateAsync(db, [invoice])).Single())
            : Results.Conflict(new ApiError("This purchase invoice already has a different AutoCount number recorded."));
    }

    var keyed = invoice with
    {
        AutoCountInvoiceNumber = autoCountNumber,
        AutoCountKeyed = true,
        AutoCountKeyedBy = AuditTrail.ActorFrom(context.User),
        AutoCountKeyedByUserId = StaffIdentity.CurrentUserId(context),
        AutoCountKeyedAt = DateTime.UtcNow
    };
    db.Entry(invoice).CurrentValues.SetValues(keyed);
    ApiAudit.Add(db, context.User, "purchaseInvoice.autocountKeyed", nameof(PurchaseInvoice), id);
    await db.SaveChangesAsync();
    await transaction.CommitAsync();
    return Results.Ok((await OwnerPurchaseInvoiceReader.HydrateAsync(db, [keyed])).Single());
}).RequireAuthorization("BossAdmin");

backOffice.MapPost("/purchase-invoices/{id:guid}/revisions", async (Guid id, CreatePurchaseInvoiceRevisionRequest request, AppDbContext db, HttpContext context) =>
{
    await using var transaction = await PurchaseInvoiceConcurrencyLock.BeginAsync(db, id);
    var invoice = await db.PurchaseInvoices.FirstOrDefaultAsync(item => item.Id == id);
    if (invoice is null) return Results.NotFound();
    if (await TradeInCredits.HasActiveReservationsAsync(db, invoice.VehicleId) &&
        invoice.SourceType == PurchaseInvoiceSourceType.OwnerAcquisition)
        return Results.Conflict(new ApiError("Reverse the active trade-in credit before revising its owner purchase invoice."));
    if (invoice.SourceType != PurchaseInvoiceSourceType.OwnerAcquisition || (!invoice.OwnerId.HasValue && !invoice.SupplierId.HasValue))
        return Results.Conflict(new ApiError("Only system-generated owner purchase invoices have formal revision history."));
    if (request.ExpectedRevision != invoice.CurrentRevisionNumber)
        return Results.Conflict(new ValidationResult([new ValidationError("purchase_invoice_revision_stale", "This invoice changed after you opened it. Refresh before recording a correction.")]));

    var validation = OwnerPurchaseInvoiceRules.ValidateRevision(request);
    if (!validation.IsValid) return Results.BadRequest(validation);
    var currentRevision = await OwnerPurchaseInvoiceReader.FindRevisionSummaryAsync(db, id, invoice.CurrentRevisionNumber);
    if (currentRevision is null)
        return Results.Conflict(new ApiError("The current formal invoice snapshot is unavailable. Contact an administrator before making a correction."));

    var draft = OwnerPurchaseInvoiceFactory.CreateRevision(
        invoice,
        currentRevision,
        request,
        AuditTrail.ActorFrom(context.User),
        DateTime.UtcNow,
        StaffIdentity.CurrentUserId(context));
    db.Entry(invoice).CurrentValues.SetValues(draft.Invoice);
    db.PurchaseInvoiceRevisions.Add(draft.Revision);
    db.PurchaseInvoiceRevisionLines.AddRange(draft.Lines);
    ApiAudit.Add(db, context.User, "purchaseInvoice.revised", nameof(PurchaseInvoice), id);
    await db.SaveChangesAsync();
    await transaction.CommitAsync();
    return Results.Ok((await OwnerPurchaseInvoiceReader.HydrateAsync(db, [draft.Invoice])).Single());
}).RequireAuthorization("BossAdmin");

backOffice.MapGet("/purchase-invoices/{id:guid}/revisions", async (Guid id, AppDbContext db) =>
{
    var invoice = await db.PurchaseInvoices.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id);
    if (invoice is null || invoice.SourceType != PurchaseInvoiceSourceType.OwnerAcquisition) return Results.NotFound();
    return Results.Ok(await OwnerPurchaseInvoiceReader.HistoryAsync(db, id));
}).RequireAuthorization("BossAdmin");

backOffice.MapGet("/purchase-invoices/{id:guid}/revisions/{revisionNumber:int}/content", async (Guid id, int revisionNumber, AppDbContext db, HttpContext context) =>
{
    var invoice = await db.PurchaseInvoices.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id);
    if (invoice is null || invoice.SourceType != PurchaseInvoiceSourceType.OwnerAcquisition) return Results.NotFound();
    var revision = await db.PurchaseInvoiceRevisions.FirstOrDefaultAsync(item => item.PurchaseInvoiceId == id && item.RevisionNumber == revisionNumber);
    if (revision is null) return Results.NotFound();
    ApiAudit.Add(db, context.User, "purchaseInvoiceRevision.contentDownloaded", nameof(PurchaseInvoiceRevision), revision.Id);
    await db.SaveChangesAsync();
    return Results.File(revision.Content, revision.ContentMimeType, $"{revision.InvoiceNumber}-r{revision.RevisionNumber}.pdf");
}).RequireAuthorization("BossAdmin");

backOffice.MapPost("/purchase-invoices/{id:guid}/confirm-accounting", async (Guid id, int? expectedRevision, AppDbContext db, HttpContext context) =>
{
    await using var transaction = await PurchaseInvoiceConcurrencyLock.BeginAsync(db, id);
    var invoice = await db.PurchaseInvoices.FirstOrDefaultAsync(item => item.Id == id);
    if (invoice is null) return Results.NotFound();
    if (invoice.SourceType == PurchaseInvoiceSourceType.OwnerAcquisition)
    {
        if (!expectedRevision.HasValue)
            return Results.BadRequest(new ValidationResult([new ValidationError("purchase_invoice_revision_required", "Select the formal invoice revision that Finance reviewed.")]));
        if (expectedRevision.Value != invoice.CurrentRevisionNumber)
            return Results.Conflict(new ValidationResult([new ValidationError("purchase_invoice_revision_stale", "This formal invoice was revised after the reviewed version. Refresh and review the current revision.")]));
        var revision = await db.PurchaseInvoiceRevisions.FirstOrDefaultAsync(item => item.PurchaseInvoiceId == id && item.RevisionNumber == expectedRevision.Value);
        if (revision is null) return Results.Conflict(new ApiError("The reviewed formal invoice revision is unavailable."));
        if (revision.AccountingStatus != AccountingConfirmationStatus.FinanceConfirmed)
        {
            var confirmedAt = DateTime.UtcNow;
            var actor = AuditTrail.ActorFrom(context.User);
            var actorUserId = StaffIdentity.CurrentUserId(context);
            var confirmedRevision = revision with { AccountingStatus = AccountingConfirmationStatus.FinanceConfirmed, AccountingConfirmedBy = actor, AccountingConfirmedByUserId = actorUserId, AccountingConfirmedAt = confirmedAt };
            var confirmedInvoice = invoice with { AccountingStatus = AccountingConfirmationStatus.FinanceConfirmed, AccountingConfirmedBy = actor, AccountingConfirmedByUserId = actorUserId, AccountingConfirmedAt = confirmedAt };
            db.Entry(revision).CurrentValues.SetValues(confirmedRevision);
            db.Entry(invoice).CurrentValues.SetValues(confirmedInvoice);
            ApiAudit.Add(db, context.User, "purchaseInvoice.accountingConfirmed", nameof(PurchaseInvoice), id);
        }
    }
    else
    {
        var updated = invoice with { AccountingStatus = AccountingConfirmationStatus.FinanceConfirmed, AccountingConfirmedBy = StaffIdentity.CurrentUserId(context), AccountingConfirmedByUserId = null, AccountingConfirmedAt = DateTime.UtcNow };
        db.Entry(invoice).CurrentValues.SetValues(updated);
        ApiAudit.Add(db, context.User, "purchaseInvoice.accountingConfirmed", nameof(PurchaseInvoice), id);
    }
    await db.SaveChangesAsync();
    await transaction.CommitAsync();
    var current = await db.PurchaseInvoices.AsNoTracking().FirstAsync(item => item.Id == id);
    return Results.Ok((await OwnerPurchaseInvoiceReader.HydrateAsync(db, [current])).Single());
}).RequireAuthorization("BossAdmin");

backOffice.MapGet("/loans", async (AppDbContext db, HttpContext context) =>
{
    var loans = await db.LoanApplications.AsNoTracking().ToListAsync();
    var loanIds = loans.Select(loan => loan.Id).ToList();
    var creationHistory = (await db.AuditLogs.AsNoTracking()
        .Where(entry => entry.EntityName == nameof(LoanApplication) && loanIds.Contains(entry.EntityId) &&
            (entry.Action == "loan.created" || entry.Action == "loan.buyerIntakeCreated"))
        .ToListAsync()).ToLookup(entry => entry.EntityId);
    var approvedBanks = (await db.LoanBankOptions.AsNoTracking()
        .Where(bank => loanIds.Contains(bank.LoanApplicationId) && bank.Status == LoanBankOptionStatus.Approved)
        .ToListAsync()).ToLookup(bank => bank.LoanApplicationId);
    var exactLouLoanIds = (await LoanBankWorkflow.LoansRequiringExactFinalization(db)
        .Where(id => loanIds.Contains(id)).Distinct().ToListAsync()).ToHashSet();
    loans = loans.Select(loan => LoanDecisionRules.WithApprovedBanks(
        LoanDecisionRules.WithCreationHistory(loan, creationHistory[loan.Id]), approvedBanks[loan.Id])
        with { RequiresExactLouFinalization = exactLouLoanIds.Contains(loan.Id) }).ToList();
    if (context.User.IsInRole("BossAdmin")) return Results.Ok(loans);
    var actor = StaffIdentity.CurrentUserId(context);
    var vehicles = await db.Vehicles.AsNoTracking().ToDictionaryAsync(vehicle => vehicle.Id);
    return Results.Ok(loans.Select(loan => LoanDecisionRules.CanProcess(loan, context.User, actor) ||
        vehicles.TryGetValue(loan.VehicleId, out var vehicle) && LoanDecisionRules.CanBrokerEdit(loan, vehicle, context.User, actor)
        ? loan
        : loan with
        {
            CustomerId = Guid.Empty,
            ApprovedBanks = [],
            RequiresExactLouFinalization = false,
            LoanAmount = null,
            LoanBank = null,
            InterestRate = null,
            LoanTenureMonths = null,
            LoanTerms = null,
            FinalLouDocumentId = null,
            FinalSellingPrice = null,
            DepositAmount = null,
            ContraAmount = null,
            TradeInPlateNumber = null,
            NcdAmount = null,
            NcdPercentage = null,
            NcdVehiclePlate = null,
            NcdInsurer = null,
            WindscreenCovered = null,
            WindscreenCover = null,
            WarrantyInsurance = null,
            AgreementSignedAt = null
        }).ToList());
}).RequireAuthorization("LoanRead");
backOffice.MapPost("/loans", async (LoanApplication loan, AppDbContext db, HttpContext context) =>
{
    loan = loan with { FinalLouDocumentId = null };
    await using var loanTransaction = await DeliveryConcurrencyLock.BeginVehiclesAsync(db, [loan.VehicleId]);
    var vehicles = await db.Vehicles.AsNoTracking().ToListAsync();
    var customers = await db.Customers.AsNoTracking().ToListAsync();
    var actorId = StaffIdentity.CurrentUserId(context);
    var vehicleForCreate = vehicles.FirstOrDefault(item => item.Id == loan.VehicleId);
    var brokerCreate = context.User.IsInRole("Sales") && !context.User.IsInRole("BossAdmin");
    if (brokerCreate && (vehicleForCreate is null || !string.Equals(vehicleForCreate.SalesAgentUserId, actorId, StringComparison.Ordinal)))
        return Results.Forbid();
    if (!brokerCreate && loan.Status is not (LoanStatus.Draft or LoanStatus.Pending))
        return Results.BadRequest(new ApiError("Create a draft or pending case, then submit banks and upload LOU evidence."));
    loan = brokerCreate
        ? LoanDecisionRules.PrepareBrokerCreate(loan, BusinessClock.Today())
        : LoanDecisionRules.PrepareForCreate(loan, AuditTrail.ActorFrom(context.User), DateTime.UtcNow);
    loan = loan with { LastUpdatedAt = DateTime.UtcNow };
    var decisionValidation = LoanDecisionRules.ValidateCreate(loan);
    if (!decisionValidation.IsValid) return Results.BadRequest(decisionValidation);
    var dealValidation = LoanDecisionRules.ValidateDealFields(loan);
    if (!dealValidation.IsValid) return Results.BadRequest(dealValidation);
    var existingLoans = await db.LoanApplications.AsNoTracking().ToListAsync();
    var validation = WorkflowReferenceRules.ValidateLoan(
        loan,
        vehicles,
        customers,
        existingLoans);
    if (!validation.IsValid) return Results.BadRequest(validation);
    if (loan.Status == LoanStatus.Done)
    {
        var completionValidation = LoanDocumentRules.ValidateCompletion(loan, await db.DocumentBlobs.AsNoTracking().ToListAsync());
        if (!completionValidation.IsValid) return Results.BadRequest(completionValidation);
    }

    var vehicle = await db.Vehicles.FirstAsync(item => item.Id == loan.VehicleId);
    var payments = await db.PaymentRecords.AsNoTracking().ToListAsync();
    if (vehicle.SaleKind == "Cash" && vehicle.SaleKindCustomerId == loan.CustomerId && payments.Any(item => item.VehicleId == vehicle.Id && item.FinanceWorkflowVersion == 2))
        return Results.Conflict(new ApiError("The cash sale already has a finance record. Resolve it before creating a loan."));
    var workflowVehicle = vehicle.SaleKind == "Cash" ? vehicle with { SaleKind = null, SaleKindCustomerId = null } : vehicle;
    var deliveries = await db.DeliverySchedules.AsNoTracking().ToListAsync();
    var financeInvoices = await db.FinanceInvoices.AsNoTracking().ToListAsync();
    var collections = await db.CollectionTransactions.AsNoTracking().ToListAsync();
    db.Entry(vehicle).CurrentValues.SetValues(WorkflowStatusRules.ApplyWorkflowStatus(workflowVehicle, existingLoans.Append(loan), payments, deliveries, financeInvoices, collections));
    db.LoanApplications.Add(loan);
    ApiAudit.Add(db, context.User, "loan.created", nameof(LoanApplication), loan.Id);
    await db.SaveChangesAsync();
    await loanTransaction.CommitAsync();
    return Results.Created($"/api/loans/{loan.Id}", loan);
}).RequireAuthorization("LoanCreate");
backOffice.MapPost("/loans/{id:guid}/agreement-signing-date", async (Guid id, LoanAgreementSigningBackfillRequest request, AppDbContext db, HttpContext context) =>
{
    var reason = request.Reason?.Trim();
    if (request.AgreementSignedAt is not { } date || date == default || date > BusinessClock.Today() ||
        string.IsNullOrWhiteSpace(reason) || reason.Length > 500 || reason.Any(character => char.IsControl(character) && character is not ('\r' or '\n')))
        return Results.BadRequest(new ApiError("Enter a valid nonfuture signing date and a reason of up to 500 characters."));
    var vehicleId = await db.LoanApplications.AsNoTracking().Where(item => item.Id == id).Select(item => (Guid?)item.VehicleId).FirstOrDefaultAsync();
    if (!vehicleId.HasValue) return Results.NotFound();
    await using var transaction = await DeliveryConcurrencyLock.BeginVehiclesAsync(db, [vehicleId.Value]);
    var loan = await db.LoanApplications.SingleOrDefaultAsync(item => item.Id == id);
    if (loan is null || loan.VehicleId != vehicleId.Value) return Results.NotFound();
    if (loan.Status != LoanStatus.Done) return Results.Conflict(new ApiError("Only a completed loan can use this backfill action."));
    var actor = StaffIdentity.CurrentUserId(context);
    if (loan.AgreementSignedAt.HasValue)
    {
        if (loan.AgreementSignedAt == date && loan.AgreementSigningBackfillBy == actor && loan.AgreementSigningBackfillReason == reason && loan.AgreementSigningBackfilledAt.HasValue)
            return Results.Ok(loan);
        return Results.Conflict(new ApiError("The signing date is already recorded and cannot be overwritten."));
    }
    var updated = loan with { AgreementSignedAt = date, AgreementSigningBackfillReason = reason, AgreementSigningBackfillBy = actor, AgreementSigningBackfilledAt = DateTime.UtcNow };
    db.Entry(loan).CurrentValues.SetValues(updated);
    ApiAudit.Add(db, context.User, "loan.agreementSigningDateBackfilled", nameof(LoanApplication), id);
    await db.SaveChangesAsync();
    await transaction.CommitAsync();
    return Results.Ok(updated);
}).RequireAuthorization("BossAdmin");

backOffice.MapPost("/loans/{id:guid}/take", async (Guid id, AppDbContext db, HttpContext context) =>
{
    await using var transaction = await db.Database.BeginTransactionAsync();
    var loan = await db.LoanApplications
        .FromSqlInterpolated($"SELECT * FROM \"LoanApplications\" WHERE \"Id\" = {id} FOR UPDATE")
        .SingleOrDefaultAsync();
    if (loan is null) return Results.NotFound();
    if (loan.Status != LoanStatus.Pending)
        return Results.BadRequest(new ValidationResult([new ValidationError("loan_take_pending_required", "Only pending loan cases can be taken.")]));

    var actorId = StaffIdentity.CurrentUserId(context);
    if (!string.IsNullOrWhiteSpace(loan.TakenByUserId) && !string.Equals(loan.TakenByUserId, actorId, StringComparison.Ordinal))
        return Results.Conflict(new ValidationResult([new ValidationError("loan_already_taken", "This loan case has already been taken by a loan processor.")]));

    var responseLoan = loan;
    if (string.IsNullOrWhiteSpace(loan.TakenByUserId))
    {
        var taken = loan with
        {
            TakenByUserId = actorId,
            TakenByName = context.User.Identity?.Name ?? actorId,
            TakenAt = DateTime.UtcNow,
            LastUpdatedAt = DateTime.UtcNow
        };
        db.Entry(loan).CurrentValues.SetValues(taken);
        responseLoan = taken;
        ApiAudit.Add(db, context.User, "loan.take", nameof(LoanApplication), id);
    }
    await db.SaveChangesAsync();
    await transaction.CommitAsync();
    var creationHistory = await db.AuditLogs.AsNoTracking()
        .Where(entry => entry.EntityName == nameof(LoanApplication) && entry.EntityId == id &&
            (entry.Action == "loan.created" || entry.Action == "loan.buyerIntakeCreated"))
        .ToListAsync();
    return Results.Ok(LoanDecisionRules.WithCreationHistory(responseLoan, creationHistory));
}).RequireAuthorization("Loans");
backOffice.MapLoanBankWorkflow();
backOffice.MapBankInvoices();
backOffice.MapPendingDocumentReviews();
backOffice.MapPost("/loans/{id:guid}/decision", async (Guid id, LoanDecisionRequest request, AppDbContext db, HttpContext context) =>
{
    var initialLoan = await db.LoanApplications.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id);
    if (initialLoan is null) return Results.NotFound();
    await using var transaction = await DeliveryConcurrencyLock.BeginLoanAsync(db, initialLoan.VehicleId, id);
    var existingLoan = await db.LoanApplications
        .FromSqlInterpolated($"SELECT * FROM \"LoanApplications\" WHERE \"Id\" = {id} FOR UPDATE")
        .SingleOrDefaultAsync();
    if (existingLoan is null) return Results.NotFound();
    if (!LoanDecisionRules.CanProcess(existingLoan, context.User, StaffIdentity.CurrentUserId(context))) return Results.Forbid();

    if (request.Status == LoanStatus.Approved)
        return Results.BadRequest(new ApiError("Upload the bank LOU and review its terms to record approval."));

    var decisionValidation = LoanDecisionRules.ValidateDecision(existingLoan, request);
    if (!decisionValidation.IsValid) return Results.BadRequest(decisionValidation);

    var updated = LoanDecisionRules.ApplyDecision(existingLoan, request, AuditTrail.ActorFrom(context.User), DateTime.UtcNow);
    var vehicles = await db.Vehicles.AsNoTracking().ToListAsync();
    var customers = await db.Customers.AsNoTracking().ToListAsync();
    var existingLoans = await db.LoanApplications.AsNoTracking().ToListAsync();
    var validation = WorkflowReferenceRules.ValidateLoan(updated, vehicles, customers, existingLoans);
    if (!validation.IsValid) return Results.BadRequest(validation);

    var payments = await db.PaymentRecords.AsNoTracking().ToListAsync();
    var updatedLoans = existingLoans.Where(item => item.Id != id).Append(updated).ToList();
    var vehicle = await FinanceApi.LockVehicleAsync(db, updated.VehicleId);
    if (vehicle is null) return Results.BadRequest(new ApiError("The loan vehicle is unavailable."));
    var deliveries = await db.DeliverySchedules.AsNoTracking().ToListAsync();
    var financeInvoices = await db.FinanceInvoices.AsNoTracking().ToListAsync();
    var collections = await db.CollectionTransactions.AsNoTracking().ToListAsync();
    db.Entry(vehicle).CurrentValues.SetValues(WorkflowStatusRules.ApplyWorkflowStatus(vehicle, updatedLoans, payments, deliveries, financeInvoices, collections));
    await WhatsAppBusinessEvents.StageLoanStatusAsync(db, existingLoan, updated, whatsappCaptureEnabled, AuditTrail.ActorFrom(context.User));
    db.Entry(existingLoan).CurrentValues.SetValues(updated);
    ApiAudit.Add(db, context.User, "loan.rejected", nameof(LoanApplication), id);
    await db.SaveChangesAsync();
    await transaction.CommitAsync();
    return Results.Ok(updated);
}).RequireAuthorization("Loans");
backOffice.MapPut("/loans/{id:guid}", async (Guid id, LoanApplication loan, AppDbContext db, HttpContext context) =>
{
    if (id != loan.Id) return Results.BadRequest(ApiErrors.RouteIdMismatch("loan"));
    var initialLoan = await db.LoanApplications.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id);
    if (initialLoan is null) return Results.NotFound();
    var initialIdentityValidation = LoanMutationRules.ValidateIdentity(initialLoan, loan);
    if (!initialIdentityValidation.IsValid) return Results.BadRequest(initialIdentityValidation);
    await using var loanTransaction = await DeliveryConcurrencyLock.BeginVehiclesAsync(db, [initialLoan.VehicleId]);
    var existingLoan = await db.LoanApplications.FirstOrDefaultAsync(item => item.Id == id);
    if (existingLoan is null) return Results.NotFound();
    var loanVehicle = await db.Vehicles.AsNoTracking().FirstOrDefaultAsync(item => item.Id == existingLoan.VehicleId);
    if (loanVehicle is null) return Results.BadRequest(new ApiError("The loan vehicle is unavailable."));
    var actorId = StaffIdentity.CurrentUserId(context);
    var brokerEdit = LoanDecisionRules.CanBrokerEdit(existingLoan, loanVehicle, context.User, actorId);
    if (!LoanDecisionRules.CanEditLoan(existingLoan, loanVehicle, context.User, actorId)) return Results.Forbid();
    var identityValidation = LoanMutationRules.ValidateIdentity(existingLoan, loan);
    if (!identityValidation.IsValid) return Results.BadRequest(identityValidation);
    if (brokerEdit)
    {
        loan = LoanDecisionRules.PrepareBrokerUpdate(existingLoan, loan);
    }
    else
    {
        var transitionValidation = LoanDecisionRules.ValidateGenericUpdate(existingLoan, loan);
        if (!transitionValidation.IsValid) return Results.BadRequest(transitionValidation);
        loan = LoanDecisionRules.PreserveDecisionMetadata(existingLoan, loan);
    }
    loan = loan with { RequiresExplicitOriginal = existingLoan.RequiresExplicitOriginal, FinalLouDocumentId = existingLoan.FinalLouDocumentId, LoanAmount = existingLoan.LoanAmount, LoanBank = existingLoan.LoanBank, InterestRate = existingLoan.InterestRate, LoanTenureMonths = existingLoan.LoanTenureMonths, LoanTerms = existingLoan.LoanTerms, BankSubmittedAt = existingLoan.BankSubmittedAt, LouApproved = existingLoan.LouApproved, AgreementSigningBackfillReason = existingLoan.AgreementSigningBackfillReason, AgreementSigningBackfillBy = existingLoan.AgreementSigningBackfillBy, AgreementSigningBackfilledAt = existingLoan.AgreementSigningBackfilledAt, LastUpdatedAt = DateTime.UtcNow };
    var dealValidation = LoanDecisionRules.ValidateDealFields(loan);
    if (!dealValidation.IsValid) return Results.BadRequest(dealValidation);
    var vehicles = await db.Vehicles.AsNoTracking().ToListAsync();
    var customers = await db.Customers.AsNoTracking().ToListAsync();
    var existingLoans = await db.LoanApplications.AsNoTracking().ToListAsync();
    var validation = WorkflowReferenceRules.ValidateLoan(
        loan,
        vehicles,
        customers,
        existingLoans);
    if (!validation.IsValid) return Results.BadRequest(validation);
    if (loan.Status == LoanStatus.Done)
    {
        if (existingLoan.Status != LoanStatus.Done && await LoanBankWorkflow.LoansRequiringExactFinalization(db).AnyAsync(loanId => loanId == id))
            return Results.BadRequest(new ApiError("Use the exact reviewed LOU final confirmation action to complete this loan."));
        var finalBanks = await db.LoanBankOptions.AsNoTracking().Where(row => row.LoanApplicationId == id).ToListAsync();
        var finalBank = finalBanks.SingleOrDefault(row => row.IsSelected);
        if (finalBank is null || finalBank.Status != LoanBankOptionStatus.Approved || !finalBank.LouDocumentId.HasValue)
            return Results.BadRequest(new ApiError("Choose the final approved bank LOU before marking Done."));
        var finalTerms = await LoanBankWorkflow.ValidateFinalLouAsync(db, loan, finalBanks);
        if (!finalTerms.IsValid) return Results.BadRequest(finalTerms);
        var completionValidation = LoanDocumentRules.ValidateCompletion(loan, await db.DocumentBlobs.AsNoTracking().ToListAsync());
        if (!completionValidation.IsValid) return Results.BadRequest(completionValidation);
    }

    var payments = await db.PaymentRecords.AsNoTracking().ToListAsync();
    var deliveries = await db.DeliverySchedules.AsNoTracking().ToListAsync();
    var financeInvoices = await db.FinanceInvoices.AsNoTracking().ToListAsync();
    var collections = await db.CollectionTransactions.AsNoTracking().ToListAsync();
    var updatedLoans = existingLoans.Where(item => item.Id != loan.Id).Append(loan).ToList();
    var vehicle = await db.Vehicles.FirstAsync(item => item.Id == existingLoan.VehicleId);
    db.Entry(vehicle).CurrentValues.SetValues(WorkflowStatusRules.ApplyWorkflowStatus(vehicle, updatedLoans, payments, deliveries, financeInvoices, collections));

    await WhatsAppBusinessEvents.StageLoanStatusAsync(db, existingLoan, loan, whatsappCaptureEnabled, AuditTrail.ActorFrom(context.User));
    db.Entry(existingLoan).CurrentValues.SetValues(loan);
    ApiAudit.Add(db, context.User, "loan.updated", nameof(LoanApplication), loan.Id);
    await db.SaveChangesAsync();
    await loanTransaction.CommitAsync();
    return Results.Ok(loan);
}).RequireAuthorization("LoanRead");

backOffice.MapGet("/deliveries", async (AppDbContext db) => await db.DeliverySchedules.AsNoTracking().ToListAsync()).RequireAuthorization("Deliveries");
backOffice.MapGet("/deliveries/pic-options", async (UserManager<AppUser> userManager) =>
    Results.Ok(await DeliveryStaffDirectory.GetPicOptionsAsync(userManager))).RequireAuthorization("Deliveries");
backOffice.MapGet("/deliveries/invoice-update-requests", async (AppDbContext db) =>
    Results.Ok(DeliveryInvoiceUpdateQueueRules.Create(
        await db.DeliverySchedules.AsNoTracking().ToListAsync(),
        await db.Vehicles.AsNoTracking().ToListAsync(),
        await db.Customers.AsNoTracking().ToListAsync()))).RequireAuthorization("Finance");
backOffice.MapGet("/deliveries/workboard", async (AppDbContext db, UserManager<AppUser> userManager) =>
{
    var today = BusinessClock.Today();
    var deliveries = await db.DeliverySchedules.AsNoTracking().OrderBy(delivery => delivery.ScheduledDate).ToListAsync();
    var vehicles = (await db.Vehicles.AsNoTracking().ToListAsync()).ToDictionary(vehicle => vehicle.Id);
    var customers = (await db.Customers.AsNoTracking().ToListAsync()).ToDictionary(customer => customer.Id);
    var completedLoanByBuyer = (await db.LoanApplications.AsNoTracking()
            .Where(loan => loan.Status == LoanStatus.Done)
            .ToListAsync())
        .GroupBy(loan => (loan.VehicleId, loan.CustomerId))
        .ToDictionary(
            group => group.Key,
            group => group.OrderByDescending(loan => loan.DecisionAt ?? loan.SubmittedAt?.ToDateTime(TimeOnly.MinValue) ?? DateTime.MinValue)
                .ThenByDescending(loan => loan.Id)
                .First());
    var documents = await db.DocumentBlobs.AsNoTracking().Where(document => document.DeliveryScheduleId.HasValue).ToListAsync();
    var payments = await db.PaymentRecords.AsNoTracking().ToListAsync();
    var financeInvoices = await db.FinanceInvoices.AsNoTracking().ToListAsync();
    var collections = await db.CollectionTransactions.AsNoTracking().ToListAsync();
    var financeClearedVehicleIds = FinanceClearanceRules.ClearedVehicleIds(payments, financeInvoices, collections);
    var validPicUserIds = (await DeliveryStaffDirectory.GetPicOptionsAsync(userManager)).Select(option => option.Id).ToHashSet(StringComparer.Ordinal);
    var result = new List<DeliveryWorkboardItem>();
    foreach (var delivery in deliveries)
    {
        if (!vehicles.TryGetValue(delivery.VehicleId, out var vehicle)) continue;
        Customer? lockedCustomer = null;
        var hasCanonicalBuyer = delivery.CustomerId.HasValue
            && vehicle.CustomerId == delivery.CustomerId
            && customers.TryGetValue(delivery.CustomerId.Value, out lockedCustomer);
        var customer = hasCanonicalBuyer
            ? lockedCustomer!
            : new Customer { Id = Guid.Empty, Name = "Buyer not locked" };
        var effectiveDelivery = hasCanonicalBuyer ? delivery : delivery with { CustomerId = null };
        if (string.IsNullOrWhiteSpace(effectiveDelivery.PicUserId) || !validPicUserIds.Contains(effectiveDelivery.PicUserId))
        {
            effectiveDelivery = effectiveDelivery with { PicUserId = null, Pic = string.IsNullOrWhiteSpace(effectiveDelivery.Pic) ? "" : $"{effectiveDelivery.Pic} (inactive)" };
        }
        result.Add(DeliveryWorkboardRules.CreateItem(
            effectiveDelivery,
            vehicle,
            customer,
            financeClearedVehicleIds.Contains(vehicle.Id),
            documents,
            today,
            hasCanonicalBuyer ? completedLoanByBuyer.GetValueOrDefault((vehicle.Id, customer.Id)) : null));
    }
    return Results.Ok(result);
}).RequireAuthorization("Deliveries");

backOffice.MapGet("/inspections", async (AppDbContext db) =>
{
    var inspections = await db.InspectionRecords.AsNoTracking()
        .OrderBy(item => item.AppointmentDate)
        .ThenBy(item => item.AppointmentTime)
        .ThenBy(item => item.CreatedAt)
        .ToListAsync();
    var vehicles = (await db.Vehicles.AsNoTracking().Where(vehicle => inspections.Select(item => item.VehicleId).Contains(vehicle.Id)).ToListAsync())
        .ToDictionary(vehicle => vehicle.Id);
    var documents = await db.DocumentBlobs.AsNoTracking()
        .Where(document => document.InspectionId.HasValue && inspections.Select(item => item.Id).Contains(document.InspectionId.Value))
        .OrderByDescending(document => document.UploadedAt)
        .ToListAsync();
    return Results.Ok(inspections.Select(item => new
    {
        item.Id,
        item.VehicleId,
        item.Type,
        item.Company,
        item.Status,
        item.IsLorry,
        item.AppointmentDate,
        item.AppointmentTime,
        item.ReportExpiryDate,
        item.BookingReference,
        item.SourceReceiptNumber,
        item.ReceiptDate,
        item.ReceiptTotal,
        item.AllocatedAmount,
        item.SupplierInvoiceReference,
        item.Notes,
        item.CreatedAt,
        item.CreatedBy,
        item.CompletedAt,
        item.CompletedBy,
        PlateNumber = vehicles.TryGetValue(item.VehicleId, out var vehicle) ? vehicle.PlateNumber : "",
        VehicleLabel = vehicles.TryGetValue(item.VehicleId, out vehicle) ? $"{vehicle.PlateNumber} · {vehicle.Make} {vehicle.Model}".Trim() : "Vehicle not found",
        Documents = documents.Where(document => document.InspectionId == item.Id).Select(document => new
        {
            document.Id,
            document.Category,
            document.FileName,
            document.MimeType,
            document.Checksum,
            document.UploadedBy,
            document.UploadedAt
        })
    }));
}).RequireAuthorization("Deliveries");

backOffice.MapGet("/inspections/invoice-number-check", async (string? invoiceNumber, AppDbContext db) =>
{
    if (string.IsNullOrWhiteSpace(invoiceNumber))
    {
        return Results.BadRequest(new ValidationResult([new ValidationError(
            "inspection_supplier_invoice_reference_required",
            "Supplier invoice number is required.")]));
    }

    var existing = await db.InspectionRecords.AsNoTracking().ToListAsync();
    return Results.Ok(InspectionRules.CheckSupplierInvoiceReference(invoiceNumber, existing));
}).RequireAuthorization("Deliveries");

backOffice.MapGet("/inspections/export-autocount", async (string? company, DateOnly? from, DateOnly? to, AppDbContext db, HttpContext context) =>
{
    if (!context.User.IsInRole("BossAdmin"))
    {
        return Results.Json(new ApiError("Inspection AutoCount export requires BossAdmin access."), statusCode: StatusCodes.Status403Forbidden);
    }

    if (!Enum.TryParse<InspectionCompany>(company, ignoreCase: true, out var selectedCompany) || !Enum.IsDefined(selectedCompany))
    {
        return Results.BadRequest(new ApiError("Select a supported inspection company for export."));
    }

    if (from.HasValue != to.HasValue || from == default(DateOnly) || to == default(DateOnly) || from > to)
        return Results.BadRequest(new ApiError("Select both start and end receipt dates in chronological order."));
    var receiptFrom = from.GetValueOrDefault(DateOnly.MinValue);
    var receiptTo = to.GetValueOrDefault(DateOnly.MaxValue);

    var inspections = await db.InspectionRecords.AsNoTracking()
        .Where(item => item.Company == selectedCompany && item.Status != InspectionStatus.Cancelled &&
            (!item.ReceiptDate.HasValue || (item.ReceiptDate >= receiptFrom && item.ReceiptDate <= receiptTo)))
        .ToListAsync();
    if (inspections.Count == 0)
    {
        return Results.NotFound(new ApiError($"No active inspection bookings are available for {selectedCompany}."));
    }

    var vehicleIds = inspections.Select(item => item.VehicleId).Distinct().ToList();
    var vehicles = await db.Vehicles.AsNoTracking().Where(vehicle => vehicleIds.Contains(vehicle.Id)).ToListAsync();
    var workbook = AutoCountExcel.ExportInspection(new InspectionAutoCountExportInput(inspections, vehicles, selectedCompany));
    ApiAudit.Add(db, context.User, "inspection.autoCountExported", $"InspectionAutoCountExport[{selectedCompany}]", Guid.Empty);
    await db.SaveChangesAsync();
    return Results.File(workbook, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"inspection-autocount-{selectedCompany}.xlsx");
}).RequireAuthorization("BossAdmin");

backOffice.MapGet("/inspections/{id:guid}", async (Guid id, AppDbContext db) =>
{
    var inspection = await db.InspectionRecords.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id);
    if (inspection is null) return Results.NotFound();
    var vehicle = await db.Vehicles.AsNoTracking().FirstOrDefaultAsync(item => item.Id == inspection.VehicleId);
    var documents = await db.DocumentBlobs.AsNoTracking()
        .Where(document => document.InspectionId == id)
        .OrderByDescending(document => document.UploadedAt)
        .Select(document => new
        {
            document.Id,
            document.Category,
            document.FileName,
            document.MimeType,
            document.Checksum,
            document.UploadedBy,
            document.UploadedAt
        })
        .ToListAsync();
    return Results.Ok(new
    {
        inspection.Id,
        inspection.VehicleId,
        inspection.Type,
        inspection.Company,
        inspection.Status,
        inspection.IsLorry,
        inspection.AppointmentDate,
        inspection.AppointmentTime,
        inspection.ReportExpiryDate,
        inspection.BookingReference,
        inspection.SourceReceiptNumber,
        inspection.ReceiptDate,
        inspection.ReceiptTotal,
        inspection.AllocatedAmount,
        inspection.SupplierInvoiceReference,
        inspection.Notes,
        inspection.CreatedAt,
        inspection.CreatedBy,
        inspection.CompletedAt,
        inspection.CompletedBy,
        PlateNumber = vehicle?.PlateNumber,
        VehicleLabel = vehicle is null ? "Vehicle not found" : $"{vehicle.PlateNumber} · {vehicle.Make} {vehicle.Model}".Trim(),
        Documents = documents
    });
}).RequireAuthorization("Deliveries");

backOffice.MapPost("/inspections", async (CreateInspectionRequest request, AppDbContext db, HttpContext context) =>
{
    await using var createTransaction = await db.Database.BeginTransactionAsync();
    if (db.Database.IsNpgsql())
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(hashtextextended('inspection-paperwork', 0))");
    var normalizedReceipt = request.SourceReceiptNumber?.Trim().ToUpperInvariant() ?? "";
    var normalizedSupplierInvoiceReference = InspectionRules.NormalizeSupplierInvoiceReference(request.SupplierInvoiceReference);
    var supplierInvoiceLockKey = $"inspection-supplier-invoice:{normalizedSupplierInvoiceReference}";
    var sourceLockKey = $"inspection-receipt:{normalizedReceipt}";
    if (db.Database.IsNpgsql())
    {
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({supplierInvoiceLockKey}, 0))");
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({sourceLockKey}, 0))");
    }
    var vehicle = await db.Vehicles.AsNoTracking().FirstOrDefaultAsync(item => item.Id == request.VehicleId);
    if (vehicle is null) return Results.BadRequest(new ValidationResult([new ValidationError("vehicle_not_found", "Record must be linked to an existing car plate.")]));
    var allExisting = await db.InspectionRecords.AsNoTracking().ToListAsync();
    if (normalizedSupplierInvoiceReference.Length > 0 && allExisting.Any(item => string.Equals(
        InspectionRules.NormalizeSupplierInvoiceReference(item.SupplierInvoiceReference),
        normalizedSupplierInvoiceReference,
        StringComparison.OrdinalIgnoreCase)))
    {
        return Results.Conflict(new ValidationResult([new ValidationError(
            "inspection_supplier_invoice_reference_duplicate",
            "This supplier invoice number is already used. Use a different number.")]));
    }

    var existing = allExisting
        .Where(item => normalizedReceipt.Length > 0 && string.Equals(item.SourceReceiptNumber.Trim(), normalizedReceipt, StringComparison.OrdinalIgnoreCase))
        .ToList();
    var validation = InspectionRules.Validate(request, existing);
    if (!validation.IsValid) return Results.BadRequest(validation);
    var receiptTotal = existing.Count == 0 ? request.ReceiptTotal : existing[0].ReceiptTotal;
    if (existing.Count > 0 && request.ReceiptTotal != receiptTotal)
        return Results.BadRequest(new ValidationResult([new ValidationError("inspection_receipt_total_mismatch", "Use the same receipt total for every vehicle allocated from this receipt.")]));
    var allocated = existing.Sum(item => item.AllocatedAmount) + request.AllocatedAmount;
    if (allocated > receiptTotal)
        return Results.BadRequest(new ValidationResult([new ValidationError("inspection_receipt_allocation_exceeds_total", "This allocation would exceed the receipt total.")]));
    var inspection = InspectionRules.PrepareCreate(
        request,
        AuditTrail.ActorFrom(context.User),
        request.SupplierInvoiceReference?.Trim() ?? "");
    db.InspectionRecords.Add(inspection);
    ApiAudit.Add(db, context.User, "inspection.created", nameof(InspectionRecord), inspection.Id);
    try
    {
        await db.SaveChangesAsync();
        await createTransaction.CommitAsync();
        return Results.Created($"/api/inspections/{inspection.Id}", inspection);
    }
    catch (DbUpdateException exception) when (FinanceApi.IsUniqueViolation(exception))
    {
        return Results.Conflict(new ValidationResult([new ValidationError("inspection_reference_conflict", "This receipt allocation was created by another user. Refresh the inspection list and retry.")]));
    }
}).RequireAuthorization("Deliveries");

backOffice.MapPut("/inspections/{id:guid}", async (Guid id, UpdateInspectionRequest request, AppDbContext db, HttpContext context) =>
{
    await using var updateTransaction = await db.Database.BeginTransactionAsync();
    if (db.Database.IsNpgsql())
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(hashtextextended('inspection-paperwork', 0))");
    var inspection = await db.InspectionRecords.FirstOrDefaultAsync(item => item.Id == id);
    if (inspection is null) return Results.NotFound();
    if (db.Database.IsNpgsql())
    {
        var sourceLockKey = $"inspection-receipt:{inspection.SourceReceiptNumber.Trim().ToUpperInvariant()}";
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({sourceLockKey}, 0))");
    }
    var validation = InspectionRules.Validate(request, inspection);
    if (!validation.IsValid) return Results.BadRequest(validation);
    var siblingAllocations = await db.InspectionRecords.AsNoTracking()
        .Where(item => item.Id != id)
        .ToListAsync();
    var siblingForReceipt = siblingAllocations
        .Where(item => !string.IsNullOrWhiteSpace(inspection.SourceReceiptNumber) && string.Equals(item.SourceReceiptNumber.Trim(), inspection.SourceReceiptNumber.Trim(), StringComparison.OrdinalIgnoreCase))
        .ToList();
    if (siblingForReceipt.Count > 0 && request.ReceiptTotal != siblingForReceipt[0].ReceiptTotal)
        return Results.BadRequest(new ValidationResult([new ValidationError("inspection_receipt_total_mismatch", "Use the same receipt total for every vehicle allocated from this receipt.")]));
    var allocated = siblingForReceipt.Sum(item => item.AllocatedAmount) + request.AllocatedAmount;
    if (allocated > request.ReceiptTotal)
        return Results.BadRequest(new ValidationResult([new ValidationError("inspection_receipt_allocation_exceeds_total", "This allocation would exceed the receipt total.")]));
    if (request.Status == InspectionStatus.Completed && !await db.DocumentBlobs.AsNoTracking().AnyAsync(document =>
        document.InspectionId == inspection.Id && document.Category == FileCategory.InspectionReport))
    {
        return Results.BadRequest(new ValidationResult([new ValidationError("inspection_report_required", "Upload the completion report before marking the inspection completed.")]));
    }
    var updated = InspectionRules.ApplyUpdate(inspection, request, AuditTrail.ActorFrom(context.User));
    db.Entry(inspection).CurrentValues.SetValues(updated);
    ApiAudit.Add(db, context.User, "inspection.updated", nameof(InspectionRecord), inspection.Id);
    await db.SaveChangesAsync();
    await updateTransaction.CommitAsync();
    return Results.Ok(updated);
}).RequireAuthorization("Deliveries");

backOffice.MapPut("/inspections/{id:guid}/paperwork", async (Guid id, UpdateInspectionPaperworkRequest request, AppDbContext db, HttpContext context) =>
{
    await using var transaction = await db.Database.BeginTransactionAsync();
    if (db.Database.IsNpgsql())
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(hashtextextended('inspection-paperwork', 0))");
    var inspection = await db.InspectionRecords.FirstOrDefaultAsync(item => item.Id == id);
    if (inspection is null) return Results.NotFound();
    if (inspection.Status == InspectionStatus.Cancelled)
        return Results.BadRequest(new ApiError("Cancelled inspection paperwork cannot be edited."));
    var others = await db.InspectionRecords.AsNoTracking().Where(item => item.Id != id).ToListAsync();
    var invoice = request.SupplierInvoiceReference?.Trim() ?? "";
    var normalizedInvoice = InspectionRules.NormalizeSupplierInvoiceReference(invoice);
    if (normalizedInvoice.Length > 0 && others.Any(item => InspectionRules.NormalizeSupplierInvoiceReference(item.SupplierInvoiceReference) == normalizedInvoice))
        return Results.Conflict(new ValidationResult([new ValidationError("inspection_supplier_invoice_reference_duplicate", "This supplier invoice number is already used. Use a different number.")]));
    var source = normalizedInvoice.Length > 0 && normalizedInvoice == InspectionRules.NormalizeSupplierInvoiceReference(inspection.SupplierInvoiceReference)
        ? inspection.SourceReceiptNumber
        : InspectionRules.ResolveReceiptNumber(invoice, others.Append(inspection));
    if (source is null)
        return Results.BadRequest(new ValidationResult([new ValidationError("inspection_receipt_link_conflict", "This invoice matches conflicting original receipts. Ask Admin to confirm the receipt link.")]));
    var validation = InspectionRules.Validate(new CreateInspectionRequest(
        inspection.VehicleId, inspection.Type, inspection.Company, inspection.IsLorry, inspection.AppointmentDate,
        inspection.AppointmentTime, request.BookingReference, source, request.ReceiptTotal, request.AllocatedAmount, inspection.Notes, invoice, request.ReceiptDate), others);
    // Historical regular records may retain their original type while paperwork is completed.
    var errors = validation.Errors.Where(error => error.Code != "inspection_type_not_applicable").ToList();
    if (errors.Count > 0) return Results.BadRequest(new ValidationResult(errors));
    var siblings = others.Where(item => source.Length > 0 && string.Equals(item.SourceReceiptNumber.Trim(), source, StringComparison.OrdinalIgnoreCase)).ToList();
    if (siblings.Any(item => item.ReceiptTotal != request.ReceiptTotal))
        return Results.BadRequest(new ValidationResult([new ValidationError("inspection_receipt_total_mismatch", "Use the same receipt total for every vehicle allocated from this receipt.")]));
    if (siblings.Sum(item => item.AllocatedAmount) + request.AllocatedAmount > request.ReceiptTotal)
        return Results.BadRequest(new ValidationResult([new ValidationError("inspection_receipt_allocation_exceeds_total", "This allocation would exceed the receipt total.")]));
    var updated = inspection with
    {
        BookingReference = request.BookingReference?.Trim() ?? "",
        SupplierInvoiceReference = invoice,
        SourceReceiptNumber = source,
        ReceiptDate = request.ReceiptDate,
        ReceiptTotal = request.ReceiptTotal,
        AllocatedAmount = request.AllocatedAmount
    };
    db.Entry(inspection).CurrentValues.SetValues(updated);
    ApiAudit.Add(db, context.User, "inspection.paperworkUpdated", nameof(InspectionRecord), inspection.Id);
    await db.SaveChangesAsync();
    await transaction.CommitAsync();
    return Results.Ok(updated);
}).RequireAuthorization("Deliveries");

backOffice.MapGet("/deliveries/{id:guid}/activity", async (Guid id, AppDbContext db) =>
{
    if (!await db.DeliverySchedules.AsNoTracking().AnyAsync(delivery => delivery.Id == id)) return Results.NotFound();
    return Results.Ok(await db.DeliveryActivities.AsNoTracking()
        .Where(activity => activity.DeliveryScheduleId == id)
        .OrderByDescending(activity => activity.CreatedAt)
        .ToListAsync());
}).RequireAuthorization("Deliveries");
backOffice.MapPost("/deliveries", async (DeliverySchedule incoming, AppDbContext db, HttpContext context, UserManager<AppUser> userManager) =>
{
    var picResolution = await DeliveryStaffDirectory.ResolvePicAsync(incoming.PicUserId, userManager);
    if (!picResolution.Validation.IsValid) return Results.BadRequest(picResolution.Validation);
    await using var createTransaction = await DeliveryConcurrencyLock.BeginVehiclesAsync(db, [incoming.VehicleId]);
    var vehicle = await db.Vehicles.AsNoTracking().FirstOrDefaultAsync(item => item.Id == incoming.VehicleId);
    if (vehicle?.CustomerId is not { } customerId || !await db.Customers.AsNoTracking().AnyAsync(customer => customer.Id == customerId))
    {
        return Results.BadRequest(new ValidationResult([new ValidationError("vehicle_customer_required", "Delivery requires a confirmed buyer on the vehicle.")]));
    }
    var deliveries = await db.DeliverySchedules.AsNoTracking().ToListAsync();
    var eligibilityValidation = DeliveryMutationRules.ValidateCreateEligibility(vehicle, deliveries);
    if (!eligibilityValidation.IsValid) return Results.BadRequest(eligibilityValidation);
    var loanEligibility = LoanDeliveryEligibilityRules.ValidateForCreate(vehicle, await db.LoanApplications.AsNoTracking().ToListAsync());
    if (!loanEligibility.IsValid) return Results.BadRequest(loanEligibility);
    var activeValidation = DeliveryWorkboardRules.ValidateSingleActive(incoming.VehicleId, null, deliveries);
    if (!activeValidation.IsValid) return Results.Conflict(activeValidation);
    var delivery = DeliveryMutationRules.PrepareCreate(incoming, customerId, picResolution.User!.Id, picResolution.DisplayName!);
    var deliveryValidation = DeliveryRules.Validate(delivery);
    if (!deliveryValidation.IsValid) return Results.BadRequest(deliveryValidation);
    var scheduleValidation = DeliveryMutationRules.ValidateActiveSchedule(delivery);
    if (!scheduleValidation.IsValid) return Results.BadRequest(scheduleValidation);
    db.DeliverySchedules.Add(delivery);
    await DeliveryPaymentScheduleSync.ApplyAsync(db, delivery);
    db.DeliveryActivities.Add(DeliveryActivityAudit.Create(delivery.Id, context, "Delivery plan created", "Created"));
    ApiAudit.Add(db, context.User, "delivery.created", nameof(DeliverySchedule), delivery.Id);
    await WhatsAppWorkflowEvents.StageAsync(db, WhatsAppWorkflowEvents.DeliveryBookingCreated, delivery.Id, 1, vehicle,
        AuditTrail.ActorFrom(context.User), DateTimeOffset.UtcNow.ToUnixTimeSeconds(), context.RequestAborted);
    await db.SaveChangesAsync();
    await createTransaction.CommitAsync();
    return Results.Created($"/api/deliveries/{delivery.Id}", delivery);
}).RequireAuthorization("Deliveries");
backOffice.MapPut("/deliveries/{id:guid}", async (Guid id, DeliverySchedule incoming, AppDbContext db, HttpContext context, UserManager<AppUser> userManager) =>
{
    if (id != incoming.Id) return Results.BadRequest(ApiErrors.RouteIdMismatch("delivery"));
    var initialVehicleId = await DeliveryConcurrencyLock.FindVehicleIdAsync(db, id);
    if (!initialVehicleId.HasValue) return Results.NotFound();
    await using var updateTransaction = await DeliveryConcurrencyLock.BeginDeliveryAsync(db, initialVehicleId.Value, id);
    var existingDelivery = await db.DeliverySchedules.FirstOrDefaultAsync(item => item.Id == id);
    if (existingDelivery is null) return Results.NotFound();
    var terminalValidation = DeliveryRules.ValidateTransition(existingDelivery, existingDelivery);
    if (!terminalValidation.IsValid) return Results.BadRequest(terminalValidation);
    if (incoming.VehicleId != existingDelivery.VehicleId)
    {
        return Results.BadRequest(new ValidationResult([new ValidationError("delivery_identity_locked", "Vehicle and buyer are locked when a delivery plan is created.")]));
    }
    var vehicle = await db.Vehicles.AsNoTracking().FirstOrDefaultAsync(item => item.Id == existingDelivery.VehicleId);
    if (vehicle is null) return Results.BadRequest(new ValidationResult([new ValidationError("vehicle_not_found", "Delivery vehicle no longer exists.")]));
    var lockedCustomerId = existingDelivery.CustomerId;
    if (!lockedCustomerId.HasValue || !await db.Customers.AsNoTracking().AnyAsync(customer => customer.Id == lockedCustomerId.Value))
    {
        return Results.BadRequest(new ValidationResult([new ValidationError("delivery_customer_required", "Delivery buyer is not locked. Ask Admin to confirm the correct buyer before continuing.")]));
    }
    if (vehicle.CustomerId != lockedCustomerId)
    {
        return Results.BadRequest(new ValidationResult([new ValidationError("delivery_buyer_not_canonical", "Vehicle buyer changed. Ask Admin to confirm the same canonical buyer on delivery before continuing.")]));
    }
    if (incoming.CustomerId.HasValue && incoming.CustomerId != lockedCustomerId)
    {
        return Results.BadRequest(new ValidationResult([new ValidationError("delivery_identity_locked", "Vehicle and buyer are locked when a delivery plan is created.")]));
    }
    var requestedPicUserId = string.IsNullOrWhiteSpace(incoming.PicUserId) ? existingDelivery.PicUserId : incoming.PicUserId;
    var picResolution = await DeliveryStaffDirectory.ResolvePicAsync(requestedPicUserId, userManager);
    if (!picResolution.Validation.IsValid) return Results.BadRequest(picResolution.Validation);
    var delivery = DeliveryMutationRules.PrepareUpdate(existingDelivery, incoming, picResolution.User!.Id, picResolution.DisplayName!);
    var rescheduleValidation = DeliveryMutationRules.ValidateReschedule(existingDelivery, delivery);
    if (!rescheduleValidation.IsValid) return Results.BadRequest(rescheduleValidation);
    var deliveryValidation = DeliveryRules.Validate(delivery);
    if (!deliveryValidation.IsValid) return Results.BadRequest(deliveryValidation);
    var scheduleValidation = DeliveryMutationRules.ValidateActiveSchedule(delivery);
    if (!scheduleValidation.IsValid) return Results.BadRequest(scheduleValidation);
    var summary = DeliveryMutationRules.ActivitySummary(existingDelivery, delivery);
    var roadTaxValidation = DeliveryDocumentRules.ValidateRoadTaxConfirmation(existingDelivery, delivery,
        await db.DocumentBlobs.AsNoTracking().Where(document => document.VehicleId == delivery.VehicleId && document.DeliveryScheduleId == delivery.Id).ToListAsync());
    if (!roadTaxValidation.IsValid) return Results.BadRequest(roadTaxValidation);
    db.Entry(existingDelivery).CurrentValues.SetValues(delivery);
    await DeliveryPaymentScheduleSync.ApplyAsync(db, delivery);
    db.DeliveryActivities.Add(DeliveryActivityAudit.Create(delivery.Id, context, summary, "Updated"));
    ApiAudit.Add(db, context.User, "delivery.updated", nameof(DeliverySchedule), delivery.Id);
    await db.SaveChangesAsync();
    await updateTransaction.CommitAsync();
    return Results.Ok(delivery);
}).RequireAuthorization("Deliveries");
backOffice.MapPost("/deliveries/{id:guid}/release", async (Guid id, AppDbContext db, HttpContext context, UserManager<AppUser> userManager) =>
{
    var initialVehicleId = await DeliveryConcurrencyLock.FindVehicleIdAsync(db, id);
    if (!initialVehicleId.HasValue) return Results.NotFound();
    await using var releaseTransaction = await DeliveryConcurrencyLock.BeginDeliveryAsync(db, initialVehicleId.Value, id);
    var delivery = await db.DeliverySchedules.FirstOrDefaultAsync(item => item.Id == id);
    if (delivery is null) return Results.NotFound();
    var terminalValidation = DeliveryRules.ValidateTransition(delivery, delivery);
    if (!terminalValidation.IsValid) return Results.BadRequest(terminalValidation);
    var activeValidation = DeliveryWorkboardRules.ValidateSingleActive(delivery.VehicleId, delivery.Id, await db.DeliverySchedules.AsNoTracking().ToListAsync());
    if (!activeValidation.IsValid) return Results.Conflict(activeValidation);
    if (!delivery.CustomerId.HasValue || string.IsNullOrWhiteSpace(delivery.PicUserId))
    {
        return Results.BadRequest(new ValidationResult([new ValidationError("delivery_identity_incomplete", "Delivery requires a locked buyer and staff PIC before release.")]));
    }
    var picResolution = await DeliveryStaffDirectory.ResolvePicAsync(delivery.PicUserId, userManager);
    if (!picResolution.Validation.IsValid) return Results.BadRequest(picResolution.Validation);
    var vehicle = await db.Vehicles.FirstOrDefaultAsync(item => item.Id == delivery.VehicleId);
    var customer = await db.Customers.AsNoTracking().FirstOrDefaultAsync(item => item.Id == delivery.CustomerId);
    if (vehicle is null || customer is null) return Results.BadRequest(new ValidationResult([new ValidationError("delivery_identity_incomplete", "Delivery vehicle or buyer no longer exists.")]));
    if (vehicle.CustomerId != delivery.CustomerId) return Results.BadRequest(new ValidationResult([new ValidationError("delivery_buyer_not_canonical", "Vehicle buyer and locked delivery buyer must match before release.")]));
    var payments = await db.PaymentRecords.AsNoTracking().ToListAsync();
    var financeInvoices = await db.FinanceInvoices.AsNoTracking().ToListAsync();
    var collections = await db.CollectionTransactions.AsNoTracking().ToListAsync();
    var financeCleared = FinanceClearanceRules.IsVehicleCleared(delivery.VehicleId, payments, financeInvoices, collections);
    var documents = await db.DocumentBlobs.AsNoTracking().Where(document => document.DeliveryScheduleId == delivery.Id).ToListAsync();
    var workboardItem = DeliveryWorkboardRules.CreateItem(delivery, vehicle, customer, financeCleared, documents, BusinessClock.Today());
    if (!workboardItem.CanRelease)
    {
        var code = financeCleared ? "delivery_release_blocked" : "delivery_finance_not_cleared";
        return Results.BadRequest(new ValidationResult([new ValidationError(code, workboardItem.Blocker ?? workboardItem.NextAction)]));
    }
    var releasedAt = DateTime.UtcNow;
    var released = delivery with
    {
        Status = DeliveryStatus.Released,
        ReleasedAt = releasedAt,
        ReleasedByUserId = StaffIdentity.CurrentUserId(context)
    };
    db.Entry(delivery).CurrentValues.SetValues(released);
    await DeliveryPaymentScheduleSync.ApplyAsync(db, released);
    var loans = await db.LoanApplications.AsNoTracking().ToListAsync();
    var deliveries = (await db.DeliverySchedules.AsNoTracking().ToListAsync()).Where(item => item.Id != id).Append(released);
    db.Entry(vehicle).CurrentValues.SetValues(WorkflowStatusRules.ApplyWorkflowStatus(vehicle, loans, payments, deliveries, financeInvoices, collections));
    var openVehicleLeads = await db.Leads
        .Where(lead => lead.VehicleId == delivery.VehicleId && lead.Status != LeadStatus.Closed)
        .ToListAsync();
    var leadClosures = DeliveryLeadClosureRules.CloseOpenLeads(delivery.VehicleId, delivery.CustomerId.Value, vehicle.SalesAgentUserId, openVehicleLeads);
    foreach (var closure in leadClosures)
    {
        var existingLead = openVehicleLeads.First(lead => lead.Id == closure.Lead.Id);
        db.Entry(existingLead).CurrentValues.SetValues(closure.Lead);
        ApiAudit.Add(db, context.User, $"lead.closedByDeliveryRelease.{closure.Outcome.ToString().ToLowerInvariant()}", nameof(Lead), closure.Lead.Id);
    }
    var soldLeadCount = leadClosures.Count(closure => closure.Outcome == LeadClosureOutcome.Sold);
    var lostLeadCount = leadClosures.Count - soldLeadCount;
    var releaseSummary = leadClosures.Count == 0
        ? "Vehicle released to customer; no open leads required closure"
        : $"Vehicle released to customer; {soldLeadCount} lead closed Sold and {lostLeadCount} closed Lost";
    db.DeliveryActivities.Add(DeliveryActivityAudit.Create(id, context, releaseSummary, "Released"));
    ApiAudit.Add(db, context.User, "delivery.released", nameof(DeliverySchedule), id);
    await WhatsAppWorkflowEvents.StageAsync(db, WhatsAppWorkflowEvents.DeliveryRelease, id, 1, vehicle,
        AuditTrail.ActorFrom(context.User), DateTimeOffset.UtcNow.ToUnixTimeSeconds());
    await db.SaveChangesAsync();
    await releaseTransaction.CommitAsync();
    return Results.Ok(released);
}).RequireAuthorization("Deliveries");
backOffice.MapPost("/deliveries/{id:guid}/cancel", async (Guid id, DeliveryCancelRequest request, AppDbContext db, HttpContext context) =>
{
    var reasonValidation = DeliveryMutationRules.ValidateReason(request.Reason, "delivery_cancellation_reason_required", "Give a cancellation reason before cancelling delivery.");
    if (!reasonValidation.IsValid) return Results.BadRequest(reasonValidation);
    var initialVehicleId = await DeliveryConcurrencyLock.FindVehicleIdAsync(db, id);
    if (!initialVehicleId.HasValue) return Results.NotFound();
    await using var cancelTransaction = await DeliveryConcurrencyLock.BeginDeliveryAsync(db, initialVehicleId.Value, id);
    var delivery = await db.DeliverySchedules.FirstOrDefaultAsync(item => item.Id == id);
    if (delivery is null) return Results.NotFound();
    var terminalValidation = DeliveryRules.ValidateTransition(delivery, delivery);
    if (!terminalValidation.IsValid) return Results.BadRequest(terminalValidation);
    var cancelledAt = DateTime.UtcNow;
    var cancelled = delivery with
    {
        Status = DeliveryStatus.Cancelled,
        CancellationReason = request.Reason.Trim(),
        InvoiceUpdateResolvedAt = DeliveryWorkboardRules.HasOpenInvoiceUpdateRequest(delivery) ? cancelledAt : delivery.InvoiceUpdateResolvedAt,
        InvoiceUpdateResolvedByUserId = DeliveryWorkboardRules.HasOpenInvoiceUpdateRequest(delivery) ? StaffIdentity.CurrentUserId(context) : delivery.InvoiceUpdateResolvedByUserId
    };
    db.Entry(delivery).CurrentValues.SetValues(cancelled);
    await DeliveryPaymentScheduleSync.ApplyAsync(db, cancelled);
    await WhatsAppWorkflowEvents.ResolveInvoiceUpdateAsync(db, id, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
    db.DeliveryActivities.Add(DeliveryActivityAudit.Create(id, context, $"Delivery cancelled: {request.Reason.Trim()}", "Cancelled"));
    ApiAudit.Add(db, context.User, "delivery.cancelled", nameof(DeliverySchedule), id);
    await db.SaveChangesAsync();
    await cancelTransaction.CommitAsync();
    return Results.Ok(cancelled);
}).RequireAuthorization("Deliveries");
backOffice.MapPost("/deliveries/{id:guid}/correct-buyer", async (Guid id, DeliveryBuyerCorrectionRequest request, AppDbContext db, HttpContext context) =>
{
    var reasonValidation = DeliveryMutationRules.ValidateReason(request.Reason, "delivery_buyer_correction_reason_required", "Explain why the locked delivery buyer must be corrected.");
    if (!reasonValidation.IsValid) return Results.BadRequest(reasonValidation);
    if (request.CustomerId == Guid.Empty) return Results.BadRequest(new ValidationResult([new ValidationError("delivery_customer_required", "Select the confirmed buyer.")]));
    var initialVehicleId = await DeliveryConcurrencyLock.FindVehicleIdAsync(db, id);
    if (!initialVehicleId.HasValue) return Results.NotFound();
    await using var correctionTransaction = await DeliveryConcurrencyLock.BeginDeliveryAsync(db, initialVehicleId.Value, id);
    var delivery = await db.DeliverySchedules.FirstOrDefaultAsync(item => item.Id == id);
    if (delivery is null) return Results.NotFound();
    var terminalValidation = DeliveryRules.ValidateTransition(delivery, delivery);
    if (!terminalValidation.IsValid) return Results.BadRequest(terminalValidation);
    var vehicle = await db.Vehicles.FirstOrDefaultAsync(item => item.Id == delivery.VehicleId);
    if (vehicle is null) return Results.BadRequest(new ValidationResult([new ValidationError("vehicle_not_found", "Delivery vehicle no longer exists.")]));
    if (vehicle.CustomerId != request.CustomerId && await BookingDeposits.HasActiveAsync(db, vehicle.Id))
        return Results.Conflict(new ApiError("Reverse the active booking deposit before changing its confirmed buyer."));
    if (!await db.Customers.AsNoTracking().AnyAsync(customer => customer.Id == request.CustomerId))
    {
        return Results.BadRequest(new ValidationResult([new ValidationError("customer_not_found", "Selected buyer does not exist.")]));
    }
    var receivableBuyerValidation = FinanceV2Rules.ValidateReceivableBuyer(
        request.CustomerId,
        await db.PaymentRecords.AsNoTracking().Where(payment => payment.VehicleId == delivery.VehicleId).ToListAsync());
    if (!receivableBuyerValidation.IsValid) return Results.Conflict(receivableBuyerValidation);
    if (await db.DeliverySchedules.AsNoTracking().AnyAsync(other =>
            other.Id != id &&
            other.VehicleId == delivery.VehicleId &&
            other.Status != DeliveryStatus.Cancelled &&
            other.CustomerId != request.CustomerId))
    {
        return Results.Conflict(new ValidationResult([new ValidationError("delivery_buyer_history_conflict", "Another delivery record for this vehicle is locked to a different buyer.")]));
    }
    if (await db.DocumentBlobs.AsNoTracking().AnyAsync(document => document.DeliveryScheduleId == id && document.CustomerId != request.CustomerId))
    {
        return Results.Conflict(new ValidationResult([new ValidationError("delivery_buyer_evidence_exists", "Buyer cannot be corrected after evidence has been uploaded for another customer.")]));
    }
    var updated = delivery with { CustomerId = request.CustomerId };
    db.Entry(delivery).CurrentValues.SetValues(updated);
    if (vehicle.CustomerId != request.CustomerId)
    {
        db.Entry(vehicle).Property(item => item.CustomerId).CurrentValue = request.CustomerId;
        ApiAudit.Add(db, context.User, "vehicle.customerCorrected", nameof(Vehicle), vehicle.Id);
    }
    db.DeliveryActivities.Add(DeliveryActivityAudit.Create(id, context, $"Admin corrected the locked buyer: {request.Reason.Trim()}", "BuyerCorrected"));
    ApiAudit.Add(db, context.User, "delivery.buyerCorrected", nameof(DeliverySchedule), id);
    await db.SaveChangesAsync();
    await correctionTransaction.CommitAsync();
    return Results.Ok(updated);
}).RequireAuthorization("BossAdmin");
backOffice.MapPost("/deliveries/{id:guid}/request-invoice-update", async (Guid id, DeliveryInvoiceUpdateRequest request, AppDbContext db, HttpContext context) =>
{
    var reasonValidation = DeliveryMutationRules.ValidateReason(request.Reason, "delivery_invoice_update_reason_required", "Explain what Finance needs to update on the invoice.");
    if (!reasonValidation.IsValid) return Results.BadRequest(reasonValidation);
    var initialVehicleId = await DeliveryConcurrencyLock.FindVehicleIdAsync(db, id);
    if (!initialVehicleId.HasValue) return Results.NotFound();
    await using var requestTransaction = await DeliveryConcurrencyLock.BeginDeliveryAsync(db, initialVehicleId.Value, id);
    var delivery = await db.DeliverySchedules.FirstOrDefaultAsync(item => item.Id == id);
    if (delivery is null) return Results.NotFound();
    var terminalValidation = DeliveryRules.ValidateTransition(delivery, delivery);
    if (!terminalValidation.IsValid) return Results.BadRequest(terminalValidation);
    var invoiceUpdateValidation = FinanceV2Rules.ValidateDeliveryInvoiceUpdateBoundary(
        await db.FinanceInvoices.AsNoTracking().FirstOrDefaultAsync(invoice => invoice.VehicleId == delivery.VehicleId));
    if (!invoiceUpdateValidation.IsValid) return Results.Conflict(invoiceUpdateValidation);
    var canonicalCustomerId = await db.Vehicles.AsNoTracking()
        .Where(vehicle => vehicle.Id == delivery.VehicleId)
        .Select(vehicle => vehicle.CustomerId)
        .FirstOrDefaultAsync();
    if (!delivery.CustomerId.HasValue || canonicalCustomerId != delivery.CustomerId)
    {
        return Results.BadRequest(new ValidationResult([new ValidationError("delivery_buyer_not_canonical", "Confirm the canonical buyer before requesting an invoice update.")]));
    }
    if (DeliveryWorkboardRules.HasOpenInvoiceUpdateRequest(delivery))
    {
        return Results.Conflict(new ValidationResult([new ValidationError("delivery_invoice_update_open", "Finance already has an open invoice update request for this delivery.")]));
    }
    var updated = delivery with
    {
        InvoiceUpdateRequestedAt = DateTime.UtcNow,
        InvoiceUpdateRequestedByUserId = StaffIdentity.CurrentUserId(context),
        InvoiceUpdateRequestReason = request.Reason.Trim()
    };
    db.Entry(delivery).CurrentValues.SetValues(updated);
    db.DeliveryActivities.Add(DeliveryActivityAudit.Create(id, context, $"Invoice update requested: {request.Reason.Trim()}", "InvoiceUpdateRequested"));
    ApiAudit.Add(db, context.User, "delivery.invoiceUpdateRequested", nameof(DeliverySchedule), id);
    var invoiceVehicle = await db.Vehicles.AsNoTracking().SingleAsync(vehicle => vehicle.Id == delivery.VehicleId);
    var invoiceEventVersion = await WhatsAppWorkflowEvents.NextVersionAsync(db, WhatsAppWorkflowEvents.InvoiceUpdateRequest, id);
    await WhatsAppWorkflowEvents.StageAsync(db, WhatsAppWorkflowEvents.InvoiceUpdateRequest, id, invoiceEventVersion,
        invoiceVehicle, AuditTrail.ActorFrom(context.User), DateTimeOffset.UtcNow.ToUnixTimeSeconds());
    await db.SaveChangesAsync();
    await requestTransaction.CommitAsync();
    return Results.Ok(updated);
}).RequireAuthorization("Deliveries");
backOffice.MapPost("/deliveries/{id:guid}/resolve-invoice-update", async (Guid id, AppDbContext db, HttpContext context) =>
{
    var initialVehicleId = await DeliveryConcurrencyLock.FindVehicleIdAsync(db, id);
    if (!initialVehicleId.HasValue) return Results.NotFound();
    await using var resolveTransaction = await DeliveryConcurrencyLock.BeginDeliveryAsync(db, initialVehicleId.Value, id);
    var delivery = await db.DeliverySchedules.FirstOrDefaultAsync(item => item.Id == id);
    if (delivery is null) return Results.NotFound();
    var terminalValidation = DeliveryRules.ValidateTransition(delivery, delivery);
    if (!terminalValidation.IsValid) return Results.BadRequest(terminalValidation);
    var canonicalCustomerId = await db.Vehicles.AsNoTracking()
        .Where(vehicle => vehicle.Id == delivery.VehicleId)
        .Select(vehicle => vehicle.CustomerId)
        .FirstOrDefaultAsync();
    if (!delivery.CustomerId.HasValue ||
        canonicalCustomerId != delivery.CustomerId ||
        !await db.Customers.AsNoTracking().AnyAsync(customer => customer.Id == delivery.CustomerId.Value))
    {
        return Results.BadRequest(new ValidationResult([new ValidationError("delivery_buyer_not_canonical", "Confirm the canonical buyer before resolving the invoice update request.")]));
    }
    if (!DeliveryWorkboardRules.HasOpenInvoiceUpdateRequest(delivery))
    {
        return Results.BadRequest(new ValidationResult([new ValidationError("delivery_invoice_update_not_open", "This delivery has no open invoice update request.")]));
    }
    var invoiceUpdateValidation = FinanceV2Rules.ValidateDeliveryInvoiceUpdateBoundary(
        await db.FinanceInvoices.AsNoTracking().FirstOrDefaultAsync(invoice => invoice.VehicleId == delivery.VehicleId));
    if (!invoiceUpdateValidation.IsValid) return Results.Conflict(invoiceUpdateValidation);
    var updated = delivery with { InvoiceUpdateResolvedAt = DateTime.UtcNow, InvoiceUpdateResolvedByUserId = StaffIdentity.CurrentUserId(context) };
    db.Entry(delivery).CurrentValues.SetValues(updated);
    db.DeliveryActivities.Add(DeliveryActivityAudit.Create(id, context, "Finance resolved the invoice update request", "InvoiceUpdateResolved"));
    ApiAudit.Add(db, context.User, "delivery.invoiceUpdateResolved", nameof(DeliverySchedule), id);
    await WhatsAppWorkflowEvents.ResolveInvoiceUpdateAsync(db, id, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
    await db.SaveChangesAsync();
    await resolveTransaction.CommitAsync();
    return Results.Ok(new { id = updated.Id, resolvedAt = updated.InvoiceUpdateResolvedAt });
}).RequireAuthorization("Finance");

backOffice.MapGet("/delivery-accounting-charges", async (AppDbContext db) =>
    await db.DeliveryAccountingCharges.AsNoTracking().OrderByDescending(charge => charge.InvoiceDate).ToListAsync()).RequireAuthorization("DeliveryAccountingRead");
backOffice.MapPost("/delivery-accounting-charges", async (DeliveryAccountingCharge charge, AppDbContext db, HttpContext context) =>
{
    var delivery = await db.DeliverySchedules.AsNoTracking().FirstOrDefaultAsync(item => item.Id == charge.DeliveryScheduleId);
    var supplier = charge.SupplierId.HasValue ? await db.Suppliers.AsNoTracking().FirstOrDefaultAsync(item => item.Id == charge.SupplierId) : null;
    if (charge.SupplierId.HasValue && !SupplierRules.IsAllowedForOperationalWrite(supplier, charge.SupplierId))
        return Results.BadRequest(new ApiError("Select an active supplier for this delivery accounting charge."));
    charge = charge with
    {
        AccountingStatus = AccountingConfirmationStatus.Draft,
        UpdatedBy = StaffIdentity.CurrentUserId(context),
        UpdatedAt = DateTime.UtcNow,
        AccountingConfirmedBy = null,
        AccountingConfirmedAt = null
    };
    var validation = DeliveryAccountingChargeRules.Validate(charge, delivery, supplier);
    if (!validation.IsValid) return Results.BadRequest(validation);
    if (await db.DeliveryAccountingCharges.AnyAsync(item => item.DeliveryScheduleId == charge.DeliveryScheduleId && item.ChargeType == charge.ChargeType))
        return Results.Conflict(new ApiError("This delivery already has the selected insurance or road-tax charge."));
    db.DeliveryAccountingCharges.Add(charge);
    ApiAudit.Add(db, context.User, "deliveryAccountingCharge.created", nameof(DeliveryAccountingCharge), charge.Id);
    await db.SaveChangesAsync();
    return Results.Created($"/api/delivery-accounting-charges/{charge.Id}", charge);
}).RequireAuthorization("Deliveries");
backOffice.MapPut("/delivery-accounting-charges/{id:guid}", async (Guid id, DeliveryAccountingCharge charge, AppDbContext db, HttpContext context) =>
{
    if (id != charge.Id) return Results.BadRequest(ApiErrors.RouteIdMismatch("delivery accounting charge"));
    var existing = await db.DeliveryAccountingCharges.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id);
    if (existing is null) return Results.NotFound();
    if (existing.AccountingStatus == AccountingConfirmationStatus.FinanceConfirmed) return Results.Conflict(new ApiError("Finance-confirmed delivery accounting charges cannot be edited."));
    var delivery = await db.DeliverySchedules.AsNoTracking().FirstOrDefaultAsync(item => item.Id == charge.DeliveryScheduleId);
    var supplier = charge.SupplierId.HasValue ? await db.Suppliers.AsNoTracking().FirstOrDefaultAsync(item => item.Id == charge.SupplierId) : null;
    if (charge.SupplierId.HasValue && !SupplierRules.IsAllowedForOperationalWrite(supplier, charge.SupplierId, existing.SupplierId))
        return Results.BadRequest(new ApiError("Select an active supplier for this delivery accounting charge."));
    charge = charge with { AccountingStatus = AccountingConfirmationStatus.Draft, UpdatedBy = StaffIdentity.CurrentUserId(context), UpdatedAt = DateTime.UtcNow, AccountingConfirmedBy = null, AccountingConfirmedAt = null };
    var validation = DeliveryAccountingChargeRules.Validate(charge, delivery, supplier);
    if (!validation.IsValid) return Results.BadRequest(validation);
    db.DeliveryAccountingCharges.Update(charge);
    ApiAudit.Add(db, context.User, "deliveryAccountingCharge.updated", nameof(DeliveryAccountingCharge), id);
    await db.SaveChangesAsync();
    return Results.Ok(charge);
}).RequireAuthorization("Deliveries");
backOffice.MapPost("/delivery-accounting-charges/{id:guid}/confirm", async (Guid id, AppDbContext db, HttpContext context) =>
{
    var charge = await db.DeliveryAccountingCharges.FirstOrDefaultAsync(item => item.Id == id);
    if (charge is null) return Results.NotFound();
    var updated = charge with { AccountingStatus = AccountingConfirmationStatus.FinanceConfirmed, AccountingConfirmedBy = StaffIdentity.CurrentUserId(context), AccountingConfirmedAt = DateTime.UtcNow };
    db.Entry(charge).CurrentValues.SetValues(updated);
    ApiAudit.Add(db, context.User, "deliveryAccountingCharge.confirmed", nameof(DeliveryAccountingCharge), id);
    await db.SaveChangesAsync();
    return Results.Ok(updated);
}).RequireAuthorization("Finance");

backOffice.MapGet("/repairs", async (AppDbContext db) => await db.RepairJobs.AsNoTracking().ToListAsync()).RequireAuthorization("Repairs");
backOffice.MapPost("/repairs/receipt-batch", RepairReceiptBatch.CreateAsync).RequireAuthorization("Repairs").DisableAntiforgery();
backOffice.MapGet("/repairs/receipt-batch/availability", RepairReceiptBatch.CheckAvailabilityAsync).RequireAuthorization("Repairs");
backOffice.MapPost("/repairs/receipt-batch/ocr", RepairReceiptBatch.PreviewOcrAsync).RequireAuthorization("Repairs").DisableAntiforgery();
backOffice.MapPost("/repairs", async (RepairJob repair, AppDbContext db, HttpContext context) =>
{
    repair = RepairApprovalRules.PrepareForCreate(repair);
    var validation = WorkflowReferenceRules.ValidateVehicleLink(repair.VehicleId, await db.Vehicles.AsNoTracking().ToListAsync());
    if (!validation.IsValid) return Results.BadRequest(validation);
    var repairValidation = RepairRules.Validate(repair);
    if (!repairValidation.IsValid) return Results.BadRequest(repairValidation);
    db.RepairJobs.Add(repair);
    ApiAudit.Add(db, context.User, "repair.created", nameof(RepairJob), repair.Id);
    await db.SaveChangesAsync();
    return Results.Created($"/api/repairs/{repair.Id}", repair);
}).RequireAuthorization("Repairs");
backOffice.MapPost("/repairs/from-receipt", async (CreateRepairWithReceiptRequest request, AppDbContext db, HttpContext context) =>
{
    var repair = RepairApprovalRules.PrepareForCreate(request.Repair);
    if (request.Invoice.PaidAt.HasValue) return Results.BadRequest(new ApiError("Record payment only after repair approval."));
    await using var transaction = await DeliveryConcurrencyLock.BeginRepairReceiptAsync(db, repair.VehicleId, request.Receipt.DocumentId);
    await DeliveryConcurrencyLock.AcquireSupplierInvoiceReferencesAsync(db);

    var existingReceipt = await db.RepairReceipts.AsNoTracking().FirstOrDefaultAsync(item => item.DocumentId == request.Receipt.DocumentId);
    if (existingReceipt is not null)
    {
        var savedRepair = await db.RepairJobs.AsNoTracking().FirstOrDefaultAsync(item => item.Id == existingReceipt.RepairJobId);
        var savedDocument = await db.DocumentBlobs.AsNoTracking().FirstOrDefaultAsync(item => item.Id == request.Receipt.DocumentId);
        var savedItems = await db.RepairReceiptItems.AsNoTracking()
            .Where(item => item.RepairReceiptId == existingReceipt.Id)
            .OrderBy(item => item.SortOrder)
            .ToListAsync();
        if (savedRepair is null ||
            savedDocument is null ||
            savedDocument.VehicleId != savedRepair.VehicleId ||
            savedDocument.Category != FileCategory.RepairInvoice ||
            savedDocument.RepairJobId != savedRepair.Id)
        {
            return Results.Conflict(new ApiError("This repair receipt cannot be retried because its saved record is incomplete."));
        }

        var savedInvoices = await db.SupplierInvoices.AsNoTracking()
            .Where(item => item.VehicleId == savedRepair.VehicleId)
            .ToListAsync();
        var savedInvoice = savedInvoices.FirstOrDefault(invoice =>
            RepairReceiptRules.MatchesSavedCreate(savedRepair, invoice, existingReceipt, savedItems, request));
        if (savedInvoice is null)
        {
            return Results.Conflict(new ApiError("This repair receipt has already been confirmed with different details."));
        }

        return Results.Ok(new CreateRepairWithReceiptResponse(savedRepair, savedInvoice, existingReceipt, savedItems));
    }

    var vehicles = await db.Vehicles.AsNoTracking().ToListAsync();
    var vehicleValidation = WorkflowReferenceRules.ValidateVehicleLink(repair.VehicleId, vehicles);
    if (!vehicleValidation.IsValid) return Results.BadRequest(vehicleValidation);
    var repairValidation = RepairRules.Validate(repair);
    if (!repairValidation.IsValid) return Results.BadRequest(repairValidation);
    if (request.Invoice.VehicleId != repair.VehicleId) return Results.BadRequest(new ApiError("Supplier invoice and repair task must use the same vehicle."));
    var supplier = request.Invoice.SupplierId.HasValue ? await db.Suppliers.AsNoTracking().FirstOrDefaultAsync(item => item.Id == request.Invoice.SupplierId && item.Status == SupplierStatus.Active) : null;
    if (supplier is null) return Results.BadRequest(new ApiError("Select an active supplier master record."));
    request = request with { Invoice = request.Invoice with { SupplierName = supplier.CompanyName, SourceRepairReceiptId = null, OriginalInvoiceNumber = null } };
    // A receipt plate mismatch is surfaced as an OCR review warning; it must not
    // block creating the repair after the operator explicitly confirms it.
    var invoiceValidation = SupplierInvoiceRules.Validate(request.Invoice with { PlateNumberOnInvoice = null }, await db.SupplierInvoices.AsNoTracking().ToListAsync(), vehicles);
    if (!invoiceValidation.IsValid) return Results.BadRequest(invoiceValidation);
    if ((await RepairReceiptBatch.ReferencesAsync(db, supplier)).Contains(RepairReceiptBatch.NormalizeReference(request.Invoice.InvoiceNumber)))
        return Results.Conflict(new ApiError("Supplier invoice number already exists for this supplier."));
    var receiptValidation = RepairReceiptRules.Validate(request.Receipt);
    if (!receiptValidation.IsValid) return Results.BadRequest(receiptValidation);

    var document = await db.DocumentBlobs.FirstOrDefaultAsync(item => item.Id == request.Receipt.DocumentId && item.VehicleId == repair.VehicleId && item.Category == FileCategory.RepairInvoice);
    if (document is null || document.RepairJobId.HasValue) return Results.BadRequest(new ApiError("Upload an unlinked repair receipt for this vehicle before creating the repair task."));
    if (await db.RepairReceipts.AnyAsync(item => item.DocumentId == document.Id)) return Results.Conflict(new ApiError("This repair receipt has already been confirmed."));

    var receipt = new RepairReceipt { RepairJobId = repair.Id, DocumentId = document.Id, SupplierName = request.Receipt.SupplierName?.Trim(), InvoiceNumber = request.Receipt.InvoiceNumber?.Trim(), TotalAmount = request.Receipt.TotalAmount };
    var items = request.Receipt.Items.Select(item => new RepairReceiptItem { RepairReceiptId = receipt.Id, Description = item.Description.Trim(), RepairPart = item.RepairPart?.Trim(), Quantity = item.Quantity?.Trim(), Unit = item.Unit?.Trim(), UnitPrice = item.UnitPrice, Amount = item.Amount, SortOrder = item.SortOrder }).ToList();
    db.RepairJobs.Add(repair);
    db.SupplierInvoices.Add(request.Invoice);
    db.Entry(document).CurrentValues.SetValues(document with { RepairJobId = repair.Id });
    db.RepairReceipts.Add(receipt);
    db.RepairReceiptItems.AddRange(items);
    ApiAudit.Add(db, context.User, "repair.created", nameof(RepairJob), repair.Id);
    ApiAudit.Add(db, context.User, "supplierInvoice.created", nameof(SupplierInvoice), request.Invoice.Id);
    ApiAudit.Add(db, context.User, "repairReceipt.confirmed", nameof(RepairReceipt), receipt.Id);
    await db.SaveChangesAsync();
    await transaction.CommitAsync();
    return Results.Created($"/api/repairs/{repair.Id}", new CreateRepairWithReceiptResponse(repair, request.Invoice, receipt, items));
}).RequireAuthorization("Repairs");
backOffice.MapGet("/repair-review", async (AppDbContext db) => RepairReviewRules.Build(
    await db.RepairJobs.AsNoTracking().ToListAsync(), await db.SupplierInvoices.AsNoTracking().ToListAsync(),
    await db.RepairReceipts.AsNoTracking().ToListAsync(), await db.Vehicles.AsNoTracking().ToListAsync())).RequireAuthorization("Repairs");

backOffice.MapPost("/repair-review/{id:guid}/paid", async (Guid id, RepairPaymentRequest request, AppDbContext db, HttpContext context) =>
{
    var vehicleId = await db.SupplierInvoices.Where(invoice => invoice.Id == id).Select(invoice => (Guid?)invoice.VehicleId).FirstOrDefaultAsync();
    if (!vehicleId.HasValue) return Results.NotFound();
    await using var transaction = await DeliveryConcurrencyLock.BeginVehiclesAsync(db, [vehicleId.Value]);
    var invoice = await db.SupplierInvoices.FirstAsync(invoice => invoice.Id == id);
    if (invoice.VehicleId != vehicleId.Value) return Results.Conflict(new ApiError("The linked vehicle changed. Reload before confirming payment."));
    if (invoice.PaidAt.HasValue) return Results.Conflict(new ApiError("This receipt is already paid. Reload the list."));
    if (invoice.Amount != request.ExpectedAmount) return Results.Conflict(new ApiError("The amount changed. Reload and check it before confirming payment."));
    var repairs = await db.RepairJobs.Where(repair => repair.VehicleId == vehicleId).ToListAsync();
    var repairIds = repairs.Select(repair => repair.Id).ToList();
    var receipts = await db.RepairReceipts.Where(receipt => repairIds.Contains(receipt.RepairJobId)).ToListAsync();
    var invoices = await db.SupplierInvoices.Where(item => item.VehicleId == vehicleId).ToListAsync();
    var row = RepairReviewRules.Build(repairs, invoices, receipts, []).First(row => row.SupplierInvoiceId == id);
    if (row.Status != "Approved" || row.RepairId is null || row.NeedsReview) return Results.Conflict(new ApiError("A uniquely linked, approved repair is required before payment."));
    if (request.PaidAt == default || (invoice.InvoiceDate.HasValue && request.PaidAt < invoice.InvoiceDate.Value)) return Results.BadRequest(new ApiError("Enter a payment date on or after the receipt date."));
    db.Entry(invoice).CurrentValues.SetValues(invoice with { PaidAt = request.PaidAt });
    ApiAudit.Add(db, context.User, "repair.paymentRecorded", nameof(SupplierInvoice), id);
    await db.SaveChangesAsync();
    await transaction.CommitAsync();
    return Results.Ok();
}).RequireAuthorization("BossAdmin");

backOffice.MapPost("/repairs/{id:guid}/reject", async (Guid id, RepairApprovalRequest request, AppDbContext db, HttpContext context) =>
{
    var vehicleId = await db.RepairJobs.Where(repair => repair.Id == id).Select(repair => (Guid?)repair.VehicleId).FirstOrDefaultAsync();
    if (!vehicleId.HasValue) return Results.NotFound();
    await using var transaction = await DeliveryConcurrencyLock.BeginVehiclesAsync(db, [vehicleId.Value]);
    var repair = await db.RepairJobs.FirstAsync(repair => repair.Id == id);
    if (repair.VehicleId != vehicleId.Value) return Results.Conflict(new ApiError("The linked vehicle changed. Reload before reviewing this repair."));
    if (RepairReviewRules.HasPaidReceipt(repair, await db.SupplierInvoices.Where(invoice => invoice.VehicleId == vehicleId).ToListAsync(), await db.RepairReceipts.Where(receipt => receipt.RepairJobId == id).ToListAsync())) return Results.Conflict(new ApiError("A paid repair cannot be rejected."));
    if (repair.ApprovalStatus == RepairApprovalStatus.Rejected) return Results.Ok(repair);
    if (repair.ApprovalStatus != RepairApprovalStatus.Pending) return Results.Conflict(new ApiError("Only submitted repairs can be rejected."));
    var updated = repair with { ApprovalStatus = RepairApprovalStatus.Rejected, ApprovalNotes = request.Notes?.Trim(), ApprovedBy = StaffIdentity.CurrentUserId(context), ApprovedAt = DateTime.UtcNow };
    db.Entry(repair).CurrentValues.SetValues(updated);
    ApiAudit.Add(db, context.User, "repair.rejected", nameof(RepairJob), id);
    await db.SaveChangesAsync();
    await transaction.CommitAsync();
    return Results.Ok(updated);
}).RequireAuthorization("BossAdmin");

backOffice.MapPut("/repairs/{id:guid}", async (Guid id, RepairJob repair, AppDbContext db, HttpContext context) =>
{
    if (id != repair.Id) return Results.BadRequest(ApiErrors.RouteIdMismatch("repair"));
    var vehicleId = await db.RepairJobs.Where(item => item.Id == id).Select(item => (Guid?)item.VehicleId).FirstOrDefaultAsync();
    if (!vehicleId.HasValue) return Results.NotFound();
    await using var transaction = await DeliveryConcurrencyLock.BeginVehiclesAsync(db, [vehicleId.Value, repair.VehicleId]);
    var existingRepair = await db.RepairJobs.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id);
    if (existingRepair is null) return Results.NotFound();
    if (existingRepair.VehicleId != vehicleId.Value) return Results.Conflict(new ApiError("The linked vehicle changed. Reload before editing this repair."));
    if (existingRepair.ApprovalStatus == RepairApprovalStatus.Rejected) return Results.Conflict(new ApiError("Rejected repairs are retained for reference and cannot be changed."));
    if (RepairReviewRules.HasPaidReceipt(existingRepair, await db.SupplierInvoices.Where(item => item.VehicleId == existingRepair.VehicleId).ToListAsync(), await db.RepairReceipts.Where(item => item.RepairJobId == id).ToListAsync())) return Results.Conflict(new ApiError("Paid repairs cannot be edited."));
    if ((repair.VehicleId != existingRepair.VehicleId || repair.Cost != existingRepair.Cost) &&
        await db.RepairReceipts.AnyAsync(item => item.RepairJobId == id && item.SourceRepairReceiptId != null))
        return Results.Conflict(new ApiError("The linked vehicle and cost must match the saved receipt allocation."));
    repair = RepairApprovalRules.PrepareForUpdate(existingRepair, repair);
    var validation = WorkflowReferenceRules.ValidateVehicleLink(repair.VehicleId, await db.Vehicles.AsNoTracking().ToListAsync());
    if (!validation.IsValid) return Results.BadRequest(validation);
    var repairValidation = RepairRules.Validate(repair);
    if (!repairValidation.IsValid) return Results.BadRequest(repairValidation);
    db.RepairJobs.Update(repair);
    ApiAudit.Add(db, context.User, "repair.updated", nameof(RepairJob), repair.Id);
    await db.SaveChangesAsync();
    await transaction.CommitAsync();
    return Results.Ok(repair);
}).RequireAuthorization("Repairs");
backOffice.MapPost("/repairs/{id:guid}/approval", async (Guid id, RepairApprovalRequest request, AppDbContext db, HttpContext context) =>
{
    var vehicleId = await db.RepairJobs.Where(item => item.Id == id).Select(item => (Guid?)item.VehicleId).FirstOrDefaultAsync();
    if (!vehicleId.HasValue) return Results.NotFound();
    await using var transaction = await DeliveryConcurrencyLock.BeginVehiclesAsync(db, [vehicleId.Value]);
    var repair = await db.RepairJobs.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id);
    if (repair is null) return Results.NotFound();

    if (repair.ApprovalStatus == RepairApprovalStatus.Rejected) return Results.Conflict(new ApiError("Rejected repairs cannot be approved."));
    if (repair.VehicleId != vehicleId.Value) return Results.Conflict(new ApiError("The linked vehicle changed. Reload before approving this repair."));
    if (request.ExpectedCost.HasValue && request.ExpectedCost.Value != repair.Cost) return Results.Conflict(new ApiError("Repair cost changed. Reload and review it before approving."));
    var relatedRepairs = await db.RepairJobs.AsNoTracking().Where(item => item.VehicleId == repair.VehicleId).ToListAsync();
    var relatedIds = relatedRepairs.Select(item => item.Id).ToList();
    var reviewRows = RepairReviewRules.Build(relatedRepairs,
        await db.SupplierInvoices.AsNoTracking().Where(item => item.VehicleId == repair.VehicleId).ToListAsync(),
        await db.RepairReceipts.AsNoTracking().Where(item => relatedIds.Contains(item.RepairJobId)).ToListAsync(), []);
    if (reviewRows.Any(row => row.RepairId == id && row.NeedsReview)) return Results.Conflict(new ApiError("Check receipt links and amounts before approving this repair."));
    repair = RepairApprovalRules.Approve(repair, request, context.User);
    db.RepairJobs.Update(repair);
    ApiAudit.Add(db, context.User, "repair.approved", nameof(RepairJob), repair.Id);
    await db.SaveChangesAsync();
    await transaction.CommitAsync();
    return Results.Ok(repair);
}).RequireAuthorization("BossAdmin");

backOffice.MapGet("/repairs/{id:guid}/receipts", async (Guid id, AppDbContext db) =>
{
    if (!await db.RepairJobs.AnyAsync(item => item.Id == id)) return Results.NotFound();
    var receipts = await db.RepairReceipts.AsNoTracking().Where(item => item.RepairJobId == id).OrderByDescending(item => item.CreatedAt).ToListAsync();
    var receiptIds = receipts.Select(item => item.Id).ToList();
    var items = await db.RepairReceiptItems.AsNoTracking().Where(item => receiptIds.Contains(item.RepairReceiptId)).OrderBy(item => item.SortOrder).ToListAsync();
    return Results.Ok(receipts.Select(receipt => new { Receipt = receipt, Items = items.Where(item => item.RepairReceiptId == receipt.Id).ToList() }));
}).RequireAuthorization("Repairs");

backOffice.MapGet("/repairs/{id:guid}/receipt-list", RepairReceiptList.ReadAsync).RequireAuthorization("Repairs");

backOffice.MapPost("/repairs/{id:guid}/receipts/confirm", async (Guid id, ConfirmRepairReceiptRequest request, AppDbContext db, HttpContext context) =>
{
    var initialRepair = await db.RepairJobs.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id);
    if (initialRepair is null) return Results.NotFound();
    var receiptValidation = RepairReceiptRules.Validate(request);
    if (!receiptValidation.IsValid) return Results.BadRequest(receiptValidation);

    await using var transaction = await DeliveryConcurrencyLock.BeginVehiclesAsync(db, [initialRepair.VehicleId]);
    var repair = await db.RepairJobs.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id);
    if (repair is null) return Results.NotFound();
    if (repair.ApprovalStatus == RepairApprovalStatus.Rejected) return Results.Conflict(new ApiError("Rejected repairs cannot accept new receipt confirmations."));
    if (repair.VehicleId != initialRepair.VehicleId) return Results.Conflict(new ApiError("The linked vehicle changed. Reload before confirming this receipt."));
    if (RepairReviewRules.HasPaidReceipt(repair, await db.SupplierInvoices.Where(item => item.VehicleId == repair.VehicleId).ToListAsync(), await db.RepairReceipts.Where(item => item.RepairJobId == id).ToListAsync())) return Results.Conflict(new ApiError("Paid repairs cannot accept new receipt confirmations."));
    var document = await db.DocumentBlobs.AsNoTracking().FirstOrDefaultAsync(item => item.Id == request.DocumentId && item.RepairJobId == id && item.Category == FileCategory.RepairInvoice);
    if (document is null) return Results.BadRequest(new ApiError("Upload the repair receipt for this repair job before confirming its items."));
    var existingReceipt = await db.RepairReceipts.AsNoTracking().FirstOrDefaultAsync(item => item.DocumentId == request.DocumentId);
    if (existingReceipt is not null)
    {
        var existingItems = await db.RepairReceiptItems.AsNoTracking()
            .Where(item => item.RepairReceiptId == existingReceipt.Id)
            .OrderBy(item => item.SortOrder)
            .ToListAsync();
        if (existingReceipt.RepairJobId != id || !RepairReceiptRules.MatchesSavedReceipt(existingReceipt, existingItems, request))
        {
            return Results.Conflict(new ApiError("This repair receipt is already confirmed with different details."));
        }

        return Results.Ok(new { Receipt = existingReceipt, Items = existingItems });
    }

    if (repair.ApprovalStatus != RepairApprovalStatus.Pending) return Results.Conflict(new ApiError("Approved repairs cannot accept additional receipts. Correct the repair and submit it for review first."));
    if (await db.RepairReceipts.AnyAsync(item => item.RepairJobId == id && item.SourceRepairReceiptId != null))
        return Results.Conflict(new ApiError("This repair uses a receipt allocation. Create a separate repair for another receipt."));
    var receipt = new RepairReceipt { RepairJobId = id, DocumentId = request.DocumentId, SupplierName = request.SupplierName?.Trim(), InvoiceNumber = request.InvoiceNumber?.Trim(), TotalAmount = request.TotalAmount };
    var items = request.Items.Select(item => new RepairReceiptItem { RepairReceiptId = receipt.Id, Description = item.Description.Trim(), RepairPart = item.RepairPart?.Trim(), Quantity = item.Quantity?.Trim(), Unit = item.Unit?.Trim(), UnitPrice = item.UnitPrice, Amount = item.Amount, SortOrder = item.SortOrder }).ToList();
    db.RepairReceipts.Add(receipt);
    db.RepairReceiptItems.AddRange(items);
    ApiAudit.Add(db, context.User, "repairReceipt.confirmed", nameof(RepairReceipt), receipt.Id);
    await db.SaveChangesAsync();
    await transaction.CommitAsync();
    return Results.Created($"/api/repairs/{id}/receipts/{receipt.Id}", new { Receipt = receipt, Items = items });
}).RequireAuthorization("Repairs");

backOffice.MapGet("/suppliers", async (AppDbContext db) =>
    SupplierInvoiceRules.CreateSupplierSummaries(await db.SupplierInvoices.AsNoTracking().ToListAsync())).RequireAuthorization("Repairs");

backOffice.MapGet("/supplier-master", async (AppDbContext db) =>
    await db.Suppliers.AsNoTracking().OrderBy(supplier => supplier.CompanyName).ToListAsync()).RequireAuthorization("SupplierRead");
backOffice.MapPost("/supplier-master", async (Supplier supplier, AppDbContext db, HttpContext context) =>
{
    supplier = supplier with
    {
        Status = SupplierStatus.Active,
        CreatedBy = StaffIdentity.CurrentUserId(context),
        CreatedAt = DateTime.UtcNow,
        ApprovedBy = null,
        ApprovedAt = null
    };
    var validation = SupplierRules.Validate(supplier, await db.Suppliers.AsNoTracking().ToListAsync());
    if (!validation.IsValid) return Results.BadRequest(validation);
    db.Suppliers.Add(supplier);
    ApiAudit.Add(db, context.User, "supplier.created", nameof(Supplier), supplier.Id);
    await db.SaveChangesAsync();
    return Results.Created($"/api/supplier-master/{supplier.Id}", supplier);
}).RequireAuthorization("Repairs");
backOffice.MapPut("/supplier-master/{id:guid}", async (Guid id, Supplier supplier, AppDbContext db, HttpContext context) =>
{
    if (id != supplier.Id) return Results.BadRequest(ApiErrors.RouteIdMismatch("supplier"));
    var existing = await db.Suppliers.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id);
    if (existing is null) return Results.NotFound();
    supplier = supplier with
    {
        CreatedBy = existing.CreatedBy,
        CreatedAt = existing.CreatedAt,
        ApprovedBy = existing.ApprovedBy,
        ApprovedAt = existing.ApprovedAt
    };
    var validation = SupplierRules.Validate(supplier, await db.Suppliers.AsNoTracking().ToListAsync());
    if (!validation.IsValid) return Results.BadRequest(validation);
    db.Suppliers.Update(supplier);
    ApiAudit.Add(db, context.User, existing.Status == supplier.Status ? "supplier.updated" : supplier.Status == SupplierStatus.Active ? "supplier.activated" : "supplier.deactivated", nameof(Supplier), id);
    await db.SaveChangesAsync();
    return Results.Ok(supplier);
}).RequireAuthorization("Repairs");
backOffice.MapGet("/supplier-invoices", async (AppDbContext db) => await db.SupplierInvoices.AsNoTracking().ToListAsync()).RequireAuthorization("Repairs");
backOffice.MapGet("/supplier-invoices/aging", async (AppDbContext db) =>
{
    var today = DateOnly.FromDateTime(DateTime.UtcNow);
    return (await db.SupplierInvoices.AsNoTracking().ToListAsync())
        .Select(invoice => SupplierInvoiceRules.CreateAgingView(invoice, today))
        .OrderBy(view => view.Status)
        .ThenBy(view => view.DueDate)
        .ToList();
}).RequireAuthorization("Repairs");
backOffice.MapPost("/supplier-invoices", async (SupplierInvoice invoice, AppDbContext db, HttpContext context) =>
{
    if (invoice.PaidAt.HasValue) return Results.BadRequest(new ApiError("Record payment only after repair approval."));
    await using var transaction = await DeliveryConcurrencyLock.BeginVehiclesAsync(db, [invoice.VehicleId]);
    await DeliveryConcurrencyLock.AcquireSupplierInvoiceReferencesAsync(db);
    var supplier = invoice.SupplierId.HasValue ? await db.Suppliers.AsNoTracking().FirstOrDefaultAsync(item => item.Id == invoice.SupplierId && item.Status == SupplierStatus.Active) : null;
    if (supplier is null) return Results.BadRequest(new ApiError("Select an active supplier master record."));
    invoice = invoice with { SupplierName = supplier.CompanyName, SourceRepairReceiptId = null, OriginalInvoiceNumber = null };
    var result = SupplierInvoiceRules.Validate(
        invoice,
        await db.SupplierInvoices.AsNoTracking().ToListAsync(),
        await db.Vehicles.AsNoTracking().ToListAsync());
    if (!result.IsValid) return Results.BadRequest(result);
    if ((await RepairReceiptBatch.ReferencesAsync(db, supplier)).Contains(RepairReceiptBatch.NormalizeReference(invoice.InvoiceNumber)))
        return Results.Conflict(new ApiError("Supplier invoice number already exists for this supplier."));
    db.SupplierInvoices.Add(invoice);
    ApiAudit.Add(db, context.User, "supplierInvoice.created", nameof(SupplierInvoice), invoice.Id);
    await db.SaveChangesAsync();
    await transaction.CommitAsync();
    return Results.Created($"/api/supplier-invoices/{invoice.Id}", invoice);
}).RequireAuthorization("Repairs");
backOffice.MapPut("/supplier-invoices/{id:guid}", async (Guid id, SupplierInvoice invoice, AppDbContext db, HttpContext context) =>
{
    if (id != invoice.Id) return Results.BadRequest(ApiErrors.RouteIdMismatch("supplier invoice"));
    var vehicleId = await db.SupplierInvoices.Where(item => item.Id == id).Select(item => (Guid?)item.VehicleId).FirstOrDefaultAsync();
    if (!vehicleId.HasValue) return Results.NotFound();
    await using var transaction = await DeliveryConcurrencyLock.BeginVehiclesAsync(db, [vehicleId.Value, invoice.VehicleId]);
    await DeliveryConcurrencyLock.AcquireSupplierInvoiceReferencesAsync(db);
    var existing = await db.SupplierInvoices.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id);
    if (existing is null) return Results.NotFound();
    if (invoice.PaidAt != existing.PaidAt) return Results.Conflict(new ApiError("Use the repair review payment action to record payment."));
    if (existing.PaidAt.HasValue) return Results.Conflict(new ApiError("Paid receipts cannot be edited."));
    if (invoice.VehicleId != existing.VehicleId) return Results.Conflict(new ApiError("The linked vehicle cannot be changed during a correction."));
    var repairs = await db.RepairJobs.Where(item => item.VehicleId == existing.VehicleId).ToListAsync();
    var repairIds = repairs.Select(item => item.Id).ToList();
    var receipts = await db.RepairReceipts.Where(item => repairIds.Contains(item.RepairJobId)).ToListAsync();
    var vehicleInvoices = await db.SupplierInvoices.AsNoTracking().Where(item => item.VehicleId == existing.VehicleId).ToListAsync();
    var review = RepairReviewRules.Build(repairs, vehicleInvoices, receipts, []).First(item => item.SupplierInvoiceId == id);
    if (review.Status == "Rejected") return Results.Conflict(new ApiError("Rejected receipts cannot be changed."));
    if (existing.SourceRepairReceiptId.HasValue)
    {
        if (invoice.SupplierId != existing.SupplierId || invoice.InvoiceNumber != existing.InvoiceNumber ||
            invoice.InvoiceDate != existing.InvoiceDate || invoice.Amount != existing.Amount || invoice.PlateNumberOnInvoice != existing.PlateNumberOnInvoice)
            return Results.Conflict(new ApiError("The supplier, invoice reference, date, plate and amount must match the saved receipt allocation."));
        if (review.Status != "Submitted")
            return Results.Conflict(new ApiError("Only pending supplier invoices can be corrected."));
        if (invoice.DueDate < existing.InvoiceDate)
            return Results.BadRequest(new ApiError("Payment due date cannot be before the invoice date."));
        invoice = existing with { DueDate = invoice.DueDate };
        db.SupplierInvoices.Update(invoice);
        ApiAudit.Add(db, context.User, "supplierInvoice.corrected", nameof(SupplierInvoice), invoice.Id);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return Results.Ok(invoice);
    }
    var possibleReceiptLinks = receipts.Where(receipt =>
        RepairReviewRules.MatchesInvoice(receipt, existing) &&
        repairs.Any(repair => repair.Id == receipt.RepairJobId && repair.VehicleId == existing.VehicleId)).ToList();
    if (review.RepairId is null && possibleReceiptLinks.Count > 0)
        return Results.Conflict(new ApiError("This receipt link is ambiguous. Correct it from receipt review before editing the invoice."));

    var supplier = invoice.SupplierId.HasValue ? await db.Suppliers.AsNoTracking().FirstOrDefaultAsync(item => item.Id == invoice.SupplierId) : null;
    if (!SupplierRules.IsAllowedForOperationalWrite(supplier, invoice.SupplierId, existing.SupplierId)) return Results.BadRequest(new ApiError("Select an active supplier master record."));
    invoice = invoice with { VehicleId = existing.VehicleId, SupplierName = supplier!.CompanyName, PaidAt = existing.PaidAt, CreatedAt = existing.CreatedAt, SourceRepairReceiptId = null, OriginalInvoiceNumber = null };
    RepairJob? linkedRepair = null;
    RepairReceipt? linkedReceipt = null;
    IReadOnlyList<RepairReceiptItem> linkedReceiptItems = [];
    IReadOnlyList<SupplierInvoice> linkedInvoices = [];
    if (review.RepairId is { } repairId)
    {
        linkedRepair = repairs.FirstOrDefault(repair => repair.Id == repairId);
        var linkedReceipts = possibleReceiptLinks.Where(receipt => receipt.RepairJobId == repairId).ToList();
        if (linkedRepair is null || linkedReceipts.Count != 1)
            return Results.Conflict(new ApiError("This receipt link is ambiguous. Correct it from receipt review before editing the invoice."));
        linkedReceipt = linkedReceipts[0];
        linkedReceiptItems = await db.RepairReceiptItems.AsNoTracking().Where(item => item.RepairReceiptId == linkedReceipt.Id).ToListAsync();
        linkedInvoices = vehicleInvoices.Where(item => receipts.Any(receipt => receipt.RepairJobId == repairId &&
            RepairReviewRules.MatchesInvoice(receipt, item))).ToList();
        if (linkedInvoices.Count == 0 || linkedInvoices.All(item => item.Id != id))
            return Results.Conflict(new ApiError("This receipt link is ambiguous. Correct it from receipt review before editing the invoice."));

        var expectedHeader = context.Request.Headers["X-Expected-Supplier-Invoice"].FirstOrDefault();
        SupplierInvoice? expected = null;
        try
        {
            if (!string.IsNullOrWhiteSpace(expectedHeader))
            {
                var decodedHeader = Uri.UnescapeDataString(expectedHeader);
                expected = JsonSerializer.Deserialize<SupplierInvoice>(decodedHeader, new JsonSerializerOptions(JsonSerializerDefaults.Web));
            }
        }
        catch (Exception exception) when (exception is JsonException or UriFormatException)
        {
            return Results.BadRequest(new ApiError("The correction snapshot is invalid. Reload the receipt and try again."));
        }
        if (expected is null || expected.Id != existing.Id || expected.VehicleId != existing.VehicleId ||
            expected.SupplierId != existing.SupplierId || !RepairCorrectionText.Same(expected.SupplierName, existing.SupplierName) ||
            !RepairCorrectionText.Same(expected.InvoiceNumber, existing.InvoiceNumber) || expected.InvoiceDate != existing.InvoiceDate ||
            expected.Amount != existing.Amount || expected.DueDate != existing.DueDate || expected.PaidAt != existing.PaidAt)
            return Results.Conflict(new ApiError("This receipt changed while you were editing it. Reload before correcting it."));

        var correction = RepairReviewRules.ValidatePendingInvoiceCorrection(linkedRepair, existing, invoice, linkedReceipt, linkedReceiptItems, linkedInvoices);
        if (!correction.IsValid)
            return Results.Conflict(new ApiError(correction.ErrorMessage ?? "This receipt correction is not allowed."));
    }
    var result = SupplierInvoiceRules.Validate(
        invoice,
        vehicleInvoices,
        await db.Vehicles.AsNoTracking().ToListAsync());
    if (!result.IsValid) return Results.BadRequest(result);
    if ((await RepairReceiptBatch.ReferencesAsync(db, supplier, id)).Contains(RepairReceiptBatch.NormalizeReference(invoice.InvoiceNumber)))
        return Results.Conflict(new ApiError("Supplier invoice number already exists for this supplier."));
    if (linkedRepair is not null && linkedReceipt is not null)
    {
        var updatedReceipt = linkedReceipt with
        {
            SupplierName = invoice.SupplierName,
            InvoiceNumber = invoice.InvoiceNumber,
            TotalAmount = invoice.Amount != existing.Amount ? invoice.Amount : linkedReceipt.TotalAmount
        };
        db.Entry(linkedReceipt).CurrentValues.SetValues(updatedReceipt);
        if (invoice.Amount != existing.Amount)
        {
            var updatedRepair = linkedRepair with { Cost = linkedInvoices.Sum(item => item.Id == id ? invoice.Amount : item.Amount) };
            db.Entry(linkedRepair).CurrentValues.SetValues(updatedRepair);
        }
        ApiAudit.Add(db, context.User, "repairReceipt.corrected", nameof(RepairReceipt), linkedReceipt.Id);
    }
    db.SupplierInvoices.Update(invoice);
    ApiAudit.Add(db, context.User, linkedRepair is null ? "supplierInvoice.updated" : "supplierInvoice.corrected", nameof(SupplierInvoice), invoice.Id);
    await db.SaveChangesAsync();
    await transaction.CommitAsync();
    return Results.Ok(invoice);
}).RequireAuthorization("Repairs");

backOffice.MapGet("/payments/export", async (AppDbContext db, HttpContext context) =>
{
    if (!context.User.IsInRole("BossAdmin") && !context.User.IsInRole("Finance"))
    {
        return Results.Json(new ApiError("Finance export requires Finance or Admin access."), statusCode: StatusCodes.Status403Forbidden);
    }

    var payments = await db.PaymentRecords.AsNoTracking().ToListAsync();
    var vehicles = await db.Vehicles.AsNoTracking().ToListAsync();
    var csv = FinanceCsv.ExportPayments(payments, vehicles);
    ApiAudit.Add(db, context.User, "finance.paymentsExported", nameof(PaymentRecord), Guid.Empty);
    await db.SaveChangesAsync();
    return Results.Text(csv, "text/csv");
}).RequireAuthorization("BackOffice");

backOffice.MapGet("/payments/export-autocount", async (DateOnly? from, DateOnly? to, AppDbContext db, HttpContext context) =>
{
    if (!context.User.IsInRole("BossAdmin") && !context.User.IsInRole("Finance"))
    {
        return Results.Json(new ApiError("AutoCount export requires Finance or Admin access."), statusCode: StatusCodes.Status403Forbidden);
    }

    if (!AutoCountDateRules.IsValidPeriod(from, to))
    {
        return Results.BadRequest(new ApiError("AutoCount export period start must be on or before the end date."));
    }

    var generatedAtUtc = DateTime.UtcNow;
    var purchaseInvoices = await db.PurchaseInvoices.AsNoTracking().ToListAsync();
    purchaseInvoices = (await OwnerPurchaseInvoiceReader.HydrateAsync(db, purchaseInvoices)).ToList();
    var financeInvoices = await FinanceInvoiceLender.ReadForExportAsync(db, from, to);
    var workbook = AutoCountExcel.Export(new AutoCountExportInput(
        await db.Vehicles.AsNoTracking().ToListAsync(),
        await db.Customers.AsNoTracking().ToListAsync(),
        purchaseInvoices,
        await db.SupplierInvoices.AsNoTracking().ToListAsync(),
        await db.PaymentRecords.AsNoTracking().ToListAsync(),
        await db.RepairJobs.AsNoTracking().ToListAsync(),
        await db.DailySpends.AsNoTracking().ToListAsync(),
        await db.BrokerCommissions.AsNoTracking().ToListAsync(),
        await DebtRecoveryReminderQuery.LoadCasesAsync(db, context.RequestAborted),
        await db.PaymentVouchers.AsNoTracking().ToListAsync(),
        await db.SettlementReminders.AsNoTracking().ToListAsync(),
        from,
        to,
        generatedAtUtc,
        financeInvoices,
        await db.CollectionTransactions.AsNoTracking().Include(item => item.TradeInAllocation).ToListAsync(),
        await db.Suppliers.AsNoTracking().ToListAsync(),
        await db.DeliveryAccountingCharges.AsNoTracking().ToListAsync(),
        await db.Owners.AsNoTracking().ToListAsync(),
        await db.RepairReceipts.AsNoTracking().ToListAsync(),
        await db.RepairReceiptItems.AsNoTracking().ToListAsync()));

    var periodLabel = AutoCountDateRules.PeriodLabel(from, to);
    ApiAudit.Add(db, context.User, "finance.autoCountExported", $"AutoCountExport[{periodLabel}]", Guid.Empty);
    await db.SaveChangesAsync();
    return Results.File(workbook, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"autocount-v2-{periodLabel}.xlsx");
}).RequireAuthorization("BackOffice");

backOffice.MapGet("/payments", async (AppDbContext db) =>
{
    var payments = await db.PaymentRecords.AsNoTracking().OrderByDescending(item => item.CreatedAt).ToListAsync();
    var paymentIds = payments.Select(item => item.Id).ToList();
    var invoices = await db.FinanceInvoices.AsNoTracking().Where(item => paymentIds.Contains(item.PaymentRecordId)).ToListAsync();
    var collections = await db.CollectionTransactions.AsNoTracking().Include(item => item.TradeInAllocation)
        .Where(item => paymentIds.Contains(item.PaymentRecordId)).ToListAsync();
    var invoiceByPayment = invoices.ToDictionary(item => item.PaymentRecordId);
    var collectionsByPayment = collections.GroupBy(item => item.PaymentRecordId).ToDictionary(group => group.Key, group => (IReadOnlyList<CollectionTransaction>)group.OrderByDescending(item => item.CreatedAt).ToList());
    var reservedByVehicle = await FinanceApi.ReservedDepositsByVehicleAsync(db);
    return Results.Ok(payments.Select(payment => FinanceApi.ToResponse(
        payment,
        invoiceByPayment.GetValueOrDefault(payment.Id),
        collectionsByPayment.GetValueOrDefault(payment.Id) ?? [], reservedByVehicle.GetValueOrDefault(payment.VehicleId))).ToList());
}).RequireAuthorization("Finance");
backOffice.MapPost("/payments", async (PaymentRecord payment, AppDbContext db, HttpContext context) =>
{
    payment = PaymentManagementReviewRules.PrepareForCreate(payment) with
    {
        CustomerId = null,
        SaleKind = null,
        CalculatedNettPrice = 0,
        NettPriceVariance = 0,
        NettPriceOverrideReason = null,
        NettPriceOverrideRequestedBy = null,
        NettPriceOverrideRequestedAt = null,
        NettPriceOverrideApprovedBy = null,
        NettPriceOverrideApprovedAt = null,
        FormulaVersion = "legacy",
        FinanceWorkflowVersion = 1
    };
    await using var paymentTransaction = await DeliveryConcurrencyLock.BeginVehiclesAsync(db, [payment.VehicleId]);
    if (await BookingDeposits.HasActiveAsync(db, payment.VehicleId))
        return Results.Conflict(new ApiError("Complete a Finance V2 sale to apply the existing booking deposit."));
    var deliveries = await db.DeliverySchedules.AsNoTracking().ToListAsync();
    payment = payment with { OutstationDeliveryDate = DeliveryMutationRules.AuthoritativeOutstationDate(payment.VehicleId, deliveries) };
    var vehicles = await db.Vehicles.AsNoTracking().ToListAsync();
    var validation = WorkflowReferenceRules.ValidateVehicleLink(payment.VehicleId, vehicles);
    if (!validation.IsValid) return Results.BadRequest(validation);
    if (payment.Status == PaymentStatus.Reconciled)
    {
        var buyerValidation = WorkflowReferenceRules.ValidateCanonicalBuyer(
            payment.VehicleId,
            vehicles,
            await db.Customers.AsNoTracking().ToListAsync(),
            "Payment reconciliation");
        if (!buyerValidation.IsValid) return Results.BadRequest(buyerValidation);
    }

    var existingPayments = await db.PaymentRecords.AsNoTracking().ToListAsync();
    var receivableValidation = FinanceV2Rules.ValidateReceivableCreate(payment.VehicleId, existingPayments);
    if (!receivableValidation.IsValid) return Results.Conflict(receivableValidation);
    var vehicle = await FinanceApi.LockVehicleAsync(db, payment.VehicleId);
    if (vehicle is null) return Results.BadRequest(new ApiError("Select an existing car plate."));
    var legacyPriceValidation = FinanceRules.ValidateLegacyReceivableCreate(payment, vehicle);
    if (!legacyPriceValidation.IsValid) return Results.BadRequest(legacyPriceValidation);
    payment = FinanceRules.ApplyLegacyCanonicalSalesPrice(payment, vehicle);
    var financeValidation = FinanceRules.ValidatePayment(payment, existingPayments);
    if (!financeValidation.IsValid) return Results.BadRequest(financeValidation);
    var loans = await db.LoanApplications.AsNoTracking().ToListAsync();
    db.Entry(vehicle).CurrentValues.SetValues(WorkflowStatusRules.ApplyWorkflowStatus(vehicle, loans, existingPayments.Append(payment), deliveries));
    db.PaymentRecords.Add(payment);
    ApiAudit.Add(db, context.User, "payment.created", nameof(PaymentRecord), payment.Id);
    if (!string.IsNullOrWhiteSpace(payment.ReceiptNumber))
        await WhatsAppWorkflowEvents.StageAsync(db, WhatsAppWorkflowEvents.ReceiptSaved, payment.Id, 1, vehicle,
            AuditTrail.ActorFrom(context.User), DateTimeOffset.UtcNow.ToUnixTimeSeconds());
    await db.SaveChangesAsync();
    await paymentTransaction.CommitAsync();
    return Results.Created($"/api/payments/{payment.Id}", payment);
}).RequireAuthorization("Finance");
backOffice.MapPut("/payments/{id:guid}", async (Guid id, PaymentRecord payment, AppDbContext db, HttpContext context) =>
{
    if (id != payment.Id) return Results.BadRequest(ApiErrors.RouteIdMismatch("payment"));
    var initialPayment = await db.PaymentRecords.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id);
    if (initialPayment is null) return Results.NotFound();
    var initialIdentityValidation = PaymentManagementReviewRules.ValidateIdentity(initialPayment, payment);
    if (!initialIdentityValidation.IsValid) return Results.BadRequest(initialIdentityValidation);
    await using var paymentTransaction = await DeliveryConcurrencyLock.BeginVehiclesAsync(db, [initialPayment.VehicleId]);
    var existingPayment = await db.PaymentRecords.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id);
    if (existingPayment is null) return Results.NotFound();
    if (existingPayment.FinanceWorkflowVersion == 2)
    {
        return Results.BadRequest(new ApiError("Finance V2 sales are updated through their dedicated invoice and collection actions."));
    }
    payment = payment with { SaleKind = existingPayment.SaleKind };
    var identityValidation = PaymentManagementReviewRules.ValidateIdentity(existingPayment, payment);
    if (!identityValidation.IsValid) return Results.BadRequest(identityValidation);
    var cashHandover = await db.CashHandovers.AsNoTracking()
        .FirstOrDefaultAsync(item => item.PaymentRecordId == id && item.CollectionTransactionId == null);
    var cashPaymentLockValidation = CashCustodyRules.ValidateLegacyPaymentUpdate(existingPayment, payment, cashHandover);
    if (!cashPaymentLockValidation.IsValid) return Results.BadRequest(cashPaymentLockValidation);
    var legacyPriceValidation = FinanceRules.ValidateLegacyPricingUpdate(existingPayment, payment);
    if (!legacyPriceValidation.IsValid) return Results.BadRequest(legacyPriceValidation);
    var deliveries = await db.DeliverySchedules.AsNoTracking().ToListAsync();
    payment = payment with { OutstationDeliveryDate = DeliveryMutationRules.AuthoritativeOutstationDate(payment.VehicleId, deliveries) };
    payment = PaymentManagementReviewRules.PrepareForUpdate(existingPayment, payment);
    payment = FinanceV2Rules.PreserveServerOwnedFields(existingPayment, payment);
    var vehicles = await db.Vehicles.AsNoTracking().ToListAsync();
    var validation = WorkflowReferenceRules.ValidateVehicleLink(payment.VehicleId, vehicles);
    if (!validation.IsValid) return Results.BadRequest(validation);
    if (payment.Status == PaymentStatus.Reconciled)
    {
        var buyerValidation = WorkflowReferenceRules.ValidateCanonicalBuyer(
            payment.VehicleId,
            vehicles,
            await db.Customers.AsNoTracking().ToListAsync(),
            "Payment reconciliation");
        if (!buyerValidation.IsValid) return Results.BadRequest(buyerValidation);
    }

    var existingPayments = await db.PaymentRecords.AsNoTracking().ToListAsync();
    var receivableValidation = FinanceV2Rules.ValidateReceivableCreate(payment.VehicleId, existingPayments, id);
    if (!receivableValidation.IsValid) return Results.Conflict(receivableValidation);
    var financeValidation = FinanceRules.ValidatePayment(payment, existingPayments);
    if (!financeValidation.IsValid) return Results.BadRequest(financeValidation);
    var loans = await db.LoanApplications.AsNoTracking().ToListAsync();
    var updatedPayments = existingPayments.Where(item => item.Id != payment.Id).Append(payment).ToList();
    foreach (var vehicleId in new[] { existingPayment.VehicleId, payment.VehicleId }.Distinct())
    {
        var vehicle = await db.Vehicles.FirstAsync(item => item.Id == vehicleId);
        db.Entry(vehicle).CurrentValues.SetValues(WorkflowStatusRules.ApplyWorkflowStatus(vehicle, loans, updatedPayments, deliveries));
    }

    db.PaymentRecords.Update(payment);
    if (!string.IsNullOrWhiteSpace(payment.ReceiptNumber) &&
        !string.Equals(existingPayment.ReceiptNumber, payment.ReceiptNumber, StringComparison.Ordinal))
    {
        var receiptVehicle = await db.Vehicles.AsNoTracking().SingleAsync(item => item.Id == payment.VehicleId);
        var receiptKind = string.IsNullOrWhiteSpace(existingPayment.ReceiptNumber)
            ? WhatsAppWorkflowEvents.ReceiptSaved : WhatsAppWorkflowEvents.ReceiptUpdated;
        var receiptVersion = await WhatsAppWorkflowEvents.NextVersionAsync(db, receiptKind, payment.Id);
        await WhatsAppWorkflowEvents.StageAsync(db, receiptKind, payment.Id, receiptVersion, receiptVehicle,
            AuditTrail.ActorFrom(context.User), DateTimeOffset.UtcNow.ToUnixTimeSeconds());
    }
    if (PaymentManagementReviewRules.HasInvoiceRelatedChanges(existingPayment, payment))
    {
        await DeliveryInvoiceRequestResolution.ResolveForVehicleAsync(db, payment.VehicleId, context);
    }
    ApiAudit.Add(db, context.User, "payment.updated", nameof(PaymentRecord), payment.Id);
    await db.SaveChangesAsync();
    await paymentTransaction.CommitAsync();
    return Results.Ok(payment);
}).RequireAuthorization("Finance");
backOffice.MapPost("/payments/{id:guid}/management-review", async (Guid id, AppDbContext db, HttpContext context) =>
{
    var initialVehicleId = await db.PaymentRecords.AsNoTracking()
        .Where(payment => payment.Id == id)
        .Select(payment => (Guid?)payment.VehicleId)
        .FirstOrDefaultAsync();
    if (!initialVehicleId.HasValue) return Results.NotFound();
    await using var reviewTransaction = await DeliveryConcurrencyLock.BeginVehiclesAsync(db, [initialVehicleId.Value]);
    var payment = await db.PaymentRecords.FirstOrDefaultAsync(item => item.Id == id);
    if (payment is null) return Results.NotFound();
    if (payment.VehicleId != initialVehicleId.Value)
    {
        return Results.Conflict(new ValidationResult([new ValidationError("payment_vehicle_changed", "Payment vehicle identity changed while the review was starting. Try again.")]));
    }
    if (payment.FinanceWorkflowVersion == 2)
    {
        return Results.BadRequest(new ApiError("Use the nett price approval action for Finance V2 sales."));
    }

    var reviewed = PaymentManagementReviewRules.ApplyManagementReview(payment);
    db.Entry(payment).Property(item => item.BossChecked).CurrentValue = true;
    ApiAudit.Add(db, context.User, "payment.managementReviewed", nameof(PaymentRecord), payment.Id);
    await db.SaveChangesAsync();
    await reviewTransaction.CommitAsync();
    return Results.Ok(reviewed);
}).RequireAuthorization("BossAdmin");

backOffice.MapPost("/payments/finance-sale", async (FinanceSaleRequest request, AppDbContext db, HttpContext context, UserManager<AppUser> userManager) =>
{
    if (!await db.Vehicles.AsNoTracking().AnyAsync(item => item.Id == request.VehicleId)) return Results.BadRequest(new ApiError("Select an existing car plate."));
    await using var transaction = await DeliveryConcurrencyLock.BeginVehiclesAsync(db, [request.VehicleId]);
    var vehicle = await FinanceApi.LockVehicleAsync(db, request.VehicleId);
    if (vehicle is null) return Results.BadRequest(new ApiError("Select an existing car plate."));
    if (vehicle.CustomerId is not { } customerId) return Results.BadRequest(new ApiError("Confirm the buyer on the vehicle before preparing the invoice."));
    var customer = await db.Customers.AsNoTracking().FirstOrDefaultAsync(item => item.Id == customerId);
    if (customer is null) return Results.BadRequest(new ApiError("The confirmed buyer is unavailable. Review the vehicle buyer before continuing."));
    var saleIdentity = SaleIdentificationRules.Identify(vehicle, customerId, await db.LoanApplications.AsNoTracking().Where(item => item.VehicleId == vehicle.Id).ToListAsync(), true);
    if (!saleIdentity.Validation.IsValid) return Results.BadRequest(saleIdentity.Validation);
    var salesAgent = string.IsNullOrWhiteSpace(request.SalesAgentUserId) ? null : await userManager.FindByIdAsync(request.SalesAgentUserId);
    if (salesAgent is null || !(await userManager.GetRolesAsync(salesAgent)).Contains("Sales")) return Results.BadRequest(new ApiError("Select an active Broker for this sale."));
    var receivableValidation = FinanceV2Rules.ValidateReceivableCreate(
        request.VehicleId,
        await db.PaymentRecords.AsNoTracking().Where(item => item.VehicleId == request.VehicleId).ToListAsync());
    if (!receivableValidation.IsValid) return Results.Conflict(receivableValidation);

    var now = DateTime.UtcNow;
    var actorUserId = StaffIdentity.CurrentUserId(context);
    var payment = FinanceV2Rules.CreatePayment(request, vehicle, customerId, actorUserId, now) with
    {
        SalesAgentName = string.IsNullOrWhiteSpace(salesAgent.DisplayName) ? salesAgent.Email : salesAgent.DisplayName,
        SaleKind = saleIdentity.Kind
    };
    var validation = FinanceV2Rules.ValidateSale(request, payment, vehicle);
    if (!validation.IsValid) return Results.BadRequest(validation);

    db.PaymentRecords.Add(payment);
    FinanceInvoice? invoice = null;
    if (!FinanceV2Rules.RequiresNettPriceApproval(payment))
    {
        var issue = await FinanceApi.IssueInvoiceAsync(db, payment, actorUserId, now);
        if (!issue.Validation.IsValid) return Results.BadRequest(issue.Validation);
        payment = issue.Payment;
        invoice = issue.Invoice;
    }

    ApiAudit.Add(db, context.User, "finance.saleCreated", nameof(PaymentRecord), payment.Id);
    if (invoice is not null) ApiAudit.Add(db, context.User, "finance.invoiceIssued", nameof(FinanceInvoice), invoice.Id);
    try
    {
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
    }
    catch (DbUpdateException exception) when (FinanceApi.IsUniqueViolation(exception))
    {
        await transaction.RollbackAsync();
        return Results.Conflict(new ApiError("A finance sale or invoice was created for this vehicle by another request. Refresh and continue from that record."));
    }
    return Results.Created($"/api/payments/{payment.Id}", await FinanceApi.ToResponseAsync(db, payment, invoice, []));
}).RequireAuthorization("Finance");

backOffice.MapPost("/payments/{id:guid}/nett-price-override/approve", async (Guid id, AppDbContext db, HttpContext context) =>
{
    var initialVehicleId = await db.PaymentRecords.AsNoTracking().Where(item => item.Id == id).Select(item => (Guid?)item.VehicleId).FirstOrDefaultAsync();
    if (!initialVehicleId.HasValue) return Results.NotFound();
    await using var transaction = await DeliveryConcurrencyLock.BeginVehiclesAsync(db, [initialVehicleId.Value]);
    var payment = await FinanceApi.LockPaymentAsync(db, id);
    if (payment is null) return Results.NotFound();
    if (payment.VehicleId != initialVehicleId.Value) return Results.Conflict(new ApiError("The payment vehicle changed while the approval was starting. Try again."));
    var existingInvoice = await db.FinanceInvoices.AsNoTracking().FirstOrDefaultAsync(item => item.PaymentRecordId == id);
    if (!FinanceV2Rules.RequiresNettPriceApproval(payment))
    {
        return Results.BadRequest(new ApiError("This sale has no NCD or nett price adjustment to approve. Use the invoice action if a retry is needed."));
    }

    var actorUserId = StaffIdentity.CurrentUserId(context);
    if (!FinanceV2Rules.HasApprovedVariance(payment))
    {
        var approvalValidation = FinanceV2Rules.ValidateVarianceApproval(payment, actorUserId);
        if (!approvalValidation.IsValid) return Results.BadRequest(approvalValidation);
        var approved = payment with
        {
            NettPriceOverrideApprovedBy = actorUserId,
            NettPriceOverrideApprovedAt = DateTime.UtcNow,
            BossChecked = true
        };
        db.Entry(payment).CurrentValues.SetValues(approved);
        payment = approved;
        ApiAudit.Add(db, context.User, "finance.nettPriceOverrideApproved", nameof(PaymentRecord), id);
    }

    if (existingInvoice is not null)
    {
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        var existingCollections = await db.CollectionTransactions.AsNoTracking().Include(item => item.TradeInAllocation)
            .Where(item => item.PaymentRecordId == id).OrderByDescending(item => item.CreatedAt).ToListAsync();
        return Results.Ok(await FinanceApi.ToResponseAsync(db, payment, existingInvoice, existingCollections));
    }

    var issue = await FinanceApi.IssueInvoiceAsync(db, payment, actorUserId, DateTime.UtcNow);
    if (!issue.Validation.IsValid) return Results.BadRequest(issue.Validation);
    ApiAudit.Add(db, context.User, "finance.invoiceIssued", nameof(FinanceInvoice), issue.Invoice!.Id);
    try
    {
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
    }
    catch (DbUpdateException exception) when (FinanceApi.IsUniqueViolation(exception))
    {
        await transaction.RollbackAsync();
        db.ChangeTracker.Clear();
        var recovered = await FinanceApi.ReloadResponseAsync(db, id);
        return recovered is null
            ? Results.Conflict(new ApiError("Invoice creation conflicted with another request. Refresh and retry safely."))
            : Results.Ok(recovered);
    }
    return Results.Ok(await FinanceApi.ToResponseAsync(db, issue.Payment, issue.Invoice, []));
}).RequireAuthorization("BossAdmin");

backOffice.MapPost("/payments/{id:guid}/invoice", async (Guid id, AppDbContext db, HttpContext context) =>
{
    var initialVehicleId = await db.PaymentRecords.AsNoTracking().Where(item => item.Id == id).Select(item => (Guid?)item.VehicleId).FirstOrDefaultAsync();
    if (!initialVehicleId.HasValue) return Results.NotFound();
    await using var transaction = await DeliveryConcurrencyLock.BeginVehiclesAsync(db, [initialVehicleId.Value]);
    var payment = await FinanceApi.LockPaymentAsync(db, id);
    if (payment is null) return Results.NotFound();
    if (payment.VehicleId != initialVehicleId.Value) return Results.Conflict(new ApiError("The payment vehicle changed while the invoice was starting. Try again."));
    var issue = await FinanceApi.IssueInvoiceAsync(db, payment, StaffIdentity.CurrentUserId(context), DateTime.UtcNow);
    if (!issue.Validation.IsValid) return Results.BadRequest(issue.Validation);
    var issuedInvoice = issue.Invoice!;
    if (db.Entry(issuedInvoice).State == EntityState.Added)
    {
        ApiAudit.Add(db, context.User, "finance.invoiceIssued", nameof(FinanceInvoice), issuedInvoice.Id);
    }
    try
    {
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
    }
    catch (DbUpdateException exception) when (FinanceApi.IsUniqueViolation(exception))
    {
        await transaction.RollbackAsync();
        db.ChangeTracker.Clear();
        var recovered = await FinanceApi.ReloadResponseAsync(db, id);
        return recovered is null
            ? Results.Conflict(new ApiError("Invoice creation conflicted with another request. Refresh and retry safely."))
            : Results.Ok(recovered);
    }
    var collections = await db.CollectionTransactions.AsNoTracking().Include(item => item.TradeInAllocation)
        .Where(item => item.PaymentRecordId == id).OrderByDescending(item => item.CreatedAt).ToListAsync();
    return Results.Ok(await FinanceApi.ToResponseAsync(db, issue.Payment, issuedInvoice, collections));
}).RequireAuthorization("Finance");

backOffice.MapGet("/payments/{id:guid}/trade-in-options", async (Guid id, AppDbContext db) =>
    Results.Ok(await TradeInCredits.OptionsAsync(db, id))).RequireAuthorization("Finance");

backOffice.MapPost("/payments/{id:guid}/collections", async (Guid id, CreateCollectionRequest request, AppDbContext db, HttpContext context) =>
{
    var initialVehicleId = await db.PaymentRecords.AsNoTracking().Where(item => item.Id == id).Select(item => (Guid?)item.VehicleId).FirstOrDefaultAsync();
    if (!initialVehicleId.HasValue) return Results.NotFound();
    var lockVehicleIds = request.Method == CollectionMethod.TradeInCredit && request.TradeInVehicleId.HasValue
        ? new[] { initialVehicleId.Value, request.TradeInVehicleId.Value } : [initialVehicleId.Value];
    await using var transaction = await DeliveryConcurrencyLock.BeginVehiclesAsync(db, lockVehicleIds);
    // The payment row lock serializes allocations so two requests cannot both consume the same available balance.
    var payment = await FinanceApi.LockPaymentAsync(db, id);
    if (payment is null) return Results.NotFound();
    if (payment.VehicleId != initialVehicleId.Value) return Results.Conflict(new ApiError("The payment vehicle changed while the collection was starting. Try again."));
    var invoice = await db.FinanceInvoices.AsNoTracking().FirstOrDefaultAsync(item => item.PaymentRecordId == id);
    var vehicle = await FinanceApi.LockVehicleAsync(db, payment.VehicleId);
    var buyerValidation = FinanceV2Rules.ValidateCanonicalBuyer(payment, invoice, vehicle);
    if (!buyerValidation.IsValid) return Results.BadRequest(buyerValidation);
    var collections = await db.CollectionTransactions.Include(item => item.TradeInAllocation).Where(item => item.PaymentRecordId == id).OrderByDescending(item => item.CreatedAt).ToListAsync();
    var idempotencyKey = request.IdempotencyKey ?? Guid.NewGuid();
    var keyedRequest = request with { IdempotencyKey = idempotencyKey };
    var existingRetry = collections.SingleOrDefault(item => item.IdempotencyKey == idempotencyKey);
    if (existingRetry is not null)
    {
        if (!FinanceV2Rules.IsExactCollectionRetry(existingRetry, keyedRequest))
        {
            return Results.Conflict(new ValidationResult([new ValidationError(
                "collection_idempotency_key_reused",
                "This collection retry key was already used with different payment details.")]));
        }

        await transaction.CommitAsync();
        return Results.Ok(await FinanceApi.ToResponseAsync(db, payment, invoice, collections));
    }

    IReadOnlyList<CollectionTransaction> referenceCollections = [];
    var normalizedReference = FinanceV2Rules.NormalizeReference(request.Reference);
    if (normalizedReference is not null && Enum.IsDefined(typeof(CollectionMethod), request.Method))
    {
        if (request.Method is CollectionMethod.BookingDeposit or CollectionMethod.BankTransfer)
        {
            await BookingDeposits.LockBankReferenceAsync(db, normalizedReference);
            if (await BookingDeposits.ReferenceUsedAsync(db, normalizedReference))
                return Results.Conflict(new ApiError("This transaction reference already belongs to a booking deposit."));
        }
        if (request.Method != CollectionMethod.BankTransfer) await FinanceApi.LockCollectionReferenceAsync(db, request.Method, normalizedReference);
        referenceCollections = await db.CollectionTransactions.AsNoTracking()
            .Where(item => item.Status != CollectionStatus.Reversed && item.Method == request.Method && item.NormalizedReference == normalizedReference)
            .ToListAsync();
    }

    var validation = FinanceV2Rules.ValidateCollectionCreate(payment, invoice, keyedRequest, collections, referenceCollections);
    if (!validation.IsValid) return Results.BadRequest(validation);
    var reserved = await BookingDeposits.UnlinkedAmountAsync(db, payment.VehicleId);
    if (reserved > 0 && request.Amount > FinanceV2Rules.AvailableToAllocate(payment, collections) - reserved)
        return Results.Conflict(new ApiError("An unapplied booking deposit reserves part of this invoice. Apply or review the booking before collecting more."));

    var collection = FinanceV2Rules.CreateCollection(id, keyedRequest, StaffIdentity.CurrentUserId(context), DateTime.UtcNow);
    if (collection.TradeInVehicleId is { } tradeInVehicleId)
    {
        if (vehicle is null || invoice is null) return Results.BadRequest(TradeInCredits.Unavailable());
        if (!TradeInCredits.HasMatchingSalesInvoice(payment, invoice))
            return Results.Conflict(new ApiError("The issued sales invoice does not match this receivable. Review before recording a trade-in credit."));
        var source = await TradeInCredits.LoadForAllocationAsync(db, vehicle, invoice, tradeInVehicleId,
            collection.SalesAccountingBook!.Value, collection.PurchaseAccountingBook!.Value);
        if (source is null) return Results.BadRequest(TradeInCredits.Unavailable());
        if (collection.Amount > source.Available) return Results.BadRequest(TradeInCredits.ExcessAmount());
        collection = collection with { TradeInPlateNumber = source.Vehicle.PlateNumber };
    }
    db.CollectionTransactions.Add(collection);
    var aggregate = await FinanceApi.ApplyCollectionMutationAsync(db, collection);
    ApiAudit.Add(db, context.User, "finance.collectionRecorded", nameof(CollectionTransaction), collection.Id);
    try
    {
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
    }
    catch (DbUpdateException exception) when (FinanceApi.IsUniqueViolation(exception))
    {
        await transaction.RollbackAsync();
        db.ChangeTracker.Clear();
        if (FinanceApi.IsUniqueViolation(exception, FinanceApi.ActiveCollectionReferenceIndex))
        {
            return Results.Conflict(new ValidationResult([new ValidationError(
                "collection_reference_duplicate",
                "This collection method and reference are already used by an active collection.")]));
        }
        var raced = await db.CollectionTransactions.AsNoTracking().FirstOrDefaultAsync(item => item.PaymentRecordId == id && item.IdempotencyKey == idempotencyKey);
        if (raced is not null && FinanceV2Rules.IsExactCollectionRetry(raced, keyedRequest))
        {
            var recovered = await FinanceApi.ReloadResponseAsync(db, id);
            if (recovered is not null) return Results.Ok(recovered);
        }
        return Results.Conflict(new ValidationResult([new ValidationError(
            "collection_idempotency_key_reused",
            "This collection retry key was already used by another request. Refresh the receivable before continuing.")]));
    }
    return Results.Created($"/api/collection-transactions/{collection.Id}", aggregate);
}).RequireAuthorization("Finance");

backOffice.MapPost("/collection-transactions/{id:guid}/financing-status", async (Guid id, UpdateFinancingStatusRequest request, AppDbContext db, HttpContext context) =>
{
    var initialVehicleId = await db.CollectionTransactions.AsNoTracking().Where(collection => collection.Id == id)
        .Join(db.PaymentRecords.AsNoTracking(), collection => collection.PaymentRecordId, payment => payment.Id, (_, payment) => (Guid?)payment.VehicleId)
        .FirstOrDefaultAsync();
    if (!initialVehicleId.HasValue) return Results.NotFound();
    await using var transaction = await DeliveryConcurrencyLock.BeginVehiclesAsync(db, [initialVehicleId.Value]);
    var collection = await FinanceApi.LockCollectionAsync(db, id);
    if (collection is null) return Results.NotFound();
    var payment = await FinanceApi.LockPaymentAsync(db, collection.PaymentRecordId);
    if (payment is null || payment.VehicleId != initialVehicleId.Value) return Results.Conflict(new ApiError("The collection receivable changed while the update was starting. Try again."));
    var validation = FinanceV2Rules.ValidateFinancingTransition(collection, request.Status);
    if (!validation.IsValid) return Results.BadRequest(validation);
    if (collection.FinancingStatus != request.Status)
    {
        var updated = collection with { FinancingStatus = request.Status };
        db.Entry(collection).CurrentValues.SetValues(updated);
        collection = updated;
        ApiAudit.Add(db, context.User, "finance.collectionFinancingStatusUpdated", nameof(CollectionTransaction), id);
    }
    var aggregate = await FinanceApi.ApplyCollectionMutationAsync(db, collection);
    await db.SaveChangesAsync();
    await transaction.CommitAsync();
    return Results.Ok(aggregate);
}).RequireAuthorization("Finance");

backOffice.MapPost("/collection-transactions/{id:guid}/reconcile", async (Guid id, AppDbContext db, HttpContext context) =>
{
    var links = await FinanceApi.CollectionVehicleLinksAsync(db, id);
    if (links is null) return Results.NotFound();
    await using var transaction = await DeliveryConcurrencyLock.BeginVehiclesAsync(db, links.LockIds);
    var collection = await FinanceApi.LockCollectionAsync(db, id);
    if (collection is null) return Results.NotFound();
    var payment = await FinanceApi.LockPaymentAsync(db, collection.PaymentRecordId);
    if (payment is null || payment.VehicleId != links.SalesVehicleId || collection.TradeInVehicleId != links.TradeInVehicleId)
        return Results.Conflict(new ApiError("The collection links changed while reconciliation was starting. Try again."));
    var invoice = await db.FinanceInvoices.AsNoTracking().FirstOrDefaultAsync(item => item.PaymentRecordId == payment.Id);
    var vehicle = await FinanceApi.LockVehicleAsync(db, payment.VehicleId);
    var buyerValidation = FinanceV2Rules.ValidateCanonicalBuyer(payment, invoice, vehicle);
    if (!buyerValidation.IsValid) return Results.BadRequest(buyerValidation);
    var evidence = await db.DocumentBlobs.AsNoTracking()
        .Where(document => document.CollectionTransactionId == collection.Id &&
            document.PaymentRecordId == payment.Id &&
            document.VehicleId == payment.VehicleId &&
            (document.Category == FileCategory.PaymentReceipt || document.Category == FileCategory.PaymentInvoice))
        .OrderBy(document => document.UploadedAt)
        .FirstOrDefaultAsync();
    var now = DateTime.UtcNow;
    var actorUserId = StaffIdentity.CurrentUserId(context);
    if (collection.Status != CollectionStatus.Reconciled)
    {
        var validation = FinanceV2Rules.ValidateReconcile(payment, collection, actorUserId, evidence is not null);
        if (!validation.IsValid) return Results.BadRequest(validation);
        if (invoice is null || vehicle is null || evidence is null) return Results.BadRequest(new ApiError("The reconciled collection is missing its invoice, vehicle, or secured payment evidence."));
        if (await db.OfficialReceipts.AsNoTracking().AnyAsync(item => item.CollectionTransactionId == collection.Id))
            return Results.Conflict(new ApiError("This pending collection already has an official receipt. Refresh before continuing."));

        TradeInAllocation? tradeInAllocation = null;
        if (collection.TradeInVehicleId is { } tradeInVehicleId)
        {
            if (!TradeInCredits.HasMatchingSalesInvoice(payment, invoice))
                return Results.Conflict(new ApiError("The issued sales invoice does not match this receivable. Review before reconciling the trade-in credit."));
            var otherCollections = await db.CollectionTransactions.AsNoTracking()
                .Where(item => item.PaymentRecordId == payment.Id && item.Id != collection.Id).ToListAsync();
            if (collection.Amount > FinanceV2Rules.AvailableToAllocate(payment, otherCollections))
                return Results.Conflict(new ApiError("The trade-in credit exceeds the remaining sales receivable. Refresh and review the balance."));
            var source = await TradeInCredits.LoadForAllocationAsync(db, vehicle, invoice, tradeInVehicleId,
                collection.SalesAccountingBook!.Value, collection.PurchaseAccountingBook!.Value, collection.Id);
            if (source is null) return Results.Conflict(TradeInCredits.Unavailable());
            if (collection.Amount > source.Available) return Results.Conflict(TradeInCredits.ExcessAmount());
            tradeInAllocation = TradeInCredits.Post(collection, invoice, source, now, actorUserId);
            db.TradeInAllocations.Add(tradeInAllocation);
            ApiAudit.Add(db, context.User, "finance.tradeInAllocationPosted", nameof(TradeInAllocation), tradeInAllocation.Id);
        }
        var receipt = OfficialReceiptFactory.CreateForCollection(collection, payment, invoice, evidence, actorUserId, now, tradeInAllocation);
        db.OfficialReceipts.Add(receipt);
        await WhatsAppBusinessEvents.StageReceiptAsync(db, receipt, whatsappCaptureEnabled, AuditTrail.ActorFrom(context.User));
        await WhatsAppWorkflowEvents.StageAsync(db, WhatsAppWorkflowEvents.OfficialReceiptIssued, receipt.Id, 1, vehicle,
            AuditTrail.ActorFrom(context.User), DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        var updated = collection with
        {
            Status = CollectionStatus.Reconciled,
            ReconciledBy = actorUserId,
            ReconciledAt = now,
            OfficialReceiptId = receipt.Id,
            OfficialReceiptNumber = receipt.ReceiptNumber,
            OfficialReceiptVoided = false,
            TradeInAllocation = tradeInAllocation
        };
        db.Entry(collection).CurrentValues.SetValues(updated);
        collection = updated;
        ApiAudit.Add(db, context.User, "finance.collectionReconciled", nameof(CollectionTransaction), id);
        ApiAudit.Add(db, context.User, "officialReceipt.generated", nameof(OfficialReceipt), receipt.Id);
    }
    else if (collection.TradeInVehicleId.HasValue)
    {
        var allocation = await db.TradeInAllocations.AsNoTracking().SingleOrDefaultAsync(item => item.CollectionTransactionId == id && item.ReversedAt == null);
        if (allocation is null) return Results.Conflict(new ApiError("The posted trade-in allocation is missing. Contact an administrator."));
        collection = collection with { TradeInAllocation = allocation };
    }
    var aggregate = await FinanceApi.ApplyCollectionMutationAsync(db, collection);
    await db.SaveChangesAsync();
    await transaction.CommitAsync();
    return Results.Ok(aggregate);
}).RequireAuthorization("Finance");

backOffice.MapPost("/collection-transactions/{id:guid}/reverse", async (Guid id, ReverseCollectionRequest request, AppDbContext db, HttpContext context) =>
{
    var links = await FinanceApi.CollectionVehicleLinksAsync(db, id);
    if (links is null) return Results.NotFound();
    await using var transaction = await DeliveryConcurrencyLock.BeginVehiclesAsync(db, links.LockIds);
    // Locking the collection and its payment makes reconcile/reverse/financing transitions mutually exclusive.
    var collection = await FinanceApi.LockCollectionAsync(db, id);
    if (collection is null) return Results.NotFound();
    var payment = await FinanceApi.LockPaymentAsync(db, collection.PaymentRecordId);
    if (payment is null || payment.VehicleId != links.SalesVehicleId || collection.TradeInVehicleId != links.TradeInVehicleId)
        return Results.Conflict(new ApiError("The collection links changed while reversal was starting. Try again."));
    if (collection.BookingDepositId.HasValue)
        return Results.Conflict(new ApiError("Reverse the booking deposit from its original booking to restore the invoice balance and void its receipt."));
    if (collection.TradeInVehicleId.HasValue && collection.Status == CollectionStatus.Reversed &&
        request.Reason?.Trim() == collection.ReversalReason)
        return Results.Ok(await FinanceApi.ReloadResponseAsync(db, payment.Id));
    var validation = FinanceV2Rules.ValidateReverse(collection, request.Reason);
    if (!validation.IsValid) return Results.BadRequest(validation);
    var receipt = await db.OfficialReceipts.FirstOrDefaultAsync(item => item.CollectionTransactionId == id);
    var tradeInAllocation = collection.TradeInVehicleId.HasValue
        ? await db.TradeInAllocations.SingleOrDefaultAsync(item => item.CollectionTransactionId == id) : null;
    if (collection.TradeInVehicleId.HasValue && collection.Status == CollectionStatus.Reconciled &&
        (tradeInAllocation is null || tradeInAllocation.ReversedAt.HasValue || receipt is null || receipt.IsVoided))
        return Results.Conflict(new ApiError("The posted trade-in allocation or its official receipt is missing. Contact an administrator before reversal."));
    var updated = collection with
    {
        Status = CollectionStatus.Reversed,
        ReversedBy = StaffIdentity.CurrentUserId(context),
        ReversedAt = DateTime.UtcNow,
        ReversalReason = request.Reason?.Trim()
    };
    db.Entry(collection).CurrentValues.SetValues(updated);
    collection = updated;
    ApiAudit.Add(db, context.User, "finance.collectionReversed", nameof(CollectionTransaction), id);
    if (tradeInAllocation is not null)
    {
        var reversedAllocation = tradeInAllocation with { ReversedAt = updated.ReversedAt, ReversedBy = updated.ReversedBy };
        db.Entry(tradeInAllocation).CurrentValues.SetValues(reversedAllocation);
        collection = collection with { TradeInAllocation = reversedAllocation };
        ApiAudit.Add(db, context.User, "finance.tradeInAllocationReversed", nameof(TradeInAllocation), tradeInAllocation.Id);
    }
    if (receipt is not null && !receipt.IsVoided)
    {
        var voided = receipt with
        {
            IsVoided = true,
            VoidedBy = StaffIdentity.CurrentUserId(context),
            VoidedAt = updated.ReversedAt,
            VoidReason = updated.ReversalReason
        };
        db.Entry(receipt).CurrentValues.SetValues(voided);
        var linked = collection with { OfficialReceiptVoided = true };
        db.Entry(collection).CurrentValues.SetValues(linked);
        collection = linked;
        ApiAudit.Add(db, context.User, "officialReceipt.voided", nameof(OfficialReceipt), receipt.Id);
        await WhatsAppBusinessEvents.StageReceiptVoidedAsync(db, receipt.Id, whatsappCaptureEnabled, AuditTrail.ActorFrom(context.User));
        var receiptVehicle = await db.Vehicles.AsNoTracking().SingleAsync(item => item.Id == payment.VehicleId);
        await WhatsAppWorkflowEvents.StageAsync(db, WhatsAppWorkflowEvents.OfficialReceiptVoided, receipt.Id, 1, receiptVehicle,
            AuditTrail.ActorFrom(context.User), DateTimeOffset.UtcNow.ToUnixTimeSeconds());
    }
    var aggregate = await FinanceApi.ApplyCollectionMutationAsync(db, collection);
    await db.SaveChangesAsync();
    await transaction.CommitAsync();
    return Results.Ok(aggregate);
}).RequireAuthorization("BossAdmin");

backOffice.MapGet("/collection-transactions/{id:guid}/official-receipt/content", async (Guid id, AppDbContext db, HttpContext context) =>
{
    var receipt = await db.OfficialReceipts.AsNoTracking().FirstOrDefaultAsync(item => item.CollectionTransactionId == id);
    if (receipt is null) return Results.NotFound();
    if (receipt.IsVoided) return Results.Conflict(new ApiError("This official receipt is void and cannot be downloaded as a valid paid receipt."));
    if (receipt.BookingDepositId.HasValue)
    {
        ApiAudit.Add(db, context.User, "bookingDeposit.receiptDownloaded", nameof(OfficialReceipt), receipt.Id);
        await db.SaveChangesAsync();
        context.Response.Headers.CacheControl = "no-store";
    }
    return Results.File(receipt.Content, receipt.ContentMimeType, $"{receipt.ReceiptNumber}.pdf");
}).RequireAuthorization("Finance");


backOffice.MapGet("/cash-handovers", async (AppDbContext db, HttpContext context, UserManager<AppUser> userManager) =>
{
    var handovers = await db.CashHandovers.AsNoTracking().OrderByDescending(handover => handover.CollectedAt).ToListAsync();
    if (!context.User.IsInRole("BossAdmin") && !context.User.IsInRole("Finance"))
    {
        var actorUserId = StaffIdentity.CurrentUserId(context);
        handovers = handovers.Where(handover => handover.CollectedByUserId == actorUserId).ToList();
    }
    return Results.Ok(await CashCustodyApi.ToRegisterItemsAsync(db, handovers, userManager));
}).RequireAuthorization("CashCustody");

BookingDeposits.MapRoutes(backOffice);

backOffice.MapGet("/cash-handovers/payment-lookup", async (AppDbContext db, HttpContext context) =>
{
    var legacyHandoverPaymentIds = await db.CashHandovers.AsNoTracking()
        .Where(handover => handover.CollectionTransactionId == null && handover.PaymentRecordId.HasValue)
        .Select(handover => handover.PaymentRecordId!.Value)
        .ToListAsync();
    var payments = await db.PaymentRecords.AsNoTracking()
        .Where(payment => payment.Status != PaymentStatus.Reconciled &&
            (payment.FinanceWorkflowVersion == 2 || !legacyHandoverPaymentIds.Contains(payment.Id)))
        .OrderByDescending(payment => payment.CreatedAt)
        .ToListAsync();
    if (!context.User.IsInRole("BossAdmin") && !context.User.IsInRole("Finance"))
    {
        var actorUserId = StaffIdentity.CurrentUserId(context);
        payments = payments.Where(payment => payment.FinanceWorkflowVersion != 2 || payment.SalesAgentUserId == actorUserId).ToList();
    }
    var vehicles = await db.Vehicles.AsNoTracking().ToListAsync();
    var customers = await db.Customers.AsNoTracking().ToListAsync();
    var invoices = await db.FinanceInvoices.AsNoTracking().ToListAsync();
    var collections = await db.CollectionTransactions.AsNoTracking().ToListAsync();
    var reservedByVehicle = await FinanceApi.ReservedDepositsByVehicleAsync(db);
    var lookup =
        from payment in payments
        join vehicle in vehicles on payment.VehicleId equals vehicle.Id
        where vehicle.CustomerId is not null
        join customer in customers on vehicle.CustomerId!.Value equals customer.Id
        let invoice = invoices.FirstOrDefault(item => item.PaymentRecordId == payment.Id)
        let paymentCollections = collections.Where(item => item.PaymentRecordId == payment.Id)
        let availableAmount = payment.FinanceWorkflowVersion == 2
            ? FinanceV2Rules.AvailableToAllocate(payment, paymentCollections) - reservedByVehicle.GetValueOrDefault(payment.VehicleId)
            : payment.NettPrice
        where availableAmount > 0 &&
            (payment.FinanceWorkflowVersion != 2 ||
                invoice is not null &&
                FinanceV2Rules.HasApprovedVariance(payment) &&
                FinanceV2Rules.ValidateCanonicalBuyer(payment, invoice, vehicle).IsValid)
        select new CashHandoverPaymentLookup(
            payment.Id,
            vehicle.Id,
            customer.Id,
            customer.Name,
            vehicle.PlateNumber,
            invoice?.InvoiceNumber ?? payment.InvoiceNumber,
            payment.NettPrice,
            availableAmount,
            payment.FinanceWorkflowVersion);
    return Results.Ok(lookup);
}).RequireAuthorization("CashCustody");

backOffice.MapPost("/cash-handovers", async (CashHandoverCreateRequest request, AppDbContext db, HttpContext context, UserManager<AppUser> userManager) =>
{
    var initialVehicleId = await db.PaymentRecords.AsNoTracking()
        .Where(item => item.Id == request.PaymentRecordId)
        .Select(item => (Guid?)item.VehicleId)
        .FirstOrDefaultAsync();
    if (!initialVehicleId.HasValue) return Results.BadRequest(new ValidationResult([new ValidationError("payment_not_found", "Cash handover must reference an existing payment.")]));
    await using var transaction = await DeliveryConcurrencyLock.BeginVehiclesAsync(db, [initialVehicleId.Value]);
    var payment = await FinanceApi.LockPaymentAsync(db, request.PaymentRecordId);
    if (payment is null) return Results.NotFound();
    if (payment.VehicleId != initialVehicleId.Value) return Results.Conflict(new ApiError("The payment vehicle changed while cash custody was starting. Try again."));
    var actorUserId = StaffIdentity.CurrentUserId(context);
    var responsibleSalesValidation = CashCustodyRules.ValidateResponsibleSales(payment, actorUserId);
    if (!responsibleSalesValidation.IsValid) return Results.Json(responsibleSalesValidation, statusCode: StatusCodes.Status403Forbidden);
    var vehicle = await FinanceApi.LockVehicleAsync(db, payment.VehicleId);
    var invoice = await db.FinanceInvoices.AsNoTracking().FirstOrDefaultAsync(item => item.PaymentRecordId == payment.Id);
    var collections = await db.CollectionTransactions.Where(item => item.PaymentRecordId == payment.Id).OrderByDescending(item => item.CreatedAt).ToListAsync();

    if (payment.FinanceWorkflowVersion == 2 && request.IdempotencyKey is { } retryKey && retryKey != Guid.Empty)
    {
        var existingCollection = collections.SingleOrDefault(item => item.IdempotencyKey == retryKey);
        if (existingCollection is not null)
        {
            if (!CashCustodyRules.IsExactV2Retry(existingCollection, request))
            {
                return Results.Conflict(new ValidationResult([new ValidationError("cash_handover_idempotency_key_reused", "This cash retry key was already used with different details.")]));
            }
            var existingHandover = await db.CashHandovers.AsNoTracking().SingleOrDefaultAsync(item => item.CollectionTransactionId == existingCollection.Id);
            if (existingHandover is null) return Results.Conflict(new ApiError("The cash collection exists without its custody record. Finance review is required."));
            await transaction.CommitAsync();
            return Results.Ok(await CashCustodyApi.ToRegisterItemAsync(db, existingHandover, userManager));
        }
    }

    var validation = CashCustodyRules.ValidateCreate(request, payment, vehicle, invoice, collections);
    if (!validation.IsValid) return Results.BadRequest(validation);
    var reserved = await BookingDeposits.UnlinkedAmountAsync(db, payment.VehicleId);
    if (reserved > 0 && request.Amount > FinanceV2Rules.AvailableToAllocate(payment, collections) - reserved)
        return Results.Conflict(new ApiError("An unapplied booking deposit reserves part of this invoice. Apply or review the booking before collecting more."));
    if (payment.FinanceWorkflowVersion != 2 && await db.CashHandovers.AsNoTracking().AnyAsync(item => item.PaymentRecordId == request.PaymentRecordId && item.CollectionTransactionId == null))
    {
        return Results.Conflict(new ApiError("A cash handover already exists for this payment."));
    }

    var now = DateTime.UtcNow;
    CollectionTransaction? collection = null;
    if (payment.FinanceWorkflowVersion == 2)
    {
        collection = CashCustodyRules.CreateV2Collection(request, actorUserId, now);
        db.CollectionTransactions.Add(collection);
    }
    var handover = new CashHandover
    {
        PaymentRecordId = payment!.Id,
        CollectionTransactionId = collection?.Id,
        VehicleId = vehicle!.Id,
        CustomerId = vehicle.CustomerId!.Value,
        Amount = request.Amount,
        CollectedByUserId = actorUserId,
        Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim(),
        CollectedAt = now
    };

    db.CashHandovers.Add(handover);
    ApiAudit.Add(db, context.User, "cashHandover.receivedBySales", nameof(CashHandover), handover.Id);
    if (collection is not null) ApiAudit.Add(db, context.User, "finance.cashCollectionAllocated", nameof(CollectionTransaction), collection.Id);
    try
    {
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
    }
    catch (DbUpdateException exception) when (FinanceApi.IsUniqueViolation(exception))
    {
        await transaction.RollbackAsync();
        return Results.Conflict(new ApiError("A cash handover already exists for this payment."));
    }

    return Results.Created($"/api/cash-handovers/{handover.Id}", await CashCustodyApi.ToRegisterItemAsync(db, handover, userManager));
}).RequireAuthorization("Sales");

backOffice.MapPost("/cash-handovers/{id:guid}/request-handover", async (Guid id, AppDbContext db, HttpContext context, UserManager<AppUser> userManager) =>
{
    var vehicleId = await db.CashHandovers.AsNoTracking().Where(item => item.Id == id).Select(item => (Guid?)item.VehicleId).FirstOrDefaultAsync();
    if (!vehicleId.HasValue) return Results.NotFound();
    await using var transaction = await DeliveryConcurrencyLock.BeginVehiclesAsync(db, [vehicleId.Value]);
    var handover = await FinanceApi.LockCashHandoverAsync(db, id);
    if (handover is null || handover.VehicleId != vehicleId.Value) return Results.Conflict(new ApiError("Cash custody changed while the request was starting. Try again."));
    var validation = CashCustodyRules.ValidateRequestHandover(handover, StaffIdentity.CurrentUserId(context));
    if (!validation.IsValid) return Results.BadRequest(validation);

    var updated = handover with { Status = CashHandoverStatus.PendingHandover, HandoverRequestedAt = DateTime.UtcNow, Version = handover.Version + 1 };
    db.Entry(handover).CurrentValues.SetValues(updated);
    ApiAudit.Add(db, context.User, "cashHandover.requested", nameof(CashHandover), id);
    await db.SaveChangesAsync();
    await transaction.CommitAsync();
    return Results.Ok(await CashCustodyApi.ToRegisterItemAsync(db, updated, userManager));
}).RequireAuthorization("Sales");

backOffice.MapPost("/cash-handovers/{id:guid}/hand-over", async (Guid id, AppDbContext db, HttpContext context, UserManager<AppUser> userManager) =>
{
    var vehicleId = await db.CashHandovers.AsNoTracking().Where(item => item.Id == id).Select(item => (Guid?)item.VehicleId).FirstOrDefaultAsync();
    if (!vehicleId.HasValue) return Results.NotFound();
    await using var transaction = await DeliveryConcurrencyLock.BeginVehiclesAsync(db, [vehicleId.Value]);
    var handover = await FinanceApi.LockCashHandoverAsync(db, id);
    if (handover is null || handover.VehicleId != vehicleId.Value) return Results.Conflict(new ApiError("Cash custody changed while receipt was starting. Try again."));
    var actorUserId = StaffIdentity.CurrentUserId(context);
    var validation = CashCustodyRules.ValidateHandOver(handover, actorUserId);
    if (!validation.IsValid) return Results.BadRequest(validation);

    var updated = handover with
    {
        Status = CashHandoverStatus.HandedOver,
        HandedOverByUserId = handover.CollectedByUserId,
        HandedOverToUserId = actorUserId,
        HandedOverAt = DateTime.UtcNow,
        Version = handover.Version + 1
    };
    db.Entry(handover).CurrentValues.SetValues(updated);
    ApiAudit.Add(db, context.User, "cashHandover.handedOver", nameof(CashHandover), id);
    await db.SaveChangesAsync();
    await transaction.CommitAsync();
    return Results.Ok(await CashCustodyApi.ToRegisterItemAsync(db, updated, userManager));
}).RequireAuthorization("Finance");

backOffice.MapPost("/cash-handovers/{id:guid}/accept", async (Guid id, AppDbContext db, HttpContext context, UserManager<AppUser> userManager) =>
{
    var vehicleId = await db.CashHandovers.AsNoTracking().Where(item => item.Id == id).Select(item => (Guid?)item.VehicleId).FirstOrDefaultAsync();
    if (!vehicleId.HasValue) return Results.NotFound();
    await using var transaction = await DeliveryConcurrencyLock.BeginVehiclesAsync(db, [vehicleId.Value]);
    var handover = await FinanceApi.LockCashHandoverAsync(db, id);
    if (handover is null || handover.VehicleId != vehicleId.Value) return Results.Conflict(new ApiError("Cash custody changed while acceptance was starting. Try again."));
    if (handover.Status == CashHandoverStatus.Receipted)
    {
        await transaction.CommitAsync();
        return Results.Ok(await CashCustodyApi.ToRegisterItemAsync(db, handover, userManager));
    }

    var actorUserId = StaffIdentity.CurrentUserId(context);
    var validation = CashCustodyRules.ValidateAccept(handover, actorUserId);
    if (!validation.IsValid) return Results.BadRequest(validation);

    if (handover.BookingDepositId.HasValue)
    {
        if (!context.User.IsInRole("BossAdmin")) return Results.Forbid();
        var accepted = await BookingDeposits.StageCashAcceptanceAsync(db, handover, context, context.RequestAborted);
        if (accepted is null) return Results.Conflict(new ApiError("The booking, buyer, or identity evidence no longer matches the cash custody record."));
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return Results.Ok(await CashCustodyApi.ToRegisterItemAsync(db, accepted, userManager));
    }

    var payment = handover.PaymentRecordId is { } paymentId ? await FinanceApi.LockPaymentAsync(db, paymentId) : null;
    var vehicle = await FinanceApi.LockVehicleAsync(db, handover.VehicleId);
    var customer = await db.Customers.AsNoTracking().FirstOrDefaultAsync(item => item.Id == handover.CustomerId);
    if (payment is null || vehicle is null || customer is null) return Results.BadRequest(new ApiError("Cash handover references an unavailable payment, vehicle, or customer."));
    var collection = handover.CollectionTransactionId is { } collectionId ? await FinanceApi.LockCollectionAsync(db, collectionId) : null;
    var transactionValidation = CashCustodyRules.ValidateRecordedTransaction(handover, payment, vehicle, collection);
    if (!transactionValidation.IsValid) return Results.BadRequest(transactionValidation);

    var now = DateTime.UtcNow;
    var receipt = OfficialReceiptFactory.Create(handover, vehicle, customer, actorUserId, now);
    var updated = handover with
    {
        Status = CashHandoverStatus.Receipted,
        AcceptedByUserId = actorUserId,
        AcceptedAt = now,
        OfficialReceiptId = receipt.Id,
        OfficialReceiptNumber = receipt.ReceiptNumber,
        Version = handover.Version + 1
    };

    if (collection is not null)
    {
        var reconciled = collection with { Status = CollectionStatus.Reconciled, ReconciledBy = actorUserId, ReconciledAt = now };
        db.Entry(collection).CurrentValues.SetValues(reconciled);
        await FinanceApi.ApplyCollectionMutationAsync(db, reconciled);
        ApiAudit.Add(db, context.User, "finance.cashCollectionReconciled", nameof(CollectionTransaction), collection.Id);
    }
    db.OfficialReceipts.Add(receipt);
    await WhatsAppBusinessEvents.StageReceiptAsync(db, receipt, whatsappCaptureEnabled, AuditTrail.ActorFrom(context.User));
    await WhatsAppWorkflowEvents.StageAsync(db, WhatsAppWorkflowEvents.OfficialReceiptIssued, receipt.Id, 1, vehicle,
        AuditTrail.ActorFrom(context.User), DateTimeOffset.UtcNow.ToUnixTimeSeconds());
    db.Entry(handover).CurrentValues.SetValues(updated);
    ApiAudit.Add(db, context.User, "cashHandover.accepted", nameof(CashHandover), id);
    ApiAudit.Add(db, context.User, "officialReceipt.generated", nameof(OfficialReceipt), receipt.Id);
    try
    {
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
    }
    catch (DbUpdateException exception) when (FinanceApi.IsUniqueViolation(exception))
    {
        await transaction.RollbackAsync();
        db.ChangeTracker.Clear();
        var existing = await db.CashHandovers.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id);
        return existing?.Status == CashHandoverStatus.Receipted
            ? Results.Ok(await CashCustodyApi.ToRegisterItemAsync(db, existing, userManager))
            : Results.Conflict(new ApiError("Official receipt creation conflicted with another request. Retry safely."));
    }

    return Results.Ok(await CashCustodyApi.ToRegisterItemAsync(db, updated, userManager));
}).RequireAuthorization("Finance");

backOffice.MapPost("/cash-handovers/{id:guid}/reject", async (Guid id, CashHandoverRejectionRequest request, AppDbContext db, HttpContext context, UserManager<AppUser> userManager) =>
{
    var identity = await db.CashHandovers.AsNoTracking().Where(item => item.Id == id).Select(item => new { item.VehicleId, item.PaymentRecordId }).FirstOrDefaultAsync();
    if (identity is null) return Results.NotFound();
    var paymentVehicleId = await db.PaymentRecords.AsNoTracking().Where(item => item.Id == identity.PaymentRecordId).Select(item => (Guid?)item.VehicleId).FirstOrDefaultAsync();
    await using var transaction = await DeliveryConcurrencyLock.BeginVehiclesAsync(db, paymentVehicleId.HasValue ? [identity.VehicleId, paymentVehicleId.Value] : [identity.VehicleId]);
    var handover = await FinanceApi.LockCashHandoverAsync(db, id);
    if (handover is null || handover.VehicleId != identity.VehicleId || handover.PaymentRecordId != identity.PaymentRecordId) return Results.Conflict(new ApiError("Cash custody changed while rejection was starting. Try again."));
    var actorUserId = StaffIdentity.CurrentUserId(context);
    var validation = CashCustodyRules.ValidateReject(handover, actorUserId, request.Reason);
    if (!validation.IsValid) return Results.BadRequest(validation);

    CollectionTransaction? collection = null;
    if (handover.BookingDepositId.HasValue)
    {
        if (!await BookingDeposits.StageCashRejectionAsync(db, handover, request.Reason.Trim(), context, context.RequestAborted))
            return Results.Conflict(new ApiError("This cash handover does not match an active pending booking deposit."));
    }
    else
    {
        var payment = handover.PaymentRecordId is { } paymentId ? await FinanceApi.LockPaymentAsync(db, paymentId) : null;
        if (payment is null) return Results.BadRequest(new ApiError("Cash handover references an unavailable payment."));
        await FinanceApi.LockVehicleAsync(db, payment.VehicleId);
        collection = handover.CollectionTransactionId is { } collectionId ? await FinanceApi.LockCollectionAsync(db, collectionId) : null;
        var transactionValidation = CashCustodyRules.ValidateRejectTransaction(handover, payment, collection);
        if (!transactionValidation.IsValid) return Results.BadRequest(transactionValidation);
    }

    var now = DateTime.UtcNow;
    var updated = handover with
    {
        Status = CashHandoverStatus.Rejected,
        RejectedByUserId = actorUserId,
        RejectedAt = now,
        RejectionReason = request.Reason.Trim(),
        Version = handover.Version + 1
    };
    if (collection is not null)
    {
        var reversed = collection with { Status = CollectionStatus.Reversed, ReversedBy = actorUserId, ReversedAt = now, ReversalReason = request.Reason.Trim() };
        db.Entry(collection).CurrentValues.SetValues(reversed);
        await FinanceApi.ApplyCollectionMutationAsync(db, reversed);
        ApiAudit.Add(db, context.User, "finance.cashCollectionReversed", nameof(CollectionTransaction), collection.Id);
    }
    db.Entry(handover).CurrentValues.SetValues(updated);
    ApiAudit.Add(db, context.User, "cashHandover.rejected", nameof(CashHandover), id);
    await db.SaveChangesAsync();
    await transaction.CommitAsync();
    return Results.Ok(await CashCustodyApi.ToRegisterItemAsync(db, updated, userManager));
}).RequireAuthorization("Finance");

backOffice.MapGet("/cash-handovers/{id:guid}/official-receipt/content", async (Guid id, AppDbContext db, HttpContext context) =>
{
    var handover = await db.CashHandovers.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id);
    if (handover is null || handover.OfficialReceiptId is null) return Results.NotFound();
    if (!context.User.IsInRole("BossAdmin") && !context.User.IsInRole("Finance") && handover.CollectedByUserId != StaffIdentity.CurrentUserId(context)) return Results.Forbid();

    var receipt = await db.OfficialReceipts.AsNoTracking().FirstOrDefaultAsync(item => item.Id == handover.OfficialReceiptId.Value);
    if (receipt is null) return Results.NotFound();
    if (receipt.IsVoided) return Results.Conflict(new ApiError("This official receipt was voided."));
    if (handover.BookingDepositId.HasValue)
    {
        ApiAudit.Add(db, context.User, "bookingDeposit.receiptDownloaded", nameof(OfficialReceipt), receipt.Id);
        await db.SaveChangesAsync();
        context.Response.Headers.CacheControl = "no-store";
    }
    return Results.File(receipt.Content, receipt.ContentMimeType, $"{receipt.ReceiptNumber}.pdf");
}).RequireAuthorization("CashCustody");

backOffice.MapGet("/finance-invoices/{invoiceId:guid}/content", async (Guid invoiceId, AppDbContext db, HttpContext context) =>
{
    var invoice = await db.FinanceInvoices.AsNoTracking().FirstOrDefaultAsync(item => item.Id == invoiceId);
    if (invoice is null) return Results.NotFound();
    // Protected Finance V2 PDF download contract: finance.invoicePdfDownloaded.
    ApiAudit.Add(db, context.User, "finance.invoiceDownloaded", nameof(FinanceInvoice), invoice.Id);
    await db.SaveChangesAsync();
    return Results.File(invoice.Content, invoice.ContentMimeType, $"{invoice.InvoiceNumber}.pdf");
}).RequireAuthorization("Finance");

        backOffice.MapPost("/bank-settlements", async (BankSettlementRequest request, AppDbContext db, HttpContext context) =>
        {
            await using var transaction = await DeliveryConcurrencyLock.BeginVehiclesAsync(db, [request.VehicleId]);
            var vehicle = await db.Vehicles.AsNoTracking().FirstOrDefaultAsync(x => x.Id == request.VehicleId);
            if (vehicle is null) return Results.NotFound();
            if (await TradeInCredits.HasActiveReservationsAsync(db, vehicle.Id))
                return Results.Conflict(new ApiError("Reverse the active trade-in credit before changing the acquisition's bank debt."));
            if (request.BankName is null || request.BankAccountNumber is null) return Results.BadRequest(new ApiError("Bank name and account number are required."));
            if (request.ConfirmUnrecordedBankDebt && request.ReplacesSettlementId is null)
                return Results.BadRequest(new ApiError("Select the historical settlement to review."));
            SettlementReminder? source = null;
            if (request.ReplacesSettlementId is { } sourceId)
            {
                source = await db.SettlementReminders.FirstOrDefaultAsync(x => x.Id == sourceId && x.VehicleId == vehicle.Id);
                if (source is null) return Results.NotFound();
                if (source.SupersededById.HasValue)
                {
                    return Results.Conflict(new ApiError("This settlement was already replaced. Refresh to view the existing bank settlement."));
                }
                if (source.IsPaid || source.Direction == SettlementDirection.PayBank)
                    return Results.Conflict(new ApiError("This historical settlement cannot be converted."));
                if (request.ConfirmUnrecordedBankDebt && source.Direction == SettlementDirection.InternalOffset)
                    return Results.Conflict(new ApiError("Only a historical seller settlement can use a verified unrecorded bank debt."));
                if (await db.SettlementReminders.AnyAsync(x => x.VehicleId == vehicle.Id && x.Id != source.Id && !x.IsPaid && x.SupersededById == null))
                    return Results.Conflict(new ApiError("Multiple pending settlements need manual review before conversion."));
                if (source.Deadline != request.Deadline || (request.ConfirmUnrecordedBankDebt
                    ? source.BankDebtAmount is not (null or 0)
                    : source.BankDebtAmount is not > 0 || source.BankDebtAmount != request.BankDebtAmount))
                    return Results.Conflict(new ApiError("Bank debt or deadline changed. Refresh and review the source settlement."));
                if (request.ConfirmUnrecordedBankDebt && request.BankDebtAmount <= 0)
                    return Results.BadRequest(new ApiError("Enter a positive verified bank debt amount."));
            }
            else if (await db.SettlementReminders.AnyAsync(x => x.VehicleId == vehicle.Id && !x.IsPaid && x.SupersededById == null && x.Direction != SettlementDirection.PayBank))
                return Results.Conflict(new ApiError("Review and replace the existing seller settlement before creating a bank payment."));
            if (await db.SettlementReminders.AnyAsync(x => x.VehicleId == vehicle.Id && x.Direction == SettlementDirection.PayBank && !x.IsPaid && x.SupersededById == null))
                return Results.Conflict(new ApiError("This vehicle already has an outstanding bank settlement."));

            var record = source is null
                ? BankSettlementRules.Create(vehicle, request.BankDebtAmount, request.Deadline, request.BankName, request.BankAccountNumber)
                : BankSettlementRules.PrepareReplacement(source, request.BankName, request.BankAccountNumber,
                    request.ConfirmUnrecordedBankDebt ? request.BankDebtAmount : null);
            var validation = BankSettlementRules.Validate(record);
            if (!validation.IsValid) return Results.BadRequest(validation);
            db.SettlementReminders.Add(record);
            if (source is not null)
            {
                db.Entry(source).CurrentValues.SetValues(source with { SupersededById = record.Id });
                ApiAudit.Add(db, context.User, "settlementReminder.superseded", nameof(SettlementReminder), source.Id);
            }
            ApiAudit.Add(db, context.User, "bankSettlement.created", nameof(SettlementReminder), record.Id);
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
            return Results.Created($"/api/settlement-reminders/{record.Id}", record);
        }).RequireAuthorization("Finance", "BossAdmin");

        backOffice.MapPut("/bank-settlements/{id:guid}", async (Guid id, BankSettlementUpdateRequest request, AppDbContext db, HttpContext context) =>
        {
            var vehicleId = await db.SettlementReminders.Where(x => x.Id == id).Select(x => (Guid?)x.VehicleId).FirstOrDefaultAsync();
            if (!vehicleId.HasValue) return Results.NotFound();
            await using var transaction = await DeliveryConcurrencyLock.BeginVehiclesAsync(db, [vehicleId.Value]);
            var record = await db.SettlementReminders.FirstAsync(x => x.Id == id);
            if (record.Direction != SettlementDirection.PayBank || record.IsPaid || record.SupersededById.HasValue)
                return Results.Conflict(new ApiError("Only an outstanding bank settlement can be updated."));
            if (record.BankDebtAmount != request.ExpectedBankDebtAmount || record.Deadline != request.ExpectedDeadline || record.BankName != request.ExpectedBankName || record.BankAccountNumber != request.ExpectedBankAccountNumber)
                return Results.Conflict(new ApiError("Settlement details changed. Refresh before updating."));
            if (record.BankDebtAmount != request.BankDebtAmount && await TradeInCredits.HasActiveReservationsAsync(db, vehicleId.Value))
                return Results.Conflict(new ApiError("Reverse the active trade-in credit before changing the acquisition's bank debt."));
            var updated = record with { Amount = request.BankDebtAmount, BankDebtAmount = request.BankDebtAmount, Deadline = request.Deadline, BankName = request.BankName?.Trim(), BankAccountNumber = request.BankAccountNumber?.Trim() };
            var validation = BankSettlementRules.Validate(updated);
            if (!validation.IsValid) return Results.BadRequest(validation);
            db.Entry(record).CurrentValues.SetValues(updated);
            ApiAudit.Add(db, context.User, "bankSettlement.updated", nameof(SettlementReminder), id);
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
            return Results.Ok(updated);
        }).RequireAuthorization("Finance", "BossAdmin");

        backOffice.MapPost("/bank-settlements/{id:guid}/complete", async (Guid id, BankSettlementCompletionRequest request, AppDbContext db, HttpContext context) =>
        {
            var vehicleId = await db.SettlementReminders.Where(x => x.Id == id).Select(x => (Guid?)x.VehicleId).FirstOrDefaultAsync();
            if (!vehicleId.HasValue) return Results.NotFound();
            await using var transaction = await DeliveryConcurrencyLock.BeginVehiclesAsync(db, [vehicleId.Value]);
            var record = await db.SettlementReminders.FirstAsync(x => x.Id == id);
            if (record.Direction != SettlementDirection.PayBank || record.IsPaid || record.SupersededById.HasValue)
                return Results.Conflict(new ApiError("Only an outstanding bank settlement can be completed."));
            if (record.BankDebtAmount != request.ExpectedBankDebtAmount || record.Deadline != request.ExpectedDeadline || record.BankName != request.ExpectedBankName || record.BankAccountNumber != request.ExpectedBankAccountNumber)
                return Results.Conflict(new ApiError("Settlement details changed. Refresh before confirming payment."));
            var document = await db.DocumentBlobs.AsNoTracking().FirstOrDefaultAsync(x => x.Id == request.PaymentDocumentId);
            var validation = BankSettlementRules.ValidateEvidence(record, document, request.PaidOn);
            if (!validation.IsValid) return Results.BadRequest(validation);
            if (await db.SettlementReminders.AnyAsync(x => x.PaymentDocumentId == request.PaymentDocumentId && x.Id != id))
                return Results.Conflict(new ApiError("This payment document is already linked to another settlement."));
            var updated = record with { IsPaid = true, PaymentDocumentId = request.PaymentDocumentId, PaidOn = request.PaidOn };
            db.Entry(record).CurrentValues.SetValues(updated);
            ApiAudit.Add(db, context.User, "bankSettlement.completed", nameof(SettlementReminder), id);
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
            return Results.Ok(updated);
        }).RequireAuthorization("Finance", "BossAdmin");

backOffice.MapGet("/settlement-reminders", async (AppDbContext db) => await db.SettlementReminders.AsNoTracking().OrderBy(reminder => reminder.Deadline).ToListAsync()).RequireAuthorization("Finance", "BossAdmin");
backOffice.MapGet("/settlement-drafts", async (AppDbContext db) =>
    (await db.Vehicles.AsNoTracking().OrderBy(vehicle => vehicle.PlateNumber).ToListAsync())
        .Select(FinanceSettlementDraft.ToResponse)).RequireAuthorization("Finance", "BossAdmin");
backOffice.MapPost("/settlement-reminders", () => Results.Conflict(new ApiError("New settlements must use the bank settlement workflow with bank name, account number and outstanding debt."))).RequireAuthorization("Finance", "BossAdmin");
backOffice.MapPost("/settlement-reminders/{id:guid}/status", async (Guid id, SettlementStatusUpdateRequest request, AppDbContext db, HttpContext context) =>
{
    if (request.Id.HasValue && request.Id.Value != id) return Results.BadRequest(ApiErrors.RouteIdMismatch("settlement reminder"));
    var vehicleId = await db.SettlementReminders.AsNoTracking()
        .Where(item => item.Id == id)
        .Select(item => (Guid?)item.VehicleId)
        .FirstOrDefaultAsync();
    if (!vehicleId.HasValue) return Results.NotFound();

    await using var transaction = await DeliveryConcurrencyLock.BeginVehiclesAsync(db, [vehicleId.Value]);
    var existing = await db.SettlementReminders.FirstOrDefaultAsync(item => item.Id == id);
    if (existing is null) return Results.NotFound();
    if (!SettlementRules.MatchesExpectedSnapshot(
            existing,
            request.ExpectedAmount,
            request.ExpectedDirection,
            request.ExpectedBankDebtAmount,
            request.ExpectedDeadline,
            request.ExpectedIsPaid))
    {
        return Results.Conflict(new ApiError("Settlement terms or completion status changed. Refresh and review before recording completion."));
    }
    if (existing.IsPaid) return Results.Conflict(new ApiError("Completed historical settlements are read-only."));
    if (request.IsPaid == existing.IsPaid)
    {
        return Results.BadRequest(new ValidationResult([new ValidationError("settlement_status_transition_invalid", "Choose the opposite completion status to record a settlement transition.")]));
    }
    if (existing.SupersededById.HasValue || existing.Direction == SettlementDirection.PayBank)
        return Results.Conflict(new ApiError("Use the bank settlement workflow. Superseded historical records cannot be changed."));
    if (await TradeInCredits.HasActiveReservationsAsync(db, vehicleId.Value))
        return Results.Conflict(new ApiError("This historical seller settlement cannot be paid at its original amount while a trade-in credit is active. Review the remaining payable on the owner purchase invoice."));

    var updated = existing with { IsPaid = request.IsPaid };
    var financeValidation = FinanceRules.ValidateSettlement(updated, await db.Owners.AsNoTracking().ToListAsync());
    if (!financeValidation.IsValid) return Results.BadRequest(financeValidation);
    var auditAction = SettlementRules.UpdateAuditAction(existing, updated);
    db.Entry(existing).CurrentValues.SetValues(updated);
    ApiAudit.Add(db, context.User, auditAction, nameof(SettlementReminder), updated.Id);
    await db.SaveChangesAsync();
    await transaction.CommitAsync();
    return Results.Ok(updated);
}).RequireAuthorization("Finance", "BossAdmin");
backOffice.MapPut("/settlement-reminders/{id:guid}", async (Guid id, SettlementUpdateRequest request, AppDbContext db, HttpContext context) =>
{
    if (request.Id.HasValue && request.Id.Value != id) return Results.BadRequest(ApiErrors.RouteIdMismatch("settlement reminder"));
    var vehicleId = await db.SettlementReminders.AsNoTracking()
        .Where(item => item.Id == id)
        .Select(item => (Guid?)item.VehicleId)
        .FirstOrDefaultAsync();
    if (!vehicleId.HasValue) return Results.NotFound();

    await using var transaction = await DeliveryConcurrencyLock.BeginVehiclesAsync(db, [vehicleId.Value]);
    var existing = await db.SettlementReminders.FirstOrDefaultAsync(item => item.Id == id);
    if (existing is null) return Results.NotFound();
    if (!SettlementRules.MatchesExpectedSnapshot(
            existing,
            request.ExpectedAmount,
            request.ExpectedDirection,
            request.ExpectedBankDebtAmount,
            request.ExpectedDeadline,
            request.ExpectedIsPaid))
    {
        return Results.Conflict(new ApiError("Settlement terms or completion status changed. Refresh and review before saving changes."));
    }
    if (existing.IsPaid)
    {
        return Results.Conflict(new ApiError("Reopen a completed settlement before changing its calculation or deadline."));
    }
    if (existing.SupersededById.HasValue || existing.Direction == SettlementDirection.PayBank)
        return Results.Conflict(new ApiError("Use the bank settlement workflow. Superseded historical records cannot be changed."));
    if (request.BankDebtAmount.HasValue && request.BankDebtAmount != existing.BankDebtAmount &&
        await TradeInCredits.HasActiveReservationsAsync(db, vehicleId.Value))
        return Results.Conflict(new ApiError("Reverse the active trade-in credit before changing the historical seller settlement amount."));

    SettlementReminder updated;
    if (SettlementRules.IsLegacy(existing))
    {
        if (request.BankDebtAmount.HasValue)
            return Results.BadRequest(new ValidationResult([new ValidationError("legacy_settlement_calculation_locked", "Historical settlement calculations cannot be converted. Create a new calculated settlement instead.")]));
        updated = existing with { Deadline = request.Deadline ?? existing.Deadline };
    }
    else
    {
        if (existing.PurchasePriceSnapshot is null || existing.BankDebtAmount is null)
            return Results.Conflict(new ApiError("This calculated settlement is missing its saved calculation inputs and cannot be changed."));

        var snapshotVehicle = new Vehicle
        {
            Id = existing.VehicleId,
            OwnerId = existing.OwnerId,
            PurchasePrice = existing.PurchasePriceSnapshot.Value
        };
        var bankDebtAmount = request.BankDebtAmount ?? existing.BankDebtAmount.Value;
        var calculationValidation = SettlementRules.ValidateCreate(snapshotVehicle, bankDebtAmount, existing.PurchasePriceSnapshot);
        if (!calculationValidation.IsValid) return Results.BadRequest(calculationValidation);
        updated = SettlementRules.Create(snapshotVehicle, bankDebtAmount, request.Deadline ?? existing.Deadline) with { Id = existing.Id };
        if (existing.Direction == SettlementDirection.InternalOffset && updated.Direction != SettlementDirection.InternalOffset && !request.Deadline.HasValue)
            return Results.BadRequest(new ValidationResult([new ValidationError("settlement_deadline_required", "Choose a settlement deadline when an internal offset becomes a payment or collection.")]));
    }

    var financeValidation = FinanceRules.ValidateSettlement(updated, await db.Owners.AsNoTracking().ToListAsync());
    if (!financeValidation.IsValid) return Results.BadRequest(financeValidation);
    db.Entry(existing).CurrentValues.SetValues(updated);
    ApiAudit.Add(db, context.User, "settlementReminder.updated", nameof(SettlementReminder), updated.Id);
    await db.SaveChangesAsync();
    await transaction.CommitAsync();
    return Results.Ok(updated);
}).RequireAuthorization("Finance", "BossAdmin");

backOffice.MapGet("/daily-spends", async (AppDbContext db) => await db.DailySpends.AsNoTracking().OrderBy(spend => spend.DueDate).ToListAsync()).RequireAuthorization("Finance");
backOffice.MapPost("/daily-spends", async (DailySpend spend, AppDbContext db, HttpContext context) =>
{
    var financeValidation = FinanceRules.ValidateDailySpend(spend);
    if (!financeValidation.IsValid) return Results.BadRequest(financeValidation);
    db.DailySpends.Add(spend);
    ApiAudit.Add(db, context.User, "dailySpend.created", nameof(DailySpend), spend.Id);
    await db.SaveChangesAsync();
    return Results.Created($"/api/daily-spends/{spend.Id}", spend);
}).RequireAuthorization("Finance");
backOffice.MapPut("/daily-spends/{id:guid}", async (Guid id, DailySpend spend, AppDbContext db, HttpContext context) =>
{
    if (id != spend.Id) return Results.BadRequest(ApiErrors.RouteIdMismatch("daily spend"));
    if (!await db.DailySpends.AnyAsync(item => item.Id == id)) return Results.NotFound();
    var financeValidation = FinanceRules.ValidateDailySpend(spend);
    if (!financeValidation.IsValid) return Results.BadRequest(financeValidation);
    db.DailySpends.Update(spend);
    ApiAudit.Add(db, context.User, "dailySpend.updated", nameof(DailySpend), spend.Id);
    await db.SaveChangesAsync();
    return Results.Ok(spend);
}).RequireAuthorization("Finance");

backOffice.MapGet("/sales/commission-claims/monthly", async (string? month, AppDbContext db, HttpContext context, CancellationToken cancellationToken) =>
{
    var actor = StaffIdentity.CurrentUserId(context);
    if (string.IsNullOrWhiteSpace(actor) || !context.User.IsInRole("Sales")) return Results.Forbid();
    return await BrokerMonthlyCompensation.ReadAsync(db, actor, month, cancellationToken);
}).RequireAuthorization("Sales");
backOffice.MapGet("/broker-commissions/monthly", async (string brokerUserId, string? month, AppDbContext db, CancellationToken cancellationToken) =>
{
    if (string.IsNullOrWhiteSpace(brokerUserId)) return Results.BadRequest(new ApiError("Select a broker to review."));
    return await BrokerMonthlyCompensation.ReadAsync(db, brokerUserId, month, cancellationToken);
}).RequireAuthorization("Finance");
backOffice.MapGet("/hr/broker-rest-day-reviews", async (string brokerUserId, string month, DateOnly? coverageStartDate, DateOnly? coverageEndDate, AppDbContext db, UserManager<AppUser> userManager, CancellationToken cancellationToken) =>
{
    if (!DateOnly.TryParseExact($"{month}-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var first)) return Results.BadRequest(new ApiError("Enter a review month as YYYY-MM."));
    if (!BrokerRestDayRules.ValidCoverage(first, coverageStartDate, coverageEndDate))
        return Results.BadRequest(new ApiError("The employment coverage range must be inside the reviewed month and not in the future."));
    var response = await BrokerRestDayReviews.ReadAsync(db, userManager, brokerUserId, first, coverageStartDate, coverageEndDate, cancellationToken);
    return response is null ? Results.NotFound() : Results.Ok(response);
}).RequireAuthorization("HrSalary");
backOffice.MapPut("/hr/broker-rest-day-reviews/{brokerUserId}/{month}", async (string brokerUserId, string month, BrokerMonthlyRestDayReviewRequest request, AppDbContext db, UserManager<AppUser> userManager, HttpContext context, CancellationToken cancellationToken) =>
{
    if (!context.User.IsInRole("HrSalary")) return Results.Forbid();
    if (!DateOnly.TryParseExact($"{month}-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var first)) return Results.BadRequest(new ApiError("Enter a review month as YYYY-MM."));
    return await BrokerRestDayReviews.ReviewAsync(db, userManager, context, brokerUserId, first, request, cancellationToken);
}).RequireAuthorization("HrSalary");
backOffice.MapPost("/hr/broker-rest-day-reviews/{id:guid}/confirm", async (Guid id, BrokerMonthlyRestDayConfirmRequest request, AppDbContext db, UserManager<AppUser> userManager, HttpContext context, CancellationToken cancellationToken) =>
{
    return await BrokerRestDayReviews.ConfirmAsync(db, userManager, context, id, request, cancellationToken);
}).RequireAuthorization("BossAdmin");
backOffice.MapGet("/sales/commission-claims/vehicles", async (AppDbContext db, HttpContext context, UserManager<AppUser> userManager, CancellationToken cancellationToken) =>
{
    if (!context.User.IsInRole("Sales")) return Results.Forbid();
    var actorUserId = StaffIdentity.CurrentUserId(context);
    if (string.IsNullOrWhiteSpace(actorUserId)) return Results.Unauthorized();
    var brokerGrade = (await userManager.FindByIdAsync(actorUserId))?.BrokerGrade;
    var vehicles = await db.Vehicles.AsNoTracking()
        .Where(vehicle => vehicle.SalesAgentUserId == actorUserId &&
            db.BrokerDealPrices.Any(price => price.VehicleId == vehicle.Id) &&
            !db.BrokerVehicleDeals.Any(deal => deal.VehicleId == vehicle.Id && deal.BrokerUserId != null && deal.BrokerUserId != actorUserId) &&
            !db.BrokerCommissions.Any(commission => commission.VehicleId == vehicle.Id))
        .OrderBy(vehicle => vehicle.PlateNumber)
        .ToListAsync(cancellationToken);
    var vehicleIds = vehicles.Select(vehicle => vehicle.Id).ToArray();
    var actualPrices = await db.BrokerDealPrices.AsNoTracking()
        .Where(price => vehicleIds.Contains(price.VehicleId))
        .ToDictionaryAsync(price => price.VehicleId, cancellationToken);
    var dealRecords = await db.BrokerVehicleDeals.AsNoTracking()
        .Where(deal => vehicleIds.Contains(deal.VehicleId))
        .ToDictionaryAsync(deal => deal.VehicleId, cancellationToken);
    return Results.Ok(vehicles.Select(vehicle => new BrokerCommissionClaimVehicleOption(
        vehicle.Id, vehicle.PlateNumber, $"{vehicle.Make} {vehicle.Model} {vehicle.Year}".Trim(),
        vehicle.SellingPrice, actualPrices.GetValueOrDefault(vehicle.Id)?.Amount, null,
        dealRecords.GetValueOrDefault(vehicle.Id)?.DealDate,
        BrokerCommissionRules.Calculate(brokerGrade, vehicle.SellingPrice, actualPrices.GetValueOrDefault(vehicle.Id)?.Amount))));
}).RequireAuthorization("Sales");

backOffice.MapGet("/sales/commission-claims", async (AppDbContext db, HttpContext context, CancellationToken cancellationToken) =>
{
    if (!context.User.IsInRole("Sales")) return Results.Forbid();
    var actorUserId = StaffIdentity.CurrentUserId(context);
    if (string.IsNullOrWhiteSpace(actorUserId)) return Results.Unauthorized();
    var claims = await db.BrokerCommissions.AsNoTracking()
        .Where(commission => commission.BrokerUserId == actorUserId && commission.ClaimStatus != null)
        .OrderByDescending(commission => commission.DeliveryDate)
        .ThenByDescending(commission => commission.Id)
        .ToListAsync(cancellationToken);
    var vehicleIds = claims.Select(claim => claim.VehicleId).Distinct().ToArray();
    var vehicles = await db.Vehicles.AsNoTracking().Where(vehicle => vehicleIds.Contains(vehicle.Id)).ToDictionaryAsync(vehicle => vehicle.Id, cancellationToken);
    var dealRecords = await db.BrokerVehicleDeals.AsNoTracking()
        .Where(deal => vehicleIds.Contains(deal.VehicleId))
        .ToDictionaryAsync(deal => deal.VehicleId, cancellationToken);
    return Results.Ok(claims.Select(claim =>
    {
        var vehicle = vehicles.GetValueOrDefault(claim.VehicleId);
        return new SalesCommissionClaimResponse(
            claim.Id, claim.VehicleId, claim.BrokerUserId, claim.BrokerName,
            vehicle?.PlateNumber ?? "", vehicle is null ? "" : $"{vehicle.Make} {vehicle.Model} {vehicle.Year}".Trim(),
            claim.DeliveryDate!.Value, dealRecords.GetValueOrDefault(claim.VehicleId)?.DealDate, claim.BasePriceSnapshot, claim.ActualPriceSnapshot,
            claim.Amount, claim.ApprovalStatus!, claim.ApprovedBy, claim.ApprovedAt, claim.PaidBy, claim.PaidAt,
            claim.BrokerGrade, claim.CommissionEstimate);
    }));
}).RequireAuthorization("Sales");

backOffice.MapPost("/sales/commission-claims", async (BrokerCommissionClaimRequest request, AppDbContext db, HttpContext context, UserManager<AppUser> userManager, CancellationToken cancellationToken) =>
{
    if (!context.User.IsInRole("Sales")) return Results.Forbid();
    var actorUserId = StaffIdentity.CurrentUserId(context);
    if (string.IsNullOrWhiteSpace(actorUserId)) return Results.Unauthorized();
    // The vehicle lock serializes claims for this sale. A waiter must see the first claim after acquiring the lock.
    await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
    try
    {
        var vehicle = await FinanceApi.LockVehicleAsync(db, request.VehicleId);
        if (vehicle is null || !string.Equals(vehicle.SalesAgentUserId, actorUserId, StringComparison.Ordinal)) return Results.Forbid();
        var actualPrice = await db.BrokerDealPrices
            .FromSqlInterpolated($"SELECT * FROM \"BrokerDealPrices\" WHERE \"VehicleId\" = {request.VehicleId} FOR UPDATE")
            .SingleOrDefaultAsync(cancellationToken);
        var dealRecord = await db.BrokerVehicleDeals
            .FromSqlInterpolated($"SELECT * FROM \"BrokerVehicleDeals\" WHERE \"VehicleId\" = {request.VehicleId} FOR UPDATE")
            .SingleOrDefaultAsync(cancellationToken);
        if (dealRecord?.BrokerUserId is { Length: > 0 } creditedBroker && !string.Equals(creditedBroker, actorUserId, StringComparison.Ordinal))
            return Results.Forbid();
        var validation = BrokerCommissionClaimRules.Validate(request, vehicle, actualPrice);
        if (!validation.IsValid) return Results.BadRequest(validation);
        if (await db.BrokerCommissions.AsNoTracking().AnyAsync(item => item.VehicleId == request.VehicleId, cancellationToken))
            return Results.Conflict(new ApiError("An existing commission for this vehicle requires Finance review before a new claim can be submitted."));

        if (dealRecord is not null && dealRecord.BrokerUserId is null)
        {
            var creditedDeal = dealRecord with { BrokerUserId = actorUserId };
            db.Entry(dealRecord).CurrentValues.SetValues(creditedDeal);
            ApiAudit.Add(db, context.User, "brokerDeal.creditedByClaim", nameof(BrokerVehicleDeal), request.VehicleId);
            dealRecord = creditedDeal;
        }

        var appUser = await userManager.FindByIdAsync(actorUserId);
        var claim = new BrokerCommission
        {
            VehicleId = vehicle.Id,
            BrokerUserId = actorUserId,
            BrokerName = string.IsNullOrWhiteSpace(appUser?.DisplayName) ? AuditTrail.ActorFrom(context.User) : appUser.DisplayName.Trim(),
            BrokerGrade = appUser?.BrokerGrade,
            Amount = request.Amount,
            DeliveryDate = request.DeliveryDate,
            BasePriceSnapshot = vehicle.SellingPrice,
            ActualPriceSnapshot = actualPrice!.Amount,
            ClaimStatus = BrokerCommissionClaimStatus.PendingApproval,
            IsPaid = false,
            Cp58Required = false,
            Cp58Prepared = false
        };
        db.BrokerCommissions.Add(claim);
        ApiAudit.Add(db, context.User, "brokerCommission.claimSubmitted", nameof(BrokerCommission), claim.Id);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Results.Created($"/api/sales/commission-claims/{claim.Id}", new SalesCommissionClaimResponse(
            claim.Id, claim.VehicleId, claim.BrokerUserId, claim.BrokerName, vehicle.PlateNumber,
            $"{vehicle.Make} {vehicle.Model} {vehicle.Year}".Trim(), claim.DeliveryDate!.Value, dealRecord?.DealDate,
            claim.BasePriceSnapshot, claim.ActualPriceSnapshot, claim.Amount, claim.ApprovalStatus!,
            claim.ApprovedBy, claim.ApprovedAt, claim.PaidBy, claim.PaidAt, claim.BrokerGrade, claim.CommissionEstimate));
    }
    catch (DbUpdateException exception) when (FinanceApi.IsUniqueViolation(exception, "UX_BrokerCommissions_NewClaimVehicle"))
    {
        return Results.Conflict(new ApiError("A commission claim already exists for this vehicle."));
    }
}).RequireAuthorization("Sales");

backOffice.MapGet("/broker-commissions", async (AppDbContext db, CancellationToken cancellationToken) =>
{
    var commissions = await db.BrokerCommissions.AsNoTracking().OrderBy(commission => commission.BrokerName).ToListAsync(cancellationToken);
    var vehicleIds = commissions.Select(commission => commission.VehicleId).Distinct().ToArray();
    var dealRecords = await db.BrokerVehicleDeals.AsNoTracking()
        .Where(deal => vehicleIds.Contains(deal.VehicleId))
        .ToDictionaryAsync(deal => deal.VehicleId, cancellationToken);
    return Results.Ok(commissions.Select(commission => commission with
    {
        DealDate = dealRecords.GetValueOrDefault(commission.VehicleId)?.DealDate
    }));
}).RequireAuthorization("Finance");
backOffice.MapPost("/broker-commissions", () => Results.Conflict(new ApiError("New broker commission rows must use the sales commission-claim workflow."))).RequireAuthorization("Finance");
backOffice.MapPost("/broker-commissions/{id:guid}/approve", async (Guid id, AppDbContext db, HttpContext context, CancellationToken cancellationToken) =>
{
    var claim = await db.BrokerCommissions.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
    if (claim is null) return Results.NotFound();
    if (!BrokerCommissionClaimRules.IsNewClaim(claim)) return Results.Conflict(new ApiError("Legacy broker commission rows cannot be approved retroactively."));
    if (claim.ClaimStatus is BrokerCommissionClaimStatus.Approved or BrokerCommissionClaimStatus.Paid)
        return Results.Ok(await BrokerCommissionResponseRules.WithDealDateAsync(db, claim, cancellationToken));
    if (claim.ClaimStatus != BrokerCommissionClaimStatus.PendingApproval) return Results.Conflict(new ApiError("Only pending commission claims can be approved."));

    var actorUserId = StaffIdentity.CurrentUserId(context);
    var approvedAt = DateTime.UtcNow;
    await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
    var changed = await db.BrokerCommissions
        .Where(item => item.Id == id && item.ClaimStatus == BrokerCommissionClaimStatus.PendingApproval)
        .ExecuteUpdateAsync(update => update
            .SetProperty(item => item.ClaimStatus, BrokerCommissionClaimStatus.Approved)
            .SetProperty(item => item.ApprovedByUserId, actorUserId)
            .SetProperty(item => item.ApprovedAt, approvedAt), cancellationToken);
    if (changed == 0) return Results.Conflict(new ApiError("The commission claim changed before approval; reload and try again."));
    ApiAudit.Add(db, context.User, "brokerCommission.claimApproved", nameof(BrokerCommission), id);
    await db.SaveChangesAsync(cancellationToken);
    await transaction.CommitAsync(cancellationToken);
    var updated = await db.BrokerCommissions.AsNoTracking().SingleAsync(item => item.Id == id, cancellationToken);
    return Results.Ok(await BrokerCommissionResponseRules.WithDealDateAsync(db, updated, cancellationToken));
}).RequireAuthorization("BossAdmin");

backOffice.MapPost("/broker-commissions/{id:guid}/pay", async (Guid id, AppDbContext db, HttpContext context, CancellationToken cancellationToken) =>
{
    var claim = await db.BrokerCommissions.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
    if (claim is null) return Results.NotFound();
    if (!BrokerCommissionClaimRules.IsNewClaim(claim)) return Results.Conflict(new ApiError("Legacy broker commission rows must retain their historical payment state."));
    if (claim.ClaimStatus == BrokerCommissionClaimStatus.Paid || claim.IsPaid)
        return Results.Ok(await BrokerCommissionResponseRules.WithDealDateAsync(db, claim, cancellationToken));
    if (claim.ClaimStatus != BrokerCommissionClaimStatus.Approved) return Results.Conflict(new ApiError("Only approved commission claims can be paid."));

    var actorUserId = StaffIdentity.CurrentUserId(context);
    var paidAt = DateTime.UtcNow;
    await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
    var changed = await db.BrokerCommissions
        .Where(item => item.Id == id && item.ClaimStatus == BrokerCommissionClaimStatus.Approved && !item.IsPaid)
        .ExecuteUpdateAsync(update => update
            .SetProperty(item => item.ClaimStatus, BrokerCommissionClaimStatus.Paid)
            .SetProperty(item => item.IsPaid, true)
            .SetProperty(item => item.PaidByUserId, actorUserId)
            .SetProperty(item => item.PaidAt, paidAt), cancellationToken);
    if (changed == 0) return Results.Conflict(new ApiError("The commission claim changed before payment; reload and try again."));
    ApiAudit.Add(db, context.User, "brokerCommission.claimPaid", nameof(BrokerCommission), id);
    await db.SaveChangesAsync(cancellationToken);
    await transaction.CommitAsync(cancellationToken);
    var updated = await db.BrokerCommissions.AsNoTracking().SingleAsync(item => item.Id == id, cancellationToken);
    return Results.Ok(await BrokerCommissionResponseRules.WithDealDateAsync(db, updated, cancellationToken));
}).RequireAuthorization("Finance");

backOffice.MapPut("/broker-commissions/{id:guid}/metadata", async (Guid id, BrokerCommissionMetadataUpdateRequest request, AppDbContext db, HttpContext context, CancellationToken cancellationToken) =>
{
    var existing = await db.BrokerCommissions.FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
    if (existing is null) return Results.NotFound();
    if (request.Cp58Prepared && !request.Cp58Required)
        return Results.BadRequest(new ApiError("CP58 cannot be marked prepared unless CP58 is required."));
    var updated = existing with
    {
        DueDate = request.DueDate,
        Cp58Required = request.Cp58Required,
        Cp58Prepared = request.Cp58Prepared
    };
    db.Entry(existing).CurrentValues.SetValues(updated);
    ApiAudit.Add(db, context.User, "brokerCommission.metadataUpdated", nameof(BrokerCommission), id);
    await db.SaveChangesAsync(cancellationToken);
    return Results.Ok(await BrokerCommissionResponseRules.WithDealDateAsync(db, updated, cancellationToken));
}).RequireAuthorization("Finance");

backOffice.MapPut("/broker-commissions/{id:guid}", async (Guid id, BrokerCommission commission, AppDbContext db, HttpContext context, CancellationToken cancellationToken) =>
{
    if (id != commission.Id) return Results.BadRequest(ApiErrors.RouteIdMismatch("broker commission"));
    var existing = await db.BrokerCommissions.FirstOrDefaultAsync(item => item.Id == id);
    if (existing is null) return Results.NotFound();
    if (existing.BrokerUserId is not null || existing.ClaimStatus is not null) return Results.Conflict(new ApiError("Commission claims must be changed through their workflow routes."));
    await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
    if (existing.VehicleId != commission.VehicleId)
    {
        await FinanceApi.LockVehicleAsync(db, commission.VehicleId);
        if (await db.BrokerCommissions.AnyAsync(row => row.VehicleId == commission.VehicleId && row.ClaimStatus != null, cancellationToken))
            return Results.Conflict(new ApiError("This vehicle already has a commission claim."));
    }
    var legacyUpdate = existing with
    {
        VehicleId = commission.VehicleId,
        BrokerName = commission.BrokerName,
        Amount = commission.Amount,
        DueDate = commission.DueDate,
        IsPaid = commission.IsPaid,
        Cp58Required = commission.Cp58Required,
        Cp58Prepared = commission.Cp58Prepared
    };
    var validation = FinanceRules.ValidateBrokerCommission(legacyUpdate, await db.Vehicles.AsNoTracking().ToListAsync());
    if (!validation.IsValid) return Results.BadRequest(validation);
    db.Entry(existing).CurrentValues.SetValues(legacyUpdate);
    ApiAudit.Add(db, context.User, "brokerCommission.updated", nameof(BrokerCommission), legacyUpdate.Id);
    await db.SaveChangesAsync();
    await transaction.CommitAsync(cancellationToken);
    return Results.Ok(await BrokerCommissionResponseRules.WithDealDateAsync(db, legacyUpdate, cancellationToken));
}).RequireAuthorization("Finance");

backOffice.MapGet("/debt-recoveries", async (AppDbContext db, CancellationToken cancellationToken) =>
    await DebtRecoveryReminderQuery.LoadCasesAsync(db, cancellationToken)).RequireAuthorization("Finance");
backOffice.MapGet("/settings/debt-recovery-reminder-schedule", async (AppDbContext db, HttpContext context, CancellationToken ct) =>
{
    context.Response.Headers.CacheControl = "no-store";
    return Results.Ok(await DebtRecoveryReminderScheduleStore.ReadAsync(db, ct));
}).RequireAuthorization("BossAdmin");
backOffice.MapPut("/settings/debt-recovery-reminder-schedule", async (DebtRecoveryReminderScheduleInput request,
    AppDbContext db, HttpContext context, CancellationToken ct) =>
{
    context.Response.Headers.CacheControl = "no-store";
    var saved = await DebtRecoveryReminderScheduleStore.UpdateAsync(db, request,
        AuditTrail.ActorFrom(context.User), DateTimeOffset.UtcNow, ct);
    return saved is null
        ? Results.BadRequest(new ApiError("Choose a day from 1 to 31 and a valid Malaysia time."))
        : Results.Ok(saved);
}).RequireAuthorization("BossAdmin");
backOffice.MapGet("/debt-recoveries/monthly-reminders", async (string? month, AppDbContext db, HttpContext context, CancellationToken cancellationToken) =>
{
    if (!DebtRecoveryReminderQuery.TryParseMonth(month, out var date))
        return Results.BadRequest(new ApiError("Month must use YYYY-MM."));

    var now = DateTimeOffset.UtcNow;
    var schedule = await DebtRecoveryReminderScheduleStore.ForMonthAsync(db, date, cancellationToken);
    var reminderDate = DebtRecoveryReminderScheduleStore.DueDate(schedule, date);
    var availability = DebtRecoveryReminderQuery.Availability(reminderDate, now);
    var reminders = await DebtRecoveryReminderQuery.LoadAsync(db, date, now, cancellationToken, schedule: schedule);
    context.Response.Headers.CacheControl = "no-store";
    return Results.Ok(new { availability, reminders, reminderDate, localMinuteOfDay = schedule.LocalMinuteOfDay });
}).RequireAuthorization("DebtRecoveryReminderRead");

backOffice.MapPost("/debt-recoveries", async (DebtRecoveryCase debt, AppDbContext db, HttpContext context, CancellationToken cancellationToken) =>
{
    if (debt.PaymentRecordId.HasValue) debt = debt with { BalanceAmount = 0 };
    var validation = FinanceRules.ValidateDebtRecovery(
        debt,
        await db.Vehicles.AsNoTracking().Where(vehicle => vehicle.Id == debt.VehicleId).ToListAsync(cancellationToken),
        await db.Customers.AsNoTracking().Where(customer => customer.Id == debt.CustomerId).ToListAsync(cancellationToken));
    if (!validation.IsValid) return Results.BadRequest(validation);
    if (await DebtRecoveryReminderQuery.ValidateLinkAsync(db, debt, cancellationToken) is { } linkError)
        return Results.BadRequest(new ValidationResult([linkError]));

    db.DebtRecoveryCases.Add(debt);
    ApiAudit.Add(db, context.User, "debtRecovery.created", nameof(DebtRecoveryCase), debt.Id);
    try
    {
        await db.SaveChangesAsync(cancellationToken);
    }
    catch (DbUpdateException exception) when (FinanceApi.IsUniqueViolation(exception, DebtRecoveryReminderQuery.ReceivableLinkIndex))
    {
        return Results.Conflict(new ApiError("This receivable is already linked to a debt recovery case."));
    }
    var saved = (await DebtRecoveryReminderQuery.LoadCasesAsync(db, cancellationToken, debt.Id)).Single();
    return Results.Created($"/api/debt-recoveries/{debt.Id}", saved);
}).RequireAuthorization("Finance");
backOffice.MapPut("/debt-recoveries/{id:guid}", async (Guid id, DebtRecoveryCase debt, bool? unlinkPaymentRecord, AppDbContext db, HttpContext context, CancellationToken cancellationToken) =>
{
    if (id != debt.Id) return Results.BadRequest(ApiErrors.RouteIdMismatch("debt recovery"));
    if (unlinkPaymentRecord == true && debt.PaymentRecordId.HasValue)
        return Results.BadRequest(new ApiError("To remove the link, omit paymentRecordId and enter the reviewed manual balance."));

    await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
    var existing = await db.DebtRecoveryCases.FromSqlInterpolated($"SELECT * FROM \"DebtRecoveryCases\" WHERE \"Id\" = {id} FOR UPDATE")
        .SingleOrDefaultAsync(cancellationToken);
    if (existing is null) return Results.NotFound();

    var paymentRecordId = unlinkPaymentRecord == true ? null : debt.PaymentRecordId ?? existing.PaymentRecordId;
    debt = debt with
    {
        PaymentRecordId = paymentRecordId,
        BalanceAmount = paymentRecordId.HasValue ? existing.BalanceAmount : debt.BalanceAmount
    };
    var validation = FinanceRules.ValidateDebtRecovery(
        debt,
        await db.Vehicles.AsNoTracking().Where(vehicle => vehicle.Id == debt.VehicleId).ToListAsync(cancellationToken),
        await db.Customers.AsNoTracking().Where(customer => customer.Id == debt.CustomerId).ToListAsync(cancellationToken));
    if (!validation.IsValid) return Results.BadRequest(validation);
    if (await DebtRecoveryReminderQuery.ValidateLinkAsync(db, debt, cancellationToken) is { } linkError)
        return Results.BadRequest(new ValidationResult([linkError]));

    db.Entry(existing).CurrentValues.SetValues(debt);
    ApiAudit.Add(db, context.User, "debtRecovery.updated", nameof(DebtRecoveryCase), debt.Id);
    try
    {
        await db.SaveChangesAsync(cancellationToken);
    }
    catch (DbUpdateException exception) when (FinanceApi.IsUniqueViolation(exception, DebtRecoveryReminderQuery.ReceivableLinkIndex))
    {
        return Results.Conflict(new ApiError("This receivable is already linked to a debt recovery case."));
    }
    var saved = (await DebtRecoveryReminderQuery.LoadCasesAsync(db, cancellationToken, debt.Id)).Single();
    await transaction.CommitAsync(cancellationToken);
    return Results.Ok(saved);
}).RequireAuthorization("Finance");

backOffice.MapGet("/payment-vouchers", async (AppDbContext db) => await db.PaymentVouchers.AsNoTracking().OrderByDescending(voucher => voucher.IssuedDate).ToListAsync()).RequireAuthorization("Finance");
backOffice.MapPost("/payment-vouchers", async (PaymentVoucher voucher, AppDbContext db, HttpContext context) =>
{
    voucher = voucher with
    {
        Status = PaymentVoucherStatus.Pending,
        CreatedBy = StaffIdentity.CurrentUserId(context),
        CreatedAt = DateTime.UtcNow,
        ApprovedBy = null,
        ApprovedAt = null,
        PaidBy = null,
        PaidAt = null,
        PaymentEvidenceReference = null,
        SellerClassificationReason = null,
        SellerClassifiedBy = null,
        SellerClassifiedAt = null
    };
    var validation = FinanceRules.ValidatePaymentVoucher(voucher, await db.Vehicles.AsNoTracking().ToListAsync());
    if (!validation.IsValid) return Results.BadRequest(validation);
    await using var transaction = await DeliveryConcurrencyLock.BeginVehiclesAsync(db, [voucher.VehicleId]);
    if (!await TradeInCredits.VoucherFitsAsync(db, voucher))
        return Results.Conflict(new ApiError("This seller voucher exceeds the amount remaining after trade-in credits and other vouchers."));
    db.PaymentVouchers.Add(voucher);
    ApiAudit.Add(db, context.User, "paymentVoucher.created", nameof(PaymentVoucher), voucher.Id);
    await db.SaveChangesAsync();
    await transaction.CommitAsync();
    return Results.Created($"/api/payment-vouchers/{voucher.Id}", voucher);
}).RequireAuthorization("Finance");
backOffice.MapPut("/payment-vouchers/{id:guid}", async (Guid id, PaymentVoucher voucher, AppDbContext db, HttpContext context) =>
{
    if (id != voucher.Id) return Results.BadRequest(ApiErrors.RouteIdMismatch("payment voucher"));
    var existingVehicleId = await db.PaymentVouchers.AsNoTracking().Where(item => item.Id == id).Select(item => (Guid?)item.VehicleId).SingleOrDefaultAsync();
    if (!existingVehicleId.HasValue) return Results.NotFound();
    await using var transaction = await DeliveryConcurrencyLock.BeginVehiclesAsync(db, [existingVehicleId.Value, voucher.VehicleId]);
    var existing = await db.PaymentVouchers.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id);
    if (existing is null) return Results.NotFound();
    if (existing.VehicleId != existingVehicleId.Value) return Results.Conflict(new ApiError("The payment voucher vehicle changed. Refresh before editing."));
    if (existing.Status != PaymentVoucherStatus.Pending) return Results.Conflict(new ApiError("Only pending payment vouchers can be edited."));
    voucher = voucher with
    {
        Status = PaymentVoucherStatus.Pending,
        PaysVehicleSeller = voucher.PaysVehicleSeller ?? existing.PaysVehicleSeller,
        SellerClassificationReason = existing.SellerClassificationReason,
        SellerClassifiedBy = existing.SellerClassifiedBy,
        SellerClassifiedAt = existing.SellerClassifiedAt,
        CreatedBy = existing.CreatedBy,
        CreatedAt = existing.CreatedAt,
        ApprovedBy = null,
        ApprovedAt = null,
        PaidBy = null,
        PaidAt = null,
        PaymentEvidenceReference = null
    };
    var validation = FinanceRules.ValidatePaymentVoucher(voucher, await db.Vehicles.AsNoTracking().ToListAsync());
    if (!validation.IsValid) return Results.BadRequest(validation);
    if (!await TradeInCredits.VoucherFitsAsync(db, voucher, id))
        return Results.Conflict(new ApiError("This seller voucher exceeds the amount remaining after trade-in credits and other vouchers."));
    db.PaymentVouchers.Update(voucher);
    ApiAudit.Add(db, context.User, "paymentVoucher.updated", nameof(PaymentVoucher), voucher.Id);
    if (voucher.PaysVehicleSeller != existing.PaysVehicleSeller)
        ApiAudit.Add(db, context.User, "paymentVoucher.sellerClassificationUpdated", nameof(PaymentVoucher), voucher.Id);
    await db.SaveChangesAsync();
    await transaction.CommitAsync();
    return Results.Ok(voucher);
}).RequireAuthorization("Finance");
backOffice.MapPost("/payment-vouchers/{id:guid}/approve", async (Guid id, AppDbContext db, HttpContext context) =>
{
    var vehicleId = await db.PaymentVouchers.AsNoTracking().Where(item => item.Id == id).Select(item => (Guid?)item.VehicleId).SingleOrDefaultAsync();
    if (!vehicleId.HasValue) return Results.NotFound();
    await using var transaction = await DeliveryConcurrencyLock.BeginVehiclesAsync(db, [vehicleId.Value]);
    var voucher = await db.PaymentVouchers.FirstOrDefaultAsync(item => item.Id == id);
    if (voucher is null) return Results.NotFound();
    if (voucher.VehicleId != vehicleId.Value) return Results.Conflict(new ApiError("The payment voucher vehicle changed. Refresh before approving."));
    var actor = StaffIdentity.CurrentUserId(context);
    var validation = PaymentVoucherWorkflowRules.ValidateApproval(voucher, actor);
    if (!validation.IsValid) return Results.Conflict(validation);
    var updated = voucher with { Status = PaymentVoucherStatus.Approved, ApprovedBy = actor, ApprovedAt = DateTime.UtcNow };
    db.Entry(voucher).CurrentValues.SetValues(updated);
    ApiAudit.Add(db, context.User, "paymentVoucher.approved", nameof(PaymentVoucher), id);
    await db.SaveChangesAsync();
    await transaction.CommitAsync();
    return Results.Ok(updated);
}).RequireAuthorization("Finance");
backOffice.MapPost("/payment-vouchers/{id:guid}/mark-paid", async (Guid id, MarkPaymentVoucherPaidRequest request, AppDbContext db, HttpContext context) =>
{
    var vehicleId = await db.PaymentVouchers.AsNoTracking().Where(item => item.Id == id).Select(item => (Guid?)item.VehicleId).SingleOrDefaultAsync();
    if (!vehicleId.HasValue) return Results.NotFound();
    await using var transaction = await DeliveryConcurrencyLock.BeginVehiclesAsync(db, [vehicleId.Value]);
    var voucher = await db.PaymentVouchers.FirstOrDefaultAsync(item => item.Id == id);
    if (voucher is null) return Results.NotFound();
    if (voucher.VehicleId != vehicleId.Value) return Results.Conflict(new ApiError("The payment voucher vehicle changed. Refresh before recording payment."));
    var actor = StaffIdentity.CurrentUserId(context);
    var validation = PaymentVoucherWorkflowRules.ValidatePaid(voucher, actor, request.PaymentEvidenceReference);
    if (!validation.IsValid) return Results.Conflict(validation);
    if (!await TradeInCredits.VoucherFitsAsync(db, voucher, id))
        return Results.Conflict(new ApiError("This seller voucher exceeds the amount remaining after trade-in credits and other vouchers."));
    var updated = voucher with { Status = PaymentVoucherStatus.Paid, PaidBy = actor, PaidAt = DateTime.UtcNow, PaymentEvidenceReference = request.PaymentEvidenceReference.Trim() };
    db.Entry(voucher).CurrentValues.SetValues(updated);
    ApiAudit.Add(db, context.User, "paymentVoucher.paid", nameof(PaymentVoucher), id);
    await db.SaveChangesAsync();
    await transaction.CommitAsync();
    return Results.Ok(updated);
}).RequireAuthorization("Finance");
backOffice.MapPost("/payment-vouchers/{id:guid}/classify-seller-payment", async (Guid id, ClassifyLegacyPaymentVoucherRequest request, AppDbContext db, HttpContext context) =>
{
    var reason = request.Reason?.Trim();
    if (request.PaysVehicleSeller is null || string.IsNullOrEmpty(reason) || reason.Length > 500)
        return Results.BadRequest(new ApiError("Choose a seller-payment classification and enter a reason up to 500 characters."));
    var vehicleId = await db.PaymentVouchers.AsNoTracking().Where(item => item.Id == id).Select(item => (Guid?)item.VehicleId).SingleOrDefaultAsync();
    if (!vehicleId.HasValue) return Results.NotFound();
    await using var transaction = await DeliveryConcurrencyLock.BeginVehiclesAsync(db, [vehicleId.Value]);
    var voucher = await db.PaymentVouchers.SingleOrDefaultAsync(item => item.Id == id);
    if (voucher is null) return Results.NotFound();
    if (voucher.VehicleId != vehicleId.Value || voucher.PaysVehicleSeller.HasValue ||
        voucher.Status is not (PaymentVoucherStatus.Approved or PaymentVoucherStatus.Paid))
        return Results.Conflict(new ApiError("Only unclassified approved or paid historical vouchers can be classified here."));
    var classified = voucher with
    {
        PaysVehicleSeller = request.PaysVehicleSeller.Value,
        SellerClassificationReason = reason,
        SellerClassifiedBy = StaffIdentity.CurrentUserId(context),
        SellerClassifiedAt = DateTime.UtcNow
    };
    if (!await TradeInCredits.VoucherFitsAsync(db, classified, id))
        return Results.Conflict(new ApiError("The seller voucher exceeds the remaining payable after the existing trade-in credits. Review the payment and allocations before classifying."));
    db.Entry(voucher).CurrentValues.SetValues(classified);
    ApiAudit.Add(db, context.User, "paymentVoucher.legacySellerClassificationRecorded", nameof(PaymentVoucher), id);
    await db.SaveChangesAsync();
    await transaction.CommitAsync();
    return Results.Ok(classified);
}).RequireAuthorization("BossAdmin");
backOffice.MapGet("/payment-vouchers/{id:guid}/pdf", async (Guid id, AppDbContext db, HttpContext context) =>
{
    var voucher = await db.PaymentVouchers.FirstOrDefaultAsync(item => item.Id == id);
    if (voucher is null) return Results.NotFound();

    var vehicle = await db.Vehicles.AsNoTracking().FirstOrDefaultAsync(item => item.Id == voucher.VehicleId);
    if (vehicle is null) return Results.BadRequest(new ApiError("Payment voucher vehicle is unavailable."));

    var pdf = PaymentVoucherPdfFactory.Create(voucher, vehicle);
    ApiAudit.Add(db, context.User, "paymentVoucher.pdfDownloaded", nameof(PaymentVoucher), voucher.Id);
    await db.SaveChangesAsync();
    return Results.File(pdf.Content, "application/pdf", $"{pdf.VoucherNumber}.pdf");
}).RequireAuthorization("Finance");
backOffice.MapGet("/leads", async (AppDbContext db, HttpContext context, CancellationToken token) =>
{
    var actor = StaffIdentity.CurrentUserId(context);
    var isBoss = context.User.IsInRole("BossAdmin");
    var rows = await db.Leads.AsNoTracking().OrderByDescending(lead => lead.CreatedAt)
        .Select(lead => new
        {
            Lead = lead,
            DealDate = db.BrokerVehicleDeals.Where(deal => deal.VehicleId == lead.VehicleId &&
                (isBoss || (lead.TakenByUserId == actor && deal.BrokerUserId == actor)))
                .Select(deal => (DateOnly?)deal.DealDate).FirstOrDefault()
        }).ToListAsync(token);
    return Results.Ok(rows.Select(row => row.Lead with { DealDate = row.DealDate }));
}).RequireAuthorization("Sales");
backOffice.MapPost("/leads/{id:guid}/vehicle/{vehicleId:guid}", async (Guid id, Guid vehicleId, AppDbContext db, HttpContext context) =>
{
    var userId = StaffIdentity.CurrentUserId(context);
    var isAdmin = context.User.IsInRole("BossAdmin");
    await using var transaction = await db.Database.BeginTransactionAsync();
    var linked = await db.Leads.Where(lead => lead.Id == id && lead.BudgetSearchDate != null &&
            lead.VehicleId == Guid.Empty && lead.Status == LeadStatus.Contacted &&
            (isAdmin || lead.TakenByUserId == userId) &&
            db.Vehicles.Any(vehicle => vehicle.Id == vehicleId && vehicle.BossConfirmed && vehicle.IsPublic && vehicle.Status == VehicleStatus.Available))
        .ExecuteUpdateAsync(update => update.SetProperty(lead => lead.VehicleId, vehicleId));
    if (linked == 0) return Results.Conflict(new { message = "The lead or vehicle is no longer eligible for linking." });

    ApiAudit.Add(db, context.User, "lead.vehicleLinked", nameof(Lead), id);
    await db.SaveChangesAsync();
    var lead = await db.Leads.AsNoTracking().SingleAsync(lead => lead.Id == id);
    await transaction.CommitAsync();
    return Results.Ok(lead);
}).RequireAuthorization("Sales");
backOffice.MapPut("/leads/{id:guid}", async (Guid id, Lead lead, AppDbContext db, HttpContext context, UserManager<AppUser> userManager) =>
{
    if (id != lead.Id) return Results.BadRequest(ApiErrors.RouteIdMismatch("lead"));
    var existingLead = await db.Leads.FirstOrDefaultAsync(item => item.Id == id);
    if (existingLead is null) return Results.NotFound();
    var currentUserId = StaffIdentity.CurrentUserId(context);
    var ownershipValidation = LeadRules.ValidateStatusOwner(existingLead, lead, currentUserId, context.User.IsInRole("BossAdmin"));
    if (!ownershipValidation.IsValid) return Results.BadRequest(ownershipValidation);
    var currentUser = string.IsNullOrWhiteSpace(currentUserId) ? null : await userManager.FindByIdAsync(currentUserId);
    var currentUserName = string.IsNullOrWhiteSpace(currentUser?.DisplayName) ? AuditTrail.ActorFrom(context.User) : currentUser.DisplayName;
    var updatedLead = LeadRules.ApplyBackOfficeUpdate(existingLead, lead, currentUserId, currentUserName, DateTime.UtcNow);
    await using var transaction = updatedLead.Status == LeadStatus.Closed && updatedLead.ClosureOutcome == LeadClosureOutcome.Sold
        ? await DeliveryConcurrencyLock.BeginVehiclesAsync(db, [updatedLead.VehicleId])
        : null;
    var validation = LeadRules.ValidateBackOfficeLead(
        updatedLead,
        await db.Vehicles.AsNoTracking().ToListAsync(),
        await db.Customers.AsNoTracking().ToListAsync());
    if (!validation.IsValid) return Results.BadRequest(validation);
    if (updatedLead.Status == LeadStatus.Closed && updatedLead.ClosureOutcome == LeadClosureOutcome.Sold)
    {
        if (string.IsNullOrWhiteSpace(updatedLead.TakenByUserId))
        {
            return Results.BadRequest(new ValidationResult([new ValidationError("lead_sales_agent_required", "Assign the lead to a sales agent before recording a sale.")]));
        }
        var vehicle = await FinanceApi.LockVehicleAsync(db, updatedLead.VehicleId);
        if (vehicle is null) return Results.BadRequest(new ValidationResult([new ValidationError("vehicle_not_found", "Sold lead must be linked to an existing vehicle.")]));
        if (!string.IsNullOrWhiteSpace(vehicle.SalesAgentUserId) && !string.Equals(vehicle.SalesAgentUserId, updatedLead.TakenByUserId, StringComparison.Ordinal))
        {
            return Results.Conflict(new ValidationResult([new ValidationError("vehicle_sales_agent_conflict", "This vehicle is already attributed to another sales agent.")]));
        }
        var attributed = vehicle with
        {
            SalesAgentUserId = vehicle.SalesAgentUserId ?? updatedLead.TakenByUserId,
            SalesAgentName = vehicle.SalesAgentName ?? updatedLead.TakenByName ?? currentUserName
        };
        db.Entry(vehicle).CurrentValues.SetValues(attributed);
        var alreadySold = existingLead.Status == LeadStatus.Closed && existingLead.ClosureOutcome == LeadClosureOutcome.Sold;
        var dateError = await BrokerDealDates.RecordAsync(db, context, attributed, lead.DealDate, closingLead: true, requireDate: !alreadySold);
        if (dateError is not null) return dateError;
        ApiAudit.Add(db, context.User, "vehicle.salesAgentAttributed", nameof(Vehicle), vehicle.Id);
    }
    db.Entry(existingLead).CurrentValues.SetValues(updatedLead);
    ApiAudit.Add(db, context.User, "lead.updated", nameof(Lead), updatedLead.Id);
    await db.SaveChangesAsync();
    if (transaction is not null) await transaction.CommitAsync();
    return Results.Ok(updatedLead);
}).RequireAuthorization("Sales");
backOffice.MapPut("/sales/workboard/{vehicleId:guid}/actual-selling-price", async (Guid vehicleId, BrokerDealPriceRequest request, AppDbContext db, HttpContext context, CancellationToken cancellationToken) =>
{
    var actorUserId = StaffIdentity.CurrentUserId(context);
    await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
    var vehicle = await FinanceApi.LockVehicleAsync(db, vehicleId);
    if (vehicle is null) return Results.NotFound();
    if (!BrokerDealPriceRules.CanUpdate(vehicle, context.User, actorUserId)) return Results.Forbid();
    var validationError = BrokerDealPriceRules.Validate(request);
    if (validationError is not null) return Results.BadRequest(new ApiError(validationError));
    var dateError = await BrokerDealDates.RecordAsync(db, context, vehicle, request.DealDate, closingLead: false);
    if (dateError is not null) return dateError;

    var existing = await db.BrokerDealPrices.FirstOrDefaultAsync(item => item.VehicleId == vehicleId, cancellationToken);
    var brokerName = AuditTrail.ActorFrom(context.User);
    var updated = existing is null
        ? new BrokerDealPrice { VehicleId = vehicleId, Amount = request.Amount, BrokerUserId = actorUserId, BrokerName = brokerName, UpdatedAt = DateTime.UtcNow }
        : existing with { Amount = request.Amount, BrokerUserId = actorUserId, BrokerName = brokerName, UpdatedAt = DateTime.UtcNow };
    if (existing is null) db.BrokerDealPrices.Add(updated);
    else db.Entry(existing).CurrentValues.SetValues(updated);
    ApiAudit.Add(db, context.User, "brokerDealPrice.updated", nameof(BrokerDealPrice), updated.Id);
    await db.SaveChangesAsync(cancellationToken);
    await transaction.CommitAsync(cancellationToken);
    return Results.Ok(updated);
}).RequireAuthorization("Sales");

backOffice.MapGet("/sales/workboard", async (string? agentUserId, AppDbContext db, HttpContext context, UserManager<AppUser> userManager) =>
{
    var currentUserId = StaffIdentity.CurrentUserId(context);
    var isBoss = context.User.IsInRole("BossAdmin");
    var salesUsers = await userManager.GetUsersInRoleAsync("Sales");
    var vehicles = await db.Vehicles.AsNoTracking().ToListAsync();
    var leads = await db.Leads.AsNoTracking().ToListAsync();
    var agentOptions = salesUsers
        .Select(user => new SalesAgentOption(user.Id, string.IsNullOrWhiteSpace(user.DisplayName) ? user.Email ?? user.Id : user.DisplayName.Trim()))
        .ToList();
    agentOptions.AddRange(vehicles
        .Where(vehicle => !string.IsNullOrWhiteSpace(vehicle.SalesAgentUserId))
        .Select(vehicle => new SalesAgentOption(vehicle.SalesAgentUserId!, vehicle.SalesAgentName ?? vehicle.SalesAgentUserId!)));
    agentOptions.AddRange(leads
        .Where(lead => !string.IsNullOrWhiteSpace(lead.TakenByUserId))
        .Select(lead => new SalesAgentOption(lead.TakenByUserId!, lead.TakenByName ?? lead.TakenByUserId!)));
    agentOptions = agentOptions.GroupBy(agent => agent.Id).Select(group => group.First()).OrderBy(agent => agent.DisplayName).ToList();
    IReadOnlyCollection<string> selectedAgentIds;
    if (!isBoss)
    {
        selectedAgentIds = [currentUserId];
    }
    else if (!string.IsNullOrWhiteSpace(agentUserId))
    {
        if (!agentOptions.Any(agent => agent.Id == agentUserId))
        {
            return Results.BadRequest(new ValidationResult([new ValidationError("sales_agent_invalid", "Selected sales agent does not exist or is inactive.")]));
        }
        selectedAgentIds = [agentUserId];
    }
    else
    {
        selectedAgentIds = agentOptions.Select(agent => agent.Id).ToArray();
    }

    var payments = await db.PaymentRecords.AsNoTracking().ToListAsync();
    var financeInvoices = await db.FinanceInvoices.AsNoTracking().ToListAsync();
    var collections = await db.CollectionTransactions.AsNoTracking().ToListAsync();
    var brokerDealPrices = await db.BrokerDealPrices.AsNoTracking().ToListAsync();
    return Results.Ok(SalesWorkboardRules.Create(
        selectedAgentIds,
        BusinessClock.Today(),
        vehicles,
        leads,
        await db.LoanApplications.AsNoTracking().ToListAsync(),
        await db.RepairJobs.AsNoTracking().ToListAsync(),
        await db.DeliverySchedules.AsNoTracking().ToListAsync(),
        payments,
        isBoss ? agentOptions : [],
        includeUnassigned: isBoss && string.IsNullOrWhiteSpace(agentUserId),
        brokerDeals: await db.BrokerVehicleDeals.AsNoTracking().ToListAsync(),
        financeInvoices: financeInvoices,
        collections: collections,
        brokerDealPrices: brokerDealPrices));
}).RequireAuthorization("Sales");
backOffice.MapGet("/audit-log", async (string? q, string? actor, string? action, string? entityName, AppDbContext db) =>
{
    var query = db.AuditLogs.AsNoTracking();
    if (!string.IsNullOrWhiteSpace(q))
    {
        var normalizedQuery = q.Trim().ToLowerInvariant();
        query = query.Where(log =>
            log.Actor.ToLower().Contains(normalizedQuery)
            || log.Action.ToLower().Contains(normalizedQuery)
            || log.EntityName.ToLower().Contains(normalizedQuery));
    }

    if (!string.IsNullOrWhiteSpace(actor))
    {
        var normalizedActor = actor.Trim().ToLowerInvariant();
        query = query.Where(log => log.Actor.ToLower().Contains(normalizedActor));
    }

    if (!string.IsNullOrWhiteSpace(action))
    {
        var normalizedAction = action.Trim().ToLowerInvariant();
        query = query.Where(log => log.Action.ToLower().Contains(normalizedAction));
    }

    if (!string.IsNullOrWhiteSpace(entityName))
    {
        var normalizedEntityName = entityName.Trim().ToLowerInvariant();
        query = query.Where(log => log.EntityName.ToLower().Contains(normalizedEntityName));
    }

    return await query.OrderByDescending(log => log.CreatedAt).Take(200).ToListAsync();
}).RequireAuthorization("BossAdmin");

var admin = backOffice.MapGroup("/admin").RequireAuthorization("BossAdmin");
admin.MapGet("/ai-limits/ocr", async (AiUsageQuotaService aiUsageQuota, CancellationToken cancellationToken) =>
    Results.Ok(await aiUsageQuota.GetOcrSnapshotAsync(cancellationToken)));
admin.MapPut("/ai-limits/ocr", async (UpdateAiServiceLimitRequest request, AiUsageQuotaService aiUsageQuota, AppDbContext db, HttpContext context, CancellationToken cancellationToken) =>
{
    var errors = AiUsageLimitRules.Validate(request);
    if (errors.Length > 0) return Results.BadRequest(new { errors });

    var limit = await aiUsageQuota.UpdateOcrLimitAsync(request, AuditTrail.ActorFrom(context.User), cancellationToken);
    ApiAudit.Add(db, context.User, "aiUsageLimit.ocr.updated", nameof(AiServiceLimit), limit.Id);
    await db.SaveChangesAsync(cancellationToken);
    return Results.Ok(await aiUsageQuota.GetOcrSnapshotAsync(cancellationToken));
});
admin.MapGet("/users", async (UserManager<AppUser> userManager) =>
{
    var users = await userManager.Users.AsNoTracking().OrderBy(user => user.Email).ToListAsync();
    var result = new List<StaffUserResponse>(users.Count);
    foreach (var user in users)
    {
        var roles = await userManager.GetRolesAsync(user);
        result.Add(new StaffUserResponse(user.Id, user.Email ?? "", user.DisplayName, roles.Order().ToArray(), user.LockoutEnd is null || user.LockoutEnd <= DateTimeOffset.UtcNow, user.BrokerGrade, user.ScheduleFor(roles.Contains("Sales")), user.CategoryFor(roles.Contains("Sales"))));
    }

    return Results.Ok(result);
});
admin.MapPut("/users/{id}/broker-grade", async (string id, UpdateBrokerGradeRequest request, UserManager<AppUser> userManager, AppDbContext db, HttpContext context, CancellationToken cancellationToken) =>
{
    BrokerGrade? brokerGrade = null;
    if (request.BrokerGrade is not null)
    {
        if (!Enum.TryParse<BrokerGrade>(request.BrokerGrade.Trim(), true, out var parsed) || !Enum.IsDefined(parsed))
            return Results.BadRequest(new ApiError("Broker grade must be Senior, Junior, SuperJunior, or null."));
        brokerGrade = parsed;
    }

    var user = await userManager.FindByIdAsync(id);
    if (user is null) return Results.NotFound();
    if (!await userManager.IsInRoleAsync(user, "Sales"))
        return Results.BadRequest(new ApiError("Broker grade can only be configured for Sales users."));

    await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
    user.BrokerGrade = brokerGrade;
    var targetUserEntityId = Guid.TryParse(user.Id, out var parsedTargetUserId) ? parsedTargetUserId : Guid.Empty;
    ApiAudit.Add(db, context.User, $"staffUser.brokerGradeUpdated targetUserId={user.Id} grade={brokerGrade?.ToString() ?? "null"}", nameof(AppUser), targetUserEntityId);
    await db.SaveChangesAsync(cancellationToken);
    await transaction.CommitAsync(cancellationToken);
    var roles = (await userManager.GetRolesAsync(user)).Order().ToArray();
    return Results.Ok(new StaffUserResponse(user.Id, user.Email ?? "", user.DisplayName, roles, user.LockoutEnd is null || user.LockoutEnd <= DateTimeOffset.UtcNow, user.BrokerGrade, user.ScheduleFor(roles.Contains("Sales")), user.CategoryFor(roles.Contains("Sales"))));
});
admin.MapPost("/users", async (CreateStaffUserRequest request, UserManager<AppUser> userManager, AppDbContext db, HttpContext context) =>
{
    if (!AppUser.ValidSchedule(request.WorkSchedule, request.Role == "Sales")) return Results.BadRequest(new ApiError("Invalid work schedule for this role."));
    if (!AppUser.ValidCategory(request.EmploymentCategory)) return Results.BadRequest(new ApiError("Invalid employment category."));
    var validation = StaffUserRules.ValidateCreate(request, SeedData.Roles);
    if (!validation.IsValid) return Results.BadRequest(validation);

    if (await userManager.FindByEmailAsync(request.Email) is not null)
    {
        return Results.BadRequest(new { message = "Email is already used by another staff user." });
    }

    var user = new AppUser
    {
        UserName = request.Email,
        Email = request.Email,
        DisplayName = request.DisplayName,
        WorkSchedule = request.WorkSchedule,
        EmploymentCategory = request.EmploymentCategory,
        LockoutEnabled = true
    };
    var createResult = await userManager.CreateAsync(user, request.Password);
    if (!createResult.Succeeded)
    {
        return Results.BadRequest(new { message = string.Join(" ", createResult.Errors.Select(error => error.Description)) });
    }

    var roleResult = await userManager.AddToRoleAsync(user, request.Role);
    if (!roleResult.Succeeded)
    {
        return Results.BadRequest(new { message = string.Join(" ", roleResult.Errors.Select(error => error.Description)) });
    }

    ApiAudit.Add(db, context.User, "staffUser.created", nameof(AppUser), Guid.NewGuid());
    await db.SaveChangesAsync();
    return Results.Created($"/api/admin/users/{user.Id}", new StaffUserResponse(user.Id, user.Email ?? "", user.DisplayName, [request.Role], true, null, user.ScheduleFor(request.Role == "Sales"), user.CategoryFor(request.Role == "Sales")));
});
admin.MapPut("/users/{id}", async (string id, UpdateStaffUserRequest request, UserManager<AppUser> userManager, AppDbContext db, HttpContext context) =>
{
    var validation = StaffUserRules.ValidateUpdate(request);
    if (!validation.IsValid) return Results.BadRequest(validation);

    var user = await userManager.FindByIdAsync(id);
    if (user is null)
    {
        return Results.NotFound();
    }

    var broker = await userManager.IsInRoleAsync(user, "Sales");
    if (!AppUser.ValidSchedule(request.WorkSchedule, broker)) return Results.BadRequest(new ApiError("Invalid work schedule for this role."));
    if (!AppUser.ValidCategory(request.EmploymentCategory)) return Results.BadRequest(new ApiError("Invalid employment category."));
    if (request.EmploymentCategory is not null) user.EmploymentCategory = request.EmploymentCategory;
    var previousSchedule = user.ScheduleFor(broker);
    if (request.WorkSchedule is not null) WeeklyHours.SetSchedule(user, previousSchedule, request.WorkSchedule, HrBusinessClock.Today());
    user.DisplayName = request.DisplayName.Trim();
    var updateResult = await userManager.UpdateAsync(user);
    if (!updateResult.Succeeded)
    {
        return Results.BadRequest(new { message = string.Join(" ", updateResult.Errors.Select(error => error.Description)) });
    }

    var roles = (await userManager.GetRolesAsync(user)).Order().ToArray();
    ApiAudit.Add(db, context.User, $"staffUser.updated user={user.Id} schedule={previousSchedule}->{user.ScheduleFor(broker)}", nameof(AppUser), Guid.NewGuid());
    await db.SaveChangesAsync();
    return Results.Ok(new StaffUserResponse(user.Id, user.Email ?? "", user.DisplayName, roles, user.LockoutEnd is null || user.LockoutEnd <= DateTimeOffset.UtcNow, user.BrokerGrade, user.ScheduleFor(roles.Contains("Sales")), user.CategoryFor(roles.Contains("Sales"))));
});
admin.MapPut("/users/{id}/password", async (string id, ResetStaffPasswordRequest request, UserManager<AppUser> userManager, AppDbContext db, HttpContext context) =>
{
    var validation = StaffUserRules.ValidatePasswordReset(request);
    if (!validation.IsValid) return Results.BadRequest(validation);

    var user = await userManager.FindByIdAsync(id);
    if (user is null)
    {
        return Results.NotFound();
    }

    var resetToken = await userManager.GeneratePasswordResetTokenAsync(user);
    var resetResult = await userManager.ResetPasswordAsync(user, resetToken, request.Password.Trim());
    if (!resetResult.Succeeded)
    {
        return Results.BadRequest(new { message = string.Join(" ", resetResult.Errors.Select(error => error.Description)) });
    }

    var roles = (await userManager.GetRolesAsync(user)).Order().ToArray();
    ApiAudit.Add(db, context.User, "staffUser.passwordReset", nameof(AppUser), Guid.NewGuid());
    await db.SaveChangesAsync();
    return Results.Ok(new StaffUserResponse(user.Id, user.Email ?? "", user.DisplayName, roles, user.LockoutEnd is null || user.LockoutEnd <= DateTimeOffset.UtcNow, user.BrokerGrade, user.ScheduleFor(roles.Contains("Sales")), user.CategoryFor(roles.Contains("Sales"))));
});
admin.MapPut("/users/{id}/status", async (string id, UpdateStaffUserStatusRequest request, UserManager<AppUser> userManager, AppDbContext db, HttpContext context) =>
{
    var user = await userManager.FindByIdAsync(id);
    if (user is null)
    {
        return Results.NotFound();
    }

    if (!request.IsActive && user.Id == userManager.GetUserId(context.User))
    {
        return Results.BadRequest(new { message = "Cannot disable the current admin session." });
    }

    user.LockoutEnabled = true;
    user.LockoutEnd = request.IsActive ? null : DateTimeOffset.MaxValue;
    var updateResult = await userManager.UpdateAsync(user);
    if (!updateResult.Succeeded)
    {
        return Results.BadRequest(new { message = string.Join(" ", updateResult.Errors.Select(error => error.Description)) });
    }

    var stampResult = await userManager.UpdateSecurityStampAsync(user);
    if (!stampResult.Succeeded)
    {
        return Results.BadRequest(new { message = string.Join(" ", stampResult.Errors.Select(error => error.Description)) });
    }

    var roles = (await userManager.GetRolesAsync(user)).Order().ToArray();
    ApiAudit.Add(db, context.User, request.IsActive ? "staffUser.enabled" : "staffUser.disabled", nameof(AppUser), Guid.NewGuid());
    await db.SaveChangesAsync();
    return Results.Ok(new StaffUserResponse(user.Id, user.Email ?? "", user.DisplayName, roles, user.LockoutEnd is null || user.LockoutEnd <= DateTimeOffset.UtcNow, user.BrokerGrade, user.ScheduleFor(roles.Contains("Sales")), user.CategoryFor(roles.Contains("Sales"))));
});
admin.MapPut("/users/{id}/roles", async (string id, UpdateStaffUserRolesRequest request, UserManager<AppUser> userManager, AppDbContext db, HttpContext context) =>
{
    var validation = StaffUserRules.ValidateRoleUpdate(request, SeedData.Roles);
    if (!validation.IsValid) return Results.BadRequest(validation);

    var user = await userManager.FindByIdAsync(id);
    if (user is null)
    {
        return Results.NotFound();
    }

    var currentRoles = (await userManager.GetRolesAsync(user)).Order().ToArray();
    await using var transaction = await db.Database.BeginTransactionAsync();
    if (currentRoles.Contains("Sales") != request.Roles.Contains("Sales"))
    {
        var previous = user.ScheduleFor(currentRoles.Contains("Sales"));
        WeeklyHours.SetSchedule(user, previous, user.ScheduleFor(request.Roles.Contains("Sales")), HrBusinessClock.Today());
    }
    var removeResult = await userManager.RemoveFromRolesAsync(user, currentRoles);
    if (!removeResult.Succeeded)
    {
        return Results.BadRequest(new { message = string.Join(" ", removeResult.Errors.Select(error => error.Description)) });
    }

    var roles = request.Roles.Distinct().Order().ToArray();
    var addResult = await userManager.AddToRolesAsync(user, roles);
    if (!addResult.Succeeded)
    {
        return Results.BadRequest(new { message = string.Join(" ", addResult.Errors.Select(error => error.Description)) });
    }

    if (!currentRoles.SequenceEqual(roles))
    {
        var stampResult = await userManager.UpdateSecurityStampAsync(user);
        if (!stampResult.Succeeded)
            return Results.BadRequest(new { message = string.Join(" ", stampResult.Errors.Select(error => error.Description)) });
    }
    ApiAudit.Add(db, context.User, $"staffUser.rolesUpdated previous={string.Join("|", currentRoles)} new={string.Join("|", roles)}", nameof(AppUser), Guid.NewGuid());
    await db.SaveChangesAsync();
    await transaction.CommitAsync();
    return Results.Ok(new StaffUserResponse(user.Id, user.Email ?? "", user.DisplayName, roles, user.LockoutEnd is null || user.LockoutEnd <= DateTimeOffset.UtcNow, user.BrokerGrade, user.ScheduleFor(roles.Contains("Sales")), user.CategoryFor(roles.Contains("Sales"))));
});

var hr = backOffice.MapGroup("/hr");
// Serialize HR writes so corrections and approvals cannot race payroll submission.
hr.AddEndpointFilter(async (invocation, next) =>
{
    if (HttpMethods.IsGet(invocation.HttpContext.Request.Method)) return await next(invocation);
    var db = invocation.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
    await using var transaction = await db.Database.BeginTransactionAsync();
    if (db.Database.IsNpgsql()) await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(1772026)");
    var result = await next(invocation);
    await transaction.CommitAsync();
    return result;
});
hr.MapLoanCommissionClaims();
hr.MapOfficeAdminDuty();
hr.MapGet("/attendance-minutes", AttendanceMinutes.ReadAsync);
hr.MapPost("/attendance-minutes/{attendanceId:guid}", AttendanceMinutes.ApplyAsync);
hr.MapGet("/staff", async (UserManager<AppUser> userManager, HttpContext context) =>
{
    if (!DepartmentAccess.IsHrManager(context.User)) return Results.Forbid();
    var users = await userManager.Users.AsNoTracking().OrderBy(user => user.DisplayName).ToListAsync();
    var result = new List<StaffUserResponse>();
    foreach (var user in users)
    {
        var roles = await userManager.GetRolesAsync(user);
        result.Add(new StaffUserResponse(user.Id, user.Email ?? "", user.DisplayName, roles.Order().ToArray(), user.LockoutEnd is null || user.LockoutEnd <= DateTimeOffset.UtcNow));
    }

    return Results.Ok(result);
});

hr.MapGet("/attendance", async (AppDbContext db, HttpContext context) =>
{
    var query = db.HrAttendanceRecords.AsNoTracking();
    if (!DepartmentAccess.IsHrManager(context.User))
    {
        var staffUserId = StaffIdentity.CurrentUserId(context);
        query = query.Where(record => record.StaffUserId == staffUserId);
    }

    return Results.Ok(await query
        .OrderByDescending(record => record.AttendanceDate)
        .ThenByDescending(record => record.CheckInAt)
        .ToListAsync());
});

hr.MapGet("/dashboard", async (DateOnly? from, DateOnly? to, AppDbContext db, HttpContext context, UserManager<AppUser> userManager) =>
{
    var today = HrBusinessClock.Today();
    var startDate = from ?? today.AddDays(-29);
    var rangeEndDate = to ?? today;
    if (rangeEndDate < startDate || rangeEndDate > today || rangeEndDate.DayNumber - startDate.DayNumber > 92)
        return Results.BadRequest(new ApiError("Attendance dashboard range must end on or before today and cover no more than 93 days."));

    var endDate = today.AddDays(7);
    var attendanceQuery = db.HrAttendanceRecords.AsNoTracking()
        .Where(record => (record.AttendanceDate >= startDate && record.AttendanceDate <= rangeEndDate) || record.AttendanceDate == today);
    var scheduleQuery = db.HrWorkSchedules.AsNoTracking()
        .Where(schedule => (schedule.AttendanceDate >= startDate && schedule.AttendanceDate <= rangeEndDate) || schedule.AttendanceDate == today);
    var leaveQuery = db.HrLeaveRequests.AsNoTracking()
        .Where(leave => leave.Status == HrLeaveStatus.Approved
            && ((leave.StartDate <= rangeEndDate && leave.EndDate >= startDate) || (leave.StartDate <= today && leave.EndDate >= today)));
    var tripQuery = db.HrBusinessTrips.AsNoTracking();
    if (!DepartmentAccess.IsHrManager(context.User))
    {
        var staffUserId = StaffIdentity.CurrentUserId(context);
        attendanceQuery = attendanceQuery.Where(record => record.StaffUserId == staffUserId);
        scheduleQuery = scheduleQuery.Where(schedule => schedule.StaffUserId == staffUserId);
        leaveQuery = leaveQuery.Where(leave => leave.StaffUserId == staffUserId);
        tripQuery = tripQuery.Where(trip => trip.StaffUserId == staffUserId);
    }

    var attendance = await attendanceQuery.ToListAsync();
    var schedules = await scheduleQuery.ToListAsync();
    await WeeklyHours.ApplyTodayAsync(db, schedules, today,
        DepartmentAccess.IsHrManager(context.User) ? null : StaffIdentity.CurrentUserId(context));
    var approvedLeaves = await leaveQuery.ToListAsync();
    var approvedTrips = await tripQuery
        .Where(trip => trip.Status == HrBusinessTripStatus.Approved
            && ((trip.StartDate <= rangeEndDate && trip.EndDate >= startDate) || (trip.StartDate <= today && trip.EndDate >= today)))
        .ToListAsync();
    var staffIds = attendance.Select(item => item.StaffUserId)
        .Concat(schedules.Select(item => item.StaffUserId))
        .Concat(approvedLeaves.Select(item => item.StaffUserId))
        .Concat(approvedTrips.Select(item => item.StaffUserId))
        .Distinct()
        .ToArray();
    var staffNames = await userManager.Users.AsNoTracking()
        .Where(user => staffIds.Contains(user.Id))
        .ToDictionaryAsync(user => user.Id, user => user.DisplayName);
    var now = DateTime.UtcNow;
    var days = Enumerable.Range(0, rangeEndDate.DayNumber - startDate.DayNumber + 1)
        .Select(offset => HrAttendanceAnalytics.BuildDay(startDate.AddDays(offset), today, now, attendance, schedules, approvedLeaves, approvedTrips, staffNames))
        .ToArray();
    var todayDay = days.FirstOrDefault(day => day.Date == today)
        ?? HrAttendanceAnalytics.BuildDay(today, today, now, attendance, schedules, approvedLeaves, approvedTrips, staffNames);
    var todayAttendance = attendance.Where(record => record.AttendanceDate == today).ToArray();
    var pendingTrips = await tripQuery.CountAsync(trip => trip.Status == HrBusinessTripStatus.Pending);
    var upcomingTrips = await tripQuery.CountAsync(trip => trip.Status == HrBusinessTripStatus.Approved && trip.StartDate <= endDate && trip.EndDate >= today);
    return Results.Ok(new HrAttendanceDashboardSummary(
        today,
        todayDay.CheckedIn,
        todayDay.People.Count(person => person.CheckedOut),
        todayDay.People.Count(person => person.CheckedIn && !person.CheckedOut),
        todayAttendance.Count(record => record.VerificationMethod == HrAttendanceVerificationMethod.OfficeQr),
        todayAttendance.Count(record => record.VerificationMethod is HrAttendanceVerificationMethod.Manual or HrAttendanceVerificationMethod.ManualException),
        todayAttendance.Count(record => record.VerificationMethod == HrAttendanceVerificationMethod.Outstation),
        pendingTrips,
        todayDay.People.Count(person => person.Outstation && person.CheckedIn && !person.CheckedOut),
        upcomingTrips,
        todayDay.FullDayLeave,
        todayDay.Outstation,
        todayDay.ScheduledReview,
        days));
});

hr.MapGet("/availability-calendar", async (DateOnly? from, DateOnly? to, bool? requestDecisions, AppDbContext db, UserManager<AppUser> userManager, HttpContext context) =>
{
    var today = DateOnly.FromDateTime(DateTime.UtcNow);
    var startDate = from ?? today;
    var endDate = to ?? today.AddDays(30);
    if (endDate < startDate || endDate.DayNumber - startDate.DayNumber > 92) return Results.BadRequest(new ApiError("Calendar range must be valid and no longer than 93 days."));

    var isHrManager = DepartmentAccess.IsHrManager(context.User);
    var currentStaffId = StaffIdentity.CurrentUserId(context);
    var staff = await userManager.Users.AsNoTracking().ToDictionaryAsync(user => user.Id, user => user.DisplayName);
    var showDecisions = requestDecisions == true;
    var leaves = await db.HrLeaveRequests.AsNoTracking()
        .Where(leave => leave.StartDate <= endDate && leave.EndDate >= startDate &&
            (leave.Status == HrLeaveStatus.Approved ||
             (showDecisions && leave.Status == HrLeaveStatus.Rejected && (isHrManager || leave.StaffUserId == currentStaffId))))
        .ToListAsync();
    var trips = await db.HrBusinessTrips.AsNoTracking()
        .Where(trip => trip.StartDate <= endDate && trip.EndDate >= startDate &&
            (trip.Status == HrBusinessTripStatus.Approved ||
             (showDecisions && trip.Status == HrBusinessTripStatus.Rejected && (isHrManager || trip.StaffUserId == currentStaffId))))
        .ToListAsync();
    var result = new List<HrAvailabilityCalendarItem>();

    foreach (var leave in leaves)
    {
        var isOwner = isHrManager || leave.StaffUserId == currentStaffId;
        result.Add(new HrAvailabilityCalendarItem(
            leave.StaffUserId,
            staff.GetValueOrDefault(leave.StaffUserId, "Staff"),
            leave.StartDate,
            leave.EndDate,
            "Leave",
            showDecisions ? leave.Status.ToString() : "Busy",
            null,
            !showDecisions && isOwner ? leave.Reason : null,
            leave.Id, leave.StartSession, leave.EndSession));
    }

    foreach (var trip in trips)
    {
        var isOwner = isHrManager || trip.StaffUserId == currentStaffId;
        result.Add(new HrAvailabilityCalendarItem(
            trip.StaffUserId,
            staff.GetValueOrDefault(trip.StaffUserId, "Staff"),
            trip.StartDate,
            trip.EndDate,
            "Outstation",
            showDecisions ? trip.Status.ToString() : "Busy",
            !showDecisions && isOwner ? trip.Location : null,
            !showDecisions && isOwner ? trip.Purpose : null,
            trip.Id));
    }

    return Results.Ok(result.OrderBy(item => item.StartDate).ThenBy(item => item.StaffDisplayName));
});

hr.MapGet("/reminder-policies", async (AppDbContext db) =>
{
    var existing = await db.HrAttendanceReminderPolicies.AsNoTracking().OrderBy(policy => policy.Type).ToListAsync();
    var configured = existing.ToDictionary(policy => policy.Type);
    return Results.Ok(Enum.GetValues<HrAttendanceReminderType>().Where(type => type != HrAttendanceReminderType.BrokerShiftSwap).Select(type => configured.GetValueOrDefault(type, new HrAttendanceReminderPolicy { Type = type, LeadHours = type == HrAttendanceReminderType.MissingCheckOut ? 10 : 24 })));
});

hr.MapPut("/reminder-policies/{type}", async (HrAttendanceReminderType type, HrAttendanceReminderPolicyRequest request, AppDbContext db, HttpContext context) =>
{
    if (!DepartmentAccess.IsHrManager(context.User)) return Results.Forbid();
    if (!Enum.IsDefined(type) || type == HrAttendanceReminderType.BrokerShiftSwap) return Results.BadRequest(new ApiError("Unknown attendance reminder type."));
    var validation = HrRules.ValidateAttendanceReminderPolicy(request);
    if (!validation.IsValid) return Results.BadRequest(validation);
    var existing = await db.HrAttendanceReminderPolicies.FirstOrDefaultAsync(policy => policy.Type == type);
    var policy = new HrAttendanceReminderPolicy
    {
        Id = existing?.Id ?? Guid.NewGuid(),
        Type = type,
        IsEnabled = request.IsEnabled,
        LeadHours = request.LeadHours,
        UpdatedBy = StaffIdentity.CurrentUserId(context),
        UpdatedAt = DateTime.UtcNow
    };
    if (existing is null) db.HrAttendanceReminderPolicies.Add(policy); else db.Entry(existing).CurrentValues.SetValues(policy);
    ApiAudit.Add(db, context.User, "hr.attendance.reminderPolicy.updated", nameof(HrAttendanceReminderPolicy), policy.Id);
    await db.SaveChangesAsync();
    return Results.Ok(policy);
});

hr.MapGet("/reminders", async (AppDbContext db, HttpContext context) =>
{
    var today = DateOnly.FromDateTime(DateTime.UtcNow);
    var now = DateTime.UtcNow;
    var isHrManager = DepartmentAccess.IsHrManager(context.User);
    var staffUserId = StaffIdentity.CurrentUserId(context);
    var policies = await db.HrAttendanceReminderPolicies.AsNoTracking().ToDictionaryAsync(policy => policy.Type);
    HrAttendanceReminderPolicy Policy(HrAttendanceReminderType type, int defaultLeadHours) => policies.GetValueOrDefault(type) ?? new HrAttendanceReminderPolicy { Type = type, LeadHours = defaultLeadHours };
    var result = new List<HrAttendanceReminderItem>();

    var pendingTrips = db.HrBusinessTrips.AsNoTracking().Where(trip => trip.Status == HrBusinessTripStatus.Pending);
    if (!isHrManager) pendingTrips = pendingTrips.Where(trip => trip.StaffUserId == staffUserId);
    var pendingPolicy = Policy(HrAttendanceReminderType.PendingApproval, 24);
    if (pendingPolicy.IsEnabled)
    {
        await foreach (var trip in pendingTrips.AsAsyncEnumerable()) result.Add(new HrAttendanceReminderItem(pendingPolicy.Type, trip.StaffUserId, $"Outstation request pending approval: {trip.Location}", trip.StartDate));
    }

    var upcomingPolicy = Policy(HrAttendanceReminderType.UpcomingOutstation, 24);
    if (upcomingPolicy.IsEnabled)
    {
        var latestStart = DateOnly.FromDateTime(now.AddHours(upcomingPolicy.LeadHours));
        var upcomingTrips = db.HrBusinessTrips.AsNoTracking().Where(trip => trip.Status == HrBusinessTripStatus.Approved && trip.StartDate >= today && trip.StartDate <= latestStart);
        if (!isHrManager) upcomingTrips = upcomingTrips.Where(trip => trip.StaffUserId == staffUserId);
        await foreach (var trip in upcomingTrips.AsAsyncEnumerable()) result.Add(new HrAttendanceReminderItem(upcomingPolicy.Type, trip.StaffUserId, $"Outstation starts soon: {trip.Location}", trip.StartDate));
    }

    var missingPolicy = Policy(HrAttendanceReminderType.MissingCheckOut, 10);
    if (missingPolicy.IsEnabled)
    {
        var openSessions = db.HrAttendanceRecords.AsNoTracking().Where(record => record.AttendanceDate == today && record.CheckInAt != null && record.CheckOutAt == null);
        if (!isHrManager) openSessions = openSessions.Where(record => record.StaffUserId == staffUserId);
        await foreach (var record in openSessions.AsAsyncEnumerable())
        {
            if (record.CheckInAt!.Value.AddHours(missingPolicy.LeadHours) <= now) result.Add(new HrAttendanceReminderItem(missingPolicy.Type, record.StaffUserId, "Attendance session has no Check Out", today));
        }
    }

    var correctionPendingPolicy = Policy(HrAttendanceReminderType.ManualCorrectionPending, 24);
    if (correctionPendingPolicy.IsEnabled && isHrManager)
    {
        var pendingCorrections = db.HrAttendanceCorrections.AsNoTracking().Where(item => item.Status == HrCorrectionStatus.Pending);
        await foreach (var correction in pendingCorrections.AsAsyncEnumerable())
            result.Add(new HrAttendanceReminderItem(correctionPendingPolicy.Type, correction.StaffUserId, $"Manual attendance correction needs review: {correction.AttendanceDate:yyyy-MM-dd}", correction.AttendanceDate));
    }

    var correctionDecisionPolicy = Policy(HrAttendanceReminderType.ManualCorrectionDecision, 24);
    if (correctionDecisionPolicy.IsEnabled && !isHrManager)
    {
        var since = now.AddDays(-30);
        var decisions = db.HrAttendanceCorrections.AsNoTracking().Where(item => item.StaffUserId == staffUserId && item.Status != HrCorrectionStatus.Pending && item.DecidedAt != null && item.DecidedAt >= since);
        await foreach (var correction in decisions.AsAsyncEnumerable())
        {
            var status = correction.Status == HrCorrectionStatus.Approved ? "approved" : "rejected";
            result.Add(new HrAttendanceReminderItem(correctionDecisionPolicy.Type, correction.StaffUserId, $"Manual attendance correction {status}: {correction.AttendanceDate:yyyy-MM-dd}", correction.AttendanceDate));
        }
    }

    return Results.Ok(result.OrderBy(item => item.DueDate).ThenBy(item => item.StaffUserId));
});

hr.MapGet("/notifications", async (AppDbContext db, HttpContext context) =>
{
    var staffUserId = StaffIdentity.CurrentUserId(context);
    var notifications = await db.HrAttendanceNotifications.AsNoTracking()
        .Where(item => item.StaffUserId == staffUserId && (item.ReadAt == null || item.CreatedAt >= DateTime.UtcNow.AddDays(-30)))
        .OrderByDescending(item => item.CreatedAt)
        .Take(50)
        .Select(item => new HrAttendanceNotificationItem(item.Id, item.Type, item.AttendanceCorrectionId, item.Message, item.CreatedAt, item.ReadAt))
        .ToListAsync();
    return Results.Ok(notifications);
});

hr.MapPut("/notifications/{id:guid}/read", async (Guid id, AppDbContext db, HttpContext context) =>
{
    var staffUserId = StaffIdentity.CurrentUserId(context);
    var notification = await db.HrAttendanceNotifications.FirstOrDefaultAsync(item => item.Id == id && item.StaffUserId == staffUserId);
    if (notification is null) return Results.NotFound();
    if (notification.ReadAt is null)
    {
        db.Entry(notification).CurrentValues.SetValues(notification with { ReadAt = DateTime.UtcNow });
        await db.SaveChangesAsync();
    }
    return Results.Ok(new HrAttendanceNotificationItem(notification.Id, notification.Type, notification.AttendanceCorrectionId, notification.Message, notification.CreatedAt, notification.ReadAt));
});

hr.MapGet("/boss-calendar", async (DateOnly from, DateOnly to, AppDbContext db, UserManager<AppUser> userManager, HttpContext context) =>
{
    if (!DepartmentAccess.IsBossAdmin(context.User)) return Results.Forbid();
    if (to < from || to.DayNumber - from.DayNumber > 370) return Results.BadRequest(new { message = "Calendar range must be a valid period of up to 12 months." });

    var approvedLeaves = await db.HrLeaveRequests.AsNoTracking()
        .Where(leave => leave.Status == HrLeaveStatus.Approved && leave.StartDate <= to && leave.EndDate >= from)
        .ToListAsync();
    var names = await userManager.Users.AsNoTracking().ToDictionaryAsync(user => user.Id, user => user.DisplayName);
    var events = new List<HrCalendarAvailability>();
    foreach (var leave in CalendarLeaveRules.MergeOverlapping(approvedLeaves))
    {
        var start = leave.StartDate < from ? from : leave.StartDate;
        var end = leave.EndDate > to ? to : leave.EndDate;
        for (var day = start; day <= end; day = day.AddDays(1))
        {
            events.Add(new HrCalendarAvailability(leave.StaffUserId, names.GetValueOrDefault(leave.StaffUserId, "Staff"), day));
        }
    }
    return Results.Ok(events.OrderBy(item => item.Date).ThenBy(item => item.StaffName));
});

hr.MapGet("/attendance-networks", async (AppDbContext db, HttpContext context) =>
{
    if (!DepartmentAccess.IsBossAdmin(context.User)) return Results.Forbid();
    return Results.Ok(await db.HrAttendanceNetworks.AsNoTracking().OrderBy(network => network.Label).ToListAsync());
});

hr.MapPost("/attendance-networks", async (HrAttendanceNetwork network, AppDbContext db, HttpContext context) =>
{
    if (!DepartmentAccess.IsBossAdmin(context.User)) return Results.Forbid();
    var normalized = network with { Label = network.Label.Trim(), Cidr = network.Cidr.Trim(), CreatedAt = DateTime.UtcNow };
    var validation = HrRules.ValidateAttendanceNetwork(normalized);
    if (!validation.IsValid) return Results.BadRequest(validation);
    if (await db.HrAttendanceNetworks.AnyAsync(item => item.Cidr == normalized.Cidr)) return Results.BadRequest(new { message = "Office network CIDR already exists." });
    db.HrAttendanceNetworks.Add(normalized);
    ApiAudit.Add(db, context.User, "hr.attendanceNetwork.created", nameof(HrAttendanceNetwork), normalized.Id);
    await db.SaveChangesAsync();
    return Results.Created($"/api/hr/attendance-networks/{normalized.Id}", normalized);
});

hr.MapPut("/attendance-networks/{id:guid}", async (Guid id, HrAttendanceNetwork network, AppDbContext db, HttpContext context) =>
{
    if (!DepartmentAccess.IsBossAdmin(context.User)) return Results.Forbid();
    if (id != network.Id) return Results.BadRequest(ApiErrors.RouteIdMismatch("attendance network"));
    var existing = await db.HrAttendanceNetworks.FirstOrDefaultAsync(item => item.Id == id);
    if (existing is null) return Results.NotFound();
    var normalized = network with { Label = network.Label.Trim(), Cidr = network.Cidr.Trim(), CreatedAt = existing.CreatedAt };
    var validation = HrRules.ValidateAttendanceNetwork(normalized);
    if (!validation.IsValid) return Results.BadRequest(validation);
    if (await db.HrAttendanceNetworks.AnyAsync(item => item.Id != id && item.Cidr == normalized.Cidr)) return Results.BadRequest(new { message = "Office network CIDR already exists." });
    db.Entry(existing).CurrentValues.SetValues(normalized);
    ApiAudit.Add(db, context.User, "hr.attendanceNetwork.updated", nameof(HrAttendanceNetwork), normalized.Id);
    await db.SaveChangesAsync();
    return Results.Ok(normalized);
});

hr.MapPost("/attendance/check-in", async (HrCheckInRequest? request, AppDbContext db, HttpContext context) =>
{
    var staffUserId = StaffIdentity.CurrentUserId(context);
    var today = HrBusinessClock.Today();
    var now = DateTime.UtcNow;
    var employee = await db.Users.FindAsync(staffUserId);
    var category = employee?.CategoryFor(context.User.IsInRole("Sales")) ?? "OfficeAdmin";
    var officeNetwork = HrRules.FindMatchingAttendanceNetwork(context.Connection.RemoteIpAddress, await db.HrAttendanceNetworks.AsNoTracking().Where(network => network.IsActive).ToListAsync());
    if (officeNetwork is null) return Results.BadRequest(new { message = "Attendance must be checked in from an approved office network." });
    var openSession = await db.HrAttendanceRecords
        .Where(record => record.StaffUserId == staffUserId && record.CheckInAt != null && record.CheckOutAt == null)
        .OrderByDescending(record => record.CheckInAt)
        .FirstOrDefaultAsync();
    var actionValidation = HrRules.ValidateCheckIn(openSession);
    if (!actionValidation.IsValid) return Results.BadRequest(actionValidation);
    if (await HrWorkflowStore.HasLockedPayroll(db, staffUserId, today)) return Results.Conflict(new ApiError("Payroll is under review or locked for this date."));
    var lateMinutes = await AttendanceMinutes.FirstLateAsync(db, staffUserId, now, category);
    if (lateMinutes > 30 && string.IsNullOrWhiteSpace(request?.Reason)) return Results.BadRequest(new ApiError("Enter a reason for late check-in."));
    var attendance = new HrAttendanceRecord { StaffUserId = staffUserId, AttendanceDate = today, CheckInAt = now, EmploymentCategory = category, Status = lateMinutes > 0 ? HrAttendanceStatus.Late : HrAttendanceStatus.Present, LateCheckInReason = request?.Reason?.Trim(), VerificationMethod = HrAttendanceVerificationMethod.OfficeIp, OfficeNetworkLabel = officeNetwork.Label, ScheduledEndAt = HrWorkflowRules.ScheduledFinish(today, category) };

    var validation = HrRules.ValidateAttendance(attendance);
    if (!validation.IsValid) return Results.BadRequest(validation);
    db.HrAttendanceRecords.Add(attendance);
    ApiAudit.Add(db, context.User, "hr.attendance.checkedIn", nameof(HrAttendanceRecord), attendance.Id);
    await db.SaveChangesAsync();
    return Results.Ok(attendance);
});

hr.MapPost("/attendance/check-out", async (HrCheckOutRequest? request, AppDbContext db, HttpContext context) =>
{
    var staffUserId = StaffIdentity.CurrentUserId(context);
    var today = HrBusinessClock.Today();
    var now = DateTime.UtcNow;
    var employee = await db.Users.FindAsync(staffUserId);
    var category = employee?.CategoryFor(context.User.IsInRole("Sales")) ?? "OfficeAdmin";
    var officeNetwork = HrRules.FindMatchingAttendanceNetwork(context.Connection.RemoteIpAddress, await db.HrAttendanceNetworks.AsNoTracking().Where(network => network.IsActive).ToListAsync());
    if (officeNetwork is null) return Results.BadRequest(new { message = "Attendance must be checked out from an approved office network." });
    var openSession = await db.HrAttendanceRecords
        .Where(record => record.StaffUserId == staffUserId && record.CheckInAt != null && record.CheckOutAt == null)
        .OrderByDescending(record => record.CheckInAt)
        .FirstOrDefaultAsync();
    var actionValidation = HrRules.ValidateCheckOut(openSession);
    if (!actionValidation.IsValid) return Results.BadRequest(actionValidation);
    if (DateTime.UtcNow - openSession!.CheckInAt!.Value > TimeSpan.FromHours(24)) return Results.Conflict(new ApiError("This session is older than 24 hours. Request a correction with the actual check-out time."));
    if (await HrWorkflowStore.HasLockedPayroll(db, staffUserId, openSession!.AttendanceDate)) return Results.Conflict(new ApiError("Payroll is under review or locked. Return it to HR before changing attendance."));
    if (!await AttendanceMinutes.CanCheckOutAsync(db, openSession)) return Results.Conflict(new ApiError("Complete lunch under Attendance & OT or select No break and give a reason before checking out."));
    if (HrWorkflowRules.ValidateEarlyCheckOut(openSession, now, request) is { } earlyError) return Results.BadRequest(new ApiError(earlyError));
    var attendance = openSession with { CheckOutAt = now, VerificationMethod = HrAttendanceVerificationMethod.OfficeIp, OfficeNetworkLabel = officeNetwork.Label, EarlyCheckOutReason = HrWorkflowRules.IsEarlyCheckOut(openSession, now) ? request!.Reason!.Trim() : null };

    var validation = HrRules.ValidateAttendance(attendance);
    if (!validation.IsValid) return Results.BadRequest(validation);
    db.Entry(openSession!).CurrentValues.SetValues(attendance);
    ApiAudit.Add(db, context.User, "hr.attendance.checkedOut", nameof(HrAttendanceRecord), attendance.Id);
    await db.SaveChangesAsync();
    return Results.Ok(attendance);
});

hr.MapPost("/attendance/qr/challenges", async (AppDbContext db, HttpContext context) =>
{
    if (!DepartmentAccess.IsHrManager(context.User)) return Results.Forbid();

    var now = DateTime.UtcNow;
    var token = HrRules.CreateAttendanceQrToken();
    var challenge = new HrAttendanceQrChallenge
    {
        TokenHash = HrRules.HashAttendanceQrToken(token),
        CreatedAt = now,
        ExpiresAt = now.AddMinutes(5),
        CreatedBy = StaffIdentity.CurrentUserId(context)
    };

    db.HrAttendanceQrChallenges.Add(challenge);
    ApiAudit.Add(db, context.User, "hr.attendance.qrChallenge.created", nameof(HrAttendanceQrChallenge), challenge.Id);
    await db.SaveChangesAsync();
    return Results.Ok(new HrAttendanceQrChallengeResponse(challenge.Id, token, challenge.ExpiresAt));
});

hr.MapPost("/attendance/qr/redeem", async (HrAttendanceQrRedemptionRequest request, AppDbContext db, HttpContext context) =>
{
    var requestValidation = HrRules.ValidateAttendanceQrRedemption(request);
    if (!requestValidation.IsValid) return Results.BadRequest(requestValidation);

    var challenge = await db.HrAttendanceQrChallenges.FirstOrDefaultAsync(item => item.TokenHash == HrRules.HashAttendanceQrToken(request.Token));
    if (challenge is null || challenge.ExpiresAt <= DateTime.UtcNow)
    {
        return Results.BadRequest(new ApiError("This office QR code is invalid or expired. Generate a new code and try again."));
    }

    var staffUserId = StaffIdentity.CurrentUserId(context);
    var alreadyRedeemed = await db.HrAttendanceQrRedemptions.AnyAsync(item =>
        item.ChallengeId == challenge.Id && item.StaffUserId == staffUserId && item.Action == request.Action);
    if (alreadyRedeemed)
    {
        return Results.Conflict(new ApiError("This office QR code has already been used for this attendance action."));
    }

    var now = DateTime.UtcNow;
    var employee = await db.Users.FindAsync(staffUserId);
    var category = employee?.CategoryFor(context.User.IsInRole("Sales")) ?? "OfficeAdmin";
    HrAttendanceRecord attendance;
    if (request.Action == HrAttendanceAction.CheckIn)
    {
        var openSession = await db.HrAttendanceRecords
            .Where(record => record.StaffUserId == staffUserId && record.CheckInAt != null && record.CheckOutAt == null)
            .OrderByDescending(record => record.CheckInAt)
            .FirstOrDefaultAsync();
        var actionValidation = HrRules.ValidateCheckIn(openSession);
        if (!actionValidation.IsValid) return Results.BadRequest(actionValidation);

        if (await HrWorkflowStore.HasLockedPayroll(db, staffUserId, HrWorkflowRules.LocalDate(now))) return Results.Conflict(new ApiError("Payroll is under review or locked for this date."));
        var lateMinutes = await AttendanceMinutes.FirstLateAsync(db, staffUserId, now, category);
        if (lateMinutes > 30 && string.IsNullOrWhiteSpace(request.Reason)) return Results.BadRequest(new ApiError("Enter a reason for late check-in."));
        attendance = new HrAttendanceRecord
        {
            StaffUserId = staffUserId,
            AttendanceDate = HrWorkflowRules.LocalDate(now),
            CheckInAt = now,
            EmploymentCategory = category,
            Status = lateMinutes > 0 ? HrAttendanceStatus.Late : HrAttendanceStatus.Present,
            LateCheckInReason = request.Reason?.Trim(),
            ScheduledEndAt = HrWorkflowRules.ScheduledFinish(HrWorkflowRules.LocalDate(now), category),
            VerificationMethod = HrAttendanceVerificationMethod.OfficeQr
        };
        var validation = HrRules.ValidateAttendance(attendance);
        if (!validation.IsValid) return Results.BadRequest(validation);
        db.HrAttendanceRecords.Add(attendance);
    }
    else
    {
        var openSession = await db.HrAttendanceRecords
            .Where(record => record.StaffUserId == staffUserId && record.CheckInAt != null && record.CheckOutAt == null)
            .OrderByDescending(record => record.CheckInAt)
            .FirstOrDefaultAsync();
        var actionValidation = HrRules.ValidateCheckOut(openSession);
        if (!actionValidation.IsValid) return Results.BadRequest(actionValidation);
        if (DateTime.UtcNow - openSession!.CheckInAt!.Value > TimeSpan.FromHours(24)) return Results.Conflict(new ApiError("This session is older than 24 hours. Request a correction with the actual check-out time."));

        if (await HrWorkflowStore.HasLockedPayroll(db, staffUserId, openSession!.AttendanceDate)) return Results.Conflict(new ApiError("Payroll is under review or locked. Return it to HR before changing attendance."));
        if (!await AttendanceMinutes.CanCheckOutAsync(db, openSession)) return Results.Conflict(new ApiError("Complete lunch under Attendance & OT or select No break and give a reason before checking out."));
        if (HrWorkflowRules.ValidateEarlyCheckOut(openSession, now, new(request.ConfirmEarly, request.Reason)) is { } earlyError) return Results.BadRequest(new ApiError(earlyError));
        attendance = openSession with { CheckOutAt = now, VerificationMethod = HrAttendanceVerificationMethod.OfficeQr, EarlyCheckOutReason = HrWorkflowRules.IsEarlyCheckOut(openSession, now) ? request.Reason!.Trim() : null };
        var validation = HrRules.ValidateAttendance(attendance);
        if (!validation.IsValid) return Results.BadRequest(validation);
        db.Entry(openSession!).CurrentValues.SetValues(attendance);
    }

    db.HrAttendanceQrRedemptions.Add(new HrAttendanceQrRedemption
    {
        ChallengeId = challenge.Id,
        StaffUserId = staffUserId,
        Action = request.Action,
        RedeemedAt = now
    });
    ApiAudit.Add(db, context.User, $"hr.attendance.qrRedeemed action={request.Action}", nameof(HrAttendanceRecord), attendance.Id);
    await db.SaveChangesAsync();
    return Results.Ok(attendance);
});

hr.MapGet("/business-trips", async (AppDbContext db, HttpContext context) =>
{
    var query = db.HrBusinessTrips.AsNoTracking();
    if (!DepartmentAccess.IsHrManager(context.User))
    {
        var staffUserId = StaffIdentity.CurrentUserId(context);
        query = query.Where(trip => trip.StaffUserId == staffUserId);
    }

    return Results.Ok(await query.OrderByDescending(trip => trip.StartDate).ThenByDescending(trip => trip.RequestedAt).ToListAsync());
});

hr.MapPost("/business-trips", async (HrBusinessTrip request, AppDbContext db, HttpContext context) =>
{
    var staffUserId = StaffIdentity.CurrentUserId(context);
    if (!DepartmentAccess.IsHrManager(context.User) && request.StaffUserId != staffUserId) return Results.Forbid();

    var trip = request with
    {
        Id = Guid.NewGuid(),
        Status = HrBusinessTripStatus.Pending,
        RequestedAt = DateTime.UtcNow,
        ApprovedBy = null,
        ApprovedAt = null,
        DecisionNotes = null
    };
    var validation = HrRules.ValidateBusinessTrip(trip);
    if (!validation.IsValid) return Results.BadRequest(validation);

    db.HrBusinessTrips.Add(trip);
    ApiAudit.Add(db, context.User, "hr.businessTrip.requested", nameof(HrBusinessTrip), trip.Id);
    await db.SaveChangesAsync();
    return Results.Ok(trip);
});

hr.MapPut("/business-trips/{id:guid}/decision", async (Guid id, HrBusinessTripDecisionRequest request, AppDbContext db, HttpContext context) =>
{
    if (!DepartmentAccess.IsHrManager(context.User)) return Results.Forbid();
    if (request.Status is not (HrBusinessTripStatus.Approved or HrBusinessTripStatus.Rejected)) return Results.BadRequest(new ApiError("Business trip decisions must approve or reject the request."));

    var existing = await db.HrBusinessTrips.FirstOrDefaultAsync(trip => trip.Id == id);
    if (existing is null) return Results.NotFound();
    if (existing.Status != HrBusinessTripStatus.Pending) return Results.BadRequest(new ApiError("Only pending business trip requests can be decided."));

    if (request.Status == HrBusinessTripStatus.Approved)
    {
        var leaveConflict = await db.HrLeaveRequests.AnyAsync(leave =>
            leave.StaffUserId == existing.StaffUserId && leave.Status == HrLeaveStatus.Approved &&
            leave.StartDate <= existing.EndDate && existing.StartDate <= leave.EndDate);
        var tripConflict = await db.HrBusinessTrips.AnyAsync(trip =>
            trip.Id != existing.Id && trip.StaffUserId == existing.StaffUserId && trip.Status == HrBusinessTripStatus.Approved &&
            trip.StartDate <= existing.EndDate && existing.StartDate <= trip.EndDate);
        if (leaveConflict || tripConflict) return Results.BadRequest(new ApiError("This business trip overlaps an approved leave or another approved business trip."));
    }

    var decided = existing with
    {
        Status = request.Status,
        ApprovedBy = StaffIdentity.CurrentUserId(context),
        ApprovedAt = DateTime.UtcNow,
        DecisionNotes = string.IsNullOrWhiteSpace(request.DecisionNotes) ? null : request.DecisionNotes.Trim()
    };
    db.Entry(existing).CurrentValues.SetValues(decided);
    ApiAudit.Add(db, context.User, $"hr.businessTrip.{request.Status.ToString().ToLowerInvariant()}", nameof(HrBusinessTrip), id);
    await db.SaveChangesAsync();
    return Results.Ok(decided);
});

hr.MapPost("/business-trips/{id:guid}/cancel", async (Guid id, AppDbContext db, HttpContext context) =>
{
    var existing = await db.HrBusinessTrips.FirstOrDefaultAsync(trip => trip.Id == id);
    if (existing is null) return Results.NotFound();
    if (!DepartmentAccess.IsHrManager(context.User) && existing.StaffUserId != StaffIdentity.CurrentUserId(context)) return Results.Forbid();
    var cancellationValidation = HrRules.ValidateBusinessTripCancellation(existing, HrBusinessClock.Today());
    if (!cancellationValidation.IsValid) return Results.BadRequest(cancellationValidation);

    var cancelled = existing with { Status = HrBusinessTripStatus.Cancelled };
    db.Entry(existing).CurrentValues.SetValues(cancelled);
    ApiAudit.Add(db, context.User, "hr.businessTrip.cancelled", nameof(HrBusinessTrip), id);
    await db.SaveChangesAsync();
    return Results.Ok(cancelled);
});

hr.MapPost("/attendance/outstation/start", () => Results.BadRequest(new ApiError("Outstation attendance is not available yet. HR/Admin can correct attendance with a required note.")));

hr.MapPost("/attendance/outstation/end", () => Results.BadRequest(new ApiError("Outstation attendance is not available yet. HR/Admin can correct attendance with a required note.")));

hr.MapPut("/attendance/{id:guid}", (Guid id, HttpContext context) =>
    DepartmentAccess.IsHrManager(context.User)
        ? Results.Conflict(new ApiError("Submit an attendance correction for HR approval using the correction workflow."))
        : Results.Forbid());

hr.MapGet("/attendance/check-in-preview", async (AppDbContext db, HttpContext context) =>
{
    var employee = await db.Users.FindAsync(StaffIdentity.CurrentUserId(context));
    var category = employee?.CategoryFor(context.User.IsInRole("Sales")) ?? "OfficeAdmin";
    return Results.Ok(new { isLate = await AttendanceMinutes.FirstLateAsync(db, employee!.Id, DateTime.UtcNow, category) > 30 });
});

hr.MapGet("/attendance/check-out-preview", async (AppDbContext db, HttpContext context) =>
{
    var actor = StaffIdentity.CurrentUserId(context);
    var record = await db.HrAttendanceRecords.AsNoTracking().Where(item => item.StaffUserId == actor && item.CheckInAt != null && item.CheckOutAt == null).OrderByDescending(item => item.CheckInAt).FirstOrDefaultAsync();
    if (record is null) return Results.BadRequest(new ApiError("No open attendance session. Refresh attendance."));
    return Results.Ok(new { attendanceId = record.Id, scheduledEndAt = record.ScheduledEndAt ?? HrWorkflowRules.ScheduledFinish(record.AttendanceDate, record.EmploymentCategory ?? "OfficeAdmin"), isEarly = HrWorkflowRules.IsEarlyCheckOut(record, DateTime.UtcNow) });
});

hr.MapGet("/weekly-schedules", async (AppDbContext db, HttpContext context) =>
{
    var manager = DepartmentAccess.IsHrManager(context.User);
    var actor = StaffIdentity.CurrentUserId(context);
    var rotation = HrBrokerSwaps.Rotation(db).Select(user => user.Id);
    var today = HrBusinessClock.Today();
    return Results.Ok(await db.Users.AsNoTracking()
        .Where(user => (manager || user.Id == actor) && (user.LockoutEnd == null || user.LockoutEnd <= DateTimeOffset.UtcNow))
        .OrderBy(user => user.DisplayName)
        .Select(user => new { StaffUserId = user.Id, StaffDisplayName = user.DisplayName,
            EarnedRestDates = db.HrOfficeAdminDuties.Where(duty => duty.StaffUserId == user.Id &&
                duty.SundayDate < WeeklyHours.EffectiveFrom && duty.RestDate >= today).Select(duty => duty.RestDate).ToArray(),
            WorkSchedule = rotation.Contains(user.Id) ? "BrokerRotation" : user.WorkSchedule == "SaturdayOff" ? "SaturdayOff" : "SundayOff" })
        .ToListAsync());
});

hr.MapPut("/weekly-schedules/{id}", async (string id, WeeklyScheduleRequest request, AppDbContext db, HttpContext context) =>
{
    if (!DepartmentAccess.IsHrManager(context.User)) return Results.Forbid();
    if (request.WorkSchedule is not ("SaturdayOff" or "SundayOff"))
        return Results.BadRequest(new ApiError("Select Saturday or Sunday."));
    var user = await db.Users.FindAsync(id);
    if (user is null) return Results.NotFound();
    if (await HrBrokerSwaps.Rotation(db).AnyAsync(item => item.Id == id))
        return Results.Conflict(new ApiError("Manage Broker rotation in Staff Users."));
    ApiAudit.Add(db, context.User, $"hr.weeklySchedule.updated user={id} {user.ScheduleFor(false)}->{request.WorkSchedule}", nameof(AppUser), Guid.NewGuid());
    WeeklyHours.SetSchedule(user, user.ScheduleFor(false), request.WorkSchedule, HrBusinessClock.Today());
    user.ConcurrencyStamp = Guid.NewGuid().ToString();
    await db.SaveChangesAsync();
    return Results.NoContent();
});

hr.MapGet("/work-schedules", async (AppDbContext db, HttpContext context) =>
{
    var today = HrBusinessClock.Today();
    var rotation = HrBrokerSwaps.Rotation(db).Select(user => user.Id);
    var query = db.HrWorkSchedules.AsNoTracking().Where(item => item.AttendanceDate < today || rotation.Contains(item.StaffUserId));
    if (!DepartmentAccess.IsHrManager(context.User)) query = query.Where(item => item.StaffUserId == StaffIdentity.CurrentUserId(context));
    var rows = await query.OrderByDescending(item => item.AttendanceDate).ToListAsync();
    return Results.Ok(rows.Select(item => item.AttendanceDate < today ? item : item with
        { StartAt = WeeklyHours.Start(item.AttendanceDate), EndAt = HrWorkflowRules.ScheduledFinish(item.AttendanceDate, "Broker") }));
});

hr.MapPut("/work-schedules", async (HrWorkSchedule request, AppDbContext db, HttpContext context) =>
{
    if (!DepartmentAccess.IsHrManager(context.User)) return Results.Forbid();
    if (!await HrBrokerSwaps.Rotation(db).AnyAsync(user => user.Id == request.StaffUserId))
        return Results.BadRequest(new ApiError("Select an active Broker on rotation."));
    if (request.StartAt != WeeklyHours.Start(request.AttendanceDate)
        || request.EndAt != HrWorkflowRules.ScheduledFinish(request.AttendanceDate, "Broker"))
        return Results.BadRequest(new ApiError("Broker working hours are 09:30 to 18:30 Malaysia time."));
    if (request.StartAt.Kind != DateTimeKind.Utc || request.EndAt.Kind != DateTimeKind.Utc || HrWorkflowRules.LocalDate(request.StartAt) != request.AttendanceDate || request.EndAt <= request.StartAt || request.EndAt - request.StartAt > TimeSpan.FromHours(24)) return Results.BadRequest(new ApiError("Provide a valid Malaysian shift date and start/end times within 24 hours."));
    if (request.StartAt < DateTime.UtcNow || await db.HrAttendanceRecords.AnyAsync(item => item.StaffUserId == request.StaffUserId && item.AttendanceDate == request.AttendanceDate)) return Results.Conflict(new ApiError("Set the schedule before the shift starts. Existing attendance keeps its original schedule."));
    var existing = await db.HrWorkSchedules.FirstOrDefaultAsync(item => item.StaffUserId == request.StaffUserId && item.AttendanceDate == request.AttendanceDate);
    var saved = request with { Id = existing?.Id ?? Guid.NewGuid() };
    if (existing is null) db.HrWorkSchedules.Add(saved); else db.Entry(existing).CurrentValues.SetValues(saved);
    ApiAudit.Add(db, context.User, "hr.schedule.updated", nameof(HrWorkSchedule), saved.Id);
    await db.SaveChangesAsync();
    return Results.Ok(saved);
});

hr.MapGet("/work-schedules/swaps", HrBrokerSwaps.ListAsync);
hr.MapGet("/work-schedules/swaps/options/{shiftId:guid}", HrBrokerSwaps.OptionsAsync);
hr.MapPost("/work-schedules/swaps", HrBrokerSwaps.RequestAsync);
hr.MapPut("/work-schedules/swaps/{id:guid}/{accept:bool}", HrBrokerSwaps.DecideAsync);

hr.MapPost("/work-schedules/generate", async (HrWorkScheduleGenerationRequest request, AppDbContext db, HttpContext context) =>
{
    if (!DepartmentAccess.IsHrManager(context.User)) return Results.Forbid();
    if (!HrRosterRules.IsValidRange(request.StartDate, request.EndDate))
        return Results.BadRequest(new ApiError("Choose a roster range of up to one calendar year."));
    if (request.StartDate < HrWorkflowRules.LocalDate(DateTime.UtcNow))
        return Results.BadRequest(new ApiError("The roster can only be generated from today onward."));

    var brokers = await HrBrokerSwaps.Rotation(db).Select(user => user.Id).ToArrayAsync();
    if (brokers.Length == 0) return Results.BadRequest(new ApiError("No active Broker staff are available for this roster."));

    var firstWeek = HrRosterRules.WeekStart(request.StartDate);
    var lastWeekEnd = HrRosterRules.WeekStart(request.EndDate).AddDays(6);
    var historyStart = firstWeek.AddDays(-28);
    var existing = await db.HrWorkSchedules.Where(item => brokers.Contains(item.StaffUserId)
        && item.AttendanceDate >= historyStart && item.AttendanceDate <= lastWeekEnd).ToListAsync();
    var attendance = await db.HrAttendanceRecords.Where(item => brokers.Contains(item.StaffUserId)
        && item.AttendanceDate >= request.StartDate && item.AttendanceDate <= request.EndDate)
        .Select(item => new { item.StaffUserId, item.AttendanceDate }).ToListAsync();
    var leave = await db.HrLeaveRequests.Where(item => brokers.Contains(item.StaffUserId)
        && item.Status == HrLeaveStatus.Approved && item.StartDate <= lastWeekEnd && item.EndDate >= historyStart)
        .Select(item => new { item.StaffUserId, item.StartDate, item.EndDate }).ToListAsync();

    bool OnLeave(string id, DateOnly date) => leave.Any(item => item.StaffUserId == id && item.StartDate <= date && item.EndDate >= date);
    var assignments = existing.Where(item => !OnLeave(item.StaffUserId, item.AttendanceDate)).Select(item => (item.StaffUserId, item.AttendanceDate)).ToHashSet();
    var attended = attendance.Select(item => (item.StaffUserId, item.AttendanceDate)).ToHashSet();
    var (generated, uncoveredDates) = HrRosterRules.Generate(
        request.StartDate, request.EndDate, brokers, assignments,
        (id, date) => !attended.Contains((id, date)) && !OnLeave(id, date));
    foreach (var (id, date) in generated)
    {
        db.HrWorkSchedules.Add(new HrWorkSchedule
        {
            StaffUserId = id,
            AttendanceDate = date,
            StartAt = WeeklyHours.Start(date),
            EndAt = HrWorkflowRules.ScheduledFinish(date, "Broker")
        });
    }
    ApiAudit.Add(db, context.User, $"hr.schedule.generated start={request.StartDate} end={request.EndDate} created={generated.Count}", nameof(HrWorkSchedule), Guid.NewGuid());
    await db.SaveChangesAsync();
    return Results.Ok(new
    {
        created = generated.Count, skipped = uncoveredDates.Count, staffCount = brokers.Length, uncoveredDates
    });
});

hr.MapPost("/work-schedules/swap", async (HrWorkScheduleSwapRequest request, AppDbContext db, HttpContext context) =>
{
    if (!DepartmentAccess.IsHrManager(context.User)) return Results.Forbid();
    if (string.IsNullOrWhiteSpace(request.FirstStaffUserId) || string.IsNullOrWhiteSpace(request.SecondStaffUserId) || request.FirstStaffUserId == request.SecondStaffUserId)
        return Results.BadRequest(new ApiError("Choose two different staff members for the swap."));
    if (request.FirstAttendanceDate == request.SecondAttendanceDate)
        return Results.BadRequest(new ApiError("Choose two different shift dates for the swap."));
    if (request.FirstAttendanceDate < HrWorkflowRules.LocalDate(DateTime.UtcNow) || request.SecondAttendanceDate < HrWorkflowRules.LocalDate(DateTime.UtcNow))
        return Results.BadRequest(new ApiError("Only future shifts can be swapped."));
    var first = await db.HrWorkSchedules.FirstOrDefaultAsync(item => item.StaffUserId == request.FirstStaffUserId && item.AttendanceDate == request.FirstAttendanceDate);
    var second = await db.HrWorkSchedules.FirstOrDefaultAsync(item => item.StaffUserId == request.SecondStaffUserId && item.AttendanceDate == request.SecondAttendanceDate);
    if (first is null || second is null) return Results.NotFound(new ApiError("Both scheduled shifts must exist before they can be swapped."));
    if (await HrBrokerSwaps.ConflictAsync(db, first, second, DateTime.UtcNow) is { } conflict)
        return Results.Conflict(new ApiError(conflict));
    var firstUpdated = first with { StaffUserId = second.StaffUserId };
    var secondUpdated = second with { StaffUserId = first.StaffUserId };
    db.Entry(first).CurrentValues.SetValues(firstUpdated);
    db.Entry(second).CurrentValues.SetValues(secondUpdated);
    ApiAudit.Add(db, context.User, $"hr.schedule.swapped first={first.Id} second={second.Id}", nameof(HrWorkSchedule), first.Id);
    await db.SaveChangesAsync();
    return Results.Ok(new[] { firstUpdated, secondUpdated });
});

hr.MapGet("/public-holidays", async (int? year, AppDbContext db) =>
{
    var selectedYear = year is >= 2000 and <= 2100 ? year.Value : HrBusinessClock.Today().Year;
    return Results.Ok(await db.HrPublicHolidays.AsNoTracking()
        .Where(item => item.StateCode == "JHR" && item.Year == selectedYear)
        .OrderBy(item => item.Date)
        .ThenBy(item => item.IsSubstitute)
        .ToListAsync());
});

hr.MapGet("/public-holidays/import-status", async (int? year, AppDbContext db, HttpContext context) =>
{
    if (!DepartmentAccess.IsBossAdmin(context.User)) return Results.Forbid();
    var selectedYear = year is >= 2000 and <= 2100 ? year.Value : HrBusinessClock.Today().Year;
    return Results.Ok(await db.HrPublicHolidayImportStatuses.AsNoTracking()
        .FirstOrDefaultAsync(item => item.StateCode == "JHR" && item.Year == selectedYear));
});

hr.MapPost("/public-holidays", async (HrPublicHolidayRequest request, AppDbContext db, HttpContext context) =>
{
    if (!DepartmentAccess.IsBossAdmin(context.User)) return Results.Forbid();
    var actor = StaffIdentity.CurrentUserId(context);
    var holiday = new HrPublicHoliday
    {
        StateCode = "JHR",
        Year = request.Date.Year,
        Date = request.Date,
        Name = request.Name?.Trim() ?? "",
        IsSubstitute = request.IsSubstitute,
        SourceTitle = request.SourceTitle?.Trim() ?? "",
        SourceUrl = request.SourceUrl?.Trim() ?? "",
        Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim(),
        CreatedBy = actor,
        UpdatedBy = actor
    };
    var validation = HrRules.ValidatePublicHoliday(holiday);
    if (!validation.IsValid) return Results.BadRequest(validation);
    if (await db.HrPublicHolidays.AnyAsync(item => item.StateCode == "JHR" && item.Date == holiday.Date && item.IsSubstitute == holiday.IsSubstitute)) return Results.Conflict(new ApiError("A Johor holiday with this date and type already exists."));
    db.HrPublicHolidays.Add(holiday);
    ApiAudit.Add(db, context.User, "hr.publicHoliday.created", nameof(HrPublicHoliday), holiday.Id);
    await db.SaveChangesAsync();
    return Results.Created($"/api/hr/public-holidays/{holiday.Id}", holiday);
});

hr.MapPut("/public-holidays/{id:guid}", async (Guid id, HrPublicHolidayRequest request, AppDbContext db, HttpContext context) =>
{
    if (!DepartmentAccess.IsBossAdmin(context.User)) return Results.Forbid();
    var existing = await db.HrPublicHolidays.FirstOrDefaultAsync(item => item.Id == id);
    if (existing is null) return Results.NotFound();
    var actor = StaffIdentity.CurrentUserId(context);
    var updated = existing with
    {
        Year = request.Date.Year,
        Date = request.Date,
        Name = request.Name?.Trim() ?? "",
        IsSubstitute = request.IsSubstitute,
        SourceTitle = request.SourceTitle?.Trim() ?? "",
        SourceUrl = request.SourceUrl?.Trim() ?? "",
        Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim(),
        UpdatedBy = actor,
        UpdatedAt = DateTime.UtcNow
    };
    var validation = HrRules.ValidatePublicHoliday(updated);
    if (!validation.IsValid) return Results.BadRequest(validation);
    if (await db.HrPublicHolidays.AnyAsync(item => item.Id != id && item.StateCode == "JHR" && item.Date == updated.Date && item.IsSubstitute == updated.IsSubstitute)) return Results.Conflict(new ApiError("A Johor holiday with this date and type already exists."));
    db.Entry(existing).CurrentValues.SetValues(updated);
    ApiAudit.Add(db, context.User, "hr.publicHoliday.updated", nameof(HrPublicHoliday), id);
    await db.SaveChangesAsync();
    return Results.Ok(updated);
});

hr.MapGet("/attendance-corrections", async (AppDbContext db, HttpContext context) =>
{
    var query = db.HrAttendanceCorrections.AsNoTracking();
    if (!DepartmentAccess.IsHrManager(context.User)) query = query.Where(item => item.StaffUserId == StaffIdentity.CurrentUserId(context));
    return Results.Ok(await query.OrderByDescending(item => item.RequestedAt).ToListAsync());
});

hr.MapPost("/attendance-corrections", async (HrCorrectionRequest request, AppDbContext db, UserManager<AppUser> userManager, HttpContext context) =>
{
    var actor = StaffIdentity.CurrentUserId(context);
    var staffId = DepartmentAccess.IsHrManager(context.User) ? request.StaffUserId : actor;
    if (!DepartmentAccess.IsHrManager(context.User) && request.StaffUserId != actor) return Results.Forbid();
    if (!await db.Users.AnyAsync(user => user.Id == staffId)) return Results.BadRequest(new ApiError("Select an existing staff member."));
    if (string.IsNullOrWhiteSpace(request.Reason)) return Results.BadRequest(new ApiError("Explain the attendance correction."));
    if (HrWorkflowRules.ValidateTimes(request.AttendanceDate, request.CheckInAt, request.CheckOutAt, DateTime.UtcNow) is { } error) return Results.BadRequest(new ApiError(error));
    if (await HrWorkflowStore.HasLockedPayroll(db, staffId, request.AttendanceDate)) return Results.Conflict(new ApiError("Payroll is under review or locked for this date. Return the payroll to HR first."));
    var original = request.AttendanceRecordId is { } recordId ? await db.HrAttendanceRecords.FirstOrDefaultAsync(item => item.Id == recordId) : null;
    if (request.AttendanceRecordId is not null && (original is null || original.StaffUserId != staffId || original.AttendanceDate != request.AttendanceDate)) return Results.BadRequest(new ApiError("Select your attendance record for the chosen date."));
    if (await db.HrAttendanceCorrections.AnyAsync(item => item.StaffUserId == staffId && item.AttendanceDate == request.AttendanceDate && item.Status == HrCorrectionStatus.Pending)) return Results.Conflict(new ApiError("A correction for this date is already awaiting HR review."));
    var proposedEnd = request.CheckOutAt ?? HrAttendanceAutoCheckoutPolicy.LocalDayEndUtc(request.AttendanceDate);
    var overlaps = await db.HrAttendanceRecords.AnyAsync(item => item.StaffUserId == staffId && item.Id != request.AttendanceRecordId && item.CheckInAt != null && item.CheckInAt < proposedEnd && (item.CheckOutAt == null || item.CheckOutAt > request.CheckInAt));
    if (overlaps) return Results.Conflict(new ApiError("These times overlap another attendance session."));
    var correction = new HrAttendanceCorrection { AttendanceRecordId = original?.Id, StaffUserId = staffId, AttendanceDate = request.AttendanceDate, OriginalCheckInAt = original?.CheckInAt, OriginalCheckOutAt = original?.CheckOutAt, OriginalStatus = original?.Status, CheckInAt = request.CheckInAt, CheckOutAt = request.CheckOutAt, Reason = request.Reason.Trim(), RequestedBy = actor };
    db.HrAttendanceCorrections.Add(correction);
    var hrRecipients = (await userManager.GetUsersInRoleAsync("HrSalary"))
        .Concat(await userManager.GetUsersInRoleAsync("BossAdmin"))
        .Where(user => user.Id != actor)
        .GroupBy(user => user.Id)
        .Select(group => group.First())
        .ToArray();
    db.HrAttendanceNotifications.AddRange(hrRecipients.Select(user => new HrAttendanceNotification
    {
        StaffUserId = user.Id,
        Type = HrAttendanceReminderType.ManualCorrectionPending,
        AttendanceCorrectionId = correction.Id,
        Message = HrWorkflowRules.CorrectionPendingMessage(correction.AttendanceDate)
    }));
    ApiAudit.Add(db, context.User, "hr.attendance.correctionRequested", nameof(HrAttendanceCorrection), correction.Id);
    await db.SaveChangesAsync();
    return Results.Ok(correction);
});

hr.MapPut("/attendance-corrections/{id:guid}/decision", async (Guid id, HrCorrectionDecision decision, AppDbContext db, UserManager<AppUser> userManager, HttpContext context) =>
{
    if (!DepartmentAccess.IsHrManager(context.User)) return Results.Forbid();
    await using var transaction = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync() : null;
    var item = await db.HrAttendanceCorrections.FirstOrDefaultAsync(item => item.Id == id);
    if (item is null) return Results.NotFound();
    var actor = StaffIdentity.CurrentUserId(context);
    if (actor == item.StaffUserId || actor == item.RequestedBy) return Results.Forbid();
    if (item.Status != HrCorrectionStatus.Pending) return Results.Conflict(new ApiError("This correction has already been reviewed."));
    if (!decision.Approve && string.IsNullOrWhiteSpace(decision.Notes)) return Results.BadRequest(new ApiError("Explain why the correction is rejected."));
    if (decision.Approve)
    {
        if (await HrWorkflowStore.HasLockedPayroll(db, item.StaffUserId, item.AttendanceDate)) return Results.Conflict(new ApiError("Payroll is under review or locked for this date."));
        var original = item.AttendanceRecordId is { } recordId ? await AttendanceMinutes.ForUpdate(db, recordId).SingleOrDefaultAsync() : null;
        if (item.AttendanceRecordId is not null && (original is null || original.StaffUserId != item.StaffUserId || original.AttendanceDate != item.AttendanceDate || original.CheckInAt != item.OriginalCheckInAt || original.CheckOutAt != item.OriginalCheckOutAt || original.Status != item.OriginalStatus)) return Results.Conflict(new ApiError("Attendance changed since this request. Reject it and request a fresh correction."));
        var proposedEnd = item.CheckOutAt ?? HrAttendanceAutoCheckoutPolicy.LocalDayEndUtc(item.AttendanceDate);
        var overlaps = await db.HrAttendanceRecords.AnyAsync(record => record.StaffUserId == item.StaffUserId && record.Id != item.AttendanceRecordId && record.CheckInAt != null && record.CheckInAt < proposedEnd && (record.CheckOutAt == null || record.CheckOutAt > item.CheckInAt));
        if (overlaps) return Results.Conflict(new ApiError("These times overlap another attendance session."));
        var source = original ?? new HrAttendanceRecord { StaffUserId = item.StaffUserId, AttendanceDate = item.AttendanceDate };
        var correctionUser = await db.Users.FindAsync(item.StaffUserId);
        var category = source.EmploymentCategory ?? correctionUser?.CategoryFor(correctionUser is not null && await userManager.IsInRoleAsync(correctionUser, "Sales")) ?? "OfficeAdmin";
        var late = await AttendanceMinutes.FirstLateAsync(db, item.StaffUserId, item.CheckInAt, category, source.Id) > 0;
        var corrected = source with
        {
            CheckInAt = item.CheckInAt, CheckOutAt = item.CheckOutAt,
            Status = source.Status == HrAttendanceStatus.HalfDay ? source.Status : late ? HrAttendanceStatus.Late : HrAttendanceStatus.Present,
            VerificationMethod = HrAttendanceVerificationMethod.Manual, Notes = item.Reason,
            EmploymentCategory = category, ScheduledEndAt = source.ScheduledEndAt ?? HrWorkflowRules.ScheduledFinish(item.AttendanceDate, category),
            LateCheckInReason = late ? item.Reason : null,
            EarlyCheckOutReason = item.CheckOutAt is { } correctedEnd && HrWorkflowRules.IsEarlyCheckOut(source, correctedEnd) ? item.Reason : null
        };
        if (await db.HrTimeReviews.FindAsync(source.Id) is { } review && !AttendanceMinutes.Compatible(corrected, review))
            return Results.Conflict(new ApiError("These times conflict with recorded lunch or overtime."));
        if (original is null) db.HrAttendanceRecords.Add(corrected); else db.Entry(original).CurrentValues.SetValues(corrected);
    }
    var saved = item with { Status = decision.Approve ? HrCorrectionStatus.Approved : HrCorrectionStatus.Rejected, DecidedBy = actor, DecidedAt = DateTime.UtcNow, DecisionNotes = decision.Notes };
    db.Entry(item).CurrentValues.SetValues(saved);
    db.HrAttendanceNotifications.Add(new HrAttendanceNotification
    {
        StaffUserId = item.StaffUserId,
        Type = HrAttendanceReminderType.ManualCorrectionDecision,
        AttendanceCorrectionId = item.Id,
        Message = HrWorkflowRules.CorrectionDecisionMessage(item.AttendanceDate, saved.Status)
    });
    ApiAudit.Add(db, context.User, "hr.attendance.correctionDecided", nameof(HrAttendanceCorrection), item.Id);
    await db.SaveChangesAsync();
    if (transaction is not null) await transaction.CommitAsync();
    return Results.Ok(saved);
});

hr.MapGet("/leave-requests", async (AppDbContext db, HttpContext context) =>
{
    var query = db.HrLeaveRequests.AsNoTracking();
    if (!DepartmentAccess.IsHrManager(context.User))
    {
        var staffUserId = StaffIdentity.CurrentUserId(context);
        query = query.Where(request => request.StaffUserId == staffUserId);
    }

    return Results.Ok(await query.OrderByDescending(request => request.CreatedAt).ToListAsync());
});

hr.MapPost("/leave-requests/preview", async (HrLeaveCalculationPreviewRequest request, AppDbContext db, HttpContext context, CancellationToken cancellationToken) =>
{
    var inputValidation = HrRules.ValidateLeaveCalculationInput(request.StartDate, request.EndDate, request.StartSession, request.EndSession);
    if (!inputValidation.IsValid) return Results.BadRequest(inputValidation);
    var actor = StaffIdentity.CurrentUserId(context);
    if (!DepartmentAccess.IsHrManager(context.User) && request.StaffUserId is not null && request.StaffUserId != actor) return Results.Forbid();
    var effectiveStaffUserId = DepartmentAccess.IsHrManager(context.User) && !string.IsNullOrWhiteSpace(request.StaffUserId) ? request.StaffUserId : actor;
    if (!await db.Users.AnyAsync(user => user.Id == effectiveStaffUserId, cancellationToken)) return Results.BadRequest(new ApiError("Select an existing staff member."));
    var calculation = await HrLeaveCalculationService.CalculateAsync(db, effectiveStaffUserId, request.StartDate, request.EndDate, request.StartSession, request.EndSession, cancellationToken);
    if (calculation.Days > 0 && await HrLeaveStore.HasOverlapAsync(db, effectiveStaffUserId, request.StartDate, request.EndDate,
        request.StartSession, request.EndSession, includePending: true, cancellationToken))
        return Results.Conflict(new ApiError(HrLeaveStore.ActiveOverlapMessage));
    return Results.Ok(new HrLeaveCalculationPreviewResponse(effectiveStaffUserId, calculation.Days, calculation.ScheduledDates, calculation.HolidayDates));
});

hr.MapPost("/leave-requests", async (HrLeaveRequest request, AppDbContext db, HttpContext context,
    WhatsAppAssistantOptions assistant, WhatsAppDispatchOptions dispatch, CancellationToken ct) =>
{
    if (!Enum.IsDefined(request.Type) || request.Type == HrLeaveType.EmergencyLeave) return Results.BadRequest(new ApiError("Select annual, medical or unpaid leave for new requests."));
    var staffUserId = StaffIdentity.CurrentUserId(context);
    if (!DepartmentAccess.IsHrManager(context.User) && request.StaffUserId != staffUserId) return Results.Forbid();
    var effectiveStaffUserId = DepartmentAccess.IsHrManager(context.User) && !string.IsNullOrWhiteSpace(request.StaffUserId) ? request.StaffUserId : staffUserId;
    var inputValidation = HrRules.ValidateLeaveCalculationInput(request.StartDate, request.EndDate, request.StartSession, request.EndSession);
    if (!inputValidation.IsValid) return Results.BadRequest(inputValidation);
    var calculation = await HrLeaveCalculationService.CalculateAsync(db, effectiveStaffUserId, request.StartDate, request.EndDate, request.StartSession, request.EndSession, ct);
    var leave = request with
    {
        StaffUserId = effectiveStaffUserId,
        Status = HrLeaveStatus.Pending,
        MedicalCertificateDocumentId = null,
        Days = calculation.Days,
        ApprovedBy = null,
        ApprovedAt = null,
        DecisionNotes = null,
        CreatedAt = DateTime.UtcNow
    };
    var validation = HrRules.ValidateLeaveRequest(leave);
    if (!validation.IsValid) return Results.BadRequest(validation);
    if (await HrLeaveStore.HasOverlapAsync(db, effectiveStaffUserId, leave.StartDate, leave.EndDate,
        leave.StartSession, leave.EndSession, includePending: true, ct))
        return Results.Conflict(new ApiError(HrLeaveStore.ActiveOverlapMessage));
    db.HrLeaveRequests.Add(leave);
    ApiAudit.Add(db, context.User, "hr.leave.created", nameof(HrLeaveRequest), leave.Id);
    await WhatsAppLeaveSubmission.StageAsync(db, assistant, dispatch, leave, staffUserId,
        new DateTimeOffset(leave.CreatedAt).ToUnixTimeSeconds(), ct);
    await db.SaveChangesAsync(ct);
    return Results.Created($"/api/hr/leave-requests/{leave.Id}", leave);
});

hr.MapPut("/leave-requests/{id:guid}/decision", async (Guid id, HrLeaveDecisionRequest decision, AppDbContext db, HttpContext context) =>
{
    if (!DepartmentAccess.IsHrManager(context.User)) return Results.Forbid();
    var existing = await db.HrLeaveRequests.FirstOrDefaultAsync(request => request.Id == id);
    if (existing is null) return Results.NotFound();
    if (string.Equals(StaffIdentity.CurrentUserId(context), existing.StaffUserId, StringComparison.Ordinal)) return Results.Forbid();
    if (await HrWorkflowStore.HasLockedPayrollRange(db, existing.StaffUserId, existing.StartDate, existing.EndDate)) return Results.Conflict(new ApiError("Payroll is under review or locked for these dates."));
    var decisionValidation = HrRules.ValidateLeaveDecision(existing, decision.Status);
    if (!decisionValidation.IsValid) return Results.BadRequest(decisionValidation);
    // HR can choose which legacy pending request to approve, but already-approved leave takes precedence.
    if (decision.Status == HrLeaveStatus.Approved &&
        await HrLeaveStore.HasOverlapAsync(db, existing.StaffUserId, existing.StartDate, existing.EndDate,
            existing.StartSession, existing.EndSession, includePending: false, context.RequestAborted))
        return Results.Conflict(new ApiError(HrLeaveStore.ApprovalOverlapMessage));
    var balance = await db.HrLeaveBalances.FirstOrDefaultAsync(item => item.StaffUserId == existing.StaffUserId);
    var hasMedicalCertificate = existing.MedicalCertificateDocumentId is { } documentId &&
        await db.DocumentBlobs.Where(item => item.Id == documentId && item.Category == FileCategory.MedicalCertificate)
            .Select(item => item.Content.Length).FirstOrDefaultAsync() > 0;
    var decided = existing with
    {
        Status = decision.Status,
        ApprovedBy = AuditTrail.ActorFrom(context.User),
        ApprovedAt = DateTime.UtcNow,
        DecisionNotes = decision.DecisionNotes
    };
    decided = HrRules.ResolveMedicalLeaveApproval(decided, balance, hasMedicalCertificate);
    var validation = HrRules.ValidateLeaveRequest(decided);
    if (!validation.IsValid) return Results.BadRequest(validation);
    db.Entry(existing).CurrentValues.SetValues(decided);
    if (decision.Status == HrLeaveStatus.Approved)
    {
        if (balance is not null)
        {
            db.Entry(balance).CurrentValues.SetValues(HrRules.ApplyApprovedLeave(balance, decided));
        }
    }
    ApiAudit.Add(db, context.User, "hr.leave.decided", nameof(HrLeaveRequest), decided.Id);
    await db.SaveChangesAsync();
    return Results.Ok(decided);
});

hr.MapPut("/leave-requests/{id:guid}/cancel", async (Guid id, AppDbContext db, HttpContext context) =>
{
    var existing = await db.HrLeaveRequests.FirstOrDefaultAsync(request => request.Id == id);
    if (existing is null) return Results.NotFound();
    var staffUserId = StaffIdentity.CurrentUserId(context);
    if (!DepartmentAccess.IsHrManager(context.User) && existing.StaffUserId != staffUserId) return Results.Forbid();
    var cancellationValidation = HrRules.ValidateLeaveCancellation(existing);
    if (!cancellationValidation.IsValid) return Results.BadRequest(cancellationValidation);
    var cancelled = existing with
    {
        Status = HrLeaveStatus.Cancelled,
        DecisionNotes = "Cancelled by staff / 员工取消"
    };
    var validation = HrRules.ValidateLeaveRequest(cancelled);
    if (!validation.IsValid) return Results.BadRequest(validation);
    db.Entry(existing).CurrentValues.SetValues(cancelled);
    ApiAudit.Add(db, context.User, "hr.leave.cancelled", nameof(HrLeaveRequest), cancelled.Id);
    await db.SaveChangesAsync();
    return Results.Ok(cancelled);
});

hr.MapPost("/leave-requests/{id:guid}/mc", async (Guid id, IFormFile file, AppDbContext db, HttpContext context) =>
{
    var leave = await db.HrLeaveRequests.FirstOrDefaultAsync(request => request.Id == id);
    if (leave is null) return Results.NotFound();
    if (!DepartmentAccess.CanAccessHrStaff(context.User, leave.StaffUserId)) return Results.Forbid();
    var validation = HrRules.ValidateMedicalCertificateUpload(leave);
    if (!validation.IsValid) return Results.BadRequest(validation);
    if (!UploadPolicy.IsAllowed(FileCategory.MedicalCertificate, file.Length)) return Results.BadRequest(new { message = "MC document exceeds 10MB limit." });
    await using var stream = file.OpenReadStream();
    using var memory = new MemoryStream();
    await stream.CopyToAsync(memory);
    var bytes = memory.ToArray();
    var document = new DocumentBlob
    {
        CustomerId = null,
        VehicleId = null,
        Category = FileCategory.MedicalCertificate,
        FileName = file.FileName,
        MimeType = file.ContentType,
        Content = bytes,
        Checksum = Convert.ToHexString(SHA256.HashData(bytes)),
        UploadedBy = UploadMetadata.UploaderFrom(context.User)
    };
    db.DocumentBlobs.Add(document);
    var updated = leave with { MedicalCertificateDocumentId = document.Id };
    db.Entry(leave).CurrentValues.SetValues(updated);
    ApiAudit.Add(db, context.User, "hr.leave.mcUploaded", nameof(DocumentBlob), document.Id);
    await db.SaveChangesAsync();
    return Results.Created($"/api/hr/leave-requests/{id}/mc/{document.Id}", new { document.Id, document.FileName, document.Category, document.Checksum, document.UploadedBy });
}).DisableAntiforgery();

hr.MapGet("/leave-requests/{id:guid}/mc/content", async (Guid id, AppDbContext db, HttpContext context) =>
{
    var leave = await db.HrLeaveRequests.AsNoTracking().FirstOrDefaultAsync(request => request.Id == id);
    if (leave?.MedicalCertificateDocumentId is null) return Results.NotFound();
    if (!DepartmentAccess.CanAccessHrStaff(context.User, leave.StaffUserId)) return Results.Forbid();
    var document = await db.DocumentBlobs.AsNoTracking().FirstOrDefaultAsync(item => item.Id == leave.MedicalCertificateDocumentId && item.Category == FileCategory.MedicalCertificate);
    return document is null ? Results.NotFound() : Results.File(document.Content, document.MimeType, document.FileName);
});

hr.MapGet("/leave-balances", async (AppDbContext db, HttpContext context) =>
{
    var query = db.HrLeaveBalances.AsNoTracking();
    if (!DepartmentAccess.IsHrManager(context.User))
    {
        var staffUserId = StaffIdentity.CurrentUserId(context);
        query = query.Where(balance => balance.StaffUserId == staffUserId);
    }
    return Results.Ok(await query.OrderBy(balance => balance.StaffUserId).ToListAsync());
});

hr.MapGet("/leave-policies", async (AppDbContext db, HttpContext context) =>
{
    if (!DepartmentAccess.IsHrManager(context.User)) return Results.Forbid();
    return Results.Ok(await db.HrLeavePolicies.AsNoTracking().OrderBy(policy => policy.Role).ToListAsync());
});

hr.MapPut("/leave-policies/{role}", async (string role, HrLeavePolicy policy, AppDbContext db, HttpContext context) =>
{
    if (!DepartmentAccess.IsHrManager(context.User)) return Results.Forbid();
    if (!string.Equals(role, policy.Role, StringComparison.Ordinal)) return Results.BadRequest(ApiErrors.RouteIdMismatch("leave policy"));
    if (!SeedData.Roles.Contains(policy.Role)) return Results.BadRequest(new { message = "Role is not valid for leave policy." });
    var validation = HrRules.ValidateLeavePolicy(policy);
    if (!validation.IsValid) return Results.BadRequest(validation);
    var existing = await db.HrLeavePolicies.FirstOrDefaultAsync(item => item.Role == role);
    if (existing is null) db.HrLeavePolicies.Add(policy);
    else db.Entry(existing).CurrentValues.SetValues(policy);
    ApiAudit.Add(db, context.User, "hr.leavePolicy.updated", nameof(HrLeavePolicy), policy.Id);
    await db.SaveChangesAsync();
    return Results.Ok(policy);
});

hr.MapPut("/leave-balances/{staffUserId}", async (string staffUserId, HrLeaveBalance balance, AppDbContext db, HttpContext context) =>
{
    if (!DepartmentAccess.IsHrManager(context.User)) return Results.Forbid();
    if (staffUserId != balance.StaffUserId) return Results.BadRequest(ApiErrors.RouteIdMismatch("leave balance"));
    var validation = HrRules.ValidateLeaveBalance(balance);
    if (!validation.IsValid) return Results.BadRequest(validation);
    var existing = await db.HrLeaveBalances.FirstOrDefaultAsync(item => item.StaffUserId == staffUserId);
    if (existing is null) db.HrLeaveBalances.Add(balance);
    else db.Entry(existing).CurrentValues.SetValues(balance);
    ApiAudit.Add(db, context.User, "hr.leaveBalance.updated", nameof(HrLeaveBalance), balance.Id);
    await db.SaveChangesAsync();
    return Results.Ok(balance);
});

hr.MapGet("/leave-adjustments", async (AppDbContext db, HttpContext context) =>
{
    var query = db.HrLeaveAdjustments.AsNoTracking();
    if (!DepartmentAccess.IsHrManager(context.User))
    {
        var staffUserId = StaffIdentity.CurrentUserId(context);
        query = query.Where(adjustment => adjustment.StaffUserId == staffUserId);
    }
    return Results.Ok(await query.OrderByDescending(adjustment => adjustment.CreatedAt).Take(200).ToListAsync());
});

hr.MapPost("/leave-adjustments", async (HrLeaveAdjustmentRequest request, AppDbContext db, HttpContext context) =>
{
    if (!DepartmentAccess.IsHrManager(context.User)) return Results.Forbid();
    var existing = await db.HrLeaveBalances.FirstOrDefaultAsync(item => item.StaffUserId == request.StaffUserId);
    var balance = existing ?? new HrLeaveBalance { StaffUserId = request.StaffUserId, AnnualLeaveDays = 0, MedicalLeaveDays = 0 };
    var adjustment = HrRules.BuildLeaveAdjustment(balance, request, AuditTrail.ActorFrom(context.User));
    var validation = HrRules.ValidateLeaveAdjustment(adjustment);
    if (!validation.IsValid) return Results.BadRequest(validation);
    var updatedBalance = balance with
    {
        AnnualLeaveDays = adjustment.AnnualLeaveAfter,
        MedicalLeaveDays = adjustment.MedicalLeaveAfter,
        Notes = request.Reason
    };
    if (existing is null) db.HrLeaveBalances.Add(updatedBalance);
    else db.Entry(existing).CurrentValues.SetValues(updatedBalance);
    db.HrLeaveAdjustments.Add(adjustment);
    ApiAudit.Add(db, context.User, "hr.leaveAdjustment.created", nameof(HrLeaveAdjustment), adjustment.Id);
    await db.SaveChangesAsync();
    return Results.Ok(new HrLeaveAdjustmentResult(updatedBalance, adjustment));
});

hr.MapGet("/payroll-profiles", async (AppDbContext db, HttpContext context) =>
{
    var query = db.HrPayrollProfiles.AsNoTracking();
    if (!DepartmentAccess.IsHrManager(context.User))
    {
        var staffUserId = StaffIdentity.CurrentUserId(context);
        query = query.Where(profile => profile.StaffUserId == staffUserId);
    }
    return Results.Ok(await query.OrderBy(profile => profile.StaffUserId).ToListAsync());
});

hr.MapPut("/payroll-profiles/{staffUserId}", async (string staffUserId, HrPayrollProfileRequest request, AppDbContext db, HttpContext context) =>
{
    if (!DepartmentAccess.IsHrManager(context.User)) return Results.Forbid();
    if (staffUserId != request.StaffUserId) return Results.BadRequest(ApiErrors.RouteIdMismatch("payroll profile"));
    if (request.EmploymentType != HrEmploymentType.Monthly || request.HourlyRate != 0m)
        return Results.BadRequest(new ApiError("Only monthly salary profiles are supported."));
    var existing = await db.HrPayrollProfiles.FirstOrDefaultAsync(item => item.StaffUserId == staffUserId);
    if (existing?.EmploymentType == HrEmploymentType.Hourly)
        return Results.Conflict(new ApiError("Legacy hourly profiles are read-only."));
    var profile = new HrPayrollProfile { Id = existing?.Id ?? (request.Id == Guid.Empty ? Guid.NewGuid() : request.Id), StaffUserId = staffUserId,
        EmploymentType = HrEmploymentType.Monthly, MonthlyPayrollMethod = request.MonthlyPayrollMethod ?? existing?.MonthlyPayrollMethod ?? HrMonthlyPayrollMethod.Legacy,
        StandardMalaysianContributions = request.StandardMalaysianContributions ?? existing?.StandardMalaysianContributions ?? false,
        MonthlyBaseSalary = request.MonthlyBaseSalary, HourlyRate = existing?.HourlyRate ?? 0m, OvertimeHours = existing?.OvertimeHours ?? 0m,
        OvertimeRate = existing?.OvertimeRate ?? 0m, Allowances = request.Allowances, ManualDeductions = request.ManualDeductions, Notes = request.Notes };
    var validation = HrRules.ValidatePayrollProfile(profile);
    if (!validation.IsValid) return Results.BadRequest(validation);
    var savedProfile = profile;
    if (existing is null) db.HrPayrollProfiles.Add(savedProfile);
    else db.Entry(existing).CurrentValues.SetValues(savedProfile);
    ApiAudit.Add(db, context.User, "hr.payrollProfile.updated", nameof(HrPayrollProfile), savedProfile.Id);
    await db.SaveChangesAsync();
    return Results.Ok(savedProfile);
});

hr.MapGet("/pay-periods", async (AppDbContext db) =>
    await db.HrPayPeriods.AsNoTracking().OrderByDescending(period => period.StartDate).ToListAsync());

hr.MapPost("/pay-periods", async (HrPayPeriod period, AppDbContext db, HttpContext context) =>
{
    if (!DepartmentAccess.IsHrManager(context.User)) return Results.Forbid();
    var validation = HrRules.ValidatePayPeriod(period);
    if (!validation.IsValid) return Results.BadRequest(validation);
    if (await db.HrPayPeriods.AnyAsync(item => item.StartDate <= period.EndDate && item.EndDate >= period.StartDate)) return Results.Conflict(new ApiError("This pay period overlaps an existing period. Select the existing period instead."));
    db.HrPayPeriods.Add(period);
    ApiAudit.Add(db, context.User, "hr.payPeriod.created", nameof(HrPayPeriod), period.Id);
    await db.SaveChangesAsync();
    return Results.Created($"/api/hr/pay-periods/{period.Id}", period);
});

hr.MapPut("/pay-periods/{id:guid}/day-reviews/{staffUserId}", async (Guid id, string staffUserId, HrPayrollDayReviewRequest request, AppDbContext db, HttpContext context) =>
{
    if (!DepartmentAccess.IsHrManager(context.User)) return Results.Forbid();
    var period = await db.HrPayPeriods.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id);
    var profile = await db.HrPayrollProfiles.AsNoTracking().FirstOrDefaultAsync(item => item.StaffUserId == staffUserId);
    if (period is null || profile is null) return Results.NotFound();
    if (profile.EmploymentType != HrEmploymentType.Monthly || profile.MonthlyPayrollMethod != HrMonthlyPayrollMethod.Worker26)
        return Results.BadRequest(new ApiError("Credited-day review is only available for the worker monthly method."));
    if (period.StartDate.Day != 1 || period.EndDate != period.StartDate.AddMonths(1).AddDays(-1) || period.EndDate >= HrWorkflowRules.LocalDate(DateTime.UtcNow))
        return Results.BadRequest(new ApiError("Review credited days after the full calendar month ends."));
    if (!request.CreditedDays.HasValue || request.CreditedDays.Value < 0 || request.CreditedDays.Value > period.EndDate.Day || request.CreditedDays.Value * 2 != decimal.Truncate(request.CreditedDays.Value * 2) || string.IsNullOrWhiteSpace(request.Notes) || request.Notes.Length > 1000)
        return Results.BadRequest(new ApiError("Enter reviewed credited days in half-day increments and a review note."));
    if (await HrWorkflowStore.HasLockedPayrollRange(db, staffUserId, period.StartDate, period.EndDate))
        return Results.Conflict(new ApiError("The payslip is locked for review or published."));
    if (await db.HrAttendanceCorrections.AnyAsync(item => item.StaffUserId == staffUserId && item.Status == HrCorrectionStatus.Pending && item.AttendanceDate >= period.StartDate && item.AttendanceDate <= period.EndDate))
        return Results.Conflict(new ApiError("Resolve pending attendance corrections before reviewing days."));
    var leaves = await db.HrLeaveRequests.AsNoTracking().Where(item => item.StaffUserId == staffUserId && item.StartDate <= period.EndDate && item.EndDate >= period.StartDate).ToListAsync();
    var attendance = await db.HrAttendanceRecords.AsNoTracking().Where(item => item.StaffUserId == staffUserId && item.AttendanceDate >= period.StartDate && item.AttendanceDate <= period.EndDate).ToListAsync();
    if (leaves.Any(item => item.Type == HrLeaveType.UnpaidLeave && item.Status == HrLeaveStatus.Approved && (item.StartDate < period.StartDate || item.EndDate > period.EndDate)))
        return Results.Conflict(new ApiError("Resolve cross-period unpaid leave before reviewing days."));
    var unpaidDays = HrRules.ApprovedLeaveDays(leaves, staffUserId, HrLeaveType.UnpaidLeave, period);
    if (request.CreditedDays.Value + unpaidDays > period.EndDate.Day)
        return Results.BadRequest(new ApiError("Credited days and approved unpaid days cannot exceed the calendar month."));
    if (leaves.Any(item => item.Status == HrLeaveStatus.Pending) || attendance.Any(item => item.CheckInAt != null && item.CheckOutAt == null))
        return Results.Conflict(new ApiError("Resolve pending leave and incomplete attendance before reviewing days."));
    var existing = await db.HrPayrollDayReviews.FirstOrDefaultAsync(item => item.PayPeriodId == id && item.StaffUserId == staffUserId);
    var review = new HrPayrollDayReview { Id = existing?.Id ?? Guid.NewGuid(), PayPeriodId = id, StaffUserId = staffUserId,
        CreditedDays = request.CreditedDays.Value, Notes = request.Notes.Trim(), SourceHash = await HrWorkflowStore.DayReviewSourceHashAsync(db, period, staffUserId, leaves, attendance),
        ReviewedBy = StaffIdentity.CurrentUserId(context) };
    if (existing is null) db.HrPayrollDayReviews.Add(review); else db.Entry(existing).CurrentValues.SetValues(review);
    ApiAudit.Add(db, context.User, "hr.payrollDays.reviewed", nameof(HrPayrollDayReview), review.Id);
    await db.SaveChangesAsync();
    return Results.Ok(review);
});

hr.MapGet("/payslips", async (AppDbContext db, HttpContext context) =>
{
    var query = db.HrPayslips.AsNoTracking();
    if (!HrWorkflowRules.CanReviewPayroll(context.User))
    {
        var staffUserId = StaffIdentity.CurrentUserId(context);
        query = query.Where(payslip => payslip.StaffUserId == staffUserId && (payslip.Status == HrPayslipStatus.Published || payslip.Status == HrPayslipStatus.Generated));
    }
    return Results.Ok(await query.OrderByDescending(payslip => payslip.GeneratedAt).ToListAsync());
});

hr.MapGet("/payslips/{id:guid}/pdf", async (Guid id, AppDbContext db, UserManager<AppUser> userManager, HttpContext context) =>
{
    var payslip = await db.HrPayslips.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id);
    if (payslip is null) return Results.NotFound();
    if (!HrWorkflowRules.CanReviewPayroll(context.User) && (!string.Equals(payslip.StaffUserId, StaffIdentity.CurrentUserId(context), StringComparison.Ordinal) || payslip.Status != HrPayslipStatus.Published && payslip.Status != HrPayslipStatus.Generated))
        return Results.Forbid();
    var period = await db.HrPayPeriods.AsNoTracking().FirstOrDefaultAsync(item => item.Id == payslip.PayPeriodId);
    if (period is null) return Results.NotFound();
    var staff = await userManager.FindByIdAsync(payslip.StaffUserId);
    var pdf = HrPayslipPdfFactory.Create(payslip, period, payslip.StaffName ?? staff?.DisplayName ?? payslip.StaffUserId, "YS HENG AUTOMOTIVE SDN BHD");
    ApiAudit.Add(db, context.User, "hr.payslip.pdfDownloaded", nameof(HrPayslip), payslip.Id);
    await db.SaveChangesAsync();
    return Results.File(pdf.Content, "application/pdf", pdf.FileName);
});

hr.MapPost("/pay-periods/{id:guid}/generate-payslips", async (Guid id, HrPayrollPreparationRequest request, AppDbContext db, HttpContext context) =>
{
    if (!DepartmentAccess.IsHrManager(context.User)) return Results.Forbid();
    var period = await db.HrPayPeriods.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id);
    if (period is null) return Results.NotFound();
    var (drafts, error) = await HrWorkflowStore.BuildDrafts(db, period, request);
    if (error is not null) return Results.Conflict(new ApiError(error));
    var generated = new List<HrPayslip>();
    foreach (var draft in drafts)
    {
        var existing = await db.HrPayslips.FirstOrDefaultAsync(slip => slip.Id == draft.Id);
        var saved = draft with { PreparedBy = StaffIdentity.CurrentUserId(context) };
        if (existing is null) db.HrPayslips.Add(saved);
        else db.Entry(existing).CurrentValues.SetValues(saved);
        ApiAudit.Add(db, context.User, existing is null ? "hr.payslip.prepared" : "hr.payslip.recalculated", nameof(HrPayslip), saved.Id);
        generated.Add(saved);
    }
    ApiAudit.Add(db, context.User, "hr.payslips.drafted", nameof(HrPayPeriod), period.Id);
    await db.SaveChangesAsync();
    return Results.Ok(generated);
});

hr.MapGet("/pay-periods/{id:guid}/preview", async (Guid id, AppDbContext db, HttpContext context) =>
{
    if (!DepartmentAccess.IsHrManager(context.User)) return Results.Forbid();
    var period = await db.HrPayPeriods.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id);
    if (period is null) return Results.NotFound();
    return Results.Ok(await HrWorkflowStore.BuildPreview(db, period));
});

hr.MapPut("/payslips/{id:guid}/bonus", async (Guid id, HrBonusInput input, AppDbContext db, HttpContext context) =>
{
    if (!DepartmentAccess.IsHrManager(context.User)) return Results.Forbid();
    if (input.Amount < 0 || decimal.Round(input.Amount, 2) != input.Amount || input.Amount > 999999999.99m)
        return Results.BadRequest(new ApiError("Enter a valid non-negative bonus amount to two decimal places."));
    var slip = await db.HrPayslips.FirstOrDefaultAsync(item => item.Id == id);
    if (slip is null) return Results.NotFound();
    if (slip.Status != HrPayslipStatus.Draft || slip.Version != input.Version)
        return Results.Conflict(new ApiError("Only the current draft can be edited. Refresh payroll."));
    var saved = HrWorkflowRules.WithBonus(slip, input.Amount) with { Version = slip.Version + 1, PreparedBy = StaffIdentity.CurrentUserId(context),
        StatutoryReference = input.Amount == slip.Bonus ? slip.StatutoryReference : null };
    db.Entry(slip).CurrentValues.SetValues(saved);
    ApiAudit.Add(db, context.User, "hr.payslip.bonusUpdated", nameof(HrPayslip), id);
    await db.SaveChangesAsync();
    return Results.Ok(saved);
});

hr.MapGet("/payslips/{id:guid}/statutory-preview", async (Guid id, AppDbContext db, HttpContext context) =>
{
    if (!DepartmentAccess.IsHrManager(context.User)) return Results.Forbid();
    context.Response.Headers.CacheControl = "no-store";
    var slip = await db.HrPayslips.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id);
    if (slip is null) return Results.NotFound();
    if (slip.Status != HrPayslipStatus.Draft) return Results.Conflict(new ApiError("Refresh payroll. Only drafts can be calculated."));
    var (preview, error) = await HrContributionPreview.CalculateAsync(db, slip);
    return error is null ? Results.Ok(preview) : Results.BadRequest(new ApiError(error));
});

hr.MapPut("/payslips/{id:guid}/statutory", async (Guid id, HrStatutoryInput input, AppDbContext db, HttpContext context) =>
{
    if (!DepartmentAccess.IsHrManager(context.User)) return Results.Forbid();
    var slip = await db.HrPayslips.FirstOrDefaultAsync(item => item.Id == id);
    if (slip is null) return Results.NotFound();
    if (slip.Status != HrPayslipStatus.Draft || slip.Version != input.Version) return Results.Conflict(new ApiError("Only the current draft can be edited. Refresh payroll."));
    if (HrWorkflowRules.ValidateStatutory(input) is { } error) return Results.BadRequest(new ApiError(error));
    if (input.Reference.Trim().StartsWith(HrContributionPreview.Prefix, StringComparison.Ordinal) && !input.EligibilityConfirmed)
        return Results.BadRequest(new ApiError("Confirm employee eligibility for this payroll month."));
    if (await HrContributionPreview.CheckAsync(db, slip, input) is { } mismatch)
        return Results.Conflict(new ApiError(mismatch));
    var saved = HrWorkflowRules.ApplyStatutory(slip, input, StaffIdentity.CurrentUserId(context));
    if (saved.NetPay < 0) return Results.BadRequest(new ApiError("Deductions exceed gross pay. Resolve the amounts before saving."));
    db.Entry(slip).CurrentValues.SetValues(saved);
    ApiAudit.Add(db, context.User, "hr.payslip.statutoryUpdated", nameof(HrPayslip), id);
    await db.SaveChangesAsync();
    return Results.Ok(saved);
});

hr.MapPut("/payslips/{id:guid}/decision", async (Guid id, HrPayrollDecision decision, AppDbContext db, HttpContext context) =>
{
    if (!HrWorkflowRules.CanReviewPayroll(context.User)) return Results.Forbid();
    var slip = await db.HrPayslips.FirstOrDefaultAsync(item => item.Id == id);
    if (slip is null) return Results.NotFound();
    var actor = StaffIdentity.CurrentUserId(context);
    if (HrWorkflowRules.ValidateDecision(slip, decision, context.User, actor) is { } error) return Results.BadRequest(new ApiError(error));
    if (decision.Action == "Submit")
    {
        if (await HrWorkflowStore.ValidateDraftSource(db, slip) is { } sourceError) return Results.Conflict(new ApiError(sourceError));
    }
    if (decision.Action == "BossApprove" && slip.AdminLoanClaimCount > 0 &&
        await HrLoanCommissionClaims.HasInvalidApprovedClaim(db, slip))
        return Results.Conflict(new ApiError("The loan or sale changed during approval. Return this payslip for commission review."));
    if (decision.Action is "Submit" or "BossApprove" &&
        await HrContributionPreview.CheckAsync(db, slip, new(slip.Version, slip.EmployeeEpf, slip.EmployerEpf,
            slip.EmployeeSocso, slip.EmployerSocso, slip.EmployeeEis, slip.EmployerEis, slip.Pcb, slip.StatutoryReference ?? "")) is { } mismatch)
        return Results.Conflict(new ApiError(mismatch));
    var saved = HrWorkflowRules.Decide(slip, decision, actor, DateTime.UtcNow);
    db.Entry(slip).CurrentValues.SetValues(saved);
    ApiAudit.Add(db, context.User, $"hr.payslip.{decision.Action}", nameof(HrPayslip), id);
    await db.SaveChangesAsync();
    return Results.Ok(saved);
});

backOffice.MapGet("/dashboard/updates", async (AppDbContext db, HttpContext context) =>
{
    context.Response.Headers.CacheControl = "no-store";
    var roles = SeedData.Roles.Where(context.User.IsInRole).ToArray();
    return Results.Ok(await DashboardUpdates.LoadAsync(db, StaffIdentity.CurrentUserId(context),
        AuditTrail.ActorFrom(context.User), roles, BusinessClock.Today()));
});

backOffice.MapGet("/dashboard/collection-ageing", async (AppDbContext db, CancellationToken cancellationToken) =>
{
    var today = BusinessClock.Today();
    return Results.Ok(CollectionAgeingRules.Summarize(await CollectionAgeingQueries.ReadAsync(db, cancellationToken), today));
}).RequireAuthorization("Dashboard");

backOffice.MapGet("/finance/collection-ageing", async (AppDbContext db, string? bucket, CancellationToken cancellationToken) =>
{
    if (bucket is null || !CollectionAgeingRules.BucketKeys.Contains(bucket))
        return Results.BadRequest(new { message = "Select a valid collection ageing bucket." });
    var today = BusinessClock.Today();
    var records = (await CollectionAgeingQueries.ReadAsync(db, cancellationToken))
        .Where(record => CollectionAgeingRules.Bucket(record.DueDate, today) == bucket).ToArray();
    return Results.Ok(new CollectionAgeingRecords(today, bucket, records.Sum(record => record.Amount), records));
}).RequireAuthorization("Finance");

backOffice.MapGet("/dashboard/summary", async (AppDbContext db, AiUsageQuotaService aiUsageQuota, HttpContext context, string? from, string? to, CancellationToken cancellationToken) =>
{
    if (!DashboardAnalyticsPeriodRules.TryParse(from, to, out var analyticsPeriod, out var error))
    {
        return Results.BadRequest(new { message = error });
    }

    var today = BusinessClock.Today();
    var summary = DashboardMetrics.Create(
        await db.Vehicles.AsNoTracking().ToListAsync(),
        await db.LoanApplications.AsNoTracking().ToListAsync(),
        await db.DeliverySchedules.AsNoTracking().ToListAsync(),
        await db.PaymentRecords.AsNoTracking().ToListAsync(),
        await db.SettlementReminders.AsNoTracking().ToListAsync(),
        await db.RepairJobs.AsNoTracking().ToListAsync(),
        await db.SupplierInvoices.AsNoTracking().ToListAsync(),
        await db.BrokerCommissions.AsNoTracking().ToListAsync(),
        await db.PaymentVouchers.AsNoTracking().ToListAsync(),
        await db.DailySpends.AsNoTracking().ToListAsync(),
        await DebtRecoveryReminderQuery.LoadCasesAsync(db, cancellationToken),
        await db.Leads.AsNoTracking().ToListAsync(),
        today,
        analyticsPeriod.From,
        analyticsPeriod.To,
        await db.CollectionTransactions.AsNoTracking().ToListAsync());
    var aiDocumentProcessing = AiDocumentProcessingMetrics.Create(
        await db.OcrJobs.AsNoTracking().ToListAsync(cancellationToken),
        await aiUsageQuota.GetOcrSnapshotAsync(cancellationToken),
        analyticsPeriod.From,
        analyticsPeriod.To);
    var budgetSearches = db.BudgetSearches.AsNoTracking();
    if (analyticsPeriod.From is DateOnly startDate)
        budgetSearches = budgetSearches.Where(search => search.CreatedAt >= BusinessClock.SingaporeDayStartUtc(startDate));
    if (analyticsPeriod.To is DateOnly endDate && endDate < DateOnly.MaxValue)
        budgetSearches = budgetSearches.Where(search => search.CreatedAt < BusinessClock.SingaporeDayStartUtc(endDate.AddDays(1)));
    var budgetBands = await budgetSearches.GroupBy(search => search.BudgetBand)
        .Select(group => new
        {
            minimum = group.Key,
            searches = group.Count(),
            noMatches = group.Count(search => search.NoMatch),
            enquiries = group.Count(search => search.LeadId != null)
        })
        .OrderBy(band => band.minimum)
        .ToListAsync(cancellationToken);
    return Results.Ok(DashboardSummaryPrivacy.ForRole(
        summary with
        {
            AiDocumentProcessing = aiDocumentProcessing,
            BudgetSearchAnalytics = new(
                budgetBands.Sum(band => band.searches),
                budgetBands.Sum(band => band.noMatches),
                budgetBands.Sum(band => band.enquiries),
                budgetBands.Where(band => band.noMatches > 0).Select(band => new BudgetSearchBand(band.minimum, band.noMatches)).ToList())
        },
        context.User.IsInRole("BossAdmin")));
}).RequireAuthorization("Dashboard");

backOffice.MapGet("/dashboard/reminders", async (AppDbContext db, HttpContext context, string? type, string? due, CancellationToken cancellationToken) =>
{
    var today = BusinessClock.Today();
    if (!ReminderInbox.IsValidDueFilter(due))
    {
        return Results.BadRequest(new { message = "Reminder due filter must be All, Overdue, DueToday, DueSoon, or Upcoming." });
    }

    var reminders = ReminderInbox.Create(
        await db.LoanApplications.AsNoTracking().ToListAsync(),
        await db.DeliverySchedules.AsNoTracking().ToListAsync(),
        await db.SettlementReminders.AsNoTracking().ToListAsync(),
        await db.PaymentRecords.AsNoTracking().ToListAsync(),
        await db.DailySpends.AsNoTracking().ToListAsync(),
        await DebtRecoveryReminderQuery.LoadCasesAsync(db, cancellationToken),
        await db.PaymentVouchers.AsNoTracking().ToListAsync(),
        await db.Vehicles.AsNoTracking().ToListAsync(),
        today);
    if (context.User.IsInRole("BossAdmin"))
        reminders = reminders.Concat(await BankInvoices.RemindersAsync(db, DateOnly.MaxValue, cancellationToken)).ToArray();
    return Results.Ok(ReminderInbox.Filter(reminders, type, due, today));
}).RequireAuthorization("Dashboard");

backOffice.MapGet("/priority-actions", async (AppDbContext db, HttpContext context, CancellationToken cancellationToken) =>
{
    var today = BusinessClock.Today();
    return Results.Ok(PriorityActionQueue.Create(
        context.User.FindAll(ClaimTypes.Role).Select(claim => claim.Value),
        await db.LoanApplications.AsNoTracking().ToListAsync(),
        await db.DeliverySchedules.AsNoTracking().ToListAsync(),
        await db.SettlementReminders.AsNoTracking().ToListAsync(),
        await db.PaymentRecords.AsNoTracking().ToListAsync(),
        await db.DailySpends.AsNoTracking().ToListAsync(),
        await DebtRecoveryReminderQuery.LoadCasesAsync(db, cancellationToken),
        await db.PaymentVouchers.AsNoTracking().ToListAsync(),
        await db.RepairJobs.AsNoTracking().ToListAsync(),
        await db.Leads.AsNoTracking().ToListAsync(),
        await db.HrLeaveRequests.AsNoTracking().ToListAsync(),
        await db.Vehicles.AsNoTracking().ToListAsync(),
        today,
        StaffIdentity.CurrentUserId(context),
        context.User.IsInRole("BossAdmin") ? await BankInvoices.RemindersAsync(db, today, cancellationToken) : null));
}).RequireAuthorization("BackOffice");

backOffice.MapGet("/loans/{id:guid}/document-check", async (Guid id, AppDbContext db, HttpContext context) =>
{
    var loan = await db.LoanApplications.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id);
    if (loan is null) return Results.NotFound();
    var vehicle = await db.Vehicles.AsNoTracking().FirstOrDefaultAsync(item => item.Id == loan.VehicleId);
    if (vehicle is null || !LoanDecisionRules.CanEditLoan(loan, vehicle, context.User, StaffIdentity.CurrentUserId(context))) return Results.Forbid();
    var documents = await db.DocumentBlobs.AsNoTracking().ToListAsync();
    return Results.Ok(LoanDocumentRules.CheckCompleteness(loan, documents));
}).RequireAuthorization("LoanRead");

backOffice.MapGet("/deliveries/{id:guid}/release-readiness", async (Guid id, AppDbContext db, UserManager<AppUser> userManager) =>
{
    var delivery = await db.DeliverySchedules.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id);
    if (delivery is null) return Results.NotFound();
    var documentCheck = DeliveryDocumentRules.CheckCompleteness(delivery, await db.DocumentBlobs.AsNoTracking().ToListAsync());
    var expiredDocuments = DeliveryRules.ExpiredDeliveryDocuments(delivery, BusinessClock.Today());
    var payments = await db.PaymentRecords.AsNoTracking().Where(payment => payment.VehicleId == delivery.VehicleId).ToListAsync();
    var paymentIds = payments.Select(payment => payment.Id).ToHashSet();
    var financeInvoices = await db.FinanceInvoices.AsNoTracking().Where(invoice => invoice.VehicleId == delivery.VehicleId).ToListAsync();
    var collections = await db.CollectionTransactions.AsNoTracking().Where(collection => paymentIds.Contains(collection.PaymentRecordId)).ToListAsync();
    var financeCleared = FinanceClearanceRules.IsVehicleCleared(delivery.VehicleId, payments, financeInvoices, collections);
    var vehicleCustomerId = await db.Vehicles.AsNoTracking()
        .Where(vehicle => vehicle.Id == delivery.VehicleId)
        .Select(vehicle => vehicle.CustomerId)
        .FirstOrDefaultAsync();
    var lockedBuyerIsCanonical = delivery.CustomerId.HasValue
        && vehicleCustomerId == delivery.CustomerId
        && await db.Customers.AsNoTracking().AnyAsync(customer => customer.Id == delivery.CustomerId.Value);
    var picResolution = await DeliveryStaffDirectory.ResolvePicAsync(delivery.PicUserId, userManager);
    var effectiveDelivery = delivery with
    {
        CustomerId = lockedBuyerIsCanonical ? delivery.CustomerId : null,
        PicUserId = picResolution.Validation.IsValid ? delivery.PicUserId : null
    };
    return Results.Ok(new
    {
        isReady = DeliveryWorkboardRules.CanRelease(effectiveDelivery, financeCleared, documentCheck, BusinessClock.Today()),
        financeCleared,
        missingCategories = documentCheck.MissingCategories,
        missingEvidence = documentCheck.MissingCategories
            .Where(category => category is FileCategory.HandoverPhoto or FileCategory.SignedHandover)
            .Select(category => category == FileCategory.HandoverPhoto ? "Handover photo" : "Signed handover document"),
        expiredDocuments,
        evidence = documentCheck.Evidence
    });
}).RequireAuthorization("Deliveries");

// API and worker both initialize the same database before their hosted services start.
await using (var startupLock = await SeedData.AcquireStartupLockAsync(app))
{
    var seedDataEnabled = app.Configuration.GetValue("SeedData:Enabled", app.Environment.IsDevelopment());
    if (RuntimeMode.ShouldSeed(workerEnabled, seedDataEnabled))
    {
        await SeedData.SeedAsync(app);
    }
    else
    {
        await SeedData.EnsureCalendarTaskSchemaAsync(app);
        await SeedData.EnsureHrSchemaAsync(app);
        await SeedData.EnsureBudgetSearchSchemaAsync(app);
        await SeedData.EnsureCashCustodySchemaAsync(app);
        await SeedData.EnsureFinanceRepairEnhancementSchemaAsync(app);
        await SeedData.EnsureFinanceV2SchemaAsync(app);
        await SeedData.EnsureRepairReceiptSchemaAsync(app);
        await SeedData.EnsureDeliveryWorkboardSchemaAsync(app);
        await SeedData.EnsureSupplierOperationalStatusSchemaAsync(app);
        await SeedData.EnsureOwnerPurchaseInvoiceSchemaAsync(app);
        await SeedData.EnsureTradeInCreditSchemaAsync(app);
        await SeedData.EnsureBookingDepositSchemaAsync(app);
        await SeedData.EnsureLoanWorkflowSchemaAsync(app);
        await SeedData.EnsureVehiclePricingSchemaAsync(app);
        await SeedData.EnsureVehicleIntakeTimestampSchemaAsync(app);
    }

    await SeedData.EnsureOfficeAdminRoleAsync(app);
    await InsuranceSchema.EnsureAsync(app);
    await BankInvoiceSchema.EnsureAsync(app);
    await FacebookReelAnalytics.EnsureSchemaAsync(app);
    await SeedData.EnsureWhatsAppSchemaAsync(app);
    await WhatsAppWorkflowEvents.EnsureSchemaAsync(app);
    if (whatsappAssistant.Ready)
    {
        using var assistantScope = app.Services.CreateScope();
        await WhatsAppAssistantSchema.EnsureAsync(assistantScope.ServiceProvider.GetRequiredService<AppDbContext>());
    }
}

app.Run();

public partial class Program;

public sealed record StaffUserResponse(string Id, string Email, string DisplayName, string[] Roles, bool IsActive, BrokerGrade? BrokerGrade = null, string? WorkSchedule = null, string? EmploymentCategory = null);

public sealed record CreateStaffUserRequest(string Email, string DisplayName, string Password, string Role, string? WorkSchedule = null, string? EmploymentCategory = null);

public sealed record WeeklyScheduleRequest(string WorkSchedule);
public sealed record UpdateStaffUserRequest(string DisplayName, string? WorkSchedule = null, string? EmploymentCategory = null);

public sealed record ResetStaffPasswordRequest(string Password);

public sealed record UpdateStaffUserStatusRequest(bool IsActive);

public sealed record UpdateStaffUserRolesRequest(string[] Roles);

public sealed record HrLeaveDecisionRequest(HrLeaveStatus Status, string? DecisionNotes);
public sealed record HrPublicHolidayRequest(DateOnly Date, string? Name, bool IsSubstitute, string? SourceTitle, string? SourceUrl, string? Notes = null);
public sealed record HrLeaveCalculationPreviewRequest(string? StaffUserId, DateOnly StartDate, DateOnly EndDate, string StartSession = "AM", string EndSession = "PM");
public sealed record HrLeaveCalculationPreviewResponse(string StaffUserId, decimal Days, IReadOnlyList<DateOnly> ScheduledDates, IReadOnlyList<DateOnly> HolidayDates);
public sealed record HrLeaveAdjustmentResult(HrLeaveBalance Balance, HrLeaveAdjustment Adjustment);

internal static class HrBusinessClock
{
    private static readonly TimeZoneInfo KualaLumpurTimeZone = FindKualaLumpurTimeZone();

    public static DateOnly Today() => Today(DateTimeOffset.UtcNow);

    public static DateOnly Today(DateTimeOffset utcNow) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(utcNow, KualaLumpurTimeZone).DateTime);

    private static TimeZoneInfo FindKualaLumpurTimeZone()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById("Asia/Kuala_Lumpur");
        }
        catch (TimeZoneNotFoundException)
        {
            return TimeZoneInfo.FindSystemTimeZoneById("Singapore Standard Time");
        }
    }
}

internal static class StaffIdentity
{
    public static string CurrentUserId(HttpContext context) =>
        context.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
}

internal sealed record FinanceInvoiceIssueResult(PaymentRecord Payment, FinanceInvoice? Invoice, ValidationResult Validation);

internal static class FinanceApi
{
    public const string ActiveCollectionReferenceIndex = "UX_CollectionTransactions_ActiveMethod_NormalizedReference";

    public static Task<Dictionary<Guid, decimal>> ReservedDepositsByVehicleAsync(AppDbContext db) =>
        db.BookingDeposits.AsNoTracking()
        .Where(deposit => deposit.Status == BookingDepositStatus.Pending || deposit.Status == BookingDepositStatus.Confirmed)
        .GroupBy(deposit => deposit.VehicleId)
        .Select(group => new { VehicleId = group.Key, Amount = group.Sum(deposit => deposit.Amount) })
        .ToDictionaryAsync(row => row.VehicleId, row => row.Amount);

    public static bool IsUniqueViolation(DbUpdateException exception) =>
        exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };

    public static bool IsUniqueViolation(DbUpdateException exception, string constraintName) =>
        exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: var actualConstraint
        } && string.Equals(actualConstraint, constraintName, StringComparison.Ordinal);

    public static Task<Vehicle?> LockVehicleAsync(AppDbContext db, Guid vehicleId) =>
        db.Vehicles.FromSqlInterpolated($"SELECT * FROM \"Vehicles\" WHERE \"Id\" = {vehicleId} FOR UPDATE").SingleOrDefaultAsync();

    public static Task<PaymentRecord?> LockPaymentAsync(AppDbContext db, Guid paymentId) =>
        db.PaymentRecords.FromSqlInterpolated($"SELECT * FROM \"PaymentRecords\" WHERE \"Id\" = {paymentId} FOR UPDATE").SingleOrDefaultAsync();

    public static Task<CollectionTransaction?> LockCollectionAsync(AppDbContext db, Guid collectionId) =>
        db.CollectionTransactions.FromSqlInterpolated($"SELECT * FROM \"CollectionTransactions\" WHERE \"Id\" = {collectionId} FOR UPDATE").SingleOrDefaultAsync();

    internal sealed record CollectionVehicleLinks(Guid SalesVehicleId, Guid? TradeInVehicleId)
    {
        public Guid[] LockIds => TradeInVehicleId.HasValue ? [SalesVehicleId, TradeInVehicleId.Value] : [SalesVehicleId];
    }

    public static Task<CollectionVehicleLinks?> CollectionVehicleLinksAsync(AppDbContext db, Guid collectionId) =>
        db.CollectionTransactions.AsNoTracking().Where(collection => collection.Id == collectionId)
            .Join(db.PaymentRecords.AsNoTracking(), collection => collection.PaymentRecordId, payment => payment.Id,
                (collection, payment) => new CollectionVehicleLinks(payment.VehicleId, collection.TradeInVehicleId)).SingleOrDefaultAsync();

    public static Task<CashHandover?> LockCashHandoverAsync(AppDbContext db, Guid handoverId) =>
        db.CashHandovers.FromSqlInterpolated($"SELECT * FROM \"CashHandovers\" WHERE \"Id\" = {handoverId} FOR UPDATE").SingleOrDefaultAsync();

    public static async Task LockCollectionReferenceAsync(AppDbContext db, CollectionMethod method, string normalizedReference)
    {
        var lockKey = FinanceV2Rules.CollectionReferenceLockKey(method, normalizedReference);
        await db.Database.ExecuteSqlRawAsync(
            "SELECT pg_advisory_xact_lock(@lockKey)",
            new NpgsqlParameter("lockKey", lockKey));
    }

    public static async Task<object?> ReloadResponseAsync(AppDbContext db, Guid paymentId)
    {
        var payment = await db.PaymentRecords.AsNoTracking().FirstOrDefaultAsync(item => item.Id == paymentId);
        if (payment is null) return null;
        var invoice = await db.FinanceInvoices.AsNoTracking().FirstOrDefaultAsync(item => item.PaymentRecordId == paymentId);
        if (invoice is null) return null;
        var collections = await db.CollectionTransactions.AsNoTracking().Include(item => item.TradeInAllocation)
            .Where(item => item.PaymentRecordId == paymentId)
            .OrderByDescending(item => item.CreatedAt)
            .ToListAsync();
        return await ToResponseAsync(db, payment, invoice, collections);
    }

    public static async Task<object> ToResponseAsync(AppDbContext db, PaymentRecord payment, FinanceInvoice? invoice, IReadOnlyList<CollectionTransaction> collections) =>
        ToResponse(payment, invoice, collections, await BookingDeposits.UnlinkedAmountAsync(db, payment.VehicleId));

    public static object ToResponse(PaymentRecord payment, FinanceInvoice? invoice, IReadOnlyList<CollectionTransaction> collections, decimal reservedDeposit)
    {
        var summary = FinanceV2Rules.Summarize(payment, invoice, collections);
        object? invoiceSummary = invoice is null ? null : new
        {
            invoice.Id,
            invoice.PaymentRecordId,
            invoice.VehicleId,
            invoice.CustomerId,
            invoice.CustomerName,
            invoice.CustomerPhone,
            invoice.CustomerAddress,
            invoice.VehiclePlateNumber,
            invoice.VehicleDescription,
            invoice.InvoiceNumber,
            invoice.InvoiceDate,
            invoice.AccountingBook,
            invoice.Amount,
            invoice.SalesPrice,
            invoice.InterestAdditionalCharges,
            invoice.NcdAmount,
            invoice.WindscreenCharges,
            invoice.CreatedBy,
            invoice.CreatedAt,
            ContentUrl = $"/api/finance-invoices/{invoice.Id}/content"
        };

        return new
        {
            payment.Id,
            payment.VehicleId,
            payment.CustomerId,
            payment.SaleKind,
            payment.NettPrice,
            payment.CalculatedNettPrice,
            payment.NettPriceVariance,
            payment.NettPriceOverrideReason,
            payment.NettPriceOverrideRequestedBy,
            payment.NettPriceOverrideRequestedAt,
            payment.NettPriceOverrideApprovedBy,
            payment.NettPriceOverrideApprovedAt,
            payment.FormulaVersion,
            payment.FinanceWorkflowVersion,
            payment.Status,
            payment.ReceiptNumber,
            payment.InvoiceNumber,
            payment.BossChecked,
            payment.DocumentsPrepared,
            payment.ChecklistValidated,
            payment.SalesPrice,
            payment.InterestAdditionalCharges,
            payment.NcdAmount,
            payment.WindscreenCharges,
            payment.OutstationDeliveryDate,
            payment.BankName,
            payment.BankFollowUpDate,
            payment.CreatedAt,
            Invoice = invoiceSummary,
            Collections = collections,
            CollectedAmount = summary.CollectedAmount,
            BalanceAmount = summary.BalanceAmount,
            AvailableToAllocate = payment.FinanceWorkflowVersion == 2 ? Math.Max(0m, summary.AvailableToAllocate - reservedDeposit) : summary.AvailableToAllocate,
            UnlinkedDepositAmount = payment.FinanceWorkflowVersion == 2 ? reservedDeposit : 0m,
            ReceivableStatus = summary.ReceivableStatus
        };
    }

    public static async Task<FinanceInvoiceIssueResult> IssueInvoiceAsync(AppDbContext db, PaymentRecord payment, string actorUserId, DateTime now)
    {
        var existingInvoice = await db.FinanceInvoices.AsNoTracking().FirstOrDefaultAsync(item => item.PaymentRecordId == payment.Id);
        var deliveryStateValidation = FinanceV2Rules.ValidateInvoiceIssuanceDeliveryState(
            payment.VehicleId,
            await db.DeliverySchedules.AsNoTracking().Where(delivery => delivery.VehicleId == payment.VehicleId).ToListAsync());
        if (!deliveryStateValidation.IsValid) return new FinanceInvoiceIssueResult(payment, existingInvoice, deliveryStateValidation);
        var validation = FinanceV2Rules.ValidateInvoiceEligibility(payment, existingInvoice);
        if (!validation.IsValid) return new FinanceInvoiceIssueResult(payment, existingInvoice, validation);
        if (existingInvoice is not null)
        {
            var existingPayment = payment.InvoiceNumber == existingInvoice.InvoiceNumber
                ? payment
                : payment with { InvoiceNumber = existingInvoice.InvoiceNumber, DocumentsPrepared = true };
            if (!ReferenceEquals(existingPayment, payment)) db.Entry(payment).CurrentValues.SetValues(existingPayment);
            return new FinanceInvoiceIssueResult(existingPayment, existingInvoice, validation);
        }

        var vehicle = await db.Vehicles.AsNoTracking().FirstOrDefaultAsync(item => item.Id == payment.VehicleId);
        var vehiclePriceValidation = FinanceV2Rules.ValidateCanonicalVehicleForInvoice(payment, vehicle);
        if (!vehiclePriceValidation.IsValid) return new FinanceInvoiceIssueResult(payment, null, vehiclePriceValidation);
        var customer = payment.CustomerId is { } customerId
            ? await db.Customers.AsNoTracking().FirstOrDefaultAsync(item => item.Id == customerId)
            : null;
        if (vehicle is null || customer is null || vehicle.CustomerId != customer.Id)
        {
            return new FinanceInvoiceIssueResult(payment, null, new ValidationResult([
                new ValidationError("finance_canonical_buyer_required", "The invoice requires the vehicle's confirmed buyer and vehicle details.")
            ]));
        }

        var loans = await db.LoanApplications.AsNoTracking().Where(item => item.VehicleId == vehicle.Id).ToListAsync();
        var identity = SaleIdentificationRules.Identify(vehicle, customer.Id, loans, payment.SaleKind is not null);
        if (!identity.Validation.IsValid) return new FinanceInvoiceIssueResult(payment, null, identity.Validation);
        if (payment.SaleKind is not null && payment.SaleKind != identity.Kind)
            return new FinanceInvoiceIssueResult(payment, null, new ValidationResult([new ValidationError("finance_sale_changed", "The recorded sale type has changed. Review this sale before issuing its invoice.")]));
        if (identity.Kind == "Financed")
        {
            var signing = SaleIdentificationRules.ValidateSigning(loans, vehicle.Id, customer.Id, AutoCountDateRules.SingaporeAccountingDate(now));
            if (!signing.IsValid) return new FinanceInvoiceIssueResult(payment, null, signing);
        }
        var sequence = await db.Database.SqlQueryRaw<long>("SELECT nextval('\"FinanceInvoiceNumberSequence\"') AS \"Value\"").SingleAsync();
        var invoiceNumber = FinanceInvoiceFactory.NumberFor(now, sequence);
        var lender = await FinanceInvoiceLender.FindAtIssueAsync(db, payment, customer.Id, now);
        var invoice = FinanceInvoiceFactory.Create(payment, vehicle, customer, invoiceNumber, actorUserId, now) with { LoanBankName = lender };
        var updatedPayment = FinanceV2Rules.MarkInvoiceGenerated(payment, invoiceNumber);
        db.Entry(payment).CurrentValues.SetValues(updatedPayment);
        db.FinanceInvoices.Add(invoice);
        return new FinanceInvoiceIssueResult(updatedPayment, invoice, validation);
    }

    public static async Task<object> ApplyCollectionMutationAsync(AppDbContext db, CollectionTransaction changedCollection)
    {
        var payment = await db.PaymentRecords.FirstAsync(item => item.Id == changedCollection.PaymentRecordId);
        var invoice = await db.FinanceInvoices.AsNoTracking().FirstOrDefaultAsync(item => item.PaymentRecordId == payment.Id);
        var collections = await db.CollectionTransactions.Include(item => item.TradeInAllocation)
            .Where(item => item.PaymentRecordId == payment.Id)
            .OrderByDescending(item => item.CreatedAt)
            .ToListAsync();
        // Use the locked mutation value explicitly; this avoids depending on query identity resolution for an unsaved status change.
        collections = collections.Where(item => item.Id != changedCollection.Id)
            .Append(changedCollection)
            .OrderByDescending(item => item.CreatedAt)
            .ToList();
        var updatedPayment = payment with { Status = FinanceV2Rules.DerivePaymentStatus(payment, collections) };
        db.Entry(payment).CurrentValues.SetValues(updatedPayment);

        var allPayments = await db.PaymentRecords.AsNoTracking().ToListAsync();
        allPayments = allPayments.Where(item => item.Id != payment.Id).Append(updatedPayment).ToList();
        var loans = await db.LoanApplications.AsNoTracking().ToListAsync();
        var deliveries = await db.DeliverySchedules.AsNoTracking().Where(delivery => delivery.VehicleId == payment.VehicleId).ToListAsync();
        var vehicle = await db.Vehicles.FirstAsync(item => item.Id == payment.VehicleId);
        var updatedVehicle = WorkflowStatusRules.ApplyWorkflowStatus(
            vehicle,
            loans,
            allPayments,
            deliveries,
            invoice is null ? [] : [invoice],
            collections);
        db.Entry(vehicle).CurrentValues.SetValues(updatedVehicle);

        return await ToResponseAsync(db, updatedPayment, invoice, collections);
    }
}

internal static class CashCustodyApi
{
    public static async Task<CashHandoverRegisterItem> ToRegisterItemAsync(
        AppDbContext db,
        CashHandover handover,
        UserManager<AppUser> userManager) =>
        (await ToRegisterItemsAsync(db, [handover], userManager)).Single();

    public static async Task<IReadOnlyList<CashHandoverRegisterItem>> ToRegisterItemsAsync(
        AppDbContext db,
        IReadOnlyList<CashHandover> handovers,
        UserManager<AppUser> userManager)
    {
        if (handovers.Count == 0) return [];
        var paymentIds = handovers.Where(item => item.PaymentRecordId.HasValue).Select(item => item.PaymentRecordId!.Value).Distinct().ToList();
        var collectionIds = handovers.Where(item => item.CollectionTransactionId.HasValue).Select(item => item.CollectionTransactionId!.Value).Distinct().ToList();
        var vehicleIds = handovers.Select(item => item.VehicleId).Distinct().ToList();
        var customerIds = handovers.Select(item => item.CustomerId).Distinct().ToList();
        var payments = await db.PaymentRecords.AsNoTracking().Where(item => paymentIds.Contains(item.Id)).ToDictionaryAsync(item => item.Id);
        var collections = await db.CollectionTransactions.AsNoTracking().Where(item => collectionIds.Contains(item.Id)).ToDictionaryAsync(item => item.Id);
        var vehicles = await db.Vehicles.AsNoTracking().Where(item => vehicleIds.Contains(item.Id)).ToDictionaryAsync(item => item.Id);
        var customers = await db.Customers.AsNoTracking().Where(item => customerIds.Contains(item.Id)).ToDictionaryAsync(item => item.Id);
        var actorIds = handovers.SelectMany(item => new[]
            {
                item.CollectedByUserId,
                item.HandedOverByUserId,
                item.HandedOverToUserId,
                item.AcceptedByUserId,
                item.RejectedByUserId
            })
            .Where(item => !string.IsNullOrWhiteSpace(item))
            .Select(item => item!)
            .Distinct()
            .ToList();
        var actors = await userManager.Users.AsNoTracking()
            .Where(item => actorIds.Contains(item.Id))
            .ToDictionaryAsync(
                item => item.Id,
                item => string.IsNullOrWhiteSpace(item.DisplayName) ? item.Email ?? item.UserName ?? item.Id : item.DisplayName.Trim());

        var receiptIds = handovers.Where(item => item.OfficialReceiptId.HasValue).Select(item => item.OfficialReceiptId!.Value).ToArray();
        var voidedReceipts = await db.OfficialReceipts.AsNoTracking()
            .Where(item => receiptIds.Contains(item.Id) && item.IsVoided).Select(item => item.Id).ToHashSetAsync();
        return handovers.Select(handover => CashHandoverRegisterFactory.Create(
            handover,
            handover.PaymentRecordId is { } paymentId ? payments.GetValueOrDefault(paymentId) : null,
            handover.CollectionTransactionId is { } collectionId ? collections.GetValueOrDefault(collectionId) : null,
            vehicles.GetValueOrDefault(handover.VehicleId),
            customers.GetValueOrDefault(handover.CustomerId),
            actors) with { OfficialReceiptVoided = handover.OfficialReceiptId.HasValue && voidedReceipts.Contains(handover.OfficialReceiptId.Value) }).ToList();
    }
}

internal static class PurchaseInvoiceConcurrencyLock
{
    public static Task AcquireAsync(AppDbContext db, Guid purchaseInvoiceId)
    {
        var resourceKey = $"purchase-invoice:{purchaseInvoiceId:D}";
        return db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({resourceKey}, 0))");
    }

    public static async Task<IDbContextTransaction> BeginAsync(AppDbContext db, Guid purchaseInvoiceId)
    {
        var transaction = await db.Database.BeginTransactionAsync();
        try
        {
            await AcquireAsync(db, purchaseInvoiceId);
            return transaction;
        }
        catch
        {
            await transaction.DisposeAsync();
            throw;
        }
    }
}

internal static class DeliveryConcurrencyLock
{
    public static Task<Guid?> FindVehicleIdAsync(AppDbContext db, Guid deliveryId) =>
        db.DeliverySchedules.AsNoTracking()
            .Where(delivery => delivery.Id == deliveryId)
            .Select(delivery => (Guid?)delivery.VehicleId)
            .FirstOrDefaultAsync();

    public static Task<IDbContextTransaction> BeginVehiclesAsync(AppDbContext db, IEnumerable<Guid> vehicleIds) =>
        BeginAsync(db, vehicleIds, null);

    public static Task<IDbContextTransaction> BeginDeliveryAsync(AppDbContext db, Guid vehicleId, Guid deliveryId) =>
        BeginAsync(db, [vehicleId], DeliveryMutationRules.DeliveryAdvisoryLockKey(deliveryId));

    public static Task<IDbContextTransaction> BeginLoanAsync(AppDbContext db, Guid vehicleId, Guid loanId) =>
        BeginAsync(db, [vehicleId], LoanDecisionRules.LoanAdvisoryLockKey(loanId));

    public static Task<IDbContextTransaction> BeginRepairReceiptAsync(AppDbContext db, Guid vehicleId, Guid documentId) =>
        BeginAsync(db, [vehicleId], $"repair-receipt-document:{documentId:D}");

    public static async Task<IDbContextTransaction> BeginOcrJobAsync(AppDbContext db, Guid jobId)
    {
        var transaction = await db.Database.BeginTransactionAsync();
        try
        {
            await AcquireAsync(db, $"ocr-job:{jobId:D}");
            return transaction;
        }
        catch
        {
            await transaction.DisposeAsync();
            throw;
        }
    }

    public static Task AcquireDeliveryAsync(AppDbContext db, Guid deliveryId) =>
        AcquireAsync(db, DeliveryMutationRules.DeliveryAdvisoryLockKey(deliveryId));

    public static Task AcquireVehicleAsync(AppDbContext db, Guid vehicleId) =>
        AcquireAsync(db, DeliveryMutationRules.VehicleAdvisoryLockKey(vehicleId));

    public static Task AcquireSupplierInvoiceReferencesAsync(AppDbContext db) =>
        AcquireAsync(db, "supplier-invoice-references");

    private static async Task<IDbContextTransaction> BeginAsync(AppDbContext db, IEnumerable<Guid> vehicleIds, string? secondaryResourceKey)
    {
        var transaction = await db.Database.BeginTransactionAsync();
        try
        {
            foreach (var vehicleId in DeliveryMutationRules.OrderedVehicleLockIds(vehicleIds))
            {
                await AcquireAsync(db, DeliveryMutationRules.VehicleAdvisoryLockKey(vehicleId));
            }
            if (!string.IsNullOrWhiteSpace(secondaryResourceKey)) await AcquireAsync(db, secondaryResourceKey);
            return transaction;
        }
        catch
        {
            await transaction.DisposeAsync();
            throw;
        }
    }

    private static Task AcquireAsync(AppDbContext db, string resourceKey) =>
        db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({resourceKey}, 0))");
}

internal static class CustomerIdentityConcurrencyLock
{
    public static async Task<IDbContextTransaction> BeginAsync(AppDbContext db, Customer customer)
    {
        var transaction = await db.Database.BeginTransactionAsync();
        try
        {
            await AcquireAsync(db, customer);
            return transaction;
        }
        catch
        {
            await transaction.DisposeAsync();
            throw;
        }
    }

    public static async Task AcquireAsync(AppDbContext db, Customer customer, CancellationToken cancellationToken = default)
    {
        if (!db.Database.IsNpgsql()) return;
        var keys = new[]
        {
            (Type: "ic", Value: ContactRules.NormalizeIcNumber(customer.IcNumber)),
            (Type: "phone", Value: ContactRules.NormalizePhone(customer.Phone))
        };
        foreach (var key in keys.Where(key => key.Value.Length > 0).OrderBy(key => key.Type).ThenBy(key => key.Value, StringComparer.Ordinal))
        {
            var resourceKey = $"customer-identity:{key.Type}:{key.Value}";
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({resourceKey}, 0))", cancellationToken);
        }
    }
}

internal sealed record DeliveryPicResolution(AppUser? User, string? DisplayName, ValidationResult Validation);

internal static class DeliveryStaffDirectory
{
    public static async Task<IReadOnlyList<DeliveryPicOption>> GetPicOptionsAsync(UserManager<AppUser> userManager)
    {
        var users = await userManager.Users.AsNoTracking().OrderBy(user => user.DisplayName).ToListAsync();
        var options = new List<DeliveryPicOption>();
        foreach (var user in users)
        {
            if (!IsActive(user)) continue;
            var roles = await userManager.GetRolesAsync(user);
            if (!roles.Any(role => role is "Delivery" or "BossAdmin")) continue;
            options.Add(new DeliveryPicOption(user.Id, DisplayName(user)));
        }
        return options;
    }

    public static async Task<DeliveryPicResolution> ResolvePicAsync(string? userId, UserManager<AppUser> userManager)
    {
        if (string.IsNullOrWhiteSpace(userId))
        {
            return Invalid("delivery_pic_user_required", "Select an active Delivery staff member as PIC.");
        }
        var user = await userManager.FindByIdAsync(userId);
        if (user is null || !IsActive(user))
        {
            return Invalid("delivery_pic_user_invalid", "Selected delivery PIC does not exist or is inactive.");
        }
        var roles = await userManager.GetRolesAsync(user);
        if (!roles.Any(role => role is "Delivery" or "BossAdmin"))
        {
            return Invalid("delivery_pic_role_invalid", "Selected PIC must have Delivery or Admin access.");
        }
        return new DeliveryPicResolution(user, DisplayName(user), new ValidationResult([]));
    }

    private static bool IsActive(AppUser user) => user.LockoutEnd is null || user.LockoutEnd <= DateTimeOffset.UtcNow;
    private static string DisplayName(AppUser user) => string.IsNullOrWhiteSpace(user.DisplayName) ? user.Email ?? user.UserName ?? user.Id : user.DisplayName.Trim();
    private static DeliveryPicResolution Invalid(string code, string message) =>
        new(null, null, new ValidationResult([new ValidationError(code, message)]));
}

internal static class DeliveryActivityAudit
{
    public static DeliveryActivity Create(Guid deliveryId, HttpContext context, string summary, string action) => new()
    {
        DeliveryScheduleId = deliveryId,
        Action = action,
        ActorUserId = StaffIdentity.CurrentUserId(context),
        ActorName = AuditTrail.ActorFrom(context.User),
        Summary = summary.Trim(),
        CreatedAt = DateTime.UtcNow
    };
}

internal static class DeliveryInvoiceRequestResolution
{
    public static async Task ResolveForVehicleAsync(AppDbContext db, Guid vehicleId, HttpContext context)
    {
        var canonicalCustomerId = await db.Vehicles.AsNoTracking()
            .Where(vehicle => vehicle.Id == vehicleId)
            .Select(vehicle => vehicle.CustomerId)
            .FirstOrDefaultAsync();
        if (!canonicalCustomerId.HasValue ||
            !await db.Customers.AsNoTracking().AnyAsync(customer => customer.Id == canonicalCustomerId.Value)) return;
        var openRequestIds = await db.DeliverySchedules.AsNoTracking()
            .Where(delivery =>
                delivery.VehicleId == vehicleId &&
                delivery.Status != DeliveryStatus.Released &&
                delivery.Status != DeliveryStatus.Cancelled &&
                delivery.InvoiceUpdateRequestedAt.HasValue &&
                (!delivery.InvoiceUpdateResolvedAt.HasValue || delivery.InvoiceUpdateResolvedAt < delivery.InvoiceUpdateRequestedAt))
            .Select(delivery => delivery.Id)
            .OrderBy(id => id)
            .ToListAsync();
        var resolvedAt = DateTime.UtcNow;
        foreach (var deliveryId in openRequestIds)
        {
            await DeliveryConcurrencyLock.AcquireDeliveryAsync(db, deliveryId);
            var delivery = await db.DeliverySchedules.FirstOrDefaultAsync(item => item.Id == deliveryId);
            if (delivery is null ||
                delivery.CustomerId != canonicalCustomerId ||
                !DeliveryWorkboardRules.IsActive(delivery) ||
                !DeliveryWorkboardRules.HasOpenInvoiceUpdateRequest(delivery)) continue;
            var updated = delivery with
            {
                InvoiceUpdateResolvedAt = resolvedAt,
                InvoiceUpdateResolvedByUserId = StaffIdentity.CurrentUserId(context)
            };
            db.Entry(delivery).CurrentValues.SetValues(updated);
            db.DeliveryActivities.Add(DeliveryActivityAudit.Create(delivery.Id, context, "Finance updated payment or invoice data and resolved the request", "InvoiceUpdateResolved"));
            ApiAudit.Add(db, context.User, "delivery.invoiceUpdateResolved", nameof(DeliverySchedule), delivery.Id);
        }
    }
}

internal static class DeliveryPaymentScheduleSync
{
    public static async Task ApplyAsync(AppDbContext db, DeliverySchedule changedDelivery)
    {
        var deliveries = (await db.DeliverySchedules.AsNoTracking()
                .Where(delivery => delivery.VehicleId == changedDelivery.VehicleId)
                .ToListAsync())
            .Where(delivery => delivery.Id != changedDelivery.Id)
            .Append(changedDelivery)
            .ToList();
        var authoritativeDate = DeliveryMutationRules.AuthoritativeOutstationDate(changedDelivery.VehicleId, deliveries);
        var payments = await db.PaymentRecords.Where(payment => payment.VehicleId == changedDelivery.VehicleId).ToListAsync();
        foreach (var payment in payments)
        {
            db.Entry(payment).CurrentValues.SetValues(payment with { OutstationDeliveryDate = authoritativeDate });
        }
    }
}

public sealed record OcrReviewRequest(OcrReviewedResult Result, string? Notes);

internal static class StockMovementAudit
{
    public static void AddInitial(AppDbContext db, Vehicle vehicle, System.Security.Claims.ClaimsPrincipal actor, string reason)
    {
        Add(db, vehicle.Id, "Status", "", vehicle.Status.ToString(), actor, reason);
        Add(db, vehicle.Id, "StockOwner", "", vehicle.StockOwner.ToString(), actor, reason);
        Add(db, vehicle.Id, "BossConfirmed", "", vehicle.BossConfirmed.ToString(), actor, reason);
        Add(db, vehicle.Id, "IsPublic", "", vehicle.IsPublic.ToString(), actor, reason);
        if (!string.IsNullOrWhiteSpace(vehicle.StockLocation)) Add(db, vehicle.Id, "StockLocation", "", vehicle.StockLocation, actor, reason);
    }

    public static void AddChanges(AppDbContext db, Vehicle before, Vehicle after, System.Security.Claims.ClaimsPrincipal actor, string reason)
    {
        AddIfChanged(db, after.Id, "Status", before.Status.ToString(), after.Status.ToString(), actor, reason);
        AddIfChanged(db, after.Id, "StockOwner", before.StockOwner.ToString(), after.StockOwner.ToString(), actor, reason);
        AddIfChanged(db, after.Id, "StockLocation", before.StockLocation, after.StockLocation, actor, reason);
        AddIfChanged(db, after.Id, "PlateNumber", before.PlateNumber, after.PlateNumber, actor, reason);
        AddIfChanged(db, after.Id, "ChassisNumber", before.ChassisNumber, after.ChassisNumber, actor, reason);
        AddIfChanged(db, after.Id, "EngineNumber", before.EngineNumber, after.EngineNumber, actor, reason);
        AddIfChanged(db, after.Id, "Make", before.Make, after.Make, actor, reason);
        AddIfChanged(db, after.Id, "Model", before.Model, after.Model, actor, reason);
        AddIfChanged(db, after.Id, "Year", before.Year.ToString(), after.Year.ToString(), actor, reason);
        AddIfChanged(db, after.Id, "SellingPrice", before.SellingPrice.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture), after.SellingPrice.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture), actor, reason);
        AddIfChanged(db, after.Id, "BossConfirmed", before.BossConfirmed.ToString(), after.BossConfirmed.ToString(), actor, reason);
        AddIfChanged(db, after.Id, "IsPublic", before.IsPublic.ToString(), after.IsPublic.ToString(), actor, reason);
    }

    private static void AddIfChanged(AppDbContext db, Guid vehicleId, string fieldName, string? previousValue, string? newValue, System.Security.Claims.ClaimsPrincipal actor, string reason)
    {
        if (string.Equals(previousValue ?? "", newValue ?? "", StringComparison.Ordinal)) return;
        Add(db, vehicleId, fieldName, previousValue ?? "", newValue ?? "", actor, reason);
    }

    private static void Add(AppDbContext db, Guid vehicleId, string fieldName, string previousValue, string newValue, System.Security.Claims.ClaimsPrincipal actor, string reason) =>
        db.StockMovements.Add(new StockMovement
        {
            VehicleId = vehicleId,
            FieldName = fieldName,
            PreviousValue = previousValue,
            NewValue = newValue,
            Reason = reason,
            Actor = AuditTrail.ActorFrom(actor)
        });
}

internal static class ApiAudit
{
    public static void Add(AppDbContext db, System.Security.Claims.ClaimsPrincipal actor, string action, string entityName, Guid entityId) =>
        Add(db, AuditTrail.ActorFrom(actor), action, entityName, entityId);

    public static void Add(AppDbContext db, string actor, string action, string entityName, Guid entityId) =>
        db.AuditLogs.Add(AuditTrail.Record(actor, action, entityName, entityId, DateTime.UtcNow));
}

internal static class OcrJobResponses
{
    public static object ToResponse(OcrJob job) => new
    {
        job.Id,
        job.DocumentId,
        job.Category,
        job.Status,
        job.Progress,
        Result = string.IsNullOrWhiteSpace(job.ResultJson) ? null : JsonSerializer.Deserialize<OcrExtractionResult>(job.ResultJson),
        job.Warnings,
        job.CreatedAt,
        job.CompletedAt,
        job.ReviewDecision,
        job.ReviewNotes,
        job.ReviewedBy,
        job.ReviewedAt,
        ReviewedResult = string.IsNullOrWhiteSpace(job.ReviewedResultJson) ? null : JsonSerializer.Deserialize<OcrReviewedResult>(job.ReviewedResultJson),
        ReviewChanges = string.IsNullOrWhiteSpace(job.ReviewChangesJson) ? [] : JsonSerializer.Deserialize<IReadOnlyList<OcrReviewChange>>(job.ReviewChangesJson) ?? [],
        job.ComparedFieldCount,
        job.CorrectFieldCount
    };

    public static object ToVehicleResponse(OcrJob job, DocumentBlob document) => new
    {
        job.Id,
        job.DocumentId,
        job.Category,
        job.Status,
        job.Progress,
        Result = string.IsNullOrWhiteSpace(job.ResultJson) ? null : JsonSerializer.Deserialize<OcrExtractionResult>(job.ResultJson),
        job.Warnings,
        job.CreatedAt,
        job.CompletedAt,
        job.ReviewDecision,
        job.ReviewNotes,
        job.ReviewedBy,
        job.ReviewedAt,
        ReviewedResult = string.IsNullOrWhiteSpace(job.ReviewedResultJson) ? null : JsonSerializer.Deserialize<OcrReviewedResult>(job.ReviewedResultJson),
        ReviewChanges = string.IsNullOrWhiteSpace(job.ReviewChangesJson) ? [] : JsonSerializer.Deserialize<IReadOnlyList<OcrReviewChange>>(job.ReviewChangesJson) ?? [],
        job.ComparedFieldCount,
        job.CorrectFieldCount,
        Document = new
        {
            document.Id,
            document.FileName,
            document.MimeType,
            document.Category,
            document.OwnershipType,
            document.CustomerId,
            document.OwnerId,
            document.Checksum,
            document.UploadedBy,
            document.UploadedAt
        }
    };
}

internal static class RepairCorrectionText
{
    public static bool Same(string? left, string? right) => !string.IsNullOrWhiteSpace(left) && !string.IsNullOrWhiteSpace(right)
        && string.Equals(string.Join(" ", left.Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)), string.Join(" ", right.Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)), StringComparison.OrdinalIgnoreCase);
}
