using System.Diagnostics;
using EWPatcher.Core;

namespace EWPatcher.Tests;

/// <summary>
/// Runs the projection code of a patched copy in a 32-bit process: the plug-in's test program loads
/// the copy as an image and compares both functions with the plug-in's own projection, which frames
/// views in the same plane. Needs the plug-in's tests built (`mise run test:plugin`).
/// </summary>
public class StereographicCaveTests
{
    [Theory]
    [InlineData(Patches.Stereographic, "stereographic")]
    [InlineData(Patches.All, "stereographic")]
    [InlineData(Patches.Borderless, "flat")]
    [InlineData(Patches.None, "flat")]
    public async Task ProjectionMatchesThePlugin(Patches patches, string kind)
    {
        var original = RealImage.Require();
        var runner = PluginTests();
        Assert.SkipWhen(runner is null, "Needs plugin/bin/EWPluginTests.exe: run `mise run test:plugin` first.");

        using var temp = new TempFolder();
        var exe = temp.File("EuroScope.exe");
        File.WriteAllBytes(exe, EuroScopeImage.Apply(original, patches));

        var start = new ProcessStartInfo(runner!) { RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var arg in new[] { "--exe", exe, kind }) start.ArgumentList.Add(arg);
        using var process = Process.Start(start)!;
        var cancel = TestContext.Current.CancellationToken;
        var output = process.StandardOutput.ReadToEndAsync(cancel);
        var errors = process.StandardError.ReadToEndAsync(cancel);
        await process.WaitForExitAsync(cancel);

        Assert.True(process.ExitCode == 0, $"{await output}{await errors}");
    }

    private static string? PluginTests()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "plugin", "bin", "EWPluginTests.exe");
            if (File.Exists(candidate)) return candidate;
        }
        return null;
    }
}
