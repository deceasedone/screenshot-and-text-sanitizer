using Sanitizer.Core;

namespace Sanitizer.Tests;

public class DetectorTests
{
    private static string Clean(string text, Detector? detector = null) =>
        TextSanitizer.Apply(text, (detector ?? new Detector()).Find(text));

    public static TheoryData<string, string> Secrets => new()
    {
        { Fakes.Anthropic, "[API_KEY]" },
        { Fakes.OpenAi, "[API_KEY]" },
        { Fakes.GitHub, "[API_KEY]" },
        { Fakes.Aws, "[API_KEY]" },
        { Fakes.Google, "[API_KEY]" },
        { Fakes.Slack, "[API_KEY]" },
        { Fakes.Stripe, "[API_KEY]" },
        { Fakes.Razorpay, "[API_KEY]" },
        { Fakes.Jwt, "[TOKEN]" },
        { Fakes.Card, "[CARD]" },
        { "4111111111111111", "[CARD]" },
        { "378282246310005", "[CARD]" },
        { Fakes.Aadhaar, "[AADHAAR]" },
        { "234123412346", "[AADHAAR]" },
        { Fakes.Pan, "[PAN]" },
        { "asha.rao@okhdfcbank", "[UPI]" },
        { "9876543210@ybl", "[UPI]" },
        { "HDFC0001234", "[IFSC]" },
        { "asha.rao+work@example.co.in", "[EMAIL]" },
        { "9876543210", "[PHONE]" },
        { "+91 98765 43210", "[PHONE]" },
        { "+1 415-555-0132", "[PHONE]" },
        { "(415) 555-0132", "[PHONE]" },
        { "+44 20 7946 0958", "[PHONE]" },
    };

    [Theory, MemberData(nameof(Secrets))]
    public void Replaces_the_secret_and_keeps_the_rest(string secret, string label)
    {
        Assert.Equal($"Here: {label}, thanks.", Clean($"Here: {secret}, thanks."));
        Assert.Equal($"\"{label}\"", Clean($"\"{secret}\""));
        Assert.Equal(label, Clean(secret));
    }

    [Theory]
    [InlineData("password: hunter2!", "password: [PASSWORD]")]
    [InlineData("DB_PASSWORD=correcthorse", "DB_PASSWORD=[PASSWORD]")]
    [InlineData("\"client_secret\": \"abcdefgh\"", "\"client_secret\": \"[PASSWORD]\"")]
    [InlineData("postgres://admin:s3cr3t@db.local:5432/x", "postgres://admin:[PASSWORD]@db.local:5432/x")]
    [InlineData("Server=db;User=sa;Password=P4ssw0rd;Timeout=5", "Server=db;User=sa;Password=[PASSWORD];Timeout=5")]
    [InlineData("Authorization: Bearer abcdef0123456789abcdef", "Authorization: Bearer [TOKEN]")]
    [InlineData("https://x.test/cb?access_token=abc123def456&s=1", "https://x.test/cb?access_token=[TOKEN]&s=1")]
    [InlineData("AWS_SECRET_ACCESS_KEY=wJalrXUtnFEMI/K7MDENG/bPxRfiCYzzzzzzzzzz", "AWS_SECRET_ACCESS_KEY=[PASSWORD]")]
    public void Replaces_values_that_have_a_telling_name(string text, string expected) =>
        Assert.Equal(expected, Clean(text));

    [Fact]
    public void Replaces_a_whole_private_key_block()
    {
        var pem = "-----BEGIN RSA " + "PRIVATE KEY-----\nMIIEow\nIBAAKC\n-----END RSA PRIVATE KEY-----";
        Assert.Equal("a\n[PRIVATE_KEY]\nb", Clean($"a\n{pem}\nb"));
    }

    [Fact]
    public void Replaces_a_private_key_that_was_only_partly_copied()
    {
        var pem = "-----BEGIN " + "PRIVATE KEY-----\nMIIEow\nIBAAKC";
        Assert.Equal("[PRIVATE_KEY]", Clean(pem));
    }

    [Theory]
    [InlineData("git@github.com:owner/repo.git")]
    [InlineData("3f786850e387550fdab836ed7e6dc881de23001b")]
    [InlineData("550e8400-e29b-41d4-a716-446655440000")]
    [InlineData("https://docs.google.com/document/d/1aB3dE6gH9jK2mN5pQ8sT1vW4yZ7bC0dF3gJ6mNpQrSt/edit")]
    [InlineData("1734912345")]
    [InlineData("1734912345678")]
    [InlineData("const token = getToken();")]
    [InlineData("password: string;")]
    [InlineData("apiKey = process.env.API_KEY2")]
    [InlineData("api_key=os.environ[\"KEY1\"]")]
    [InlineData("PASSWORD=${DB_PASSWORD}")]
    [InlineData("CancellationToken token = default;")]
    [InlineData("npm install react@19.2.0 @types/node@22")]
    [InlineData("Meeting on 2026-12-23 at 10:30, room 4512")]
    [InlineData("Order 4111 1111 1111 1112")]
    [InlineData("Ref 2341 2341 2341")]
    [InlineData("192.168.100.200:8080")]
    [InlineData("Forgot your password? Reset it here.")]
    [InlineData("")]
    public void Leaves_ordinary_text_alone(string text) => Assert.Equal(text, Clean(text));

    [Fact]
    public void Cleaning_twice_changes_nothing_more()
    {
        var once = Clean($"password={Fakes.GitHub} mail a@b.com https://u:pw12345@h.com/?token=abcdefgh12");
        Assert.Equal(once, Clean(once));
    }

    [Fact]
    public void Overlapping_matches_become_one_label()
    {
        var text = $"API_KEY={Fakes.GitHub}";
        var finding = Assert.Single(new Detector().Find(text));
        Assert.Equal(SecretKind.ApiKey, finding.Kind);
        Assert.Equal("API_KEY=[API_KEY]", Clean(text));
    }

    [Fact]
    public void Custom_words_match_whole_words_in_any_case()
    {
        var detector = new Detector(["Acme Corp", "ravi", "  ", "c++"]);
        Assert.Equal("[HIDDEN] hired [HIDDEN], not Ravindra; uses [HIDDEN]", Clean("ACME corp hired Ravi, not Ravindra; uses C++", detector));
    }

    [Fact]
    public void Switched_off_kinds_are_ignored() =>
        Assert.Equal("a@b.com [PHONE]", Clean("a@b.com 9876543210", new Detector(disabled: [SecretKind.Email])));

    [Fact]
    public void Large_text_is_checked_quickly()
    {
        var text = string.Concat(Enumerable.Repeat("The quick brown fox, item-42 = value_7; a.b.c.d@ x:y 1234-5678 \n", 16000)) + Fakes.GitHub;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        Assert.Single(new Detector().Find(text));
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), $"took {watch.Elapsed}");
    }
}
