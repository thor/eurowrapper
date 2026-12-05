#Requires -RunAsAdministrator
<#
.SYNOPSIS
  Opens one EuroScope window per airport around a main window on the ultrawide monitor.

.DESCRIPTION
  For each airport the script:
    * Measures the airport from the sector file of -SectorProfile (Norway NC.prf):
      hard-surface [REGIONS] polygons, falling back to all regions, then to runway ends.
    * Writes a copy of the ground ASR with WINDOWAREA framing the airport, and a copy of
      the profile in which RecentFiles/Recent1 (opened at startup) and ASRFastKeys/1 point at it.
    * Starts EuroScope with that profile and places the window. It then reopens the ASR
      through the fast key, so its area is applied at the final window size, and sends
      ".dcenter <ICAO>" (plus ".center <ICAO>" with -CenterCommand).

  The radar view keeps -ToolbarHeight px clear at the top and -MessageAreaHeight px at the
  bottom, because EuroScope draws its toolbar and message panel over the radar there.

  Each window gets the airport's shape, all at one common scale (pixels per metre). The
  scale is the largest at which every window fits beside the main window. The main window
  is centred at full height. Airports are shelf-packed into the left and right columns,
  aligned towards the main window.

  Framing:
    default         Tight around the airport's layout; the ASR area itself centres the view.
    -CenterCommand  Also sends ".center <ICAO>", which centres on the aerodrome reference
                    point. The frame is then symmetric around that point, so windows of
                    airports with an off-centre reference point get larger.

  Why the ASR is reopened: EuroScope opens the startup ASR while its window still has the
  dialog's initial size, then moves it to the profile's screen preset. The ASR's area gets
  widened to that initial shape, and EuroScope keeps the widened area.

  Use with the resize patch (Patch-EuroScopeResize.ps1). Without it, EuroScope's toolbar
  does not follow the window width.

  Generated files (prefix "EW" for EuroWrapper; overwritten on each run):
    <profile folder>\EW <ICAO>.prf
    <ASR folder>\EW\EW <ICAO> GROUND.asr

.EXAMPLE
  .\Start-EuroScopeLayout.ps1 -Airports ENGM, ENBR, ENZV, ENVA
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string[]]$Airports,
    [string]$Profile = "$env:APPDATA\EuroScope\Thor ENOR GND.prf",
    # Profile whose sector file is used to measure the airports.
    [string]$SectorProfile = "$env:APPDATA\EuroScope\Norway NC.prf",
    [string]$Asr = "$env:APPDATA\EuroScope\ENOR\ASR\Norway GROUND.asr",
    # Profile for the main (middle) window, started unchanged. Use -NoMain to skip it.
    [string]$MainProfile = $Profile,
    [switch]$NoMain,
    [switch]$CenterCommand,
    [string]$EuroScope = 'C:\Program Files (x86)\EuroScope\EuroScope.exe',
    [ValidateRange(0.1, 0.9)] [double]$MainWidthFraction = 0.4,
    [double]$MarginMeters = 100,
    [int]$Gap = 0,
    [int]$MinWidth = 300,
    [int]$MinHeight = 200,
    [int]$ToolbarHeight = 24,      # EuroScope toolbar row; drawn over the top of the radar view
    [int]$MessageAreaHeight = 95,  # message panel (and plugin lines) drawn over the bottom of the radar view
    [int]$CommandBarHeight = 21,   # command line strip below the radar view
    [int]$StartupTimeoutSeconds = 120
)
$ErrorActionPreference = 'Stop'

Add-Type -AssemblyName System.Windows.Forms
Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

// An airport: reference point and extents (metres, margin included) towards each side.
public class EsAirport {
    public string Icao, Source;
    public double Lat, Lon, N, S, E, W;
}

// What a window must show: centre point, size in metres, and pixels kept clear above
// (under the toolbar) and below the frame.
public class EsFrame {
    public string Icao;
    public double Lat, Lon, WidthM, HeightM;
    public int TopPx, BottomPx;
}

public class EsPlacement { public string Icao; public int X, Y, W, H; }

public static class EsLayout {
    public const double MetresPerDegLat = 110574.0;
    public static double MetresPerDegLon(double lat) { return 111320.0 * Math.Cos(lat * Math.PI / 180); }

    static readonly Regex Coord = new Regex(@"([NS])(\d+)\.(\d+)\.(\d+)\.(\d+)\s+([EW])(\d+)\.(\d+)\.(\d+)\.(\d+)");

    static double Dms(Match m, int i) {
        double v = int.Parse(m.Groups[i + 1].Value) + int.Parse(m.Groups[i + 2].Value) / 60.0
                 + double.Parse(m.Groups[i + 3].Value + "." + m.Groups[i + 4].Value, CultureInfo.InvariantCulture) / 3600.0;
        string h = m.Groups[i].Value;
        return (h == "S" || h == "W") ? -v : v;
    }

    public static List<EsAirport> Measure(string sctPath, string[] icaos, double margin) {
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

        var result = new List<EsAirport>();
        foreach (string icao in icaos) {
            var a = new EsAirport { Icao = icao.ToUpperInvariant() };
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

    public static EsFrame Frame(EsAirport a, bool onReference, int topPx, int bottomPx) {
        var f = new EsFrame { Icao = a.Icao, TopPx = topPx, BottomPx = bottomPx };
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
    public static int[] ClientSize(EsFrame f, double s, int bar, int minW, int minH) {
        int w = Math.Max(minW, (int)Math.Ceiling(f.WidthM * s));
        int h = Math.Max(minH, (int)Math.Ceiling(f.HeightM * s) + f.TopPx + f.BottomPx + bar);
        return new[] { w, h };
    }

    // WINDOWAREA (min lat, min lon, max lat, max lon) covering a radar view of radarW x radarH
    // px at scale s, with the frame centred between the reserved rows. Extra space from the
    // minimum window size is shared equally on both sides.
    public static double[] Area(EsFrame f, double s, int radarW, int radarH) {
        double halfLon = radarW / 2.0 / s / MetresPerDegLon(f.Lat);
        double extraPx = Math.Max(0, (radarH - f.HeightM * s - f.TopPx - f.BottomPx) / 2.0);
        double bottom = f.Lat - (f.HeightM / 2 + (f.BottomPx + extraPx) / s) / MetresPerDegLat;
        double top = bottom + radarH / s / MetresPerDegLat;
        return new[] { bottom, f.Lon - halfLon, top, f.Lon + halfLon };
    }

    // Shelf-packs the windows into the two side columns. Returns null if they don't fit.
    static List<EsPlacement> TryPack(List<EsFrame> frames, double s, int bar, int minW, int minH,
                                     int[] left, int[] right, int gap) {
        var items = new List<KeyValuePair<EsFrame, int[]>>();
        foreach (var f in frames) items.Add(new KeyValuePair<EsFrame, int[]>(f, ClientSize(f, s, bar, minW, minH)));
        items.Sort((p, q) => q.Value[1].CompareTo(p.Value[1]));

        int[][] regions = { left, right };                                          // x, y, w, h
        var shelves = new List<int[]>[] { new List<int[]>(), new List<int[]>() };  // y, height, used width
        var used = new long[2];
        var placed = new List<KeyValuePair<int, EsPlacement>>();
        foreach (var it in items) {
            int w = it.Value[0], h = it.Value[1];
            int best = -1; int[] bestShelf = null;
            foreach (int r in (used[0] <= used[1] ? new[] { 0, 1 } : new[] { 1, 0 })) {
                foreach (var sh in shelves[r])
                    if (h <= sh[1] && sh[2] + gap + w <= regions[r][2]) { best = r; bestShelf = sh; break; }
                if (best >= 0) break;
                int y = 0; foreach (var sh in shelves[r]) y += sh[1] + gap;
                if (w <= regions[r][2] && y + h <= regions[r][3]) {
                    bestShelf = new[] { y, h, -gap }; shelves[r].Add(bestShelf); best = r; break;
                }
            }
            if (best < 0) return null;
            int x = bestShelf[2] + gap;
            bestShelf[2] = x + w;
            used[best] += (long)w * h;
            placed.Add(new KeyValuePair<int, EsPlacement>(best, new EsPlacement { Icao = it.Key.Icao, X = x, Y = bestShelf[0], W = w, H = h }));
        }
        // Columns hug the main window (left column right-aligned) and are centred vertically.
        var result = new List<EsPlacement>();
        for (int r = 0; r < 2; r++) {
            int total = -gap; foreach (var sh in shelves[r]) total += sh[1] + gap;
            int yOff = regions[r][1] + Math.Max(0, (regions[r][3] - total) / 2);
            foreach (var kv in placed) {
                if (kv.Key != r) continue;
                var p = kv.Value;
                p.X = r == 0 ? regions[r][0] + regions[r][2] - p.X - p.W : regions[r][0] + p.X;
                p.Y += yOff;
                result.Add(p);
            }
        }
        return result;
    }

    public static List<EsPlacement> Pack(List<EsFrame> frames, int bar, int minW, int minH,
                                         int[] left, int[] right, int gap, out double scale) {
        double lo = 1e-4, hi = 5;
        if (TryPack(frames, lo, bar, minW, minH, left, right, gap) == null)
            throw new Exception("The airport windows don't fit beside the main window even at minimum size; reduce -MainWidthFraction, -MinWidth or -MinHeight.");
        for (int i = 0; i < 50; i++) {
            double mid = Math.Sqrt(lo * hi);
            if (TryPack(frames, mid, bar, minW, minH, left, right, gap) != null) lo = mid; else hi = mid;
        }
        scale = lo;
        return TryPack(frames, lo, bar, minW, minH, left, right, gap);
    }

    // ---- Win32 ----
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
    delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr l);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr h, ref POINT p);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint f);
    [DllImport("user32.dll")] static extern IntPtr GetDlgItem(IntPtr h, int id);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr h, uint m, IntPtr w, string l);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);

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

    // Moves the window so that its client area covers exactly (x, y, w, h).
    public static void PlaceClient(IntPtr h, int x, int y, int w, int hgt) {
        RECT wr, cr; GetWindowRect(h, out wr); GetClientRect(h, out cr);
        var o = new POINT(); ClientToScreen(h, ref o);
        int dl = o.X - wr.L, dt = o.Y - wr.T, dr = wr.R - (o.X + cr.R), db = wr.B - (o.Y + cr.B);
        SetWindowPos(h, IntPtr.Zero, x - dl, y - dt, w + dl + dr, hgt + dt + db, 0x0004 | 0x0010); // NOZORDER | NOACTIVATE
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
}
'@

$Airports = @($Airports -split '[,;\s]+' | Where-Object { $_ } | ForEach-Object { $_.ToUpperInvariant() } | Select-Object -Unique)
$latin1  = [Text.Encoding]::GetEncoding(28591)   # byte-for-byte round trip of EuroScope's ANSI files
$Prefix  = 'EW'                                  # EuroWrapper: prefix of every generated file
$esData  = Split-Path $Profile
$asrDir  = Join-Path (Split-Path $Asr) $Prefix
$profileLines = [IO.File]::ReadAllLines($Profile, $latin1)
$sector = ([IO.File]::ReadAllLines($SectorProfile, $latin1) | Where-Object { $_ -match "^Settings`tsector`t" } | Select-Object -First 1) -replace "^Settings`tsector`t", ''
if (-not $sector) { throw "No 'Settings sector' line in $SectorProfile." }
$sector = Join-Path (Split-Path $SectorProfile) $sector.TrimStart('\')

# Target monitor: the widest one.
$screen = [System.Windows.Forms.Screen]::AllScreens | Sort-Object { $_.Bounds.Width / $_.Bounds.Height } -Descending | Select-Object -First 1
$wa = $screen.WorkingArea
$mainW = [int]($wa.Width * $MainWidthFraction)
$mainX = $wa.X + [int](($wa.Width - $mainW) / 2)
$left  = [int[]]($wa.X, $wa.Y, ($mainX - $wa.X - $Gap), $wa.Height)
$right = [int[]](($mainX + $mainW + $Gap), $wa.Y, ($wa.X + $wa.Width - $mainX - $mainW - $Gap), $wa.Height)

"Measuring airports in $(Split-Path $sector -Leaf) ..."
$apts = [EsLayout]::Measure($sector, $Airports, $MarginMeters)
$frames = [Collections.Generic.List[EsFrame]]::new()
foreach ($a in $apts) { $frames.Add([EsLayout]::Frame($a, $CenterCommand.IsPresent, $ToolbarHeight, $MessageAreaHeight)) }
$scale = 0.0
$places = [EsLayout]::Pack($frames, $CommandBarHeight, $MinWidth, $MinHeight, $left, $right, $Gap, [ref]$scale)
"Common scale: {0:N3} px/m ({1:N1} m per px)" -f $scale, (1 / $scale)

# Generate an ASR and a profile per airport.
New-Item -ItemType Directory -Force $asrDir | Out-Null
$asrLines = [IO.File]::ReadAllLines($Asr, $latin1)
$inv = [Globalization.CultureInfo]::InvariantCulture
$jobs = @()
foreach ($f in $frames) {
    $p = $places | Where-Object Icao -eq $f.Icao
    $area = 'WINDOWAREA:' + (([EsLayout]::Area($f, $scale, $p.W, $p.H - $CommandBarHeight) |
            ForEach-Object { $_.ToString('F6', $inv) }) -join ':')
    $asrFile = Join-Path $asrDir "$Prefix $($f.Icao) GROUND.asr"
    [IO.File]::WriteAllLines($asrFile, [string[]]($asrLines -replace '^WINDOWAREA:.*', $area), $latin1)

    # Profile paths are relative to the profile's folder, written with a leading backslash.
    $rel = $asrFile.Substring($esData.Length)
    $prf = Join-Path $esData "$Prefix $($f.Icao).prf"
    $lines = @($profileLines | Where-Object { $_ -notmatch "^(RecentFiles`tRecent1|ASRFastKeys`t1)`t" }) +
             "RecentFiles`tRecent1`t$rel" + "ASRFastKeys`t1`t$rel"
    [IO.File]::WriteAllLines($prf, [string[]]$lines, $latin1)

    $source = ($apts | Where-Object Icao -eq $f.Icao).Source
    "  {0}: {1,4} x {2,4} px at ({3},{4})  frame {5:N0} x {6:N0} m from {7}" -f $f.Icao, $p.W, $p.H, $p.X, $p.Y, $f.WidthM, $f.HeightM, $source
    $commands = @(".dcenter $($f.Icao)") + @(if ($CenterCommand) { ".center $($f.Icao)" })
    $jobs += [pscustomobject]@{ Name = $f.Icao; Profile = $prf; Place = $p; ReopenAsr = $true; Commands = $commands }
}
if (-not $NoMain) {
    $jobs = @([pscustomobject]@{ Name = 'main'; Profile = $MainProfile; ReopenAsr = $false; Commands = @()
              Place = [pscustomobject]@{ X = $mainX; Y = $wa.Y; W = $mainW; H = $wa.Height } }) + $jobs
}

# Start everything, then arrange each window as soon as it is ready.
foreach ($j in $jobs) {
    $proc = Start-Process -FilePath $EuroScope -ArgumentList "`"$($j.Profile)`"" -WorkingDirectory (Split-Path $EuroScope) -PassThru
    $j | Add-Member Process $proc
}
$deadline = (Get-Date).AddSeconds($StartupTimeoutSeconds)
foreach ($j in $jobs) {
    $h = [IntPtr]::Zero
    while ($h -eq [IntPtr]::Zero) {
        if ($j.Process.HasExited) { throw "EuroScope for $($j.Name) exited during startup." }
        if ((Get-Date) -gt $deadline) { throw "Timed out waiting for the EuroScope window for $($j.Name)." }
        Start-Sleep -Milliseconds 500
        $h = [EsLayout]::FindMainWindow($j.Process.Id)
    }
    [void]$j.Process.WaitForInputIdle(30000)
    Start-Sleep -Seconds 1
    [EsLayout]::PlaceClient($h, $j.Place.X, $j.Place.Y, $j.Place.W, $j.Place.H)
    if ($j.ReopenAsr) {
        # Apply the ASR's area again now that the window has its final size.
        Start-Sleep -Milliseconds 500
        [EsLayout]::OpenFastKeyAsr($h, 1)
        Start-Sleep -Seconds 2
    }
    foreach ($c in $j.Commands) { [EsLayout]::SendCommand($h, $c); Start-Sleep -Milliseconds 400 }
    "Arranged $($j.Name)"
}
