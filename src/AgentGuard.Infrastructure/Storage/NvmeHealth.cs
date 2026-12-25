using System.Buffers.Binary;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace AgentGuard.Infrastructure.Storage;

public sealed record NvmeHealth(int? Celsius, int Used, long? Hours, long? WrittenBytes, long? MediaErrors, int Warning)
{
    [DllImport("kernel32.dll", EntryPoint = "CreateFileW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern SafeFileHandle CreateFile(string path, uint access, uint share, nint security,
        uint disposition, uint flags, nint template);

    [DllImport("kernel32.dll")]
    private static extern bool DeviceIoControl(SafeFileHandle device, uint code, byte[] input, int inputSize,
        [Out] byte[] output, int outputSize, out int returned, nint overlapped);

    public static NvmeHealth? Read(uint index)
    {
        using var disk = CreateFile($@"\\.\PhysicalDrive{index}", 0, 3, 0, 3, 0, 0);
        if (disk.IsInvalid) return null;
        // StorageDeviceProtocolSpecificProperty, NVMe, log page 02h. Offset relative to protocol data.
        var request = new byte[560];
        Buffer.BlockCopy(new int[] { 50, 0, 3, 2, 2, 0, 40, 512 }, 0, request, 0, 32);
        var output = new byte[request.Length];
        return DeviceIoControl(disk, 0x2d1400, request, request.Length, output, output.Length, out var count, 0)
            && count == output.Length ? Parse(output) : null;
    }

    private static long? Count(ReadOnlySpan<byte> bytes, uint multiplier = 1)
    {
        var value = BinaryPrimitives.ReadUInt128LittleEndian(bytes);
        return value <= (UInt128)long.MaxValue / multiplier ? (long)value * multiplier : null;
    }

    public static NvmeHealth? Parse(ReadOnlySpan<byte> response)
    {
        if (response.Length < 560 || BitConverter.ToInt32(response) != 48 ||
            BitConverter.ToInt32(response[4..]) != 48 || BitConverter.ToInt32(response[8..]) != 3 ||
            BitConverter.ToInt32(response[12..]) != 2 || BitConverter.ToInt32(response[16..]) != 2 ||
            BitConverter.ToInt32(response[24..]) != 40 || BitConverter.ToInt32(response[28..]) != 512) return null;
        var log = response.Slice(48, 512);
        if (!log.ContainsAnyExcept((byte)0) || !log.ContainsAnyExcept(byte.MaxValue)) return null;
        int temperature = BinaryPrimitives.ReadUInt16LittleEndian(log[1..]) - 273;
        return new(temperature is >= -50 and <= 200 ? temperature : null, log[5], Count(log[128..]),
            Count(log[48..], 512000), Count(log[160..]), log[0]);
    }
}
