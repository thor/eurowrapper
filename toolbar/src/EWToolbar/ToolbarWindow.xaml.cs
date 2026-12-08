using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using EWLayout.Core;
using Rect = EWLayout.Core.Rect;

namespace EWToolbar;

/// <summary>
/// Places the toolbar: docked, it sits centred on the strip above the main window and follows
/// it (Fill moves the main window with the set of airports); dragged, it stays where it was put.
/// Positions are physical pixels, like the layout's, so they go through Win32 rather than WPF's
/// device-independent Left and Top.
/// </summary>
public partial class ToolbarWindow : Window
{
    private readonly ToolbarViewModel _model;
    private readonly StateStore _state;
    private readonly DispatcherTimer _poll = new() { Interval = TimeSpan.FromSeconds(3) };
    private bool _docked;
    private Point? _pressedAt;

    public ToolbarWindow(ToolbarViewModel model)
    {
        InitializeComponent();
        DataContext = _model = model;
        _state = new StateStore(model.Settings.DataFolder);
        model.ExitRequested += (_, _) => Close();
        model.LayoutChanged += (_, _) => DockIfDocked();
        model.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ToolbarViewModel.Expanded) && model.Expanded) IcaoBox.Focus();
        };
        SizeChanged += (_, _) => DockIfDocked();
        Loaded += (_, _) => DockIfDocked();
        _poll.Tick += async (_, _) => await model.PollAsync();
        _poll.Start();
    }

    private nint Handle => new WindowInteropHelper(this).Handle;

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var corner = DwmRound;
        _ = DwmSetWindowAttribute(Handle, DwmWindowCornerPreference, ref corner, sizeof(int));

        var state = _state.Load();
        _docked = state.ToolbarX is not { } x || state.ToolbarY is not { } y || !Monitors.IsOnScreen(x, y);
        if (_docked) Dock();
        else WindowBounds.MoveTo(Handle, state.ToolbarX!.Value, state.ToolbarY!.Value);
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        e.Cancel = !_model.CanExit();
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        _poll.Stop();
        base.OnClosed(e);
    }

    private void DockIfDocked()
    {
        if (_docked && IsLoaded) Dock();
    }

    // Above the main window as last laid out, else where it would go.
    private void Dock()
    {
        var state = _state.Load();
        var strip = state is { StripX: { } x, StripY: { } y, StripW: { } w }
            ? new Rect(x, y, w, 0)
            : ScreenLayout.For(Monitors.WidestWorkArea(), _model.Settings).Strip;
        var width = WindowBounds.Of(Handle).W;
        WindowBounds.MoveTo(Handle, strip.X + (strip.W - width) / 2, strip.Y);
    }

    private void Dock_Click(object sender, RoutedEventArgs e)
    {
        _docked = true;
        _state.Update(s => s with { ToolbarX = null, ToolbarY = null });
        Dock();
    }

    private void Exit_Click(object sender, RoutedEventArgs e) => Close();

    private void Repository_Click(object sender, RoutedEventArgs e) =>
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://github.com/thor/eurowrapper") { UseShellExecute = true });

    private void Grip_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _pressedAt = e.GetPosition(Grip);
        Grip.CaptureMouse();
    }

    private void Grip_MouseMove(object sender, MouseEventArgs e)
    {
        if (_pressedAt is not { } from || e.LeftButton != MouseButtonState.Pressed) return;
        var moved = e.GetPosition(Grip) - from;
        if (Math.Abs(moved.X) < SystemParameters.MinimumHorizontalDragDistance
            && Math.Abs(moved.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        _pressedAt = null;
        Grip.ReleaseMouseCapture();
        var before = WindowBounds.Of(Handle);
        DragMove();
        var after = WindowBounds.Of(Handle);
        if (after == before) return;
        _docked = false;
        _state.Update(s => s with { ToolbarX = after.X, ToolbarY = after.Y });
    }

    private void Grip_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        Grip.ReleaseMouseCapture();
        if (_pressedAt is null) return;
        _pressedAt = null;
        _model.Expanded = !_model.Expanded;
    }

    private void IcaoBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        _model.IcaoText = "";
        e.Handled = true;
    }

    private const int DwmWindowCornerPreference = 33, DwmRound = 2;

    // Windows 11 rounds the corners of a window without a title bar only when asked.
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);
}
