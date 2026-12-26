using System.Text.RegularExpressions;

namespace Sanitizer.Core;

/// <summary>One pattern. If it has a group named "v", only that group is the secret.</summary>
internal sealed record Rule(SecretKind Kind, Regex Pattern, Func<string, bool>? IsReal = null);

internal static class Rules
{
    // Every open-ended repeat is either bounded or anchored, so a huge copy cannot make a pattern crawl.
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(3);

    internal static Regex Make(string pattern, RegexOptions extra = RegexOptions.None) =>
        new(pattern, RegexOptions.CultureInvariant | RegexOptions.Compiled | extra, Limit);

    private const string SecretName =
        @"(?:password|passwd|pwd|passphrase|secret|token|api[_-]?key|access[_-]?key|account[_-]?key|private[_-]?key|auth[_-]?key)(?-i:(?![a-z]))";

    private const string UpiHandles =
        "ybl|ibl|axl|upi|paytm|ptyes|ptaxis|pthdfc|ptsbi|okaxis|okhdfcbank|okicici|oksbi|apl|yapl|rapl|waicici|wahdfcbank|waaxis|wasbi|" +
        "fam|kotak|sbi|icici|hdfcbank|axisbank|axisb|jupiteraxis|ikwik|freecharge|airtel|postbank|barodampay|idfcbank|indus|federal|" +
        "yesbank|yescred|superyes|naviaxis|cnrb|pnb|unionbank|timecosmos|tapicici|shriramhdfcbank|payzapp|slc";

    // References to a secret rather than the secret: ${X}, $X, %X%, {{x}}, <your-key>, [API_KEY], *****, config.key, getKey(
    private static readonly Regex Reference = Make(
        @"^(?:\$\{|\$[A-Z_]+$|%\w+%$|\{\{|<|\[[A-Z_]+\]|(.)\1+$|[A-Za-z_$][\w$]*(?:[(\[]|(?:\.[A-Za-z_$][\w$]*)+(?:[(\[]|$)))");

    private static readonly Regex LooksChosen = Make(@"^(?=.*[A-Za-z])(?=.*[\d!@#$%^*]).+$");

    private static bool IsValue(string value) => !Reference.IsMatch(value);
    private static bool IsQuotedValue(string value) =>
        IsValue(value) && value.ToLowerInvariant() is not ("password" or "passphrase" or "secret" or "api_key" or "api-key" or "apikey");
    private static bool IsBareValue(string value) => IsValue(value) && LooksChosen.IsMatch(value);

    public static readonly Rule[] Always =
    [
        new(SecretKind.PrivateKey, Make(@"-----BEGIN [A-Z0-9 ]{0,40}PRIVATE KEY(?: BLOCK)?-----(?:[\s\S]*?-----END [A-Z0-9 ]{0,40}PRIVATE KEY(?: BLOCK)?-----|[\s\S]*)")),
        new(SecretKind.ApiKey, Make(@"(?<![A-Za-z0-9])(?:" + string.Join('|',
            @"sk-(?=[A-Za-z_-]*\d)[A-Za-z0-9_-]{20,}",
            @"(?:sk|rk|pk)_(?:live|test)_[A-Za-z0-9]{10,}",
            @"whsec_[A-Za-z0-9+/=]{16,}",
            @"gh[pousr]_[A-Za-z0-9]{30,}",
            @"github_pat_[A-Za-z0-9_]{30,}",
            @"glpat-[A-Za-z0-9_-]{20,}",
            @"(?:AKIA|ASIA)[A-Z0-9]{16}(?![A-Za-z0-9])",
            @"AIza[A-Za-z0-9_-]{35}",
            @"GOCSPX-[A-Za-z0-9_-]{20,}",
            @"xox[abeoprs]-[A-Za-z0-9-]{10,}",
            @"xapp-[A-Za-z0-9-]{20,}",
            @"SG\.[A-Za-z0-9_-]{16,}\.[A-Za-z0-9_-]{16,}",
            @"npm_[A-Za-z0-9]{36}",
            @"pypi-[A-Za-z0-9_-]{40,}",
            @"hf_[A-Za-z0-9]{30,}",
            @"gsk_[A-Za-z0-9]{40,}",
            @"xai-[A-Za-z0-9]{40,}",
            @"pplx-[A-Za-z0-9]{40,}",
            @"r8_[A-Za-z0-9]{30,}",
            @"do[opr]_v1_[a-f0-9]{40,}",
            @"rzp_(?:live|test)_[A-Za-z0-9]{10,}",
            @"sbp_[a-f0-9]{40}",
            @"sb_secret_[A-Za-z0-9_-]{20,}",
            @"shp(?:at|ca|pa|ss)_[a-fA-F0-9]{32}",
            @"SK[0-9a-f]{32}(?![A-Za-z0-9])",
            @"\d{8,10}:AA[A-Za-z0-9_-]{33}") + ")")),
        new(SecretKind.ApiKey, Make(@"https://(?:hooks\.slack\.com/services|(?:canary\.|ptb\.)?discord(?:app)?\.com/api/webhooks)/[A-Za-z0-9_/-]{20,}")),
        new(SecretKind.Token, Make(@"(?<![A-Za-z0-9_-])eyJ[A-Za-z0-9_-]{8,}\.[A-Za-z0-9_-]{8,}(?:\.[A-Za-z0-9_-]*)?")),
        new(SecretKind.Token, Make(@"(?<![A-Za-z0-9])ya29\.[A-Za-z0-9_-]{20,}")),
        new(SecretKind.Token, Make(@"\b(?:Bearer|Basic)[ \t]+(?<v>(?=[A-Za-z._~+/=-]{0,200}\d)[A-Za-z0-9._~+/=-]{16,})", RegexOptions.IgnoreCase)),
        new(SecretKind.Token, Make(@"[?&#](?:access_token|refresh_token|id_token|auth_token|token|api_?key|key|sig|signature|x-amz-signature|x-amz-security-token|client_secret|code)=(?<v>[^\s&#""'<>\[\]]{8,})", RegexOptions.IgnoreCase), IsBareValue),
        new(SecretKind.Password, Make(@"(?<![A-Za-z0-9])[a-z][a-z0-9+.-]{1,20}://[^\s/:@""']{0,100}:(?<v>[^\s/@""'\[\]]{1,200})@", RegexOptions.IgnoreCase), IsValue),
        new(SecretKind.Password, Make(SecretName + @"[\w-]{0,40}[""']?[ \t]*(?::[ \t]*str(?:ing)?\??[ \t]*=|:=|=>|[:=])[ \t]*(?<q>[""'`])(?<v>[^\s""'`]{6,400})\k<q>", RegexOptions.IgnoreCase), IsQuotedValue),
        new(SecretKind.Password, Make(SecretName + @"[\w-]{0,40}[""']?[ \t]*(?::=|=>|[:=])[ \t]*(?<v>[^\s""'`,;&<>=][^\s""'`,;&<>]{4,400})", RegexOptions.IgnoreCase), IsBareValue),
        new(SecretKind.Password, Make(@"^[ \t]*(?:export[ \t]+)?[A-Z0-9_]{0,60}(?:PASSWORD|PASSWD|PWD|SECRET|TOKEN|KEY|PASS)(?:_[A-Z0-9_]{1,40})?=(?<v>[^\s""'`]{6,400})[ \t]*\r?$", RegexOptions.Multiline), IsValue),
        new(SecretKind.Pan, Make(@"(?<![A-Za-z0-9])[A-Z]{3}[ABCFGHJLPT][A-Z]\d{4}[A-Z](?![A-Za-z0-9])")),
        new(SecretKind.Ifsc, Make(@"(?<![A-Za-z0-9])[A-Z]{4}0[A-Z0-9]{6}(?![A-Za-z0-9])")),
        new(SecretKind.Upi, Make(@"(?<![\w.-])[\w.-]{2,64}@(?:" + UpiHandles + @")(?![\w-]|\.\w)", RegexOptions.IgnoreCase)),
        new(SecretKind.Email, Make(@"(?<![\w.+%-])(?<!://[^\s/@]{0,200})(?!git@|no-?reply@)[\w.+%-]{1,64}@(?:[A-Za-z0-9-]{1,63}\.){1,6}[A-Za-z]{2,24}(?![A-Za-z0-9])", RegexOptions.IgnoreCase)),
        new(SecretKind.Phone, Make(@"(?<![\w.+-])(?:\+?91[ -]?|0)?[6-9]\d{4}[ -]?\d{5}(?![\w]|[.-]\d)")),
        new(SecretKind.Phone, Make(@"(?<![\w+])\+\d{1,3}(?:[ .-]?\(?\d{1,4}\)?){2,5}(?!\w)"), value => value.Count(char.IsAsciiDigit) is >= 9 and <= 15),
        new(SecretKind.Phone, Make(@"(?<![\w.-])(?:\(\d{3}\) ?|\d{3}-)\d{3}-\d{4}(?![\w-])")),
    ];

    private const string CardShape =
        @"(?<!\d)(?<!\d{4}[ -])(?:(?:4\d{3}|5[0-5]\d{2}|2[2-7]\d{2}|35\d{2}|6[05]\d{2}|8[12]\d{2})(?<s>[ -]?)\d{4}\k<s>\d{4}\k<s>\d{4}|3[47]\d{2}(?<s>[ -]?)\d{6}\k<s>\d{5}|3[068]\d{2}(?<s>[ -]?)\d{6}\k<s>\d{4})(?!\d)";
    private const string AadhaarShape = @"(?<!\d)(?<!\d{4}[ -])[2-9]\d{3}(?<s>[ -]?)\d{4}\k<s>\d{4}(?!\d|[ -]\d{4}(?!\d))";

    public static readonly Rule[] TextOnly =
    [
        new(SecretKind.Card, Make(CardShape), Checksums.Luhn),
        new(SecretKind.Aadhaar, Make(AadhaarShape), Checksums.Verhoeff),
    ];

    private static bool IsRandomLooking(string value) =>
        value.Count(char.IsAsciiLetterUpper) >= 3 && value.Count(char.IsAsciiLetterLower) >= 3 && value.Count(char.IsAsciiDigit) >= 3;

    private static bool HasDigits(string value) => value.Count(char.IsAsciiDigit) >= 2;

    private const string MisreadDigit = "[0-9OoeIlSBZ;]";

    // Text recognition confuses 0/O/e and 1/I/l, and glues a label to the value beside it. A box too many
    // is better than a key left showing, so these are looser than the rules for copied text.
    public static readonly Rule[] ImageOnly =
    [
        new(SecretKind.PrivateKey, Make(@"BEGIN [A-Z0-9 ]{0,40}PRIVATE KEY[\s\S]*?(?:END [A-Z0-9 ]{0,40}PRIVATE KEY[^\s]*|\z)")),
        new(SecretKind.ApiKey, Make(@"(?<![\w+/=.-])[\w+/=-]{20,}"), IsRandomLooking),
        new(SecretKind.ApiKey, Make(@"A[KX][Il1]A[A-Z0-9l]{14,18}(?![A-Za-z0-9])"), HasDigits),
        new(SecretKind.ApiKey, Make(@"A[Il1][zZ]a[\w-]{25,}")),
        new(SecretKind.ApiKey, Make(@"(?<![A-Za-z0-9])(?:[srp]k|rzp)[_ ](?:[l1I]ive|test)[_ ][A-Za-z0-9]{8,}")),
        new(SecretKind.ApiKey, Make(@"(?<![A-Za-z0-9])gh[pousr][_ ][A-Za-z0-9]{20,}")),
        new(SecretKind.Token, Make(@"(?<![A-Za-z0-9])eyJ[\w.-]{12,}")),
        new(SecretKind.Pan, Make(@"(?:PAN:?|(?<![A-Za-z0-9]))[A-Z]{3}[ABCFGHJLPT][A-Z][0-9OIl]{4}[A-Z](?![A-Za-z0-9])"), HasDigits),
        new(SecretKind.Ifsc, Make(@"(?:IFSC:?|(?<![A-Za-z0-9]))[A-Z]{4}[0Oe][0-9OIle]{6}(?![A-Za-z0-9])"), HasDigits),
        new(SecretKind.Card, Make(CardShape), Checksums.Luhn),
        new(SecretKind.Aadhaar, Make(AadhaarShape), Checksums.Verhoeff),
        new(SecretKind.Card, Make(@"(?<![\w-])" + MisreadDigit + @"{4}(?:[ -]" + MisreadDigit + @"{4}){3}(?!\w)"), value => value.Count(char.IsAsciiDigit) >= 6),
        new(SecretKind.Card, Make(@"(?<![\w-])3[47]" + MisreadDigit + @"{2}[ -]" + MisreadDigit + @"{6}[ -]" + MisreadDigit + @"{5}(?!\w)"), value => value.Count(char.IsAsciiDigit) >= 8),
        new(SecretKind.Aadhaar, Make(@"(?<![\w-])" + MisreadDigit + @"{4}(?:[ -]" + MisreadDigit + @"{4}){2}(?![\w])"), value => value.Count(char.IsAsciiDigit) >= 6),
    ];
}
