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

    private PatchMode? SelectedMode =>
        BorderlessRadio.IsChecked == true ? PatchMode.Borderless
        : OriginalRadio.IsChecked == true ? PatchMode.Original
        : null;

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
            // Offer the patch on an unpatched or damaged file; on a patched one, Apply stays off until Original is picked.
            BorderlessRadio.IsChecked = true;
        }
        ShowState();
        ShowInfo();
        UpdateApply();
    }

    private void ShowState()
    {
        var (severity, text) = _state switch
        {
            ImageState.Original => (Severity.Info, "EuroScope 3.2.3.2 · not patched"),
            ImageState.Borderless => (Severity.Success, "EuroScope 3.2.3.2 · Borderless patch"),
            ImageState.Modified => (Severity.Warning, "EuroScope 3.2.3.2 · patched differently. Apply to repair it."),
            ImageState.Unsupported => (Severity.Error, "Not EuroScope 3.2.3.2. The patch only supports that version."),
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
            && _state is ImageState.Original or ImageState.Borderless or ImageState.Modified
            && SelectedMode is { } mode && EuroScopeImage.ToState(mode) != _state;
        ApplyText.Text = _busy ? "Applying…" : "Apply";
    }

    private void Mode_Checked(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded) return;
        _result = null;
        ShowInfo();
        UpdateApply();
    }

    private void Info_Click(object sender, RoutedEventArgs e) => InfoPopup.IsOpen = !InfoPopup.IsOpen;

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
        if (SelectedMode is not { } mode) return;
        _busy = true;
        UpdateApply();
        var (exit, detail) = Elevation.IsElevated
            ? await Task.Run(() => Applier.Run(_exe, mode))
            : await Applier.RunElevatedAsync(_exe, mode);
        _busy = false;
        _result = Describe(exit, detail, mode);
        Refresh();
    }

    private static (Severity, string) Describe(ApplyExit exit, string? detail, PatchMode mode)
    {
        var done = mode == PatchMode.Original ? "EuroScope.exe is the original again." : $"EuroScope.exe now has the {mode} patch.";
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
