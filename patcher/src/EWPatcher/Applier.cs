using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using EWPatcher.Core;

namespace EWPatcher;

/// <summary>The exit code of `--apply`, the only channel back from the elevated process.</summary>
internal enum ApplyExit
{
    Written = 0,
    WrittenWithBackup = 1,
    EuroScopeRunning = 2,
    NotEuroScope3232 = 3,
    WriteFailed = 4,
    Usage = 5,
    // Never an exit code: the user declined the UAC prompt.
    Cancelled = -1,
}

internal static class Applier
{
    public static (ApplyExit Exit, string? Detail) Run(string exe, Patches patches)
    {
        if (EuroScopeProcess.IsRunning()) return (ApplyExit.EuroScopeRunning, null);
        try
        {
            return (PatchFile.Write(exe, patches) switch
            {
                WriteResult.Written => ApplyExit.Written,
                WriteResult.WrittenWithBackup => ApplyExit.WrittenWithBackup,
                _ => ApplyExit.NotEuroScope3232,
            }, null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return (ApplyExit.WriteFailed, ex.Message);
        }
    }

    public static async Task<(ApplyExit Exit, string? Detail)> RunElevatedAsync(string exe, Patches patches)
    {
        var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = true, Verb = "runas" };
        foreach (var arg in new[] { "--apply", patches.ToString(), "--path", exe }) start.ArgumentList.Add(arg);
        try
        {
            using var process = Process.Start(start)!;
            await process.WaitForExitAsync();
            return ((ApplyExit)process.ExitCode, null);
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == ErrorCancelled)
        {
            return (ApplyExit.Cancelled, null);
        }
    }

    private const int ErrorCancelled = 1223;
}

internal static class Elevation
{
    public static bool IsElevated { get; } = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);

    /// <summary>The system's small UAC shield, the cue Windows uses on buttons that elevate.</summary>
    public static ImageSource? ShieldIcon()
    {
        var info = new StockIconInfo { cbSize = (uint)Marshal.SizeOf<StockIconInfo>() };
        if (SHGetStockIconInfo(SiidShield, ShgsiIcon | ShgsiSmallIcon, ref info) != 0) return null;
        try
        {
            return Imaging.CreateBitmapSourceFromHIcon(info.hIcon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
        }
        finally
        {
            DestroyIcon(info.hIcon);
        }
    }

    private const uint SiidShield = 77, ShgsiIcon = 0x100, ShgsiSmallIcon = 0x1;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct StockIconInfo
    {
        public uint cbSize;
        public nint hIcon;
        public int iSysImageIndex;
        public int iIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szPath;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHGetStockIconInfo(uint siid, uint uFlags, ref StockIconInfo psii);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(nint hIcon);
}
