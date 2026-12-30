using System.Runtime.InteropServices;

namespace KeyAutomatorStudio.Infrastructure.Windows;

public enum TrayAction { None, Restore, StopMacro, StopRecording, Exit }

public sealed class NotificationIcon : IDisposable
{
    public const int Callback = 0x8000 + 0x31;
    private readonly uint _restart = RegisterWindowMessage("TaskbarCreated");
    private readonly Dictionary<string, nint> _icons = [];
    private NotifyData _data;
    public bool Available { get; private set; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NotifyData
    {
        public int Size;
        public nint Window;
        public uint Id, Flags, Message;
        public nint Icon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Tip;
        public uint State, Mask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Info;
        public uint Timeout;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string Title;
        public uint InfoFlags;
        public Guid Guid;
        public nint Balloon;
    }

    [DllImport("shell32", CharSet = CharSet.Unicode)] private static extern bool Shell_NotifyIcon(uint command, ref NotifyData data);
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern uint RegisterWindowMessage(string name);
    [DllImport("user32")] private static extern nint CreateIconFromResourceEx(byte[] data, int size, bool icon, uint version, int width, int height, uint flags);
    [DllImport("user32")] private static extern bool DestroyIcon(nint icon);
    [DllImport("user32")] private static extern int GetSystemMetrics(int index);
    [DllImport("user32")] private static extern nint CreatePopupMenu();
    [DllImport("user32")] private static extern bool DestroyMenu(nint menu);
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern bool AppendMenu(nint menu, uint flags, nuint id, string? text);
    [DllImport("user32")] private static extern bool GetCursorPos(out System.Drawing.Point point);
    [DllImport("user32")] private static extern bool SetForegroundWindow(nint window);
    [DllImport("user32")] private static extern uint TrackPopupMenu(nint menu, uint flags, int x, int y, int reserved, nint window, nint rect);
    [DllImport("user32")] private static extern bool PostMessage(nint window, uint message, nint w, nint l);

    public NotificationIcon(nint window)
    {
        _data = new()
        {
            Window = window,
            Size = Marshal.SizeOf<NotifyData>(),
            Id = 1,
            Flags = 7,
            Message = Callback,
            Tip = "",
            Title = "",
            Info = ""
        };
    }

    private static nint Load(Stream stream)
    {
        using var reader = new BinaryReader(stream);
        stream.Position = 4;
        int count = reader.ReadUInt16(), target = GetSystemMetrics(49);
        int offset = 0, length = 0, best = int.MaxValue;
        for (int i = 0; i < count; i++)
        {
            stream.Position = 6 + i * 16;
            int width = reader.ReadByte();
            int distance = Math.Abs((width == 0 ? 256 : width) - target);
            if (distance >= best) continue;
            best = distance;
            stream.Position += 7;
            length = reader.ReadInt32();
            offset = reader.ReadInt32();
        }
        stream.Position = offset;
        return CreateIconFromResourceEx(reader.ReadBytes(length), length, true, 0x30000, target, target, 0);
    }

    public void Update(string icon, string state, Func<string, Stream> resource)
    {
        if (!_icons.TryGetValue(icon, out var handle))
        {
            handle = Load(resource(icon));
            if (handle == 0) throw new InvalidDataException("Icono de notificación no válido.");
            _icons[icon] = handle;
        }
        _data.Icon = handle;
        _data.Tip = "KeyAutomatorStudio · " + state;
        Available = (Available && Shell_NotifyIcon(1, ref _data)) || Shell_NotifyIcon(0, ref _data);
    }

    public bool ExplorerRestarted(int message)
    {
        if (_restart == 0 || message != _restart) return false;
        Available = false;
        return true;
    }

    public TrayAction Menu(string state, bool running, bool recording)
    {
        var menu = CreatePopupMenu();
        if (menu == 0) return TrayAction.None;
        try
        {
            AppendMenu(menu, 1, 0, "KeyAutomatorStudio · " + state);
            AppendMenu(menu, 0x800, 0, null);
            AppendMenu(menu, 0, (nuint)TrayAction.Restore, "Abrir ventana principal");
            AppendMenu(menu, running ? 0u : 1u, (nuint)TrayAction.StopMacro, "Detener macro");
            AppendMenu(menu, recording ? 0u : 1u, (nuint)TrayAction.StopRecording, "Detener grabación");
            AppendMenu(menu, 0x800, 0, null);
            AppendMenu(menu, 0, (nuint)TrayAction.Exit, "Salir de KeyAutomatorStudio");
            GetCursorPos(out var p);
            SetForegroundWindow(_data.Window);
            var choice = TrackPopupMenu(menu, 0x102, p.X, p.Y, 0, _data.Window, 0);
            PostMessage(_data.Window, 0, 0, 0);
            return (TrayAction)choice;
        }
        finally { DestroyMenu(menu); }
    }

    public void Dispose()
    {
        if (Available) Shell_NotifyIcon(2, ref _data);
        Available = false;
        foreach (var icon in _icons.Values) DestroyIcon(icon);
        _icons.Clear();
    }
}
