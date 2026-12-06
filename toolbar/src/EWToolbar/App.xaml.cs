using System.IO;
using System.Windows;
using EWLayout.Core;

namespace EWToolbar;

/// <summary>
/// The EuroWrapper toolbar: a small always-on-top strip, docked above the main window, from which
/// the user picks the airports and applies the layout. Exiting it leaves the windows running.
/// Usage: EWToolbar.exe [--settings &lt;file&gt;].
/// </summary>
public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ToolbarViewModel model;
        try
        {
            var settings = LayoutSettings.Load(SettingsFile(e.Args));
            var known = SectorFile.Airports(Planner.SectorPath(settings)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var instances = new EuroScopeProcesses();
            model = new ToolbarViewModel(settings, new LayoutRunner(instances, Monitors.WidestWorkArea), instances, new MessageBoxConfirm(), known);
        }
        catch (Exception ex) when (ex is LayoutException or IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(ex.Message, "EW toolbar", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
            return;
        }
        new ToolbarWindow(model).Show();
    }

    private static string? SettingsFile(string[] args) =>
        args is ["--settings", var file] ? file
        : args.Length == 0 ? null
        : throw new LayoutException("Usage: EWToolbar.exe [--settings <file>]");

    private sealed class MessageBoxConfirm : IConfirm
    {
        public bool Ask(string question, bool warning) =>
            MessageBox.Show(Current.MainWindow, question, "EW toolbar", MessageBoxButton.OKCancel,
                warning ? MessageBoxImage.Warning : MessageBoxImage.Question) == MessageBoxResult.OK;
    }
}
