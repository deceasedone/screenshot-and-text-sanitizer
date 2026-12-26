using System.Text.RegularExpressions;

namespace Sanitizer.Core;

/// <summary>Finds sensitive values in text. Safe to use from several threads.</summary>
public sealed class Detector
{
    private readonly Rule[] _textRules;
    private readonly Rule[] _imageRules;

    public Detector(IEnumerable<string>? customWords = null, IEnumerable<SecretKind>? disabled = null)
    {
        var off = disabled?.ToHashSet() ?? [];
        var words = (customWords ?? []).Select(w => w.Trim()).Where(w => w.Length > 0).Distinct().ToArray();
        Rule[] custom = words.Length == 0 ? [] : [new(SecretKind.Custom, CustomPattern(words))];

        _textRules = [.. Rules.Always.Concat(Rules.TextOnly).Where(r => !off.Contains(r.Kind)), .. custom];
        _imageRules = [.. Rules.Always.Concat(Rules.ImageOnly).Where(r => !off.Contains(r.Kind)), .. custom];
    }

    /// <summary>
    /// Returns matches in order, never overlapping. Text read from an image contains misread
    /// characters, so <paramref name="fromImage"/> uses looser patterns.
    /// </summary>
    /// <exception cref="RegexMatchTimeoutException">The text was too costly to check.</exception>
    public IReadOnlyList<Finding> Find(string text, bool fromImage = false)
    {
        if (fromImage) text = Straighten(text);
        var found = new List<Finding>();
        foreach (var rule in fromImage ? _imageRules : _textRules)
        {
            for (var match = rule.Pattern.Match(text); match.Success; match = match.NextMatch())
            {
                var group = match.Groups["v"];
                Capture secret = group.Success ? group : match;
                if (secret.Length > 0 && rule.IsReal?.Invoke(secret.Value) != false)
                    found.Add(new Finding(rule.Kind, secret.Index, secret.Length));
            }
        }
        return Merge(found);
    }

    /// <summary>Undoes common misreads one character at a time, so positions stay the same.</summary>
    private static string Straighten(string text) => string.Create(text.Length, text, (result, source) =>
    {
        for (var i = 0; i < source.Length; i++)
            result[i] = source[i] switch { 'Ø' or 'ø' => '0', 'ß' => '8', '–' or '—' => '-', var c => c };
    });

    private static List<Finding> Merge(List<Finding> found)
    {
        var merged = new List<Finding>();
        foreach (var next in found.OrderBy(f => f.Start))
        {
            if (merged.Count > 0 && next.Start < merged[^1].End)
            {
                var last = merged[^1];
                var kind = (SecretKind)Math.Min((int)last.Kind, (int)next.Kind);
                merged[^1] = new Finding(kind, last.Start, Math.Max(last.End, next.End) - last.Start);
            }
            else merged.Add(next);
        }
        return merged;
    }

    private static Regex CustomPattern(string[] words)
    {
        // Longest first, so "Acme Corp" wins over "Acme".
        var parts = words.OrderByDescending(w => w.Length).Select(word =>
            (char.IsLetterOrDigit(word[0]) ? @"(?<![\p{L}\p{N}])" : "") +
            string.Join(@"\s+", word.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(Regex.Escape)) +
            (char.IsLetterOrDigit(word[^1]) ? @"(?![\p{L}\p{N}])" : ""));
        return Rules.Make(string.Join('|', parts), RegexOptions.IgnoreCase);
    }
}
