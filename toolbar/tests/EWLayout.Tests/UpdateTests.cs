using System.Net;
using System.Security.Cryptography;
using System.Text;
using EWLayout.Core;

namespace EWLayout.Tests;

public sealed class UpdateTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("EWUpdateTests-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static string Digest(string content) => "sha256:" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(content)));

    private static string Asset(string name, string? content) => $$"""
        { "name": "{{name}}", "browser_download_url": "https://example.test/{{name}}"{{(content is null ? "" : $", \"digest\": \"{Digest(content)}\"")}} }
        """;

    private static string ReleaseJson(string tag, bool draft = false, bool prerelease = false, params string[] assets) => $$"""
        { "tag_name": "{{tag}}", "draft": {{(draft ? "true" : "false")}}, "prerelease": {{(prerelease ? "true" : "false")}},
          "html_url": "https://github.com/thor/eurowrapper/releases/tag/{{tag}}", "assets": [{{string.Join(",", assets)}}] }
        """;

    // Newest first, as GitHub lists them, but not in version order.
    private static readonly string List = "[" + string.Join(",",
        ReleaseJson("toolbar-v0.4.0", draft: true),
        ReleaseJson("toolbar-v0.3.1", prerelease: true),
        ReleaseJson("patcher-v0.9.0", assets: [Asset("EWPatcher.exe", "patcher")]),
        // Published, but its files not (all) uploaded yet.
        ReleaseJson("toolbar-v0.2.12", assets: [Asset("EWToolbar.exe", "newer toolbar")]),
        ReleaseJson("toolbar-v0.2.11"),
        ReleaseJson("toolbar-v0.2.10", assets: [Asset("EWToolbar.exe", "new toolbar"), Asset("EWLayout.exe", "layout"),
            Asset("EWPlugin.dll", "plugin"), Asset("Old.exe", null)]),
        ReleaseJson("patcher-v0.10.0"),
        ReleaseJson("toolbar-v0.2.9"),
        ReleaseJson("toolbar-vnext"),
        ReleaseJson("plugin-v5.0.0")) + "]";

    [Fact]
    public void LatestIsTheComponentsHighestPublishedVersion()
    {
        var toolbar = Releases.Latest(List, Releases.Toolbar)!;
        Assert.Equal(new Version(0, 2, 10), toolbar.Version);
        Assert.Equal("https://github.com/thor/eurowrapper/releases/tag/toolbar-v0.2.10", toolbar.Page.ToString());
        // Without a digest a file can't be checked, so it isn't offered.
        Assert.Equal(Releases.ToolbarFiles, toolbar.Assets.Select(a => a.Name));
        var asset = toolbar.Assets[0];
        Assert.Equal(("EWToolbar.exe", "https://example.test/EWToolbar.exe"), (asset.Name, asset.Url.ToString()));
        Assert.Equal(SHA256.HashData("new toolbar"u8), asset.Sha256);

        Assert.Equal(new Version(0, 9, 0), Releases.Latest(List, Releases.Patcher)!.Version);
        Assert.Null(Releases.Latest("[]", Releases.Toolbar));
    }

    [Theory]
    [InlineData("0.2.0+1a2b3c", "0.2.0")]
    [InlineData("1.4", "1.4.0")]
    [InlineData("0.3.0-rc.1", "0.3.0")]
    [InlineData("next", null)]
    [InlineData(null, null)]
    public void ReadsBuildVersions(string? text, string? expected) =>
        Assert.Equal(expected is null ? null : Version.Parse(expected), Releases.VersionOf(text));

    [Fact]
    public void OffersOnlyNewerReleases()
    {
        var latest = Releases.Latest(List, Releases.Toolbar);
        Assert.Same(latest, Releases.Newer(latest, new Version(0, 2, 9)));
        Assert.Same(latest, Releases.Newer(latest, null));
        Assert.Null(Releases.Newer(latest, new Version(0, 2, 10)));
        Assert.Null(Releases.Newer(null, null));
    }

    [Fact]
    public void ReplacesAFileThatIsRunning()
    {
        var target = Write("EWToolbar.exe", "old");
        var staged = Write("EWToolbar.exe.new", "new");
        // A running exe allows renaming, not overwriting, much like a handle shared for deletion only.
        using (new FileStream(target, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
        {
            var aside = FileSwap.PutInPlace(staged, target);
            Assert.Equal(target + FileSwap.Aside, aside);
            Assert.Equal("new", File.ReadAllText(target));
            Assert.False(File.Exists(staged));

            FileSwap.Undo(target, aside);
            Assert.Equal("old", File.ReadAllText(target));
        }
    }

    [Fact]
    public void CleanUpDeletesOnlyLeftoversOfTheNamedFiles()
    {
        var old = Write("EWToolbar.exe.old", "");
        var unfinished = Write("EWPlugin.dll.new", "");
        var other = Write("Mine.exe.old", "");

        FileSwap.CleanUp(_dir, Releases.ToolbarFiles);

        Assert.False(File.Exists(old));
        Assert.False(File.Exists(unfinished));
        Assert.True(File.Exists(other));
    }

    [Fact]
    public async Task InstallsEveryFileOrNone()
    {
        var files = new[] { "EWToolbar.exe", "EWPlugin.dll" };
        foreach (var f in files) Write(f, "old " + f);
        var served = new Dictionary<string, string> { ["EWToolbar.exe"] = "new toolbar", ["EWPlugin.dll"] = "tampered" };
        using var http = new HttpClient(new Serve(served));
        var updater = new Updater(http, _dir);
        var release = Releases.Latest("[" + ReleaseJson("toolbar-v1.0.0", assets: [Asset("EWToolbar.exe", "new toolbar"), Asset("EWLayout.exe", "new layout"),
            Asset("EWPlugin.dll", "new plugin")]) + "]", Releases.Toolbar)!;

        await Assert.ThrowsAsync<UpdateException>(() => updater.InstallAsync(release, files, TestContext.Current.CancellationToken));
        Assert.Equal(["old EWToolbar.exe", "old EWPlugin.dll"], files.Select(f => File.ReadAllText(Path.Combine(_dir, f))));
        Assert.Equal(files.Order(), Directory.GetFiles(_dir).Select(Path.GetFileName).Order());

        served["EWPlugin.dll"] = "new plugin";
        await updater.InstallAsync(release, files, TestContext.Current.CancellationToken);
        Assert.Equal(["new toolbar", "new plugin"], files.Select(f => File.ReadAllText(Path.Combine(_dir, f))));
        Assert.Equal(files.Order(), Directory.GetFiles(_dir).Select(Path.GetFileName).Order());

        await Assert.ThrowsAsync<UpdateException>(() => updater.InstallAsync(release, ["EWPatcher.exe"], TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task AFailedSwapRestoresTheOldFilesAndRemovesNewOnes()
    {
        Write("EWToolbar.exe", "old toolbar");
        var plugin = Write("EWPlugin.dll", "old plugin");
        var served = new Dictionary<string, string> { ["EWToolbar.exe"] = "new toolbar", ["EWLayout.exe"] = "new layout", ["EWPlugin.dll"] = "new plugin" };
        using var http = new HttpClient(new Serve(served));
        var release = Releases.Latest("[" + ReleaseJson("toolbar-v1.0.0", assets: [.. served.Select(f => Asset(f.Key, f.Value))]) + "]", Releases.Toolbar)!;

        // Held without delete sharing, the plug-in can't be renamed aside, after the others are in place.
        using (new FileStream(plugin, FileMode.Open, FileAccess.Read, FileShare.Read))
            await Assert.ThrowsAnyAsync<IOException>(() => new Updater(http, _dir).InstallAsync(release, Releases.ToolbarFiles, TestContext.Current.CancellationToken));

        Assert.Equal(("old toolbar", "old plugin"), (File.ReadAllText(Path.Combine(_dir, "EWToolbar.exe")), File.ReadAllText(plugin)));
        Assert.Equal(["EWPlugin.dll", "EWToolbar.exe"], Directory.GetFiles(_dir).Select(Path.GetFileName).Order());
    }

    private string Write(string name, string content)
    {
        var path = Path.Combine(_dir, name);
        File.WriteAllText(path, content);
        return path;
    }

    private sealed class Serve(Dictionary<string, string> files) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(files.TryGetValue(request.RequestUri!.Segments[^1], out var content)
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(content) }
                : new HttpResponseMessage(HttpStatusCode.NotFound));
    }
}
