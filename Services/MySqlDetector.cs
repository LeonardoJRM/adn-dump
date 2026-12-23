namespace ADNBackup.Services;

public static class MySqlDetector
{
    public static string? AutoDetectBinDir()
    {
        var candidates = new List<string>();

        // Explicit priority for MariaDB 10.3 (used in legacy CLONE_SQL.bat)
        candidates.Add(@"C:\Program Files\MariaDB 10.3\bin");
        candidates.Add(@"C:\Program Files (x86)\MariaDB 10.3\bin");

        string[] roots =
        {
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            @"C:\"
        };

        foreach (var root in roots.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root))
                continue;

            try
            {
                foreach (var pattern in new[] { "MariaDB*", "MySQL*" })
                {
                    foreach (var dir in Directory.GetDirectories(root, pattern))
                    {
                        candidates.Add(Path.Combine(dir, "bin"));

                        // MySQL Server installs inside Program Files\MySQL\MySQL Server X.Y\bin
                        foreach (var sub in Directory.GetDirectories(dir, "MySQL Server*"))
                            candidates.Add(Path.Combine(sub, "bin"));
                    }
                }
            }
            catch
            {
                // Ignore inaccessible directories
            }
        }

        // Common XAMPP/WAMP/Laragon paths
        candidates.Add(@"C:\xampp\mysql\bin");
        candidates.Add(@"C:\mariadb\bin");

        foreach (var binDir in candidates.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (IsValidBinDir(binDir))
                return binDir;
        }

        return null;
    }

    public static bool IsValidBinDir(string? binDir)
    {
        if (string.IsNullOrWhiteSpace(binDir) || !Directory.Exists(binDir))
            return false;

        return File.Exists(Path.Combine(binDir, "mysql.exe")) &&
               File.Exists(Path.Combine(binDir, "mysqldump.exe"));
    }

    public static string GetMySqlExe(string binDir) => Path.Combine(binDir, "mysql.exe");
    public static string GetMySqlDumpExe(string binDir) => Path.Combine(binDir, "mysqldump.exe");
}
