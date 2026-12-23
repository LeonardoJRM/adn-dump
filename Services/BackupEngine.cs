using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using ADNBackup.Models;

namespace ADNBackup.Services;

public class BackupEngine
{
    public event Action<string>? OnLog;

    // Matches standalone versioned definer comments like: /*!50017 DEFINER=`root`@`localhost`*/
    private static readonly Regex VersionedDefinerCommentRegex = new(
        @"/\*!\d{5}\s+DEFINER\s*=\s*(?:`[^`]*`|'[^']*'|""[^""]*""|[^\s@*]+)@(?:`[^`]*`|'[^']*'|""[^""]*""|[^\s*]+)\s*\*/\s*",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    // Matches inline DEFINER clauses in CREATE / /*!50013 DEFINER=... SQL SECURITY ... */ statements
    private static readonly Regex InlineDefinerRegex = new(
        @"\bDEFINER\s*=\s*(?:`[^`]*`|'[^']*'|""[^""]*""|[^\s@*]+)@(?:`[^`]*`|'[^']*'|""[^""]*""|[^\s*]+)\s*",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static string StripDefinerFromLine(string line)
    {
        if (!line.Contains("DEFINER", StringComparison.OrdinalIgnoreCase))
            return line;

        // Never alter data rows inside INSERT / REPLACE statements
        string trimmed = line.TrimStart();
        if (trimmed.StartsWith("INSERT ", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("REPLACE ", StringComparison.OrdinalIgnoreCase))
            return line;

        if (!trimmed.StartsWith("CREATE ", StringComparison.OrdinalIgnoreCase) &&
            !trimmed.StartsWith("/*!", StringComparison.OrdinalIgnoreCase) &&
            !trimmed.StartsWith("ALTER ", StringComparison.OrdinalIgnoreCase) &&
            !line.Contains("/*!", StringComparison.Ordinal))
            return line;

        string cleaned = VersionedDefinerCommentRegex.Replace(line, string.Empty);
        cleaned = InlineDefinerRegex.Replace(cleaned, string.Empty);
        return cleaned;
    }

    private static string CreateTempDefaultsFile(BackupConfig config)
    {
        string path = Path.Combine(Path.GetTempPath(), $"adn_mysql_{Guid.NewGuid():N}.cnf");
        var sb = new StringBuilder();
        sb.AppendLine("[client]");
        sb.AppendLine($"host={EscapeCnfValue(config.Host)}");
        sb.AppendLine($"port={config.Port}");
        sb.AppendLine($"user={EscapeCnfValue(config.Username)}");
        sb.AppendLine($"password={EscapeCnfValue(config.PlainPassword)}");

        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
        return path;
    }

    private static string EscapeCnfValue(string value)
    {
        if (string.IsNullOrEmpty(value))
            return string.Empty;

        // Wrap in double quotes and escape backslash/quote for MySQL option files
        string escaped = value.Replace("\\", "\\\\").Replace("\"", "\\\"");
        return $"\"{escaped}\"";
    }

    private static void TryDeleteFile(string? path)
    {
        if (string.IsNullOrEmpty(path)) return;
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch { }
    }

    private static void TryDeleteDirectory(string? path)
    {
        if (string.IsNullOrEmpty(path)) return;
        try
        {
            if (Directory.Exists(path))
                Directory.Delete(path, true);
        }
        catch { }
    }

    public async Task<(bool Success, ServerActivitySnapshot Snapshot, string Message)> GetServerActivityAsync(
        BackupConfig config,
        CancellationToken ct = default)
    {
        var snapshot = new ServerActivitySnapshot { Timestamp = DateTime.Now };

        if (!MySqlDetector.IsValidBinDir(config.MySqlBinDir))
            return (false, snapshot, "No se encontró mysql.exe en la carpeta configurada.");

        string mysqlExe = MySqlDetector.GetMySqlExe(config.MySqlBinDir);
        string? cnfFile = null;

        try
        {
            cnfFile = CreateTempDefaultsFile(config);
            var psi = new ProcessStartInfo
            {
                FileName = mysqlExe,
                Arguments = $"--defaults-extra-file=\"{cnfFile}\" --batch --skip-column-names --raw -e \"SHOW FULL PROCESSLIST;\"",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };

            using var process = new Process { StartInfo = psi };
            process.Start();

            var stdoutTask = process.StandardOutput.ReadToEndAsync(ct);
            var stderrTask = process.StandardError.ReadToEndAsync(ct);

            await process.WaitForExitAsync(ct);

            string stdout = await stdoutTask;
            string stderr = await stderrTask;

            if (process.ExitCode != 0)
            {
                string err = string.IsNullOrWhiteSpace(stderr)
                    ? $"mysql.exe terminó con código {process.ExitCode}"
                    : stderr.Trim();
                return (false, snapshot, err);
            }

            foreach (var rawLine in stdout.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries))
            {
                var cols = rawLine.Split('\t');
                if (cols.Length < 8) continue;

                string idText = cols[0].Trim();
                if (!long.TryParse(idText, out long id)) continue;

                string user = cols[1];
                string host = cols[2];
                string db = cols[3] == "NULL" ? string.Empty : cols[3];
                string command = cols[4];
                int.TryParse(cols[5], out int timeSeconds);
                string state = cols[6] == "NULL" ? string.Empty : cols[6];
                // MariaDB includes a 9th 'Progress' column (e.g. 0.000) after Info (cols[7]).
                string info = cols[7].Trim();
                if (info == "NULL") info = string.Empty;

                // Exclude our own monitoring query so it doesn't inflate active count
                if (info.Equals("SHOW FULL PROCESSLIST", StringComparison.OrdinalIgnoreCase) ||
                    info.Equals("SHOW FULL PROCESSLIST;", StringComparison.OrdinalIgnoreCase))
                    continue;

                // Clean newlines for single-line grid display
                info = info.Replace("\r", " ").Replace("\n", " ");

                var entry = new ProcessListEntry
                {
                    Id = id,
                    User = user,
                    Host = host,
                    Database = db,
                    Command = command,
                    TimeSeconds = timeSeconds,
                    State = state,
                    Info = info,
                    OperationType = ClassifyOperation(command, info)
                };

                snapshot.Entries.Add(entry);
            }

            // Sort user active operations first (DDL/writes first), then sleep, then internal system threads
            snapshot.Entries = snapshot.Entries
                .OrderBy(e => e.IsSystemThread ? 2 : (e.IsSleep ? 1 : 0))
                .ThenByDescending(e => e.IsDdlOrLock ? 3 : (e.IsWriteOperation ? 2 : (e.IsReadOperation ? 1 : 0)))
                .ThenByDescending(e => e.TimeSeconds)
                .ThenBy(e => e.Id)
                .ToList();

            snapshot.EvaluateFeasibility();
            return (true, snapshot, $"Actualizado {snapshot.Timestamp:HH:mm:ss} • {snapshot.UserConnections} usuario(s) • {snapshot.SystemCount} sistema");
        }
        catch (Exception ex)
        {
            return (false, snapshot, ex.Message);
        }
        finally
        {
            TryDeleteFile(cnfFile);
        }
    }

    private static string ClassifyOperation(string command, string sql)
    {
        if (string.Equals(command, "Sleep", StringComparison.OrdinalIgnoreCase))
            return "SLEEP";

        if (string.Equals(command, "Binlog Dump", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(command, "Binlog Dump GTID", StringComparison.OrdinalIgnoreCase))
            return "REPLICATION";

        if (!string.IsNullOrWhiteSpace(sql))
        {
            string trimmed = sql.TrimStart();
            // Strip leading SQL block comments like /* ... */
            while (trimmed.StartsWith("/*", StringComparison.Ordinal))
            {
                int end = trimmed.IndexOf("*/", 2, StringComparison.Ordinal);
                if (end < 0) break;
                trimmed = trimmed[(end + 2)..].TrimStart();
            }

            int spaceIdx = trimmed.IndexOfAny(new[] { ' ', '\t', '(', ';', '\r', '\n' });
            string firstWord = (spaceIdx > 0 ? trimmed[..spaceIdx] : trimmed).ToUpperInvariant();

            switch (firstWord)
            {
                case "SELECT":
                case "WITH":
                    return "SELECT";
                case "INSERT":
                case "UPDATE":
                case "DELETE":
                case "REPLACE":
                case "ALTER":
                case "CREATE":
                case "DROP":
                case "TRUNCATE":
                case "LOCK":
                case "UNLOCK":
                case "RENAME":
                case "CALL":
                case "SHOW":
                case "SET":
                case "COMMIT":
                case "ROLLBACK":
                case "BEGIN":
                case "START":
                case "DESCRIBE":
                case "EXPLAIN":
                    return firstWord == "WITH" ? "SELECT" : firstWord;
            }
        }

        return string.IsNullOrWhiteSpace(command) ? "OTRO" : command.ToUpperInvariant();
    }

    public async Task<(bool Success, List<string> Databases, string Message)> TestConnectionAndListDatabasesAsync(
        BackupConfig config,
        CancellationToken ct = default)
    {
        if (!MySqlDetector.IsValidBinDir(config.MySqlBinDir))
        {
            return (false, new List<string>(),
                "No se encontró mysql.exe y mysqldump.exe en la carpeta indicada.");
        }

        string mysqlExe = MySqlDetector.GetMySqlExe(config.MySqlBinDir);
        string? cnfFile = null;

        try
        {
            cnfFile = CreateTempDefaultsFile(config);
            var psi = new ProcessStartInfo
            {
                FileName = mysqlExe,
                Arguments = $"--defaults-extra-file=\"{cnfFile}\" --batch --skip-column-names -e \"SHOW DATABASES;\"",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };

            using var process = new Process { StartInfo = psi };
            process.Start();

            var stdoutTask = process.StandardOutput.ReadToEndAsync(ct);
            var stderrTask = process.StandardError.ReadToEndAsync(ct);

            await process.WaitForExitAsync(ct);

            string stdout = await stdoutTask;
            string stderr = await stderrTask;

            if (process.ExitCode != 0)
            {
                string err = string.IsNullOrWhiteSpace(stderr)
                    ? $"mysql.exe terminó con código {process.ExitCode}"
                    : stderr.Trim();
                return (false, new List<string>(), err);
            }

            var dbs = stdout
                .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(d => d.Trim())
                .Where(d => !string.IsNullOrWhiteSpace(d))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(d => d, StringComparer.OrdinalIgnoreCase)
                .ToList();

            return (true, dbs, $"Conexión exitosa. {dbs.Count} base(s) de datos encontrada(s).");
        }
        catch (Exception ex)
        {
            return (false, new List<string>(), ex.Message);
        }
        finally
        {
            TryDeleteFile(cnfFile);
        }
    }

    public async Task<BackupRunRecord> RunBackupAsync(
        BackupConfig config,
        string trigger = "Manual",
        IProgress<string>? progress = null,
        CancellationToken ct = default)
    {
        var start = DateTime.Now;
        string timestamp = start.ToString("yyyyMMdd_HHmmss");
        string logPath = HistoryStore.CreateLogFilePath(start);
        var logBuffer = new StringBuilder();

        void Log(string message)
        {
            string line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}";
            logBuffer.AppendLine(line);
            OnLog?.Invoke(line);
            progress?.Report(message);
        }

        var record = new BackupRunRecord
        {
            StartTime = start,
            Trigger = trigger,
            LogFilePath = logPath
        };

        string? cnfFile = null;
        string? tempFolder = null;

        try
        {
            Log($"=== Iniciando respaldo ({trigger}) ===");
            Log($"Servidor: {config.Host}:{config.Port} | Usuario: {config.Username}");
            Log(config.RemoveDefiner ? "Opciones SQL: quitar DEFINER activo" : "Opciones SQL: conservar DEFINER original");
            Log(config.IncludeUseDatabase ? "Opciones SQL: incluir sentencia USE / CREATE DATABASE" : "Opciones SQL: omitir sentencia USE / CREATE DATABASE");

            if (!MySqlDetector.IsValidBinDir(config.MySqlBinDir))
                throw new InvalidOperationException($"No se encontró mysql.exe / mysqldump.exe en: {config.MySqlBinDir}");

            if (string.IsNullOrWhiteSpace(config.PrimaryBackupDir))
                throw new InvalidOperationException("No se ha configurado la carpeta principal de respaldos.");

            Directory.CreateDirectory(config.PrimaryBackupDir);

            // 1. Discover databases
            Log("Consultando lista de bases de datos...");
            var (okConn, databases, msgConn) = await TestConnectionAndListDatabasesAsync(config, ct);
            if (!okConn)
                throw new InvalidOperationException($"Error de conexión: {msgConn}");

            var targetDbs = new List<(string Name, DbBackupMode Mode)>();
            foreach (var db in databases)
            {
                var mode = config.GetRuleForDatabase(db);
                if (mode != DbBackupMode.Exclude)
                    targetDbs.Add((db, mode));
            }

            if (targetDbs.Count == 0)
                throw new InvalidOperationException("No hay bases de datos seleccionadas para respaldar.");

            Log($"Bases de datos a respaldar: {targetDbs.Count}");

            // 2. Prepare temp folder & credentials file
            tempFolder = Path.Combine(config.PrimaryBackupDir, timestamp);
            Directory.CreateDirectory(tempFolder);
            cnfFile = CreateTempDefaultsFile(config);

            string dumpExe = MySqlDetector.GetMySqlDumpExe(config.MySqlBinDir);

            // 3. Dump each DB
            foreach (var (dbName, mode) in targetDbs)
            {
                ct.ThrowIfCancellationRequested();

                var detail = new DatabaseBackupDetail
                {
                    DatabaseName = dbName,
                    Mode = mode
                };

                var dbSw = Stopwatch.StartNew();
                string sqlFile = Path.Combine(tempFolder, $"{SanitizeFileName(dbName)}.sql");
                string modeLabel = mode == DbBackupMode.SchemaOnly ? "solo estructura" : "completa";
                Log($"Respaldando '{dbName}' ({modeLabel})...");

                var args = new StringBuilder();
                args.Append($"--defaults-extra-file=\"{cnfFile}\" ");
                args.Append("--events --routines --single-transaction --quick ");
                if (mode == DbBackupMode.SchemaOnly)
                    args.Append("--no-data ");
                if (config.IncludeUseDatabase)
                    args.Append($"--databases \"{dbName}\"");
                else
                    args.Append($"\"{dbName}\"");

                var psi = new ProcessStartInfo
                {
                    FileName = dumpExe,
                    Arguments = args.ToString(),
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    StandardErrorEncoding = Encoding.UTF8
                };

                try
                {
                    using var process = new Process { StartInfo = psi };
                    process.Start();

                    await using (var fs = new FileStream(sqlFile, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true))
                    {
                        Task copyTask;
                        if (config.RemoveDefiner)
                        {
                            copyTask = Task.Run(async () =>
                            {
                                var utf8NoBom = new UTF8Encoding(false);
                                using var reader = new StreamReader(process.StandardOutput.BaseStream, utf8NoBom, detectEncodingFromByteOrderMarks: false, bufferSize: 65536, leaveOpen: true);
                                using var writer = new StreamWriter(fs, utf8NoBom, bufferSize: 65536, leaveOpen: true) { NewLine = "\n" };

                                string? line;
                                while ((line = await reader.ReadLineAsync(ct)) != null)
                                {
                                    await writer.WriteLineAsync(StripDefinerFromLine(line));
                                }
                                await writer.FlushAsync(ct);
                            }, ct);
                        }
                        else
                        {
                            copyTask = process.StandardOutput.BaseStream.CopyToAsync(fs, ct);
                        }

                        var stderrTask = process.StandardError.ReadToEndAsync(ct);

                        await Task.WhenAll(copyTask, stderrTask);
                        await process.WaitForExitAsync(ct);

                        string stderr = stderrTask.Result;
                        dbSw.Stop();
                        detail.DurationSeconds = dbSw.Elapsed.TotalSeconds;

                        if (process.ExitCode != 0)
                        {
                            detail.Success = false;
                            detail.ErrorMessage = string.IsNullOrWhiteSpace(stderr)
                                ? $"mysqldump salió con código {process.ExitCode}"
                                : stderr.Trim();
                            record.DatabasesFailed++;
                            Log($"ERROR en '{dbName}': {detail.ErrorMessage}");
                        }
                        else
                        {
                            detail.Success = true;
                            detail.SizeBytes = fs.Length;
                            record.DatabasesBackedUp++;
                            Log($"OK '{dbName}' ({HistoryStore.FormatBytes(detail.SizeBytes)}, {detail.DurationSeconds:F1}s)");
                        }
                    }
                }
                catch (Exception ex)
                {
                    dbSw.Stop();
                    detail.DurationSeconds = dbSw.Elapsed.TotalSeconds;
                    detail.Success = false;
                    detail.ErrorMessage = ex.Message;
                    record.DatabasesFailed++;
                    Log($"ERROR en '{dbName}': {ex.Message}");
                }

                record.Details.Add(detail);
            }

            // 4. Compress into .zip using native .NET ZipFile
            string zipPath = Path.Combine(config.PrimaryBackupDir, $"{timestamp}.zip");
            var sqlFiles = Directory.GetFiles(tempFolder, "*.sql");
            if (sqlFiles.Length == 0 || record.DatabasesBackedUp == 0)
                throw new InvalidOperationException("No se generó ningún archivo .sql válido para comprimir.");

            Log($"Comprimiendo {sqlFiles.Length} archivo(s) en {Path.GetFileName(zipPath)}...");
            TryDeleteFile(zipPath);

            await Task.Run(() =>
            {
                using var archive = ZipFile.Open(zipPath, ZipArchiveMode.Create);
                foreach (var file in sqlFiles)
                {
                    archive.CreateEntryFromFile(file, Path.GetFileName(file), CompressionLevel.Optimal);
                }
            }, ct);

            var zipInfo = new FileInfo(zipPath);
            if (!zipInfo.Exists || zipInfo.Length == 0)
                throw new IOException("El archivo ZIP resultante no se creó o está vacío.");

            record.ZipFilePath = zipPath;
            record.ZipSizeBytes = zipInfo.Length;
            Log($"ZIP creado: {zipPath} ({HistoryStore.FormatBytes(zipInfo.Length)})");

            // 5. Remove temp folder after verifying zip exists
            Log("Eliminando carpeta temporal...");
            TryDeleteDirectory(tempFolder);
            tempFolder = null;

            // 6. Optional secondary destination copy
            if (!string.IsNullOrWhiteSpace(config.SecondaryBackupDir))
            {
                try
                {
                    Directory.CreateDirectory(config.SecondaryBackupDir);
                    string destPath = Path.Combine(config.SecondaryBackupDir, Path.GetFileName(zipPath));
                    Log($"Copiando respaldo a destino secundario: {destPath}");
                    await Task.Run(() => File.Copy(zipPath, destPath, true), ct);
                    record.SecondaryCopyPath = destPath;
                    Log("Copia secundaria completada.");
                }
                catch (Exception ex)
                {
                    Log($"ADVERTENCIA: No se pudo copiar al destino secundario: {ex.Message}");
                }
            }

            // 7. Retention cleanup
            int deletedPrimary = ApplyRetention(config.PrimaryBackupDir, config.RetentionMode, config.RetentionValue, Log);
            int deletedSecondary = 0;
            if (!string.IsNullOrWhiteSpace(config.SecondaryBackupDir) && Directory.Exists(config.SecondaryBackupDir))
            {
                deletedSecondary = ApplyRetention(config.SecondaryBackupDir, config.RetentionMode, config.RetentionValue, Log);
            }
            record.DeletedOldBackups = deletedPrimary + deletedSecondary;

            // 8. Final status
            record.Success = record.DatabasesFailed == 0;
            record.EndTime = DateTime.Now;
            record.Summary = record.Success
                ? $"OK: {record.DatabasesBackedUp} DBs, {HistoryStore.FormatBytes(record.ZipSizeBytes)}"
                : $"Parcial: {record.DatabasesBackedUp} OK, {record.DatabasesFailed} con error";

            Log($"=== Respaldo finalizado: {record.Summary} ({record.DurationSeconds:F1}s) ===");
        }
        catch (OperationCanceledException)
        {
            record.Success = false;
            record.EndTime = DateTime.Now;
            record.Summary = "Cancelado por el usuario";
            Log("Respaldo cancelado.");
        }
        catch (Exception ex)
        {
            record.Success = false;
            record.EndTime = DateTime.Now;
            record.Summary = $"Error: {ex.Message}";
            Log($"ERROR CRÍTICO: {ex.Message}");
        }
        finally
        {
            TryDeleteFile(cnfFile);
            if (!string.IsNullOrEmpty(tempFolder))
                TryDeleteDirectory(tempFolder);

            try
            {
                File.WriteAllText(logPath, logBuffer.ToString(), Encoding.UTF8);
            }
            catch { }

            HistoryStore.Append(record);
            HistoryStore.CleanOldLogs();
        }

        return record;
    }

    private static int ApplyRetention(string folder, RetentionMode mode, int value, Action<string> log)
    {
        if (value <= 0 || !Directory.Exists(folder))
            return 0;

        int deleted = 0;
        try
        {
            var zips = new DirectoryInfo(folder)
                .GetFiles("*.zip")
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .ToList();

            if (mode == RetentionMode.ByCount)
            {
                for (int i = value; i < zips.Count; i++)
                {
                    try
                    {
                        log($"Retención (cantidad): eliminando {zips[i].Name} de {folder}");
                        zips[i].Delete();
                        deleted++;
                    }
                    catch (Exception ex)
                    {
                        log($"No se pudo eliminar {zips[i].Name}: {ex.Message}");
                    }
                }
            }
            else
            {
                var cutoff = DateTime.UtcNow.AddDays(-value);
                foreach (var zip in zips)
                {
                    if (zip.LastWriteTimeUtc < cutoff)
                    {
                        try
                        {
                            log($"Retención (días): eliminando {zip.Name} de {folder}");
                            zip.Delete();
                            deleted++;
                        }
                        catch (Exception ex)
                        {
                            log($"No se pudo eliminar {zip.Name}: {ex.Message}");
                        }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            log($"Error aplicando retención en {folder}: {ex.Message}");
        }

        return deleted;
    }

    private static string SanitizeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        return new string(name.Select(c => invalid.Contains(c) ? '_' : c).ToArray());
    }
}
