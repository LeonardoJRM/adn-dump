using ADNBackup.Services;
using ADNBackup.UI;

namespace ADNBackup;

internal static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        bool silentRun = args.Any(a =>
            string.Equals(a, "--run", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(a, "/run", StringComparison.OrdinalIgnoreCase));

        if (silentRun)
        {
            var config = ConfigStore.Load();
            var engine = new BackupEngine();
            var result = engine.RunBackupAsync(config, "Programado").GetAwaiter().GetResult();
            return result.Success ? 0 : 1;
        }

        ApplicationConfiguration.Initialize();

        using (var login = new LoginForm())
        {
            if (login.ShowDialog() != DialogResult.OK)
                return 0;
        }

        Application.Run(new MainForm());
        return 0;
    }
}
