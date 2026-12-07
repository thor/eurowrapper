using EWPatcher.Core;

namespace EWPatcher.Tests;

public sealed class PatchFileTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private string Exe => _temp.File("EuroScope.exe");
    private string Backup => PatchFile.BackupPath(Exe);

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void FirstPatchBacksUpTheOriginal()
    {
        var original = RealImage.Require();
        File.WriteAllBytes(Exe, original);

        Assert.Equal(WriteResult.WrittenWithBackup, PatchFile.Write(Exe, Patches.Borderless));
        Assert.Equal(ImageState.With(Patches.Borderless), PatchFile.Inspect(Exe));
        Assert.Equal(original, File.ReadAllBytes(Backup));
        Assert.Equal(["EuroScope.exe", "EuroScope.exe.orig"], Directory.GetFiles(_temp.Path).Select(Path.GetFileName).Order());
    }

    [Fact]
    public void LaterWritesKeepTheBackup()
    {
        var original = RealImage.Require();
        File.WriteAllBytes(Exe, EuroScopeImage.Apply(original, Patches.Borderless));

        Assert.Equal(WriteResult.Written, PatchFile.Write(Exe, Patches.None));
        Assert.Equal(original, File.ReadAllBytes(Exe));
        Assert.False(File.Exists(Backup));
    }

    [Fact]
    public void ExistingBackupIsNeverOverwritten()
    {
        File.WriteAllBytes(Exe, RealImage.Require());
        File.WriteAllText(Backup, "older backup");

        Assert.Equal(WriteResult.Written, PatchFile.Write(Exe, Patches.Borderless));
        Assert.Equal("older backup", File.ReadAllText(Backup));
    }

    [Fact]
    public void OtherFilesAreLeftAlone()
    {
        var bytes = new byte[PatchSites.OriginalSize];
        File.WriteAllBytes(Exe, bytes);

        Assert.Equal(WriteResult.NotEuroScope3232, PatchFile.Write(Exe, Patches.Borderless));
        Assert.Equal(bytes, File.ReadAllBytes(Exe));
        Assert.Single(Directory.GetFiles(_temp.Path));
    }
}
