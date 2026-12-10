using System.Text.Json;
using WinTechOptimizer.Models;

namespace WinTechOptimizer.Services;

public static class AppxScannerService
{
    private static readonly string[] ProtectedPatterns =
    [
        "VCLibs", "NET.Native", "UI.Xaml", "WindowsAppRuntime",
        "ShellExperienceHost", "StartMenuExperienceHost", "WindowsStore",
        "DesktopAppInstaller", "SecHealthUI", "AAD.BrokerPlugin",
        "AccountsControl", "LockApp", "CloudExperienceHost", "Win32WebViewHost"
    ];

    private static readonly string[] KnownSafeBloat =
    [
        "BingWeather", "BingNews", "BingSports", "BingFinance", "BingSearch",
        "MicrosoftSolitaireCollection", "GetHelp", "Getstarted", "SkypeApp",
        "MicrosoftOfficeHub", "Clipchamp", "Microsoft3DViewer", "MixedReality",
        "YourPhone", "ZuneMusic", "ZuneVideo", "MicrosoftTeams", "DevHome",
        "OutlookForWindows", "PowerAutomateDesktop", "OneConnect", "People",
        "FeedbackHub", "Maps", "WindowsMaps", "549981C3F5F10"
    ];

    public static List<AppxPackageItem> ScanInstalledApps()
    {
        var (_, json, _) = SystemCommandHelper.RunPowerShell(@"
Get-AppxPackage | Where-Object { $_.IsFramework -eq $false -and $_.SignatureKind -ne 'System' } |
Select-Object Name, PackageFullName, Version | ConvertTo-Json -Compress
", 30_000);

        var result = new List<AppxPackageItem>();
        if (string.IsNullOrWhiteSpace(json)) return result;

        try
        {
            using var doc = JsonDocument.Parse(json);
            var elements = doc.RootElement.ValueKind == JsonValueKind.Array
                ? doc.RootElement.EnumerateArray().ToList()
                : [doc.RootElement];

            foreach (var el in elements)
            {
                var name = el.GetProperty("Name").GetString() ?? "";
                var full = el.GetProperty("PackageFullName").GetString() ?? "";
                var ver = el.GetProperty("Version").GetString() ?? "";

                if (string.IsNullOrWhiteSpace(name)) continue;
                if (ProtectedPatterns.Any(p => name.Contains(p, StringComparison.OrdinalIgnoreCase)))
                    continue;

                var isSafe = KnownSafeBloat.Any(b => name.Contains(b, StringComparison.OrdinalIgnoreCase));
                result.Add(new AppxPackageItem
                {
                    Name = name,
                    PackageFullName = full,
                    Version = ver,
                    SafetyLevel = isSafe ? "Safe" : "Caution"
                });
            }
        }
        catch { }

        return result.OrderBy(a => a.SafetyLevel).ThenBy(a => a.Name).ToList();
    }

    public static bool RemovePackage(AppxPackageItem item)
    {
        var (code, _, _) = SystemCommandHelper.RunPowerShell($@"
Remove-AppxPackage -Package '{item.PackageFullName}' -AllUsers -ErrorAction SilentlyContinue
Get-AppxProvisionedPackage -Online -ErrorAction SilentlyContinue | Where-Object {{ $_.DisplayName -eq '{item.Name}' }} | Remove-AppxProvisionedPackage -Online -ErrorAction SilentlyContinue
", 45_000);
        return code == 0;
    }
}
