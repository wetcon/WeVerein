namespace WeVerein.Api.Services;

/// <summary>Enthält die ausschließlich aus der Anwendungskonfiguration gelesenen Einstellungen der lokalen Datensicherung.</summary>
public sealed class BackupSettings
{
    public bool Enabled { get; set; }
    public string DatabaseReference { get; set; } = "default";
    public string TargetPath { get; set; } = "";
    public int Schedule { get; set; } = 1440;
    public int RetentionPeriod { get; set; } = 30;
    public long FreeSpaceWarningBytes { get; set; } = 104_857_600;
    public string? NotificationEmail { get; set; }
    public bool NotifyOnSuccess { get; set; }
    public int WorkerIntervalSeconds { get; set; } = 60;
}
