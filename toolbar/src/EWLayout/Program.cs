using EWLayout.Core;

const string Usage = """
    EWLayout [ICAO ...] [options]   Open or update the layout. Without airports: the saved list
                                    ("EW airports.txt"); with them, they become the saved list.
    EWLayout --plan [ICAO ...]      Print the layout without opening anything.
    EWLayout --stop                 Close every EW airport window (only windows EW started),
                                    once you have closed the EW main window yourself.

    Options:
      --mode Fill|Compact   Fill (default): the main window takes all spare width and the airport
                            windows tile the sides, each zoomed to fit its airport. Compact: fixed main width, windows as large as
                            their airport.
      --no-main             Leave out the main window (a running one stays: close it yourself).
      --center              Also centre each airport on its reference point (.center).
      --no-plugin           Frame airport windows without the EuroWrapper plug-in.
      --status-line Shown|ChatOnly|Hidden
                            EuroScope's status line in airport windows: ChatOnly hides the
                            command row, Hidden also the chat lines and tabs; commands still work.
                            Needs the plug-in and EWPatcher's "Hideable status line" patch.
      --settings <file>     Settings file instead of "%APPDATA%\EuroScope\EW settings.json".
    """;

try
{
    var (command, airports, settings) = Parse(args);
    using var cancel = new CancellationTokenSource();
    Console.CancelKeyPress += (_, e) => { e.Cancel = true; cancel.Cancel(); };
    var progress = new ConsoleProgress();
    switch (command)
    {
        case Command.Help:
            Console.WriteLine(Usage);
            break;
        case Command.Stop:
            await LayoutRunner.StopAsync(settings, progress, cancel.Token);
            break;
        case Command.Plan:
            PrintPlan(Planner.Plan(settings, airports, Monitors.WidestWorkArea()), settings.Mode);
            break;
        case Command.Apply:
            var list = new AirportList(settings.DataFolder);
            if (airports.Count > 0) list.Save(airports);
            else airports = list.Load() is { Count: > 0 } saved ? saved
                : throw new LayoutException("""No airports given, and no saved list in "EW airports.txt".""");
            await new LayoutRunner(Monitors.WidestWorkArea).ApplyAsync(settings, airports, progress, cancel.Token);
            break;
    }
    return 0;
}
catch (Exception ex) when (ex is LayoutException or IOException or UnauthorizedAccessException or OperationCanceledException)
{
    Console.Error.WriteLine(ex is OperationCanceledException ? "Cancelled." : ex.Message);
    return 1;
}

static void PrintPlan(LayoutPlan plan, LayoutMode mode)
{
    Console.WriteLine($"{mode} layout, {plan.Scale:N3} px/m ({(plan.Scale > 0 ? 1 / plan.Scale : 0):N1} m per px)");
    Console.WriteLine($"  main  {plan.Main.W,4} x {plan.Main.H,4} px at ({plan.Main.X},{plan.Main.Y})");
    foreach (var a in plan.Airports)
        Console.WriteLine($"  {a.Icao}  {a.Place.W,4} x {a.Place.H,4} px at ({a.Place.X},{a.Place.Y})  {a.Scale:N3} px/m  frame {a.Frame.WidthM:N0} x {a.Frame.HeightM:N0} m from {a.Source}");
}

static (Command, IReadOnlyList<string>, LayoutSettings) Parse(string[] args)
{
    var command = Command.Apply;
    var airports = new List<string>();
    string? settingsFile = null, mode = null, statusLine = null;
    bool noMain = false, center = false, noPlugin = false;
    for (var i = 0; i < args.Length; i++)
    {
        string Value() => ++i < args.Length ? args[i] : throw new LayoutException($"{args[i - 1]} needs a value.\n\n{Usage}");
        switch (args[i].ToLowerInvariant())
        {
            case "--plan": command = Command.Plan; break;
            case "--stop": command = Command.Stop; break;
            case "--help" or "-h" or "/?": command = Command.Help; break;
            case "--mode": mode = Value(); break;
            case "--no-main": noMain = true; break;
            case "--center": center = true; break;
            case "--no-plugin": noPlugin = true; break;
            case "--status-line": statusLine = Value(); break;
            case "--settings": settingsFile = Value(); break;
            case var a when a.StartsWith('-'): throw new LayoutException($"Unknown option {args[i]}.\n\n{Usage}");
            default: airports.Add(args[i]); break;
        }
    }
    var settings = LayoutSettings.Load(settingsFile);
    settings = settings with
    {
        Mode = mode is null ? settings.Mode
            : Enum.TryParse<LayoutMode>(mode, ignoreCase: true, out var m) ? m
            : throw new LayoutException($"--mode is Fill or Compact, not {mode}."),
        NoMain = settings.NoMain || noMain,
        CenterCommand = settings.CenterCommand || center,
        NoPlugin = settings.NoPlugin || noPlugin,
        AirportStatusLine = statusLine is null ? settings.AirportStatusLine
            : Enum.TryParse<StatusLine>(statusLine, ignoreCase: true, out var sl) && Enum.IsDefined(sl) ? sl
            : throw new LayoutException($"--status-line is Shown, ChatOnly or Hidden, not {statusLine}."),
    };
    return (command, Icao.Normalize(airports), settings);
}

internal enum Command { Apply, Plan, Stop, Help }

// Progress<T> posts to the thread pool, which can reorder lines; the console wants them in order.
internal sealed class ConsoleProgress : IProgress<string>
{
    public void Report(string value) => Console.WriteLine(value);
}
