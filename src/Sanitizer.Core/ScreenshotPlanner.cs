using System.Drawing;
using System.Text;

namespace Sanitizer.Core;

public sealed record WordBox(string Text, RectangleF Box);
public sealed record TextLine(IReadOnlyList<WordBox> Words);

/// <param name="Boxes">Areas to black out, in image pixels.</param>
/// <param name="Count">How many separate secrets they hide.</param>
public sealed record RedactionPlan(IReadOnlyList<RectangleF> Boxes, int Count);

/// <summary>Turns recognised text into the areas of a screenshot that must be blacked out.</summary>
public static class ScreenshotPlanner
{
    // Values that recognition tends to split into pieces. Digits-only kinds are left out: joining
    // neighbouring table cells would invent phone numbers.
    private static readonly HashSet<SecretKind> CanBeSplit =
        [SecretKind.ApiKey, SecretKind.Token, SecretKind.Pan, SecretKind.Ifsc, SecretKind.Upi, SecretKind.Email, SecretKind.Custom];

    /// <param name="readings">The same image read several times, for example at different sizes.</param>
    public static RedactionPlan Plan(IReadOnlyList<IReadOnlyList<TextLine>> readings, Detector detector)
    {
        var secrets = new List<Secret>();
        foreach (var found in readings.SelectMany(reading => FindSecrets(reading, detector)))
        {
            // The same secret seen in another reading: keep one entry covering both.
            var same = secrets.Where(s => s.Boxes.Any(a => found.Boxes.Any(b => a.IntersectsWith(b) || (s.IsKey && found.IsKey && IsShortGap(a, b))))).ToList();
            secrets.RemoveAll(same.Contains);
            secrets.Add(new Secret(found.IsKey || same.Any(s => s.IsKey), [.. same.SelectMany(s => s.Boxes), .. found.Boxes]));
        }
        return new RedactionPlan([.. secrets.SelectMany(s => s.IsKey ? s.Boxes.Concat(Gaps(s.Boxes)) : s.Boxes).Select(Pad)], secrets.Count);
    }

    private sealed record Secret(bool IsKey, List<RectangleF> Boxes);

    /// <summary>A few characters of a key left between two boxes, because no reading got the whole key.</summary>
    private static bool IsShortGap(RectangleF a, RectangleF b)
    {
        var height = Math.Min(a.Height, b.Height);
        var gap = Math.Max(a.Left, b.Left) - Math.Min(a.Right, b.Right);
        return gap > 0 && gap < height * 4 && Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Top, b.Top) > height / 2;
    }

    private static IEnumerable<RectangleF> Gaps(List<RectangleF> boxes) =>
        from a in boxes
        from b in boxes
        where a.Left < b.Left && IsShortGap(a, b)
        select RectangleF.FromLTRB(a.Right, Math.Min(a.Top, b.Top), b.Left, Math.Max(a.Bottom, b.Bottom));

    private static IEnumerable<Secret> FindSecrets(IReadOnlyList<TextLine> lines, Detector detector)
    {
        var words = lines.SelectMany((line, row) => line.Words.Select(w => (w.Text, w.Box, Row: row))).ToArray();
        var owner = new int[words.Length]; // Which secret each word belongs to; 0 is none.
        var kinds = new List<SecretKind> { default };

        // 1. The text as read.
        var page = new StringBuilder();
        var starts = new int[words.Length];
        for (var i = 0; i < words.Length; i++)
        {
            if (i > 0) page.Append(words[i].Row == words[i - 1].Row ? ' ' : '\n');
            starts[i] = page.Length;
            page.Append(words[i].Text);
        }
        foreach (var finding in detector.Find(page.ToString(), fromImage: true))
            Claim(finding.Kind, i => starts[i] < finding.End && starts[i] + words[i].Text.Length > finding.Start);

        // 2. Two or three neighbouring words joined up, for values that were split.
        for (var size = 2; size <= 3; size++)
        {
            for (var first = 0; first + size <= words.Length; first++)
            {
                var last = first + size - 1;
                if (words[first].Row != words[last].Row || owner[first..(last + 1)].Any(o => o != 0)) continue;
                var head = words[first].Text.Length;
                var tail = words[last].Text.Length;
                var joined = string.Concat(words[first..(last + 1)].Select(w => w.Text));
                if (joined.Length < 8) continue;
                foreach (var finding in detector.Find(joined, fromImage: true))
                    if (CanBeSplit.Contains(finding.Kind) && finding.Start < head && finding.End > joined.Length - tail)
                        Claim(finding.Kind, i => i >= first && i <= last);
            }
        }

        // 3. Leftover pieces of a key beside it, or at the start of the next line when it wraps.
        for (var i = 1; i < words.Length; i++)
        {
            if (!IsKey(owner[i - 1]) || !LooksLikePiece(words[i].Text)) continue;
            var sameRow = words[i].Row == words[i - 1].Row;
            if (owner[i] == 0 ? sameRow || Wraps(words[i - 1].Box, words[i].Box) : sameRow && IsKey(owner[i]))
                owner[i] = owner[i - 1];
        }
        for (var i = words.Length - 2; i >= 0; i--)
            if (owner[i] == 0 && IsKey(owner[i + 1]) && words[i].Row == words[i + 1].Row && LooksLikePiece(words[i].Text))
                owner[i] = owner[i + 1];

        for (var i = 1; i < words.Length - 1; i++)
        {
            if (owner[i] != 0 || words[i - 1].Row != words[i + 1].Row || !IsKey(owner[i - 1]) || !IsKey(owner[i + 1]) || words[i].Text.Length > 6) continue;
            var (one, two) = (owner[i - 1], owner[i + 1]);
            owner[i] = one;
            for (var j = 0; j < words.Length; j++)
                if (owner[j] == two) owner[j] = one;
        }

        return Enumerable.Range(0, words.Length).Where(i => owner[i] != 0).GroupBy(i => owner[i])
            .Select(secret => new Secret(IsKey(secret.Key), [.. secret.GroupBy(i => words[i].Row).Select(row => row.Select(i => words[i].Box).Aggregate(RectangleF.Union))]));

        void Claim(SecretKind kind, Func<int, bool> includes)
        {
            kinds.Add(kind);
            for (var i = 0; i < words.Length; i++)
                if (owner[i] == 0 && includes(i)) owner[i] = kinds.Count - 1;
        }

        bool IsKey(int secret) => secret != 0 && kinds[secret] is SecretKind.ApiKey or SecretKind.Token;
    }

    private static bool LooksLikePiece(string word) => word.Length >= 4 && word.Any(char.IsAsciiDigit) && word.Any(char.IsAsciiLetter);

    private static bool Wraps(RectangleF end, RectangleF next) =>
        next.Top > end.Top && next.Top - end.Bottom < end.Height * 1.5f && next.Left < end.Right;

    private static RectangleF Pad(RectangleF box)
    {
        var margin = Math.Max(2, box.Height * 0.2f);
        return RectangleF.Inflate(box, margin, margin);
    }
}
