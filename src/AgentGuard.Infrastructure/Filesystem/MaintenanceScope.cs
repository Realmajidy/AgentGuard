using System.Security.Cryptography;
using System.Text.Json;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using System.ComponentModel;
using AgentGuard.Core.Models;

namespace AgentGuard.Infrastructure.Filesystem;

public sealed class MaintenanceScope(string storage, Func<bool> agentsActive)
{
    public string Storage { get; } = CheckPath(storage);

    public static string CheckPath(string path)
    {
        if (!LocalPathPolicy.IsValid(path))
        {
            throw new InvalidDataException("Use an absolute, canonical local drive path below the volume root.");
        }

        var full = Path.GetFullPath(path);
        if (!full.Equals(path, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("Ambiguous path.");
        }
        for (string? item = full; item != null; item = Path.GetDirectoryName(item))
        {
            try
            {
                if (File.GetAttributes(item).HasFlag(FileAttributes.ReparsePoint))
                {
                    throw new InvalidDataException($"Reparse point blocked: {item}");
                }
            }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
            {
                // A new destination may have missing components. Still validate all ancestors.
            }
        }
        return full;
    }

    public void RequireIdle()
    {
        if (agentsActive())
        {
            throw new InvalidOperationException("Agent activity or an uncertain process state blocks maintenance.");
        }
    }

    public string Begin(string operation, string source)
    {
        RequireIdle();
        CheckPath(source);
        CheckPath(Storage);
        var folder = Path.Combine(Storage, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        Record(folder, "pending", new { operation, source, utc = DateTimeOffset.UtcNow });
        return folder;
    }

    public static void Record(string folder, string stage, object details)
    {
        var path = CheckPath(Path.Combine(folder, stage + ".json"));
        var temp = path + "." + Guid.NewGuid().ToString("N");
        using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            JsonSerializer.Serialize(file, details);
            file.Flush(true);
        }
        File.Move(temp, path);
    }

    public string Receipt(string id, string operation, string source)
    {
        var folder = CheckPath(Path.Combine(Storage, Guid.ParseExact(id, "N").ToString("N")));
        using var doc = JsonDocument.Parse(File.ReadAllBytes(CheckPath(Path.Combine(folder, "pending.json"))));
        if (doc.RootElement.GetProperty("operation").GetString() != operation ||
            !string.Equals(doc.RootElement.GetProperty("source").GetString(), source, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("Operation receipt does not match the selected source.");
        }
        return folder;
    }

    public static string Hash(string path)
    {
        using var input = File.OpenRead(CheckPath(path));
        return Convert.ToHexString(SHA256.HashData(input));
    }

    public static void RequireSpace(string path, long bytes)
    {
        var root = Path.GetPathRoot(Path.GetFullPath(path));
        if (root is not { Length: > 0 } || new DriveInfo(root).AvailableFreeSpace < checked(bytes + 16 * 1024 * 1024))
        {
            throw new IOException("Insufficient free space.");
        }
    }

    public void RequireSpace(long bytes) => RequireSpace(Storage, bytes);

    public static void CheckExclusive(string path)
    {
        using var stream = File.Open(CheckPath(path), FileMode.Open, FileAccess.Read, FileShare.None);
        if (!GetFileInformationByHandle(stream.SafeFileHandle, out var info))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error());
        }
        if (info.Links != 1)
        {
            throw new InvalidDataException("Hard-linked file blocked.");
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct FileIdentity
    {
        public uint Attributes, CreatedLow, CreatedHigh, AccessLow, AccessHigh, WriteLow, WriteHigh;
        public uint Volume, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern bool GetFileInformationByHandle(SafeFileHandle file, out FileIdentity info);
}
