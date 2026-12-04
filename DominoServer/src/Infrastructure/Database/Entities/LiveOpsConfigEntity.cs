namespace Infrastructure.Database.Entities;

public class LiveOpsConfigEntity
{
    public long Id { get; set; }

    public int ConfigVersion { get; set; } = 1;

    public string ConfigJson { get; set; } = "{}";

    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

    public string UpdatedBy { get; set; } = "system";
}
