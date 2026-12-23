using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace ADNBackup.UI;

public static class Theme
{
    // Dark Mode Palette (Slate / Midnight)
    public static readonly Color BgWindow = Color.FromArgb(15, 23, 42);        // Slate 900
    public static readonly Color BgSidebar = Color.FromArgb(11, 17, 32);       // Deep Navy
    public static readonly Color BgSidebarHover = Color.FromArgb(24, 34, 53);  // Slate 850
    public static readonly Color BgCard = Color.FromArgb(30, 41, 59);          // Slate 800
    public static readonly Color BgInput = Color.FromArgb(15, 23, 42);         // Slate 900
    public static readonly Color BgTopBar = Color.FromArgb(19, 28, 46);        // Slate 875
    public static readonly Color BgConsole = Color.FromArgb(7, 11, 20);        // Ultra Dark
    public static readonly Color SurfaceAlt = Color.FromArgb(39, 51, 72);      // Slate 750

    public static readonly Color Border = Color.FromArgb(51, 65, 85);          // Slate 700
    public static readonly Color BorderStrong = Color.FromArgb(71, 85, 105);   // Slate 600

    // Accents
    public static readonly Color Primary = Color.FromArgb(59, 130, 246);       // Blue 500
    public static readonly Color PrimaryHover = Color.FromArgb(37, 99, 235);   // Blue 600
    public static readonly Color PrimarySoft = Color.FromArgb(30, 58, 138);    // Blue 900

    public static readonly Color Success = Color.FromArgb(34, 197, 94);        // Green 500
    public static readonly Color SuccessHover = Color.FromArgb(22, 163, 74);   // Green 600
    public static readonly Color SuccessSoft = Color.FromArgb(20, 83, 45);     // Green 900

    public static readonly Color Danger = Color.FromArgb(239, 68, 68);         // Red 500
    public static readonly Color DangerHover = Color.FromArgb(220, 38, 38);    // Red 600
    public static readonly Color DangerSoft = Color.FromArgb(127, 29, 29);     // Red 900

    public static readonly Color Warning = Color.FromArgb(245, 158, 11);       // Amber 500
    public static readonly Color WarningSoft = Color.FromArgb(120, 53, 15);    // Amber 900

    // Text
    public static readonly Color TextPrimary = Color.FromArgb(241, 245, 249);  // Slate 100
    public static readonly Color TextSecondary = Color.FromArgb(148, 163, 184);// Slate 400
    public static readonly Color TextMuted = Color.FromArgb(100, 116, 139);    // Slate 500
    public static readonly Color TextLight = Color.White;

    // Typography
    public static readonly Font FontBrand = new("Segoe UI", 12f, FontStyle.Bold);
    public static readonly Font FontPageTitle = new("Segoe UI", 13.5f, FontStyle.Bold);
    public static readonly Font FontSubtitle = new("Segoe UI", 8.75f, FontStyle.Regular);
    public static readonly Font FontSection = new("Segoe UI", 10.25f, FontStyle.Bold);
    public static readonly Font FontBody = new("Segoe UI", 9.25f, FontStyle.Regular);
    public static readonly Font FontBodyBold = new("Segoe UI", 9.25f, FontStyle.Bold);
    public static readonly Font FontNav = new("Segoe UI", 9.5f, FontStyle.Regular);
    public static readonly Font FontNavBold = new("Segoe UI", 9.5f, FontStyle.Bold);
    public static readonly Font FontKpiLabel = new("Segoe UI", 7.5f, FontStyle.Bold);
    public static readonly Font FontKpiValue = new("Segoe UI", 14f, FontStyle.Bold);
    public static readonly Font FontBadge = new("Segoe UI", 8.25f, FontStyle.Bold);
    public static readonly Font FontMono = new("Consolas", 9f, FontStyle.Regular);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    private static Icon? _cachedIcon;

    public static Icon? LoadAppIcon()
    {
        if (_cachedIcon != null)
            return _cachedIcon;

        try
        {
            var asm = typeof(Theme).Assembly;
            string? resName = asm.GetManifestResourceNames()
                .FirstOrDefault(n => n.EndsWith("adn-backup.ico", StringComparison.OrdinalIgnoreCase));
            if (resName != null)
            {
                using var stream = asm.GetManifestResourceStream(resName);
                if (stream != null)
                {
                    _cachedIcon = new Icon(stream);
                    return _cachedIcon;
                }
            }
        }
        catch { }

        try
        {
            if (!string.IsNullOrEmpty(Environment.ProcessPath))
                _cachedIcon = Icon.ExtractAssociatedIcon(Environment.ProcessPath);
        }
        catch { }

        return _cachedIcon;
    }

    public static void EnableDarkTitleBar(IntPtr handle)
    {
        try
        {
            int useDark = 1;
            // DWMWA_USE_IMMUTABLE_DARK_MODE (Windows 10 20H1+ / Windows 11)
            DwmSetWindowAttribute(handle, 20, ref useDark, sizeof(int));
        }
        catch
        {
            // Ignore on older Windows versions
        }
    }

    public static GraphicsPath CreateRoundedRect(Rectangle bounds, int radius)
    {
        var path = new GraphicsPath();
        int d = radius * 2;
        if (d <= 0)
        {
            path.AddRectangle(bounds);
            return path;
        }
        path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static Label CreateLabel(string text, Font? font = null, Color? color = null)
    {
        return new Label
        {
            Text = text,
            Font = font ?? FontBody,
            ForeColor = color ?? TextPrimary,
            BackColor = Color.Transparent,
            AutoSize = true
        };
    }

    public static Color ResolveEffectiveBackColor(Control? control, Color fallback)
    {
        var cur = control;
        while (cur != null)
        {
            if (cur is CardPanel cp)
                return cp.FillColor;
            if (cur.BackColor != Color.Transparent && cur.BackColor.A == 255)
                return cur.BackColor;
            cur = cur.Parent;
        }
        return fallback;
    }

    public static TextBox CreateTextBox(bool isPassword = false)
    {
        return new TextBox
        {
            BackColor = BgInput,
            ForeColor = TextPrimary,
            BorderStyle = BorderStyle.None,
            Font = FontBody,
            UseSystemPasswordChar = isPassword,
            Dock = DockStyle.Fill
        };
    }

    public static StyledInput CreateStyledTextBox(out TextBox inner, bool isPassword = false)
    {
        inner = CreateTextBox(isPassword);
        var box = new StyledInput(inner);
        return box;
    }

    public static NumericUpDown CreateNumeric(decimal min, decimal max, decimal value)
    {
        return new NumericUpDown
        {
            BackColor = BgInput,
            ForeColor = TextPrimary,
            BorderStyle = BorderStyle.None,
            Font = FontBody,
            Minimum = min,
            Maximum = max,
            Value = Math.Clamp(value, min, max),
            Dock = DockStyle.Fill
        };
    }

    public static StyledInput CreateStyledNumeric(decimal min, decimal max, decimal value, out NumericUpDown inner)
    {
        inner = CreateNumeric(min, max, value);
        var box = new StyledInput(inner) { Margin = new Padding(0, 2, 12, 2) };
        return box;
    }

    public static RoundedButton CreateButton(string text, Color backColor, Color hoverColor, Color foreColor, int width = 160, int height = 34)
    {
        return new RoundedButton
        {
            Text = text,
            FillColor = backColor,
            HoverColor = hoverColor,
            ForeColor = foreColor,
            Font = FontBodyBold,
            Size = new Size(width, height),
            CornerRadius = 7,
            BorderThickness = 0
        };
    }

    public static RoundedButton CreateSecondaryButton(string text, int width = 130, int height = 30)
    {
        return new RoundedButton
        {
            Text = text,
            FillColor = SurfaceAlt,
            HoverColor = BorderStrong,
            ForeColor = TextPrimary,
            Font = FontBody,
            Size = new Size(width, height),
            CornerRadius = 7,
            BorderColor = BorderStrong,
            BorderThickness = 1
        };
    }

    public static void StyleDataGrid(DataGridView dgv)
    {
        dgv.BackgroundColor = BgCard;
        dgv.BorderStyle = BorderStyle.None;
        dgv.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
        dgv.GridColor = Border;
        dgv.EnableHeadersVisualStyles = false;
        dgv.RowHeadersVisible = false;
        dgv.AllowUserToAddRows = false;
        dgv.AllowUserToDeleteRows = false;
        dgv.AllowUserToResizeRows = false;
        dgv.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        dgv.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;

        dgv.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
        dgv.ColumnHeadersHeight = 36;
        dgv.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
        {
            BackColor = BgInput,
            ForeColor = TextSecondary,
            Font = new Font("Segoe UI", 8.25f, FontStyle.Bold),
            Padding = new Padding(10, 0, 10, 0),
            SelectionBackColor = BgInput,
            SelectionForeColor = TextSecondary
        };

        dgv.RowTemplate.Height = 34;
        dgv.DefaultCellStyle = new DataGridViewCellStyle
        {
            BackColor = BgCard,
            ForeColor = TextPrimary,
            Font = FontBody,
            Padding = new Padding(10, 0, 10, 0),
            SelectionBackColor = PrimarySoft,
            SelectionForeColor = TextLight
        };

        dgv.AlternatingRowsDefaultCellStyle = new DataGridViewCellStyle
        {
            BackColor = Color.FromArgb(24, 34, 52),
            ForeColor = TextPrimary,
            Font = FontBody,
            Padding = new Padding(10, 0, 10, 0),
            SelectionBackColor = PrimarySoft,
            SelectionForeColor = TextLight
        };
    }
}

public class CardPanel : Panel
{
    public Color FillColor { get; set; } = Theme.BgCard;
    public Color BorderColor { get; set; } = Theme.Border;
    public int CornerRadius { get; set; } = 10;
    public Color AccentTopColor { get; set; } = Color.Empty;

    public CardPanel()
    {
        DoubleBuffered = true;
        BackColor = Theme.BgWindow;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        e.Graphics.Clear(Parent?.BackColor ?? Theme.BgWindow);

        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        using var path = Theme.CreateRoundedRect(rect, CornerRadius);
        using var brush = new SolidBrush(FillColor);
        e.Graphics.FillPath(brush, path);

        if (AccentTopColor != Color.Empty)
        {
            e.Graphics.SetClip(path);
            using var accentBrush = new SolidBrush(AccentTopColor);
            e.Graphics.FillRectangle(accentBrush, 0, 0, Width, 3);
            e.Graphics.ResetClip();
        }

        using var pen = new Pen(BorderColor, 1f);
        e.Graphics.DrawPath(pen, path);
    }
}

public class StyledInput : Panel
{
    private bool _isFocused;
    public Color FillColor { get; set; } = Theme.BgInput;
    public Color BorderColor { get; set; } = Theme.BorderStrong;
    public Color FocusBorderColor { get; set; } = Theme.Primary;
    public int CornerRadius { get; set; } = 6;

    public StyledInput(Control innerControl)
    {
        DoubleBuffered = true;
        Dock = DockStyle.Fill;
        Height = 32;
        Padding = new Padding(10, 6, 10, 5);
        Margin = new Padding(0, 2, 12, 2);
        BackColor = Theme.BgInput;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);

        innerControl.Enter += (_, _) => { _isFocused = true; Invalidate(); };
        innerControl.Leave += (_, _) => { _isFocused = false; Invalidate(); };
        Controls.Add(innerControl);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        Color parentBg = Theme.ResolveEffectiveBackColor(Parent, Theme.BgCard);
        e.Graphics.Clear(parentBg);

        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        using var path = Theme.CreateRoundedRect(rect, CornerRadius);
        using var brush = new SolidBrush(FillColor);
        e.Graphics.FillPath(brush, path);

        using var pen = new Pen(_isFocused ? FocusBorderColor : BorderColor, _isFocused ? 1.5f : 1f);
        e.Graphics.DrawPath(pen, path);
    }
}

public class RoundedButton : Button
{
    private bool _isHovered;
    private bool _isPressed;

    public Color FillColor { get; set; } = Theme.Primary;
    public Color HoverColor { get; set; } = Theme.PrimaryHover;
    public Color BorderColor { get; set; } = Theme.BorderStrong;
    public int BorderThickness { get; set; } = 0;
    public int CornerRadius { get; set; } = 7;

    public RoundedButton()
    {
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        Cursor = Cursors.Hand;
        DoubleBuffered = true;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    protected override void OnMouseEnter(EventArgs e) { _isHovered = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _isHovered = false; _isPressed = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { _isPressed = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { _isPressed = false; Invalidate(); base.OnMouseUp(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        Color parentBg = Theme.ResolveEffectiveBackColor(Parent, Theme.BgCard);
        e.Graphics.Clear(parentBg);

        Color bg = !Enabled
            ? Theme.BgInput
            : (_isPressed ? ControlPaint.Dark(HoverColor, 0.12f) : (_isHovered ? HoverColor : FillColor));

        Color fg = !Enabled ? Theme.TextMuted : ForeColor;

        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        using var path = Theme.CreateRoundedRect(rect, CornerRadius);
        using var brush = new SolidBrush(bg);
        e.Graphics.FillPath(brush, path);

        if (BorderThickness > 0)
        {
            using var pen = new Pen(Enabled ? BorderColor : Theme.Border, BorderThickness);
            e.Graphics.DrawPath(pen, path);
        }

        TextRenderer.DrawText(
            e.Graphics,
            Text,
            Font,
            ClientRectangle,
            fg,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }
}

public class StatusPill : Control
{
    public Color PillBackColor { get; set; } = Theme.SuccessSoft;
    public Color PillForeColor { get; set; } = Theme.Success;

    public StatusPill()
    {
        DoubleBuffered = true;
        Size = new Size(116, 28);
        Font = Theme.FontBadge;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    public void SetState(string text, Color backColor, Color foreColor)
    {
        Text = text;
        PillBackColor = backColor;
        PillForeColor = foreColor;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        Color parentBg = Theme.ResolveEffectiveBackColor(Parent, Theme.BgTopBar);
        e.Graphics.Clear(parentBg);

        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        using var path = Theme.CreateRoundedRect(rect, Height / 2);
        using var brush = new SolidBrush(PillBackColor);
        e.Graphics.FillPath(brush, path);

        TextRenderer.DrawText(
            e.Graphics,
            Text,
            Font,
            ClientRectangle,
            PillForeColor,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }
}

public class SidebarNavButton : Button
{
    private bool _isHovered;
    public bool IsActive { get; set; }
    public string IconGlyph { get; set; } = "•";

    public SidebarNavButton()
    {
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        Cursor = Cursors.Hand;
        Size = new Size(204, 42);
        Font = Theme.FontNav;
        ForeColor = Theme.TextSecondary;
        DoubleBuffered = true;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    protected override void OnMouseEnter(EventArgs e) { _isHovered = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _isHovered = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        e.Graphics.Clear(Theme.BgSidebar);

        if (IsActive)
        {
            using var path = Theme.CreateRoundedRect(new Rectangle(0, 2, Width - 1, Height - 5), 8);
            using var bgBrush = new SolidBrush(Theme.PrimarySoft);
            e.Graphics.FillPath(bgBrush, path);

            using var barPath = Theme.CreateRoundedRect(new Rectangle(0, 9, 4, Height - 19), 2);
            using var barBrush = new SolidBrush(Color.FromArgb(96, 165, 250));
            e.Graphics.FillPath(barBrush, barPath);
        }
        else if (_isHovered)
        {
            using var path = Theme.CreateRoundedRect(new Rectangle(0, 2, Width - 1, Height - 5), 8);
            using var bgBrush = new SolidBrush(Theme.BgSidebarHover);
            e.Graphics.FillPath(bgBrush, path);
        }

        Color fg = IsActive ? Color.White : (_isHovered ? Theme.TextPrimary : Theme.TextSecondary);
        var iconRect = new Rectangle(14, 0, 26, Height);
        var textRect = new Rectangle(42, 0, Width - 50, Height);

        TextRenderer.DrawText(e.Graphics, IconGlyph, new Font("Segoe UI Symbol", 11f), iconRect,
            IsActive ? Color.FromArgb(96, 165, 250) : fg,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

        TextRenderer.DrawText(e.Graphics, Text, IsActive ? Theme.FontNavBold : Theme.FontNav, textRect,
            fg, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }
}
