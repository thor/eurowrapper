using System.Diagnostics;
using System.Management;
using System.Text.RegularExpressions;

namespace EWLayout.Core;

/// <summary>A running EuroScope that EW started: Name is the airport's ICAO, or "main".</summary>
public sealed record EuroScopeInstance(string Name, int ProcessId)
{
    public const string MainName = "main";
    public bool IsMain => Name == MainName;
}

public static class EuroScopeProcesses
{
    // Only the start of the process environment changes; one start at a time.
    private static readonly Lock StartGate = new();

    /// <summary>
    /// The EuroScope processes EW started; every other EuroScope is left alone. EW windows are
    /// recognised by command line: EuroScope.exe "&lt;profile folder&gt;\EW\&lt;ICAO&gt;.prf", and
    /// "EW\main.prf" for the main window.
    /// </summary>
    public static IReadOnlyList<EuroScopeInstance> Find(LayoutSettings s)
    {
        var exe = Path.GetFileName(s.EuroScope).Replace("'", "", StringComparison.Ordinal);
        using var searcher = new ManagementObjectSearcher($"SELECT ProcessId, CommandLine FROM Win32_Process WHERE Name = '{exe}'");
        using var processes = searcher.Get();
        var result = new List<EuroScopeInstance>();
        foreach (var p in processes.Cast<ManagementObject>())
        {
            using (p)
            {
                if (p["CommandLine"] is string commandLine && NameIn(s.DataFolder, commandLine) is { } name)
                    result.Add(new EuroScopeInstance(name, (int)(uint)p["ProcessId"]));
            }
        }
        return result;
    }

    /// <summary>The EW window a command line starts (an ICAO, or "main"), or null for any other EuroScope.</summary>
    internal static string? NameIn(string dataFolder, string commandLine)
    {
        // Process.Start quotes the profile only when its path has a space.
        var m = Regex.Match(commandLine, "(?:^|[\\s\"])" + Regex.Escape(Path.Combine(dataFolder, ProfileFiles.Prefix)) + @"\\([A-Za-z0-9]+)\.prf(?=[\s""]|$)", RegexOptions.IgnoreCase);
        if (!m.Success) return null;
        var name = m.Groups[1].Value.ToUpperInvariant();
        return name == "MAIN" ? EuroScopeInstance.MainName : name;
    }

    /// <summary>
    /// Starts EuroScope with a profile, without administrator rights. EuroScope's manifest asks for
    /// elevation; the RunAsInvoker compatibility layer runs it at the caller's level instead, which
    /// also lets this unelevated process move it and post keys to it. It runs in the profile folder
    /// (%APPDATA%\EuroScope), where it can write the files it keeps beside it (such as ipaddr.txt);
    /// in its read-only program folder it logs errors for each.
    /// </summary>
    public static Process Start(LayoutSettings s, string profile)
    {
        lock (StartGate)
        {
            var old = Environment.GetEnvironmentVariable(CompatLayer);
            Environment.SetEnvironmentVariable(CompatLayer, "RunAsInvoker");
            try
            {
                var start = new ProcessStartInfo(s.EuroScope)
                {
                    UseShellExecute = true,
                    WorkingDirectory = s.DataFolder,
                };
                start.ArgumentList.Add(profile);
                return Process.Start(start) ?? throw new LayoutException($"EuroScope did not start for {profile}.");
            }
            finally
            {
                Environment.SetEnvironmentVariable(CompatLayer, old);
            }
        }
    }

    /// <summary>
    /// Kills airport windows: everything they keep is generated again on the next Apply, so
    /// EuroScope's questions on exit (save settings?) would only hold them open. Never the main
    /// window, which can hold a session recording or settings the user wants.
    /// </summary>
    public static async Task KillAsync(IEnumerable<int> processIds, CancellationToken ct = default)
    {
        var processes = processIds.Select(TryGetProcess).OfType<Process>().ToList();
        try
        {
            foreach (var p in processes)
            {
                try { p.Kill(); } catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
            }
            // Until they are gone, the plug-in DLL stays locked and they still show as running.
            foreach (var p in processes) await p.WaitForExitAsync(ct);
        }
        finally
        {
            foreach (var p in processes) p.Dispose();
        }
    }

    private static Process? TryGetProcess(int id)
    {
        try { return Process.GetProcessById(id); }
        catch (ArgumentException) { return null; }
    }

    private const string CompatLayer = "__COMPAT_LAYER";
}
