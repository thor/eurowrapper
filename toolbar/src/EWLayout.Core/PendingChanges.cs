namespace EWLayout.Core;

public enum AirportState
{
    /// <summary>Wanted, and its window runs.</summary>
    Running,
    /// <summary>Wanted; its window starts on Apply.</summary>
    Starting,
    /// <summary>Its window runs but it is no longer wanted; it closes on Apply.</summary>
    Closing,
}

/// <summary>What Apply would change, from the wanted airports and the running windows.</summary>
public sealed record PendingChanges(IReadOnlyList<string> Starts, IReadOnlyList<string> Closes, bool MainChanges, bool StartMain)
{
    public bool Any => Starts.Count > 0 || Closes.Count > 0 || MainChanges;

    public static PendingChanges From(IReadOnlyList<string> wanted, IReadOnlyCollection<string> running, bool startMain) => new(
        [.. wanted.Where(a => !running.Contains(a))],
        [.. running.Where(r => r != EuroScopeInstance.MainName && !wanted.Contains(r)).Order(StringComparer.Ordinal)],
        startMain != running.Contains(EuroScopeInstance.MainName),
        startMain);

    /// <summary>The airports to show, in order: the wanted ones, then those that close.</summary>
    public static IEnumerable<(string Icao, AirportState State)> Airports(IReadOnlyList<string> wanted, IReadOnlyCollection<string> running) =>
        wanted.Select(a => (a, running.Contains(a) ? AirportState.Running : AirportState.Starting))
              .Concat(From(wanted, running, startMain: false).Closes.Select(a => (a, AirportState.Closing)));

    /// <summary>"start ENGM ENBR; close ENZV; start main", or null when nothing changes.</summary>
    public string? Describe()
    {
        var parts = new List<string>();
        if (Starts.Count > 0) parts.Add($"start {string.Join(' ', Starts)}");
        if (Closes.Count > 0) parts.Add($"close {string.Join(' ', Closes)}");
        if (MainChanges) parts.Add(StartMain ? "start main" : "close main");
        return parts.Count > 0 ? string.Join("; ", parts) : null;
    }
}
