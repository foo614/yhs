using System.Diagnostics;
using System.Globalization;
using YSHeng.Api.Data;
using YSHeng.Api.Domain;

namespace YSHeng.Api.Features;

internal static class WhatsAppStaffDisbursementCommands
{
    internal const string Name = "disburse";
    internal const string Syntax = "disburse <invoice number> | <amount> | <bank reference> | <yyyy-mm-dd>";

    internal static bool IsCommand(string text) => text.Equals(Name, StringComparison.OrdinalIgnoreCase) ||
        text.StartsWith(Name + " ", StringComparison.OrdinalIgnoreCase);

    internal static WhatsAppStaffIntent ParseAttachment(string caption, string mediaId)
    {
        var argument = caption[Name.Length..].Trim();
        return WhatsAppMediaClient.ValidId(mediaId) && TryParse(argument, out _)
            ? new(Name, argument + "|" + mediaId)
            : new("usage", Name);
    }

    internal static string Usage(string language) => WhatsAppStaffQueries.Text(language,
        $"Attach a bank slip as a photo or PDF and use this caption: {Syntax}. A valid submission posts immediately.",
        $"Lampirkan slip bank sebagai foto atau PDF dengan kapsyen ini: {Syntax}. Penyerahan yang sah direkod serta-merta.");

    internal static bool TryParse(string argument, out WhatsAppDisbursementDetails details)
    {
        details = default!;
        if (argument.Length > 350 || argument.Any(char.IsControl)) return false;
        var parts = argument.Split('|', StringSplitOptions.TrimEntries);
        if (parts.Length != 4 || parts[0].Length is 0 or > 100 || parts[2].Length is 0 or > 200) return false;
        var amountParts = parts[1].Split('.');
        if (amountParts.Length > 2 || amountParts.Any(part => part.Length == 0 || !part.All(char.IsAsciiDigit)) ||
            amountParts.Length == 2 && amountParts[1].Length > 2 ||
            !decimal.TryParse(parts[1], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount) || amount <= 0 ||
            !DateOnly.TryParseExact(parts[3], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var paymentDate) || paymentDate == default)
            return false;
        details = new(parts[0], amount, parts[2], paymentDate);
        return true;
    }

    internal static async Task<string> ReplyAsync(AppDbContext db, WhatsAppStaffRequest request, WhatsAppStaffBinding binding,
        WhatsAppAssistantOptions options, WhatsAppMediaClient? mediaClient, long now, bool whatsappCaptureEnabled, CancellationToken ct)
    {
        var separator = request.Argument.LastIndexOf('|');
        if (separator < 0 || !TryParse(request.Argument[..separator], out var details) ||
            !WhatsAppMediaClient.ValidId(request.Argument[(separator + 1)..]))
            return Usage(binding.Language);
        var start = Stopwatch.GetTimestamp();
        var media = mediaClient is null ? null : await mediaClient.DownloadAsync(options, request.Argument[(separator + 1)..], ct);
        ct.ThrowIfCancellationRequested();
        if (media is null)
            return WhatsAppStaffQueries.Text(binding.Language,
                "The bank slip could not be downloaded or verified. Resend the photo or PDF with the same caption.",
                "Slip bank tidak dapat dimuat turun atau disahkan. Hantar semula foto atau PDF dengan kapsyen yang sama.");
        var currentTime = now + (long)Stopwatch.GetElapsedTime(start).TotalSeconds;
        if (request.ExpiresAt <= currentTime)
            return FormatReply(new(DisbursementPostingCode.Expired), details.Amount, binding.Language);
        var result = await WhatsAppDisbursementPosting.PostAsync(db, options, binding.Id, binding.StaffUserId, currentTime,
            request.Id, details, media, whatsappCaptureEnabled, ct, request.ExpiresAt);
        return FormatReply(result, details.Amount, binding.Language);
    }

    private static string FormatReply(WhatsAppDisbursementResult result, decimal postedAmount, string language)
    {
        var message = result.Code switch
        {
            DisbursementPostingCode.Posted => ("Bank disbursement posted.", "Pembayaran pinjaman direkodkan."),
            DisbursementPostingCode.AlreadyPosted => ("Bank disbursement already posted.", "Pembayaran pinjaman telah direkodkan."),
            DisbursementPostingCode.Unauthorized => ("Boss Admin access could not be verified. Check My WhatsApp in the Portal before retrying.", "Akses Boss Admin tidak dapat disahkan. Semak My WhatsApp di Portal sebelum mencuba semula."),
            DisbursementPostingCode.Expired => ("The command expired. Resend the slip with its caption.", "Arahan telah tamat tempoh. Hantar semula slip dengan kapsyennya."),
            DisbursementPostingCode.InvalidDetails => ("Check the invoice number, amount, bank reference and payment date before resending.", "Semak nombor invois, jumlah, rujukan bank dan tarikh pembayaran sebelum menghantar semula."),
            DisbursementPostingCode.InvalidEvidence => ("The bank slip must be a valid PDF, JPG or PNG. Resend it with the caption.", "Slip bank mesti dalam format PDF, JPG atau PNG yang sah. Hantar semula slip dengan kapsyennya."),
            DisbursementPostingCode.InvoiceNotFound => ("Sales invoice not found. Check the invoice number.", "Invois jualan tidak dijumpai. Semak nombor invois."),
            DisbursementPostingCode.InvoiceMismatch => ("Review this sales invoice in Back Office before posting.", "Semak invois jualan ini di Back Office sebelum merekod."),
            DisbursementPostingCode.EvidenceConflict => ("This slip is already linked to another bank reference on this invoice. Review the original collection in the Portal.", "Slip ini telah dipautkan kepada rujukan bank lain pada invois ini. Semak kutipan asal di Portal."),
            DisbursementPostingCode.ReferenceConflict => ("This bank reference or slip conflicts with a recorded payment. Check the original in the Portal.", "Rujukan bank atau slip ini bercanggah dengan bayaran yang direkodkan. Semak rekod asal di Portal."),
            DisbursementPostingCode.Reversed => ("This bank reference was reversed. Review it in Back Office.", "Transaksi dengan rujukan bank ini telah dibatalkan. Semak di Back Office."),
            DisbursementPostingCode.PendingAmbiguous => ("Multiple collections may match. Review them in Back Office.", "Beberapa kutipan mungkin sepadan. Semak di Back Office."),
            DisbursementPostingCode.OverAllocation => ("The amount exceeds the remaining invoice allocation. Review the collections in Back Office.", "Jumlah melebihi baki peruntukan invois. Semak kutipan di Back Office."),
            _ => ("Review this disbursement in Back Office.", "Semak pembayaran pinjaman ini di Back Office.")
        };
        var reply = WhatsAppStaffQueries.Text(language, message.Item1, message.Item2);
        if (result.Code is not (DisbursementPostingCode.Posted or DisbursementPostingCode.AlreadyPosted)) return reply;
        var amount = postedAmount.ToString("N2", CultureInfo.InvariantCulture);
        var balance = result.Balance?.ToString("N2", CultureInfo.InvariantCulture);
        return reply + "\n" + WhatsAppStaffQueries.Text(language,
            $"Receipt: {result.ReceiptNumber}\nPosted amount: RM {amount}\nOutstanding balance: RM {balance}",
            $"Resit: {result.ReceiptNumber}\nJumlah direkodkan: RM {amount}\nBaki tertunggak: RM {balance}");
    }
}
