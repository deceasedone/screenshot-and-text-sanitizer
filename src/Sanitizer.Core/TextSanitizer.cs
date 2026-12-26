using System.Text;

namespace Sanitizer.Core;

public static class TextSanitizer
{
    public static string Apply(string text, IReadOnlyList<Finding> findings)
    {
        if (findings.Count == 0) return text;
        var result = new StringBuilder(text.Length);
        var position = 0;
        foreach (var finding in findings)
        {
            result.Append(text, position, finding.Start - position).Append(Label(finding.Kind));
            position = finding.End;
        }
        return result.Append(text, position, text.Length - position).ToString();
    }

    public static string Label(SecretKind kind) => kind switch
    {
        SecretKind.PrivateKey => "[PRIVATE_KEY]",
        SecretKind.ApiKey => "[API_KEY]",
        SecretKind.Custom => "[HIDDEN]",
        _ => $"[{kind.ToString().ToUpperInvariant()}]",
    };
}
