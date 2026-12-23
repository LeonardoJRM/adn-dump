using System.Text.Json;
using ADNBackup.Models;

namespace ADNBackup.Services;

public static class HistoryStore
{
    private const int MaxRecords = 200;
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public static List<BackupRunRecord> LoadAll()
    {
        try
        {
            string path = ConfigStore.HistoryFilePath;
            if (!File.Exists(path))
                return new List<BackupRunRecord>();

            string json = File.ReadAllText(path);
            return JsonSerializer.Deserialize<List<BackupRunRecord>>(json, JsonOptions) ?? new List<BackupRunRecord>();
        }
        catch
        {
            return new List<BackupRunRecord>();
        }
    }

    public static void Append(BackupRunRecord record)
    {
        Directory.CreateDirectory(ConfigStore.GetBaseDataDirectory());
        var list = LoadAll();
        list.Insert(0, record);
        if (list.Count > MaxRecords)
            list = list.Take(MaxRecords).ToList();

        string json = JsonSerializer.Serialize(list, JsonOptions);
        File.WriteAllText(ConfigStore.HistoryFilePath, json);
    }

    public static string CreateLogFilePath(DateTime timestamp)
    {
        Directory.CreateDirectory(ConfigStore.LogsDirectory);
        string name = $"backup_{timestamp:yyyyMMdd_HHmmss}.log";
        return Path.Combine(ConfigStore.LogsDirectory, name);
    }

    public static void CleanOldLogs(int maxDays = 60)
    {
        try
        {
            if (!Directory.Exists(ConfigStore.LogsDirectory))
                return;

            DateTime cutoff = DateTime.Now.AddDays(-maxDays);
            foreach (var file in Directory.GetFiles(ConfigStore.LogsDirectory, "*.log"))
            {
                if (File.GetLastWriteTime(file) < cutoff)
                    File.Delete(file);
            }
        }
        catch
        {
            // Non-fatal
        }
    }

    public static string FormatBytes(long bytes)
    {
        if (bytes < 1024) return $"{bytes} B";
        double kb = bytes / 1024.0;
        if (kb < 1024) return $"{kb:F1} KB";
        double mb = kb / 1024.0;
        if (mb < 1024) return $"{mb:F2} MB";
        double gb = mb / 1024.0;
        return $"{gb:F2} GB";
    }
}
