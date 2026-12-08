using System.Diagnostics;

namespace EWPatcher.Core;

public enum WriteResult
{
    Written,
    WrittenWithBackup,
    NotEuroScope3232,
}

public static class PatchFile
{
    public const string DefaultPath = @"C:\Program Files (x86)\EuroScope\EuroScope.exe";

    // The name the PowerShell patcher used, so backups it made are recognised.
    public static string BackupPath(string exe) => exe + ".orig";

    public static ImageState Inspect(string exe) => EuroScopeImage.Detect(File.ReadAllBytes(exe));

    /// <summary>
    /// Puts exactly <paramref name="patches"/> in <paramref name="exe"/>, from whatever state it is in. The first
    /// time it meets an unpatched file it copies it to <see cref="BackupPath"/>.
    /// </summary>
    public static WriteResult Write(string exe, Patches patches)
    {
        var file = File.ReadAllBytes(exe);
        if (EuroScopeImage.ToOriginal(file) is not { } original) return WriteResult.NotEuroScope3232;

        var backup = BackupPath(exe);
        var backedUp = EuroScopeImage.IsOriginal(file) && !File.Exists(backup);
        if (backedUp) File.Copy(exe, backup);

        // Write beside the target and swap, so a failure never leaves a half-written EuroScope.exe.
        var temp = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(exe))!, $"EW {Path.GetFileName(exe)}.tmp");
        File.WriteAllBytes(temp, EuroScopeImage.Apply(original, patches));
        try
        {
            File.Replace(temp, exe, destinationBackupFileName: null);
        }
        catch
        {
            File.Delete(temp);
            throw;
        }
        return backedUp ? WriteResult.WrittenWithBackup : WriteResult.Written;
    }
}

public static class EuroScopeProcess
{
    // Windows lets a running exe be renamed, so File.Replace would succeed under a live EuroScope;
    // refuse instead, like the PowerShell patcher did.
    public static bool IsRunning()
    {
        var processes = Process.GetProcessesByName("EuroScope");
        foreach (var p in processes) p.Dispose();
        return processes.Length > 0;
    }
}
