using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows;
using EWLayout.Core;

namespace EWToolbar;

/// <summary>
/// The EuroWrapper toolbar: a small always-on-top strip, docked above the main window, from which
/// the user picks the airports and applies the layout. Exiting it leaves the windows running.
/// Usage: EWToolbar.exe [--settings &lt;file&gt;]. At startup it checks GitHub for newer releases of
/// itself and EWPatcher, unless EW_NO_UPDATE_CHECK is set.
/// </summary>
public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var folder = AppContext.BaseDirectory;
        FileSwap.CleanUp(folder, [.. Releases.ToolbarFiles, Releases.PatcherFile]);
        // A build without a release version (none stamped) has nothing to compare.
        var version = Releases.VersionOf(typeof(App).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion);
        var updater = version is null || Updater.Disabled ? null : new Updater(Updater.CreateClient("EuroWrapper-toolbar", version), folder);

        ToolbarViewModel model;
        try
        {
            if (LoadSettings(SettingsFile(e.Args)) is not { } settings)
            {
                Shutdown(0);
                return;
            }
            var known = SectorFile.Airports(Planner.SectorPath(settings)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            model = new ToolbarViewModel(settings, new LayoutRunner(Monitors.WidestWorkArea), Confirm, known, updater);
        }
        catch (Exception ex) when (ex is LayoutException or IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(ex.Message, "EW toolbar", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
            return;
        }
        model.RestartRequested += (_, _) =>
        {
            // The new exe now has the running one's path; the old one, renamed aside, is deleted on the next start.
            var start = new ProcessStartInfo(Environment.ProcessPath!);
            foreach (var arg in e.Args) start.ArgumentList.Add(arg);
            try
            {
                Process.Start(start);
            }
            catch (System.ComponentModel.Win32Exception ex)
            {
                MessageBox.Show(Current.MainWindow, $"The update is in place, but the new toolbar didn't start: {ex.Message}\n\nStart EWToolbar.exe again.",
                    "EW toolbar", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            Shutdown(0);
        };
        new ToolbarWindow(model).Show();
        if (version is not null) _ = model.CheckForUpdatesAsync(version);
    }

    /// <summary>The settings; on the first run, once the user has chosen a profile, which is saved. Null if they cancel.</summary>
    private static LayoutSettings? LoadSettings(string? file)
    {
        while (true)
        {
            try
            {
                return LayoutSettings.Load(file);
            }
            catch (NoProfileException missing)
            {
                var dialog = new Microsoft.Win32.OpenFileDialog
                {
                    Title = "EuroWrapper: choose the EuroScope profile its windows start from",
                    Filter = "EuroScope profiles (*.prf)|*.prf",
                    InitialDirectory = Directory.Exists(LayoutSettings.EuroScopeData) ? LayoutSettings.EuroScopeData : null,
                };
                if (dialog.ShowDialog() != true) return null;
                try
                {
                    LayoutSettings.SaveProfile(missing.SettingsFile, dialog.FileName);
                }
                catch (LayoutException ex)
                {
                    MessageBox.Show(ex.Message, "EW toolbar", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
        }
    }

    private static string? SettingsFile(string[] args) =>
        args is ["--settings", var file] ? file
        : args.Length == 0 ? null
        : throw new LayoutException("Usage: EWToolbar.exe [--settings <file>]");

    private static bool Confirm(string question, bool warning) =>
        MessageBox.Show(Current.MainWindow, question, "EW toolbar", MessageBoxButton.OKCancel,
            warning ? MessageBoxImage.Warning : MessageBoxImage.Question) == MessageBoxResult.OK;
}
