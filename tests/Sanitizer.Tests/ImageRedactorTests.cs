using System.Drawing;
using Sanitizer.App;
using Sanitizer.Core;

namespace Sanitizer.Tests;

/// <summary>End to end with the real Windows text recognition.</summary>
public class ImageRedactorTests(Xunit.Abstractions.ITestOutputHelper output)
{
    private static readonly string[] Lines =
    [
        "Your account settings are listed below",
        "key {" + Fakes.Anthropic + "}",
        "OPENAI_API_KEY={" + Fakes.OpenAi + "}",
        "{" + Fakes.GitHub + "}",
        "aws {" + Fakes.Aws + "}",
        "{" + Fakes.Google + "}",
        "{" + Fakes.Slack + "}",
        "{" + Fakes.Stripe + "}",
        "{" + Fakes.Jwt + "}",
        "Card {4539 1488 0343 6467}",
        "Aadhaar: {" + Fakes.Aadhaar + "}",
        "PAN {" + Fakes.Pan + "}",
        "{asha.rao@okhdfcbank}",
        "mail {asha.rao@example.com} now",
        "call {+91 98765 43210}",
        "password: {hunter2!}",
        "Everything else should stay readable",
    ];

    [Theory]
    [InlineData("Segoe UI", 12, false)]
    [InlineData("Segoe UI", 16, false)]
    [InlineData("Segoe UI", 16, true)]
    [InlineData("Consolas", 14, true)]
    [InlineData("Consolas", 14, false)]
    [InlineData("Arial", 13, false)]
    [InlineData("Cascadia Mono", 15, true)]
    public async Task Blacks_out_every_secret_and_keeps_the_rest(string font, float pixels, bool dark)
    {
        var (image, boxes) = Screens.Draw(Lines, font, pixels, dark);
        var result = await ImageRedactor.CleanAsync(image, new Detector());

        Assert.NotNull(result.Clean);
        if (Environment.GetEnvironmentVariable("SANITIZER_SHOTS") is { } folder) result.Clean.Save(Path.Combine(folder, $"{font}-{pixels}-{dark}.png"));
        var exposed = Enumerable.Range(1, Lines.Length - 2).Select(i => (Line: Lines[i], Share: BlackShare(result.Clean, boxes[i]))).Where(l => l.Share < 0.95).ToArray();
        Assert.True(exposed.Length == 0, "Still visible: " + string.Join(" / ", exposed));
        Assert.True(BlackShare(result.Clean, boxes[0]) < 0.2);
        Assert.True(BlackShare(result.Clean, boxes[^1]) < 0.2);
        Assert.Equal(0, (await ImageRedactor.CleanAsync(result.Clean, new Detector())).Count);
    }

    [Theory]
    [InlineData("Segoe UI", 16)]
    [InlineData("Consolas", 14)]
    public async Task Says_so_when_a_line_cannot_be_read(string font, float pixels)
    {
        // Windows' recognition never returns long runs of the digit 1.
        var (image, _) = Screens.Draw(["Your card is shown below", "1111 1111 1111 1111 1111", "Thank you"], font, pixels);
        var result = await ImageRedactor.CleanAsync(image, new Detector());
        Assert.True(result.Count > 0 || result.Unread == 1, $"{result}");
    }

    [Fact]
    public async Task A_long_private_key_is_one_secret_and_fully_covered()
    {
        string[] lines = ["Server notes", "-----BEGIN PRIVATE " + "KEY-----", .. Enumerable.Range(0, 24).Select(i => "MIIEowIBAAKCAQEAvb" + Fakes.Mixed[i..] + Fakes.Mixed[..i]), "-----END PRIVATE KEY-----", "End of notes"];
        var (image, boxes) = Screens.Draw(lines, "Consolas", 15);
        var result = await ImageRedactor.CleanAsync(image, new Detector());
        Assert.Equal(1, result.Count);
        Assert.All(boxes[2..^2], box => Assert.True(BlackShare(result.Clean!, box) > 0.95));
        Assert.True(BlackShare(result.Clean!, boxes[^1]) < 0.2);
        Assert.True(BlackShare(result.Clean!, boxes[0]) < 0.2);
    }

    [Fact]
    public async Task Two_pictures_can_be_checked_at_once()
    {
        var results = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => Task.Run(() =>
            ImageRedactor.CleanAsync(Screens.Draw(["mail asha.rao@example.com"]).Image, new Detector()))));
        Assert.All(results, r => Assert.Equal(1, r.Count));
    }

    [Fact]
    public async Task A_harmless_screenshot_is_not_touched()
    {
        var (image, _) = Screens.Draw(["Meeting notes", "Budget review on Tuesday at 10:30", "Room 4512, bring the printed report"]);
        Assert.Equal(new CleanedImage(null, 0, 0), await ImageRedactor.CleanAsync(image, new Detector()));
    }

    [Fact]
    public async Task A_full_hd_screenshot_is_checked_in_reasonable_time()
    {
        using var image = new Bitmap(1920, 1080);
        using (var g = Graphics.FromImage(image))
        {
            g.Clear(Color.White);
            using var font = new Font("Segoe UI", 14, GraphicsUnit.Pixel);
            for (var y = 10; y < 1040; y += 24)
                g.DrawString(string.Concat(Enumerable.Repeat("The report covers the budget and the plan for next year. ", 4)), font, Brushes.Black, 10, y);
            g.DrawString("mail asha.rao@example.com", font, Brushes.Black, 10, 1050);
        }
        await ImageRedactor.CleanAsync(image, new Detector()); // First use loads the recogniser.
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var result = await ImageRedactor.CleanAsync(image, new Detector());
        output.WriteLine($"full HD took {watch.ElapsedMilliseconds} ms");
        Assert.Equal((1, 0), (result.Count, result.Unread));
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(4), $"took {watch.Elapsed}");
    }

    /// <summary>Share of the middle row of a line that is pure black. The dark theme's background is not pure black.</summary>
    private static double BlackShare(Bitmap image, RectangleF line)
    {
        var y = (int)(line.Y + line.Height / 2);
        var xs = Enumerable.Range((int)line.X, (int)line.Width).ToArray();
        return xs.Count(x => image.GetPixel(x, y).ToArgb() == Color.Black.ToArgb()) / (double)xs.Length;
    }
}
