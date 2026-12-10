namespace WinTechOptimizer.Models;

public sealed class ConfigProfile
{
    public string ProfileName { get; set; } = "Custom";
    public DateTime ExportedAt { get; set; } = DateTime.UtcNow;
    public List<string> EnabledTweakIds { get; set; } = [];
    public List<string> SelectedAppIds { get; set; } = [];
}

public sealed class CustomPreset
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = string.Empty;
    public List<string> TweakIds { get; set; } = [];
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}
