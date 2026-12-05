using System.Globalization;
using System.Text.RegularExpressions;
using YSHeng.Api.Domain;

namespace YSHeng.Api.Features;

public static class LoanDocumentOcr
{
    private const RegexOptions IgnoreCase = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    private const string Money = @"(?:RM|MYR)?\s*[0-9Oo][0-9Oo,. ]*";
    private const string MoneyPattern = @"^(?:RM|MYR)?\s*(?<whole>[0-9Oo]{1,3}(?:\s*[,.]\s*[0-9Oo]{3})+|[0-9Oo]+)(?:\s*\.\s*(?<cents>[0-9Oo]{1,2}))?(?=$|[\s.,;:/)–-])(?![.,]\s*[0-9Oo])";
    private const string TermsLabel = @"^(?:terms\s*(?:and|&)\s*conditions|conditions?\s*(?:precedent|to\s+be\s+fulfilled)?|terms)\s*[:.\- ]*$|\b(?:following\s+conditions|subject\s+to\s+the\s+following)\s*[:\- ]+$";
    private const string EndTerms = @"^(?:yours\s+(?:faithfully|sincerely|truly)|thank\s+you\b|for\s+and\s+on\s+behalf\b|authori[sz]ed\s+(?:signatory|signature)\b|regards\b|acknowledg(?:e|ed|ement)\b|signature\b)";
    private const string LenderLabel = @"^(?:bank(?:\s+name)?|lender(?:\s+name)?|financier(?:\s+name)?|nama\s+bank)\s*:\s*(?<name>[^\r\n]{2,100})$";

    private static readonly (string Field, string Label, Func<string, string?> Parse)[] Rules =
    [
        ("loanAmount", @"loan\s+amount|approved\s+(?:loan\s+|financing\s+)?amount|f[il]nanc[il]ng\s*amount|amount\s+financed|finance\s+price|fin\s+amt\.?|jumlah\s+pembiayaan", ParseMoney),
        ("purchasePrice", @"cash\s+price|purchase\s+price|selling\s+price|harga\s+(?:jualan|belian)", ParseMoney),
        ("interestRate", @"(?:interest|profit|flat|effective\s+interest)\s+rate(?:\s+per\s+annum)?|rate\s+per\s+annum|kadar\s+(?:faedah|keuntungan)", ParseRate),
        ("rentalRate", @"rental\s+rate", ParseRate),
        ("loanTenureMonths", @"(?:loan\s+|financing\s+)?ten\s*u\s*re(?:\s*/\s*M\b)?|tenor|hiring\s+period|loan\s+period|(?:no\.?|number)\s+of\s+instal{1,2}ments|tempoh\s+pembiayaan", ParseTenure),
        ("monthlyInstallment", @"monthly\s+inst(?:al{1,2}ments?)?\.?|mthly\s+instal{1,2}ments?|amount\s+of\s+each\s+instal{1,2}ment|regular\s+instal{1,2}ment", ParseMoney),
        ("finalInstallment", @"(?:final|last)\s+inst(?:al{1,2}ment)?\.?", ParseMoney),
        ("depositAmount", @"(?:down\s+payment|deposit)(?:\s+amount)?", ParseMoney),
        ("handlingFee", @"handling\s+fees?", ParseMoney),
        ("processingFee", @"processing\s+fees?", ParseMoney),
        ("purchasePriceBalance", @"balance\s+of\s+(?:the\s+)?purchase\s+price", ParseMoney),
        ("bankReference", @"bank\s+ref(?:erence)?\.?|our\s+ref(?:erence)?\.?|application\s+(?:id|no\.?|number|ref(?:erence)?\.?)", ParseReference)
    ];

    private static readonly Regex Labels = new(
        @"(?<![\p{L}\p{N}])(?:" + string.Join("|", Rules.Select((rule, index) => $"(?<field{index}>{rule.Label})")) + @")(?=RM|MYR|[^\p{L}\p{N}]|$)",
        IgnoreCase);
    private static readonly Regex Grant = new(
        @"(?:\b(?:grant|approve|approved|agreed\s+to\s+provide)\b|agreeable\s*to\s*grant)[^.!?]{0,110}(?:hire\s*purchase|financing)\s*(?:fac[il]lity|faolity)\s*(?:[od]f|for)\s*(?<value>(?:RM|MYR)\s*[0-9Oo][0-9Oo,. ]*)",
        IgnoreCase);
    private static readonly Regex Undertaking = new(
        @"\b(?:undertake|agree)\s+to\s+pay\s+(?:you\s+)?(?:the\s+sum\s+of\s+)?(?<value>" + Money + @")\s*(?:\([^)]{1,160}\)\s*)?(?:to\s+you\s+)?being\s+(?:the\s+)?balance\s+of\s+(?:the\s+)?purchase\s+price\b",
        IgnoreCase);

    private static readonly Regex StatedSellingPrice = new(
        @"\b(?:net+t?\s+)?selling\s+price\s+which\s+we\s+understand\s+to\s+be\s+(?<value>(?:RM|MYR)\s*[0-9Oo][0-9Oo,. ]*)",
        IgnoreCase);

    private static readonly (string Pattern, string Name)[] Lenders =
    [
        (@"Hong\s*Leong\s+Islamic\s+Bank", "Hong Leong Islamic Bank Berhad"),
        (@"Hong\s*Leong\s+Bank", "Hong Leong Bank Berhad"),
        (@"Am\s*Bank\s+Islamic", "AmBank Islamic Berhad"),
        (@"Am\s*Bank(?:\s*\(M\))?\s+Berhad", "AmBank (M) Berhad"),
        (@"CIMB\s+Islamic\s+Bank", "CIMB Islamic Bank Berhad"),
        (@"CIMB\s+Bank", "CIMB Bank Berhad"),
        (@"Public\s+Islamic\s+Bank", "Public Islamic Bank Berhad"),
        (@"Public\s+Bank", "Public Bank Berhad"),
        (@"May\s*bank\s+Islamic", "Maybank Islamic Berhad"),
        (@"May\s*bank|Malayan\s+Banking", "Malayan Banking Berhad"),
        (@"AEON\s+Credit\s+Service", "AEON Credit Service (M) Berhad"),
        (@"Chailease\s+Berjaya\s+Credit", "Chailease Berjaya Credit Sdn. Bhd."),
        (@"X\s*Star\s+Technology\s+Malaysia", "X Star Technology Malaysia Sdn. Bhd."),
        (@"Southern\s+Auto\s+Capital", "Southern Auto Capital Sdn. Bhd."),
        (@"RHB\s+Islamic\s+Bank", "RHB Islamic Bank Berhad"),
        (@"RHB\s+Bank", "RHB Bank Berhad"),
        (@"Alliance\s+Bank", "Alliance Bank Malaysia Berhad"),
        (@"Affin\s+Bank", "Affin Bank Berhad"),
        (@"Bank\s+Islam\s+Malaysia", "Bank Islam Malaysia Berhad")
    ];

    public static OcrExtractionResult Apply(OcrExtractionResult extraction, IReadOnlyList<GoogleDocumentAiLayoutLine> lines)
    {
        if (extraction.DocumentCategory != FileCategory.LoanDocument) return extraction;

        var positioned = JoinSplitLabels(lines.Where(line => !string.IsNullOrWhiteSpace(line.Text)).ToArray())
            .OrderBy(line => line.Page).ThenBy(line => line.Top).ThenBy(line => line.Left).ToArray();
        var source = positioned.Length == 0
            ? extraction.RawText.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select((text, index) => new GoogleDocumentAiLayoutLine(text, 1, 0, index, 0, index)).ToArray()
            : positioned;
        var fields = new Dictionary<string, string?>(extraction.Fields, StringComparer.OrdinalIgnoreCase);
        var confidence = new Dictionary<string, decimal>(extraction.FieldConfidence, StringComparer.OrdinalIgnoreCase);
        var values = Rules.ToDictionary(rule => rule.Field, _ => new HashSet<string>(StringComparer.Ordinal));
        for (var index = 0; index < source.Length; index++)
        {
            var line = source[index];
            foreach (var key in ExtractLabeledValues(line, source, positioned.Length > 0))
                values[key.Field].Add(key.Value);

            var nearbyText = Continuation(source, index, positioned.Length > 0);
            var grant = Grant.Match(nearbyText);
            if (grant.Success && ParseMoney(grant.Groups["value"].Value) is { } approved && approved != "0")
                values["loanAmount"].Add(approved);

            var undertaking = Undertaking.Match(nearbyText);
            if (undertaking.Success && ParseMoney(undertaking.Groups["value"].Value) is { } balance)
                values["purchasePriceBalance"].Add(balance);

            var sellingPrice = StatedSellingPrice.Match(nearbyText);
            if (sellingPrice.Success && ParseMoney(sellingPrice.Groups["value"].Value) is { } price)
                values["purchasePrice"].Add(price);
        }
        if (positioned.Length > 0 && values["loanTenureMonths"].Count == 0)
            ExtractStandaloneTenure(source, values["loanTenureMonths"]);
        ExtractInstallmentSchedule(source, values);

        foreach (var (name, options) in values)
            fields[name] = Unique(options);
        fields["loanBank"] = FindLender(source, positioned.Length > 0);
        fields["loanTerms"] = FindTerms(source);
        fields["amount"] = fields["loanAmount"];
        fields["salesPrice"] = null;
        fields["nettPrice"] = null;
        foreach (var key in values.Keys.Concat(["loanBank", "loanTerms", "amount", "salesPrice", "nettPrice"]))
        {
            if (fields[key] is null) confidence.Remove(key);
            else confidence[key] = extraction.Confidence;
        }

        var warnings = extraction.Warnings.Where(warning => !warning.StartsWith("LOU ", StringComparison.Ordinal)
            && !warning.StartsWith("Review all extracted LOU ", StringComparison.Ordinal)).ToList();
        foreach (var key in new[] { "loanBank", "loanAmount", "interestRate", "loanTenureMonths", "loanTerms" })
        {
            if (fields[key] is null)
                warnings.Add($"LOU {key} was missing or ambiguous. Check the original document and enter it manually if shown.");
        }
        warnings.Add("Review all extracted LOU values and the original bank terms before applying them.");
        return extraction with { Fields = fields, FieldConfidence = confidence, Warnings = warnings };
    }

    private static string Continuation(GoogleDocumentAiLayoutLine[] lines, int index, bool positioned)
    {
        var first = lines[index];
        if (index + 1 == lines.Length) return first.Text;
        var next = lines[index + 1];
        return first.Page == next.Page && (!positioned || (Math.Abs(first.Left - next.Left) <= .025
            && next.Top > first.Top && next.Top - first.Bottom <= .018))
            ? first.Text + " " + next.Text
            : first.Text;
    }

    private static IEnumerable<(string Field, string Value)> ExtractLabeledValues(
        GoogleDocumentAiLayoutLine line,
        IReadOnlyList<GoogleDocumentAiLayoutLine> source,
        bool hasLayout)
    {
        var text = line.Text.Trim().TrimStart('’', '\'', '“', '"', '•').TrimStart();
        var matches = Labels.Matches(text);
        if (matches.Count == 0 || matches[0].Index > 1 || text[..matches[0].Index].Any(char.IsLetterOrDigit)) yield break;

        for (var index = 0; index < matches.Count; index++)
        {
            var label = matches[index];
            var rule = Rules[Enumerable.Range(0, Rules.Length).First(ruleIndex => label.Groups[$"field{ruleIndex}"].Success)];
            var end = index + 1 < matches.Count ? matches[index + 1].Index : text.Length;
            var tail = CleanValue(text[(label.Index + label.Length)..end]);
            var value = rule.Parse(tail);
            if (value is null && index == matches.Count - 1 && (tail.Length == 0 || IsCurrencyMarker(tail)) && hasLayout)
            {
                var cell = ValueOnRight(line, source);
                value = rule.Parse(CleanValue(cell)) ?? PaddedValueOnRow(line, source, rule.Parse);
            }
            if (value is not null && (rule.Field != "loanAmount" || value != "0"))
                yield return (rule.Field, value);
        }
    }

    private static IEnumerable<GoogleDocumentAiLayoutLine> JoinSplitLabels(GoogleDocumentAiLayoutLine[] lines)
    {
        var consumed = new HashSet<GoogleDocumentAiLayoutLine>();
        foreach (var left in lines.OrderBy(line => line.Left))
        {
            if (consumed.Contains(left)) continue;
            var text = left.Text.Trim();
            if (!Labels.IsMatch(text) && Regex.IsMatch(text, @"^[a-z]+(?:\s+[a-z]+){0,2}$", IgnoreCase))
            {
                var next = lines.Where(right => right.Page == left.Page && right.Left >= left.Right
                        && right.Left - left.Right <= .018 && ShareRow(left, right))
                    .OrderBy(right => right.Left).FirstOrDefault();
                if (next is not null)
                {
                    var joined = text + " " + next.Text.Trim();
                    var label = Labels.Match(joined);
                    if (label.Success && label.Index == 0 && label.Length > text.Length)
                    {
                        consumed.Add(next);
                        yield return left with { Text = joined, Right = next.Right };
                        continue;
                    }
                }
            }
            yield return left;
        }
    }

    private static bool ShareRow(GoogleDocumentAiLayoutLine left, GoogleDocumentAiLayoutLine right) =>
        Math.Abs((left.Top + left.Bottom - right.Top - right.Bottom) / 2) <= Math.Max(.006, (left.Bottom - left.Top) * .7);

    private static string ValueOnRight(GoogleDocumentAiLayoutLine label, IReadOnlyList<GoogleDocumentAiLayoutLine> source)
    {
        var cells = source.Where(cell => cell.Page == label.Page && cell.Left >= label.Right - .003
            && cell.Left - label.Right <= .26
            && ShareRow(label, cell))
            .OrderBy(cell => cell.Left).Take(3).ToArray();
        var pieces = new List<string>();
        foreach (var cell in cells)
        {
            if (Labels.IsMatch(cell.Text) || (pieces.Count > 0 && !pieces.All(IsCurrencyMarker))) break;
            var part = CleanValue(cell.Text);
            if (part.Length > 0) pieces.Add(part);
        }
        return string.Join(" ", pieces);
    }

    private static string? PaddedValueOnRow(
        GoogleDocumentAiLayoutLine label,
        IReadOnlyList<GoogleDocumentAiLayoutLine> source,
        Func<string, string?> parse)
    {
        // AcroForm appearance boxes can include an underline spanning the label
        // and its value. Associate the amount with the overlapping left column.
        var values = source.Where(cell => cell.Page == label.Page && ShareRow(label, cell) &&
                Math.Abs(cell.Left - label.Left) <= .025 && cell.Right > label.Right)
            .Select(cell => Regex.Match(cell.Text, @"^\s*_{3,}\s*(?<value>(?:RM|MYR)\s+[0-9Oo].*)$", IgnoreCase))
            .Where(match => match.Success)
            .Select(match => parse(match.Groups["value"].Value)).OfType<string>().Distinct(StringComparer.Ordinal).ToArray();
        return values.Length == 1 ? values[0] : null;
    }

    private static void ExtractStandaloneTenure(GoogleDocumentAiLayoutLine[] source, HashSet<string> values)
    {
        foreach (var candidate in source)
        {
            var match = Regex.Match(CleanValue(candidate.Text), @"^(?<months>\d{1,3})\s*month[sa]?$", IgnoreCase);
            if (!match.Success || ParseTenure(match.Groups["months"].Value) is not { } months) continue;
            var above = source.Any(line => line.Page == candidate.Page && candidate.Top > line.Top
                && candidate.Top - line.Top <= .030 && candidate.Left >= line.Left && candidate.Right <= line.Right + .07
                && ExtractLabeledValues(line, source, true).Any(field => field.Field == "loanAmount"));
            var below = source.Any(line => line.Page == candidate.Page && line.Top > candidate.Top
                && line.Top - candidate.Top <= .030 && line.Left < candidate.Left
                && ExtractLabeledValues(line, source, true).Any(field => field.Field is "handlingFee" or "processingFee"));
            if (above && below) values.Add(months);
        }
    }

    private static void ExtractInstallmentSchedule(
        IReadOnlyList<GoogleDocumentAiLayoutLine> source,
        Dictionary<string, HashSet<string>> fields)
    {
        if (Unique(fields["loanTenureMonths"]) is not { } tenureText ||
            !int.TryParse(tenureText, CultureInfo.InvariantCulture, out var tenure))
            return;
        foreach (var page in source.GroupBy(line => line.Page))
        {
            var heading = page.FirstOrDefault(line => Regex.IsMatch(line.Text, @"^\s*(?:monthly|mthly)\s+instal{1,2}ments?\s*:\s*$", IgnoreCase));
            if (heading is null) continue;
            foreach (var line in page.Where(line => line.Top >= heading.Bottom - .002 && line.Top - heading.Bottom <= .055))
            {
                var match = Regex.Match(line.Text, @"^\s*(?<from>\d+)\s*(?:[~-]\s*(?<to>\d+)\s*)?:\s*(?<payment>.+)$", IgnoreCase);
                if (!match.Success || ParseMoney(match.Groups["payment"].Value) is not { } amount) continue;
                if (match.Groups["from"].Value == "1" && match.Groups["to"].Value == (tenure - 1).ToString(CultureInfo.InvariantCulture))
                    fields["monthlyInstallment"].Add(amount);
                else if (!match.Groups["to"].Success && match.Groups["from"].Value == tenure.ToString(CultureInfo.InvariantCulture))
                    fields["finalInstallment"].Add(amount);
            }
        }
    }

    private static string? FindLender(GoogleDocumentAiLayoutLine[] lines, bool hasLayout)
    {
        var labels = lines.Select(line => Regex.Match(line.Text.Trim(), LenderLabel, IgnoreCase))
            .Where(match => match.Success).Select(match => match.Groups["name"].Value.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (labels.Length > 0)
            return labels.Length == 1 ? KnownLender(labels[0]) ?? labels[0] : null;

        var firstPage = lines.FirstOrDefault()?.Page;
        var headerNames = lines.Where(line => line.Page == firstPage && (!hasLayout || line.Top <= .21))
            .Select(line => KnownLender(line.Text))
            .Where(name => name is not null).Distinct(StringComparer.Ordinal).ToArray();
        var signers = lines.Where(line => Regex.IsMatch(line.Text.Trim(), @"^for\s+", IgnoreCase))
            .Select(line => KnownLender(Regex.Replace(line.Text.Trim(), @"^(?:for\s+and\s+on\s+behalf\s+of\s+|for\s+)", "", IgnoreCase)))
            .Where(name => name is not null).Distinct(StringComparer.Ordinal).ToArray();
        if (signers.Length == 1 && (headerNames.Length == 0 || headerNames.Contains(signers[0])
            || (headerNames.Length == 1 && headerNames[0] == "Malayan Banking Berhad" && signers[0] == "Maybank Islamic Berhad")))
            return signers[0];

        return headerNames.Length == 1 && signers.Length == 0 ? headerNames[0] : null;
    }

    private static string? KnownLender(string text) =>
        Lenders.FirstOrDefault(lender => Regex.IsMatch(text.Trim(), @"^(?:" + lender.Pattern + @")(?![\p{L}\p{N}])", IgnoreCase)).Name;

    private static string? FindTerms(GoogleDocumentAiLayoutLine[] source)
    {
        var start = Array.FindIndex(source, line => Regex.IsMatch(line.Text.Trim(), TermsLabel, IgnoreCase));
        if (start < 0)
        {
            for (var index = 1; index < source.Length - 1; index++)
            {
                var combined = source[index - 1].Text + " " + source[index].Text;
                if (Regex.IsMatch(combined, @"(?:fulfil+l?ment\s+of\s*the\s+following\s*[:\- ]+$|provided\s+the\s+followings?\s+are\s+forward\w*\s+to\s+us\.\s*$)", IgnoreCase))
                {
                    start = index;
                    break;
                }
            }
        }

        if (start < 0)
        {
            return source.Select(line => line.Text.Trim()).FirstOrDefault(line =>
                Regex.IsMatch(line, @"^the\s+approval\s+of\s+this\s+application\s+is\s+subject\s+to\s+any\s+additional\s+conditions\b", IgnoreCase));
        }

        var startPage = source[start].Page;
        var terms = source.Skip(start + 1).TakeWhile(line => line.Page <= startPage + 1 &&
                !Regex.IsMatch(line.Text.Trim(), EndTerms, IgnoreCase) &&
                !(line.Text.Trim().StartsWith("for ", StringComparison.OrdinalIgnoreCase) && KnownLender(line.Text.Trim()[4..]) is not null))
            .Select(line => line.Text.Trim()).Take(36).ToArray();
        return terms.Length == 0 ? null : string.Join("\n", terms);
    }

    private static string CleanValue(string text) => text.Trim().Trim([':', ';', '/', '–', '—', '-', '=', ' ', '.', '\'', '’', '•', ',']).Trim();
    private static bool IsCurrencyMarker(string value) => value.Equals("RM", StringComparison.OrdinalIgnoreCase) || value.Equals("MYR", StringComparison.OrdinalIgnoreCase);
    private static string? Unique(HashSet<string> values) => values.Count == 1 ? values.Single() : null;

    private static string? ParseMoney(string text)
    {
        var match = Regex.Match(text, MoneyPattern, IgnoreCase);
        if (!match.Success || !match.Value.Any(char.IsAsciiDigit)) return null;
        var wholeText = match.Groups["whole"].Value;
        var remaining = text[match.Length..].TrimStart();
        if (!match.Groups["cents"].Success && (wholeText.Contains('.') || remaining.StartsWith('.') || remaining.StartsWith(','))) return null;
        var whole = Regex.Replace(wholeText, @"[.,\s]", "");
        var rawNumber = (whole + (match.Groups["cents"].Success ? "." + match.Groups["cents"].Value : "")).Replace('o', '0').Replace('O', '0');
        if (!decimal.TryParse(rawNumber, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value)
            || value < 0 || value > 100_000_000m)
            return null;
        return value.ToString("0.##", CultureInfo.InvariantCulture);
    }

    private static string? ParseTenure(string text)
    {
        var match = Regex.Match(text, @"^(?<number>\d{1,3})(?:\s*(?<unit>months?|mths?|month\(s\)|years?|yrs?|bulan|tahun))?(?=$|[\s;:,])", IgnoreCase);
        if (!match.Success || !int.TryParse(match.Groups["number"].Value, CultureInfo.InvariantCulture, out var months)) return null;
        if (Regex.IsMatch(match.Groups["unit"].Value, @"^(?:y|tahun)", IgnoreCase)) months *= 12;
        return months is >= 1 and <= 180 ? months.ToString(CultureInfo.InvariantCulture) : null;
    }

    private static string? ParseRate(string text)
    {
        var match = Regex.Match(text, @"^(?<number>\d{1,2}(?:\.\d{1,4})?)(?=$|[\s%;])");
        if (!match.Success || !decimal.TryParse(match.Groups["number"].Value, CultureInfo.InvariantCulture, out var value)
            || value <= 0 || value > 40m)
            return null;
        return value.ToString("0.####", CultureInfo.InvariantCulture);
    }

    private static string? ParseReference(string text) =>
        Regex.IsMatch(text, @"^[a-z0-9][a-z0-9./_\-]{3,49}$", IgnoreCase) && text.Any(char.IsDigit) ? text : null;
}
