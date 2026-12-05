using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using YSHeng.Api.Domain;

namespace YSHeng.Api.Features;

// Configuration is an operator-reviewed approval manifest, not a claim that drafts are approved.
// Classes deliberately avoid generated ToString() implementations that could reveal credentials.
public sealed class WhatsAppDispatchOptions
{
    public bool CaptureEnabled { get; init; }
    public bool SendingEnabled { get; init; }
    public bool StaffCaptureEnabled { get; init; }
    public bool StaffSendingEnabled { get; init; }
    public bool InvitationEnabled { get; init; }
    public bool WebhookEnabled { get; init; }
    public bool SenderApproved { get; init; }
    public string SenderApprovalEvidence { get; init; } = "";
    public string GraphApiVersion { get; init; } = "";
    public string PhoneNumberId { get; init; } = "";
    public string BusinessAccountId { get; init; } = "";
    public string AccessToken { get; init; } = "";
    public string AppSecret { get; init; } = "";
    public string VerifyToken { get; init; } = "";
    // Legacy configuration remains bindable but is inert; provider attempts are not billed messages.
    public string BudgetOwner { get; init; } = "";
    private int dailyAttemptLimit;
    public int DailyAttemptLimit { get => dailyAttemptLimit; init => dailyAttemptLimit = value; }
    public long MonthlyBudgetSen { get; init; }
    public long MaximumCostPerAttemptSen { get; init; }
    public bool CostCeilingConfirmed { get; init; }
    public WhatsAppApprovedTemplate[] Templates { get; init; } = [];
    public WhatsAppDebtRecoveryGroupOptions DebtRecoveryGroup { get; init; } = new();

    internal bool IndividualWebhookEnabled => CaptureEnabled || StaffCaptureEnabled || InvitationEnabled;
    public bool WebhookReady => (IndividualWebhookEnabled || DebtRecoveryGroup.Configured) && WebhookEnabled &&
        Id(PhoneNumberId) && Id(BusinessAccountId) && Secret(AppSecret) && Secret(VerifyToken);

    // Preserve the customer rollout's all-template manifest requirement.
    private WhatsAppApprovedTemplate[] LegacyTemplates => Templates.Where(template => !WhatsAppReminderV2.Known(template.Key) &&
        template.Key is not (WhatsAppInspectionAttachment.TemplateKey or WhatsAppLeaveSubmission.TemplateKey or WhatsAppDebtRecoveryGroup.TemplateKey)).ToArray();
    private bool CustomerConfigured => CaptureEnabled && SendingEnabled && TransportConfigured && LegacyTemplates.Length > 0 &&
        LegacyTemplates.All(template => template.Valid) &&
        LegacyTemplates.Select(template => (template.Key, template.Language)).Distinct().Count() == LegacyTemplates.Length;
    public bool Ready => CustomerConfigured && TransportReady;
    public bool StaffSenderReady => StaffCaptureEnabled && StaffSendingEnabled && TransportReady;
    public bool StaffReady => StaffSenderReady && StaffTemplateConfigured;
    public bool InvitationSenderReady => InvitationEnabled && TransportReady;
    public bool InvitationReady => InvitationSenderReady && HasTemplate(WhatsAppStaffInvitation.TemplateKey);

    internal bool DebtRecoveryGroupConfigured => DebtRecoveryGroup.Configured && TransportConfigured;
    internal bool DebtRecoveryGroupReady => DebtRecoveryGroupConfigured && DailyAttemptLimit > 0;

    internal bool DispatchConfigured => CustomerConfigured || DebtRecoveryGroupConfigured ||
        (StaffCaptureEnabled && StaffSendingEnabled && TransportConfigured && StaffTemplateConfigured) ||
        (InvitationEnabled && TransportConfigured && HasTemplate(WhatsAppStaffInvitation.TemplateKey));

    internal bool TransportConfigured => WebhookReady && SenderApproved && Evidence(SenderApprovalEvidence) &&
        Regex.IsMatch(GraphApiVersion, @"\Av[0-9]{1,3}\.0\z") && Secret(AccessToken);

    private bool TransportReady => TransportConfigured && DailyAttemptLimit > 0;

    internal WhatsAppDispatchOptions WithLimits(WhatsAppDispatchLimits limits)
    {
        var copy = (WhatsAppDispatchOptions)MemberwiseClone();
        copy.dailyAttemptLimit = limits.DailyAttemptLimit;
        return copy;
    }

    public WhatsAppApprovedTemplate? TemplateFor(WhatsAppOutbox item) =>
        item.Audience == WhatsAppDebtRecoveryGroup.Audience
            ? DebtRecoveryGroupReady && WhatsAppDebtRecoveryGroup.Matches(DebtRecoveryGroup, item) ? DebtRecoveryGroup.Template : null
            : TemplateFor(item.TemplateVersion, item.Language);

    public WhatsAppApprovedTemplate? TemplateFor(string key, string language)
    {
        var matches = Templates.Where(template => template.Key == key && template.Language == language).Take(2).ToArray();
        return matches.Length == 1 && matches[0].Valid ? matches[0] : null;
    }

    private bool StaffTemplateConfigured => HasTemplate("staff_notice_v1") || HasTemplate(WhatsAppInspectionAttachment.TemplateKey) ||
        TemplateFor(WhatsAppLeaveSubmission.TemplateKey, "en_US") is not null;

    private bool HasTemplate(string key) => TemplateFor(key, "ms") is not null || TemplateFor(key, "en_US") is not null;

    public WhatsAppTemplateReadiness TemplateReadiness(string key, string language)
    {
        var matches = Templates.Where(template => template.Key == key && template.Language == language).Take(2).ToArray();
        var issues = new List<string>();
        if (matches.Length == 0) issues.Add("Template is not configured for this language.");
        else if (matches.Length > 1) issues.Add("Duplicate template entries exist for this language.");
        else
        {
            if (!matches[0].Approved) issues.Add("Template approval flag is off.");
            if (!matches[0].ValidName) issues.Add("Template name is missing or invalid.");
            if (key == WhatsAppInspectionAttachment.TemplateKey && matches[0].HeaderFormat != "DOCUMENT")
                issues.Add("Inspection attachment template requires an approved DOCUMENT header.");
            if (!matches[0].ValidProviderLanguage) issues.Add("Template provider language is invalid.");
            if (!Evidence(matches[0].ApprovalEvidence)) issues.Add("Template approval evidence is missing or invalid.");
            if (WhatsAppReminderV2.Known(key) && !WhatsAppReminderV2.ValidManifest(matches[0]))
                issues.Add("V2 template name, static body or Portal button approval does not match the contract.");
        }
        return new(language, issues.Count == 0, issues, key);
    }

    public IReadOnlyList<string> StaffSenderIssues()
    {
        var issues = new List<string>();
        if (!StaffCaptureEnabled) issues.Add("Staff WhatsApp capture is disabled.");
        if (!StaffSendingEnabled) issues.Add("Staff WhatsApp sending is disabled.");
        if (!WebhookEnabled) issues.Add("WhatsApp webhook is disabled.");
        if (!Id(PhoneNumberId)) issues.Add("Meta phone number ID is missing or invalid.");
        if (!Id(BusinessAccountId)) issues.Add("Meta business account ID is missing or invalid.");
        if (!Secret(AppSecret)) issues.Add("Webhook app secret is missing or invalid.");
        if (!Secret(VerifyToken)) issues.Add("Webhook verify token is missing or invalid.");
        if (!SenderApproved) issues.Add("Sender approval flag is off.");
        if (!Evidence(SenderApprovalEvidence)) issues.Add("Sender approval evidence is missing or invalid.");
        if (!Regex.IsMatch(GraphApiVersion, @"\Av[0-9]{1,3}\.0\z")) issues.Add("Graph API version is missing or invalid.");
        if (!Secret(AccessToken)) issues.Add("Graph API access token is missing or invalid.");
        if (DailyAttemptLimit <= 0) issues.Add("Daily provider-attempt limit must be positive.");
        return issues;
    }

    private static bool Id(string value) => Regex.IsMatch(value, @"\A[0-9]{1,32}\z");
    private static bool Secret(string value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 4096 && !value.Any(char.IsWhiteSpace);
    internal static bool Evidence(string value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 160 && !value.Any(char.IsControl);
}

public sealed record WhatsAppTemplateReadiness(string Language, bool Ready, IReadOnlyList<string> Issues, string? TemplateKey = null);

public sealed class WhatsAppApprovedTemplate
{
    public string Key { get; init; } = "";
    public string Name { get; init; } = "";
    public string Language { get; init; } = "";
    public string ProviderLanguage { get; init; } = "";
    public string EffectiveProviderLanguage => ProviderLanguage.Length == 0 ? Language : ProviderLanguage;
    public bool ValidProviderLanguage => EffectiveProviderLanguage == Language ||
        ((Key is "staff_notice_v1" or WhatsAppInspectionAttachment.TemplateKey or WhatsAppLeaveSubmission.TemplateKey || WhatsAppReminderV2.Known(Key)) && Language == "en_US" && EffectiveProviderLanguage == "en");
    public bool Approved { get; init; }
    public string ApprovalEvidence { get; init; } = "";
    // V2 approval attests the exact static body and static Portal button destination.
    public string BodyText { get; init; } = "";
    public string HeaderFormat { get; init; } = "";
    public string PortalUrl { get; init; } = "";
    public bool ValidName => Regex.IsMatch(Name, @"\A[a-z][a-z0-9_]{0,79}\z");
    public bool Valid => Approved && (Key is "enquiry_ack_v1" or "business_update_v1" or "receipt_ready_v1" or "staff_notice_v1" or "staff_invite_v1" ||
        Key == WhatsAppInspectionAttachment.TemplateKey && HeaderFormat == "DOCUMENT" ||
        Key == WhatsAppLeaveSubmission.TemplateKey && Name == WhatsAppLeaveSubmission.TemplateKey && Language == "en_US" && HeaderFormat.Length == 0 ||
        WhatsAppInsurance.ValidManifest(this) || WhatsAppDebtRecoveryGroup.ValidManifest(this) ||
        WhatsAppReminderV2.Known(Key) && WhatsAppReminderV2.ValidManifest(this)) &&
        Language is "ms" or "en_US" && ValidName && ValidProviderLanguage &&
        WhatsAppDispatchOptions.Evidence(ApprovalEvidence);
}

public sealed record WhatsAppSendResult(string Outcome, string? MessageId = null, int? HttpStatusCode = null);

public sealed class WhatsAppTemplateSender : IDisposable
{
    private readonly HttpClient httpClient;
    public WhatsAppTemplateSender() : this(new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
        { Timeout = TimeSpan.FromSeconds(30) }) { }
    internal WhatsAppTemplateSender(HttpClient httpClient) => this.httpClient = httpClient;
    public void Dispose() => httpClient.Dispose();

    public Task<WhatsAppSendResult> SendAsync(WhatsAppDispatchOptions options, WhatsAppOutbox item, CancellationToken ct = default) =>
        SendCoreAsync(options, item, null, ct);

    public async Task<WhatsAppSendResult> SendAttachmentAsync(WhatsAppDispatchOptions options, WhatsAppOutbox item,
        byte[] pdf, Func<CancellationToken, Task<bool>> stillEligible, CancellationToken ct = default, string mimeType = "application/pdf")
    {
        if (WhatsAppInsurance.IsDocument(item) ? !options.Ready : !options.StaffSenderReady || item.Audience != "Staff") return new("Disabled");
        if ((item.TemplateVersion != WhatsAppInspectionAttachment.TemplateKey && !WhatsAppInsurance.IsDocument(item)) || options.TemplateFor(item)?.HeaderFormat != (item.TemplateVersion == WhatsAppInsurance.ImageTemplate ? "IMAGE" : "DOCUMENT"))
            return new("TemplateNotApproved");
        var image = item.TemplateVersion == WhatsAppInsurance.ImageTemplate;
        if (image ? !WhatsAppInsurance.Sendable(new InsuranceAttachment { MimeType = mimeType, FileName = mimeType == "image/png" ? "evidence.png" : "evidence.jpg", Content = pdf }) || mimeType == "application/pdf" : mimeType != "application/pdf" || !WhatsAppInspectionAttachment.ValidPdf(pdf)) return new("Suppressed");
        using var upload = new HttpRequestMessage(HttpMethod.Post,
            $"https://graph.facebook.com/{options.GraphApiVersion}/{options.PhoneNumberId}/media");
        upload.Headers.Authorization = new AuthenticationHeaderValue("Bearer", options.AccessToken);
        using var multipart = new MultipartFormDataContent();
        multipart.Add(new StringContent("whatsapp"), "messaging_product");
        multipart.Add(new StringContent(mimeType), "type");
        var file = new ByteArrayContent(pdf);
        file.Headers.ContentType = new MediaTypeHeaderValue(mimeType);
        multipart.Add(file, "file", image ? "insurance-image" + (mimeType == "image/png" ? ".png" : ".jpg") : "document.pdf");
        upload.Content = multipart;
        try
        {
            using var response = await httpClient.SendAsync(upload, HttpCompletionOption.ResponseHeadersRead, ct);
            await response.Content.LoadIntoBufferAsync(WhatsAppWebhookProbe.MaxBodyBytes, ct);
            if (!response.IsSuccessStatusCode) return new("Rejected", HttpStatusCode: (int)response.StatusCode);
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            if (!json.RootElement.TryGetProperty("id", out var id) || id.ValueKind != JsonValueKind.String ||
                id.GetString() is not { } mediaId || !Regex.IsMatch(mediaId, @"\A[0-9]{1,128}\z")) return new("Rejected");
            if (!await stillEligible(ct)) return new("Suppressed");
            return await SendCoreAsync(options, item, mediaId, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException)
        {
            return new("UnknownOutcome");
        }
    }

    private async Task<WhatsAppSendResult> SendCoreAsync(WhatsAppDispatchOptions options, WhatsAppOutbox item, string? mediaId, CancellationToken ct)
    {
        var group = item.Audience == WhatsAppDebtRecoveryGroup.Audience;
        if (item.Audience switch
        {
            WhatsAppDebtRecoveryGroup.Audience => !options.DebtRecoveryGroupReady,
            "Staff" => !options.StaffSenderReady,
            "Enrollment" => !options.InvitationSenderReady,
            _ => !options.Ready
        }) return new("Disabled");
        var template = options.TemplateFor(item);
        if (template is null || (item.TemplateVersion == WhatsAppInspectionAttachment.TemplateKey || WhatsAppInsurance.IsDocument(item)) != (mediaId is not null) || !WhatsAppNotificationDispatcher.Supported(item) ||
            (item.Audience == "Customer" && !Guid.TryParseExact(item.BusinessReference, "D", out _)) || string.IsNullOrWhiteSpace(item.TemplateReference) ||
            item.TemplateReference.Length > (item.Audience is "Staff" or "Enrollment" ? 1024 : 80) || item.TemplateReference.Any(char.IsControl)) return new("TemplateNotApproved");
        var parameters = group ? WhatsAppDebtRecoveryGroup.Parameters(item) :
            WhatsAppReminderV2.Known(item.TemplateVersion) ? WhatsAppReminderV2.Parameters(item) :
            WhatsAppLeaveSubmission.IsSubmission(item) ? WhatsAppLeaveSubmission.Parameters(item) : [item.TemplateReference];
        if (parameters is null) return new("TemplateNotApproved");
        string recipient;
        try { recipient = group ? options.DebtRecoveryGroup.Id : WhatsAppOutboxStore.NormalizeRecipient(item.Recipient); }
        catch (ArgumentException) { return new("InvalidRecipient"); }

        using var request = new HttpRequestMessage(HttpMethod.Post,
            $"https://graph.facebook.com/{options.GraphApiVersion}/{options.PhoneNumberId}/messages");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", options.AccessToken);
        var payload = new
        {
            messaging_product = "whatsapp", to = recipient, type = "template",
            template = new
            {
                name = template.Name, language = new { code = template.EffectiveProviderLanguage },
                components = mediaId is null
                    ? new object[] { new { type = "body", parameters = parameters.Select(value => new { type = "text", text = value }).ToArray() } }
                    : new object[] {
                        item.TemplateVersion == WhatsAppInsurance.ImageTemplate
                            ? (object)new { type = "header", parameters = new[] { new { type = "image", image = new { id = mediaId } } } }
                            : new { type = "header", parameters = new[] { new { type = "document", document = new { id = mediaId, filename = WhatsAppInsurance.IsDocument(item) ? "insurance-document.pdf" : "appointment-slip.pdf" } } } },
                        new { type = "body", parameters = parameters.Select(value => new { type = "text", text = value }).ToArray() }
                    }
            }
        };
        request.Content = group
            ? JsonContent.Create(new { payload.messaging_product, recipient_type = "group", payload.to, payload.type, payload.template })
            : JsonContent.Create(payload);
        try
        {
            using var response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            await response.Content.LoadIntoBufferAsync(WhatsAppWebhookProbe.MaxBodyBytes, ct);
            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            var root = body.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return new("UnknownOutcome", HttpStatusCode: (int)response.StatusCode);
            if (response.IsSuccessStatusCode && !root.TryGetProperty("error", out _) &&
                root.TryGetProperty("messages", out var messages) && messages.ValueKind == JsonValueKind.Array && messages.GetArrayLength() == 1 &&
                messages[0].ValueKind == JsonValueKind.Object && messages[0].TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String &&
                id.GetString() is { Length: > 6 and <= 512 } messageId && messageId.StartsWith("wamid.", StringComparison.Ordinal) && !messageId.Any(character => char.IsWhiteSpace(character) || char.IsControl(character)))
                return new("Accepted", messageId, (int)response.StatusCode);
            // A valid provider error with no acceptance evidence is known non-acceptance.
            // Only explicit HTTP rate rejection is retried; 5xx/transport errors remain ambiguous.
            if (!response.IsSuccessStatusCode && !root.TryGetProperty("messages", out _) &&
                root.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.Object &&
                error.TryGetProperty("code", out var code) && code.ValueKind == JsonValueKind.Number && code.TryGetInt32(out var number) && number > 0 &&
                (int)response.StatusCode is >= 400 and < 500)
                return new((int)response.StatusCode == 429 ? "RateLimited" : "Rejected", HttpStatusCode: (int)response.StatusCode);
            return new("UnknownOutcome", HttpStatusCode: (int)response.StatusCode);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException)
        {
            // Including cancellation: once submission started, acceptance cannot be ruled out.
            return new("UnknownOutcome");
        }
    }
}
