using System.Runtime.InteropServices;
using System.Text;

namespace EWLayout.Core;

/// <summary>
/// Drives a EuroScope main window from outside. Coordinates are physical pixels: the calling
/// process must be per-monitor DPI aware (both apps' manifests say so).
/// </summary>
public static class EuroScopeWindow
{
    // EuroScope's command line, a child of its main dialog.
    private const int CommandEditId = 1003;

    /// <summary>The EuroScope main dialog of a process, once its command line exists; otherwise zero.</summary>
    public static nint Find(int pid)
    {
        nint found = 0;
        Win32.EnumWindows((h, _) =>
        {
            Win32.GetWindowThreadProcessId(h, out var p);
            if (p != pid || !Win32.IsWindowVisible(h)) return true;
            if (Win32.ClassName(h) == "#32770" && Win32.WindowText(h).StartsWith("EuroScope v", StringComparison.Ordinal)
                && Win32.GetDlgItem(h, CommandEditId) != 0)
            {
                found = h;
                return false;
            }
            return true;
        }, 0);
        return found;
    }

    public static bool ClientIs(nint h, Rect r)
    {
        Win32.GetClientRect(h, out var cr);
        var o = new Win32.Point();
        Win32.ClientToScreen(h, ref o);
        return o.X == r.X && o.Y == r.Y && cr.Right == r.W && cr.Bottom == r.H;
    }

    /// <summary>
    /// Moves the window so that its client area covers exactly <paramref name="r"/>. The frame is
    /// measured again after each move: while EuroScope starts up its border can still change, and
    /// a move computed from the old border leaves the window offset.
    /// </summary>
    public static bool PlaceClient(nint h, Rect r)
    {
        if (Win32.IsIconic(h)) Win32.ShowWindow(h, Win32.SwRestore);
        for (var attempt = 0; attempt < 3 && !ClientIs(h, r); attempt++)
        {
            Win32.GetWindowRect(h, out var wr);
            Win32.GetClientRect(h, out var cr);
            var o = new Win32.Point();
            Win32.ClientToScreen(h, ref o);
            int dl = o.X - wr.Left, dt = o.Y - wr.Top, dr = wr.Right - (o.X + cr.Right), db = wr.Bottom - (o.Y + cr.Bottom);
            Win32.SetWindowPos(h, 0, r.X - dl, r.Y - dt, r.W + dl + dr, r.H + dt + db, Win32.SwpNoZOrder | Win32.SwpNoActivate);
        }
        return ClientIs(h, r);
    }

    /// <summary>
    /// Opens the profile's ASRFastKeys entry <paramref name="n"/> (1-9): EuroScope's command line
    /// shows "F1" after F1 is pressed, and a digit typed after that opens the matching fast-key ASR.
    /// </summary>
    public static void OpenFastKeyAsr(nint h, int n)
    {
        var edit = Win32.GetDlgItem(h, CommandEditId);
        Win32.SendMessage(edit, Win32.WmSetText, 0, "F1");
        Win32.PostMessage(edit, Win32.WmChar, '0' + n, 1);
    }

    /// <summary>
    /// Types a command into EuroScope's command line and presses Enter, posted, so EuroScope's
    /// message loop and PreTranslateMessage see it as a real key press. The SDK has no call for
    /// EuroScope's own commands such as .dcenter.
    /// </summary>
    public static void SendCommand(nint h, string command)
    {
        var edit = Win32.GetDlgItem(h, CommandEditId);
        Win32.SendMessage(edit, Win32.WmSetText, 0, command);
        Win32.PostMessage(edit, Win32.WmKeyDown, Win32.VkReturn, 0x001C0001);
        Win32.PostMessage(edit, Win32.WmKeyUp, Win32.VkReturn, unchecked((int)0xC01C0001));
    }

    public static void Close(nint h) => Win32.PostMessage(h, Win32.WmClose, 0, 0);
}

/// <summary>The plug-in's replies (plugin/src/Protocol.h).</summary>
public enum ChannelReply
{
    Timeout = -1,
    NotHandled = 0,
    Ok = 1,
    Invalid = 2,
    /// <summary>No radar screen with a loaded ASR yet, or no command line to type into.</summary>
    NotReady = 3,
    // 4 was "can't take the projection hook", before the projection moved into EWPatcher.
    /// <summary>EuroScope.exe lacks the EWPatcher patch the command needs.</summary>
    Unsupported = 5,
}

/// <summary>
/// The EuroWrapper plug-in's hidden message-only window in each EuroScope process: it takes the
/// text of an ".ew" command in a WM_COPYDATA message (plugin/src/Protocol.h).
/// </summary>
public static class PluginChannel
{
    private const nint CopyDataTag = 0x45570001;

    /// <summary>The channel window of the plug-in in that process, or zero.</summary>
    public static nint Find(int pid) => Win32.FindWindowEx(Win32.HwndMessage, 0, "EuroWrapperChannel", $"EW-{pid}");

    public static unsafe ChannelReply Send(nint channel, string text, int timeoutMs)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        fixed (byte* data = bytes)
        {
            var copy = new Win32.CopyData { Tag = CopyDataTag, Size = bytes.Length, Data = (nint)data };
            return Win32.SendMessageTimeout(channel, Win32.WmCopyData, 0, ref copy, Win32.SmtoAbortIfHung, (uint)timeoutMs, out var result) == 0
                ? ChannelReply.Timeout
                : (ChannelReply)(int)result;
        }
    }
}

/// <summary>Any top-level window's position in physical pixels, whatever the DPI.</summary>
public static class WindowBounds
{
    public static Rect Of(nint h) => Win32.GetWindowRect(h, out var r) ? r.ToRect() : default;

    public static void MoveTo(nint h, int x, int y) =>
        Win32.SetWindowPos(h, 0, x, y, 0, 0, Win32.SwpNoSize | Win32.SwpNoZOrder | Win32.SwpNoActivate);
}

public static class Monitors
{
    /// <summary>The work area (screen minus taskbar) of the monitor with the widest aspect.</summary>
    public static Rect WidestWorkArea()
    {
        var monitors = new List<Win32.MonitorInfo>();
        Win32.EnumDisplayMonitors(0, 0, (h, _, _, _) =>
        {
            var info = new Win32.MonitorInfo { Size = Marshal.SizeOf<Win32.MonitorInfo>() };
            if (Win32.GetMonitorInfo(h, ref info)) monitors.Add(info);
            return true;
        }, 0);
        var widest = monitors.OrderByDescending(m => (double)(m.Monitor.Right - m.Monitor.Left) / (m.Monitor.Bottom - m.Monitor.Top)).First();
        return widest.Work.ToRect();
    }

    /// <summary>Whether a point lies in some monitor's work area.</summary>
    public static bool IsOnScreen(int x, int y)
    {
        var h = Win32.MonitorFromPoint(new Win32.Point { X = x, Y = y }, 0);
        if (h == 0) return false;
        var info = new Win32.MonitorInfo { Size = Marshal.SizeOf<Win32.MonitorInfo>() };
        return Win32.GetMonitorInfo(h, ref info) && info.Work.ToRect().Contains(x, y);
    }
}

internal static partial class Win32
{
    public const int SwRestore = 9;
    public const uint SwpNoSize = 0x0001, SwpNoZOrder = 0x0004, SwpNoActivate = 0x0010;
    public const uint WmSetText = 0x000C, WmChar = 0x0102, WmKeyDown = 0x0100, WmKeyUp = 0x0101, WmClose = 0x0010, WmCopyData = 0x004A;
    public const int VkReturn = 0x0D;
    public const uint SmtoAbortIfHung = 0x0002;
    public static readonly nint HwndMessage = -3;

    [StructLayout(LayoutKind.Sequential)]
    public struct Point { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    public struct NativeRect
    {
        public int Left, Top, Right, Bottom;
        public readonly Rect ToRect() => new(Left, Top, Right - Left, Bottom - Top);
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct MonitorInfo
    {
        public int Size;
        public NativeRect Monitor, Work;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct CopyData
    {
        public nint Tag;
        public int Size;
        public nint Data;
    }

    public delegate bool EnumWindowsProc(nint h, nint l);
    public delegate bool EnumMonitorsProc(nint monitor, nint dc, nint rect, nint l);

    public static string ClassName(nint h)
    {
        Span<char> buffer = stackalloc char[64];
        return new string(buffer[..GetClassName(h, buffer, buffer.Length)]);
    }

    public static string WindowText(nint h)
    {
        Span<char> buffer = stackalloc char[256];
        return new string(buffer[..GetWindowText(h, buffer, buffer.Length)]);
    }

    // DllImport: source-generated imports can't marshal delegates.
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool EnumWindows(EnumWindowsProc callback, nint l);

    [LibraryImport("user32.dll")]
    public static partial uint GetWindowThreadProcessId(nint h, out int pid);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool IsWindowVisible(nint h);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool IsIconic(nint h);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool ShowWindow(nint h, int command);

    [LibraryImport("user32.dll", EntryPoint = "GetClassNameW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int GetClassName(nint h, Span<char> name, int size);

    [LibraryImport("user32.dll", EntryPoint = "GetWindowTextW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int GetWindowText(nint h, Span<char> text, int size);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetWindowRect(nint h, out NativeRect r);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetClientRect(nint h, out NativeRect r);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool ClientToScreen(nint h, ref Point p);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetWindowPos(nint h, nint after, int x, int y, int cx, int cy, uint flags);

    [LibraryImport("user32.dll")]
    public static partial nint GetDlgItem(nint h, int id);

    [LibraryImport("user32.dll", EntryPoint = "SendMessageW", StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint SendMessage(nint h, uint message, nint w, string l);

    [LibraryImport("user32.dll", EntryPoint = "PostMessageW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool PostMessage(nint h, uint message, nint w, nint l);

    [LibraryImport("user32.dll", EntryPoint = "FindWindowExW", StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint FindWindowEx(nint parent, nint after, string className, string title);

    [LibraryImport("user32.dll", EntryPoint = "SendMessageTimeoutW")]
    public static partial nint SendMessageTimeout(nint h, uint message, nint w, ref CopyData l, uint flags, uint timeoutMs, out nint result);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool EnumDisplayMonitors(nint dc, nint clip, EnumMonitorsProc callback, nint l);

    [LibraryImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetMonitorInfo(nint monitor, ref MonitorInfo info);

    [LibraryImport("user32.dll")]
    public static partial nint MonitorFromPoint(Point p, uint flags);
}
