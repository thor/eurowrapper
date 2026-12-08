using System.Diagnostics;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;

namespace EWLayout.Core;

/// <summary>A file of a published release, with the SHA-256 GitHub computed when it was uploaded.</summary>
public sealed record ReleaseAsset(string Name, Uri Url, byte[] Sha256);

/// <summary>A published release of one of EuroWrapper's tools.</summary>
public sealed record Release(string Component, Version Version, Uri Page, IReadOnlyList<ReleaseAsset> Assets);

/// <summary>
/// Reads the repository's releases. release-please tags each "&lt;component&gt;-v&lt;version&gt;", and
/// GitHub's "latest release" is the newest of any tool, so the list is filtered by component.
/// </summary>
public static class Releases
{
    public const string Toolbar = "toolbar";
    public const string Patcher = "patcher";

    /// <summary>A toolbar release's files (the release workflow uploads them); they share one folder.</summary>
    public static readonly IReadOnlyList<string> ToolbarFiles = ["EWToolbar.exe", "EWLayout.exe", "EWPlugin.dll"];
    public const string PatcherFile = "EWPatcher.exe";

    /// <summary>The files a component's release must carry before it is offered.</summary>
    public static IReadOnlyList<string> FilesOf(string component) => component == Toolbar ? ToolbarFiles : [PatcherFile];

    /// <summary>
    /// The newest published release of the component in GitHub's list of releases that carries all
    /// its files, or null. release-please publishes a release before the workflow uploads its files,
    /// and a failed build leaves it without them.
    /// </summary>
    public static Release? Latest(string json, string component)
    {
        var files = FilesOf(component);
        using var document = JsonDocument.Parse(json);
        var prefix = component + "-v";
        Release? latest = null;
        foreach (var release in document.RootElement.EnumerateArray())
        {
            if (release.GetProperty("draft").GetBoolean() || release.GetProperty("prerelease").GetBoolean()) continue;
            var tag = release.GetProperty("tag_name").GetString() ?? "";
            if (!tag.StartsWith(prefix, StringComparison.Ordinal) || VersionOf(tag[prefix.Length..]) is not { } version) continue;
            if (latest is not null && latest.Version >= version) continue;
            ReleaseAsset[] assets = [.. Assets(release)];
            if (!files.All(f => assets.Any(a => a.Name == f))) continue;
            latest = new Release(component, version, new Uri(release.GetProperty("html_url").GetString()!), assets);
        }
        return latest;
    }

    /// <summary>The release when it is newer than the installed version, or when none is installed.</summary>
    public static Release? Newer(Release? latest, Version? installed) =>
        latest is not null && (installed is null || latest.Version > installed) ? latest : null;

    /// <summary>"1.2.3", or the "1.2.3+commit" the build stamps, as a three-part version; null otherwise.</summary>
    public static Version? VersionOf(string? text)
    {
        var core = text?.Split('+', '-')[0];
        return Version.TryParse(core, out var v) ? new Version(v.Major, v.Minor, Math.Max(v.Build, 0)) : null;
    }

    // An asset without a digest (uploaded before GitHub computed them) can't be checked, so it isn't offered.
    private static IEnumerable<ReleaseAsset> Assets(JsonElement release)
    {
        foreach (var asset in release.GetProperty("assets").EnumerateArray())
        {
            if (!asset.TryGetProperty("digest", out var digest) || digest.GetString() is not { } text
                || !text.StartsWith("sha256:", StringComparison.Ordinal)) continue;
            yield return new ReleaseAsset(asset.GetProperty("name").GetString()!,
                new Uri(asset.GetProperty("browser_download_url").GetString()!), Convert.FromHexString(text["sha256:".Length..]));
        }
    }
}

public sealed class UpdateException(string message) : Exception(message);

/// <summary>What the check found: each release newer than what is installed, or null.</summary>
public sealed record AvailableUpdates(Release? Toolbar, Release? Patcher, bool PatcherInstalled);

/// <summary>
/// Finds newer releases on GitHub and installs them over the files in one folder: the running
/// toolbar's, which also holds EWLayout.exe, the plug-in and, if the user keeps it there, EWPatcher.exe.
/// </summary>
public sealed class Updater(HttpClient http, string folder)
{
    /// <summary>Set to anything to skip the check at startup.</summary>
    public const string DisableVariable = "EW_NO_UPDATE_CHECK";

    private static readonly Uri ReleasesUrl = new("https://api.github.com/repos/thor/eurowrapper/releases?per_page=100");

    public static bool Disabled => !string.IsNullOrEmpty(Environment.GetEnvironmentVariable(DisableVariable));

    /// <summary>Whether an exception is one a check or an install can end with: the network, the files, or GitHub's answer.</summary>
    public static bool IsFailure(Exception ex) => ex is HttpRequestException or TaskCanceledException or IOException
        or UnauthorizedAccessException or UpdateException or JsonException or KeyNotFoundException or InvalidOperationException or FormatException;

    public static HttpClient CreateClient(string product, Version version)
    {
        var http = new HttpClient { Timeout = TimeSpan.FromMinutes(2) };
        // GitHub's API refuses requests without one.
        http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue(product, version.ToString()));
        return http;
    }

    public async Task<AvailableUpdates> CheckAsync(Version toolbar, CancellationToken cancel = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, ReleasesUrl);
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        using var response = await http.SendAsync(request, cancel);
        response.EnsureSuccessStatusCode();
        var json = await response.Content.ReadAsStringAsync(cancel);
        var patcher = InstalledVersion(Releases.PatcherFile);
        return new AvailableUpdates(
            Releases.Newer(Releases.Latest(json, Releases.Toolbar), toolbar),
            Releases.Newer(Releases.Latest(json, Releases.Patcher), patcher),
            patcher is not null);
    }

    /// <summary>The version of a file in the folder, or null when it is missing or carries none.</summary>
    public Version? InstalledVersion(string file)
    {
        var path = Path.Combine(folder, file);
        return File.Exists(path) ? Releases.VersionOf(FileVersionInfo.GetVersionInfo(path).ProductVersion) : null;
    }

    /// <summary>
    /// Downloads the release's files and checks each against its digest, and only then puts them
    /// all in place, so a failed download changes nothing and the files never mix versions.
    /// </summary>
    public async Task InstallAsync(Release release, IReadOnlyList<string> files, CancellationToken cancel = default)
    {
        var staged = new List<(string Staged, string Target)>();
        try
        {
            foreach (var name in files)
            {
                var asset = release.Assets.FirstOrDefault(a => a.Name == name)
                    ?? throw new UpdateException($"{release.Component} {release.Version} has no {name}.");
                var target = Path.Combine(folder, name);
                staged.Add((target + FileSwap.Staged, target));
                await DownloadAsync(asset, target + FileSwap.Staged, cancel);
            }
        }
        catch
        {
            foreach (var (file, _) in staged) FileSwap.TryDelete(file);
            throw;
        }

        var done = new List<(string Target, string? Aside)>();
        try
        {
            foreach (var (file, target) in staged) done.Add((target, FileSwap.PutInPlace(file, target)));
        }
        catch
        {
            foreach (var (target, aside) in done)
            {
                // A file this version added goes too, so the folder doesn't mix versions.
                if (aside is null) FileSwap.TryDelete(target);
                else FileSwap.Undo(target, aside);
            }
            foreach (var (file, _) in staged) FileSwap.TryDelete(file);
            throw;
        }
        foreach (var (_, aside) in done)
            if (aside is not null) FileSwap.TryDelete(aside);
    }

    private async Task DownloadAsync(ReleaseAsset asset, string path, CancellationToken cancel)
    {
        using var response = await http.GetAsync(asset.Url, HttpCompletionOption.ResponseHeadersRead, cancel);
        response.EnsureSuccessStatusCode();
        await using (var source = await response.Content.ReadAsStreamAsync(cancel))
        await using (var file = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
            await source.CopyToAsync(file, cancel);
        if (!Latin1.Hash(path).AsSpan().SequenceEqual(asset.Sha256))
            throw new UpdateException($"{asset.Name} doesn't match the release's checksum; nothing was changed.");
    }
}

/// <summary>
/// Replaces files that may be in use. Windows refuses to overwrite a running exe but lets it be
/// renamed, so the old file moves aside to "&lt;name&gt;.old" and is deleted once nothing holds it.
/// </summary>
public static class FileSwap
{
    public const string Staged = ".new", Aside = ".old";

    /// <summary>Moves the staged file over the target; returns where the old one went, or null if there was none.</summary>
    public static string? PutInPlace(string staged, string target)
    {
        string? aside = null;
        if (File.Exists(target))
        {
            aside = target + Aside;
            File.Move(target, aside, overwrite: true);
        }
        try
        {
            File.Move(staged, target);
        }
        catch
        {
            Undo(target, aside);
            throw;
        }
        return aside;
    }

    /// <summary>Puts the old file back.</summary>
    public static void Undo(string target, string? aside)
    {
        if (aside is not null && File.Exists(aside)) File.Move(aside, target, overwrite: true);
    }

    /// <summary>Deletes what earlier updates left of these files: old copies that were still running, and unfinished downloads.</summary>
    public static void CleanUp(string folder, IEnumerable<string> files)
    {
        foreach (var name in files)
        {
            TryDelete(Path.Combine(folder, name + Aside));
            TryDelete(Path.Combine(folder, name + Staged));
        }
    }

    public static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Still running: the next start deletes it.
        }
    }
}
