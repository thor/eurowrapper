using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EWLayout.Core;

namespace EWToolbar;

public sealed partial class AirportChip(string icao, AirportState state, ToolbarViewModel owner)
{
    public string Icao { get; } = icao;
    public AirportState State { get; } = state;

    /// <summary>A closing airport's button keeps it; the others' remove it.</summary>
    public bool IsClosing => State == AirportState.Closing;

    public string Hint => State switch
    {
        AirportState.Running => $"{Icao} is running",
        AirportState.Starting => $"{Icao} starts on Apply",
        _ => $"{Icao} closes on Apply",
    };

    public string ButtonHint => IsClosing ? $"Keep {Icao}" : $"Remove {Icao}";

    // The name screen readers and UI Automation give the chip.
    public override string ToString() => Icao;

    [RelayCommand]
    private void Toggle()
    {
        if (IsClosing) owner.Add(Icao);
        else owner.Remove(Icao);
    }
}

/// <summary>
/// The airports the user wants, the EW windows that run, and what Apply changes between them.
/// Changes are queued: Apply closes windows of removed airports, starts new ones, and moves and
/// re-frames every window.
/// </summary>
public sealed partial class ToolbarViewModel : ObservableObject
{
    private readonly LayoutSettings _base;
    private readonly LayoutRunner _runner;
    // Asks the user (question, warning) before an action that closes windows; true for OK.
    private readonly Func<string, bool, bool> _confirm;
    private readonly AirportList _list;
    private readonly StateStore _state;
    private readonly IReadOnlySet<string> _known;
    private readonly List<string> _wanted;
    private readonly List<string> _log = [];
    private HashSet<string> _running = [];

    public ToolbarViewModel(LayoutSettings settings, LayoutRunner runner, Func<string, bool, bool> confirm, IReadOnlySet<string> knownAirports)
    {
        _base = settings;
        _runner = runner;
        _confirm = confirm;
        _known = knownAirports;
        _list = new AirportList(settings.DataFolder);
        _state = new StateStore(settings.DataFolder);

        var state = _state.Load();
        StartMain = state.StartMain ?? true;
        CenterCommand = state.CenterCommand ?? false;
        Fill = state.LayoutMode != LayoutMode.Compact;
        AirportStatusLine = state.AirportStatusLine ?? settings.AirportStatusLine;
        Expanded = state.Expanded ?? false;
        _running = Find();
        _wanted = [.. _list.Load() ?? [.. _running.Where(r => r != EuroScopeInstance.MainName).Order(StringComparer.Ordinal)]];

        var airportWindows = _running.Count(r => r != EuroScopeInstance.MainName);
        Status = airportWindows > 0 ? $"{airportWindows} EW airport window(s) running."
            : _wanted.Count > 0 ? "No EW windows running. Press Apply to open them."
            : "No EW windows running. Add airports, then Apply.";
        Log = Status;
        Refresh();
        _loaded = true;
    }

    // Options set while loading come from the state file: nothing to save or report.
    private readonly bool _loaded;

    /// <summary>Raised when the toolbar should close, after "close all and exit" has closed the windows.</summary>
    public event EventHandler? ExitRequested;

    /// <summary>Raised when a layout finished: the main window, and so the dock, may have moved.</summary>
    public event EventHandler? LayoutChanged;

    public ObservableCollection<AirportChip> Chips { get; } = [];

    [ObservableProperty]
    public partial string IcaoText { get; set; } = "";

    [ObservableProperty]
    public partial string Status { get; private set; } = "";

    [ObservableProperty]
    public partial bool StatusIsProblem { get; private set; }

    [ObservableProperty]
    public partial string Log { get; private set; } = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ApplyCommand), nameof(CloseAllCommand), nameof(CloseAllAndExitCommand))]
    public partial bool Busy { get; private set; }

    [ObservableProperty]
    public partial bool HasPending { get; private set; }

    [ObservableProperty]
    public partial string ApplyText { get; private set; } = "Apply";

    [ObservableProperty]
    public partial string ApplyHint { get; private set; } = "";

    [ObservableProperty]
    public partial bool Expanded { get; set; }

    [ObservableProperty]
    public partial bool StartMain { get; set; }

    [ObservableProperty]
    public partial bool CenterCommand { get; set; }

    [ObservableProperty]
    public partial bool Fill { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusLineShown), nameof(StatusLineChatOnly), nameof(StatusLineHidden))]
    public partial StatusLine AirportStatusLine { get; set; }

    // One per menu item: picking one picks the mode; unpicking the current one is ignored.
    public bool StatusLineShown { get => AirportStatusLine == StatusLine.Shown; set => PickStatusLine(StatusLine.Shown, value); }
    public bool StatusLineChatOnly { get => AirportStatusLine == StatusLine.ChatOnly; set => PickStatusLine(StatusLine.ChatOnly, value); }
    public bool StatusLineHidden { get => AirportStatusLine == StatusLine.Hidden; set => PickStatusLine(StatusLine.Hidden, value); }

    private void PickStatusLine(StatusLine mode, bool picked)
    {
        if (picked) AirportStatusLine = mode;
        else OnPropertyChanged(mode switch
        {
            StatusLine.Shown => nameof(StatusLineShown),
            StatusLine.ChatOnly => nameof(StatusLineChatOnly),
            _ => nameof(StatusLineHidden),
        });
    }

    public LayoutSettings Settings => _base with
    {
        NoMain = !StartMain,
        CenterCommand = CenterCommand,
        Mode = Fill ? LayoutMode.Fill : LayoutMode.Compact,
        AirportStatusLine = AirportStatusLine,
    };

    partial void OnExpandedChanged(bool value)
    {
        if (_loaded) _state.Update(s => s with { Expanded = value });
    }

    partial void OnStartMainChanged(bool value)
    {
        if (!_loaded) return;
        _state.Update(s => s with { StartMain = value });
        Refresh();
        SetStatus(value ? "Main window on. Press Apply."
            : _running.Contains(EuroScopeInstance.MainName) ? $"Main window off. {LayoutRunner.CloseMainYourself}"
            : "Main window off.");
    }

    partial void OnCenterCommandChanged(bool value)
    {
        if (!_loaded) return;
        _state.Update(s => s with { CenterCommand = value });
        SetStatus($"Framing {(value ? "on reference point" : "tight")}. Press Apply.");
    }

    partial void OnFillChanged(bool value)
    {
        if (!_loaded) return;
        _state.Update(s => s with { LayoutMode = value ? LayoutMode.Fill : LayoutMode.Compact });
        SetStatus($"Layout {(value ? "fills the screen" : "compact")}. Press Apply.");
    }

    partial void OnAirportStatusLineChanged(StatusLine value)
    {
        if (!_loaded) return;
        _state.Update(s => s with { AirportStatusLine = value });
        SetStatus($"Airport status line {value switch
        {
            StatusLine.ChatOnly => "without the command row",
            StatusLine.Hidden => "hidden",
            _ => "shown",
        }}. Press Apply.");
    }

    [RelayCommand]
    private void AddTyped()
    {
        if (Add(IcaoText)) IcaoText = "";
    }

    public bool Add(string icao)
    {
        icao = icao.Trim().ToUpperInvariant();
        if (icao.Length == 0) return false;
        if (!_known.Contains(icao))
        {
            SetStatus($"{icao} is not in the sector file.", problem: true);
            return false;
        }
        if (_wanted.Contains(icao))
        {
            SetStatus($"{icao} is already in the list.");
            return true;
        }
        _wanted.Add(icao);
        _list.Save(_wanted);
        Refresh();
        SetStatus($"Added {icao}. Press Apply.");
        return true;
    }

    public void Remove(string icao)
    {
        _wanted.Remove(icao);
        _list.Save(_wanted);
        Refresh();
        SetStatus($"Removed {icao}. Press Apply.");
    }

    [RelayCommand(CanExecute = nameof(NotBusy))]
    private async Task ApplyAsync() => await RunAsync((settings, progress) => _runner.ApplyAsync(settings, [.. _wanted], progress));

    [RelayCommand(CanExecute = nameof(NotBusy))]
    private Task<bool> CloseAllAsync() => CloseWindowsAsync("Close every EW EuroScope window?");

    [RelayCommand(CanExecute = nameof(NotBusy))]
    private async Task CloseAllAndExitAsync()
    {
        if (await CloseWindowsAsync("Close every EW EuroScope window and the toolbar?")) ExitRequested?.Invoke(this, EventArgs.Empty);
    }

    // The user closes the main window, which can ask to save; then the airport windows are killed.
    private async Task<bool> CloseWindowsAsync(string question)
    {
        if (!_confirm(question, false)) return false;
        while ((await Task.Run(Find)).Contains(EuroScopeInstance.MainName))
        {
            if (!_confirm($"{LayoutRunner.CloseMainYourself}\n\nPress OK once it has closed, and the airport windows close too.", false)) return false;
        }
        return await RunAsync((settings, progress) => LayoutRunner.StopAsync(settings, progress));
    }

    private bool NotBusy() => !Busy;

    /// <summary>Picks up windows closed or started elsewhere.</summary>
    public async Task PollAsync()
    {
        if (Busy) return;
        HashSet<string> running;
        try
        {
            running = await Task.Run(Find);
        }
        catch (Exception ex) when (ex is System.Management.ManagementException or System.Runtime.InteropServices.COMException)
        {
            SetStatus(ex.Message, problem: true);
            return;
        }
        if (Busy || running.SetEquals(_running)) return;
        _running = running;
        Refresh();
    }

    /// <summary>Whether the toolbar may close now; asks while a layout runs.</summary>
    public bool CanExit() => !Busy || _confirm("A layout is still running. Exit anyway?", true);

    // Runs a layout off the UI thread; its progress lines show as the status.
    private async Task<bool> RunAsync(Func<LayoutSettings, IProgress<string>, Task> work)
    {
        Busy = true;
        _log.Clear();
        Refresh();
        var settings = Settings;
        var progress = new Progress<string>(line =>
        {
            AddLog(line);
            SetStatus(line);
        });
        var ok = true;
        try
        {
            await Task.Run(() => work(settings, progress));
        }
        catch (Exception ex)
        {
            ok = false;
            AddLog($"ERROR: {ex.Message}");
            SetStatus(ex.Message, problem: true);
        }
        _running = await Task.Run(Find);
        Busy = false;
        Refresh();
        LayoutChanged?.Invoke(this, EventArgs.Empty);
        return ok;
    }

    private HashSet<string> Find() => [.. EuroScopeProcesses.Find(_base).Select(i => i.Name)];

    private void Refresh()
    {
        Chips.Clear();
        foreach (var (icao, state) in PendingChanges.Airports(_wanted, _running)) Chips.Add(new AirportChip(icao, state, this));
        var pending = PendingChanges.From(_wanted, _running, StartMain);
        HasPending = !Busy && pending.Any;
        ApplyText = Busy ? "Busy" : pending.Any ? "Apply" : "Re-layout";
        ApplyHint = pending.Describe() is { } changes ? $"Apply: {changes}" : "Move and re-frame all windows";
    }

    private void AddLog(string line)
    {
        _log.Add(line);
        Log = string.Join(Environment.NewLine, _log.TakeLast(25));
    }

    private void SetStatus(string text, bool problem = false)
    {
        Status = text;
        StatusIsProblem = problem;
        if (_log.Count == 0) Log = text;
    }
}
