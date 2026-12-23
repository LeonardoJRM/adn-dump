using ADNBackup.Services;

namespace ADNBackup.UI;

public class UpdateDialog : Form
{
    private readonly UpdateInfo _update;
    private readonly ProgressBar _progressBar;
    private readonly Label _lblStatus;
    private readonly RoundedButton _btnInstall;
    private readonly RoundedButton _btnLater;
    private CancellationTokenSource? _cts;
    private bool _downloading;

    public UpdateDialog(UpdateInfo update)
    {
        _update = update;

        Text = "Actualización disponible — ADN Backup Manager";
        Icon = Theme.LoadAppIcon();
        Size = new Size(500, 404);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        BackColor = Theme.BgWindow;
        ForeColor = Theme.TextPrimary;
        Font = Theme.FontBody;
        DoubleBuffered = true;

        var card = new CardPanel
        {
            Location = new Point(20, 20),
            Size = new Size(444, 326),
            AccentTopColor = Theme.Primary
        };

        var lblTitle = new Label
        {
            Text = $"Nueva versión disponible: {_update.TagName}",
            Font = Theme.FontSection,
            ForeColor = Theme.TextPrimary,
            BackColor = Theme.BgCard,
            Location = new Point(22, 20),
            AutoSize = true
        };

        string sizeText = _update.AssetSizeBytes > 0
            ? $" • {HistoryStore.FormatBytes(_update.AssetSizeBytes)}"
            : string.Empty;

        var lblVersion = new Label
        {
            Text = $"Instalada: v{UpdateService.CurrentVersionText}  →  Nueva: v{_update.Version}{sizeText}",
            Font = Theme.FontSubtitle,
            ForeColor = Theme.TextSecondary,
            BackColor = Theme.BgCard,
            Location = new Point(22, 46),
            AutoSize = true
        };

        var lblNotesTitle = new Label
        {
            Text = "Notas de la versión:",
            Font = Theme.FontBodyBold,
            ForeColor = Theme.TextSecondary,
            BackColor = Theme.BgCard,
            Location = new Point(22, 76),
            AutoSize = true
        };

        var notesBox = new Panel
        {
            Location = new Point(22, 98),
            Size = new Size(400, 114),
            BackColor = Theme.BgConsole,
            Padding = new Padding(10, 8, 10, 8)
        };

        var txtNotes = new TextBox
        {
            Dock = DockStyle.Fill,
            BorderStyle = BorderStyle.None,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            BackColor = Theme.BgConsole,
            ForeColor = Theme.TextPrimary,
            Font = Theme.FontBody,
            Text = string.IsNullOrWhiteSpace(_update.ReleaseNotes)
                ? "Mejoras y correcciones generales."
                : _update.ReleaseNotes.Replace("\r\n", "\n").Replace("\n", Environment.NewLine)
        };
        notesBox.Controls.Add(txtNotes);

        _lblStatus = new Label
        {
            Text = "Al instalar, la app se cerrará, actualizará el .exe y volverá a abrirse.",
            Font = Theme.FontSubtitle,
            ForeColor = Theme.TextSecondary,
            BackColor = Theme.BgCard,
            Location = new Point(22, 222),
            Size = new Size(400, 20),
            AutoEllipsis = true
        };

        _progressBar = new ProgressBar
        {
            Location = new Point(22, 246),
            Size = new Size(400, 10),
            Minimum = 0,
            Maximum = 100,
            Value = 0,
            Style = ProgressBarStyle.Continuous
        };

        _btnLater = Theme.CreateSecondaryButton("Más tarde", 120, 36);
        _btnLater.Location = new Point(92, 272);
        _btnLater.Click += (_, _) =>
        {
            if (_downloading)
            {
                _cts?.Cancel();
                return;
            }
            DialogResult = DialogResult.Cancel;
            Close();
        };

        _btnInstall = Theme.CreateButton("Descargar e instalar", Theme.Success, Theme.SuccessHover, Color.White, 198, 36);
        _btnInstall.Location = new Point(224, 272);
        _btnInstall.Click += async (_, _) => await StartDownloadAndInstallAsync();

        card.Controls.AddRange(new Control[]
        {
            lblTitle, lblVersion, lblNotesTitle, notesBox, _lblStatus, _progressBar, _btnLater, _btnInstall
        });

        Controls.Add(card);
        FormClosing += (_, e) =>
        {
            if (_downloading)
            {
                _cts?.Cancel();
                e.Cancel = false;
            }
        };
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Theme.EnableDarkTitleBar(Handle);
    }

    private async Task StartDownloadAndInstallAsync()
    {
        _downloading = true;
        _btnInstall.Enabled = false;
        _btnLater.Text = "Cancelar";
        _lblStatus.ForeColor = Theme.TextSecondary;
        _lblStatus.Text = "Descargando actualización...";
        _cts = new CancellationTokenSource();

        var progress = new Progress<int>(pct =>
        {
            _progressBar.Value = Math.Clamp(pct, 0, 100);
            _lblStatus.Text = pct < 100 ? $"Descargando... {pct}%" : "Descarga completada. Aplicando actualización...";
        });

        try
        {
            string tempExe = await UpdateService.DownloadUpdateAsync(_update, progress, _cts.Token);
            _downloading = false;
            UpdateService.LaunchUpdaterAndRestart(tempExe);
            DialogResult = DialogResult.OK;
            Application.Exit();
        }
        catch (OperationCanceledException)
        {
            _downloading = false;
            _btnInstall.Enabled = true;
            _btnLater.Text = "Más tarde";
            _progressBar.Value = 0;
            _lblStatus.ForeColor = Theme.Warning;
            _lblStatus.Text = "Descarga cancelada.";
        }
        catch (Exception ex)
        {
            _downloading = false;
            _btnInstall.Enabled = true;
            _btnLater.Text = "Cerrar";
            _progressBar.Value = 0;
            _lblStatus.ForeColor = Theme.Danger;
            _lblStatus.Text = "Error al descargar la actualización.";
            MessageBox.Show($"No se pudo descargar la actualización:\n{ex.Message}",
                "Error de actualización", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _cts?.Dispose();
            _cts = null;
        }
    }
}
