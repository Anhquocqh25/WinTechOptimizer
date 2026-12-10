using System.IO;
using Microsoft.Win32;
using WinTechOptimizer.Models;

namespace WinTechOptimizer.Services;

public sealed class StartupManagerService
{
    private const string StartupApprovedRun64 = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    private const string StartupApprovedRun32 = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run32";
    private const string DisabledSuffix = ".disabled";

    private readonly IRegistryAccessor _registry;
    private readonly ISystemEnvironment _env;

    public StartupManagerService()
        : this(null, null)
    {
    }

    public StartupManagerService(IRegistryAccessor? registry = null, ISystemEnvironment? environment = null)
    {
        _registry = registry ?? SystemCommandHelper.Registry;
        _env = environment ?? SystemCommandHelper.Environment;
    }

    public static List<StartupEntryItem> ScanStartupEntries() =>
        new StartupManagerService().Scan();

    public static OperationResult SetEnabled(StartupEntryItem item, bool enable) =>
        new StartupManagerService().ToggleEnabled(item, enable);

    public static void DeleteEntry(StartupEntryItem item) =>
        new StartupManagerService().Delete(item);

    public List<StartupEntryItem> Scan()
    {
        var list = new List<StartupEntryItem>();

        ScanRegistryRun(
            list,
            RegistryHive.CurrentUser,
            RegistryView.Registry64,
            @"Software\Microsoft\Windows\CurrentVersion\Run",
            StartupApprovedRun64,
            "HKCU Run");

        ScanRegistryRun(
            list,
            RegistryHive.LocalMachine,
            RegistryView.Registry64,
            @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run",
            StartupApprovedRun64,
            "HKLM Run");

        ScanRegistryRun(
            list,
            RegistryHive.LocalMachine,
            RegistryView.Registry32,
            @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run",
            StartupApprovedRun32,
            "HKLM (32-bit) Run");

        ScanStartupFolder(list, _env.GetStartupFolder(allUsers: false), "User Startup Folder");
        ScanStartupFolder(list, _env.GetStartupFolder(allUsers: true), "All Users Startup Folder");

        return list;
    }

    private void ScanRegistryRun(
        List<StartupEntryItem> list,
        RegistryHive hive,
        RegistryView view,
        string subKey,
        string startupApprovedSubKey,
        string label)
    {
        try
        {
            var valueNames = _registry.GetValueNames(hive, view, subKey);
            foreach (var name in valueNames)
            {
                if (string.IsNullOrWhiteSpace(name)) continue;
                var cmd = _registry.ReadValue(hive, view, subKey, name)?.Value?.ToString() ?? string.Empty;
                var enabled = IsStartupApprovedEnabled(hive, view, startupApprovedSubKey, name);

                list.Add(new StartupEntryItem
                {
                    Name = name,
                    Command = cmd,
                    Location = label,
                    Hive = hive,
                    SubKey = subKey,
                    RegistryView = view,
                    StartupApprovedSubKey = startupApprovedSubKey,
                    IsEnabled = enabled
                });
            }
        }
        catch
        {
            // Ignore inaccessible hives/keys
        }
    }

    private bool IsStartupApprovedEnabled(
        RegistryHive hive,
        RegistryView runView,
        string startupApprovedSubKey,
        string entryName)
    {
        try
        {
            RegistryValueSnapshot? snap;
            if (runView == RegistryView.Registry32 && hive == RegistryHive.LocalMachine)
            {
                // 32-bit HKLM Run approval is stored under 64-bit StartupApproved\Run32,
                // with fallback to 32-bit StartupApproved\Run.
                snap = _registry.ReadValue(hive, RegistryView.Registry64, startupApprovedSubKey, entryName)
                       ?? _registry.ReadValue(hive, RegistryView.Registry32, StartupApprovedRun64, entryName);
            }
            else
            {
                snap = _registry.ReadValue(hive, runView, startupApprovedSubKey, entryName);
            }

            if (snap is { Exists: true, Value: byte[] bytes } && bytes.Length > 0)
                return (bytes[0] & 0x01) == 0; // 0x02/0x06 = enabled, 0x03/0x07 = disabled
        }
        catch
        {
            // Default to enabled when StartupApproved entry doesn't exist
        }

        return true;
    }

    private static void ScanStartupFolder(List<StartupEntryItem> list, string folder, string label)
    {
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder)) return;

        try
        {
            foreach (var file in Directory.EnumerateFiles(folder))
            {
                var fileName = Path.GetFileName(file);
                if (fileName.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;

                bool isDisabled = file.EndsWith(DisabledSuffix, StringComparison.OrdinalIgnoreCase);
                var cleanFileName = isDisabled ? file[..^DisabledSuffix.Length] : file;

                list.Add(new StartupEntryItem
                {
                    Name = Path.GetFileNameWithoutExtension(cleanFileName),
                    Command = file,
                    Location = label,
                    FilePath = file,
                    IsEnabled = !isDisabled
                });
            }
        }
        catch
        {
            // Ignore inaccessible startup folders
        }
    }

    public OperationResult ToggleEnabled(StartupEntryItem item, bool enable)
    {
        if (item.Hive.HasValue)
        {
            var approvedSubKey = string.IsNullOrWhiteSpace(item.StartupApprovedSubKey)
                ? (item.RegistryView == RegistryView.Registry32 && item.Hive.Value == RegistryHive.LocalMachine
                    ? StartupApprovedRun32
                    : StartupApprovedRun64)
                : item.StartupApprovedSubKey;

            var targetView = approvedSubKey.EndsWith("Run32", StringComparison.OrdinalIgnoreCase)
                ? RegistryView.Registry64
                : item.RegistryView;

            byte[] data = enable
                ? [0x02, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00]
                : [0x03, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00];

            try
            {
                _registry.SetValue(item.Hive.Value, targetView, approvedSubKey, item.Name, data, RegistryValueKind.Binary);
                item.IsEnabled = enable;
                return new OperationResult(ExecutionStatus.Success, $"Startup '{item.Name}' {(enable ? "enabled" : "disabled")}.");
            }
            catch (Exception ex)
            {
                return new OperationResult(ExecutionStatus.Failed, ex.Message);
            }
        }

        if (!string.IsNullOrWhiteSpace(item.FilePath))
        {
            try
            {
                if (!File.Exists(item.FilePath))
                    return new OperationResult(ExecutionStatus.Failed, $"Startup file not found: {item.FilePath}");

                string newPath;
                if (enable)
                {
                    newPath = item.FilePath.EndsWith(DisabledSuffix, StringComparison.OrdinalIgnoreCase)
                        ? item.FilePath[..^DisabledSuffix.Length]
                        : item.FilePath;
                }
                else
                {
                    newPath = item.FilePath.EndsWith(DisabledSuffix, StringComparison.OrdinalIgnoreCase)
                        ? item.FilePath
                        : item.FilePath + DisabledSuffix;
                }

                if (!string.Equals(item.FilePath, newPath, StringComparison.OrdinalIgnoreCase))
                    File.Move(item.FilePath, newPath, true);

                item.FilePath = newPath;
                item.Command = newPath;
                item.IsEnabled = enable;

                return new OperationResult(ExecutionStatus.Success, $"Startup folder item '{item.Name}' {(enable ? "enabled" : "disabled")}.");
            }
            catch (Exception ex)
            {
                return new OperationResult(ExecutionStatus.Failed, ex.Message);
            }
        }

        return new OperationResult(ExecutionStatus.Failed, $"Unable to toggle startup item '{item.Name}'.");
    }

    public void Delete(StartupEntryItem item)
    {
        try
        {
            if (item.Hive.HasValue && !string.IsNullOrWhiteSpace(item.SubKey))
            {
                _registry.DeleteValue(item.Hive.Value, item.RegistryView, item.SubKey, item.Name);

                var approvedSubKey = string.IsNullOrWhiteSpace(item.StartupApprovedSubKey)
                    ? (item.RegistryView == RegistryView.Registry32 && item.Hive.Value == RegistryHive.LocalMachine
                        ? StartupApprovedRun32
                        : StartupApprovedRun64)
                    : item.StartupApprovedSubKey;
                var approvedView = approvedSubKey.EndsWith("Run32", StringComparison.OrdinalIgnoreCase)
                    ? RegistryView.Registry64
                    : item.RegistryView;
                _registry.DeleteValue(item.Hive.Value, approvedView, approvedSubKey, item.Name);
            }
            else if (!string.IsNullOrWhiteSpace(item.FilePath) && File.Exists(item.FilePath))
            {
                File.Delete(item.FilePath);
            }
        }
        catch
        {
            // Ignore permission/IO errors on delete
        }
    }
}
