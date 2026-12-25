using AgentGuard.Contracts.Protocol;
using Microsoft.Win32.SafeHandles;
using System.Runtime.InteropServices;

namespace AgentGuard.Infrastructure.Storage;

public static class AtaSmart
{
    [DllImport("kernel32.dll", EntryPoint="CreateFileW", CharSet=CharSet.Unicode, ExactSpelling=true)]
    private static extern SafeFileHandle CreateFile(string path, uint access, uint share, nint security, uint mode, uint flags, nint template);
    [DllImport("kernel32.dll")]
    private static extern bool DeviceIoControl(SafeFileHandle h, uint code, nint input, int length,
        [Out] byte[] output, int size, out int returned, nint overlapped);

    public static AtaAttributes? Read(uint index, string model)
    {
        using var disk = CreateFile($@"\\.\PhysicalDrive{index}", 0, 3, 0, 3, 0, 0);
        var data = new byte[516];
        return !disk.IsInvalid && DeviceIoControl(disk, 0x2d1100, 0, 0, data, data.Length, out int size, 0)
            && size == data.Length ? Parse(data, model) : null;
    }

    public static AtaAttributes? Parse(ReadOnlySpan<byte> data, string model)
    {
        if (data.Length != 516 || BitConverter.ToUInt16(data[4..]) is 0 or 65535) return null;
        int sum = 0;
        foreach (byte value in data[4..]) sum += value;
        if ((sum & 255) != 0) return null;
        var raw = new Dictionary<byte,long>();
        for (int i = 6; i < 366; i += 12)
        {
            if (data[i] == 0) continue;
            long value = 0;
            for (int b = 5; b >= 0; b--) value = (value << 8) | data[i+5+b];
            if (!raw.TryAdd(data[i], value)) return null;
        }
        if (raw.Count == 0) return null;
        bool predicted = BitConverter.ToUInt32(data) != 0;
        // Only decode vendor-specific raw fields for the verified WD family.
        if (!model.StartsWith("WDC WD", StringComparison.OrdinalIgnoreCase))
            return new(predicted, null, null, null, null, null, null);
        long? Get(byte id) => raw.TryGetValue(id, out long n) && n != 0xFFFFFFFFFFFF ? n : null;
        int? temp = (int?)(Get(194) & 255);
        return new(predicted, temp is > 0 and < 120 ? temp : null, Get(9), Get(5), Get(197), Get(198), Get(199));
    }
}
