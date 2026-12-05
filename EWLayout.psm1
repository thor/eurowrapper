<#
  EuroWrapper (EW) layout engine, shared by Start-EuroScopeLayout.ps1 and EW-Toolbar.ps1.
  Runs in Windows PowerShell 5.1 and pwsh 7.

  Layout design (see Start-EuroScopeLayout.ps1 for the full description):
    * Airports are measured from the sector file of the sector profile (hard-surface [REGIONS],
      then other regions, then runway ends).
    * All airport windows share one scale (px per metre): the largest at which they can be
      shelf-packed into the columns left and right of the main window on the widest monitor.
    * Each airport gets "EW <ICAO>.prf" (a copy of the GND profile whose RecentFiles/Recent1
      and ASRFastKeys/1 point at its own ASR) and "EW\EW <ICAO> GROUND.asr" (the ground ASR
      with a WINDOWAREA framing the airport at that scale).
    * After a window has its final size, the ASR is reopened through the fast key (F1, then
      "1") so EuroScope applies the area at that size, and ".dcenter <ICAO>" is sent.

  Invoke-EWLayout synchronises: it keeps running EW windows, closes those of airports no
  longer wanted, starts missing ones, and moves and re-frames every window, because the
  common scale changes with the set of airports.

  EW instances are found by command line: EuroScope.exe "<profile folder>\EW <ICAO>.prf".
  The main window is started with the unchanged main profile, so it is recognised by the
  process id and start time recorded in "EW state.json". Other EuroScope processes are
  never touched.

  Nothing needs administrator rights: EuroScope is started with the RunAsInvoker
  compatibility layer (see Start-EWEuroScope).
#>
$ErrorActionPreference = 'Stop'
Set-StrictMode -Off

Add-Type -AssemblyName System.Windows.Forms
if (-not ('EwLayout' -as [type])) {
Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

// An airport: reference point and extents (metres, margin included) towards each side.
public class EwAirport {
    public string Icao, Source;
    public double Lat, Lon, N, S, E, W;
}

// What a window must show: centre point, size in metres, and pixels kept clear above
// (under the toolbar) and below the frame.
public class EwFrame {
    public string Icao;
    public double Lat, Lon, WidthM, HeightM;
    public int TopPx, BottomPx;
}

public class EwPlacement { public string Icao; public int X, Y, W, H; }

public static class EwLayout {
    public const double MetresPerDegLat = 110574.0;
    public static double MetresPerDegLon(double lat) { return 111320.0 * Math.Cos(lat * Math.PI / 180); }

    static readonly Regex Coord = new Regex(@"([NS])(\d+)\.(\d+)\.(\d+)\.(\d+)\s+([EW])(\d+)\.(\d+)\.(\d+)\.(\d+)");

    static double Dms(Match m, int i) {
        double v = int.Parse(m.Groups[i + 1].Value) + int.Parse(m.Groups[i + 2].Value) / 60.0
                 + double.Parse(m.Groups[i + 3].Value + "." + m.Groups[i + 4].Value, CultureInfo.InvariantCulture) / 3600.0;
        string h = m.Groups[i].Value;
        return (h == "S" || h == "W") ? -v : v;
    }

    // The identifiers of the sector file's [AIRPORT] section.
    public static string[] SectorAirports(string sctPath) {
        var result = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        string section = "";
        foreach (string line in File.ReadLines(sctPath, Encoding.GetEncoding(28591))) {
            if (line.StartsWith("[")) { section = line.Trim(); continue; }
            if (section != "[AIRPORT]" || line.Length == 0 || line[0] == ';') continue;
            string[] t = line.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            if (t.Length > 0 && Coord.IsMatch(line)) result.Add(t[0].ToUpperInvariant());
        }
        return new List<string>(result).ToArray();
    }

    public static List<EwAirport> Measure(string sctPath, string[] icaos, double margin) {
        var want = new HashSet<string>(icaos, StringComparer.OrdinalIgnoreCase);
        var refs = new Dictionary<string, double[]>(StringComparer.OrdinalIgnoreCase);
        var hard = new Dictionary<string, List<double[]>>(StringComparer.OrdinalIgnoreCase);
        var all  = new Dictionary<string, List<double[]>>(StringComparer.OrdinalIgnoreCase);
        var rwy  = new Dictionary<string, List<double[]>>(StringComparer.OrdinalIgnoreCase);
        foreach (string i in icaos) { hard[i] = new List<double[]>(); all[i] = new List<double[]>(); rwy[i] = new List<double[]>(); }

        string section = "", region = null, color = "";
        foreach (string line in File.ReadLines(sctPath, Encoding.GetEncoding(28591))) {
            if (line.StartsWith("[")) { section = line.Trim(); continue; }
            if (line.Length == 0 || line[0] == ';') continue;
            if (section == "[AIRPORT]") {
                string[] t = line.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                Match m = Coord.Match(line);
                if (t.Length > 0 && want.Contains(t[0]) && m.Success) refs[t[0]] = new[] { Dms(m, 1), Dms(m, 6) };
            } else if (section == "[REGIONS]") {
                if (line.StartsWith("REGIONNAME")) {
                    string[] t = line.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                    region = (t.Length > 1 && want.Contains(t[1])) ? t[1] : null;
                    continue;
                }
                if (region == null) continue;
                Match m = Coord.Match(line);
                if (!m.Success) continue;
                string first = line.TrimStart().Split((char[])null, 2)[0];
                if (first.Length > 0 && first[0] != 'N' && first[0] != 'S') color = first;
                var p = new[] { Dms(m, 1), Dms(m, 6) };
                all[region].Add(p);
                if (color.IndexOf("HardSurface", StringComparison.OrdinalIgnoreCase) >= 0) hard[region].Add(p);
            } else if (section == "[RUNWAY]") {
                string[] t = line.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                if (t.Length < 9 || !want.Contains(t[t.Length - 1])) continue;
                foreach (Match m in Coord.Matches(line)) rwy[t[t.Length - 1]].Add(new[] { Dms(m, 1), Dms(m, 6) });
            }
        }

        var result = new List<EwAirport>();
        foreach (string icao in icaos) {
            var a = new EwAirport { Icao = icao.ToUpperInvariant() };
            List<double[]> pts = hard[icao].Count > 0 ? hard[icao] : all[icao].Count > 0 ? all[icao] : rwy[icao];
            a.Source = hard[icao].Count > 0 ? "hard surfaces" : all[icao].Count > 0 ? "regions" : rwy[icao].Count > 0 ? "runways" : "airport position only";
            double[] r;
            if (!refs.TryGetValue(icao, out r)) {
                if (pts.Count == 0) throw new Exception("Airport " + icao + " not found in the sector file.");
                r = pts[0];
            }
            a.Lat = r[0]; a.Lon = r[1];
            double kx = MetresPerDegLon(a.Lat);
            if (pts.Count == 0) { a.N = a.S = a.E = a.W = 1000; }
            foreach (var p in pts) {
                double dy = (p[0] - a.Lat) * MetresPerDegLat, dx = (p[1] - a.Lon) * kx;
                a.N = Math.Max(a.N, dy); a.S = Math.Max(a.S, -dy); a.E = Math.Max(a.E, dx); a.W = Math.Max(a.W, -dx);
            }
            a.N += margin; a.S += margin; a.E += margin; a.W += margin;
            result.Add(a);
        }
        return result;
    }

    public static EwFrame Frame(EwAirport a, bool onReference, int topPx, int bottomPx) {
        var f = new EwFrame { Icao = a.Icao, TopPx = topPx, BottomPx = bottomPx };
        if (onReference) {
            // Symmetric around the reference point, with equal reserved rows above and below,
            // so the point is in the middle of the radar view where .center puts it.
            f.Lat = a.Lat; f.Lon = a.Lon;
            f.WidthM = 2 * Math.Max(a.E, a.W); f.HeightM = 2 * Math.Max(a.N, a.S);
            f.TopPx = f.BottomPx = Math.Max(topPx, bottomPx);
        } else {
            f.Lat = a.Lat + (a.N - a.S) / 2 / MetresPerDegLat;
            f.Lon = a.Lon + (a.E - a.W) / 2 / MetresPerDegLon(a.Lat);
            f.WidthM = a.E + a.W; f.HeightM = a.N + a.S;
        }
        return f;
    }

    // Client size (visible content) of a window at scale s (px per metre).
    public static int[] ClientSize(EwFrame f, double s, int bar, int minW, int minH) {
        int w = Math.Max(minW, (int)Math.Ceiling(f.WidthM * s));
        int h = Math.Max(minH, (int)Math.Ceiling(f.HeightM * s) + f.TopPx + f.BottomPx + bar);
        return new[] { w, h };
    }

    // WINDOWAREA (min lat, min lon, max lat, max lon) covering a radar view of radarW x radarH
    // px at scale s, with the frame centred between the reserved rows. Extra space from the
    // minimum window size is shared equally on both sides.
    public static double[] Area(EwFrame f, double s, int radarW, int radarH) {
        double halfLon = radarW / 2.0 / s / MetresPerDegLon(f.Lat);
        double extraPx = Math.Max(0, (radarH - f.HeightM * s - f.TopPx - f.BottomPx) / 2.0);
        double bottom = f.Lat - (f.HeightM / 2 + (f.BottomPx + extraPx) / s) / MetresPerDegLat;
        double top = bottom + radarH / s / MetresPerDegLat;
        return new[] { bottom, f.Lon - halfLon, top, f.Lon + halfLon };
    }

    class Shelf { public int Y, H, Used; public List<EwPlacement> Items = new List<EwPlacement>(); }

    // Shelf-packs the windows into the two columns (x, y, w, h) at scale s, tallest first; each
    // goes to the less-filled column where it fits. Item X and Y are relative to the column.
    // Returns null if they don't fit.
    static List<Shelf>[] PackShelves(List<EwFrame> frames, double s, int bar, int minW, int minH,
                                     int[] left, int[] right, int gap) {
        var items = new List<EwPlacement>();
        foreach (var f in frames) {
            int[] sz = ClientSize(f, s, bar, minW, minH);
            items.Add(new EwPlacement { Icao = f.Icao, W = sz[0], H = sz[1] });
        }
        items.Sort((p, q) => q.H.CompareTo(p.H));

        int[][] regions = { left, right };
        var shelves = new List<Shelf>[] { new List<Shelf>(), new List<Shelf>() };
        var used = new long[2];
        foreach (var it in items) {
            Shelf target = null; int best = -1;
            foreach (int r in (used[0] <= used[1] ? new[] { 0, 1 } : new[] { 1, 0 })) {
                foreach (var sh in shelves[r])
                    if (it.H <= sh.H && sh.Used + gap + it.W <= regions[r][2]) { target = sh; break; }
                if (target == null) {
                    int y = 0; foreach (var sh in shelves[r]) y += sh.H + gap;
                    if (it.W <= regions[r][2] && y + it.H <= regions[r][3]) {
                        target = new Shelf { Y = y, H = it.H, Used = -gap }; shelves[r].Add(target);
                    }
                }
                if (target != null) { best = r; break; }
            }
            if (target == null) return null;
            it.X = target.Used + gap; it.Y = target.Y;
            target.Used = it.X + it.W;
            target.Items.Add(it);
            used[best] += (long)it.W * it.H;
        }
        return shelves;
    }

    // Compact: windows keep their size; columns hug the main window (left column right-aligned)
    // and are centred vertically.
    static List<EwPlacement> Compact(List<Shelf>[] shelves, int[] left, int[] right, int gap) {
        int[][] regions = { left, right };
        var result = new List<EwPlacement>();
        for (int r = 0; r < 2; r++) {
            int total = -gap; foreach (var sh in shelves[r]) total += sh.H + gap;
            int yOff = regions[r][1] + Math.Max(0, (regions[r][3] - total) / 2);
            foreach (var sh in shelves[r]) foreach (var p in sh.Items) {
                p.X = r == 0 ? regions[r][0] + regions[r][2] - p.X - p.W : regions[r][0] + p.X;
                p.Y += yOff;
                result.Add(p);
            }
        }
        return result;
    }

    // Splits total into parts proportional to sizes (integers that add up to total).
    static int[] Spread(List<int> sizes, int total) {
        long sum = 0; foreach (int v in sizes) sum += v;
        var r = new int[sizes.Count]; int acc = 0;
        for (int i = 0; i < sizes.Count; i++) {
            r[i] = i == sizes.Count - 1 ? total - acc : (int)(total * (long)sizes[i] / Math.Max(1, sum));
            acc += r[i];
        }
        return r;
    }

    // Fill: shelves are stretched to the column's full height and windows to its full width,
    // in proportion to their packed sizes, so the columns are tiled without gaps.
    static List<EwPlacement> Fill(List<Shelf>[] shelves, int[] left, int[] right, int gap) {
        int[][] regions = { left, right };
        var result = new List<EwPlacement>();
        for (int r = 0; r < 2; r++) {
            var col = shelves[r];
            if (col.Count == 0) continue;
            var hs = new List<int>(); foreach (var sh in col) hs.Add(sh.H);
            int[] newH = Spread(hs, regions[r][3] - gap * (col.Count - 1));
            int y = regions[r][1];
            for (int i = 0; i < col.Count; i++) {
                var ws = new List<int>(); foreach (var p in col[i].Items) ws.Add(p.W);
                int[] newW = Spread(ws, regions[r][2] - gap * (ws.Count - 1));
                int x = 0;
                for (int k = 0; k < col[i].Items.Count; k++) {
                    var p = col[i].Items[k];
                    p.W = newW[k]; p.H = newH[i];
                    p.X = r == 0 ? regions[r][0] + regions[r][2] - x - p.W : regions[r][0] + x;
                    p.Y = y;
                    x += p.W + gap;
                    result.Add(p);
                }
                y += newH[i] + gap;
            }
        }
        return result;
    }

    // The largest scale at which the windows fit into the columns.
    static double MaxScale(List<EwFrame> frames, int bar, int minW, int minH, int[] left, int[] right, int gap) {
        double lo = 1e-4, hi = 5;
        if (PackShelves(frames, lo, bar, minW, minH, left, right, gap) == null)
            throw new Exception("The airport windows don't fit beside the main window even at minimum size; reduce MainWidthFraction, MinWidth or MinHeight.");
        for (int i = 0; i < 50; i++) {
            double mid = Math.Sqrt(lo * hi);
            if (PackShelves(frames, mid, bar, minW, minH, left, right, gap) != null) lo = mid; else hi = mid;
        }
        return lo;
    }

    // Side columns (x, y, w, h) beside a centred main window of width mainW in area (x, y, w, h).
    static int[][] Columns(int[] area, int mainW, int gap) {
        int mainX = area[0] + (area[2] - mainW) / 2;
        return new[] {
            new[] { area[0], area[1], mainX - area[0] - gap, area[3] },
            new[] { mainX + mainW + gap, area[1], area[0] + area[2] - mainX - mainW - gap, area[3] }
        };
    }

    public static List<EwPlacement> Pack(List<EwFrame> frames, int bar, int minW, int minH,
                                         int[] left, int[] right, int gap, out double scale) {
        scale = MaxScale(frames, bar, minW, minH, left, right, gap);
        return Compact(PackShelves(frames, scale, bar, minW, minH, left, right, gap), left, right, gap);
    }

    // Fill layout in area (x, y, w, h): the scale Pack reaches beside a main window of minMainW,
    // then the widest centred main window at which the windows still fit at that scale. Each
    // side column is trimmed to the width its windows use (an empty one disappears), the main
    // window takes the rest, and the windows are stretched to tile the columns.
    // main receives the main window's x and width.
    public static List<EwPlacement> PackFill(List<EwFrame> frames, int bar, int minW, int minH,
                                             int[] area, int minMainW, int gap, out double scale, out int[] main) {
        int[][] c = Columns(area, minMainW, gap);
        scale = MaxScale(frames, bar, minW, minH, c[0], c[1], gap);
        int lo = minMainW, hi = area[2];
        while (lo < hi) {
            int mid = (lo + hi + 1) / 2;
            int[][] m = Columns(area, mid, gap);
            if (m[0][2] >= 0 && m[1][2] >= 0 && PackShelves(frames, scale, bar, minW, minH, m[0], m[1], gap) != null) lo = mid;
            else hi = mid - 1;
        }
        c = Columns(area, lo, gap);
        var shelves = PackShelves(frames, scale, bar, minW, minH, c[0], c[1], gap);
        var need = new int[2];
        for (int r = 0; r < 2; r++) foreach (var sh in shelves[r]) need[r] = Math.Max(need[r], sh.Used);
        int mainX = area[0] + (need[0] > 0 ? need[0] + gap : 0);
        int mainR = area[0] + area[2] - (need[1] > 0 ? need[1] + gap : 0);
        main = new[] { mainX, mainR - mainX };
        int[] left  = { area[0], area[1], need[0], area[3] };
        int[] right = { area[0] + area[2] - need[1], area[1], need[1], area[3] };
        return Fill(shelves, left, right, gap);
    }

    // ---- Win32 ----
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
    delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr l);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr h, ref POINT p);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint f);
    [DllImport("user32.dll")] static extern IntPtr GetDlgItem(IntPtr h, int id);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr h, uint m, IntPtr w, string l);
    [DllImport("user32.dll", EntryPoint = "SendMessageW")] static extern IntPtr SendMessagePtr(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern bool ReleaseCapture();

    public const int CommandEditId = 1003;

    // The EuroScope main dialog of a process, once its command line exists.
    public static IntPtr FindMainWindow(int pid) {
        IntPtr found = IntPtr.Zero;
        EnumWindows((h, l) => {
            uint p; GetWindowThreadProcessId(h, out p);
            if (p != pid || !IsWindowVisible(h)) return true;
            var cls = new StringBuilder(64); GetClassName(h, cls, 64);
            var txt = new StringBuilder(256); GetWindowText(h, txt, 256);
            if (cls.ToString() == "#32770" && txt.ToString().StartsWith("EuroScope v") && GetDlgItem(h, CommandEditId) != IntPtr.Zero) {
                found = h; return false;
            }
            return true;
        }, IntPtr.Zero);
        return found;
    }

    public static bool ClientIs(IntPtr h, int x, int y, int w, int hgt) {
        RECT cr; GetClientRect(h, out cr);
        var o = new POINT(); ClientToScreen(h, ref o);
        return o.X == x && o.Y == y && cr.R == w && cr.B == hgt;
    }

    // Moves the window so that its client area covers exactly (x, y, w, h). The frame is
    // measured again after each move: while EuroScope starts up its border can still change,
    // and a move computed from the old border leaves the window offset.
    public static bool PlaceClient(IntPtr h, int x, int y, int w, int hgt) {
        if (IsIconic(h)) ShowWindow(h, 9);                                  // SW_RESTORE
        for (int attempt = 0; attempt < 3 && !ClientIs(h, x, y, w, hgt); attempt++) {
            RECT wr, cr; GetWindowRect(h, out wr); GetClientRect(h, out cr);
            var o = new POINT(); ClientToScreen(h, ref o);
            int dl = o.X - wr.L, dt = o.Y - wr.T, dr = wr.R - (o.X + cr.R), db = wr.B - (o.Y + cr.B);
            SetWindowPos(h, IntPtr.Zero, x - dl, y - dt, w + dl + dr, hgt + dt + db, 0x0004 | 0x0010); // NOZORDER | NOACTIVATE
        }
        return ClientIs(h, x, y, w, hgt);
    }

    // Opens the profile's ASRFastKeys entry n (1-9): EuroScope's command line shows "F1" after
    // F1 is pressed, and a digit typed after that opens the matching fast-key ASR.
    public static void OpenFastKeyAsr(IntPtr h, int n) {
        IntPtr edit = GetDlgItem(h, CommandEditId);
        SendMessage(edit, 0x000C, IntPtr.Zero, "F1");                      // WM_SETTEXT
        PostMessage(edit, 0x0102, (IntPtr)('0' + n), (IntPtr)1);           // WM_CHAR
    }

    // Types a command into EuroScope's command line and presses Enter (posted, so EuroScope's
    // message loop and PreTranslateMessage see it as a real key press).
    public static void SendCommand(IntPtr h, string cmd) {
        IntPtr edit = GetDlgItem(h, CommandEditId);
        SendMessage(edit, 0x000C, IntPtr.Zero, cmd);                       // WM_SETTEXT
        PostMessage(edit, 0x0100, (IntPtr)0x0D, (IntPtr)0x001C0001);       // WM_KEYDOWN VK_RETURN
        PostMessage(edit, 0x0101, (IntPtr)0x0D, unchecked((IntPtr)(int)0xC01C0001)); // WM_KEYUP
    }

    // ---- EuroWrapper plug-in channel (plugin/src/Protocol.h) ----
    [StructLayout(LayoutKind.Sequential)] struct COPYDATASTRUCT { public IntPtr dwData; public int cbData; public IntPtr lpData; }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
    [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr h, uint m, IntPtr w, ref COPYDATASTRUCT l, uint flags, uint timeout, out IntPtr result);

    // The plug-in's hidden message-only window in that process, or zero.
    public static IntPtr FindChannel(int pid) {
        return FindWindowEx(new IntPtr(-3), IntPtr.Zero, "EuroWrapperChannel", "EW-" + pid);   // HWND_MESSAGE
    }

    // Sends an ".ew" command; returns the plug-in's reply (1 ok, 2 invalid, 3 not ready, 0 not handled) or -1 on timeout.
    public static int SendChannel(IntPtr h, string text, int timeoutMs) {
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        IntPtr memory = Marshal.AllocHGlobal(bytes.Length);
        try {
            Marshal.Copy(bytes, 0, memory, bytes.Length);
            var data = new COPYDATASTRUCT { dwData = new IntPtr(0x45570001), cbData = bytes.Length, lpData = memory };
            IntPtr result;
            if (SendMessageTimeout(h, 0x004A, IntPtr.Zero, ref data, 0x0002, (uint)timeoutMs, out result) == IntPtr.Zero) return -1;   // WM_COPYDATA, SMTO_ABORTIFHUNG
            return result.ToInt32();
        } finally {
            Marshal.FreeHGlobal(memory);
        }
    }

    // Asks a window to close (WM_CLOSE).
    public static void Close(IntPtr h) { PostMessage(h, 0x0010, IntPtr.Zero, IntPtr.Zero); }

    // Starts dragging a borderless window as if by its title bar; returns when the drag ends.
    public static void BeginDrag(IntPtr h) {
        ReleaseCapture();
        SendMessagePtr(h, 0x00A1, (IntPtr)2, IntPtr.Zero);                 // WM_NCLBUTTONDOWN HTCAPTION
    }
}
'@
}
if (-not [EwLayout].GetMethod('SendChannel')) {
    # Types can't be unloaded: a session that loaded an older EWLayout.psm1 keeps that class.
    throw 'An older EWLayout version is loaded in this PowerShell session. Start a new PowerShell window.'
}

$script:Latin1 = [Text.Encoding]::GetEncoding(28591)   # byte-for-byte round trip of EuroScope's ANSI files
$script:Prefix = 'EW'                                   # EuroWrapper: prefix of every generated file

function New-EWSettings {
    <# Layout settings; every Invoke-/Get-EW* function takes the returned object. #>
    [CmdletBinding()]
    param(
        [string]$Profile = "$env:APPDATA\EuroScope\Thor ENOR GND.prf",
        # Profile whose sector file is used to measure the airports.
        [string]$SectorProfile = "$env:APPDATA\EuroScope\Norway NC.prf",
        [string]$Asr = "$env:APPDATA\EuroScope\ENOR\ASR\Norway GROUND.asr",
        # Profile for the main (middle) window; it is started as "EW main.prf", a copy opening MainAsr.
        [string]$MainProfile,
        [string]$MainAsr = "$env:APPDATA\EuroScope\ENOR\ASR\Norway RADAR.asr",
        [switch]$NoMain,
        [switch]$CenterCommand,
        # Fill: the main window takes all width the airports don't need, and the airport
        # windows are stretched to tile the side columns (same scale, more surroundings).
        # Compact: fixed main width (MainWidthFraction); windows only as large as their airport.
        [ValidateSet('Fill', 'Compact')] [string]$Mode = 'Fill',
        [string]$EuroScope = 'C:\Program Files (x86)\EuroScope\EuroScope.exe',
        [ValidateRange(0.1, 0.9)] [double]$MainWidthFraction = 0.4,
        [double]$MarginMeters = 100,
        [int]$Gap = 0,
        [int]$MinWidth = 300,
        [int]$MinHeight = 200,
        [int]$ToolbarHeight = 24,      # EuroScope toolbar row; drawn over the top of the radar view
        [int]$MessageAreaHeight = 95,  # message panel (and plugin lines) drawn over the bottom of the radar view
        [int]$CommandBarHeight = 21,   # command line strip below the radar view
        [int]$TopReserve = 0,          # px kept free above the main window (room for the EW toolbar)
        [int]$StartupTimeoutSeconds = 120,
        # The EuroWrapper plug-in (plugin\build.ps1). When it exists, airport windows load it and
        # are framed with ".ew view" instead of reopening their ASR through the fast key.
        [string]$PluginPath = (Join-Path $PSScriptRoot 'plugin\bin\EWPlugin.dll'),
        # With the plug-in: EuroScope's radar area already excludes the toolbar and chat lines,
        # but the chat tab labels (one row per message handler) are drawn over its bottom.
        [int]$ChatTabsHeight = 40,
        # Lists airport windows show; every other list is hidden. Names: EuroScope's lists (SIL, SEL,
        # DEP, ARR, FP, CONFLICT, PILOTING), screen panels (METAR, CONTROLLERS, AIRCRAFT), and plug-in
        # lists by title (e.g. "SECTOR LIST").
        [string[]]$AirportLists = @('METAR'),
        [switch]$NoPlugin
    )
    if (-not $MainProfile) { $MainProfile = $Profile }
    [pscustomobject]@{
        Profile = $Profile; SectorProfile = $SectorProfile; Asr = $Asr; MainProfile = $MainProfile; MainAsr = $MainAsr
        NoMain = $NoMain.IsPresent; CenterCommand = $CenterCommand.IsPresent; Mode = $Mode; EuroScope = $EuroScope
        MainWidthFraction = $MainWidthFraction; MarginMeters = $MarginMeters; Gap = $Gap
        MinWidth = $MinWidth; MinHeight = $MinHeight; ToolbarHeight = $ToolbarHeight
        MessageAreaHeight = $MessageAreaHeight; CommandBarHeight = $CommandBarHeight
        TopReserve = $TopReserve; StartupTimeoutSeconds = $StartupTimeoutSeconds
        DataFolder = Split-Path $Profile
        PluginPath = $PluginPath
        ChatTabsHeight = $ChatTabsHeight
        AirportLists = $AirportLists
        UsePlugin = (-not $NoPlugin) -and (Test-Path -LiteralPath $PluginPath)
    }
}

function ConvertTo-EWIcaoList {
    <# Normalises "ENGM, enbr;ENZV" or arrays to unique upper-case identifiers. #>
    param([string[]]$Airports)
    @($Airports -split '[,;\s]+' | Where-Object { $_ } | ForEach-Object { $_.ToUpperInvariant() } | Select-Object -Unique)
}

# ---- Persistence: EW airports.txt (wanted airports) and EW state.json (main pid, toolbar) ----

function Get-EWAirportList {
    <# The saved airport list, or $null if none was saved yet. #>
    param([Parameter(Mandatory)]$Settings)
    $f = Join-Path $Settings.DataFolder "$script:Prefix airports.txt"
    if (Test-Path -LiteralPath $f) { ConvertTo-EWIcaoList ([IO.File]::ReadAllLines($f, $script:Latin1)) }
}

function Set-EWAirportList {
    param([Parameter(Mandatory)]$Settings, [string[]]$Airports = @())
    $f = Join-Path $Settings.DataFolder "$script:Prefix airports.txt"
    [IO.File]::WriteAllLines($f, [string[]]@(ConvertTo-EWIcaoList $Airports), $script:Latin1)
}

function Get-EWState {
    param([Parameter(Mandatory)]$Settings)
    $f = Join-Path $Settings.DataFolder "$script:Prefix state.json"
    if (Test-Path -LiteralPath $f) {
        try { return ([IO.File]::ReadAllText($f) | ConvertFrom-Json) } catch { }
    }
    [pscustomobject]@{}
}

function Set-EWState {
    <# Merges Values into EW state.json. #>
    param([Parameter(Mandatory)]$Settings, [Parameter(Mandatory)][hashtable]$Values)
    $h = [ordered]@{}
    foreach ($p in (Get-EWState $Settings).PSObject.Properties) { $h[$p.Name] = $p.Value }
    foreach ($k in $Values.Keys) { $h[$k] = $Values[$k] }
    $f = Join-Path $Settings.DataFolder "$script:Prefix state.json"
    [IO.File]::WriteAllText($f, ([pscustomobject]$h | ConvertTo-Json), (New-Object Text.UTF8Encoding $false))
}

# ---- Planning ----

function Get-EWSectorPath {
    param([Parameter(Mandatory)]$Settings)
    $line = [IO.File]::ReadAllLines($Settings.SectorProfile, $script:Latin1) |
            Where-Object { $_ -match "^Settings`tsector`t" } | Select-Object -First 1
    if (-not $line) { throw "No 'Settings sector' line in $($Settings.SectorProfile)." }
    Join-Path (Split-Path $Settings.SectorProfile) ($line -replace "^Settings`tsector`t", '').TrimStart('\')
}

function Get-EWSectorAirports {
    <# The airport identifiers known to the sector file, for validating input. #>
    param([Parameter(Mandatory)]$Settings)
    [EwLayout]::SectorAirports((Get-EWSectorPath $Settings))
}

function Get-EWScreenLayout {
    <# The screen regions: main window, the strip above it, and the two side columns (x, y, w, h). #>
    param([Parameter(Mandatory)]$Settings)
    $S = $Settings
    $screen = [System.Windows.Forms.Screen]::AllScreens | Sort-Object { $_.Bounds.Width / $_.Bounds.Height } -Descending | Select-Object -First 1
    $wa = $screen.WorkingArea
    $mainW = [int]($wa.Width * $S.MainWidthFraction)
    $mainX = $wa.X + [int](($wa.Width - $mainW) / 2)
    [pscustomobject]@{
        WorkArea = $wa
        Main     = [pscustomobject]@{ X = $mainX; Y = $wa.Y + $S.TopReserve; W = $mainW; H = $wa.Height - $S.TopReserve }
        Strip    = [pscustomobject]@{ X = $mainX; Y = $wa.Y; W = $mainW; H = $S.TopReserve }
        Left     = [int[]]($wa.X, $wa.Y, ($mainX - $wa.X - $S.Gap), $wa.Height)
        Right    = [int[]](($mainX + $mainW + $S.Gap), $wa.Y, ($wa.X + $wa.Width - $mainX - $mainW - $S.Gap), $wa.Height)
    }
}

function Get-EWPlan {
    <# Measures the airports and packs their windows. Changes nothing. #>
    [CmdletBinding()]
    param([Parameter(Mandatory)]$Settings, [string[]]$Airports = @())
    $S = $Settings
    $Airports = ConvertTo-EWIcaoList $Airports
    $sector = Get-EWSectorPath $S
    $screen = Get-EWScreenLayout $S
    $frames = New-Object 'Collections.Generic.List[EwFrame]'
    $apts = @()
    if ($Airports.Count) {
        $apts = @([EwLayout]::Measure($sector, [string[]]$Airports, $S.MarginMeters))
        foreach ($a in $apts) { $frames.Add([EwLayout]::Frame($a, $S.CenterCommand, $S.ToolbarHeight, $S.MessageAreaHeight)) }
    }
    $scale = 0.0
    $main = $screen.Main
    if ($S.Mode -eq 'Fill') {
        # MainWidthFraction is the main window's minimum width; it grows into all spare width.
        $wa = $screen.WorkArea
        $mainXW = $null
        $places = [EwLayout]::PackFill($frames, $S.CommandBarHeight, $S.MinWidth, $S.MinHeight,
                    [int[]]($wa.X, $wa.Y, $wa.Width, $wa.Height), $screen.Main.W, $S.Gap, [ref]$scale, [ref]$mainXW)
        $main = [pscustomobject]@{ X = $mainXW[0]; Y = $screen.Main.Y; W = $mainXW[1]; H = $screen.Main.H }
    } else {
        $places = [EwLayout]::Pack($frames, $S.CommandBarHeight, $S.MinWidth, $S.MinHeight, $screen.Left, $screen.Right, $S.Gap, [ref]$scale)
    }
    $items = foreach ($f in $frames) {
        [pscustomobject]@{
            Icao   = $f.Icao
            Source = ($apts | Where-Object Icao -eq $f.Icao).Source
            Frame  = $f
            Place  = $places | Where-Object Icao -eq $f.Icao
        }
    }
    [pscustomobject]@{
        Sector = $sector; Scale = $scale; Screen = $screen; Main = $main; Airports = @($items)
        Strip  = [pscustomobject]@{ X = $main.X; Y = $screen.Strip.Y; W = $main.W; H = $screen.Strip.H }   # above the main window
    }
}

function Get-EWFileHash([string]$Path) {
    <# SHA-256 of a file that another process may hold open, such as a plug-in EuroScope has loaded:
       Get-FileHash refuses those, in both PowerShell versions. #>
    $stream = [IO.File]::Open($Path, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]'ReadWrite, Delete')
    $sha = [Security.Cryptography.SHA256]::Create()
    try { [BitConverter]::ToString($sha.ComputeHash($stream)) } finally { $sha.Dispose(); $stream.Dispose() }
}

function Install-EWPlugin {
    <#
      Copies the plug-in to "<profile folder>\EW\EWPlugin.dll" and returns profile lines that load
      it for the ASR's display type. Running EW instances lock the copy; it is then kept if
      unchanged, and a newer build waits until they are closed.
    #>
    param([Parameter(Mandatory)]$Settings, [Parameter(Mandatory)][string[]]$AsrLines, [Parameter(Mandatory)][string[]]$ProfileLines)
    $S = $Settings
    $dir = Join-Path $S.DataFolder $script:Prefix
    New-Item -ItemType Directory -Force $dir | Out-Null
    $target = Join-Path $dir 'EWPlugin.dll'
    $same = (Test-Path -LiteralPath $target) -and
            (Get-EWFileHash $target) -eq (Get-EWFileHash $S.PluginPath)
    if (-not $same) {
        try { Copy-Item -LiteralPath $S.PluginPath -Destination $target -Force }
        catch { Write-Warning "EWPlugin.dll is in use by running EW windows; they keep the old build until closed." }
    }

    $display = ($AsrLines | Where-Object { $_ -like 'DisplayTypeName:*' } | Select-Object -First 1) -replace '^DisplayTypeName:', ''
    if (-not $display) { $display = 'Standard ES radar screen' }
    $used = @($ProfileLines | ForEach-Object { if ($_ -match "^Plugins`tPlugin(\d+)`t") { [int]$Matches[1] } })
    $n = if ($used.Count) { ($used | Measure-Object -Maximum).Maximum + 1 } else { 0 }
    "Plugins`tPlugin$n`t$($target.Substring($S.DataFolder.Length))"
    "Plugins`tPlugin${n}Display0`t$display"
}

$script:ListFileKeys = 'ARR', 'CONFLICT', 'DEP', 'FP', 'PILOTING', 'SEL', 'SIL'
$script:ScreenPanels = @{ METAR = 'm_METARList'; CONTROLLERS = 'm_ShowControllers'; AIRCRAFT = 'm_ShowAircraft' }

function Write-EWListSettings {
    <#
      Writes "EW <Name> ..." copies of the profile's list, plug-in and screen settings files in which
      only the lists named in Show are visible, and returns the profile lines that use them.
      EuroScope's lists: "m_Visible" inside each list section (SIL, DEP, ...) of the Settingsfile<LIST> files.
      Plug-in lists: "<plug-in>:ACList/<title>/m_Visible" in SettingsfilePLUGINS.
      Screen panels (METAR, CONTROLLERS, AIRCRAFT): flags in SettingsfileSCREEN.
    #>
    param([Parameter(Mandatory)]$Settings, [Parameter(Mandatory)][string[]]$ProfileLines,
          [Parameter(Mandatory)][string]$Name, [string[]]$Show = @())
    $S = $Settings
    $visible = New-Object 'Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
    foreach ($l in $Show) { [void]$visible.Add($l.Trim()) }
    $flag = { param([bool]$on) if ($on) { '1' } else { '0' } }

    $sources = @{}
    foreach ($line in $ProfileLines) {
        if ($line -match "^Settings`tSettingsfile(\w+)`t(.+)$") { $sources[$Matches[1].ToUpperInvariant()] = $Matches[2] }
    }
    $copies = @{}   # source relative path -> EW copy relative path
    $copy = {
        param([string]$rel, [scriptblock]$transform)
        if ($copies.ContainsKey($rel)) { return $copies[$rel] }
        $src = Join-Path $S.DataFolder $rel.TrimStart('\')
        $dir = Join-Path (Split-Path $src) $script:Prefix
        New-Item -ItemType Directory -Force $dir | Out-Null
        $dst = Join-Path $dir "$script:Prefix $Name $(Split-Path $src -Leaf)"
        [IO.File]::WriteAllLines($dst, [string[]](& $transform ([IO.File]::ReadAllLines($src, $script:Latin1))), $script:Latin1)
        $copies[$rel] = $dst.Substring($S.DataFolder.Length)
        $copies[$rel]
    }

    $listsTransform = {
        param([string[]]$lines)
        $section = $null
        foreach ($l in $lines) {
            if ($l -match '^[A-Z]+$' -and $l -ne 'END') { $section = $l }
            elseif ($l -eq 'END') { $section = $null }
            if ($section -and $l -match '^m_Visible:') { "m_Visible:$(& $flag $visible.Contains($section))" } else { $l }
        }
    }
    $pluginTransform = {
        param([string[]]$lines)
        foreach ($l in $lines) {
            if ($l -match '^(.+?:ACList/(.+?)/m_Visible:)\d+$') { "$($Matches[1])$(& $flag $visible.Contains($Matches[2]))" } else { $l }
        }
    }
    $screenTransform = {
        param([string[]]$lines)
        foreach ($l in $lines) {
            $panel = $script:ScreenPanels.Keys | Where-Object { $l -match "^$($script:ScreenPanels[$_]):\d+$" } | Select-Object -First 1
            if ($panel) { "$($script:ScreenPanels[$panel]):$(& $flag $visible.Contains($panel))" } else { $l }
        }
    }

    foreach ($key in $script:ListFileKeys) {
        if ($sources.ContainsKey($key)) { "Settings`tSettingsfile$key`t$(& $copy $sources[$key] $listsTransform)" }
    }
    if ($sources.ContainsKey('PLUGINS')) { "Settings`tSettingsfilePLUGINS`t$(& $copy $sources['PLUGINS'] $pluginTransform)" }
    if ($sources.ContainsKey('SCREEN')) { "Settings`tSettingsfileSCREEN`t$(& $copy $sources['SCREEN'] $screenTransform)" }
}

function Format-EWView {
    <# "<lat> <lon> <px per metre> <top> <bottom>" for ".ew view" and the ASR's EuroWrapper:View. #>
    param([Parameter(Mandatory)]$Settings, [Parameter(Mandatory)]$Frame, [Parameter(Mandatory)][double]$Scale)
    [string]::Format([Globalization.CultureInfo]::InvariantCulture, '{0:F6} {1:F6} {2:F6} 0 {3}',
                     $Frame.Lat, $Frame.Lon, $Scale, $Settings.ChatTabsHeight)
}

function Send-EWPluginCommand {
    <#
      Waits until the EuroWrapper plug-in in the process reports a loaded ASR, then sends the
      commands through its channel and checks each reply. $false when the process has no channel
      (a plug-in built before the channel existed); throws when the plug-in rejects a command.
    #>
    param([Parameter(Mandatory)][int]$ProcessId, [Parameter(Mandatory)][string[]]$Commands,
          [Parameter(Mandatory)][datetime]$Until, [int]$ChannelWaitSeconds = 20)
    $channelDeadline = (Get-Date).AddSeconds($ChannelWaitSeconds)
    while ($true) {
        $channel = [EwLayout]::FindChannel($ProcessId)
        if ($channel -ne [IntPtr]::Zero -and [EwLayout]::SendChannel($channel, '.ew ready', 2000) -eq 1) { break }
        if ($channel -eq [IntPtr]::Zero -and (Get-Date) -gt $channelDeadline) { return $false }
        if ((Get-Date) -gt $Until) { throw "Timed out waiting for the EuroWrapper plug-in in process $ProcessId." }
        Start-Sleep -Milliseconds 250
    }
    foreach ($c in $Commands) {
        $reply = [EwLayout]::SendChannel($channel, $c, 5000)
        if ($reply -ne 1) { throw "EuroWrapper did not accept '$c' (reply $reply)." }
    }
    $true
}

function Write-EWFiles {
    <# Writes "EW <ICAO>.prf" and "EW\EW <ICAO> GROUND.asr" for each planned airport. Adds ProfileFile to each plan item. #>
    param([Parameter(Mandatory)]$Settings, [Parameter(Mandatory)]$Plan)
    $S = $Settings
    if (-not $Plan.Airports.Count) { return }
    $asrDir = Join-Path (Split-Path $S.Asr) $script:Prefix
    New-Item -ItemType Directory -Force $asrDir | Out-Null
    $asrLines = [IO.File]::ReadAllLines($S.Asr, $script:Latin1)
    $profileLines = [IO.File]::ReadAllLines($S.Profile, $script:Latin1)
    $pluginLines = if ($S.UsePlugin) { @(Install-EWPlugin -Settings $S -AsrLines $asrLines -ProfileLines $profileLines) } else { @() }
    $listLines = @(Write-EWListSettings -Settings $S -ProfileLines $profileLines -Name 'airport' -Show $S.AirportLists)
    $replaced = @($listLines | ForEach-Object { ($_ -split "`t")[1] })
    $profileLines = @($profileLines | Where-Object { -not ($_ -match "^Settings`t(\w+)`t" -and $replaced -contains $Matches[1]) }) + $listLines
    $inv = [Globalization.CultureInfo]::InvariantCulture
    foreach ($a in $Plan.Airports) {
        $p = $a.Place
        $area = 'WINDOWAREA:' + (([EwLayout]::Area($a.Frame, $Plan.Scale, $p.W, $p.H - $S.CommandBarHeight) |
                ForEach-Object { $_.ToString('F6', $inv) }) -join ':')
        $asrFile = Join-Path $asrDir "$script:Prefix $($a.Icao) GROUND.asr"
        $lines = @($asrLines -replace '^WINDOWAREA:.*', $area | Where-Object { $_ -notlike 'PLUGIN:EuroWrapper:*' })
        if ($S.UsePlugin) {
            # Read by the plug-in when the ASR loads, so a new window comes up framed without commands.
            $lines += "PLUGIN:EuroWrapper:Dcenter:$($a.Icao)", "PLUGIN:EuroWrapper:View:$(Format-EWView $S $a.Frame $Plan.Scale)"
        }
        [IO.File]::WriteAllLines($asrFile, [string[]]$lines, $script:Latin1)

        # Profile paths are relative to the profile's folder, written with a leading backslash.
        $rel = $asrFile.Substring($S.DataFolder.Length)
        $prf = Join-Path $S.DataFolder "$script:Prefix $($a.Icao).prf"
        $lines = @($profileLines | Where-Object { $_ -notmatch "^(RecentFiles`tRecent1|ASRFastKeys`t1)`t" }) +
                 "RecentFiles`tRecent1`t$rel" + "ASRFastKeys`t1`t$rel" + $pluginLines
        [IO.File]::WriteAllLines($prf, [string[]]$lines, $script:Latin1)
        $a | Add-Member -Force ProfileFile $prf
    }
}

# ---- Running instances ----

function Write-EWMainProfile {
    <# Writes "EW main.prf": the main profile with MainAsr as the ASR opened at startup. Returns its path. #>
    param([Parameter(Mandatory)]$Settings)
    $S = $Settings
    if (-not $S.MainAsr.StartsWith($S.DataFolder, [StringComparison]::OrdinalIgnoreCase)) {
        throw "MainAsr must be inside the profile folder $($S.DataFolder)."
    }
    $lines = @([IO.File]::ReadAllLines($S.MainProfile, $script:Latin1) | Where-Object { $_ -notmatch "^RecentFiles`tRecent1`t" }) +
             "RecentFiles`tRecent1`t$($S.MainAsr.Substring($S.DataFolder.Length))"
    $prf = Join-Path $S.DataFolder "$script:Prefix main.prf"
    [IO.File]::WriteAllLines($prf, [string[]]$lines, $script:Latin1)
    $prf
}

function Get-EWInstance {
    <# Running EuroScope processes started by EW: Name is the ICAO, or 'main' for the tracked main window. #>
    param([Parameter(Mandatory)]$Settings)
    $S = $Settings
    $state = Get-EWState $S
    $pattern = '"' + [regex]::Escape($S.DataFolder) + '\\' + $script:Prefix + ' ([A-Za-z0-9]+)\.prf"'
    $exe = [IO.Path]::GetFileName($S.EuroScope)
    foreach ($p in @(Get-CimInstance Win32_Process -Filter "Name = '$exe'")) {
        $cl = [string]$p.CommandLine
        if ($cl -match $pattern) {
            $name = $Matches[1].ToUpperInvariant()
            $isMain = $name -eq 'MAIN'
            [pscustomobject]@{ Name = $(if ($isMain) { 'main' } else { $name }); ProcessId = [int]$p.ProcessId; IsMain = $isMain }
        } elseif ($state.MainPid -and [int]$p.ProcessId -eq [int]$state.MainPid -and   # main windows from before "EW main.prf"
                  $cl.IndexOf('"' + $S.MainProfile + '"', [StringComparison]::OrdinalIgnoreCase) -ge 0 -and
                  [Math]::Abs($p.CreationDate.ToUniversalTime().Ticks - [long]$state.MainStartUtcTicks) -lt 2e7) {
            [pscustomobject]@{ Name = 'main'; ProcessId = [int]$p.ProcessId; IsMain = $true }
        }
    }
}

function Start-EWEuroScope {
    <#
      Starts EuroScope with a profile, without administrator rights. EuroScope's manifest asks
      for elevation; the RunAsInvoker compatibility layer runs it at the caller's level instead,
      which also lets this (un-elevated) process move it and post keys to it. EuroScope then
      logs a harmless error that it can't write ipaddr.txt in its program folder.
    #>
    param([Parameter(Mandatory)]$Settings, [Parameter(Mandatory)][string]$Profile)
    $old = $env:__COMPAT_LAYER
    $env:__COMPAT_LAYER = 'RunAsInvoker'
    try {
        Start-Process -FilePath $Settings.EuroScope -ArgumentList "`"$Profile`"" -WorkingDirectory (Split-Path $Settings.EuroScope) -PassThru
    } finally {
        $env:__COMPAT_LAYER = $old
    }
}

function Stop-EWInstance {
    <# Asks the windows to close; kills processes that are still running after the timeout. #>
    param([int[]]$ProcessId, [int]$TimeoutSeconds = 5)
    $procs = @(foreach ($id in $ProcessId) { Get-Process -Id $id -ErrorAction SilentlyContinue })
    foreach ($p in $procs) {
        $h = [EwLayout]::FindMainWindow($p.Id)
        if ($h -ne [IntPtr]::Zero) { [EwLayout]::Close($h) }
    }
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    foreach ($p in $procs) {
        $ms = [Math]::Max(0, [int]($deadline - (Get-Date)).TotalMilliseconds)
        if (-not $p.WaitForExit($ms)) { Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue }
    }
}

function Stop-EWLayout {
    <# Closes every EW airport window and the tracked main window. #>
    param([Parameter(Mandatory)]$Settings)
    $running = @(Get-EWInstance $Settings)
    if (-not $running.Count) { 'No EW windows are running.'; return }
    "Closing $(($running.Name) -join ', ') ..."
    Stop-EWInstance -ProcessId $running.ProcessId
    'Closed all EW windows.'
}

function Invoke-EWLayout {
    <#
      Brings the running EW windows in line with Airports: closes windows of airports that are
      no longer wanted (and duplicates), starts missing ones, and moves and re-frames them all.
    #>
    [CmdletBinding()]
    param([Parameter(Mandatory)]$Settings, [string[]]$Airports = @())
    $S = $Settings
    $Airports = ConvertTo-EWIcaoList $Airports
    "Measuring $(if ($Airports.Count) { $Airports -join ', ' } else { 'no airports' }) ..."
    $plan = Get-EWPlan -Settings $S -Airports $Airports
    if ($plan.Airports.Count) { "Common scale: {0:N3} px/m ({1:N1} m per px), {2} layout" -f $plan.Scale, (1 / $plan.Scale), $S.Mode }
    if (-not $S.NoMain) { "  main: {0} x {1} px at ({2},{3})" -f $plan.Main.W, $plan.Main.H, $plan.Main.X, $plan.Main.Y }
    Write-EWFiles -Settings $S -Plan $plan
    Set-EWState $S @{ StripX = $plan.Strip.X; StripY = $plan.Strip.Y; StripW = $plan.Strip.W }   # where the toolbar docks

    $running = @(Get-EWInstance $S)
    $existing = @{}
    $toClose = @()
    foreach ($r in $running) {
        if ($r.IsMain) { if ($S.NoMain) { $toClose += $r } else { $existing['main'] = $r }; continue }
        if (-not ($Airports -contains $r.Name) -or $existing.ContainsKey($r.Name)) { $toClose += $r } else { $existing[$r.Name] = $r }
    }
    if ($toClose.Count) {
        "Closing $(($toClose.Name) -join ', ') ..."
        Stop-EWInstance -ProcessId $toClose.ProcessId
    }

    $jobs = @()
    if (-not $S.NoMain) {
        $jobs += [pscustomobject]@{ Name = 'main'; Profile = (Write-EWMainProfile $S); Place = $plan.Main; ReopenAsr = $false; Commands = @(); ChannelCommands = @() }
    }
    foreach ($a in $plan.Airports) {
        $p = $a.Place
        "  {0}: {1,4} x {2,4} px at ({3},{4})  frame {5:N0} x {6:N0} m from {7}" -f $a.Icao, $p.W, $p.H, $p.X, $p.Y, $a.Frame.WidthM, $a.Frame.HeightM, $a.Source
        if ($S.UsePlugin) {
            # .dcenter sets the projection centre, so the airport is drawn without the distortion
            # of a projection centred elsewhere; it also moves the view, so .ew view comes after.
            # The plug-in then keeps that centre and scale whatever the window's size.
            $f = $a.Frame
            $commands = @(".dcenter $($a.Icao)", ".ew view $(Format-EWView $S $f $plan.Scale)")
            $channelCommands = @(".ew dcenter $($a.Icao)", ".ew view $(Format-EWView $S $f $plan.Scale)")
            $reopen = $false
        } else {
            $commands = @(".dcenter $($a.Icao)") + @(if ($S.CenterCommand) { ".center $($a.Icao)" })
            $channelCommands = @()
            $reopen = $true
        }
        $jobs += [pscustomobject]@{ Name = $a.Icao; Profile = $a.ProfileFile; Place = $p; ReopenAsr = $reopen; Commands = $commands; ChannelCommands = $channelCommands }
    }

    # Start what is missing, then arrange each window as soon as it is ready.
    foreach ($j in $jobs) {
        if ($existing.ContainsKey($j.Name)) {
            $j | Add-Member Process (Get-Process -Id $existing[$j.Name].ProcessId)
            $j | Add-Member Started $false
            continue
        }
        "Starting $($j.Name) ..."
        $proc = Start-EWEuroScope -Settings $S -Profile $j.Profile
        $j | Add-Member Process $proc
        $j | Add-Member Started $true
    }
    $deadline = (Get-Date).AddSeconds($S.StartupTimeoutSeconds)
    foreach ($j in $jobs) {
        $h = [EwLayout]::FindMainWindow($j.Process.Id)
        while ($h -eq [IntPtr]::Zero) {
            if ($j.Process.HasExited) { throw "EuroScope for $($j.Name) exited during startup." }
            if ((Get-Date) -gt $deadline) { throw "Timed out waiting for the EuroScope window for $($j.Name)." }
            Start-Sleep -Milliseconds 500
            $h = [EwLayout]::FindMainWindow($j.Process.Id)
        }
        if ($j.Started) {
            [void]$j.Process.WaitForInputIdle(30000)
            if (-not $j.ChannelCommands) { Start-Sleep -Seconds 1 }
        }
        [void][EwLayout]::PlaceClient($h, $j.Place.X, $j.Place.Y, $j.Place.W, $j.Place.H)
        $j | Add-Member -Force Handle $h
        if ($j.ReopenAsr) {
            # Apply the (re)generated ASR's area now that the window has its final size.
            Start-Sleep -Milliseconds 500
            [EwLayout]::OpenFastKeyAsr($h, 1)
            Start-Sleep -Seconds 2
        }
        $sent = $j.ChannelCommands -and (Send-EWPluginCommand -ProcessId $j.Process.Id -Commands $j.ChannelCommands -Until $deadline)
        if ($j.ChannelCommands -and -not $sent) { "  $($j.Name): no EuroWrapper channel (plug-in from an older build); typing the commands" }
        if (-not $sent) { foreach ($c in $j.Commands) { [EwLayout]::SendCommand($h, $c); Start-Sleep -Milliseconds 400 } }
        "Arranged $($j.Name)"
    }
    # Windows that finished starting up after they were placed can have shifted.
    Start-Sleep -Seconds 1
    foreach ($j in $jobs) {
        $p = $j.Place
        if ([EwLayout]::ClientIs($j.Handle, $p.X, $p.Y, $p.W, $p.H)) { continue }
        $fixed = [EwLayout]::PlaceClient($j.Handle, $p.X, $p.Y, $p.W, $p.H)
        "$(if ($fixed) { 'Corrected' } else { 'Could not place' }) $($j.Name)"
        if ($fixed -and $j.ReopenAsr) { [EwLayout]::OpenFastKeyAsr($j.Handle, 1); Start-Sleep -Seconds 2 }
    }
    "Layout done: $(if ($Airports.Count) { $Airports -join ', ' } else { 'no airports' })$(if (-not $S.NoMain) { ' + main' })."
}

Export-ModuleMember -Function New-EWSettings, ConvertTo-EWIcaoList, Get-EWAirportList, Set-EWAirportList,
    Get-EWState, Set-EWState, Get-EWSectorPath, Get-EWSectorAirports, Get-EWScreenLayout, Get-EWPlan,
    Write-EWFiles, Write-EWMainProfile, Get-EWInstance, Stop-EWInstance, Stop-EWLayout, Invoke-EWLayout
