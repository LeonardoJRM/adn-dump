namespace ADNBackup.Models;

public enum BackupFeasibility
{
    Optimal = 0,
    Caution = 1,
    NotRecommended = 2
}

public class ProcessListEntry
{
    public long Id { get; set; }
    public string User { get; set; } = string.Empty;
    public string Host { get; set; } = string.Empty;
    public string Database { get; set; } = string.Empty;
    public string Command { get; set; } = string.Empty;
    public int TimeSeconds { get; set; }
    public string State { get; set; } = string.Empty;
    public string Info { get; set; } = string.Empty;
    public string OperationType { get; set; } = "SLEEP";

    public bool IsSleep => string.Equals(Command, "Sleep", StringComparison.OrdinalIgnoreCase);

    public bool IsSystemThread =>
        string.Equals(User, "system user", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(User, "event_scheduler", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(Command, "Daemon", StringComparison.OrdinalIgnoreCase);

    public bool IsUserActive => !IsSleep && !IsSystemThread;

    public bool IsWriteOperation => IsUserActive && OperationType is "INSERT" or "UPDATE" or "DELETE" or "REPLACE";

    public bool IsDdlOrLock => IsUserActive && OperationType is "ALTER" or "DROP" or "CREATE" or "TRUNCATE" or "LOCK" or "RENAME";

    public bool IsReadOperation => IsUserActive && OperationType is "SELECT" or "SHOW" or "DESCRIBE" or "EXPLAIN";
}

public class ServerActivitySnapshot
{
    public DateTime Timestamp { get; set; } = DateTime.Now;
    public List<ProcessListEntry> Entries { get; set; } = new();

    public int TotalConnections => Entries.Count;
    public int SystemCount => Entries.Count(e => e.IsSystemThread);
    public int UserConnections => Entries.Count(e => !e.IsSystemThread);
    public int SleepCount => Entries.Count(e => !e.IsSystemThread && e.IsSleep);
    public int ActiveCount => Entries.Count(e => e.IsUserActive);
    public int WriteCount => Entries.Count(e => e.IsWriteOperation);
    public int ReadCount => Entries.Count(e => e.IsReadOperation);
    public int DdlOrLockCount => Entries.Count(e => e.IsDdlOrLock);
    public int LongRunningCount => Entries.Count(e => e.IsUserActive && e.TimeSeconds >= 10);

    public BackupFeasibility Feasibility { get; set; } = BackupFeasibility.Optimal;
    public string FeasibilityTitle { get; set; } = "ÓPTIMO";
    public string FeasibilityReason { get; set; } = "Sin escrituras ni bloqueos activos.";

    public Dictionary<string, int> GetOperationCounts()
    {
        return Entries
            .GroupBy(e => e.OperationType, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(g => g.Key == "DELETE" || g.Key == "UPDATE" || g.Key == "INSERT" || g.Key == "ALTER" || g.Key == "DROP" ? 1 : 0)
            .ThenByDescending(g => g.Count())
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);
    }

    public void EvaluateFeasibility()
    {
        var longWrites = Entries.Count(e => (e.IsWriteOperation || e.IsDdlOrLock) && e.TimeSeconds >= 15);

        if (DdlOrLockCount > 0)
        {
            Feasibility = BackupFeasibility.NotRecommended;
            FeasibilityTitle = "NO RECOMENDADO";
            FeasibilityReason = $"{DdlOrLockCount} operación(es) DDL/bloqueo en curso.";
        }
        else if (longWrites > 0)
        {
            Feasibility = BackupFeasibility.NotRecommended;
            FeasibilityTitle = "NO RECOMENDADO";
            FeasibilityReason = $"{longWrites} escritura(s) pesada(s) (>15s) activa(s).";
        }
        else if (WriteCount >= 3)
        {
            Feasibility = BackupFeasibility.NotRecommended;
            FeasibilityTitle = "NO RECOMENDADO";
            FeasibilityReason = $"{WriteCount} operaciones de escritura simultáneas.";
        }
        else if (WriteCount > 0 || LongRunningCount > 0 || ActiveCount >= 4)
        {
            Feasibility = BackupFeasibility.Caution;
            FeasibilityTitle = "PRECAUCIÓN";
            var reasons = new List<string>();
            if (WriteCount > 0) reasons.Add($"{WriteCount} escritura(s)");
            if (LongRunningCount > 0) reasons.Add($"{LongRunningCount} consulta(s) lenta(s) ≥10s");
            if (ActiveCount >= 4) reasons.Add($"{ActiveCount} procesos activos");
            FeasibilityReason = string.Join(" • ", reasons);
        }
        else
        {
            Feasibility = BackupFeasibility.Optimal;
            FeasibilityTitle = "ÓPTIMO";
            FeasibilityReason = ActiveCount == 0
                ? (SleepCount > 0 ? $"Sin operaciones activas ({SleepCount} en sleep)." : "Sin operaciones de usuario activas.")
                : $"{ActiveCount} lectura(s) rápida(s), sin escrituras.";
        }
    }
}
