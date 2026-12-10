using Microsoft.Win32;

namespace WinTechOptimizer.Services;

public sealed class SystemRegistryAccessor : IRegistryAccessor
{
    public static SystemRegistryAccessor Instance { get; } = new();

    private SystemRegistryAccessor() { }

    public bool KeyExists(RegistryHive hive, RegistryView view, string subKey)
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, view);
            using var key = baseKey.OpenSubKey(subKey, false);
            return key is not null;
        }
        catch
        {
            return false;
        }
    }

    public RegistryValueSnapshot? ReadValue(RegistryHive hive, RegistryView view, string subKey, string valueName)
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, view);
            using var key = baseKey.OpenSubKey(subKey, false);
            if (key is null) return null;

            var valueNames = key.GetValueNames();
            bool exists = Array.Exists(valueNames, n => string.Equals(n, valueName, StringComparison.OrdinalIgnoreCase));
            var rawValue = key.GetValue(valueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            if (!exists && (valueName.Length > 0 || rawValue is null))
                return null;

            var kind = key.GetValueKind(valueName);
            return new RegistryValueSnapshot(true, kind, rawValue);
        }
        catch
        {
            return null;
        }
    }

    public IReadOnlyList<string> GetValueNames(RegistryHive hive, RegistryView view, string subKey)
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, view);
            using var key = baseKey.OpenSubKey(subKey, false);
            return key?.GetValueNames() ?? [];
        }
        catch
        {
            return [];
        }
    }

    public IReadOnlyList<string> GetSubKeyNames(RegistryHive hive, RegistryView view, string subKey)
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, view);
            using var key = baseKey.OpenSubKey(subKey, false);
            return key?.GetSubKeyNames() ?? [];
        }
        catch
        {
            return [];
        }
    }

    public void CreateKey(RegistryHive hive, RegistryView view, string subKey)
    {
        using var baseKey = RegistryKey.OpenBaseKey(hive, view);
        baseKey.CreateSubKey(subKey, true)?.Dispose();
    }

    public void SetValue(RegistryHive hive, RegistryView view, string subKey, string valueName, object value, RegistryValueKind kind)
    {
        using var baseKey = RegistryKey.OpenBaseKey(hive, view);
        using var key = baseKey.CreateSubKey(subKey, true);
        key.SetValue(valueName, value, kind);
    }

    public void DeleteValue(RegistryHive hive, RegistryView view, string subKey, string valueName)
    {
        using var baseKey = RegistryKey.OpenBaseKey(hive, view);
        using var key = baseKey.OpenSubKey(subKey, true);
        key?.DeleteValue(valueName, false);
    }

    public bool DeleteKeyIfEmpty(RegistryHive hive, RegistryView view, string subKey)
    {
        if (string.IsNullOrWhiteSpace(subKey)) return false;

        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, view);
            using (var target = baseKey.OpenSubKey(subKey, false))
            {
                if (target is null) return false;
                if (target.ValueCount > 0 || target.SubKeyCount > 0) return false;
            }

            var trimmed = subKey.TrimEnd('\\');
            var lastSlash = trimmed.LastIndexOf('\\');
            if (lastSlash < 0)
            {
                baseKey.DeleteSubKey(trimmed, false);
                return true;
            }

            var parentPath = trimmed[..lastSlash];
            var leafName = trimmed[(lastSlash + 1)..];
            using var parent = baseKey.OpenSubKey(parentPath, true);
            if (parent is null) return false;

            parent.DeleteSubKey(leafName, false);
            return true;
        }
        catch
        {
            return false;
        }
    }
}
