using System.IO;
using System.Windows;
using System.Windows.Controls;
using EWPatcher.Core;
using Microsoft.Win32;

namespace EWPatcher;

public partial class MainWindow : Window
{
    private enum Severity { Success, Info, Warning, Error }

    private string _exe = PatchFile.DefaultPath;
    private ImageState? _state;
    private ImageState? _shownState;
    private string? _readError;
    private bool _euroScopeRunning;
    private bool _busy;
    private (Severity Severity, string Text)? _result;

    public MainWindow()
    {
        InitializeComponent();
        Title = AppInfo.Title;
        VersionText.Text = $"Version {AppInfo.Version}";
        BuildText.Text = string.Join(Environment.NewLine, new[]
        {
            AppInfo.Commit is { } commit ? $"Build {commit}" : null,
            "For EuroScope 3.2.3.2",
            AppInfo.Runtime,
        }.OfType<string>());
        PathBox.Text = _exe;
        if (Elevation.IsElevated) ShieldImage.Visibility = Visibility.Collapsed;
        else ShieldImage.Source = Elevation.ShieldIcon();
        // Re-reading on focus picks up EuroScope being closed, or the file changed elsewhere.
        Activated += (_, _) => Refresh();
    }

    private Patches Selected =>
        (BorderlessCheck.IsChecked == true ? Patches.Borderless : Patches.None)
        | (BorderlessCheck.IsChecked == true && StatusLineCheck.IsChecked == true ? Patches.HideableStatusLine : Patches.None)
        | (StereographicCheck.IsChecked == true ? Patches.Stereographic : Patches.None)
        | (StereographicCheck.IsChecked == true && FollowDragCheck.IsChecked == true ? Patches.FollowDrag : Patches.None)
        | (LoadingCheck.IsChecked == true ? Patches.LoadingNotification : Patches.None);

    private void Refresh()
    {
        if (_busy) return;
        _euroScopeRunning = EuroScopeProcess.IsRunning();
        try
        {
            _state = PatchFile.Inspect(_exe);
            _readError = null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _state = null;
            _readError = ex is FileNotFoundException or DirectoryNotFoundException ? "File not found." : ex.Message;
        }

        if (_state != _shownState)
        {
            _shownState = _state;
            // Show what a patched file has; offer Borderless on an unpatched or damaged one.
            var shown = _state is { Kind: ImageKind.EuroScope3232, Patches: not Patches.None } s ? s.Patches : Patches.Borderless;
            BorderlessCheck.IsChecked = shown.HasFlag(Patches.Borderless);
            StatusLineCheck.IsChecked = shown.HasFlag(Patches.HideableStatusLine);
            StereographicCheck.IsChecked = shown.HasFlag(Patches.Stereographic);
            FollowDragCheck.IsChecked = shown.HasFlag(Patches.FollowDrag);
            LoadingCheck.IsChecked = shown.HasFlag(Patches.LoadingNotification);
            // The header shows Stereographic; open the row when the file has the option it hides. Never close it on the user.
            if (shown.HasFlag(Patches.FollowDrag)) MapExpander.IsExpanded = true;
        }
        ShowState();
        ShowInfo();
        UpdateApply();
    }

    private void ShowState()
    {
        var (severity, text) = _state?.Kind switch
        {
            ImageKind.EuroScope3232 when _state.Value.Patches == Patches.None => (Severity.Info, "EuroScope 3.2.3.2 · not patched"),
            ImageKind.EuroScope3232 => (Severity.Success, $"EuroScope 3.2.3.2 · {Describe(_state.Value.Patches)}"),
            ImageKind.Modified => (Severity.Warning, "EuroScope 3.2.3.2 · patched differently. Apply to repair it."),
            ImageKind.Unsupported => (Severity.Error, "Not EuroScope 3.2.3.2. The patch only supports that version."),
            _ => (Severity.Error, _readError ?? "Can't read the file."),
        };
        SetSymbol(StateIcon, severity);
        StateText.Text = text;

        var backup = PatchFile.BackupPath(_exe);
        BackupText.Text = File.Exists(backup) ? $"Original kept as {Path.GetFileName(backup)}" : "";
        BackupText.Visibility = BackupText.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ShowInfo()
    {
        var info = _result
            ?? (_euroScopeRunning ? (Severity.Warning, "EuroScope is running. Close every EuroScope window to change the patch.") : null);
        InfoBar.Visibility = info is null ? Visibility.Collapsed : Visibility.Visible;
        if (info is not { } i) return;
        InfoText.Text = i.Text;
        SetSymbol(InfoIcon, i.Severity);
        InfoBar.SetResourceReference(Border.BackgroundProperty, i.Severity switch
        {
            Severity.Success => "SystemFillColorSuccessBackgroundBrush",
            Severity.Warning => "SystemFillColorCautionBackgroundBrush",
            Severity.Error => "SystemFillColorCriticalBackgroundBrush",
            _ => "SystemFillColorAttentionBackgroundBrush",
        });
    }

    private static void SetSymbol(TextBlock icon, Severity severity)
    {
        icon.Text = severity switch
        {
            Severity.Success => "",
            Severity.Warning => "",
            Severity.Error => "",
            _ => "",
        };
        icon.SetResourceReference(TextBlock.ForegroundProperty, severity switch
        {
            Severity.Success => "SystemFillColorSuccessBrush",
            Severity.Warning => "SystemFillColorCautionBrush",
            Severity.Error => "SystemFillColorCriticalBrush",
            _ => "SystemFillColorAttentionBrush",
        });
    }

    private void UpdateApply()
    {
        ApplyButton.IsEnabled = !_busy && !_euroScopeRunning
            && _state?.Kind is ImageKind.EuroScope3232 or ImageKind.Modified
            && ImageState.With(Selected) != _state;
        ApplyText.Text = _busy ? "Applying…" : "Apply";
    }

    private void Patch_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded) return;
        _result = null;
        ShowInfo();
        UpdateApply();
    }

    private void Info_Click(object sender, RoutedEventArgs e) => InfoPopup.IsOpen = !InfoPopup.IsOpen;

    private void Repository_Click(object sender, RoutedEventArgs e)
    {
        InfoPopup.IsOpen = false;
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(AppInfo.Repository) { UseShellExecute = true });
    }

    private void Browse_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Find EuroScope.exe",
            Filter = "EuroScope|EuroScope.exe|Programs|*.exe",
            FileName = Path.GetFileName(_exe),
        };
        if (Path.GetDirectoryName(_exe) is { } dir && Directory.Exists(dir)) dialog.InitialDirectory = dir;
        if (dialog.ShowDialog(this) != true) return;
        _exe = dialog.FileName;
        PathBox.Text = _exe;
        _result = null;
        Refresh();
    }

    private async void Apply_Click(object sender, RoutedEventArgs e)
    {
        var patches = Selected;
        _busy = true;
        UpdateApply();
        var (exit, detail) = Elevation.IsElevated
            ? await Task.Run(() => Applier.Run(_exe, patches))
            : await Applier.RunElevatedAsync(_exe, patches);
        _busy = false;
        _result = Describe(exit, detail, patches);
        Refresh();
    }

    private static string Describe(Patches patches) => string.Join(", ", new[]
    {
        patches.HasFlag(Patches.Borderless) ? "borderless window" : null,
        patches.HasFlag(Patches.HideableStatusLine) ? "hideable status line" : null,
        patches.HasFlag(Patches.Stereographic) ? "stereographic projection" : null,
        patches.HasFlag(Patches.FollowDrag) ? "centre follows while dragging" : null,
        patches.HasFlag(Patches.LoadingNotification) ? "loading notification" : null,
    }.OfType<string>());

    private static (Severity, string) Describe(ApplyExit exit, string? detail, Patches patches)
    {
        var done = patches == Patches.None
            ? "EuroScope.exe is the original again."
            : $"EuroScope.exe now has: {Describe(patches)}.";
        return exit switch
        {
            ApplyExit.Written => (Severity.Success, done),
            ApplyExit.WrittenWithBackup => (Severity.Success, $"{done} The original was saved as EuroScope.exe.orig."),
            ApplyExit.EuroScopeRunning => (Severity.Warning, "Nothing changed: close every EuroScope window first."),
            ApplyExit.NotEuroScope3232 => (Severity.Error, "Nothing changed: this isn't EuroScope 3.2.3.2."),
            ApplyExit.WriteFailed => (Severity.Error, $"Couldn't write EuroScope.exe. {detail ?? "It may be in use."}"),
            ApplyExit.Cancelled => (Severity.Info, "Nothing changed: Windows needs administrator approval to change EuroScope.exe."),
            _ => (Severity.Error, $"The elevated patcher stopped with code {(int)exit}."),
        };
    }
}
