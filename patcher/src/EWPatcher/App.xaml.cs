using System.Windows;
using EWPatcher.Core;

namespace EWPatcher;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (e.Args.Length == 0)
        {
            new MainWindow().Show();
            return;
        }

        // `--apply <patches> [--path <exe>]`: the elevated half of Apply, also usable from an elevated shell.
        if (ParseApply(e.Args) is { } request)
        {
            Shutdown((int)Applier.Run(request.Exe, request.Patches).Exit);
            return;
        }
        MessageBox.Show("Usage: EWPatcher.exe [--apply None|<patch>,<patch>... [--path <EuroScope.exe>]]\n\n"
            + "Patches: Borderless, Stereographic, HideableStatusLine (needs Borderless), LoadingNotification, FollowDrag (needs Stereographic).",
            AppInfo.Title, MessageBoxButton.OK, MessageBoxImage.Information);
        Shutdown((int)ApplyExit.Usage);
    }

    private static (string Exe, Patches Patches)? ParseApply(string[] args)
    {
        string? patches = null, exe = PatchFile.DefaultPath;
        for (var i = 0; i + 1 < args.Length; i += 2)
        {
            switch (args[i].ToLowerInvariant())
            {
                case "--apply": patches = args[i + 1]; break;
                case "--path": exe = args[i + 1]; break;
                default: return null;
            }
        }
        // Flags parse as a comma-separated list: "Borderless,Stereographic".
        return args.Length % 2 == 0 && Enum.TryParse<Patches>(patches, ignoreCase: true, out var p) && EuroScopeImage.IsValid(p) ? (exe, p) : null;
    }
}
