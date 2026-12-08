using System.Reflection;
using System.Runtime.InteropServices;

namespace EWPatcher;

internal static class AppInfo
{
    public const string Name = "EuroWrapper Patcher";
    public const string Repository = "https://github.com/thor/eurowrapper";

    // The SDK appends "+<commit>" to the informational version when it builds from a git checkout.
    private static readonly string Informational =
        typeof(AppInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";

    /// <summary>The release-please version from patcher/version.txt.</summary>
    public static string Version { get; } = Informational.Split('+')[0];

    public static string? Commit { get; } =
        Informational.Split('+') is [_, var sha, ..] && sha.Length > 0 ? sha[..Math.Min(sha.Length, 7)] : null;

    public static string Runtime => RuntimeInformation.FrameworkDescription;

    public static string Title => $"{Name} v{Version}";
}
