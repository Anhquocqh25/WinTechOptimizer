using System.IO;
using System.Reflection;

namespace WinTechOptimizer.Services;

public static class VersionService
{
    private const string ChangelogResourceName = "WinTechOptimizer.CHANGELOG.md";

    public static string GetAppVersion()
    {
        var assembly = typeof(VersionService).Assembly;
        var infoAttr = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(infoAttr))
        {
            var plusIdx = infoAttr.IndexOf('+');
            return plusIdx > 0 ? infoAttr[..plusIdx] : infoAttr.Trim();
        }

        var ver = assembly.GetName().Version;
        return ver is not null ? $"{ver.Major}.{ver.Minor}.{ver.Build}" : "2.2.0";
    }

    public static string GetFileVersion()
    {
        var assembly = typeof(VersionService).Assembly;
        var fileAttr = assembly.GetCustomAttribute<AssemblyFileVersionAttribute>()?.Version;
        if (!string.IsNullOrWhiteSpace(fileAttr))
            return fileAttr.Trim();

        var ver = assembly.GetName().Version;
        return ver is not null ? ver.ToString() : "2.2.0.0";
    }

    public static string GetVersionDisplay() => $"v{GetAppVersion()}";

    public static string GetWindowTitle() =>
        $"WinTech Optimizer {GetVersionDisplay()} - Portable Technician Suite";

    public static string GetChangelogMarkdown()
    {
        var assembly = typeof(VersionService).Assembly;
        using var stream = assembly.GetManifestResourceStream(ChangelogResourceName);
        if (stream is null)
            return $"# WinTech Optimizer {GetVersionDisplay()}\n\nChangelog resource not found.";

        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
