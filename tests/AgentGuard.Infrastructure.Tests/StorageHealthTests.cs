using AgentGuard.Infrastructure.Storage;
using Xunit;

namespace AgentGuard.Infrastructure.Tests;

public sealed class StorageHealthTests
{
    private sealed class Restricted(bool fallback) : IStorageQuery
    {
        public IReadOnlyList<Dictionary<string, string?>> Read(string scope, string table, string fields)
        {
            if (fallback && table == "Win32_DiskDrive")
            {
                return [new() { ["Model"] = "Example", ["Status"] = "OK", ["Size"] = "400" }];
            }
            throw new UnauthorizedAccessException();
        }
    }

    [Fact]
    public void RestrictedStorageUsesBasicInventoryWithoutInventingWear()
    {
        var result = new SsdHealthMonitor(new Restricted(true)).Read();
        var disk = Assert.Single(result.Drives);
        Assert.Equal("Win32_DiskDrive", disk.Source);
        Assert.Null(disk.Wear);
        Assert.Null(disk.Temperature);
    }

    [Fact]
    public void MissingProvidersReturnNotice()
    {
        var result = new SsdHealthMonitor(new Restricted(false)).Read();
        Assert.Empty(result.Drives);
        Assert.NotNull(result.Notice);
    }
}
