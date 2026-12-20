namespace ClubOS.Core.Utilities;

public readonly record struct FuzzyMatchResult(int Score, string MatchType)
{
    public bool IsMatch => Score > 0;
    public static readonly FuzzyMatchResult None = new(0, "none");
}

/// <summary>
/// Persian-aware approximate (fuzzy) name and identifier matcher.
/// Normalizes Arabic/Persian character variants, half-spaces, digits, diacritics,
/// and supports token reordering, compound-word compaction, Damerau-Levenshtein
/// edit distance (including adjacent transpositions), and bigram similarity.
/// </summary>
public static class PersianFuzzyMatcher
{
    public const int MinimumFuzzyScore = 45;

    public static string NormalizeForSearch(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return string.Empty;
        }

        var normalizedDigits = PersianDateHelper.NormalizeDigits(input.Trim());
        var sb = new System.Text.StringBuilder(normalizedDigits.Length);
        var lastWasSpace = true;

        foreach (var raw in normalizedDigits)
        {
            // Skip Arabic diacritics (harakat), tatweel, superscript alef, isolated hamza, BOM/zero-width joiner
            if (raw is (>= '\u064B' and <= '\u065F') or '\u0670' or '\u0640' or '\u0621' or '\uFEFF' or '\u200D' or '\u200E' or '\u200F')
            {
                continue;
            }

            // Treat ZWNJ (half-space) and common separators as spaces
            if (raw is '\u200C' or '-' or '_' or '.' or '/' or '\\' or '،' or ',' or ':' or ';' or '(' or ')')
            {
                if (!lastWasSpace)
                {
                    sb.Append(' ');
                    lastWasSpace = true;
                }
                continue;
            }

            if (char.IsWhiteSpace(raw))
            {
                if (!lastWasSpace)
                {
                    sb.Append(' ');
                    lastWasSpace = true;
                }
                continue;
            }

            var mapped = raw switch
            {
                '\u064A' or '\u0649' or '\u06D2' or '\u0626' => '\u06CC', // ي / ى / ے / ئ -> ی
                '\u0643' or '\u06AA' => '\u06A9',                         // ك / ڪ -> ک
                '\u0622' or '\u0623' or '\u0625' or '\u0671' => '\u0627', // آ / أ / إ / ٱ -> ا
                '\u0624' => '\u0648',                                     // ؤ -> و
                '\u0629' or '\u06C0' => '\u0647',                         // ة / ۀ -> ه
                _ => char.ToLowerInvariant(raw)
            };

            sb.Append(mapped);
            lastWasSpace = false;
        }

        if (sb.Length > 0 && sb[^1] == ' ')
        {
            sb.Length--;
        }

        return sb.ToString();
    }

    public static string Compact(string normalized) =>
        normalized.IndexOf(' ') >= 0 ? normalized.Replace(" ", string.Empty) : normalized;

    public static string ExtractDigits(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return string.Empty;
        }

        var norm = PersianDateHelper.NormalizeDigits(input);
        var sb = new System.Text.StringBuilder(norm.Length);
        foreach (var ch in norm)
        {
            if (ch is >= '0' and <= '9')
            {
                sb.Append(ch);
            }
        }
        return sb.ToString();
    }

    public static FuzzyMatchResult ScoreMember(
        string? query,
        string firstName,
        string lastName,
        string memberCode,
        string? phoneNumber,
        string? cardNumber,
        string? nationalCode,
        IEnumerable<int>? fingerprintIds = null)
    {
        var qNorm = NormalizeForSearch(query);
        if (string.IsNullOrEmpty(qNorm))
        {
            return new FuzzyMatchResult(100, "exact");
        }

        var qCompact = Compact(qNorm);
        var fullName = string.IsNullOrWhiteSpace(firstName) ? lastName
            : string.IsNullOrWhiteSpace(lastName) ? firstName
            : $"{firstName} {lastName}";
        var reversedName = string.IsNullOrWhiteSpace(firstName) ? lastName
            : string.IsNullOrWhiteSpace(lastName) ? firstName
            : $"{lastName} {firstName}";

        var best = FuzzyMatchResult.None;

        void Consider(FuzzyMatchResult candidate)
        {
            if (candidate.Score > best.Score)
            {
                best = candidate;
            }
        }

        // 1. Name matching (full, reversed, first, last)
        Consider(MatchNormalizedText(qNorm, qCompact, NormalizeForSearch(fullName)));
        if (best.Score < 100 && !string.IsNullOrWhiteSpace(firstName) && !string.IsNullOrWhiteSpace(lastName))
        {
            var rev = MatchNormalizedText(qNorm, qCompact, NormalizeForSearch(reversedName));
            Consider(rev.Score >= 95 ? new FuzzyMatchResult(95, "exact") : rev);
        }

        // 2. Identifiers (member code, phone, card, national code, fingerprint IDs)
        var codeNorm = NormalizeForSearch(memberCode);
        if (!string.IsNullOrEmpty(codeNorm))
        {
            if (codeNorm == qNorm || Compact(codeNorm) == qCompact)
                Consider(new FuzzyMatchResult(98, "exact"));
            else if (codeNorm.Contains(qNorm, StringComparison.Ordinal) || Compact(codeNorm).Contains(qCompact, StringComparison.Ordinal))
                Consider(new FuzzyMatchResult(88, "contains"));
        }

        var qDigits = ExtractDigits(query);
        var qHasOnlyDigitsOrSymbols = qDigits.Length > 0 && qCompact.All(ch => ch is >= '0' and <= '9' or '#');
        if (qDigits.Length > 0 && qHasOnlyDigitsOrSymbols)
        {
            CheckDigits(qDigits, phoneNumber, ref best);
            CheckDigits(qDigits, cardNumber, ref best);
            CheckDigits(qDigits, nationalCode, ref best);

            if (fingerprintIds is not null && int.TryParse(qDigits, out var fpQuery))
            {
                foreach (var fid in fingerprintIds)
                {
                    if (fid == fpQuery)
                    {
                        Consider(new FuzzyMatchResult(96, "exact"));
                        break;
                    }
                }
            }
        }
        else
        {
            // Non-numeric card/code fallback
            var cardNorm = NormalizeForSearch(cardNumber);
            if (!string.IsNullOrEmpty(cardNorm) && cardNorm.Contains(qNorm, StringComparison.Ordinal))
            {
                Consider(new FuzzyMatchResult(86, "contains"));
            }
        }

        return best.Score >= MinimumFuzzyScore ? best : FuzzyMatchResult.None;
    }

    public static FuzzyMatchResult MatchText(string? query, string? target)
    {
        var qNorm = NormalizeForSearch(query);
        if (string.IsNullOrEmpty(qNorm)) return FuzzyMatchResult.None;
        var result = MatchNormalizedText(qNorm, Compact(qNorm), NormalizeForSearch(target));
        return result.Score >= MinimumFuzzyScore ? result : FuzzyMatchResult.None;
    }

    private static void CheckDigits(string qDigits, string? targetRaw, ref FuzzyMatchResult best)
    {
        var tDigits = ExtractDigits(targetRaw);
        if (string.IsNullOrEmpty(tDigits)) return;

        if (tDigits == qDigits)
        {
            if (97 > best.Score) best = new FuzzyMatchResult(97, "exact");
            return;
        }

        if (qDigits.Length >= 2 && tDigits.Contains(qDigits, StringComparison.Ordinal))
        {
            if (88 > best.Score) best = new FuzzyMatchResult(88, "contains");
            return;
        }

        if (qDigits.Length >= 5 && Math.Abs(tDigits.Length - qDigits.Length) <= 1)
        {
            var dist = DamerauLevenshteinDistance(qDigits, tDigits);
            if (dist == 1 && 72 > best.Score)
            {
                best = new FuzzyMatchResult(72, "fuzzy");
            }
        }
    }

    private static FuzzyMatchResult MatchNormalizedText(string qNorm, string qCompact, string tNorm)
    {
        if (string.IsNullOrEmpty(tNorm)) return FuzzyMatchResult.None;
        var tCompact = Compact(tNorm);

        // Exact full match (including space/ZWNJ differences like امیرحسین vs امیر حسین)
        if (tNorm == qNorm || tCompact == qCompact)
        {
            return new FuzzyMatchResult(100, "exact");
        }

        // Prefix match
        if (tNorm.StartsWith(qNorm, StringComparison.Ordinal) || tCompact.StartsWith(qCompact, StringComparison.Ordinal))
        {
            return new FuzzyMatchResult(92, "prefix");
        }

        // Substring match
        if (qCompact.Length >= 2 && (tNorm.Contains(qNorm, StringComparison.Ordinal) || tCompact.Contains(qCompact, StringComparison.Ordinal)))
        {
            return new FuzzyMatchResult(84, "contains");
        }

        // Whole-string compact edit distance (great for compound names & merged/split typos: امیرحسین <-> امیر هسین)
        var bestScore = 0;
        var bestType = "none";

        if (qCompact.Length >= 3 && tCompact.Length >= 3)
        {
            var maxLen = Math.Max(qCompact.Length, tCompact.Length);
            var maxDist = AdaptiveMaxDistance(maxLen);
            if (Math.Abs(qCompact.Length - tCompact.Length) <= maxDist)
            {
                var dist = DamerauLevenshteinDistance(qCompact, tCompact);
                if (dist <= maxDist)
                {
                    var sim = 1.0 - (dist / (double)maxLen);
                    if (sim >= 0.55)
                    {
                        var sc = (int)Math.Round(48 + sim * 34); // 67..82 range
                        if (sc > bestScore)
                        {
                            bestScore = sc;
                            bestType = "fuzzy";
                        }
                    }
                }
            }
        }

        // Token-by-token matching (handles swapped names, partial tokens, and per-token typos)
        var qTokens = qNorm.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var tTokens = tNorm.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (qTokens.Length > 0 && tTokens.Length > 0)
        {
            var totalScore = 0;
            var exactTokenHits = 0;
            var matchedTokens = 0;

            foreach (var qt in qTokens)
            {
                var tokBest = 0;
                var tokExact = false;

                foreach (var tt in tTokens)
                {
                    var (s, isExact) = ScoreToken(qt, tt);
                    if (s > tokBest)
                    {
                        tokBest = s;
                        tokExact = isExact;
                    }
                    if (tokBest == 100) break;
                }

                if (tokBest > 0)
                {
                    matchedTokens++;
                    if (tokExact) exactTokenHits++;
                    totalScore += tokBest;
                }
            }

            if (matchedTokens > 0)
            {
                var avgAll = totalScore / (double)qTokens.Length;
                int score;
                string type;

                if (matchedTokens == qTokens.Length)
                {
                    if (exactTokenHits == qTokens.Length)
                    {
                        score = Math.Clamp((int)Math.Round(avgAll * 0.90), 80, 90);
                        type = "contains";
                    }
                    else
                    {
                        score = Math.Clamp((int)Math.Round(avgAll * 0.85), 50, 82);
                        type = "fuzzy";
                    }
                }
                else
                {
                    // Partial multi-word hit (e.g., 1 of 2 words matched closely)
                    score = (int)Math.Round(avgAll * 0.96);
                    type = "fuzzy";
                }

                if (score >= MinimumFuzzyScore && score > bestScore)
                {
                    bestScore = score;
                    bestType = type;
                }
            }
        }

        // Character bigram Dice similarity fallback for heavily scrambled multi-char names
        if (bestScore < MinimumFuzzyScore && qCompact.Length >= 4 && tCompact.Length >= 4)
        {
            var dice = BigramDiceSimilarity(qCompact, tCompact);
            if (dice >= 0.55)
            {
                var sc = Math.Clamp((int)Math.Round(38 + dice * 30), MinimumFuzzyScore, 68);
                if (sc > bestScore)
                {
                    bestScore = sc;
                    bestType = "fuzzy";
                }
            }
        }

        return bestScore >= MinimumFuzzyScore ? new FuzzyMatchResult(bestScore, bestType) : FuzzyMatchResult.None;
    }

    private static (int Score, bool IsExact) ScoreToken(string qt, string tt)
    {
        if (qt == tt) return (100, true);
        if (tt.StartsWith(qt, StringComparison.Ordinal)) return (92, true);
        if (qt.Length >= 3 && tt.Contains(qt, StringComparison.Ordinal)) return (84, true);

        // Fuzzy edit distance on whole token
        var minLen = Math.Min(qt.Length, tt.Length);
        var maxLen = Math.Max(qt.Length, tt.Length);
        if (maxLen <= 2 || minLen < 2) return (0, false);

        var maxDist = AdaptiveMaxDistance(maxLen);
        if (Math.Abs(qt.Length - tt.Length) <= maxDist)
        {
            var dist = DamerauLevenshteinDistance(qt, tt);
            if (dist <= maxDist)
            {
                var sim = 1.0 - (dist / (double)maxLen);
                if (sim >= 0.55)
                {
                    return ((int)Math.Round(42 + sim * 42), false); // 65..84
                }
            }
        }

        // Sliding window inside longer target token (e.g., "کرمی" inside "محمدکریمی")
        if (qt.Length >= 3 && tt.Length > qt.Length)
        {
            var winMaxDist = AdaptiveMaxDistance(qt.Length);
            var bestWinDist = winMaxDist + 1;
            var bestWinLen = qt.Length;

            foreach (var winLen in qt.Length >= 4 ? new[] { qt.Length, qt.Length - 1 } : new[] { qt.Length })
            {
                if (winLen > tt.Length) continue;
                var targetSpan = tt.AsSpan();
                var qSpan = qt.AsSpan();
                for (var start = 0; start <= tt.Length - winLen; start++)
                {
                    var d = DamerauLevenshteinDistance(qSpan, targetSpan.Slice(start, winLen));
                    if (d < bestWinDist)
                    {
                        bestWinDist = d;
                        bestWinLen = Math.Max(qt.Length, winLen);
                        if (bestWinDist == 0) break;
                    }
                }
                if (bestWinDist == 0) break;
            }

            if (bestWinDist <= winMaxDist)
            {
                var sim = 1.0 - (bestWinDist / (double)bestWinLen);
                if (sim >= 0.55)
                {
                    return ((int)Math.Round(40 + sim * 38), false); // 61..78
                }
            }
        }

        return (0, false);
    }

    private static int AdaptiveMaxDistance(int length) => length switch
    {
        <= 2 => 0,
        <= 4 => 1,
        <= 7 => 2,
        _ => 3
    };

    /// <summary>
    /// Optimal String Alignment (restricted Damerau-Levenshtein) distance.
    /// Counts insertion, deletion, substitution, and adjacent character transposition as cost 1.
    /// </summary>
    public static int DamerauLevenshteinDistance(ReadOnlySpan<char> source, ReadOnlySpan<char> target)
    {
        var n = source.Length;
        var m = target.Length;
        if (n == 0) return m;
        if (m == 0) return n;

        var d = new int[n + 1, m + 1];
        for (var i = 0; i <= n; i++) d[i, 0] = i;
        for (var j = 0; j <= m; j++) d[0, j] = j;

        for (var i = 1; i <= n; i++)
        {
            for (var j = 1; j <= m; j++)
            {
                var cost = source[i - 1] == target[j - 1] ? 0 : 1;
                var val = Math.Min(
                    Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1),
                    d[i - 1, j - 1] + cost);

                if (i > 1 && j > 1 && source[i - 1] == target[j - 2] && source[i - 2] == target[j - 1])
                {
                    val = Math.Min(val, d[i - 2, j - 2] + 1);
                }

                d[i, j] = val;
            }
        }

        return d[n, m];
    }

    private static double BigramDiceSimilarity(string a, string b)
    {
        if (a.Length < 2 || b.Length < 2) return 0.0;

        var counts = new Dictionary<int, int>(a.Length);
        var totalA = a.Length - 1;
        var totalB = b.Length - 1;

        for (var i = 0; i < totalA; i++)
        {
            var key = (a[i] << 16) | a[i + 1];
            counts[key] = counts.TryGetValue(key, out var c) ? c + 1 : 1;
        }

        var intersection = 0;
        for (var j = 0; j < totalB; j++)
        {
            var key = (b[j] << 16) | b[j + 1];
            if (counts.TryGetValue(key, out var c) && c > 0)
            {
                intersection++;
                counts[key] = c - 1;
            }
        }

        return (2.0 * intersection) / (totalA + totalB);
    }
}
