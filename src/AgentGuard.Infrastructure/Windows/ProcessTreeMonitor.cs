using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using AgentGuard.Core.Monitoring;
using Microsoft.Win32.SafeHandles;

namespace AgentGuard.Infrastructure.Windows;

public sealed class ProcessTreeMonitor(int session)
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Entry
    {
        public uint Size, Usage;
        public int Id;
        public UIntPtr Heap;
        public uint Module, Threads;
        public int Parent, Priority;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string File;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Memory
    {
        public uint Size, Faults;
        public nuint Peak, Working, A, B, C, D, E, F;
    }

    [DllImport("kernel32.dll")]
    private static extern bool K32GetProcessMemoryInfo(SafeProcessHandle process, ref Memory memory, uint size);

    [StructLayout(LayoutKind.Sequential)]
    private struct Counters
    {
        public ulong ReadOps, WriteOps, OtherOps, Reads, Writes, Other;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern SafeFileHandle CreateToolhelp32Snapshot(uint flags, uint id);
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool Process32First(SafeFileHandle snapshot, ref Entry entry);
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool Process32Next(SafeFileHandle snapshot, ref Entry entry);
    [DllImport("kernel32.dll")]
    private static extern bool ProcessIdToSessionId(int id, out int sessionId);
    [DllImport("kernel32.dll")]
    private static extern SafeProcessHandle OpenProcess(int access, bool inherit, int id);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern bool QueryFullProcessImageName(SafeProcessHandle process, uint flags, StringBuilder path, ref int length);
    [DllImport("kernel32.dll")]
    private static extern bool GetProcessTimes(SafeProcessHandle process, out long start, out long exit,
        out long kernel, out long user);
    [DllImport("kernel32.dll")]
    private static extern bool GetProcessIoCounters(SafeProcessHandle process, out Counters counters);

    public (List<ProcessSample> Samples, int Unavailable) Capture(Func<string, bool> candidate, Func<string, string?> identify)
    {
        using var snapshot = CreateToolhelp32Snapshot(2, 0); // TH32CS_SNAPPROCESS
        var entry = new Entry { Size = (uint)Marshal.SizeOf<Entry>() };
        if (snapshot.IsInvalid || !Process32First(snapshot, ref entry))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error());
        }

        var samples = new List<ProcessSample>();
        var unavailable = 0;
        do
        {
            var name = Path.GetFileNameWithoutExtension(entry.File);
            if (!candidate(name) || !ProcessIdToSessionId(entry.Id, out var current) || current != session)
            {
                continue;
            }
            // Read identity and counters through the same limited-query handle to survive PID reuse.
            using var handle = OpenProcess(0x1000, false, entry.Id);
            var path = new StringBuilder(2048);
            var length = path.Capacity;
            if (handle.IsInvalid || !QueryFullProcessImageName(handle, 0, path, ref length) ||
                !GetProcessTimes(handle, out var start, out _, out var kernel, out var user) ||
                !GetProcessIoCounters(handle, out var counters))
            {
                unavailable++;
                continue;
            }

            var image = path.ToString();
            if (string.Equals(entry.File, Path.GetFileName(image), StringComparison.OrdinalIgnoreCase) &&
                identify(image) is { } agent)
            {
                var memory = new Memory { Size = (uint)Marshal.SizeOf<Memory>() };
                long? working = K32GetProcessMemoryInfo(handle, ref memory, memory.Size) ? (long)memory.Working : null;
                samples.Add(new(new(entry.Id, start), entry.Parent, agent, name, image, counters.Reads, counters.Writes, kernel+user, working));
            }
        } while (Process32Next(snapshot, ref entry));

        var error = Marshal.GetLastWin32Error();
        if (error != 18) // ERROR_NO_MORE_FILES
        {
            throw new Win32Exception(error);
        }
        return (samples, unavailable);
    }
}
