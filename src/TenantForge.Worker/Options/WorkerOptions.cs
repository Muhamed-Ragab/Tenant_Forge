namespace TenantForge.Worker.Options;

public sealed class WorkerOptions
{
    public const string SectionName = "Worker";

    public string WorkerId { get; set; } = $"{Environment.MachineName}-{Guid.NewGuid().ToString("N")[..8]}";
    public TimeSpan LeaseTtl { get; set; } = TimeSpan.FromSeconds(30);
    public TimeSpan HeartbeatInterval { get; set; } = TimeSpan.FromSeconds(8);
    public TimeSpan LeaseSafetyMargin { get; set; } = TimeSpan.FromSeconds(5);
    public TimeSpan ClaimPollInterval { get; set; } = TimeSpan.FromMilliseconds(500);
    public TimeSpan ReclaimInterval { get; set; } = TimeSpan.FromSeconds(5);
    public int ReclaimBatchSize { get; set; } = 20;
    public int QuarantineLeaseLossThreshold { get; set; } = 3;
    public int MaxLocalConcurrency { get; set; } = 8;
}
