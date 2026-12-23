using System.Text.Json.Serialization;

namespace ADNBackup.Models;

public enum DbBackupMode
{
    Full = 0,
    SchemaOnly = 1,
    Exclude = 2
}

public enum RetentionMode
{
    ByCount = 0,
    ByDays = 1
}

public enum ScheduleFrequency
{
    Daily = 0,
    Weekly = 1,
    Hourly = 2
}

public class BackupConfig
{
    public string MySqlBinDir { get; set; } = string.Empty;
    public string Host { get; set; } = "localhost";
    public int Port { get; set; } = 3329;
    public string Username { get; set; } = "sistemas";
    public string EncryptedPassword { get; set; } = string.Empty;

    [JsonIgnore]
    public string PlainPassword { get; set; } = string.Empty;

    public Dictionary<string, DbBackupMode> DatabaseRules { get; set; } = new(StringComparer.OrdinalIgnoreCase)
    {
        ["information_schema"] = DbBackupMode.Exclude,
        ["performance_schema"] = DbBackupMode.Exclude,
        ["mysql"] = DbBackupMode.Exclude,
        ["sys"] = DbBackupMode.Exclude,
        ["test"] = DbBackupMode.Exclude,
        ["powerbi"] = DbBackupMode.Exclude,
        ["auditor"] = DbBackupMode.SchemaOnly
    };

    public string PrimaryBackupDir { get; set; } = @"C:\ADN\CLONED\";
    public string SecondaryBackupDir { get; set; } = string.Empty;
    public RetentionMode RetentionMode { get; set; } = RetentionMode.ByCount;
    public int RetentionValue { get; set; } = 10;
    public bool RemoveDefiner { get; set; } = true;
    public bool IncludeUseDatabase { get; set; } = true;

    public string ScheduledTaskName { get; set; } = "ADN_Backup_Automatico";
    public ScheduleFrequency ScheduleFrequency { get; set; } = ScheduleFrequency.Daily;
    public string ScheduleTime { get; set; } = "02:00";
    public int ScheduleEveryHours { get; set; } = 6;
    public List<DayOfWeek> ScheduleDays { get; set; } = new()
    {
        DayOfWeek.Monday,
        DayOfWeek.Tuesday,
        DayOfWeek.Wednesday,
        DayOfWeek.Thursday,
        DayOfWeek.Friday
    };

    public static readonly string[] AlwaysExcludedDefaults =
    {
        "information_schema",
        "performance_schema",
        "mysql",
        "sys",
        "test",
        "powerbi"
    };

    public DbBackupMode GetRuleForDatabase(string dbName)
    {
        if (DatabaseRules.TryGetValue(dbName, out var mode))
            return mode;
        return DbBackupMode.Full;
    }

    public static BackupConfig CreateDefault()
    {
        return new BackupConfig
        {
            PlainPassword = "adn"
        };
    }
}

public class DatabaseBackupDetail
{
    public string DatabaseName { get; set; } = string.Empty;
    public DbBackupMode Mode { get; set; }
    public bool Success { get; set; }
    public long SizeBytes { get; set; }
    public double DurationSeconds { get; set; }
    public string? ErrorMessage { get; set; }
}

public class BackupRunRecord
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public DateTime StartTime { get; set; }
    public DateTime EndTime { get; set; }
    public bool Success { get; set; }
    public string Trigger { get; set; } = "Manual";
    public string ZipFilePath { get; set; } = string.Empty;
    public long ZipSizeBytes { get; set; }
    public string? SecondaryCopyPath { get; set; }
    public int DatabasesBackedUp { get; set; }
    public int DatabasesFailed { get; set; }
    public int DeletedOldBackups { get; set; }
    public string Summary { get; set; } = string.Empty;
    public string LogFilePath { get; set; } = string.Empty;
    public List<DatabaseBackupDetail> Details { get; set; } = new();

    [JsonIgnore]
    public double DurationSeconds => Math.Max(0, (EndTime - StartTime).TotalSeconds);
}

public class ScheduledTaskStatus
{
    public bool Exists { get; set; }
    public bool Enabled { get; set; }
    public string StateText { get; set; } = "No configurada";
    public string NextRunTime { get; set; } = "-";
    public string LastRunTime { get; set; } = "-";
    public string LastResult { get; set; } = "-";
    public string ActionCommand { get; set; } = string.Empty;
}
