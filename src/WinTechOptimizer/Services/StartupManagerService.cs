using System.IO;
using Microsoft.Win32;
using WinTechOptimizer.Models;

namespace WinTechOptimizer.Services;

public static class StartupManagerService
{
    public static List<StartupEntryItem> ScanStartupEntries()
    {
        var list = new List<StartupEntryItem>();

        ScanRegistryRun(list, RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Run", "HKCU Run");
        ScanRegistryRun(list, RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", "HKLM Run");
        ScanRegistryRun(list, RegistryHive.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run", "HKLM (32-bit) Run");

        ScanStartupFolder(list, Environment.GetFolderPath(Environment.SpecialFolder.Startup), "User Startup Folder");
        ScanStartupFolder(list, Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup), "All Users Startup Folder");

        return list;
    }

    private static void ScanRegistryRun(List<StartupEntryItem> list, RegistryHive hive, string subKey, string label)
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
            using var key = baseKey.OpenSubKey(subKey, false);
            if (key is null) return;

            foreach (var name in key.GetValueNames())
            {
                if (string.IsNullOrWhiteSpace(name)) continue;
                var cmd = key.GetValue(name)?.ToString() ?? "";
                var enabled = IsStartupApprovedEnabled(hive, name);
                list.Add(new StartupEntryItem
                {
                    Name = name,
                    Command = cmd,
                    Location = label,
                    Hive = hive,
                    SubKey = subKey,
                    IsEnabled = enabled
                });
            }
        }
        catch { }
    }

    private static bool IsStartupApprovedEnabled(RegistryHive hive, string entryName)
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
            using var key = baseKey.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run", false);
            if (key?.GetValue(entryName) is byte[] bytes && bytes.Length > 0)
                return bytes[0] == 2; // 0x02 = enabled, 0x03 = disabled
        }
        catch { }
        return true;
    }

    private static void ScanStartupFolder(List<StartupEntryItem> list, string folder, string label)
    {
        if (!Directory.Exists(folder)) return;
        foreach (var file in Directory.EnumerateFiles(folder))
        {
            var name = Path.GetFileName(file);
            if (name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
            list.Add(new StartupEntryItem
            {
                Name = Path.GetFileNameWithoutExtension(file),
                Command = file,
                Location = label,
                FilePath = file,
                IsEnabled = !file.EndsWith(".disabled", StringComparison.OrdinalIgnoreCase)
            });
        }
    }

    public static void SetEnabled(StartupEntryItem item, bool enable)
    {
        if (item.Hive.HasValue)
        {
            using var baseKey = RegistryKey.OpenBaseKey(item.Hive.Value, RegistryView.Registry64);
            using var key = baseKey.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run", true);
            byte[] data = enable
                ? [0x02, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00]
                : [0x03, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00];
            key.SetValue(item.Name, data, RegistryValueKind.Binary);
            item.IsEnabled = enable;
        }
        else if (!string.IsNullOrWhiteSpace(item.FilePath) && File.Exists(item.FilePath))
        {
            var newPath = enable
                ? item.FilePath.Replace(".disabled", "", StringComparison.OrdinalIgnoreCase)
                : $"{item.FilePath}.disabled";
            File.Move(item.FilePath, newPath, true);
            item.IsEnabled = enable;
        }
    }

    public static void DeleteEntry(StartupEntryItem item)
    {
        if (item.Hive.HasValue && !string.IsNullOrWhiteSpace(item.SubKey))
            SystemCommandHelper.DeleteRegValue(item.Hive.Value, item.SubKey, item.Name);
        else if (!string.IsNullOrWhiteSpace(item.FilePath) && File.Exists(item.FilePath))
            File.Delete(item.FilePath);
    }
}
