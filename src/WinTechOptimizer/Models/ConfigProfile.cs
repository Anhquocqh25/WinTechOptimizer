namespace WinTechOptimizer.Models;

public sealed class ConfigProfile
{
    public string ProfileName { get; set; } = "Custom";
    public DateTime ExportedAt { get; set; } = DateTime.UtcNow;
    public List<string> EnabledTweakIds { get; set; } = [];
    public List<string> SelectedAppIds { get; set; } = [];
}
