using System.Globalization;
using System.Text.RegularExpressions;

namespace YSHeng.Api.Features;

internal static class InsurancePolicyOcr
{
    private const string NumberLabel = @"(?:no\.?|num(?:ber)?\.?)";
    private const string PeriodPattern = @"\b(?:period(?:\s+of)?\s+(?:motor\s+)?(?:insurance|takaful|cover)|(?:tempoh\s+(?:insurans|takaful|perlindungan))|period(?=\s+from))\b";
    private const string PlateLabel = @"\b(?:(?:vehicle|motor)\s+(?:reg(?:istration|n)?\.?\s*(?:mark|no\.?|number)?|number|no\.?)|registration\s+(?:mark|number)\s+of\s+vehicle|registration\s+(?:mark|no\.?|number)|no\.?\s*pendaftaran(?:\s+kenderaan)?)\b";
    private const string DatePattern = @"(?<![\d/])(?:\d{4}-\d{2}-\d{2}|\d{1,2}[/-]\d{1,2}[/-]\d{4}|\d{1,2}\s+[A-Za-z]{3,9}\s+\d{4})(?![\d/])";
    private const string MoneyPattern = @"(?<![-\d.,%])(?:\d{1,3}(?:,\d{3})+|\d+)\.\d{2}(?![\d.]|\s*%)";
    private const string VehicleSumLabel = @"\b(?:sum\s+(?:insured|covered)|jumlah\s+perlindungan)\b";
    private const string TotalPaymentLabel = @"\b(?:total\s+(?:amount\s+)?(?:payable|due)|(?:premium|contribution)\s+payable|total\s+(?:premium|contribution)\s+payable|jumlah\s+(?:(?:amaun\s+)?(?:perlu\s+)?dibayar|pembayaran|berbayar|sumbangan))\b";
    private static readonly RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    private static readonly Regex DateRegex = new(DatePattern, Options);
    private static readonly Regex MoneyRegex = new(MoneyPattern, Options);
    private static readonly Regex PlateRegex = new(@"^(?<prefix>[A-Z]{1,3})\s*(?<number>\d{1,4})(?:\s*(?<suffix>[A-Z]))?(?=\s*$|[\s:;(/-])", Options);
    private static readonly Regex IdentifierRegex = new(@"^[A-Z0-9][A-Z0-9/-]{3,33}(?:\s+/\s*[A-Z0-9-]{2,10})?", Options);
    private static readonly Regex SharedLabels = new(
        $@"{PeriodPattern}|{PlateLabel}|{VehicleSumLabel}|{TotalPaymentLabel}|\b(?:policy|certificate|cover\s+note|chassis|engine|vehicle|endorsement|quotation|reference|account|receipt|invoice)\s*{NumberLabel}\b|\b(?:basic|gross|net|total)\s+(?:premium|contribution)\b|\b(?:service tax|stamp duty|cukai perkhidmatan|cukai setem|date of issue|\bNCD\b|\bSST\b)", Options);
    private static readonly Regex InsurerBrand = new(
        @"\b(?:Lonpac\s+Insurance(?:\s+B(?:erha|h)d)?|Syarikat\s+Takaful\s+Malaysia(?:\s+Am)?\s+Berhad|Takaful\s+Ikhlas(?:\s+General)?\s+Berhad|Berjaya\s+Sompo\s+Insurance\s+Berhad|Etiqa\s+(?:General\s+)?(?:Insurance|Takaful)\s+Berhad|Liberty\s+(?:General\s+)?Insurance\s+Berhad|Tune\s+Insurance\s+Malaysia\s+Berhad)\b",
        Options);
    private static readonly string[] DateFormats = ["yyyy-MM-dd", "d/M/yyyy", "d-M-yyyy", "d MMM yyyy", "d MMMM yyyy"];

    public static OcrExtractionResult Apply(OcrExtractionResult extraction, IReadOnlyList<GoogleDocumentAiLayoutLine> lines)
    {
        var rows = ReadRows(extraction.RawText, lines);
        var fields = new Dictionary<string, string?>(extraction.Fields);
        var confidence = new Dictionary<string, decimal>(extraction.FieldConfidence);
        var warnings = extraction.Warnings.ToList();
        void Set(string key, IEnumerable<Candidate> values, decimal certainty = 0.86m)
        {
            // Generic OCR guesses are unsafe for fields with policy-specific semantics.
            fields.Remove(key);
            confidence.Remove(key);
            var candidates = values.ToArray();
            if (candidates.Length == 0) return;
            var highest = candidates.Max(candidate => candidate.Rank);
            var best = candidates.Where(candidate => candidate.Rank == highest)
                .Select(candidate => candidate.Value).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            if (best.Length != 1)
            {
                warnings.Add($"Several values were found for {FieldName(key)}. Review the policy before applying this field.");
                return;
            }
            fields[key] = best[0];
            confidence[key] = Math.Min(extraction.Confidence, certainty);
        }

        Set("policyNumber", Find(rows, $@"\b(?:policy(?:\s*/\s*endorsement)?\s*{NumberLabel}|no\.?\s*polisi)\b", Identifier));
        Set("certificateNumber", Find(rows, $@"\b(?:certificate(?:\s+of\s+takaful)?\s*(?:ref\.?\s*)?{NumberLabel}|no\.?\s*sijil)\b", Identifier));
        var coverNotes = Find(rows, $@"\b(?:cover\s+note\s*{NumberLabel}|no\.?\s*nota\s+perlindungan)\b", Identifier).ToList();
        coverNotes.AddRange(Find(rows, @"^\s*no\.?\s*:", Identifier, row => rows.Take(row).TakeLast(3)
            .Any(previous => previous.Page == rows[row].Page && Regex.IsMatch(previous.Text.Trim(), @"^(?:motor\s+insurance\s+)?cover\s+note$", Options))));
        Set("coverNoteNumber", coverNotes);
        Set("plateNumber", Find(rows, PlateLabel, Plate));
        Set("insurerName", Insurers(rows), 0.83m);

        var period = FindPeriods(rows).ToArray();
        Set("coverStartDate", period.Select(value => new Candidate(value.Start, value.Rank)).Concat(
            Find(rows, @"\b(?:effective date of commencement of (?:insurance|takaful)|cover(?:age)?\s+(?:start|commencement)\s+date|cover\s+from)\b", SingleDate)));
        Set("coverEndDate", period.Select(value => new Candidate(value.End, value.Rank)).Concat(
            Find(rows, @"\b(?:date\s+of\s+expiry\s+of\s+(?:takaful|insurance)|(?:cover(?:age)?|policy)\s+(?:expiry|expiration|end)\s+date|cover\s+until)\b", SingleDate)));
        if (fields.TryGetValue("coverStartDate", out var from) && fields.TryGetValue("coverEndDate", out var to) &&
            string.CompareOrdinal(from, to) > 0)
        {
            fields.Remove("coverStartDate");
            fields.Remove("coverEndDate");
            confidence.Remove("coverStartDate");
            confidence.Remove("coverEndDate");
            warnings.Add("The extracted coverage dates conflict. Review the policy period before applying either date.");
        }

        Set("sumInsured", Find(rows, VehicleSumLabel, PositiveMoney, where: IsMainCoverRow(rows), singleColumnAmount: true).Concat(
            Find(rows, @"\b(?:vehicle|motor)\s+sum\s+(?:insured|covered)\b", PositiveMoney, boost: 5, singleColumnAmount: true)));
        Set("vehicleValueEstimate", Find(rows, @"\b(?:estimate\s+of\s+(?:vehicle\s+)?value(?:\s+incl\s*\.)?|nilai\s+anggaran(?:\s+termasuk)?)\b", PositiveMoney, singleColumnAmount: true));
        Set("premium", Find(rows, TotalPaymentLabel, Money, IsFinalPayable(rows), boost: 6).Concat(
            Find(rows, @"\btotal\s+amount\s+payable\b", Money, IsFinalPayable(rows), boost: 10)).Concat(
            Find(rows, @"\bjumlah\b", Money, index => rows[index].Cells.Any(cell => cell.Text.Equals("jumlah", StringComparison.OrdinalIgnoreCase)) &&
                index + 1 < rows.Count && rows[index + 1].Page == rows[index].Page &&
                rows[index + 1].Top - rows[index].Top < 0.03 && Regex.IsMatch(rows[index + 1].Text, @"\bsumbangan\b", Options))));
        Set("basicPremium", Find(rows, @"\b(?:basic\s+(?:premium|contribution)|premium\s+asas|sumbangan\s+asas)\b", Money));
        Set("grossPremium", Find(rows, @"\b(?:gross\s+(?:premium|contribution)|premium\s+kasar|sumbangan\s+kasar)\b", Money));
        Set("taxAmount", Find(rows, @"\b(?:service\s+tax|sales\s+and\s+service\s+tax|sst\s+payable|cukai\s+perkhidmatan)\b", Money));
        return extraction with { Fields = fields, FieldConfidence = confidence, Warnings = warnings };
    }

    private static Func<int, bool> IsMainCoverRow(IReadOnlyList<Row> rows) => index =>
        !Regex.IsMatch(rows[index].Text, @"\b(?:trailer|treler|windscreen|windshield|flood|accessories|special\s+perils|allowance|endorsement|additional\s+cover|options?|limit\s+of\s+liability|capped)\b", Options) &&
        !Regex.IsMatch(rows[index].Text.TrimStart(), @"^\(sum\s+insured", Options);

    private static Func<int, bool> IsFinalPayable(IReadOnlyList<Row> rows) => index =>
        !Regex.IsMatch(rows[index].Text, @"\((?:otc|over\s+the\s+counter)\)|\bdi\s+kaunter\b", Options);

    private static IEnumerable<Candidate> Find(
        IReadOnlyList<Row> rows, string label, Func<string, string?> parse, Func<int, bool>? where = null, int boost = 0,
        bool singleColumnAmount = false)
    {
        var regex = new Regex(label, Options);
        for (var index = 0; index < rows.Count; index++)
        {
            if (where is not null && !where(index)) continue;
            var row = rows[index];
            var text = row.Text;
            foreach (Match match in regex.Matches(text))
            {
                var prefix = text[..match.Index].Split('\t').Last();
                if (prefix.Length > 36) continue;
                if (prefix.TrimEnd().EndsWith('/') && regex.IsMatch(prefix)) continue;
                if (Regex.IsMatch(prefix, @"\b(?:renewal\s+of|previous|prior|old|existing|reference\s+to|SST|taxpayer|company|business|agent|trailer|total\s+(?:including|excluding)|excluding|without)\s*$", Options))
                    continue;
                var tail = BeforeOtherLabel(RemoveParallelLabel(text[(match.Index + match.Length)..])).Trim();
                var direct = parse(tail);
                if (direct is not null)
                {
                    yield return new Candidate(direct, 40 + boost);
                    continue;
                }
                // A placeholder after a label is intentional, particularly for new vehicles and old cover-note references.
                if (tail is "-" or "N/A" or "NA" or "NIL" or "NEW") continue;
                var (labelCell, localIndex) = row.CellAt(match.Index);
                var localTail = labelCell is null ? tail : labelCell.Text[Math.Min(labelCell.Text.Length, localIndex + match.Length)..];
                if (localTail.Length > 32) continue;
                foreach (var (under, distance) in ColumnValues(rows, index, match.Index, singleColumnAmount))
                {
                    var value = parse(under);
                    if (value is not null)
                    {
                        yield return new Candidate(value, 25 + boost - distance);
                        break;
                    }
                }
            }
        }
    }

    private static string BeforeOtherLabel(string tail)
    {
        var next = SharedLabels.Match(tail);
        return next.Success ? tail[..next.Index] : tail;
    }

    private static string RemoveParallelLabel(string value)
    {
        // An adjacent Malay/English repetition is part of a bilingual field label.
        return Regex.Replace(value.TrimStart(' ', '\t', ':', '.'), @"^(?:/\s*)?(?:(?:no\.?\s*(?:polisi|sijil|pendaftaran)|pendaftaran|nombor\s+(?:polisi|sijil)|jumlah\s+(?:perlindungan|bayaran|dibayar|pembayaran|berbayar)|premium\s+kasar|sumbangan\s+kasar|cukai\s+perkhidmatan)\s*)?(?:[:/\s]+|$)", "", Options).Trim();
    }

    private static IEnumerable<(string Text, int Distance)> ColumnValues(IReadOnlyList<Row> rows, int index, int matchIndex, bool singleColumnAmount)
    {
        var row = rows[index];
        var (cell, local) = row.CellAt(matchIndex);
        if (cell is null) yield break;
        var labelLeft = cell.Left + (cell.Right - cell.Left) * local / Math.Max(1, cell.Text.Length);
        for (var next = index + 1; next < Math.Min(index + 6, rows.Count); next++)
        {
            var other = rows[next];
            if (other.Page != row.Page || other.Top - row.Top > 0.065) yield break;
            var columns = other.Cells.Where(item => item.Left >= labelLeft - 0.022 && item.Left <= labelLeft + 0.18).ToArray();
            if (singleColumnAmount && columns.Count(item => PositiveMoney(item.Text) is not null) > 1) yield break;
            foreach (var value in columns)
            {
                if (SharedLabels.IsMatch(value.Text)) continue;
                yield return (RemoveParallelLabel(value.Text), next - index);
            }
        }
    }

    private static IEnumerable<Candidate> Insurers(IReadOnlyList<Row> rows)
    {
        foreach (var row in rows)
        {
            foreach (Match match in InsurerBrand.Matches(row.Text))
                yield return new Candidate(Regex.Replace(match.Value.Trim(), @"\s+", " ").ToUpperInvariant(), 30);
            var labelled = Regex.Match(row.Text, @"^\s*(?:insurer|insurance\s+company|takaful\s+operator)\s*:\s*(?<name>[A-Z][A-Z '&().-]{3,75})$", Options);
            if (labelled.Success)
                yield return new Candidate(labelled.Groups["name"].Value.Trim(), 35);
        }
    }

    private static IEnumerable<(string Start, string End, int Rank)> FindPeriods(IReadOnlyList<Row> rows)
    {
        var label = new Regex(PeriodPattern, Options);
        for (var index = 0; index < rows.Count; index++)
        {
            var row = rows[index];
            var match = label.Match(row.Text);
            if (!match.Success && !Regex.IsMatch(row.Text, @"^\s*(?:from(?:\s*/\s*dari)?|dari)\s+", Options)) continue;
            var range = match.Success ? row.Text[(match.Index + match.Length)..] : row.Text;
            var rank = match.Success ? 38 : 30;
            if (ReadRange(range) is { } period)
            {
                yield return (period.Start, period.End, rank);
                continue;
            }
            if (!match.Success || index + 1 >= rows.Count) continue;
            var after = rows[index + 1];
            if (after.Page == row.Page && after.Top - row.Top <= 0.035 &&
                Regex.IsMatch(after.Text, @"\b(?:from|dari|mulai)\b", Options) && ReadRange(after.Text) is { } next)
                yield return (next.Start, next.End, 37);
            if (ReadTablePeriod(rows, index, match.Index) is { } table)
                yield return (table.Start, table.End, 36);
        }
    }

    private static (string Start, string End)? ReadTablePeriod(IReadOnlyList<Row> rows, int index, int offset)
    {
        var heading = rows[index];
        var (cell, _) = heading.CellAt(offset);
        if (cell is null) return null;
        var slots = rows.Skip(Math.Max(0, index - 3)).Take(9)
            .Where(row => row.Page == heading.Page && row.Top >= heading.Top - 0.014 && row.Top <= heading.Top + 0.033)
            .SelectMany(row => row.Cells).Where(item => item.Left > cell.Left + 0.02).OrderBy(item => item.Left).ToArray();
        var dates = slots.Where(slot => Regex.IsMatch(slot.Text, $"^{DatePattern}$", Options)).ToArray();
        if (dates.Length != 2 || !slots.Any(slot => slot.Left < dates[0].Left && Regex.IsMatch(slot.Text, @"\b(?:from|dari|mula|mulai)\b", Options)) ||
            !slots.Any(slot => slot.Left > dates[0].Left && slot.Left < dates[1].Left && Regex.IsMatch(slot.Text, @"\b(?:to|tamat|hingga)\b", Options)))
            return null;
        var start = NormalizeDate(dates[0].Text);
        var end = NormalizeDate(dates[1].Text);
        return start is not null && end is not null && string.CompareOrdinal(start, end) <= 0 ? (start, end) : null;
    }

    private static (string Start, string End)? ReadRange(string value)
    {
        var dates = DateRegex.Matches(value).Cast<Match>().ToArray();
        if (dates.Length != 2) return null;
        var join = value[(dates[0].Index + dates[0].Length)..dates[1].Index];
        if (!Regex.IsMatch(join, @"\b(?:to|until|through|hingga|sampai)\b|^\s*[-–]\s*$", Options)) return null;
        var start = NormalizeDate(dates[0].Value);
        var end = NormalizeDate(dates[1].Value);
        return start is not null && end is not null && string.CompareOrdinal(start, end) <= 0 ? (start, end) : null;
    }

    private static string? SingleDate(string value)
    {
        var match = DateRegex.Match(value);
        return match.Success && match.Index <= 100 ? NormalizeDate(match.Value) : null;
    }

    private static string? NormalizeDate(string value) =>
        DateOnly.TryParseExact(value, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out var date)
            ? date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : null;

    private static string? Identifier(string value)
    {
        var match = IdentifierRegex.Match(value);
        if (!match.Success || !match.Value.Any(char.IsDigit) || DateRegex.IsMatch(match.Value) ||
            !match.Value.Any(char.IsLetter) && (match.Value.Count(char.IsDigit) < 8 || !match.Value.All(char.IsDigit))) return null;
        return Regex.Replace(match.Value, @"\s+", "").ToUpperInvariant();
    }

    private static string? Plate(string value)
    {
        var match = PlateRegex.Match(value);
        return match.Success ? (match.Groups["prefix"].Value + match.Groups["number"].Value + match.Groups["suffix"].Value).ToUpperInvariant() : null;
    }

    private static string? Money(string value)
    {
        var matches = MoneyRegex.Matches(value);
        if (matches.Count != 1 || matches[0].Index > 60 ||
            !decimal.TryParse(matches[0].Value, NumberStyles.AllowThousands | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount))
            return null;
        return amount.ToString("0.00", CultureInfo.InvariantCulture);
    }

    private static string? PositiveMoney(string value) => Money(value) is { } money && money != "0.00" ? money : null;

    private static IReadOnlyList<Row> ReadRows(string rawText, IReadOnlyList<GoogleDocumentAiLayoutLine> lines)
    {
        if (lines.Count == 0)
            return rawText.Split('\n').Select((line, index) =>
                new Row(1, index * 0.016, [new Cell(line.Trim(), 0, 1)])).ToArray();

        var rows = new List<Row>();
        var selectedPages = lines.Select(line => line.Page).Distinct().Order().Take(4).ToHashSet();
        foreach (var line in lines.Where(line => selectedPages.Contains(line.Page) && !string.IsNullOrWhiteSpace(line.Text))
            .OrderBy(line => line.Page).ThenBy(line => line.Bottom).ThenBy(line => line.Left))
        {
            var cell = new Cell(Regex.Replace(line.Text.Trim(), @"\s+", " "), line.Left, line.Right);
            if (rows.Count == 0 || rows[^1].Page != line.Page || line.Bottom - rows[^1].Top > 0.0045)
                rows.Add(new Row(line.Page, line.Bottom, [cell]));
            else
                rows[^1].Cells.Add(cell);
        }
        foreach (var row in rows) row.Cells.Sort((left, right) => left.Left.CompareTo(right.Left));
        return rows;
    }

    private static string FieldName(string key) => Regex.Replace(key, @"[A-Z]", " $0").ToLowerInvariant();
    private sealed record Candidate(string Value, int Rank);
    private sealed record Cell(string Text, double Left, double Right);
    private sealed record Row(int Page, double Top, List<Cell> Cells)
    {
        public string Text => string.Join('\t', Cells.Select(cell => cell.Text));

        public (Cell? Cell, int LocalIndex) CellAt(int index)
        {
            foreach (var cell in Cells)
            {
                if (index < cell.Text.Length) return (cell, index);
                index -= cell.Text.Length + 1;
            }
            return (null, 0);
        }
    }
}
