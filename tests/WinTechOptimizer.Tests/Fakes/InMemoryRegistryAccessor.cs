using Microsoft.Win32;
using WinTechOptimizer.Services;

namespace WinTechOptimizer.Tests.Fakes;

public sealed class InMemoryRegistryAccessor : IRegistryAccessor
{
    private readonly object _lock = new();

    private readonly Dictionary<RegistryKeyId, Dictionary<string, RegistryEntry>> _keys = new();

    public bool KeyExists(RegistryHive hive, RegistryView view, string subKey)
    {
        lock (_lock)
        {
            return _keys.ContainsKey(new RegistryKeyId(hive, view, Normalize(subKey)));
        }
    }

    public RegistryValueSnapshot? ReadValue(RegistryHive hive, RegistryView view, string subKey, string valueName)
    {
        lock (_lock)
        {
            var id = new RegistryKeyId(hive, view, Normalize(subKey));
            if (!_keys.TryGetValue(id, out var values))
                return null;

            if (!values.TryGetValue(valueName ?? string.Empty, out var entry))
                return null;

            return new RegistryValueSnapshot(true, entry.Kind, CloneValue(entry.Value));
        }
    }

    public IReadOnlyList<string> GetValueNames(RegistryHive hive, RegistryView view, string subKey)
    {
        lock (_lock)
        {
            var id = new RegistryKeyId(hive, view, Normalize(subKey));
            return _keys.TryGetValue(id, out var values)
                ? values.Keys.ToList()
                : [];
        }
    }

    public IReadOnlyList<string> GetSubKeyNames(RegistryHive hive, RegistryView view, string subKey)
    {
        lock (_lock)
        {
            var norm = Normalize(subKey);
            var prefix = string.IsNullOrEmpty(norm) ? string.Empty : norm + "\\";
            var children = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var key in _keys.Keys)
            {
                if (key.Hive != hive || key.View != view) continue;
                if (!string.IsNullOrEmpty(prefix))
                {
                    if (!key.SubKey.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                    var rest = key.SubKey[prefix.Length..];
                    if (string.IsNullOrEmpty(rest)) continue;
                    var slash = rest.IndexOf('\\');
                    children.Add(slash >= 0 ? rest[..slash] : rest);
                }
                else if (!string.IsNullOrEmpty(key.SubKey))
                {
                    var slash = key.SubKey.IndexOf('\\');
                    children.Add(slash >= 0 ? key.SubKey[..slash] : key.SubKey);
                }
            }

            return children.ToList();
        }
    }

    public void CreateKey(RegistryHive hive, RegistryView view, string subKey)
    {
        lock (_lock)
        {
            EnsureKeyTree(hive, view, Normalize(subKey));
        }
    }

    public void SetValue(RegistryHive hive, RegistryView view, string subKey, string valueName, object value, RegistryValueKind kind)
    {
        lock (_lock)
        {
            var norm = Normalize(subKey);
            EnsureKeyTree(hive, view, norm);
            var id = new RegistryKeyId(hive, view, norm);
            _keys[id][valueName ?? string.Empty] = new RegistryEntry(kind, CloneValue(value));
        }
    }

    public void DeleteValue(RegistryHive hive, RegistryView view, string subKey, string valueName)
    {
        lock (_lock)
        {
            var id = new RegistryKeyId(hive, view, Normalize(subKey));
            if (_keys.TryGetValue(id, out var values))
                values.Remove(valueName ?? string.Empty);
        }
    }

    public bool DeleteKeyIfEmpty(RegistryHive hive, RegistryView view, string subKey)
    {
        lock (_lock)
        {
            var norm = Normalize(subKey);
            if (string.IsNullOrEmpty(norm)) return false;

            var id = new RegistryKeyId(hive, view, norm);
            if (!_keys.TryGetValue(id, out var values))
                return false;

            if (values.Count > 0)
                return false;

            var childPrefix = norm + "\\";
            bool hasSubKeys = _keys.Keys.Any(k =>
                k.Hive == hive &&
                k.View == view &&
                k.SubKey.StartsWith(childPrefix, StringComparison.OrdinalIgnoreCase));

            if (hasSubKeys)
                return false;

            return _keys.Remove(id);
        }
    }

    private void EnsureKeyTree(RegistryHive hive, RegistryView view, string normSubKey)
    {
        if (string.IsNullOrEmpty(normSubKey)) return;

        var parts = normSubKey.Split('\\', StringSplitOptions.RemoveEmptyEntries);
        var current = string.Empty;
        foreach (var part in parts)
        {
            current = string.IsNullOrEmpty(current) ? part : $"{current}\\{part}";
            var id = new RegistryKeyId(hive, view, current);
            if (!_keys.ContainsKey(id))
                _keys[id] = new Dictionary<string, RegistryEntry>(StringComparer.OrdinalIgnoreCase);
        }
    }

    private static string Normalize(string subKey) =>
        (subKey ?? string.Empty).Trim().Trim('\\');

    private static object CloneValue(object value) => value switch
    {
        byte[] bytes => bytes.ToArray(),
        string[] arr => arr.ToArray(),
        _ => value
    };

    private sealed record RegistryEntry(RegistryValueKind Kind, object Value);

    private readonly struct RegistryKeyId(RegistryHive hive, RegistryView view, string subKey) : IEquatable<RegistryKeyId>
    {
        public RegistryHive Hive { get; } = hive;
        public RegistryView View { get; } = view;
        public string SubKey { get; } = subKey;

        public bool Equals(RegistryKeyId other) =>
            Hive == other.Hive &&
            View == other.View &&
            string.Equals(SubKey, other.SubKey, StringComparison.OrdinalIgnoreCase);

        public override bool Equals(object? obj) => obj is RegistryKeyId other && Equals(other);

        public override int GetHashCode() =>
            HashCode.Combine(Hive, View, StringComparer.OrdinalIgnoreCase.GetHashCode(SubKey));
    }
}
