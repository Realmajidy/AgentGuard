using AgentGuard.Infrastructure.Storage;
using AgentGuard.Infrastructure.Logging;
using AgentGuard.Core.Models;
using Xunit;

namespace AgentGuard.Safety.Tests;

public sealed class ReleaseTests
{
    private static byte[] Packet()
    {
        byte[] response = new byte[516];
        response[4] = 16;
        response[6] = 9;
        response[11] = 0x48;
        response[12] = 0x21;
        response[18] = 194;
        response[23] = 20;
        response[30] = 197;
        response[42] = 199;
        response[47] = 60;
        response[^1] = unchecked((byte)-response.Sum(i => i));
        return response;
    }

    [Fact]
    public void ReadsAtaWithoutInventingMissingCounters()
    {
        var bytes = Packet();
        var result = AtaSmart.Parse(bytes, "WDC WD10SPZX-22Z10T1")!;
        Assert.Equal(20, result.Celsius);
        Assert.Equal(8520, result.Hours);
        Assert.Equal(60, result.CrcErrors);
        Assert.Equal(0, result.Pending);
        Assert.Null(result.Uncorrectable);
        Assert.Null(AtaSmart.Parse(bytes, "Unknown")!.Hours);
        bytes[0] = 1;
        Assert.True(AtaSmart.Parse(bytes, "WDC WD")!.PredictedFailure);
    }

    [Fact]
    public void RejectsCorruptOrShortSmartData()
    {
        var bytes = Packet();
        Assert.Null(AtaSmart.Parse(bytes.AsSpan(0,515), "WDC WD"));
        bytes[11]++;
        Assert.Null(AtaSmart.Parse(bytes, "WDC WD"));
        Assert.Null(AtaSmart.Parse(new byte[516], "WDC WD"));
    }

    [Fact]
    public void TimelineSurvivesRestartAndCanBeCleared()
    {
        var root = Path.Combine(AppContext.BaseDirectory, "fixtures", Guid.NewGuid().ToString("N"));
        try
        {
            var log = new ActivityLog(root);
            log.Write("Process", "شروع\nثبت");
            log.Write("Storage","warning","Error");
            var items = new ActivityLog(root).Read();
            Assert.Equal(2,items.Length);
            Assert.Equal("Error",items[0].Severity);
            Assert.Equal("شروع\nثبت",items[1].Detail);
            log.Clear();
            Assert.Empty(log.Read());
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root,true); }
    }

    [Theory]
    [InlineData("Other",7,25)]
    [InlineData("Dark",0,25)]
    [InlineData("Light",365,0)]
    public void RejectsInvalidPreferences(string theme,int days,int mb) =>
        Assert.False(new GuardianSettings(1,Theme:theme,LogDays:days,MaxLogMb:mb).IsValid);
}
