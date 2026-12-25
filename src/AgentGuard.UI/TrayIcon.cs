using System.Runtime.InteropServices;

namespace AgentGuard.UI;

internal sealed class TrayIcon : IDisposable
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Notice
    {
        public int Size;
        public nint Window;
        public uint Id, Flags, Message;
        public nint Icon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst=128)] public string Tip;
        public uint State, StateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst=256)] public string Info;
        public uint Version;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst=64)] public string Title;
        public uint InfoFlags;
        public Guid Guid;
        public nint Balloon;
    }

    private delegate nint Callback(nint window, uint message, nuint w, nint l, nuint id, nuint data);
    [DllImport("comctl32")] private static extern bool SetWindowSubclass(nint h, Callback callback, nuint id, nuint data);
    [DllImport("comctl32")] private static extern bool RemoveWindowSubclass(nint h, Callback callback, nuint id);
    [DllImport("comctl32")] private static extern nint DefSubclassProc(nint h, uint msg, nuint w, nint l);
    [DllImport("shell32", CharSet=CharSet.Unicode)] private static extern bool Shell_NotifyIconW(uint action, ref Notice notice);
    [DllImport("user32")] private static extern nint CreatePopupMenu();
    [DllImport("user32")] private static extern bool DestroyMenu(nint menu);
    [DllImport("user32", CharSet=CharSet.Unicode)] private static extern bool AppendMenuW(nint menu, uint flags, nuint id, string label);
    [DllImport("user32")] private static extern int TrackPopupMenu(nint menu, uint flags, int x, int y, int reserved, nint h, nint rect);
    [DllImport("user32")] private static extern bool GetCursorPos(out System.Drawing.Point p);
    [DllImport("user32")] private static extern bool SetForegroundWindow(nint h);
    [DllImport("user32", CharSet=CharSet.Unicode)] private static extern uint RegisterWindowMessageW(string message);
    [DllImport("user32")] private static extern nint CreateIcon(nint instance, int width, int height, byte planes, byte bits, byte[] mask, uint[] pixels);
    [DllImport("user32")] private static extern bool DestroyIcon(nint icon);

    private readonly uint restarted = RegisterWindowMessageW("TaskbarCreated");
    private readonly Callback callback;
    private readonly Func<string[]> labels;
    private readonly Action<int> select;
    private Notice item;
    private uint color;
    public bool Visible { get; private set; }

    public TrayIcon(nint handle, Func<string[]> menu, Action<int> action)
    {
        callback = Receive;
        labels = menu;
        select = action;
        item = new() { Size = Marshal.SizeOf<Notice>(), Window = handle, Id = 1, Message = 0x8041, Flags = 7,
            Tip = "AgentGuard", Info = "", Title = "AgentGuard" };
        if (!SetWindowSubclass(handle, callback, 6181, 0)) throw new InvalidOperationException("Tray unavailable");
    }

    public void Update(uint rgb, string tip, string? alert = null)
    {
        if (Visible && rgb == color && tip == item.Tip && alert == null) return;
        if (color != rgb || item.Icon == 0)
        {
            var pixels = new uint[1024];
            var mask = Enumerable.Repeat((byte)255, 128).ToArray();
            for (int i = 0; i < pixels.Length; i++)
            {
                int x = i % 32 - 16, y = i / 32 - 16;
                if (x*x + y*y > 210) continue;
                pixels[i] = Math.Abs(y) < 8 && Math.Abs(x - Math.Abs(y)/2) < 2 ? 0xffffffff : 0xff000000 | rgb;
                mask[i/8] &= (byte)~(128 >> (i%8));
            }
            var next = CreateIcon(0, 32, 32, 1, 32, mask, pixels);
            if (next == 0) return;
            if (item.Icon != 0) DestroyIcon(item.Icon);
            item.Icon = next;
            color = rgb;
        }
        item.Flags = alert == null ? 7u : 23u;
        item.InfoFlags = 2;
        item.Info = alert ?? "";
        item.Tip = tip;
        Visible = Shell_NotifyIconW(Visible ? 1u : 0u, ref item);
    }

    private nint Receive(nint h, uint msg, nuint w, nint l, nuint id, nuint data)
    {
        if (msg == restarted)
        {
            Visible = false;
            Update(color, item.Tip);
        }
        if (msg != item.Message) return DefSubclassProc(h, msg, w, l);
        if (l == 0x202) select(1);
        if (l == 0x205 || l == 0x7b)
        {
            var menu = CreatePopupMenu();
            try
            {
                var entries = labels();
                for (int i=0; i<entries.Length; i++) AppendMenuW(menu, 0, (nuint)(i+1), entries[i]);
                GetCursorPos(out var p);
                SetForegroundWindow(h);
                var command = TrackPopupMenu(menu, 0x102, p.X, p.Y, 0, h, 0);
                if (command > 0) select(command);
            }
            finally { DestroyMenu(menu); }
        }
        return 0;
    }

    public void Dispose()
    {
        Shell_NotifyIconW(2, ref item);
        RemoveWindowSubclass(item.Window, callback, 6181);
        if (item.Icon != 0) DestroyIcon(item.Icon);
        Visible = false;
    }
}
