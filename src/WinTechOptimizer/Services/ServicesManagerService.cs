using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json;

namespace WinTechOptimizer.Services;

public sealed class WindowsServiceItem : INotifyPropertyChanged
{
    private string _status = "Stopped";
    private string _startType = "Manual";

    public required string Name { get; init; }
    public required string DisplayName { get; init; }

    public string Status { get => _status; set { _status = value; OnPropertyChanged(); } }
    public string StartType { get => _startType; set { _startType = value; OnPropertyChanged(); } }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public static class ServicesManagerService
{
    public static List<WindowsServiceItem> ScanServices()
    {
        var (_, json, _) = SystemCommandHelper.RunPowerShell(@"
Get-Service | Select-Object Name, DisplayName, @{Name='Status';Expression={$_.Status.ToString()}}, @{Name='StartType';Expression={$_.StartType.ToString()}} |
Sort-Object DisplayName | ConvertTo-Json -Compress
", 20_000);

        var list = new List<WindowsServiceItem>();
        if (string.IsNullOrWhiteSpace(json)) return list;

        try
        {
            using var doc = JsonDocument.Parse(json);
            var elements = doc.RootElement.ValueKind == JsonValueKind.Array
                ? doc.RootElement.EnumerateArray().ToList()
                : [doc.RootElement];

            foreach (var el in elements)
            {
                var name = el.GetProperty("Name").GetString() ?? "";
                var display = el.GetProperty("DisplayName").GetString() ?? name;
                var status = el.GetProperty("Status").GetString() ?? "Unknown";
                var startType = el.GetProperty("StartType").GetString() ?? "Manual";
                if (string.IsNullOrWhiteSpace(name)) continue;

                list.Add(new WindowsServiceItem
                {
                    Name = name,
                    DisplayName = display,
                    Status = status,
                    StartType = startType
                });
            }
        }
        catch { }

        return list;
    }

    public static void SetServiceStartType(WindowsServiceItem svc, string startType)
    {
        // sc.exe: auto, demand, disabled
        var scType = startType switch
        {
            "Automatic" => "auto",
            "Manual" => "demand",
            "Disabled" => "disabled",
            _ => "demand"
        };
        SystemCommandHelper.SetServiceStartup(svc.Name, scType, startType == "Disabled");
        svc.StartType = startType;
        if (startType == "Disabled") svc.Status = "Stopped";
    }

    public static void ToggleStartStop(WindowsServiceItem svc)
    {
        var isRunning = svc.Status.Equals("Running", StringComparison.OrdinalIgnoreCase);
        var cmd = isRunning ? $"Stop-Service -Name '{svc.Name}' -Force -ErrorAction SilentlyContinue" : $"Start-Service -Name '{svc.Name}' -ErrorAction SilentlyContinue";
        SystemCommandHelper.RunPowerShell(cmd, 15_000);
        svc.Status = isRunning ? "Stopped" : "Running";
    }
}
