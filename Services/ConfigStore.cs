using System.Text.Json;
using ADNBackup.Models;

namespace ADNBackup.Services;

public static class ConfigStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public static string GetBaseDataDirectory()
    {
        string portableConfig = Path.Combine(AppContext.BaseDirectory, "config.json");
        if (File.Exists(portableConfig))
            return AppContext.BaseDirectory;

        string programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        return Path.Combine(programData, "ADNBackup");
    }

    public static string ConfigFilePath => Path.Combine(GetBaseDataDirectory(), "config.json");
    public static string LogsDirectory => Path.Combine(GetBaseDataDirectory(), "logs");
    public static string HistoryFilePath => Path.Combine(GetBaseDataDirectory(), "history.json");

    public static bool IsPortableMode =>
        File.Exists(Path.Combine(AppContext.BaseDirectory, "config.json"));

    public static BackupConfig Load()
    {
        string path = ConfigFilePath;
        if (!File.Exists(path))
        {
            var def = BackupConfig.CreateDefault();
            var detected = MySqlDetector.AutoDetectBinDir();
            if (!string.IsNullOrEmpty(detected))
                def.MySqlBinDir = detected;
            return def;
        }

        string json = File.ReadAllText(path);
        var config = JsonSerializer.Deserialize<BackupConfig>(json, JsonOptions) ?? BackupConfig.CreateDefault();

        // Ensure case-insensitive dictionary after deserialization
        var normalized = new Dictionary<string, DbBackupMode>(StringComparer.OrdinalIgnoreCase);
        foreach (var kv in config.DatabaseRules)
            normalized[kv.Key] = kv.Value;
        config.DatabaseRules = normalized;

        if (!string.IsNullOrEmpty(config.EncryptedPassword))
        {
            try
            {
                config.PlainPassword = DpapiHelper.Unprotect(config.EncryptedPassword);
            }
            catch
            {
                config.PlainPassword = string.Empty;
            }
        }

        if (string.IsNullOrWhiteSpace(config.MySqlBinDir))
        {
            var detected = MySqlDetector.AutoDetectBinDir();
            if (!string.IsNullOrEmpty(detected))
                config.MySqlBinDir = detected;
        }

        return config;
    }

    public static void Save(BackupConfig config)
    {
        string dir = GetBaseDataDirectory();
        Directory.CreateDirectory(dir);

        config.EncryptedPassword = string.IsNullOrEmpty(config.PlainPassword)
            ? string.Empty
            : DpapiHelper.Protect(config.PlainPassword);

        string json = JsonSerializer.Serialize(config, JsonOptions);
        File.WriteAllText(ConfigFilePath, json);
    }
}
