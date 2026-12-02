namespace TenantForge.Persistence.Entities;

public sealed class SystemControlState
{
    public string Key { get; set; } = "global_kill_switch";
    public bool KillSwitchActive { get; set; }
    public string? Reason { get; set; }
    public string? UpdatedBy { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}
