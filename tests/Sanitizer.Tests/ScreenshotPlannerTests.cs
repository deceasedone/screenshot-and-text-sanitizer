using System.Drawing;
using Sanitizer.Core;

namespace Sanitizer.Tests;

public class ScreenshotPlannerTests
{
    // Every character is 10 wide and every line 20 tall, so boxes are easy to reason about.
    private static IReadOnlyList<TextLine> Read(params string[] lines) =>
        [.. lines.Select((line, row) =>
        {
            var x = 0;
            var words = new List<WordBox>();
            foreach (var word in line.Split(' '))
            {
                words.Add(new WordBox(word, new RectangleF(x, row * 30, word.Length * 10, 20)));
                x += (word.Length + 1) * 10;
            }
            return new TextLine(words);
        })];

    private static RedactionPlan Plan(params string[] lines) => ScreenshotPlanner.Plan([Read(lines)], new Detector());

    private static bool Covers(RedactionPlan plan, float x, float y) => plan.Boxes.Any(b => b.Contains(x, y));

    [Fact]
    public void Covers_the_secret_and_not_its_neighbours()
    {
        var plan = Plan($"key {Fakes.GitHub} now");
        Assert.Equal(1, plan.Count);
        Assert.False(Covers(plan, 15, 10));
        Assert.True(Covers(plan, 45, 10));
        Assert.True(Covers(plan, 40 + Fakes.GitHub.Length * 10 - 5, 10));
        Assert.False(Covers(plan, 40 + (Fakes.GitHub.Length + 1) * 10 + 15, 10));
    }

    [Theory]
    [InlineData("AizaSyA1 b2C3d4E5f6G7h819jOK112M3n405p6Q")]
    [InlineData("eyJ iOiJIUz11NiJ9. 3jvmNH1ew5N_XgLen319P")]
    [InlineData("sk-ant-api03-aB3dE6gH9jK2mN5pQ8sT1 vW4yZ7bCOdF3gJ6")]
    [InlineData("eyJhbGciOiJlUz11NiJ9.eyJzdWliOilx dozj gNryP4J3jVmNHlOw5N_XgLOn39P")]
    [InlineData("ABCPEI 234F")]
    [InlineData("HDFCOOOI 234")]
    [InlineData("asha.rao @example.com")]
    public void Covers_every_piece_of_a_value_read_as_separate_words(string line)
    {
        var plan = Plan(line);
        Assert.Equal(1, plan.Count);
        Assert.True(Covers(plan, 5, 10));
        Assert.True(Covers(plan, line.Length * 10 - 5, 10));
    }

    [Theory]
    [InlineData("keysk-ant-api03-aB3dE6gH9jK2mN5pQ8sT1vW4yZ7bCOdFW6")]
    [InlineData("awsAKlAQ3EGR7TZ5WXN2LPB")]
    [InlineData("sk_1ive_4eC39HqLyjWDarjtT1zdp7dc")]
    [InlineData("card 4539 1488 e343 6467")]
    [InlineData("card SSSS 5555 SSSS 4444")]
    [InlineData("IFSCHDFC0001234")]
    [InlineData("HDFCØØØ1234")]
    public void Covers_misread_values(string line) => Assert.Equal(1, Plan(line).Count);

    [Fact]
    public void Covers_a_key_that_wraps_onto_the_next_line()
    {
        var plan = Plan("key " + Fakes.Anthropic, "zQ4rT8uW2x is yours");
        Assert.Equal(1, plan.Count);
        Assert.True(Covers(plan, 5 + 40, 10));
        Assert.True(Covers(plan, 50, 40));
        Assert.False(Covers(plan, 125, 40));
    }

    [Fact]
    public void Covers_a_private_key_block_and_not_what_follows()
    {
        var plan = Plan("before", "-----BEGIN PRIVATE " + "KEY-----", "MIIEow", "-----END PRIVATE KEY-----", "after");
        Assert.Equal(1, plan.Count);
        Assert.False(Covers(plan, 5, 10));
        Assert.True(Covers(plan, 5, 70));
        Assert.False(Covers(plan, 5, 130));
    }

    [Fact]
    public void Combines_readings_without_counting_the_same_secret_twice()
    {
        var plan = ScreenshotPlanner.Plan([Read(Fakes.GitHub, "nothing"), Read(Fakes.GitHub, "a@b.com")], new Detector());
        Assert.Equal(2, plan.Count);
        Assert.True(Covers(plan, 5, 10));
        Assert.True(Covers(plan, 5, 40));
    }

    [Fact]
    public void Covers_characters_left_between_two_readings_of_a_key()
    {
        TextLine Part(string text, int x) => new([new WordBox(text, new RectangleF(x, 0, text.Length * 10, 20))]);
        var plan = ScreenshotPlanner.Plan([[Part("eyJhbGciOiJlUz11NiJ9", 0)], [Part("gNryP4J3jVmNHlOw5N_XgLOn39P", 240)]], new Detector());
        Assert.Equal(1, plan.Count);
        Assert.True(Covers(plan, 220, 10));
    }

    [Theory]
    [InlineData("Quarterly risk-assessment-2024-report for the team")]
    [InlineData("docs.google.com/document/d/1aB3dE6gH9jK2mN5pQ8sT1vW4yZ7bC0dF3gJ6mN/edit")]
    [InlineData("commit 3f786850e387550fdab836ed7e6dc881de23001b")]
    [InlineData("Screenshot 2025-12-23 103000.png 412 KB")]
    [InlineData("INFORMATION TECHNOLOGY DEPARTMENT")]
    [InlineData("Row 7 123456789 552 1024")]
    [InlineData("Less loss Bill sees 2024 2025")]
    public void Leaves_ordinary_screens_alone(string line) => Assert.Equal(0, Plan(line).Count);

    [Fact]
    public void An_empty_screen_needs_nothing() => Assert.Equal(0, ScreenshotPlanner.Plan([[]], new Detector()).Count);
}
