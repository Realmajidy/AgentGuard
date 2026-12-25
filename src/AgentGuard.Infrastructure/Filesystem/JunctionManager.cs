using System.Buffers.Binary;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Microsoft.Win32.SafeHandles;
using AgentGuard.Infrastructure.Sqlite;

namespace AgentGuard.Infrastructure.Filesystem;

public sealed class JunctionManager(MaintenanceScope scope)
{
    private sealed record Plan(string Destination, string Manifest);
    private sealed record Entry(string Relative, long Bytes, string? Hash);

    public string Migrate(string source, string destination, CancellationToken token)
    {
        SqliteOptimizer.Conversations(source);
        MaintenanceScope.CheckPath(destination);
        scope.RequireIdle();
        if (new DriveInfo(Path.GetPathRoot(destination)!).DriveFormat != "NTFS" || Path.Exists(destination) ||
            !Directory.Exists(Path.GetDirectoryName(destination)) ||
            IsWithin(destination, source) || IsWithin(scope.Storage, source) ||
            IsWithin(source, scope.Storage) || IsWithin(destination, scope.Storage))
        {
            throw new InvalidDataException("Choose a fresh independent NTFS destination under an existing parent.");
        }

        var entries = Inventory(source, token);
        MaintenanceScope.RequireSpace(destination, entries.Sum(e => e.Bytes));
        var folder = scope.Begin("junction", source);
        var id = Path.GetFileName(folder);
        var backup = source + ".agentguard-" + id;
        var stage = Path.Combine(folder, "link");
        var plan = new Plan(destination, Digest(entries));
        MaintenanceScope.Record(folder, "plan", plan);
        CreateFresh(destination);
        foreach (var item in entries)
        {
            token.ThrowIfCancellationRequested();
            var target = MaintenanceScope.CheckPath(Path.Combine(destination, item.Relative));
            if (item.Hash == null)
            {
                CreateFresh(target);
            }
            else
            {
                var origin = MaintenanceScope.CheckPath(Path.Combine(source, item.Relative));
                File.Copy(origin, target, overwrite: false);
            }
        }
        Verify(destination, plan, token);
        Verify(source, plan, token);
        CreateFresh(stage);
        var identity = CreateLink(stage, destination);
        try
        {
            MaintenanceScope.Record(folder, "link", identity);
            token.ThrowIfCancellationRequested();
            scope.RequireIdle();
            Directory.Move(source, backup);
            scope.RequireIdle();
            Verify(backup, plan, token);
            scope.RequireIdle();
            Directory.Move(stage, source);
            VerifyLink(source, destination, identity);
            MaintenanceScope.Record(folder, "completed", new { utc = DateTimeOffset.UtcNow });
        }
        catch
        {
            if (!Path.Exists(source) && Directory.Exists(backup))
            {
                Directory.Move(backup, source);
            }
            if (Directory.Exists(stage))
            {
                VerifyLink(stage, destination, identity);
                Directory.Delete(stage, recursive: false);
            }
            throw;
        }
        return id;
    }

    public void Rollback(string source, string id, CancellationToken token)
    {
        scope.RequireIdle();
        MaintenanceScope.CheckPath(Path.GetDirectoryName(source)!);
        var folder = scope.Receipt(id, "junction", source);
        var plan = Read<Plan>(folder, "plan");
        MaintenanceScope.CheckPath(plan.Destination);
        var backup = MaintenanceScope.CheckPath(source + ".agentguard-" + id);
        var detached = Path.Combine(folder, "detached");
        if (!Directory.Exists(backup))
        {
            if (Directory.Exists(source) && !File.GetAttributes(source).HasFlag(FileAttributes.ReparsePoint))
            {
                Verify(source, plan, token);
                var stage = Path.Combine(folder, "link");
                if (Directory.Exists(stage))
                {
                    VerifyLink(stage, plan.Destination, Read<string>(folder, "link"));
                    Directory.Delete(stage, recursive: false);
                }
                if (!File.Exists(Path.Combine(folder, "restored.json")))
                {
                    MaintenanceScope.Record(folder, "restored", new { utc = DateTimeOffset.UtcNow });
                }
                return;
            }
            throw new IOException("Verified original unavailable. No paths changed.");
        }
        Verify(backup, plan, token);
        var identity = Read<string>(folder, "link");
        scope.RequireIdle();
        if (Path.Exists(source))
        {
            VerifyLink(source, plan.Destination, identity);
            // Rename the junction itself. Preserve all destination data, including post-migration changes.
            Directory.Move(source, detached);
        }
        Directory.Move(backup, source);
        Verify(source, plan, token);
        var staged = Path.Combine(folder, "link");
        if (Directory.Exists(staged))
        {
            VerifyLink(staged, plan.Destination, identity);
            Directory.Delete(staged, recursive: false);
        }
        if (Directory.Exists(detached))
        {
            VerifyLink(detached, plan.Destination, identity);
            Directory.Delete(detached, recursive: false);
        }
        MaintenanceScope.Record(folder, "restored", new { utc = DateTimeOffset.UtcNow });
    }

    private static bool IsWithin(string child, string parent) =>
        child.Equals(parent, StringComparison.OrdinalIgnoreCase) ||
        child.StartsWith(parent + "\\", StringComparison.OrdinalIgnoreCase);

    private static T Read<T>(string folder, string name) =>
        JsonSerializer.Deserialize<T>(File.ReadAllBytes(MaintenanceScope.CheckPath(Path.Combine(folder, name + ".json"))))
        ?? throw new InvalidDataException("Invalid migration receipt.");

    private static string Digest(List<Entry> entries) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(entries)));

    private static void Verify(string root, Plan plan, CancellationToken token)
    {
        if (Digest(Inventory(root, token)) != plan.Manifest)
        {
            throw new IOException($"Directory verification failed at {root}.");
        }
    }

    private static List<Entry> Inventory(string root, CancellationToken token)
    {
        var entries = new List<Entry>();
        var pending = new Stack<string>();
        pending.Push(MaintenanceScope.CheckPath(root));
        while (pending.TryPop(out var folder))
        {
            token.ThrowIfCancellationRequested();
            foreach (var file in new DirectoryInfo(MaintenanceScope.CheckPath(folder)).EnumerateFileSystemInfos())
            {
                token.ThrowIfCancellationRequested();
                var path = MaintenanceScope.CheckPath(file.FullName);
                var relative = Path.GetRelativePath(root, path);
                if (file is DirectoryInfo)
                {
                    entries.Add(new(relative, 0, null));
                    pending.Push(path);
                    continue;
                }
                if (file.Name.Contains("state.vscdb", StringComparison.OrdinalIgnoreCase) ||
                    file.Name.StartsWith("auth.", StringComparison.OrdinalIgnoreCase) ||
                    file.Name.Contains("credential", StringComparison.OrdinalIgnoreCase) ||
                    file.Name.Contains("token", StringComparison.OrdinalIgnoreCase) ||
                    file.Name.StartsWith(".env", StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException("Protected file in migration source.");
                }
                MaintenanceScope.CheckExclusive(path);
                entries.Add(new(relative, ((FileInfo)file).Length, MaintenanceScope.Hash(path)));
            }
        }
        return entries.OrderBy(item => item.Relative, StringComparer.Ordinal).ToList();
    }

    private static void CreateFresh(string path)
    {
        if (!CreateDirectory(path, IntPtr.Zero))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error());
        }
    }

    private static SafeFileHandle OpenLink(string path, bool write)
    {
        // OPEN_REPARSE_POINT | BACKUP_SEMANTICS opens the directory entry without resolving its target.
        var handle = CreateFile(path, write ? 0x40000000u : 0, 7, IntPtr.Zero, 3, 0x02200000, IntPtr.Zero);
        if (handle.IsInvalid)
        {
            var error = Marshal.GetLastWin32Error();
            handle.Dispose();
            throw new Win32Exception(error);
        }
        return handle;
    }

    private static string Identity(SafeFileHandle handle)
    {
        if (!MaintenanceScope.GetFileInformationByHandle(handle, out var info))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error());
        }
        return $"{info.Volume:X8}{info.IndexHigh:X8}{info.IndexLow:X8}{info.CreatedHigh:X8}{info.CreatedLow:X8}";
    }

    private static string CreateLink(string stage, string target)
    {
        // REPARSE_DATA_BUFFER mount-point offsets are byte offsets relative to PathBuffer.
        var substitute = Encoding.Unicode.GetBytes(@"\??\" + target);
        var display = Encoding.Unicode.GetBytes(target);
        var buffer = new byte[20 + substitute.Length + display.Length];
        if (buffer.Length > 16384)
        {
            throw new PathTooLongException();
        }
        BinaryPrimitives.WriteUInt32LittleEndian(buffer, 0xA0000003);
        BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(4), (ushort)(buffer.Length - 8));
        BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(10), (ushort)substitute.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(12), (ushort)(substitute.Length + 2));
        BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(14), (ushort)display.Length);
        substitute.CopyTo(buffer, 16);
        display.CopyTo(buffer, 18 + substitute.Length);
        using var handle = OpenLink(stage, true);
        if (!DeviceIoControl(handle, 0x900A4, buffer, buffer.Length, IntPtr.Zero, 0, out _, IntPtr.Zero))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error());
        }
        return Identity(handle);
    }

    private static void VerifyLink(string path, string destination, string identity)
    {
        using var handle = OpenLink(path, false);
        if (Identity(handle) != identity ||
            !string.Equals(new DirectoryInfo(path).LinkTarget, destination, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("Unexpected junction identity or target.");
        }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateDirectory(string path, IntPtr security);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFile(string path, uint access, uint share, IntPtr security,
        uint disposition, uint flags, IntPtr template);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool DeviceIoControl(SafeFileHandle handle, uint code, byte[] input, int length,
        IntPtr output, int outputLength, out int returned, IntPtr overlapped);
}
