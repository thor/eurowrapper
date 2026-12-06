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

public interface IInstanceFinder
{
    /// <summary>The EuroScope processes EW started. Every other EuroScope is left alone.</summary>
    IReadOnlyList<EuroScopeInstance> Find(LayoutSettings s);
}

public sealed class EuroScopeProcesses : IInstanceFinder
{
    // Only the start of the process environment changes; one start at a time.
    private static readonly Lock StartGate = new();

    /// <summary>
    /// EW windows are recognised by command line: EuroScope.exe "&lt;profile folder&gt;\EW &lt;ICAO&gt;.prf",
    /// and "EW main.prf" for the main window.
    /// </summary>
    public IReadOnlyList<EuroScopeInstance> Find(LayoutSettings s)
    {
        var pattern = new Regex("\"" + Regex.Escape(s.DataFolder) + @"\\EW ([A-Za-z0-9]+)\.prf""", RegexOptions.IgnoreCase);
        var exe = Path.GetFileName(s.EuroScope).Replace("'", "", StringComparison.Ordinal);
        using var searcher = new ManagementObjectSearcher($"SELECT ProcessId, CommandLine FROM Win32_Process WHERE Name = '{exe}'");
        using var processes = searcher.Get();
        var result = new List<EuroScopeInstance>();
        foreach (var p in processes.Cast<ManagementObject>())
        {
            using (p)
            {
                if (p["CommandLine"] is not string commandLine || pattern.Match(commandLine) is not { Success: true } m) continue;
                var name = m.Groups[1].Value.ToUpperInvariant();
                result.Add(new EuroScopeInstance(name == "MAIN" ? EuroScopeInstance.MainName : name, (int)(uint)p["ProcessId"]));
            }
        }
        return result;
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

    /// <summary>Asks the windows to close; kills the processes still running after the timeout.</summary>
    public static async Task StopAsync(IEnumerable<int> processIds, TimeSpan timeout, CancellationToken ct = default)
    {
        var processes = processIds.Select(TryGetProcess).OfType<Process>().ToList();
        try
        {
            foreach (var p in processes)
                if (EuroScopeWindow.Find(p.Id) is var h and not 0) EuroScopeWindow.Close(h);
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
            deadline.CancelAfter(timeout);
            foreach (var p in processes)
            {
                try
                {
                    await p.WaitForExitAsync(deadline.Token);
                }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                {
                    try { p.Kill(); } catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
                }
            }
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
