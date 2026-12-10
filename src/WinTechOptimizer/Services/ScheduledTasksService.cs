using System.Text.Json;
using WinTechOptimizer.Models;

namespace WinTechOptimizer.Services;

public static class ScheduledTasksService
{
    public static List<ScheduledTaskItem> ScanTasks()
    {
        var (_, json, _) = SystemCommandHelper.RunPowerShell(@"
Get-ScheduledTask | Where-Object { $_.TaskPath -notlike '\Microsoft\Windows\SystemRestore*' } |
Select-Object TaskName, TaskPath, @{Name='State';Expression={$_.State.ToString()}} |
ConvertTo-Json -Compress
", 25_000);

        var list = new List<ScheduledTaskItem>();
        if (string.IsNullOrWhiteSpace(json)) return list;

        try
        {
            using var doc = JsonDocument.Parse(json);
            var elements = doc.RootElement.ValueKind == JsonValueKind.Array
                ? doc.RootElement.EnumerateArray().ToList()
                : [doc.RootElement];

            foreach (var el in elements)
            {
                var name = el.GetProperty("TaskName").GetString() ?? "";
                var path = el.GetProperty("TaskPath").GetString() ?? "\\";
                var state = el.GetProperty("State").GetString() ?? "Ready";
                if (string.IsNullOrWhiteSpace(name)) continue;

                list.Add(new ScheduledTaskItem
                {
                    TaskName = name,
                    TaskPath = path,
                    State = state
                });
            }
        }
        catch { }

        // Put third-party / root tasks first so technicians immediately see GoogleUpdate, Adobe, EdgeUpdate, etc.
        return list
            .OrderBy(t => t.TaskPath.StartsWith(@"\Microsoft\Windows\", StringComparison.OrdinalIgnoreCase) ? 1 : 0)
            .ThenBy(t => t.TaskPath)
            .ThenBy(t => t.TaskName)
            .ToList();
    }

    public static void SetTaskEnabled(ScheduledTaskItem task, bool enable)
    {
        SystemCommandHelper.SetScheduledTaskEnabled(task.FullPath, enable);
        task.State = enable ? "Ready" : "Disabled";
    }
}
