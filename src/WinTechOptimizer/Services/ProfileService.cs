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
        var dir = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrWhiteSpace(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(filePath, JsonSerializer.Serialize(profile, JsonOpts));
    }

    public static ConfigProfile? ImportProfile(string filePath)
    {
        if (!File.Exists(filePath)) return null;
        try
        {
            var json = File.ReadAllText(filePath);
            return JsonSerializer.Deserialize<ConfigProfile>(json);
        }
        catch (JsonException)
        {
            return null;
        }
        catch (IOException)
        {
            return null;
        }
    }

    public static string ResolveCustomPresetsFilePath(string? customPresetsPath = null)
    {
        if (!string.IsNullOrWhiteSpace(customPresetsPath))
        {
            if (customPresetsPath.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                return customPresetsPath;

            return Path.Combine(customPresetsPath, "custom_presets.json");
        }

        var baseDir = SystemCommandHelper.Environment.GetAppBaseDirectory();
        if (string.IsNullOrWhiteSpace(baseDir))
            baseDir = AppContext.BaseDirectory;

        return Path.Combine(baseDir, "Presets", "custom_presets.json");
    }

    public static List<CustomPreset> LoadCustomPresets(string? customPresetsPath = null)
    {
        var filePath = ResolveCustomPresetsFilePath(customPresetsPath);
        if (!File.Exists(filePath))
            return [];

        try
        {
            var json = File.ReadAllText(filePath);
            var items = JsonSerializer.Deserialize<List<CustomPreset>>(json);
            return items ?? [];
        }
        catch
        {
            return [];
        }
    }

    public static CustomPreset SaveCustomPreset(
        string name,
        IEnumerable<string> tweakIds,
        string? existingId = null,
        string? customPresetsPath = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var filePath = ResolveCustomPresetsFilePath(customPresetsPath);
        var presets = LoadCustomPresets(filePath);
        var normalizedIds = tweakIds.Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var now = DateTime.UtcNow;

        CustomPreset? target = null;
        if (!string.IsNullOrWhiteSpace(existingId))
        {
            target = presets.FirstOrDefault(p => string.Equals(p.Id, existingId, StringComparison.OrdinalIgnoreCase));
        }

        if (target is null)
        {
            target = new CustomPreset
            {
                Id = string.IsNullOrWhiteSpace(existingId) ? Guid.NewGuid().ToString("N") : existingId,
                Name = name.Trim(),
                TweakIds = normalizedIds,
                CreatedAtUtc = now,
                UpdatedAtUtc = now
            };
            presets.Add(target);
        }
        else
        {
            target.Name = name.Trim();
            target.TweakIds = normalizedIds;
            target.UpdatedAtUtc = now;
        }

        PersistCustomPresets(filePath, presets);
        return target;
    }

    public static bool DeleteCustomPreset(string id, string? customPresetsPath = null)
    {
        if (string.IsNullOrWhiteSpace(id)) return false;

        var filePath = ResolveCustomPresetsFilePath(customPresetsPath);
        var presets = LoadCustomPresets(filePath);
        int removed = presets.RemoveAll(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));
        if (removed == 0) return false;

        PersistCustomPresets(filePath, presets);
        return true;
    }

    private static void PersistCustomPresets(string filePath, List<CustomPreset> presets)
    {
        var dir = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrWhiteSpace(dir))
            Directory.CreateDirectory(dir);
        File.WriteAllText(filePath, JsonSerializer.Serialize(presets, JsonOpts));
    }

    public static int RunCliSilent(string profilePath) =>
        RunCliSilent(profilePath, null, null, null, null, null);

    public static int RunCliSilent(
        string profilePath,
        IBackupService? backupService = null,
        ISystemEnvironment? environment = null,
        ICommandRunner? commandRunner = null,
        IRegistryAccessor? registry = null,
        Action<string>? log = null)
    {
        var profile = ImportProfile(profilePath);
        if (profile is null) return 2;

        var prevEnv = SystemCommandHelper.Environment;
        var prevRunner = SystemCommandHelper.CommandRunner;
        var prevReg = SystemCommandHelper.Registry;
        var prevBackup = SystemCommandHelper.Backup;

        if (environment is not null) SystemCommandHelper.Environment = environment;
        if (commandRunner is not null) SystemCommandHelper.CommandRunner = commandRunner;
        if (registry is not null) SystemCommandHelper.Registry = registry;

        var env = environment ?? SystemCommandHelper.Environment;
        var runner = commandRunner ?? SystemCommandHelper.CommandRunner;
        var backup = backupService ?? SystemCommandHelper.Backup ?? BackupService.Instance;
        SystemCommandHelper.Backup = backup;

        try
        {
            var caps = env.GetSystemCapabilities();
            var running = env.GetRunningProcessNames();
            var catalog = TweakCatalogService.BuildCatalog();
            FeatureCompatibilityService.RefreshCatalogCompatibility(catalog, caps, running);

            var session = backup.CreateSession("Cli");
            var execCtx = new TweakExecutionContext();
            bool hasErrors = false;

            foreach (var tweak in catalog.Where(t => profile.EnabledTweakIds.Contains(t.Id, StringComparer.OrdinalIgnoreCase)))
            {
                if (tweak.Compatibility.Status == CompatibilityStatus.Unsupported)
                {
                    tweak.LastStatus = ExecutionStatus.Skipped;
                    tweak.StatusMessage = tweak.Compatibility.DisplayReason;
                    log?.Invoke($"[SKIPPED] {tweak.Id}: {tweak.Compatibility.DisplayReason}");
                    continue;
                }

                try
                {
                    if (tweak.BackupTargets.Count > 0)
                        backup.CapturePreChangeSnapshot(session, tweak.Id, tweak.BackupTargets);

                    OperationResult res;
                    if (tweak.ApplyWithResult is not null)
                    {
                        res = tweak.ApplyWithResult(execCtx);
                    }
                    else
                    {
                        tweak.ApplyAction();
                        tweak.RefreshState();
                        res = new OperationResult(
                            tweak.IsApplied
                                ? (tweak.RequiresReboot ? ExecutionStatus.RebootRequired : ExecutionStatus.Success)
                                : ExecutionStatus.Failed,
                            tweak.IsApplied ? "Applied." : "Post-action verification failed.");
                    }

                    tweak.LastStatus = res.Status;
                    tweak.StatusMessage = res.Message;
                    tweak.RefreshState();

                    if (!res.IsSuccessOrReboot && res.Status != ExecutionStatus.Skipped)
                    {
                        hasErrors = true;
                        log?.Invoke($"[FAILED] {tweak.Id}: {res.Message}");
                    }
                    else
                    {
                        log?.Invoke($"[{res.Status.ToString().ToUpperInvariant()}] {tweak.Id}: {res.Message}");
                    }
                }
                catch (Exception ex)
                {
                    hasErrors = true;
                    tweak.LastStatus = ExecutionStatus.Failed;
                    tweak.StatusMessage = ex.Message;
                    log?.Invoke($"[ERROR] {tweak.Id}: {ex.Message}");
                }
            }

            backup.SaveSession(session);

            var installer = new InstallerService(runner, env);
            var allApps = installer.ScanLocal()
                .Concat(InstallerService.BuildOnlineCatalog())
                .ToList();

            foreach (var app in allApps.Where(a => profile.SelectedAppIds.Contains(a.Id, StringComparer.OrdinalIgnoreCase)))
            {
                try
                {
                    var res = installer.InstallItemInternalAsync(app, unattendedCliMode: true)
                        .GetAwaiter()
                        .GetResult();

                    if (res.Status == ExecutionStatus.Failed)
                    {
                        hasErrors = true;
                        log?.Invoke($"[APP FAILED] {app.Name}: {res.Message}");
                    }
                    else
                    {
                        log?.Invoke($"[APP {res.Status.ToString().ToUpperInvariant()}] {app.Name}: {res.Message}");
                    }
                }
                catch (Exception ex)
                {
                    hasErrors = true;
                    log?.Invoke($"[APP ERROR] {app.Name}: {ex.Message}");
                }
            }

            return hasErrors ? 1 : 0;
        }
        finally
        {
            SystemCommandHelper.Environment = prevEnv;
            SystemCommandHelper.CommandRunner = prevRunner;
            SystemCommandHelper.Registry = prevReg;
            SystemCommandHelper.Backup = prevBackup;
        }
    }
}
