using System.IO;
using System.Text.Json;
using WinTechOptimizer.Models;

namespace WinTechOptimizer.Services;

public static class ProfileService
{
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };

    public static void ExportProfile(string filePath, string profileName, IEnumerable<TweakItem> tweaks, IEnumerable<AppInstallItem> apps)
    {
        var profile = new ConfigProfile
        {
            ProfileName = profileName,
            ExportedAt = DateTime.UtcNow,
            EnabledTweakIds = tweaks.Where(t => t.IsSelected).Select(t => t.Id).ToList(),
            SelectedAppIds = apps.Where(a => a.IsSelected).Select(a => a.Id).ToList()
        };
        File.WriteAllText(filePath, JsonSerializer.Serialize(profile, JsonOpts));
    }

    public static ConfigProfile? ImportProfile(string filePath)
    {
        if (!File.Exists(filePath)) return null;
        var json = File.ReadAllText(filePath);
        return JsonSerializer.Deserialize<ConfigProfile>(json);
    }

    public static int RunCliSilent(string profilePath)
    {
        var profile = ImportProfile(profilePath);
        if (profile is null) return 2;

        BackupService.CreateBackupBeforeOptimize();

        var catalog = TweakCatalogService.BuildCatalog();
        foreach (var tweak in catalog.Where(t => profile.EnabledTweakIds.Contains(t.Id)))
        {
            try { tweak.ApplyAction(); } catch { }
        }

        var allApps = InstallerService.ScanLocalFolder()
            .Concat(InstallerService.BuildOnlineCatalog())
            .ToList();

        foreach (var app in allApps.Where(a => profile.SelectedAppIds.Contains(a.Id)))
        {
            try { InstallerService.InstallItem(app); } catch { }
        }

        return 0;
    }
}
