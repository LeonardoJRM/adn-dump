using System.Diagnostics;
using System.Drawing.Drawing2D;
using ADNBackup.Models;
using ADNBackup.Services;

namespace ADNBackup.UI;

public class MainForm : Form
{
    private BackupConfig _config;
    private readonly BackupEngine _engine = new();
    private CancellationTokenSource? _backupCts;
    private bool _isBackingUp;

    // Navigation & Shell
    private readonly List<SidebarNavButton> _navButtons = new();
    private readonly List<Panel> _pages = new();
    private Label _lblPageTitle = null!;
    private Label _lblPageSubtitle = null!;
    private StatusPill _pillStatus = null!;
    private RoundedButton _btnRunNow = null!;

    // Summary controls
    private Label _kpiLastRun = null!;
    private Label _kpiLastRunSub = null!;
    private CardPanel _cardLastRun = null!;
    private Label _kpiNextRun = null!;
    private Label _kpiNextRunSub = null!;
    private CardPanel _cardNextRun = null!;
    private Label _kpiLastSize = null!;
    private Label _kpiLastSizeSub = null!;
    private Label _kpiDest = null!;
    private Label _kpiDestSub = null!;
    private TextBox _txtLiveLog = null!;
    private ProgressBar _progressBar = null!;
    private Label _lblLiveStatus = null!;

    // Connection & DBs controls
    private TextBox _txtBinDir = null!;
    private TextBox _txtHost = null!;
    private NumericUpDown _numPort = null!;
    private TextBox _txtUser = null!;
    private TextBox _txtPass = null!;
    private CheckBox _chkShowPass = null!;
    private Label _lblConnResult = null!;
    private DataGridView _dgvDbs = null!;

    // Destinations & Retention controls
    private TextBox _txtPrimaryDir = null!;
    private TextBox _txtSecondaryDir = null!;
    private RadioButton _rbByCount = null!;
    private RadioButton _rbByDays = null!;
    private NumericUpDown _numRetention = null!;
    private CheckBox _chkRemoveDefiner = null!;
    private CheckBox _chkIncludeUseDb = null!;

    // Schedule controls
    private StatusPill _pillTaskState = null!;
    private Label _lblTaskNext = null!;
    private Label _lblTaskLast = null!;
    private Label _lblTaskResult = null!;
    private TextBox _txtTaskName = null!;
    private RadioButton _rbDaily = null!;
    private RadioButton _rbWeekly = null!;
    private RadioButton _rbHourly = null!;
    private DateTimePicker _dtpTime = null!;
    private NumericUpDown _numEveryHours = null!;
    private FlowLayoutPanel _pnlDays = null!;
    private readonly Dictionary<DayOfWeek, CheckBox> _dayCheckboxes = new();
    private RoundedButton _btnToggleTask = null!;

    // History controls
    private DataGridView _dgvHistory = null!;
    private TextBox _txtHistoryLog = null!;
    private List<BackupRunRecord> _historyRecords = new();

    // Monitor SQL controls
    private CardPanel _cardMonFeasibility = null!;
    private Label _kpiMonTotal = null!;
    private Label _kpiMonTotalSub = null!;
    private Label _kpiMonSleep = null!;
    private Label _kpiMonSleepSub = null!;
    private Label _kpiMonActive = null!;
    private Label _kpiMonActiveSub = null!;
    private Label _kpiMonFeasibility = null!;
    private Label _kpiMonFeasibilitySub = null!;
    private FlowLayoutPanel _pnlOpChips = null!;
    private DataGridView _dgvMonitor = null!;
    private CheckBox _chkMonAutoRefresh = null!;
    private CheckBox _chkMonOnlyActive = null!;
    private Label _lblMonStatus = null!;
    private System.Windows.Forms.Timer _monitorTimer = null!;
    private ServerActivitySnapshot? _lastSnapshot;
    private bool _isRefreshingMonitor;

    private readonly (string Title, string Subtitle, string Glyph, string NavLabel)[] _pageMeta =
    {
        ("Resumen", "Estado general de tus respaldos y ejecución manual", "◫", "Resumen"),
        ("Monitor SQL en Vivo", "Usuarios activos, operaciones en curso y factibilidad de respaldo manual", "⚡", "Monitor SQL"),
        ("Conexión y Bases de Datos", "Configura MariaDB/MySQL y el modo de respaldo por base de datos", "⛁", "Conexión y DBs"),
        ("Destinos y Retención", "Carpetas de salida y limpieza automática de copias antiguas", "▤", "Destinos"),
        ("Programación", "Gestiona la tarea automática en el Programador de Windows", "◷", "Programación"),
        ("Historial y Logs", "Audita ejecuciones pasadas y consulta el detalle técnico", "≡", "Historial y Logs")
    };

    public MainForm()
    {
        _config = ConfigStore.Load();

        var workArea = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1280, 720);
        int initW = Math.Min(1120, Math.Max(820, workArea.Width - 32));
        int initH = Math.Min(740, Math.Max(520, workArea.Height - 32));

        Text = "ADN Backup Manager";
        Icon = Theme.LoadAppIcon();
        Size = new Size(initW, initH);
        MinimumSize = new Size(820, 500);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Theme.BgWindow;
        ForeColor = Theme.TextPrimary;
        Font = Theme.FontBody;
        DoubleBuffered = true;

        BuildLayout();
        LoadConfigIntoUi();
        RefreshDashboardAndHistory();
        RefreshTaskStatus();
        SwitchPage(0);

        _engine.OnLog += AppendLiveLog;
        Shown += async (_, _) => await CheckUpdatesOnStartupAsync();
        FormClosing += (_, _) => _monitorTimer?.Stop();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Theme.EnableDarkTitleBar(Handle);
    }

    private void BuildLayout()
    {
        // Sidebar (left)
        var sidebar = new Panel
        {
            Dock = DockStyle.Left,
            Width = 236,
            BackColor = Theme.BgSidebar
        };
        sidebar.Paint += (_, e) =>
        {
            using var pen = new Pen(Theme.Border, 1);
            e.Graphics.DrawLine(pen, sidebar.Width - 1, 0, sidebar.Width - 1, sidebar.Height);
        };

        // Brand badge
        var brandBox = new Panel
        {
            Location = new Point(16, 18),
            Size = new Size(40, 40),
            BackColor = Color.Transparent
        };
        brandBox.Paint += (_, e) =>
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using var path = Theme.CreateRoundedRect(new Rectangle(0, 0, 39, 39), 9);
            using var brush = new SolidBrush(Theme.Primary);
            e.Graphics.FillPath(brush, path);
            TextRenderer.DrawText(e.Graphics, "ADN", new Font("Segoe UI", 8.5f, FontStyle.Bold),
                new Rectangle(0, 0, 40, 40), Color.White,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        };

        var lblBrand = new Label
        {
            Text = "ADN Backup",
            Font = Theme.FontBrand,
            ForeColor = Theme.TextLight,
            Location = new Point(66, 15),
            AutoSize = true
        };
        var lblVer = new Label
        {
            Text = $"v{UpdateService.CurrentVersionText} • SQL Manager",
            Font = new Font("Segoe UI", 8f),
            ForeColor = Theme.TextMuted,
            Location = new Point(67, 42),
            AutoSize = true
        };

        var sep = new Panel
        {
            Location = new Point(16, 78),
            Size = new Size(203, 1),
            BackColor = Theme.Border
        };

        sidebar.Controls.AddRange(new Control[] { brandBox, lblBrand, lblVer, sep });

        int navY = 96;
        for (int i = 0; i < _pageMeta.Length; i++)
        {
            int idx = i;
            var btn = new SidebarNavButton
            {
                Text = _pageMeta[i].NavLabel,
                IconGlyph = _pageMeta[i].Glyph,
                Location = new Point(16, navY)
            };
            btn.Click += (_, _) => SwitchPage(idx);
            _navButtons.Add(btn);
            sidebar.Controls.Add(btn);
            navY += 48;
        }

        var sidebarBottom = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 54,
            Padding = new Padding(16, 0, 16, 16),
            BackColor = Theme.BgSidebar
        };

        var btnCheckUpdate = new RoundedButton
        {
            Text = "↻  Buscar actualizaciones",
            FillColor = Theme.BgTopBar,
            HoverColor = Theme.BgSidebarHover,
            ForeColor = Theme.TextPrimary,
            BorderColor = Theme.BorderStrong,
            BorderThickness = 1,
            CornerRadius = 7,
            Font = new Font("Segoe UI", 8.5f, FontStyle.Regular),
            Dock = DockStyle.Top,
            Height = 36
        };
        btnCheckUpdate.Click += async (_, _) => await CheckUpdatesInteractiveAsync(btnCheckUpdate);

        sidebarBottom.Controls.Add(btnCheckUpdate);
        sidebar.Controls.Add(sidebarBottom);

        // Main Area (right)
        var mainArea = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.BgWindow
        };

        // Top Bar (uses TableLayoutPanel so right actions NEVER collide with left title)
        var topBar = new Panel
        {
            Dock = DockStyle.Top,
            Height = 76,
            BackColor = Theme.BgTopBar,
            Padding = new Padding(24, 0, 24, 0)
        };
        topBar.Paint += (_, e) =>
        {
            using var pen = new Pen(Theme.Border, 1);
            e.Graphics.DrawLine(pen, 0, topBar.Height - 1, topBar.Width, topBar.Height - 1);
        };

        var topGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Theme.BgTopBar
        };
        topGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        topGrid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        var titleStack = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Theme.BgTopBar,
            Padding = new Padding(0, 12, 16, 10)
        };
        titleStack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        titleStack.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _lblPageTitle = new Label
        {
            Text = "Resumen",
            Font = Theme.FontPageTitle,
            ForeColor = Theme.TextPrimary,
            BackColor = Theme.BgTopBar,
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 2)
        };
        _lblPageSubtitle = new Label
        {
            Text = "",
            Font = Theme.FontSubtitle,
            ForeColor = Theme.TextSecondary,
            BackColor = Theme.BgTopBar,
            AutoSize = true,
            Margin = new Padding(1, 0, 0, 0)
        };
        titleStack.Controls.Add(_lblPageTitle, 0, 0);
        titleStack.Controls.Add(_lblPageSubtitle, 0, 1);

        var topActions = new FlowLayoutPanel
        {
            AutoSize = true,
            WrapContents = false,
            FlowDirection = FlowDirection.LeftToRight,
            Anchor = AnchorStyles.Right,
            BackColor = Theme.BgTopBar,
            Margin = new Padding(0, 18, 0, 0)
        };

        _pillStatus = new StatusPill
        {
            Size = new Size(116, 30),
            Margin = new Padding(0, 4, 12, 0)
        };
        _pillStatus.SetState("●  Listo", Theme.SuccessSoft, Theme.Success);

        _btnRunNow = Theme.CreateButton("Ejecutar respaldo ahora", Theme.Success, Theme.SuccessHover, Color.White, 222, 38);
        _btnRunNow.Margin = new Padding(0);
        _btnRunNow.Click += async (_, _) => await RunManualBackupAsync();

        topActions.Controls.Add(_pillStatus);
        topActions.Controls.Add(_btnRunNow);

        topGrid.Controls.Add(titleStack, 0, 0);
        topGrid.Controls.Add(topActions, 1, 0);
        topBar.Controls.Add(topGrid);

        // Content host
        var contentHost = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.BgWindow,
            Padding = new Padding(18, 14, 18, 14)
        };

        var pSummary = CreatePagePanel();
        var pMonitor = CreatePagePanel();
        var pConn = CreatePagePanel(autoScroll: true);
        var pDest = CreatePagePanel(autoScroll: true);
        var pSched = CreatePagePanel(autoScroll: true);
        var pHist = CreatePagePanel();

        BuildSummaryPage(pSummary);
        BuildMonitorPage(pMonitor);
        BuildConnectionPage(pConn);
        BuildDestinationsPage(pDest);
        BuildSchedulePage(pSched);
        BuildHistoryPage(pHist);

        _pages.AddRange(new[] { pSummary, pMonitor, pConn, pDest, pSched, pHist });
        foreach (var p in _pages)
            contentHost.Controls.Add(p);

        mainArea.Controls.Add(contentHost);
        mainArea.Controls.Add(topBar);

        Controls.Add(mainArea);
        Controls.Add(sidebar);
    }

    private static Panel CreatePagePanel(bool autoScroll = false) => new()
    {
        Dock = DockStyle.Fill,
        BackColor = Theme.BgWindow,
        Visible = false,
        AutoScroll = autoScroll,
        Padding = autoScroll ? new Padding(0, 0, 6, 12) : new Padding(0)
    };

    private static Label CreateFieldLabel(string text) => new()
    {
        Text = text,
        Font = Theme.FontBody,
        ForeColor = Theme.TextSecondary,
        BackColor = Theme.BgCard,
        AutoSize = true,
        Anchor = AnchorStyles.Left,
        TextAlign = ContentAlignment.MiddleLeft,
        Margin = new Padding(0, 0, 10, 0)
    };

    private void SwitchPage(int index)
    {
        for (int i = 0; i < _pages.Count; i++)
        {
            _pages[i].Visible = i == index;
            _navButtons[i].IsActive = i == index;
            _navButtons[i].Invalidate();
        }
        _lblPageTitle.Text = _pageMeta[index].Title;
        _lblPageSubtitle.Text = _pageMeta[index].Subtitle;

        if (index == 1)
        {
            _ = RefreshMonitorAsync();
            if (_chkMonAutoRefresh.Checked)
                _monitorTimer.Start();
        }
        else
        {
            _monitorTimer?.Stop();
        }
    }

    private void BuildMonitorPage(Panel page)
    {
        _monitorTimer = new System.Windows.Forms.Timer { Interval = 5000 };
        _monitorTimer.Tick += async (_, _) =>
        {
            if (_pages.Count > 1 && _pages[1].Visible && _chkMonAutoRefresh.Checked)
                await RefreshMonitorAsync();
        };

        // 4 KPI Cards
        var kpiTable = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 110,
            ColumnCount = 4,
            RowCount = 1,
            BackColor = Theme.BgWindow
        };
        for (int i = 0; i < 4; i++)
            kpiTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25f));

        var (cardTotal, lblTotal, lblTotalSub) = CreateKpiCard("CONEXIONES TOTALES", "-", "Sesiones abiertas", Theme.Primary, false);
        var (cardSleep, lblSleep, lblSleepSub) = CreateKpiCard("EN ESTADO SLEEP", "-", "Inactivas en espera", Theme.TextMuted, false);
        var (cardActive, lblActive, lblActiveSub) = CreateKpiCard("OPERACIONES ACTIVAS", "-", "Sin consultas en curso", Theme.Warning, false);
        (_cardMonFeasibility, _kpiMonFeasibility, _kpiMonFeasibilitySub) = CreateKpiCard("FACTIBILIDAD RESPALDO", "PENDIENTE", "Pulsa Actualizar", Theme.BorderStrong, true);

        _kpiMonTotal = lblTotal;
        _kpiMonTotalSub = lblTotalSub;
        _kpiMonSleep = lblSleep;
        _kpiMonSleepSub = lblSleepSub;
        _kpiMonActive = lblActive;
        _kpiMonActiveSub = lblActiveSub;

        kpiTable.Controls.Add(cardTotal, 0, 0);
        kpiTable.Controls.Add(cardSleep, 1, 0);
        kpiTable.Controls.Add(cardActive, 2, 0);
        kpiTable.Controls.Add(_cardMonFeasibility, 3, 0);

        var spacer1 = new Panel { Dock = DockStyle.Top, Height = 12, BackColor = Theme.BgWindow };

        // Toolbar + operation chips card
        var barCard = new CardPanel
        {
            Dock = DockStyle.Top,
            Height = 92,
            Padding = new Padding(16, 10, 16, 10)
        };

        var toolbar = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 36,
            ColumnCount = 4,
            RowCount = 1,
            BackColor = Theme.BgCard
        };
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 188));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

        var btnRefreshMon = Theme.CreateButton("↻ Actualizar ahora", Theme.Primary, Theme.PrimaryHover, Color.White, 178, 32);
        btnRefreshMon.Dock = DockStyle.Fill;
        btnRefreshMon.Margin = new Padding(0, 1, 12, 1);
        btnRefreshMon.Click += async (_, _) => await RefreshMonitorAsync();

        _chkMonAutoRefresh = new CheckBox
        {
            Text = "Auto-refrescar (5s)",
            AutoSize = true,
            Checked = true,
            ForeColor = Theme.TextPrimary,
            BackColor = Theme.BgCard,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 0, 16, 0)
        };
        _chkMonAutoRefresh.CheckedChanged += (_, _) =>
        {
            if (_chkMonAutoRefresh.Checked && _pages.Count > 1 && _pages[1].Visible)
                _monitorTimer.Start();
            else
                _monitorTimer.Stop();
        };

        _chkMonOnlyActive = new CheckBox
        {
            Text = "Solo activos (ocultar sleep)",
            AutoSize = true,
            Checked = false,
            ForeColor = Theme.TextPrimary,
            BackColor = Theme.BgCard,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 0, 16, 0)
        };
        _chkMonOnlyActive.CheckedChanged += (_, _) => RenderMonitorGrid();

        _lblMonStatus = new Label
        {
            Text = "Listo para consultar SHOW FULL PROCESSLIST.",
            ForeColor = Theme.TextSecondary,
            BackColor = Theme.BgCard,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleRight,
            AutoEllipsis = true
        };

        toolbar.Controls.Add(btnRefreshMon, 0, 0);
        toolbar.Controls.Add(_chkMonAutoRefresh, 1, 0);
        toolbar.Controls.Add(_chkMonOnlyActive, 2, 0);
        toolbar.Controls.Add(_lblMonStatus, 3, 0);

        _pnlOpChips = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 32,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = Theme.BgCard,
            AutoScroll = false
        };

        barCard.Controls.Add(_pnlOpChips);
        barCard.Controls.Add(toolbar);

        var spacer2 = new Panel { Dock = DockStyle.Top, Height = 12, BackColor = Theme.BgWindow };

        // Grid card
        var gridCard = new CardPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(14)
        };

        _dgvMonitor = new DataGridView { Dock = DockStyle.Fill };
        Theme.StyleDataGrid(_dgvMonitor);
        _dgvMonitor.ReadOnly = true;
        _dgvMonitor.MultiSelect = false;
        _dgvMonitor.Columns.Add(new DataGridViewTextBoxColumn { Name = "Id", HeaderText = "ID", FillWeight = 7 });
        _dgvMonitor.Columns.Add(new DataGridViewTextBoxColumn { Name = "User", HeaderText = "USUARIO", FillWeight = 11 });
        _dgvMonitor.Columns.Add(new DataGridViewTextBoxColumn { Name = "Host", HeaderText = "HOST", FillWeight = 14 });
        _dgvMonitor.Columns.Add(new DataGridViewTextBoxColumn { Name = "Db", HeaderText = "BASE DE DATOS", FillWeight = 13 });
        _dgvMonitor.Columns.Add(new DataGridViewTextBoxColumn { Name = "Op", HeaderText = "OPERACIÓN", FillWeight = 11 });
        _dgvMonitor.Columns.Add(new DataGridViewTextBoxColumn { Name = "Time", HeaderText = "TIEMPO", FillWeight = 8 });
        _dgvMonitor.Columns.Add(new DataGridViewTextBoxColumn { Name = "State", HeaderText = "ESTADO", FillWeight = 14 });
        _dgvMonitor.Columns.Add(new DataGridViewTextBoxColumn { Name = "Info", HeaderText = "CONSULTA / DETALLE", FillWeight = 22 });

        _dgvMonitor.CellFormatting += (_, e) =>
        {
            if (e.ColumnIndex == 4 && e.Value is string op && e.CellStyle != null)
            {
                e.CellStyle.Font = Theme.FontBodyBold;
                e.CellStyle.ForeColor = op switch
                {
                    "DELETE" or "DROP" or "ALTER" or "TRUNCATE" or "LOCK" or "RENAME" => Theme.Danger,
                    "INSERT" or "UPDATE" or "REPLACE" or "CREATE" => Theme.Warning,
                    "SELECT" or "SHOW" or "DESCRIBE" or "EXPLAIN" => Color.FromArgb(96, 165, 250),
                    "SLEEP" => Theme.TextMuted,
                    _ => Theme.TextPrimary
                };
            }
        };

        gridCard.Controls.Add(_dgvMonitor);

        page.Controls.Add(gridCard);
        page.Controls.Add(spacer2);
        page.Controls.Add(barCard);
        page.Controls.Add(spacer1);
        page.Controls.Add(kpiTable);
    }

    private async Task RefreshMonitorAsync()
    {
        if (_isRefreshingMonitor) return;
        _isRefreshingMonitor = true;

        try
        {
            _lblMonStatus.ForeColor = Theme.TextSecondary;
            _lblMonStatus.Text = "Consultando servidor...";

            var (ok, snapshot, msg) = await _engine.GetServerActivityAsync(_config);
            if (!ok)
            {
                _lblMonStatus.ForeColor = Theme.Danger;
                _lblMonStatus.Text = msg;
                _kpiMonFeasibility.Text = "SIN CONEXIÓN";
                _kpiMonFeasibility.ForeColor = Theme.Danger;
                _cardMonFeasibility.AccentTopColor = Theme.Danger;
                _cardMonFeasibility.Invalidate();
                _kpiMonFeasibilitySub.Text = "Revisa la pestaña Conexión y DBs";
                return;
            }

            _lastSnapshot = snapshot;
            _lblMonStatus.ForeColor = Theme.TextSecondary;
            _lblMonStatus.Text = msg;

            _kpiMonTotal.Text = snapshot.UserConnections.ToString();
            _kpiMonTotalSub.Text = snapshot.SystemCount > 0
                ? $"+ {snapshot.SystemCount} hilo(s) del sistema"
                : $"{snapshot.LongRunningCount} consulta(s) ≥10s";

            _kpiMonSleep.Text = snapshot.SleepCount.ToString();
            _kpiMonSleepSub.Text = snapshot.UserConnections > 0
                ? $"{snapshot.SleepCount * 100 / snapshot.UserConnections}% de usuarios"
                : "0% inactivas";

            _kpiMonActive.Text = snapshot.ActiveCount.ToString();
            _kpiMonActive.ForeColor = snapshot.ActiveCount == 0 ? Theme.Success : (snapshot.WriteCount > 0 ? Theme.Warning : Color.FromArgb(96, 165, 250));
            _kpiMonActiveSub.Text = $"{snapshot.WriteCount} escritura • {snapshot.ReadCount} lectura";

            _kpiMonFeasibility.Text = snapshot.FeasibilityTitle;
            var feasColor = snapshot.Feasibility switch
            {
                BackupFeasibility.NotRecommended => Theme.Danger,
                BackupFeasibility.Caution => Theme.Warning,
                _ => Theme.Success
            };
            _kpiMonFeasibility.ForeColor = feasColor;
            _cardMonFeasibility.AccentTopColor = feasColor;
            _cardMonFeasibility.Invalidate();
            _kpiMonFeasibilitySub.Text = snapshot.FeasibilityReason;

            // Operation breakdown chips
            _pnlOpChips.Controls.Clear();
            var opCounts = snapshot.GetOperationCounts();
            if (opCounts.Count == 0)
            {
                var lblNone = Theme.CreateLabel("Sin conexiones registradas.", Theme.FontSubtitle, Theme.TextMuted);
                lblNone.BackColor = Theme.BgCard;
                lblNone.Margin = new Padding(0, 6, 0, 0);
                _pnlOpChips.Controls.Add(lblNone);
            }
            else
            {
                foreach (var kv in opCounts)
                {
                    var (bg, fg) = kv.Key switch
                    {
                        "DELETE" or "DROP" or "ALTER" or "TRUNCATE" or "LOCK" or "RENAME" => (Theme.DangerSoft, Theme.Danger),
                        "INSERT" or "UPDATE" or "REPLACE" or "CREATE" => (Theme.WarningSoft, Theme.Warning),
                        "SELECT" or "SHOW" or "DESCRIBE" or "EXPLAIN" => (Theme.PrimarySoft, Color.FromArgb(147, 197, 253)),
                        _ => (Theme.SurfaceAlt, Theme.TextSecondary)
                    };
                    var chip = new StatusPill
                    {
                        Size = new Size(Math.Max(82, kv.Key.Length * 9 + 40), 26),
                        Margin = new Padding(0, 3, 8, 0)
                    };
                    chip.SetState($"{kv.Key}: {kv.Value}", bg, fg);
                    _pnlOpChips.Controls.Add(chip);
                }
            }

            RenderMonitorGrid();
        }
        finally
        {
            _isRefreshingMonitor = false;
        }
    }

    private void RenderMonitorGrid()
    {
        if (_lastSnapshot == null) return;

        var rows = _chkMonOnlyActive.Checked
            ? _lastSnapshot.Entries.Where(e => e.IsUserActive)
            : _lastSnapshot.Entries;

        _dgvMonitor.Rows.Clear();
        foreach (var e in rows)
        {
            string detail = !string.IsNullOrEmpty(e.Info)
                ? e.Info
                : (e.IsSystemThread ? "(hilo interno de SQL)" : (e.IsSleep ? "(en espera)" : "-"));

            _dgvMonitor.Rows.Add(
                e.Id,
                e.User,
                string.IsNullOrEmpty(e.Host) ? "-" : e.Host,
                string.IsNullOrEmpty(e.Database) ? "-" : e.Database,
                e.OperationType,
                $"{e.TimeSeconds}s",
                string.IsNullOrEmpty(e.State) ? "-" : e.State,
                detail
            );
        }
    }

    private void BuildSummaryPage(Panel page)
    {
        var kpiTable = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 114,
            ColumnCount = 4,
            RowCount = 1,
            BackColor = Theme.BgWindow
        };
        for (int i = 0; i < 4; i++)
            kpiTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25f));

        (_cardLastRun, _kpiLastRun, _kpiLastRunSub) = CreateKpiCard("ÚLTIMO RESPALDO", "Sin registros", "-", Theme.BorderStrong, false);
        (_cardNextRun, _kpiNextRun, _kpiNextRunSub) = CreateKpiCard("TAREA PROGRAMADA", "No configurada", "-", Theme.BorderStrong, false);
        var (cardSize, lblSize, lblSizeSub) = CreateKpiCard("ÚLTIMO ARCHIVO ZIP", "-", "-", Theme.Primary, false);
        var (cardDest, lblDest, lblDestSub) = CreateKpiCard("DESTINO PRINCIPAL", "-", "-", Theme.TextMuted, true);

        _kpiLastSize = lblSize;
        _kpiLastSizeSub = lblSizeSub;
        _kpiDest = lblDest;
        _kpiDestSub = lblDestSub;

        kpiTable.Controls.Add(_cardLastRun, 0, 0);
        kpiTable.Controls.Add(_cardNextRun, 1, 0);
        kpiTable.Controls.Add(cardSize, 2, 0);
        kpiTable.Controls.Add(cardDest, 3, 0);

        var spacer = new Panel { Dock = DockStyle.Top, Height = 18, BackColor = Theme.BgWindow };

        var logCard = new CardPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(20)
        };

        var logHeader = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 58,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = Color.Transparent
        };
        logHeader.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        logHeader.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        logHeader.RowStyles.Add(new RowStyle(SizeType.Absolute, 12));

        var lblLogTitle = Theme.CreateLabel("Actividad en vivo", Theme.FontSection, Theme.TextPrimary);
        lblLogTitle.Margin = new Padding(0, 0, 0, 2);
        _lblLiveStatus = Theme.CreateLabel("Esperando acción...", Theme.FontSubtitle, Theme.TextSecondary);
        _lblLiveStatus.Margin = new Padding(0, 0, 0, 8);
        _progressBar = new ProgressBar
        {
            Dock = DockStyle.Fill,
            Height = 6,
            Style = ProgressBarStyle.Continuous,
            Margin = new Padding(0)
        };
        logHeader.Controls.Add(lblLogTitle, 0, 0);
        logHeader.Controls.Add(_lblLiveStatus, 0, 1);
        logHeader.Controls.Add(_progressBar, 0, 2);

        var consoleWrapper = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.BgConsole,
            Padding = new Padding(14, 12, 14, 12)
        };
        _txtLiveLog = new TextBox
        {
            Dock = DockStyle.Fill,
            BorderStyle = BorderStyle.None,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            BackColor = Theme.BgConsole,
            ForeColor = Color.FromArgb(226, 232, 240),
            Font = Theme.FontMono
        };
        consoleWrapper.Controls.Add(_txtLiveLog);

        var logSpacer = new Panel { Dock = DockStyle.Top, Height = 12, BackColor = Color.Transparent };
        logCard.Controls.Add(consoleWrapper);
        logCard.Controls.Add(logSpacer);
        logCard.Controls.Add(logHeader);

        page.Controls.Add(logCard);
        page.Controls.Add(spacer);
        page.Controls.Add(kpiTable);
    }

    private static (CardPanel Card, Label Value, Label Sub) CreateKpiCard(string title, string value, string sub, Color accent, bool isLast)
    {
        var card = new CardPanel
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, isLast ? 0 : 14, 0),
            AccentTopColor = accent,
            Padding = new Padding(16, 16, 16, 14)
        };

        var stack = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = Color.Transparent
        };
        stack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        stack.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        stack.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var lblTitle = new Label
        {
            Text = title,
            Font = Theme.FontKpiLabel,
            ForeColor = Theme.TextSecondary,
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 4),
            BackColor = Color.Transparent
        };
        var lblValue = new Label
        {
            Text = value,
            Font = Theme.FontKpiValue,
            ForeColor = Theme.TextPrimary,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true,
            Margin = new Padding(0),
            BackColor = Color.Transparent
        };
        var lblSub = new Label
        {
            Text = sub,
            Font = Theme.FontSubtitle,
            ForeColor = Theme.TextSecondary,
            Dock = DockStyle.Fill,
            AutoEllipsis = true,
            Margin = new Padding(0, 2, 0, 0),
            BackColor = Color.Transparent
        };

        stack.Controls.Add(lblTitle, 0, 0);
        stack.Controls.Add(lblValue, 0, 1);
        stack.Controls.Add(lblSub, 0, 2);
        card.Controls.Add(stack);
        return (card, lblValue, lblSub);
    }

    private void BuildConnectionPage(Panel page)
    {
        var connCard = new CardPanel
        {
            Dock = DockStyle.Top,
            Height = 208,
            Padding = new Padding(22, 16, 22, 16)
        };

        var lblSec = Theme.CreateLabel("Servidor MariaDB / MySQL", Theme.FontSection, Theme.TextPrimary);
        lblSec.BackColor = Theme.BgCard;
        lblSec.Dock = DockStyle.Top;
        lblSec.Height = 28;

        // Row 1: Carpeta bin | StyledInput | Autodetectar | Examinar
        var rowBin = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 38,
            ColumnCount = 4,
            RowCount = 1,
            BackColor = Theme.BgCard
        };
        rowBin.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        rowBin.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        rowBin.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 126));
        rowBin.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 112));

        var boxBin = Theme.CreateStyledTextBox(out _txtBinDir);
        var btnAuto = Theme.CreateSecondaryButton("Autodetectar", 118, 32);
        btnAuto.Dock = DockStyle.Fill;
        btnAuto.Margin = new Padding(0, 2, 8, 2);
        btnAuto.Click += (_, _) =>
        {
            var found = MySqlDetector.AutoDetectBinDir();
            if (!string.IsNullOrEmpty(found))
            {
                _txtBinDir.Text = found;
                _lblConnResult.ForeColor = Theme.Success;
                _lblConnResult.Text = $"Detectado: {found}";
            }
            else
            {
                _lblConnResult.ForeColor = Theme.Warning;
                _lblConnResult.Text = "No se encontró automáticamente. Selecciónalo con Examinar.";
            }
        };

        var btnBrowse = Theme.CreateSecondaryButton("Examinar...", 112, 32);
        btnBrowse.Dock = DockStyle.Fill;
        btnBrowse.Margin = new Padding(0, 2, 0, 2);
        btnBrowse.Click += (_, _) => BrowseFolder(_txtBinDir, "Selecciona la carpeta 'bin' de MariaDB o MySQL");

        rowBin.Controls.Add(CreateFieldLabel("Carpeta bin:"), 0, 0);
        rowBin.Controls.Add(boxBin, 1, 0);
        rowBin.Controls.Add(btnAuto, 2, 0);
        rowBin.Controls.Add(btnBrowse, 3, 0);

        // Row 2: Host | Puerto | Usuario | Clave (ALL labels AutoSize — ZERO clipping!)
        var rowCreds = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 38,
            ColumnCount = 8,
            RowCount = 1,
            BackColor = Theme.BgCard
        };
        rowCreds.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));      // Host:
        rowCreds.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 36f));  // Host input
        rowCreds.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));      // Puerto:
        rowCreds.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 96));  // Puerto input
        rowCreds.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));      // Usuario:
        rowCreds.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 32f));  // Usuario input
        rowCreds.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));      // Clave:
        rowCreds.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 32f));  // Clave input

        var boxHost = Theme.CreateStyledTextBox(out _txtHost);
        var boxPort = Theme.CreateStyledNumeric(1, 65535, 3329, out _numPort);
        var boxUser = Theme.CreateStyledTextBox(out _txtUser);
        var boxPass = Theme.CreateStyledTextBox(out _txtPass, isPassword: true);
        boxPass.Margin = new Padding(0, 2, 0, 2);

        rowCreds.Controls.Add(CreateFieldLabel("Host:"), 0, 0);
        rowCreds.Controls.Add(boxHost, 1, 0);
        rowCreds.Controls.Add(CreateFieldLabel("Puerto:"), 2, 0);
        rowCreds.Controls.Add(boxPort, 3, 0);
        rowCreds.Controls.Add(CreateFieldLabel("Usuario:"), 4, 0);
        rowCreds.Controls.Add(boxUser, 5, 0);
        rowCreds.Controls.Add(CreateFieldLabel("Clave:"), 6, 0);
        rowCreds.Controls.Add(boxPass, 7, 0);

        // Row 3: Test button (wide enough for full text) + result label + Show password toggle
        var rowActions = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 48,
            ColumnCount = 3,
            RowCount = 1,
            BackColor = Theme.BgCard,
            Padding = new Padding(0, 10, 0, 0)
        };
        rowActions.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 268));
        rowActions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        rowActions.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        var btnTest = Theme.CreateButton("Probar conexión y listar DBs", Theme.Primary, Theme.PrimaryHover, Color.White, 256, 36);
        btnTest.Dock = DockStyle.Fill;
        btnTest.Margin = new Padding(0, 0, 14, 0);
        btnTest.Click += async (_, _) => await TestConnectionAsync();

        _lblConnResult = new Label
        {
            Text = "Pulsa el botón para descubrir las bases de datos del servidor.",
            ForeColor = Theme.TextSecondary,
            BackColor = Theme.BgCard,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true
        };

        _chkShowPass = new CheckBox
        {
            Text = "Mostrar clave",
            AutoSize = true,
            ForeColor = Theme.TextSecondary,
            BackColor = Theme.BgCard,
            Anchor = AnchorStyles.Right,
            Margin = new Padding(12, 6, 0, 0)
        };
        _chkShowPass.CheckedChanged += (_, _) => _txtPass.UseSystemPasswordChar = !_chkShowPass.Checked;

        rowActions.Controls.Add(btnTest, 0, 0);
        rowActions.Controls.Add(_lblConnResult, 1, 0);
        rowActions.Controls.Add(_chkShowPass, 2, 0);

        connCard.Controls.Add(rowActions);
        connCard.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 4, BackColor = Theme.BgCard });
        connCard.Controls.Add(rowCreds);
        connCard.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 8, BackColor = Theme.BgCard });
        connCard.Controls.Add(rowBin);
        connCard.Controls.Add(lblSec);

        var spacer = new Panel { Dock = DockStyle.Top, Height = 16, BackColor = Theme.BgWindow };

        // DB Rules Card
        var dbCard = new CardPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(20, 16, 20, 16)
        };

        var dbHeader = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 34,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = Color.Transparent
        };
        var lblDbSec = Theme.CreateLabel("Reglas por Base de Datos", Theme.FontSection, Theme.TextPrimary);
        lblDbSec.Margin = new Padding(0, 0, 14, 0);
        var lblDbHint = Theme.CreateLabel("Las DBs nuevas se respaldan Completas por defecto.", Theme.FontSubtitle, Theme.TextSecondary);
        lblDbHint.Margin = new Padding(0, 3, 0, 0);
        dbHeader.Controls.Add(lblDbSec);
        dbHeader.Controls.Add(lblDbHint);

        _dgvDbs = new DataGridView { Dock = DockStyle.Fill };
        Theme.StyleDataGrid(_dgvDbs);
        _dgvDbs.Columns.Add(new DataGridViewTextBoxColumn { Name = "Database", HeaderText = "BASE DE DATOS", ReadOnly = true, FillWeight = 62 });
        var colMode = new DataGridViewComboBoxColumn
        {
            Name = "Mode",
            HeaderText = "MODO DE RESPALDO",
            FillWeight = 38,
            FlatStyle = FlatStyle.Flat,
            DisplayStyle = DataGridViewComboBoxDisplayStyle.DropDownButton
        };
        colMode.DefaultCellStyle.BackColor = Theme.BgCard;
        colMode.DefaultCellStyle.ForeColor = Theme.TextPrimary;
        colMode.Items.AddRange("Completa", "Solo estructura", "Excluir");
        _dgvDbs.Columns.Add(colMode);
        _dgvDbs.CellFormatting += (_, e) =>
        {
            if (e.ColumnIndex == 1 && e.Value is string s && e.CellStyle != null)
            {
                e.CellStyle.ForeColor = s switch
                {
                    "Completa" => Theme.Success,
                    "Solo estructura" => Theme.Warning,
                    _ => Theme.TextSecondary
                };
                e.CellStyle.Font = Theme.FontBodyBold;
            }
        };

        var dbFooter = new Panel { Dock = DockStyle.Bottom, Height = 50, BackColor = Theme.BgCard, Padding = new Padding(0, 12, 0, 0) };
        var btnPresets = Theme.CreateSecondaryButton("Aplicar presets ADN", 172, 36);
        btnPresets.Dock = DockStyle.Left;
        btnPresets.Click += (_, _) => ApplyAdnPresetsToGrid();

        var btnSaveConn = Theme.CreateButton("Guardar configuración", Theme.Primary, Theme.PrimaryHover, Color.White, 194, 36);
        btnSaveConn.Dock = DockStyle.Right;
        btnSaveConn.Click += (_, _) => SaveUiToConfig(showConfirmation: true);

        dbFooter.Controls.Add(btnPresets);
        dbFooter.Controls.Add(btnSaveConn);

        dbCard.Controls.Add(_dgvDbs);
        dbCard.Controls.Add(dbFooter);
        dbCard.Controls.Add(dbHeader);

        page.Controls.Add(dbCard);
        page.Controls.Add(spacer);
        page.Controls.Add(connCard);
    }

    private void BuildDestinationsPage(Panel page)
    {
        var cardDest = new CardPanel
        {
            Dock = DockStyle.Top,
            Height = 166,
            Padding = new Padding(18, 12, 18, 12)
        };

        var lblSec = Theme.CreateLabel("Carpetas de Destino", Theme.FontSection, Theme.TextPrimary);
        lblSec.Dock = DockStyle.Top;
        lblSec.Height = 26;

        var boxPrim = Theme.CreateStyledTextBox(out _txtPrimaryDir);
        var rowPrim = CreateFolderRow("Carpeta principal:", boxPrim, _txtPrimaryDir, "Selecciona la carpeta principal de respaldos");

        var boxSec = Theme.CreateStyledTextBox(out _txtSecondaryDir);
        var rowSec = CreateFolderRow("Carpeta secundaria:", boxSec, _txtSecondaryDir, "Selecciona una carpeta de red o disco externo opcional");

        var lblHint = Theme.CreateLabel("Compresión .zip nativa de .NET (no requiere 7-Zip). Admite rutas de red (ej. \\\\SERVIDOR\\Respaldos).", Theme.FontSubtitle, Theme.TextSecondary);
        lblHint.BackColor = Theme.BgCard;
        lblHint.Dock = DockStyle.Top;
        lblHint.Height = 24;
        lblHint.Padding = new Padding(0, 6, 0, 0);

        cardDest.Controls.Add(lblHint);
        cardDest.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 6, BackColor = Theme.BgCard });
        cardDest.Controls.Add(rowSec);
        cardDest.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 6, BackColor = Theme.BgCard });
        cardDest.Controls.Add(rowPrim);
        cardDest.Controls.Add(lblSec);

        var spacer = new Panel { Dock = DockStyle.Top, Height = 12, BackColor = Theme.BgWindow };

        var cardRet = new CardPanel
        {
            Dock = DockStyle.Top,
            Height = 118,
            Padding = new Padding(18, 12, 18, 12)
        };

        var lblRetSec = Theme.CreateLabel("Política de Retención", Theme.FontSection, Theme.TextPrimary);
        lblRetSec.BackColor = Theme.BgCard;
        lblRetSec.Dock = DockStyle.Top;
        lblRetSec.Height = 26;

        var retGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 68,
            ColumnCount = 3,
            RowCount = 2,
            BackColor = Theme.BgCard
        };
        retGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        retGrid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        retGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 104));
        retGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        retGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));

        _rbByCount = new RadioButton { Text = "Mantener los últimos N respaldos (.zip)", AutoSize = true, Checked = true, ForeColor = Theme.TextPrimary, BackColor = Theme.BgCard, Anchor = AnchorStyles.Left };
        _rbByDays = new RadioButton { Text = "Eliminar respaldos con más de N días de antigüedad", AutoSize = true, ForeColor = Theme.TextPrimary, BackColor = Theme.BgCard, Anchor = AnchorStyles.Left };

        var boxRet = Theme.CreateStyledNumeric(1, 3650, 10, out _numRetention);
        boxRet.Margin = new Padding(0, 2, 0, 2);

        retGrid.Controls.Add(_rbByCount, 0, 0);
        retGrid.Controls.Add(_rbByDays, 0, 1);
        var lblVal = CreateFieldLabel("Valor (N):");
        retGrid.Controls.Add(lblVal, 1, 0);
        retGrid.Controls.Add(boxRet, 2, 0);

        var btnSave = Theme.CreateButton("Guardar configuración", Theme.Primary, Theme.PrimaryHover, Color.White, 198, 36);
        btnSave.Dock = DockStyle.Right;
        btnSave.Click += (_, _) => SaveUiToConfig(showConfirmation: true);

        cardRet.Controls.Add(retGrid);
        cardRet.Controls.Add(lblRetSec);

        var spacerSql = new Panel { Dock = DockStyle.Top, Height = 12, BackColor = Theme.BgWindow };

        var cardSql = new CardPanel
        {
            Dock = DockStyle.Top,
            Height = 186,
            Padding = new Padding(18, 12, 18, 12)
        };

        var lblSqlSec = Theme.CreateLabel("Opciones del archivo SQL", Theme.FontSection, Theme.TextPrimary);
        lblSqlSec.BackColor = Theme.BgCard;
        lblSqlSec.Dock = DockStyle.Top;
        lblSqlSec.Height = 26;

        _chkRemoveDefiner = new CheckBox
        {
            Text = "Quitar cláusula DEFINER del respaldo (recomendado para restaurar en otro servidor)",
            AutoSize = true,
            Checked = true,
            ForeColor = Theme.TextPrimary,
            BackColor = Theme.BgCard,
            Dock = DockStyle.Top,
            Padding = new Padding(0, 2, 0, 0)
        };

        var lblSqlHint = Theme.CreateLabel("Elimina DEFINER=`usuario`@`host` en vistas, triggers, procedimientos, funciones y eventos sin afectar los datos INSERT.", Theme.FontSubtitle, Theme.TextSecondary);
        lblSqlHint.BackColor = Theme.BgCard;
        lblSqlHint.Dock = DockStyle.Top;
        lblSqlHint.Height = 22;
        lblSqlHint.Padding = new Padding(20, 1, 0, 0);

        _chkIncludeUseDb = new CheckBox
        {
            Text = "Incluir sentencia USE y CREATE DATABASE en el respaldo (--databases)",
            AutoSize = true,
            Checked = true,
            ForeColor = Theme.TextPrimary,
            BackColor = Theme.BgCard,
            Dock = DockStyle.Top,
            Padding = new Padding(0, 6, 0, 0)
        };

        var lblUseHint = Theme.CreateLabel("Si lo desactivas, el .sql omite CREATE DATABASE y USE para poder importarlo en una base de datos con otro nombre.", Theme.FontSubtitle, Theme.TextSecondary);
        lblUseHint.BackColor = Theme.BgCard;
        lblUseHint.Dock = DockStyle.Top;
        lblUseHint.Height = 22;
        lblUseHint.Padding = new Padding(20, 1, 0, 0);

        var sqlFooter = new Panel { Dock = DockStyle.Bottom, Height = 38, BackColor = Theme.BgCard };
        sqlFooter.Controls.Add(btnSave);

        cardSql.Controls.Add(sqlFooter);
        cardSql.Controls.Add(lblUseHint);
        cardSql.Controls.Add(_chkIncludeUseDb);
        cardSql.Controls.Add(lblSqlHint);
        cardSql.Controls.Add(_chkRemoveDefiner);
        cardSql.Controls.Add(lblSqlSec);

        page.Controls.Add(cardSql);
        page.Controls.Add(spacerSql);
        page.Controls.Add(cardRet);
        page.Controls.Add(spacer);
        page.Controls.Add(cardDest);
    }

    private TableLayoutPanel CreateFolderRow(string labelText, StyledInput wrapper, TextBox input, string dialogTitle)
    {
        var row = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 38,
            ColumnCount = 4,
            RowCount = 1,
            BackColor = Theme.BgCard
        };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 118));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 88));

        var btnBrowse = Theme.CreateSecondaryButton("Examinar...", 110, 32);
        btnBrowse.Dock = DockStyle.Fill;
        btnBrowse.Margin = new Padding(0, 2, 8, 2);
        btnBrowse.Click += (_, _) => BrowseFolder(input, dialogTitle);

        var btnOpen = Theme.CreateSecondaryButton("Abrir", 84, 32);
        btnOpen.Dock = DockStyle.Fill;
        btnOpen.Margin = new Padding(0, 2, 0, 2);
        btnOpen.Click += (_, _) => OpenFolder(input.Text);

        row.Controls.Add(CreateFieldLabel(labelText), 0, 0);
        row.Controls.Add(wrapper, 1, 0);
        row.Controls.Add(btnBrowse, 2, 0);
        row.Controls.Add(btnOpen, 3, 0);
        return row;
    }

    private void BuildSchedulePage(Panel page)
    {
        var statusCard = new CardPanel
        {
            Dock = DockStyle.Top,
            Height = 136,
            Padding = new Padding(20, 16, 20, 16)
        };

        var stHeader = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 34,
            ColumnCount = 3,
            RowCount = 1,
            BackColor = Theme.BgCard
        };
        stHeader.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        stHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 140));
        stHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

        var lblStatusTitle = Theme.CreateLabel("Estado en Windows Task Scheduler", Theme.FontSection, Theme.TextPrimary);
        lblStatusTitle.Margin = new Padding(0, 4, 14, 0);

        _pillTaskState = new StatusPill { Size = new Size(124, 26), Margin = new Padding(0, 2, 0, 0) };
        _pillTaskState.SetState("No configurada", Theme.SurfaceAlt, Theme.TextSecondary);

        var btnRefresh = Theme.CreateSecondaryButton("Actualizar estado", 150, 32);
        btnRefresh.Anchor = AnchorStyles.Right;
        btnRefresh.Click += (_, _) => RefreshTaskStatus();

        stHeader.Controls.Add(lblStatusTitle, 0, 0);
        stHeader.Controls.Add(_pillTaskState, 1, 0);
        stHeader.Controls.Add(btnRefresh, 2, 0);

        var stInfo = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 2,
            BackColor = Color.Transparent,
            Padding = new Padding(0, 10, 0, 0)
        };
        stInfo.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        stInfo.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));

        _lblTaskNext = CreateFieldLabel("Próxima ejecución: -");
        _lblTaskLast = CreateFieldLabel("Última ejecución: -");
        _lblTaskResult = CreateFieldLabel("Último resultado: -");

        stInfo.Controls.Add(_lblTaskNext, 0, 0);
        stInfo.Controls.Add(_lblTaskResult, 1, 0);
        stInfo.Controls.Add(_lblTaskLast, 0, 1);

        statusCard.Controls.Add(stInfo);
        statusCard.Controls.Add(stHeader);

        var spacer = new Panel { Dock = DockStyle.Top, Height = 16, BackColor = Theme.BgWindow };

        var cfgCard = new CardPanel
        {
            Dock = DockStyle.Top,
            Height = 292,
            Padding = new Padding(20, 16, 20, 16)
        };

        var lblCfgTitle = Theme.CreateLabel("Configurar Tarea Automática", Theme.FontSection, Theme.TextPrimary);
        lblCfgTitle.Dock = DockStyle.Top;
        lblCfgTitle.Height = 30;

        var rowName = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 38,
            ColumnCount = 4,
            RowCount = 1,
            BackColor = Theme.BgCard
        };
        rowName.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        rowName.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        rowName.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        rowName.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 108));

        var boxTaskName = Theme.CreateStyledTextBox(out _txtTaskName);
        _dtpTime = new DateTimePicker
        {
            Dock = DockStyle.Fill,
            Format = DateTimePickerFormat.Custom,
            CustomFormat = "HH:mm",
            ShowUpDown = true,
            Margin = new Padding(0, 5, 0, 4)
        };

        rowName.Controls.Add(CreateFieldLabel("Nombre de la tarea:"), 0, 0);
        rowName.Controls.Add(boxTaskName, 1, 0);
        rowName.Controls.Add(CreateFieldLabel("Hora de inicio:"), 2, 0);
        rowName.Controls.Add(_dtpTime, 3, 0);

        var rowFreq = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 40,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Padding = new Padding(0, 8, 0, 0),
            BackColor = Color.Transparent
        };

        _rbDaily = new RadioButton { Text = "Diaria", AutoSize = true, Checked = true, ForeColor = Theme.TextPrimary, BackColor = Color.Transparent, Margin = new Padding(0, 4, 24, 0) };
        _rbWeekly = new RadioButton { Text = "Semanal", AutoSize = true, ForeColor = Theme.TextPrimary, BackColor = Color.Transparent, Margin = new Padding(0, 4, 24, 0) };
        _rbHourly = new RadioButton { Text = "Repetir cada:", AutoSize = true, ForeColor = Theme.TextPrimary, BackColor = Color.Transparent, Margin = new Padding(0, 4, 8, 0) };
        _numEveryHours = new NumericUpDown
        {
            Size = new Size(58, 25),
            Minimum = 1,
            Maximum = 23,
            Value = 6,
            BackColor = Theme.BgInput,
            ForeColor = Theme.TextPrimary,
            BorderStyle = BorderStyle.FixedSingle,
            Margin = new Padding(0, 2, 8, 0)
        };
        var lblHours = Theme.CreateLabel("hora(s)", Theme.FontBody, Theme.TextSecondary);
        lblHours.Margin = new Padding(0, 5, 0, 0);

        rowFreq.Controls.AddRange(new Control[] { _rbDaily, _rbWeekly, _rbHourly, _numEveryHours, lblHours });

        _pnlDays = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 36,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Enabled = false,
            BackColor = Color.Transparent,
            Padding = new Padding(0, 4, 0, 0)
        };
        var dayLabels = new[]
        {
            (DayOfWeek.Monday, "Lun"), (DayOfWeek.Tuesday, "Mar"), (DayOfWeek.Wednesday, "Mié"),
            (DayOfWeek.Thursday, "Jue"), (DayOfWeek.Friday, "Vie"), (DayOfWeek.Saturday, "Sáb"), (DayOfWeek.Sunday, "Dom")
        };
        foreach (var (day, text) in dayLabels)
        {
            var chk = new CheckBox { Text = text, AutoSize = true, ForeColor = Theme.TextPrimary, BackColor = Color.Transparent, Margin = new Padding(0, 0, 20, 0) };
            _dayCheckboxes[day] = chk;
            _pnlDays.Controls.Add(chk);
        }

        _rbDaily.CheckedChanged += (_, _) => UpdateScheduleControlStates();
        _rbWeekly.CheckedChanged += (_, _) => UpdateScheduleControlStates();
        _rbHourly.CheckedChanged += (_, _) => UpdateScheduleControlStates();

        var lblTip = Theme.CreateLabel("Ejecuta el programa como Administrador para registrar o modificar tareas del sistema (SYSTEM).", Theme.FontSubtitle, Theme.TextSecondary);
        lblTip.Dock = DockStyle.Top;
        lblTip.Height = 30;
        lblTip.Padding = new Padding(0, 8, 0, 0);

        var btnRow = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 44,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = Theme.BgCard
        };
        var btnCreate = Theme.CreateButton("Guardar / Registrar tarea", Theme.Primary, Theme.PrimaryHover, Color.White, 212, 36);
        btnCreate.Margin = new Padding(0, 0, 12, 0);
        btnCreate.Click += (_, _) => RegisterScheduledTask();

        _btnToggleTask = Theme.CreateSecondaryButton("Desactivar tarea", 152, 36);
        _btnToggleTask.Margin = new Padding(0, 0, 12, 0);
        _btnToggleTask.Click += (_, _) => ToggleScheduledTask();

        var btnDelete = Theme.CreateButton("Eliminar tarea", Theme.Danger, Theme.DangerHover, Color.White, 140, 36);
        btnDelete.Margin = new Padding(0);
        btnDelete.Click += (_, _) => DeleteScheduledTask();

        btnRow.Controls.AddRange(new Control[] { btnCreate, _btnToggleTask, btnDelete });

        cfgCard.Controls.Add(btnRow);
        cfgCard.Controls.Add(lblTip);
        cfgCard.Controls.Add(_pnlDays);
        cfgCard.Controls.Add(rowFreq);
        cfgCard.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 6, BackColor = Color.Transparent });
        cfgCard.Controls.Add(rowName);
        cfgCard.Controls.Add(lblCfgTitle);

        page.Controls.Add(cfgCard);
        page.Controls.Add(spacer);
        page.Controls.Add(statusCard);
    }

    private void BuildHistoryPage(Panel page)
    {
        var topPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 44,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = Theme.BgWindow
        };
        var btnRefresh = Theme.CreateSecondaryButton("Actualizar", 116, 32);
        btnRefresh.Margin = new Padding(0, 0, 10, 0);
        btnRefresh.Click += (_, _) => RefreshDashboardAndHistory();

        var btnOpenLogs = Theme.CreateSecondaryButton("Abrir carpeta de logs", 172, 32);
        btnOpenLogs.Margin = new Padding(0);
        btnOpenLogs.Click += (_, _) => OpenFolder(ConfigStore.LogsDirectory);

        topPanel.Controls.AddRange(new Control[] { btnRefresh, btnOpenLogs });

        var card = new CardPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(14)
        };

        var split = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Horizontal,
            SplitterDistance = 240,
            SplitterWidth = 8,
            BackColor = Theme.BgCard
        };

        _dgvHistory = new DataGridView { Dock = DockStyle.Fill };
        Theme.StyleDataGrid(_dgvHistory);
        _dgvHistory.MultiSelect = false;
        _dgvHistory.ReadOnly = true;
        _dgvHistory.Columns.Add(new DataGridViewTextBoxColumn { Name = "Fecha", HeaderText = "FECHA Y HORA", FillWeight = 18 });
        _dgvHistory.Columns.Add(new DataGridViewTextBoxColumn { Name = "Estado", HeaderText = "ESTADO", FillWeight = 10 });
        _dgvHistory.Columns.Add(new DataGridViewTextBoxColumn { Name = "Origen", HeaderText = "ORIGEN", FillWeight = 12 });
        _dgvHistory.Columns.Add(new DataGridViewTextBoxColumn { Name = "Duracion", HeaderText = "DURACIÓN", FillWeight = 10 });
        _dgvHistory.Columns.Add(new DataGridViewTextBoxColumn { Name = "Tamano", HeaderText = "TAMAÑO ZIP", FillWeight = 12 });
        _dgvHistory.Columns.Add(new DataGridViewTextBoxColumn { Name = "Resumen", HeaderText = "RESUMEN", FillWeight = 38 });
        _dgvHistory.SelectionChanged += (_, _) => ShowSelectedHistoryLog();

        var consoleWrapper = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.BgConsole,
            Padding = new Padding(12, 10, 12, 10)
        };
        _txtHistoryLog = new TextBox
        {
            Dock = DockStyle.Fill,
            BorderStyle = BorderStyle.None,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Both,
            WordWrap = false,
            BackColor = Theme.BgConsole,
            ForeColor = Color.FromArgb(226, 232, 240),
            Font = Theme.FontMono
        };
        consoleWrapper.Controls.Add(_txtHistoryLog);

        split.Panel1.Controls.Add(_dgvHistory);
        split.Panel2.Controls.Add(consoleWrapper);

        card.Controls.Add(split);
        page.Controls.Add(card);
        page.Controls.Add(topPanel);
    }

    private void LoadConfigIntoUi()
    {
        _txtBinDir.Text = _config.MySqlBinDir;
        _txtHost.Text = _config.Host;
        _numPort.Value = Math.Clamp(_config.Port, 1, 65535);
        _txtUser.Text = _config.Username;
        _txtPass.Text = _config.PlainPassword;

        PopulateDbGrid(_config.DatabaseRules.Keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase));

        _txtPrimaryDir.Text = _config.PrimaryBackupDir;
        _txtSecondaryDir.Text = _config.SecondaryBackupDir;
        _rbByCount.Checked = _config.RetentionMode == RetentionMode.ByCount;
        _rbByDays.Checked = _config.RetentionMode == RetentionMode.ByDays;
        _numRetention.Value = Math.Clamp(_config.RetentionValue, 1, 3650);
        _chkRemoveDefiner.Checked = _config.RemoveDefiner;
        _chkIncludeUseDb.Checked = _config.IncludeUseDatabase;

        _txtTaskName.Text = _config.ScheduledTaskName;
        if (TimeSpan.TryParse(_config.ScheduleTime, out var t))
            _dtpTime.Value = DateTime.Today.Add(t);
        else
            _dtpTime.Value = DateTime.Today.AddHours(2);

        _rbDaily.Checked = _config.ScheduleFrequency == ScheduleFrequency.Daily;
        _rbWeekly.Checked = _config.ScheduleFrequency == ScheduleFrequency.Weekly;
        _rbHourly.Checked = _config.ScheduleFrequency == ScheduleFrequency.Hourly;
        _numEveryHours.Value = Math.Clamp(_config.ScheduleEveryHours, 1, 23);

        foreach (var kv in _dayCheckboxes)
            kv.Value.Checked = _config.ScheduleDays.Contains(kv.Key);

        UpdateScheduleControlStates();
    }

    private void UpdateScheduleControlStates()
    {
        _pnlDays.Enabled = _rbWeekly.Checked;
        _numEveryHours.Enabled = _rbHourly.Checked;
    }

    private void SaveUiToConfig(bool showConfirmation = false)
    {
        _config.MySqlBinDir = _txtBinDir.Text.Trim();
        _config.Host = string.IsNullOrWhiteSpace(_txtHost.Text) ? "localhost" : _txtHost.Text.Trim();
        _config.Port = (int)_numPort.Value;
        _config.Username = _txtUser.Text.Trim();
        _config.PlainPassword = _txtPass.Text;

        _dgvDbs.EndEdit();
        foreach (DataGridViewRow row in _dgvDbs.Rows)
        {
            string? db = row.Cells["Database"].Value?.ToString();
            string? modeText = row.Cells["Mode"].Value?.ToString();
            if (string.IsNullOrWhiteSpace(db)) continue;
            _config.DatabaseRules[db] = TextToMode(modeText);
        }

        _config.PrimaryBackupDir = _txtPrimaryDir.Text.Trim();
        _config.SecondaryBackupDir = _txtSecondaryDir.Text.Trim();
        _config.RetentionMode = _rbByDays.Checked ? RetentionMode.ByDays : RetentionMode.ByCount;
        _config.RetentionValue = (int)_numRetention.Value;
        _config.RemoveDefiner = _chkRemoveDefiner.Checked;
        _config.IncludeUseDatabase = _chkIncludeUseDb.Checked;

        _config.ScheduledTaskName = _txtTaskName.Text.Trim();
        _config.ScheduleTime = _dtpTime.Value.ToString("HH:mm");
        _config.ScheduleFrequency = _rbWeekly.Checked
            ? ScheduleFrequency.Weekly
            : (_rbHourly.Checked ? ScheduleFrequency.Hourly : ScheduleFrequency.Daily);
        _config.ScheduleEveryHours = (int)_numEveryHours.Value;
        _config.ScheduleDays = _dayCheckboxes
            .Where(kv => kv.Value.Checked)
            .Select(kv => kv.Key)
            .ToList();

        try
        {
            ConfigStore.Save(_config);
            UpdateKpiDestination();
            if (showConfirmation)
            {
                MessageBox.Show($"Configuración guardada en:\n{ConfigStore.ConfigFilePath}",
                    "ADN Backup Manager", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Error al guardar la configuración:\n{ex.Message}",
                "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void PopulateDbGrid(IEnumerable<string> dbNames)
    {
        _dgvDbs.Rows.Clear();
        foreach (var db in dbNames.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
        {
            var mode = _config.GetRuleForDatabase(db);
            _dgvDbs.Rows.Add(db, ModeToText(mode));
        }
    }

    private void ApplyAdnPresetsToGrid()
    {
        foreach (DataGridViewRow row in _dgvDbs.Rows)
        {
            string? db = row.Cells["Database"].Value?.ToString();
            if (string.IsNullOrWhiteSpace(db)) continue;

            if (BackupConfig.AlwaysExcludedDefaults.Contains(db, StringComparer.OrdinalIgnoreCase))
                row.Cells["Mode"].Value = ModeToText(DbBackupMode.Exclude);
            else if (string.Equals(db, "auditor", StringComparison.OrdinalIgnoreCase))
                row.Cells["Mode"].Value = ModeToText(DbBackupMode.SchemaOnly);
            else
                row.Cells["Mode"].Value = ModeToText(DbBackupMode.Full);
        }
    }

    private static string ModeToText(DbBackupMode mode) => mode switch
    {
        DbBackupMode.SchemaOnly => "Solo estructura",
        DbBackupMode.Exclude => "Excluir",
        _ => "Completa"
    };

    private static DbBackupMode TextToMode(string? text) => text switch
    {
        "Solo estructura" => DbBackupMode.SchemaOnly,
        "Excluir" => DbBackupMode.Exclude,
        _ => DbBackupMode.Full
    };

    private async Task TestConnectionAsync()
    {
        SaveUiToConfig(false);
        _lblConnResult.ForeColor = Theme.TextSecondary;
        _lblConnResult.Text = "Probando conexión...";

        var (ok, dbs, msg) = await _engine.TestConnectionAndListDatabasesAsync(_config);
        if (ok)
        {
            _lblConnResult.ForeColor = Theme.Success;
            _lblConnResult.Text = msg;
            PopulateDbGrid(dbs);
        }
        else
        {
            _lblConnResult.ForeColor = Theme.Danger;
            _lblConnResult.Text = msg;
            MessageBox.Show(msg, "Error de conexión", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private async Task RunManualBackupAsync()
    {
        if (_isBackingUp)
        {
            _backupCts?.Cancel();
            return;
        }

        SwitchPage(0);
        SaveUiToConfig(false);
        _isBackingUp = true;
        _backupCts = new CancellationTokenSource();
        _btnRunNow.Text = "Cancelar respaldo";
        _btnRunNow.FillColor = Theme.Danger;
        _btnRunNow.HoverColor = Theme.DangerHover;
        _btnRunNow.Invalidate();
        _pillStatus.SetState("●  Ejecutando", Theme.WarningSoft, Theme.Warning);
        _progressBar.Style = ProgressBarStyle.Marquee;
        _txtLiveLog.Clear();

        var progress = new Progress<string>(msg => _lblLiveStatus.Text = msg);

        try
        {
            var record = await _engine.RunBackupAsync(_config, "Manual", progress, _backupCts.Token);
            RefreshDashboardAndHistory();

            if (record.Success)
            {
                _pillStatus.SetState("●  Listo", Theme.SuccessSoft, Theme.Success);
                _lblLiveStatus.Text = record.Summary;
            }
            else
            {
                _pillStatus.SetState("●  Con error", Theme.DangerSoft, Theme.Danger);
                _lblLiveStatus.Text = record.Summary;
            }
        }
        finally
        {
            _isBackingUp = false;
            _progressBar.Style = ProgressBarStyle.Continuous;
            _progressBar.Value = 0;
            _btnRunNow.Text = "Ejecutar respaldo ahora";
            _btnRunNow.FillColor = Theme.Success;
            _btnRunNow.HoverColor = Theme.SuccessHover;
            _btnRunNow.Invalidate();
            _backupCts?.Dispose();
            _backupCts = null;
        }
    }

    private void AppendLiveLog(string line)
    {
        if (InvokeRequired)
        {
            BeginInvoke(() => AppendLiveLog(line));
            return;
        }
        _txtLiveLog.AppendText(line + Environment.NewLine);
    }

    private void RefreshDashboardAndHistory()
    {
        _historyRecords = HistoryStore.LoadAll();
        _dgvHistory.Rows.Clear();

        foreach (var r in _historyRecords)
        {
            string estado = r.Success ? "OK" : "ERROR";
            int idx = _dgvHistory.Rows.Add(
                r.StartTime.ToString("yyyy-MM-dd HH:mm:ss"),
                estado,
                r.Trigger,
                $"{r.DurationSeconds:F1}s",
                r.ZipSizeBytes > 0 ? HistoryStore.FormatBytes(r.ZipSizeBytes) : "-",
                r.Summary
            );

            var row = _dgvHistory.Rows[idx];
            row.Cells["Estado"].Style.ForeColor = r.Success ? Theme.Success : Theme.Danger;
            row.Cells["Estado"].Style.Font = Theme.FontBodyBold;
        }

        if (_historyRecords.Count > 0)
        {
            var last = _historyRecords[0];
            _kpiLastRun.Text = last.Success ? "EXITOSO" : "CON ERROR";
            _kpiLastRun.ForeColor = last.Success ? Theme.Success : Theme.Danger;
            _cardLastRun.AccentTopColor = last.Success ? Theme.Success : Theme.Danger;
            _cardLastRun.Invalidate();
            _kpiLastRunSub.Text = last.StartTime.ToString("dd/MM/yyyy HH:mm");

            _kpiLastSize.Text = last.ZipSizeBytes > 0 ? HistoryStore.FormatBytes(last.ZipSizeBytes) : "-";
            _kpiLastSizeSub.Text = $"{last.DatabasesBackedUp} DB(s) • {last.DurationSeconds:F1}s";
        }
        else
        {
            _kpiLastRun.Text = "Sin registros";
            _kpiLastRun.ForeColor = Theme.TextPrimary;
            _cardLastRun.AccentTopColor = Theme.BorderStrong;
            _cardLastRun.Invalidate();
            _kpiLastRunSub.Text = "-";
            _kpiLastSize.Text = "-";
            _kpiLastSizeSub.Text = "-";
        }

        UpdateKpiDestination();
        ShowSelectedHistoryLog();
    }

    private void UpdateKpiDestination()
    {
        string name = string.IsNullOrWhiteSpace(_config.PrimaryBackupDir)
            ? "No definido"
            : Path.GetFileName(_config.PrimaryBackupDir.TrimEnd('\\', '/'));
        _kpiDest.Text = string.IsNullOrWhiteSpace(name) ? _config.PrimaryBackupDir : name;
        _kpiDestSub.Text = _config.PrimaryBackupDir;
    }

    private void ShowSelectedHistoryLog()
    {
        if (_dgvHistory.SelectedRows.Count == 0)
        {
            _txtHistoryLog.Text = _historyRecords.Count == 0
                ? "Todavía no hay ejecuciones registradas."
                : "Selecciona una ejecución para ver el detalle del log.";
            return;
        }

        int idx = _dgvHistory.SelectedRows[0].Index;
        if (idx < 0 || idx >= _historyRecords.Count) return;

        var rec = _historyRecords[idx];
        if (!string.IsNullOrEmpty(rec.LogFilePath) && File.Exists(rec.LogFilePath))
            _txtHistoryLog.Text = File.ReadAllText(rec.LogFilePath);
        else
            _txtHistoryLog.Text = $"Resumen: {rec.Summary}\r\nArchivo de log no encontrado: {rec.LogFilePath}";
    }

    private void RefreshTaskStatus()
    {
        var st = TaskSchedulerService.GetStatus(_config.ScheduledTaskName);
        if (!st.Exists)
            _pillTaskState.SetState("No configurada", Theme.SurfaceAlt, Theme.TextSecondary);
        else if (st.StateText == "Requiere Admin")
            _pillTaskState.SetState("Requiere Admin", Theme.WarningSoft, Theme.Warning);
        else if (st.Enabled)
            _pillTaskState.SetState($"●  {st.StateText}", Theme.SuccessSoft, Theme.Success);
        else
            _pillTaskState.SetState("●  Pausada", Theme.WarningSoft, Theme.Warning);

        _lblTaskNext.Text = $"Próxima ejecución: {st.NextRunTime}";
        _lblTaskLast.Text = $"Última ejecución: {st.LastRunTime}";
        _lblTaskResult.Text = $"Último resultado: {st.LastResult}";

        _btnToggleTask.Enabled = st.Exists && st.StateText != "Requiere Admin";
        _btnToggleTask.Text = st.Enabled ? "Desactivar tarea" : "Activar tarea";

        if (!st.Exists)
        {
            _kpiNextRun.Text = "No programada";
            _kpiNextRun.ForeColor = Theme.TextPrimary;
            _cardNextRun.AccentTopColor = Theme.BorderStrong;
        }
        else if (st.StateText == "Requiere Admin")
        {
            _kpiNextRun.Text = "REQUIERE ADMIN";
            _kpiNextRun.ForeColor = Theme.Warning;
            _cardNextRun.AccentTopColor = Theme.Warning;
        }
        else if (st.Enabled)
        {
            _kpiNextRun.Text = "ACTIVA";
            _kpiNextRun.ForeColor = Theme.Success;
            _cardNextRun.AccentTopColor = Theme.Success;
        }
        else
        {
            _kpiNextRun.Text = "PAUSADA";
            _kpiNextRun.ForeColor = Theme.Warning;
            _cardNextRun.AccentTopColor = Theme.Warning;
        }
        _cardNextRun.Invalidate();
        _kpiNextRunSub.Text = st.NextRunTime;
    }

    private void RegisterScheduledTask()
    {
        SaveUiToConfig(false);
        string exePath = Environment.ProcessPath ?? Application.ExecutablePath;
        var (ok, msg) = TaskSchedulerService.CreateOrUpdateTask(_config, exePath);
        MessageBox.Show(msg, ok ? "Tarea programada" : "Error",
            MessageBoxButtons.OK, ok ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
        RefreshTaskStatus();
    }

    private void ToggleScheduledTask()
    {
        var st = TaskSchedulerService.GetStatus(_config.ScheduledTaskName);
        if (!st.Exists) return;

        var (ok, msg) = TaskSchedulerService.SetEnabled(_config.ScheduledTaskName, !st.Enabled);
        MessageBox.Show(msg, ok ? "Tarea programada" : "Error",
            MessageBoxButtons.OK, ok ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
        RefreshTaskStatus();
    }

    private void DeleteScheduledTask()
    {
        var confirm = MessageBox.Show($"¿Seguro que deseas eliminar la tarea '{_config.ScheduledTaskName}'?",
            "Confirmar", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (confirm != DialogResult.Yes) return;

        var (ok, msg) = TaskSchedulerService.DeleteTask(_config.ScheduledTaskName);
        MessageBox.Show(msg, ok ? "Tarea programada" : "Error",
            MessageBoxButtons.OK, ok ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
        RefreshTaskStatus();
    }

    private static void BrowseFolder(TextBox target, string description)
    {
        using var fbd = new FolderBrowserDialog
        {
            Description = description,
            UseDescriptionForTitle = true,
            SelectedPath = Directory.Exists(target.Text) ? target.Text : string.Empty
        };
        if (fbd.ShowDialog() == DialogResult.OK)
            target.Text = fbd.SelectedPath;
    }

    private async Task CheckUpdatesOnStartupAsync()
    {
        try
        {
            var result = await UpdateService.CheckForUpdateAsync();
            if (result.Success && result.UpdateAvailable && result.Update != null && !IsDisposed)
            {
                using var dlg = new UpdateDialog(result.Update);
                dlg.ShowDialog(this);
            }
        }
        catch
        {
            // Silent on startup
        }
    }

    private async Task CheckUpdatesInteractiveAsync(RoundedButton button)
    {
        string original = button.Text;
        button.Enabled = false;
        button.Text = "Comprobando...";
        try
        {
            var result = await UpdateService.CheckForUpdateAsync();
            if (result.Success && result.UpdateAvailable && result.Update != null)
            {
                using var dlg = new UpdateDialog(result.Update);
                dlg.ShowDialog(this);
            }
            else if (result.Success)
            {
                MessageBox.Show(result.Message, "Actualizaciones",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            else
            {
                MessageBox.Show(result.Message, "Actualizaciones",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
        finally
        {
            button.Text = original;
            button.Enabled = true;
        }
    }

    private static void OpenFolder(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        try
        {
            Directory.CreateDirectory(path);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show($"No se pudo abrir la carpeta:\n{ex.Message}", "Error", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}
