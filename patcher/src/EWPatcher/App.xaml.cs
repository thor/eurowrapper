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

        // `--apply <mode> [--path <exe>]`: the elevated half of Apply, also usable from an elevated shell.
        if (ParseApply(e.Args) is { } request)
        {
            Shutdown((int)Applier.Run(request.Exe, request.Mode).Exit);
            return;
        }
        MessageBox.Show("Usage: EWPatcher.exe [--apply Original|Borderless|Framed [--path <EuroScope.exe>]]",
            "EuroScope resize patch", MessageBoxButton.OK, MessageBoxImage.Information);
        Shutdown((int)ApplyExit.Usage);
    }

    private static (string Exe, PatchMode Mode)? ParseApply(string[] args)
    {
        string? mode = null, exe = PatchFile.DefaultPath;
        for (var i = 0; i + 1 < args.Length; i += 2)
        {
            switch (args[i].ToLowerInvariant())
            {
                case "--apply": mode = args[i + 1]; break;
                case "--path": exe = args[i + 1]; break;
                default: return null;
            }
        }
        return args.Length % 2 == 0 && Enum.TryParse<PatchMode>(mode, ignoreCase: true, out var m) ? (exe, m) : null;
    }
}
