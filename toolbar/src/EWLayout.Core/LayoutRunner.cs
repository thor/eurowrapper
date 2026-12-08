using System.Diagnostics;

namespace EWLayout.Core;

/// <summary>
/// Opens one EuroScope window per airport around a main window.
///
/// With the EuroWrapper plug-in, each airport's ASR carries its projection centre and view, so
/// a new window comes up framed; running windows get ".ew dcenter" and ".ew view" through the
/// plug-in's channel. The plug-in keeps that centre and scale whenever the window is moved or
/// resized. The map projection is EuroScope.exe's, set by EWPatcher; the plug-in frames views
/// in whichever it finds.
///
/// Without it, the window is framed by the ASR's WINDOWAREA alone. EuroScope opens the startup
/// ASR while its window still has the dialog's initial size, then moves it to the profile's
/// screen preset; the ASR's area gets widened to that initial shape and EuroScope keeps it.
/// Moving an existing window keeps its stored area too. So each window's ASR is regenerated and
/// reopened through fast key 1 once the window has its final size, and ".dcenter ICAO" is typed:
/// it sets the projection centre, without which an airport far from the previous centre is
/// drawn distorted. ".center ICAO" follows with CenterCommand.
///
/// EW never closes the main window: it can hold a session recording or settings, and EuroScope
/// asks about them on exit. The user closes it; airport windows are killed.
/// </summary>
public sealed class LayoutRunner(Func<Rect> workArea)
{
    public const string CloseMainYourself = "Close the EW main window yourself: EuroScope may ask to save its session recording or settings.";

    /// <summary>
    /// Brings the running EW windows in line with <paramref name="airports"/>: kills windows of
    /// airports no longer wanted (and duplicates), starts missing ones, and moves and re-frames
    /// them all, because the common scale changes with the set of airports.
    /// </summary>
    public async Task ApplyAsync(LayoutSettings s, IReadOnlyList<string> airports, IProgress<string> progress, CancellationToken ct = default)
    {
        airports = Icao.Normalize(airports);
        var names = airports.Count > 0 ? string.Join(", ", airports) : "no airports";
        progress.Report($"Measuring {names} ...");
        var plan = Planner.Plan(s, airports, workArea());
        if (plan.Airports.Count > 0) progress.Report($"Common scale: {plan.Scale:N3} px/m ({1 / plan.Scale:N1} m per px), {s.Mode} layout");
        if (!s.NoMain) progress.Report($"  main: {plan.Main.W} x {plan.Main.H} px at ({plan.Main.X},{plan.Main.Y})");
        var profiles = ProfileFiles.WriteAirportFiles(s, plan, progress);
        ProfileFiles.WritePluginSettings(s, progress);
        new StateStore(s.DataFolder).Update(st => st with { StripX = plan.Strip.X, StripY = plan.Strip.Y, StripW = plan.Strip.W });

        var existing = new Dictionary<string, EuroScopeInstance>();
        var toClose = new List<EuroScopeInstance>();
        foreach (var r in EuroScopeProcesses.Find(s))
        {
            if (r.IsMain && s.NoMain) progress.Report($"The main window stays open. {CloseMainYourself}");
            else if (!r.IsMain && (!airports.Contains(r.Name) || existing.ContainsKey(r.Name))) toClose.Add(r);
            else existing[r.Name] = r;
        }
        if (toClose.Count > 0)
        {
            progress.Report($"Closing {string.Join(", ", toClose.Select(r => r.Name))} ...");
            await EuroScopeProcesses.KillAsync(toClose.Select(r => r.ProcessId), ct);
        }

        // Before the view, which then follows the new radar area; sent to running windows too, so the
        // option takes effect on Apply without restarting them.
        var statusLine = StatusLineCommand(s);
        var jobs = new List<Job>();
        if (!s.NoMain) jobs.Add(new Job(EuroScopeInstance.MainName, ProfileFiles.WriteMainProfile(s), plan.Main, ReopenAsr: false, [], []));
        foreach (var a in plan.Airports)
        {
            var (p, f) = (a.Place, a.Frame);
            progress.Report($"  {a.Icao}: {p.W,4} x {p.H,4} px at ({p.X},{p.Y})  {a.Scale:N3} px/m  frame {f.WidthM:N0} x {f.HeightM:N0} m from {a.Source}");
            var view = $".ew view {ProfileFiles.FormatView(s, f, a.Scale)}";
            jobs.Add(s.UsePlugin
                // .dcenter also moves the view, so .ew view comes after it.
                ? new Job(a.Icao, profiles[a.Icao], p, ReopenAsr: false, [$".dcenter {a.Icao}", view], [statusLine, $".ew dcenter {a.Icao}", view])
                : new Job(a.Icao, profiles[a.Icao], p, ReopenAsr: true, [$".dcenter {a.Icao}", .. s.CenterCommand ? [$".center {a.Icao}"] : Array.Empty<string>()], []));
        }

        // Start what is missing, then arrange each window as soon as it is ready.
        try
        {
            foreach (var j in jobs)
            {
                if (existing.TryGetValue(j.Name, out var running))
                {
                    j.Process = Process.GetProcessById(running.ProcessId);
                    continue;
                }
                progress.Report($"Starting {j.Name} ...");
                j.Process = EuroScopeProcesses.Start(s, j.Profile);
                j.Started = true;
            }
            var deadline = DateTime.UtcNow.AddSeconds(s.StartupTimeoutSeconds);
            foreach (var j in jobs) await ArrangeAsync(j, deadline, progress, ct);

            // Windows that finished starting up after they were placed can have shifted.
            await Task.Delay(1000, ct);
            foreach (var j in jobs)
            {
                if (EuroScopeWindow.ClientIs(j.Handle, j.Place)) continue;
                var fixedUp = EuroScopeWindow.PlaceClient(j.Handle, j.Place);
                progress.Report($"{(fixedUp ? "Corrected" : "Could not place")} {j.Name}");
                if (fixedUp && j.ReopenAsr) await ReopenAsrAsync(j.Handle, ct);
            }
        }
        finally
        {
            foreach (var j in jobs) j.Process?.Dispose();
        }
        progress.Report($"Layout done: {names}{(s.NoMain ? "" : " + main")}.");
    }

    /// <summary>Kills every EW airport window, once the user has closed the main window.</summary>
    public static async Task StopAsync(LayoutSettings s, IProgress<string> progress, CancellationToken ct = default)
    {
        var running = EuroScopeProcesses.Find(s);
        if (running.Any(r => r.IsMain)) throw new LayoutException($"{CloseMainYourself} Then close all again.");
        if (running.Count == 0)
        {
            progress.Report("No EW windows are running.");
            return;
        }
        progress.Report($"Closing {string.Join(", ", running.Select(r => r.Name))} ...");
        await EuroScopeProcesses.KillAsync(running.Select(r => r.ProcessId), ct);
        progress.Report("Closed all EW windows.");
    }

    private static async Task ArrangeAsync(Job j, DateTime deadline, IProgress<string> progress, CancellationToken ct)
    {
        var process = j.Process!;
        nint h;
        while ((h = EuroScopeWindow.Find(process.Id)) == 0)
        {
            if (process.HasExited) throw new LayoutException($"EuroScope for {j.Name} exited during startup.");
            if (DateTime.UtcNow > deadline) throw new LayoutException($"Timed out waiting for the EuroScope window for {j.Name}.");
            await Task.Delay(500, ct);
        }
        if (j.Started)
        {
            process.WaitForInputIdle(30000);
            if (j.ChannelCommands.Count == 0) await Task.Delay(1000, ct);
        }
        EuroScopeWindow.PlaceClient(h, j.Place);
        j.Handle = h;
        if (j.ReopenAsr) await ReopenAsrAsync(h, ct, settle: 500);

        var sent = j.ChannelCommands.Count > 0 && await SendThroughChannelAsync(j, deadline, progress, ct);
        if (j.ChannelCommands.Count > 0 && !sent)
            progress.Report($"  {j.Name}: no EuroWrapper plug-in in this window (started by an older EW){(j.Commands.Count > 0 ? "; typing the commands" : "; close it and Apply for its options")}");
        if (!sent)
        {
            foreach (var c in j.Commands)
            {
                EuroScopeWindow.SendCommand(h, c);
                await Task.Delay(400, ct);
            }
        }
        progress.Report($"Arranged {j.Name}");
    }

    // Applies the regenerated ASR's area now that the window has its final size.
    private static async Task ReopenAsrAsync(nint h, CancellationToken ct, int settle = 0)
    {
        if (settle > 0) await Task.Delay(settle, ct);
        EuroScopeWindow.OpenFastKeyAsr(h, 1);
        await Task.Delay(2000, ct);
    }

    public static string StatusLineCommand(LayoutSettings s) => $".ew statusline {ProfileFiles.StatusLineWord(s.EffectiveAirportStatusLine)}";

    /// <summary>
    /// Waits until the plug-in in the process reports a loaded ASR, then sends the commands
    /// through its channel. False when the process has no channel (no plug-in, or one built before
    /// the channel existed); throws when the plug-in rejects a command. A status line it can't hide
    /// (a plug-in older than the command, or an EuroScope.exe without the patch) stays, with a warning.
    /// </summary>
    private static async Task<bool> SendThroughChannelAsync(Job j, DateTime deadline, IProgress<string> progress, CancellationToken ct)
    {
        var pid = j.Process!.Id;
        // A window that was already running has its channel by now, or never will.
        var channelDeadline = DateTime.UtcNow.AddSeconds(j.Started ? 20 : 0);
        nint channel;
        while (true)
        {
            channel = PluginChannel.Find(pid);
            if (channel != 0 && PluginChannel.Send(channel, ".ew ready", 2000) == ChannelReply.Ok) break;
            if (channel == 0 && DateTime.UtcNow > channelDeadline) return false;
            if (DateTime.UtcNow > deadline) throw new LayoutException($"Timed out waiting for the EuroWrapper plug-in in process {pid}.");
            await Task.Delay(250, ct);
        }
        foreach (var c in j.ChannelCommands)
        {
            var reply = PluginChannel.Send(channel, c, 5000);
            if (reply == ChannelReply.Ok) continue;
            if (c.StartsWith(".ew statusline ", StringComparison.Ordinal) && reply is ChannelReply.Invalid or ChannelReply.Unsupported)
            {
                // Showing it is what an unpatched EuroScope does anyway.
                if (!c.EndsWith(" shown", StringComparison.Ordinal))
                {
                    progress.Report(reply == ChannelReply.Unsupported
                        ? $"  {j.Name}: EuroScope.exe can't hide its status line, which covers the bottom of the airport; patch it with EWPatcher (\"Hideable status line\")"
                        : $"  {j.Name}: its plug-in predates hiding the status line; close the window and Apply");
                }
                continue;
            }
            throw new LayoutException($"EuroWrapper did not accept '{c}' (reply {reply}).");
        }
        return true;
    }

    private sealed record Job(string Name, string Profile, Rect Place, bool ReopenAsr, IReadOnlyList<string> Commands, IReadOnlyList<string> ChannelCommands)
    {
        public Process? Process { get; set; }
        public bool Started { get; set; }
        public nint Handle { get; set; }
    }
}
