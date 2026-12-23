using System.Diagnostics;
using System.Security;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ADNBackup.Models;

namespace ADNBackup.Services;

public static class TaskSchedulerService
{
    public static ScheduledTaskStatus GetStatus(string taskName)
    {
        var status = new ScheduledTaskStatus();
        if (string.IsNullOrWhiteSpace(taskName))
            return status;

        // Primary method: PowerShell Get-ScheduledTask + Get-ScheduledTaskInfo as JSON
        // (100% independent of Windows UI language: Spanish / English / etc.)
        var psStatus = TryGetStatusViaPowerShell(taskName);
        if (psStatus != null)
            return psStatus;

        // Fallback: schtasks.exe
        var (code, output, error) = RunSchtasks($"/Query /TN \"{taskName}\" /FO LIST /V");
        string combined = $"{output}\n{error}";

        if (combined.Contains("Acceso denegado", StringComparison.OrdinalIgnoreCase) ||
            combined.Contains("Access is denied", StringComparison.OrdinalIgnoreCase))
        {
            status.Exists = true;
            status.Enabled = true;
            status.StateText = "Requiere Admin";
            status.NextRunTime = "Ejecuta como Administrador";
            return status;
        }

        if (code != 0 || string.IsNullOrWhiteSpace(output))
        {
            status.Exists = false;
            status.StateText = "No configurada";
            return status;
        }

        status.Exists = true;
        string state = ExtractField(output, "Status", "Estado");
        status.Enabled = !state.Contains("Disabled", StringComparison.OrdinalIgnoreCase) &&
                         !state.Contains("Deshabilitado", StringComparison.OrdinalIgnoreCase);
        status.StateText = string.IsNullOrWhiteSpace(state)
            ? (status.Enabled ? "Activa" : "Deshabilitada")
            : state;

        string next = ExtractField(output, "Next Run Time", "Próxima ejecución", "Hora próxima ejecución");
        string last = ExtractField(output, "Last Run Time", "Última ejecución", "Hora última ejecución");
        string result = ExtractField(output, "Last Result", "Último resultado");
        string action = ExtractField(output, "Task To Run", "Tarea que se ejecutará");

        status.NextRunTime = string.IsNullOrWhiteSpace(next) ? "-" : next;
        status.LastRunTime = string.IsNullOrWhiteSpace(last) ? "-" : last;
        status.LastResult = string.IsNullOrWhiteSpace(result) ? "-" : result;
        status.ActionCommand = action;
        return status;
    }

    private static ScheduledTaskStatus? TryGetStatusViaPowerShell(string taskName)
    {
        try
        {
            string escaped = taskName.Replace("'", "''");
            string script = $$"""
                $ErrorActionPreference = 'Stop'
                try {
                    $t = Get-ScheduledTask -TaskName '{{escaped}}'
                    $i = Get-ScheduledTaskInfo -TaskName '{{escaped}}'
                    $next = if ($i.NextRunTime) { $i.NextRunTime.ToString('dd/MM/yyyy HH:mm') } else { '-' }
                    $last = if ($i.LastRunTime -and $i.LastRunTime.Year -gt 2000) { $i.LastRunTime.ToString('dd/MM/yyyy HH:mm') } else { '-' }
                    $resHex = '0x{0:X}' -f $i.LastTaskResult
                    $act = ($t.Actions | Select-Object -First 1)
                    $cmd = if ($act) { "$($act.Execute) $($act.Arguments)".Trim() } else { '' }
                    [PSCustomObject]@{
                        Status = 'OK'
                        State = $t.State.ToString()
                        NextRunTime = $next
                        LastRunTime = $last
                        LastResult = $resHex
                        ActionCommand = $cmd
                    } | ConvertTo-Json -Compress
                } catch {
                    $msg = $_.Exception.Message
                    if ($msg -match 'Access is denied|Acceso denegado|0x80070005') {
                        [PSCustomObject]@{ Status = 'ACCESS_DENIED' } | ConvertTo-Json -Compress
                    } else {
                        [PSCustomObject]@{ Status = 'NOT_FOUND' } | ConvertTo-Json -Compress
                    }
                }
                """;

            string encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
            var psi = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-NoProfile -NonInteractive -EncodedCommand {encoded}",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };

            using var process = Process.Start(psi);
            if (process == null) return null;

            string stdout = process.StandardOutput.ReadToEnd().Trim();
            process.WaitForExit(8000);
            if (string.IsNullOrWhiteSpace(stdout)) return null;

            using var doc = JsonDocument.Parse(stdout);
            var root = doc.RootElement;
            string qStatus = root.TryGetProperty("Status", out var sp) ? sp.GetString() ?? "" : "";

            if (qStatus == "ACCESS_DENIED")
            {
                return new ScheduledTaskStatus
                {
                    Exists = true,
                    Enabled = true,
                    StateText = "Requiere Admin",
                    NextRunTime = "Ejecuta como Administrador",
                    LastRunTime = "-",
                    LastResult = "-"
                };
            }

            if (qStatus == "NOT_FOUND")
            {
                return new ScheduledTaskStatus
                {
                    Exists = false,
                    Enabled = false,
                    StateText = "No configurada",
                    NextRunTime = "-",
                    LastRunTime = "-",
                    LastResult = "-"
                };
            }

            if (qStatus == "OK")
            {
                string state = root.TryGetProperty("State", out var stp) ? stp.GetString() ?? "" : "";
                bool enabled = !string.Equals(state, "Disabled", StringComparison.OrdinalIgnoreCase);

                return new ScheduledTaskStatus
                {
                    Exists = true,
                    Enabled = enabled,
                    StateText = enabled ? (state.Equals("Running", StringComparison.OrdinalIgnoreCase) ? "Ejecutando" : "Activa") : "Pausada",
                    NextRunTime = root.TryGetProperty("NextRunTime", out var np) ? np.GetString() ?? "-" : "-",
                    LastRunTime = root.TryGetProperty("LastRunTime", out var lp) ? lp.GetString() ?? "-" : "-",
                    LastResult = root.TryGetProperty("LastResult", out var rp) ? rp.GetString() ?? "-" : "-",
                    ActionCommand = root.TryGetProperty("ActionCommand", out var ap) ? ap.GetString() ?? "" : ""
                };
            }
        }
        catch
        {
            // Fall back to schtasks.exe
        }

        return null;
    }

    public static (bool Success, string Message) CreateOrUpdateTask(BackupConfig config, string exePath)
    {
        if (string.IsNullOrWhiteSpace(config.ScheduledTaskName))
            return (false, "El nombre de la tarea no puede estar vacío.");

        if (!TimeSpan.TryParse(config.ScheduleTime, out var startTime))
            startTime = new TimeSpan(2, 0, 0);

        string xmlPath = Path.Combine(Path.GetTempPath(), $"adn_task_{Guid.NewGuid():N}.xml");
        try
        {
            string xml = BuildTaskXml(config, exePath, startTime);
            File.WriteAllText(xmlPath, xml, Encoding.Unicode);

            var (code, output, error) = RunSchtasks($"/Create /TN \"{config.ScheduledTaskName}\" /XML \"{xmlPath}\" /F");
            if (code != 0)
            {
                string detail = string.IsNullOrWhiteSpace(error) ? output : error;
                return (false, $"No se pudo registrar la tarea (código {code}): {detail.Trim()}\nIntenta ejecutar la aplicación como Administrador.");
            }

            return (true, $"Tarea '{config.ScheduledTaskName}' creada/actualizada correctamente.");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
        finally
        {
            try
            {
                if (File.Exists(xmlPath))
                    File.Delete(xmlPath);
            }
            catch { }
        }
    }

    public static (bool Success, string Message) SetEnabled(string taskName, bool enable)
    {
        string flag = enable ? "/Enable" : "/Disable";
        var (code, output, error) = RunSchtasks($"/Change /TN \"{taskName}\" {flag}");
        if (code != 0)
        {
            string detail = string.IsNullOrWhiteSpace(error) ? output : error;
            return (false, $"No se pudo {(enable ? "activar" : "desactivar")} la tarea: {detail.Trim()}");
        }
        return (true, enable ? "Tarea activada." : "Tarea desactivada.");
    }

    public static (bool Success, string Message) DeleteTask(string taskName)
    {
        var (code, output, error) = RunSchtasks($"/Delete /TN \"{taskName}\" /F");
        if (code != 0)
        {
            string detail = string.IsNullOrWhiteSpace(error) ? output : error;
            return (false, $"No se pudo eliminar la tarea: {detail.Trim()}");
        }
        return (true, $"Tarea '{taskName}' eliminada.");
    }

    private static string BuildTaskXml(BackupConfig config, string exePath, TimeSpan startTime)
    {
        var startBoundary = DateTime.Today.Add(startTime).ToString("yyyy-MM-ddTHH:mm:ss");
        string escapedExe = SecurityElement.Escape(exePath) ?? exePath;
        string escapedWorkDir = SecurityElement.Escape(Path.GetDirectoryName(exePath) ?? string.Empty) ?? string.Empty;

        string triggerXml;
        if (config.ScheduleFrequency == ScheduleFrequency.Daily)
        {
            triggerXml = $"""
                <CalendarTrigger>
                  <StartBoundary>{startBoundary}</StartBoundary>
                  <Enabled>true</Enabled>
                  <ScheduleByDay>
                    <DaysInterval>1</DaysInterval>
                  </ScheduleByDay>
                </CalendarTrigger>
            """;
        }
        else if (config.ScheduleFrequency == ScheduleFrequency.Weekly)
        {
            var days = config.ScheduleDays.Count > 0
                ? config.ScheduleDays
                : new List<DayOfWeek> { DayOfWeek.Monday };

            var dayTags = string.Join("\n", days.Distinct().Select(d => $"        <{d} />"));
            triggerXml = $"""
                <CalendarTrigger>
                  <StartBoundary>{startBoundary}</StartBoundary>
                  <Enabled>true</Enabled>
                  <ScheduleByWeek>
                    <DaysOfWeek>
            {dayTags}
                    </DaysOfWeek>
                    <WeeksInterval>1</WeeksInterval>
                  </ScheduleByWeek>
                </CalendarTrigger>
            """;
        }
        else
        {
            int hours = Math.Clamp(config.ScheduleEveryHours, 1, 23);
            triggerXml = $"""
                <CalendarTrigger>
                  <Repetition>
                    <Interval>PT{hours}H</Interval>
                    <Duration>P1D</Duration>
                    <StopAtDurationEnd>false</StopAtDurationEnd>
                  </Repetition>
                  <StartBoundary>{startBoundary}</StartBoundary>
                  <Enabled>true</Enabled>
                  <ScheduleByDay>
                    <DaysInterval>1</DaysInterval>
                  </ScheduleByDay>
                </CalendarTrigger>
            """;
        }

        return $"""
            <?xml version="1.0" encoding="UTF-16"?>
            <Task version="1.4" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <RegistrationInfo>
                <Description>Respaldo automatizado de bases de datos ADN (MariaDB/MySQL)</Description>
              </RegistrationInfo>
              <Triggers>
            {triggerXml}
              </Triggers>
              <Principals>
                <Principal id="Author">
                  <UserId>S-1-5-18</UserId>
                  <RunLevel>HighestAvailable</RunLevel>
                </Principal>
              </Principals>
              <Settings>
                <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
                <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
                <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
                <AllowHardTerminate>true</AllowHardTerminate>
                <StartWhenAvailable>true</StartWhenAvailable>
                <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>
                <AllowStartOnDemand>true</AllowStartOnDemand>
                <Enabled>true</Enabled>
                <Hidden>false</Hidden>
                <ExecutionTimeLimit>PT2H</ExecutionTimeLimit>
                <Priority>7</Priority>
              </Settings>
              <Actions Context="Author">
                <Exec>
                  <Command>{escapedExe}</Command>
                  <Arguments>--run</Arguments>
                  <WorkingDirectory>{escapedWorkDir}</WorkingDirectory>
                </Exec>
              </Actions>
            </Task>
            """;
    }

    private static string ExtractField(string text, params string[] possibleLabels)
    {
        foreach (var line in text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            foreach (var label in possibleLabels)
            {
                var match = Regex.Match(line, $@"^\s*{Regex.Escape(label)}\s*:\s*(.+)$", RegexOptions.IgnoreCase);
                if (match.Success)
                    return match.Groups[1].Value.Trim();
            }
        }
        return string.Empty;
    }

    private static (int ExitCode, string StdOut, string StdErr) RunSchtasks(string arguments)
    {
        var psi = new ProcessStartInfo
        {
            FileName = "schtasks.exe",
            Arguments = arguments,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        using var process = Process.Start(psi);
        if (process == null)
            return (-1, string.Empty, "No se pudo iniciar schtasks.exe");

        string stdout = process.StandardOutput.ReadToEnd();
        string stderr = process.StandardError.ReadToEnd();
        process.WaitForExit();
        return (process.ExitCode, stdout, stderr);
    }
}
