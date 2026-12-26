namespace Sanitizer.Tests;

/// <summary>Made-up values in the right shape. None of them is a real secret.</summary>
internal static class Fakes
{
    public const string Mixed = "aB3dE6gH9jK2mN5pQ8sT1vW4yZ7bC0dF3gJ6";      // 36 characters
    public static readonly string Anthropic = "sk-" + "ant-api03-" + Mixed;
    public static readonly string OpenAi = "sk-" + "proj-" + Mixed;
    public static readonly string GitHub = "ghp" + "_" + Mixed;
    public static readonly string Aws = "AKIA" + "Q3EGR7TZ5WXN2LPB";
    public static readonly string Google = "AIza" + "SyA1b2C3d4E5f6G7h8I9j0K1l2M3n4O5p6Q";
    public static readonly string Slack = "xoxb" + "-123456789012-" + "AbCdEfGhIjKlMnOp";
    public static readonly string Stripe = "sk" + "_live_" + "4eC39HqLyjWDarjtT1zdp7dc";
    public static readonly string Razorpay = "rzp" + "_live_" + "a1B2c3D4e5F6g7";
    public static readonly string Jwt = "eyJ" + "hbGciOiJIUzI1NiJ9." + "eyJzdWIiOiIxMjM0NTY3ODkwIn0." + "dozjgNryP4J3jVmNHl0w5N_XgL0n3I9P";
    public const string Card = "4111 1111 1111 1111";
    public const string Aadhaar = "2341 2341 2346";
    public const string Pan = "ABCPE1234F";
}
