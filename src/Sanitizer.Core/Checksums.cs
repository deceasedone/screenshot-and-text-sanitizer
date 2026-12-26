namespace Sanitizer.Core;

/// <summary>Check digits, used to tell real card and Aadhaar numbers from other long numbers.</summary>
internal static class Checksums
{
    private static readonly int[,] Multiply =
    {
        { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9 }, { 1, 2, 3, 4, 0, 6, 7, 8, 9, 5 }, { 2, 3, 4, 0, 1, 7, 8, 9, 5, 6 },
        { 3, 4, 0, 1, 2, 8, 9, 5, 6, 7 }, { 4, 0, 1, 2, 3, 9, 5, 6, 7, 8 }, { 5, 9, 8, 7, 6, 0, 4, 3, 2, 1 },
        { 6, 5, 9, 8, 7, 1, 0, 4, 3, 2 }, { 7, 6, 5, 9, 8, 2, 1, 0, 4, 3 }, { 8, 7, 6, 5, 9, 3, 2, 1, 0, 4 },
        { 9, 8, 7, 6, 5, 4, 3, 2, 1, 0 },
    };

    private static readonly int[,] Permute =
    {
        { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9 }, { 1, 5, 7, 6, 2, 8, 3, 0, 9, 4 }, { 5, 8, 0, 3, 7, 9, 6, 1, 4, 2 },
        { 8, 9, 1, 6, 0, 4, 3, 5, 2, 7 }, { 9, 4, 5, 3, 1, 2, 6, 8, 7, 0 }, { 4, 2, 8, 6, 5, 7, 3, 9, 0, 1 },
        { 2, 7, 9, 3, 8, 0, 6, 4, 1, 5 }, { 7, 0, 4, 6, 9, 1, 3, 2, 5, 8 },
    };

    public static bool Luhn(string value)
    {
        var sum = 0;
        var second = false;
        foreach (var c in value.Reverse().Where(char.IsAsciiDigit))
        {
            var digit = c - '0';
            if (second && (digit *= 2) > 9) digit -= 9;
            sum += digit;
            second = !second;
        }
        return sum % 10 == 0;
    }

    public static bool Verhoeff(string value)
    {
        var check = 0;
        var position = 0;
        foreach (var c in value.Reverse().Where(char.IsAsciiDigit))
            check = Multiply[check, Permute[position++ % 8, c - '0']];
        return check == 0;
    }
}
