using System.Text;
using AgentGuard.Core.Tokens;
using Xunit;

namespace AgentGuard.Core.Tests;

public sealed class TokenTests
{
    private static async Task<(string Text, Reduction Stats)> Clean(string text, FilterOptions options)
    {
        using var input = new MemoryStream(Encoding.UTF8.GetBytes(text));
        using var output = new MemoryStream();
        var stats = await OutputSanitizer.FilterAsync(input, output, options);
        return (Encoding.UTF8.GetString(output.ToArray()), stats);
    }

    [Fact]
    public async Task RemovesProgressAndNoiseButKeepsDiagnosticsAndTail()
    {
        var input = "\u001b[31mPASS a\u001b[0m\nPASS b\nPASS c\n10%\r50%\r100%\n" +
            "error broken\rwarning slow\n   at Main()\nINFO line\nINFO line\nINFO another\n" +
            "Passed! Total 3\nlast\n";
        var (text, stats) = await Clean(input, new(5, 2));
        Assert.DoesNotContain('\u001b', text);
        Assert.DoesNotContain("50%", text);
        Assert.Contains("100%", text);
        Assert.Contains("error broken\nwarning slow\n   at Main()", text);
        Assert.EndsWith("Passed! Total 3\nlast\n", text);
        Assert.Equal(3, stats.Repeated);
        Assert.Equal(1, stats.Omitted);
        Assert.Equal(Encoding.UTF8.GetByteCount(text), stats.OutputBytes);
        Assert.Equal((stats.InputBytes - stats.OutputBytes) / 4, stats.EstimatedTokens);
    }

    [Theory]
    [InlineData("{\n  \"status\": \"PASS\",\n  \"warning\": false\n}\n")]
    [InlineData("[\"PASS\", \"PASS\"]")]
    [InlineData("def run():\n    print('PASS')\n    print('PASS')\n")]
    [InlineData("using System;\r\nclass Demo {}\r\n")]
    [InlineData("PASS a\nPASS b\n\0abc\n")]
    public async Task PreservesStructuredAndBinaryInput(string input)
    {
        var (output, _) = await Clean(input, new(1, 0, true));
        Assert.Equal(input, output);
    }

    [Fact]
    public async Task RawAndPersianDiagnosticsRemainReadable()
    {
        const string input = "INFO شروع\nINFO شروع\nwarning هشدار\nخطای آزمایشی\n";
        var (raw, _) = await Clean(input, new(1, 0, Raw: true));
        Assert.Equal(input, raw);
        var (filtered, _) = await Clean(input, new(1, 0));
        Assert.Equal("INFO شروع\nwarning هشدار\nخطای آزمایشی\n", filtered);
    }

    [Fact]
    public async Task InvalidUtf8PassesThroughExactly()
    {
        using var input = new MemoryStream([0x50, 0x41, 0x53, 0x53, 10, 0xff]);
        using var output = new MemoryStream();
        await OutputSanitizer.FilterAsync(input, output, new(1, 0));
        Assert.Equal(input.ToArray(), output.ToArray());
    }

    [Fact]
    public async Task LargeLogKeepsSummaryAndReportsRepetition()
    {
        var input = string.Concat(Enumerable.Repeat("PASS build\n", 100000)) + "Total 100000\n";
        var (output, stats) = await Clean(input, new(10, 1));
        Assert.Equal("PASS build\nTotal 100000\n", output);
        Assert.Equal(99999, stats.Repeated);
    }

    [Fact]
    public async Task OversizeStreamBypassesWithoutLosingPrefix()
    {
        var text = new string('x', OutputSanitizer.Limit + 5);
        var (output, stats) = await Clean(text, new(1, 0, true));
        Assert.Equal(text, output);
        Assert.Equal(1, stats.Bypassed);
    }

    [Fact]
    public void HandoffIsBoundedAndMarksMissingFacts()
    {
        var handoff = new Handoff("Rebuild", null, null, null, null, "Run tests");
        var text = handoff.Format();
        Assert.Contains("Unverified", text);
        Assert.Equal(6, text.Split(Environment.NewLine).Length);
        Assert.True(text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length <= 200);
        Assert.Throws<InvalidDataException>(() =>
            (handoff with { Goal = string.Concat(Enumerable.Repeat("word ", 201)) }).Format());
    }

    [Fact]
    public void ProjectOverridesAreExact()
    {
        var policy = new ProjectPolicy { Include = ["build/main.cs"] };
        Assert.StartsWith("Include", policy.Recommend(@"build\main.cs", 1000));
        Assert.StartsWith("Skip", policy.Recommend("build/main.cs.bak", 1000));
        Assert.StartsWith("Skip", policy.Recommend("static/app.min.js", 123));
        Assert.StartsWith("Skip", policy.Recommend("yarn.lock", 70000));
        Assert.StartsWith("Review", policy.Recommend("yarn.lock", 700));
        Assert.Throws<InvalidDataException>(() => policy.Recommend("../root", null));
    }
}
