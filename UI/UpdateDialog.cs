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
        Size = new Size(740, 560);
        MinimumSize = new Size(640, 480);
        FormBorderStyle = FormBorderStyle.Sizable;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        BackColor = Theme.BgWindow;
        ForeColor = Theme.TextPrimary;
        Font = Theme.FontBody;
        DoubleBuffered = true;
        Padding = new Padding(20);

        var card = new CardPanel
        {
            Dock = DockStyle.Fill,
            AccentTopColor = Theme.Primary,
            Padding = new Padding(24, 20, 24, 20)
        };

        // Header
        var headerPanel = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 62,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Theme.BgCard
        };
        headerPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        headerPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var lblTitle = new Label
        {
            Text = $"Nueva versión disponible: {_update.TagName}",
            Font = Theme.FontPageTitle,
            ForeColor = Theme.TextPrimary,
            BackColor = Theme.BgCard,
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 4)
        };

        string sizeText = _update.AssetSizeBytes > 0
            ? $"  •  {HistoryStore.FormatBytes(_update.AssetSizeBytes)}"
            : string.Empty;

        var lblVersion = new Label
        {
            Text = $"Instalada: v{UpdateService.CurrentVersionText}   →   Nueva: v{_update.Version}{sizeText}",
            Font = Theme.FontSubtitle,
            ForeColor = Theme.TextSecondary,
            BackColor = Theme.BgCard,
            AutoSize = true,
            Margin = new Padding(0)
        };

        headerPanel.Controls.Add(lblTitle, 0, 0);
        headerPanel.Controls.Add(lblVersion, 0, 1);

        var lblNotesTitle = new Label
        {
            Text = "Notas de la versión",
            Font = Theme.FontBodyBold,
            ForeColor = Theme.TextSecondary,
            BackColor = Theme.BgCard,
            Dock = DockStyle.Top,
            Height = 28,
            TextAlign = ContentAlignment.BottomLeft,
            Padding = new Padding(0, 0, 0, 6)
        };

        // Markdown viewer inside dark console box
        var notesBox = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.BgConsole,
            Padding = new Padding(14, 12, 14, 12)
        };

        var rtbNotes = new RichTextBox
        {
            Dock = DockStyle.Fill,
            BorderStyle = BorderStyle.None,
            ReadOnly = true,
            BackColor = Theme.BgConsole,
            ForeColor = Theme.TextPrimary,
            Font = Theme.FontBody,
            ScrollBars = RichTextBoxScrollBars.Vertical,
            WordWrap = true,
            DetectUrls = true
        };
        rtbNotes.LinkClicked += (_, e) =>
        {
            if (string.IsNullOrWhiteSpace(e.LinkText)) return;
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(e.LinkText) { UseShellExecute = true });
            }
            catch { }
        };

        RenderMarkdown(rtbNotes, string.IsNullOrWhiteSpace(_update.ReleaseNotes)
            ? "Mejoras y correcciones generales."
            : _update.ReleaseNotes);

        notesBox.Controls.Add(rtbNotes);

        // Footer (status + progress + buttons)
        var footer = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 96,
            BackColor = Theme.BgCard,
            Padding = new Padding(0, 14, 0, 0)
        };

        _lblStatus = new Label
        {
            Text = "Al instalar, la app se cerrará, actualizará el .exe y volverá a abrirse automáticamente.",
            Font = Theme.FontSubtitle,
            ForeColor = Theme.TextSecondary,
            BackColor = Theme.BgCard,
            Dock = DockStyle.Top,
            Height = 22,
            AutoEllipsis = true
        };

        _progressBar = new ProgressBar
        {
            Dock = DockStyle.Top,
            Height = 8,
            Minimum = 0,
            Maximum = 100,
            Value = 0,
            Style = ProgressBarStyle.Continuous
        };

        var btnBar = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 42,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            BackColor = Theme.BgCard,
            Padding = new Padding(0, 4, 0, 0)
        };

        _btnInstall = Theme.CreateButton("Descargar e instalar", Theme.Success, Theme.SuccessHover, Color.White, 210, 38);
        _btnInstall.Margin = new Padding(0);
        _btnInstall.Click += async (_, _) => await StartDownloadAndInstallAsync();

        _btnLater = Theme.CreateSecondaryButton("Más tarde", 130, 38);
        _btnLater.Margin = new Padding(0, 0, 12, 0);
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

        btnBar.Controls.Add(_btnInstall);
        btnBar.Controls.Add(_btnLater);

        footer.Controls.Add(btnBar);
        footer.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 8, BackColor = Theme.BgCard });
        footer.Controls.Add(_progressBar);
        footer.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 6, BackColor = Theme.BgCard });
        footer.Controls.Add(_lblStatus);

        card.Controls.Add(notesBox);
        card.Controls.Add(lblNotesTitle);
        card.Controls.Add(headerPanel);
        card.Controls.Add(footer);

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

    private static void RenderMarkdown(RichTextBox rtb, string markdown)
    {
        rtb.Clear();

        var fH1 = new Font("Segoe UI", 13.5f, FontStyle.Bold);
        var fH2 = new Font("Segoe UI", 10.75f, FontStyle.Bold);
        var fH3 = new Font("Segoe UI", 9.75f, FontStyle.Bold);
        var fBody = new Font("Segoe UI", 9.5f, FontStyle.Regular);
        var fBold = new Font("Segoe UI", 9.5f, FontStyle.Bold);
        var fItalic = new Font("Segoe UI", 9.25f, FontStyle.Italic);
        var fCode = new Font("Consolas", 9.25f, FontStyle.Regular);

        var cH2 = Color.FromArgb(96, 165, 250);       // Blue 400
        var cCode = Color.FromArgb(147, 197, 253);    // Blue 300
        var cBullet = Color.FromArgb(59, 130, 246);   // Blue 500
        var cMuted = Theme.TextSecondary;
        var cText = Theme.TextPrimary;

        string[] lines = markdown.Replace("\r\n", "\n").Split('\n');
        bool inCodeBlock = false;

        foreach (string rawLine in lines)
        {
            string line = rawLine;
            string trimmed = line.TrimStart();

            if (trimmed.StartsWith("```"))
            {
                inCodeBlock = !inCodeBlock;
                continue;
            }

            if (inCodeBlock)
            {
                rtb.SelectionIndent = 16;
                AppendSegment(rtb, line + "\n", fCode, cCode);
                rtb.SelectionIndent = 0;
                continue;
            }

            if (string.IsNullOrWhiteSpace(trimmed))
            {
                rtb.SelectionIndent = 0;
                AppendSegment(rtb, "\n", fBody, cText);
                continue;
            }

            if (trimmed == "---" || trimmed == "***")
            {
                rtb.SelectionIndent = 0;
                AppendSegment(rtb, "────────────────────────────────────────────────────\n", fBody, Theme.Border);
                continue;
            }

            if (trimmed.StartsWith("### "))
            {
                rtb.SelectionIndent = 0;
                AppendInline(rtb, trimmed[4..], fH3, fH3, fCode, cText, cCode);
                AppendSegment(rtb, "\n", fBody, cText);
                continue;
            }

            if (trimmed.StartsWith("## "))
            {
                rtb.SelectionIndent = 0;
                AppendSegment(rtb, "\n", fBody, cText);
                AppendInline(rtb, trimmed[3..], fH2, fH2, fCode, cH2, cCode);
                AppendSegment(rtb, "\n", fBody, cText);
                continue;
            }

            if (trimmed.StartsWith("# "))
            {
                rtb.SelectionIndent = 0;
                AppendInline(rtb, trimmed[2..], fH1, fH1, fCode, Color.White, cCode);
                AppendSegment(rtb, "\n\n", fBody, cText);
                continue;
            }

            if (trimmed.StartsWith("> "))
            {
                rtb.SelectionIndent = 14;
                AppendSegment(rtb, "│ ", fItalic, cBullet);
                AppendInline(rtb, trimmed[2..], fItalic, fBold, fCode, cMuted, cCode);
                AppendSegment(rtb, "\n", fBody, cText);
                rtb.SelectionIndent = 0;
                continue;
            }

            if (trimmed.StartsWith("- ") || trimmed.StartsWith("* "))
            {
                int leadingSpaces = line.Length - trimmed.Length;
                rtb.SelectionIndent = leadingSpaces >= 2 ? 28 : 12;
                AppendSegment(rtb, leadingSpaces >= 2 ? "◦  " : "•  ", fBold, cBullet);
                AppendInline(rtb, trimmed[2..], fBody, fBold, fCode, cText, cCode);
                AppendSegment(rtb, "\n", fBody, cText);
                rtb.SelectionIndent = 0;
                continue;
            }

            rtb.SelectionIndent = 0;
            AppendInline(rtb, trimmed, fBody, fBold, fCode, cText, cCode);
            AppendSegment(rtb, "\n", fBody, cText);
        }

        rtb.SelectionStart = 0;
        rtb.SelectionLength = 0;
        rtb.ScrollToCaret();
    }

    private static void AppendInline(
        RichTextBox rtb,
        string text,
        Font normalFont,
        Font boldFont,
        Font codeFont,
        Color normalColor,
        Color codeColor)
    {
        int i = 0;
        while (i < text.Length)
        {
            if (text[i] == '`')
            {
                int end = text.IndexOf('`', i + 1);
                if (end > i + 1)
                {
                    AppendSegment(rtb, text.Substring(i + 1, end - i - 1), codeFont, codeColor);
                    i = end + 1;
                    continue;
                }
            }

            if (i + 1 < text.Length && text[i] == '*' && text[i + 1] == '*')
            {
                int end = text.IndexOf("**", i + 2, StringComparison.Ordinal);
                if (end > i + 2)
                {
                    AppendSegment(rtb, text.Substring(i + 2, end - i - 2), boldFont, Color.White);
                    i = end + 2;
                    continue;
                }
            }

            int nextSpecial = text.Length;
            int nextTick = text.IndexOf('`', i);
            int nextBold = text.IndexOf("**", i, StringComparison.Ordinal);
            if (nextTick >= 0 && nextTick < nextSpecial) nextSpecial = nextTick;
            if (nextBold >= 0 && nextBold < nextSpecial) nextSpecial = nextBold;

            if (nextSpecial == i)
            {
                AppendSegment(rtb, text[i].ToString(), normalFont, normalColor);
                i++;
            }
            else
            {
                AppendSegment(rtb, text.Substring(i, nextSpecial - i), normalFont, normalColor);
                i = nextSpecial;
            }
        }
    }

    private static void AppendSegment(RichTextBox rtb, string text, Font font, Color color)
    {
        rtb.SelectionStart = rtb.TextLength;
        rtb.SelectionLength = 0;
        rtb.SelectionFont = font;
        rtb.SelectionColor = color;
        rtb.AppendText(text);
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
