using System.Drawing.Drawing2D;
using System.Security.Cryptography;
using System.Text;

namespace ADNBackup.UI;

public class LoginForm : Form
{
    private const string ExpectedUser = "sysDump";
    private const string ExpectedPass = "$y50uw9";

    private readonly TextBox _txtUser;
    private readonly TextBox _txtPass;
    private readonly Label _lblError;

    public LoginForm()
    {
        Text = "Iniciar sesión — ADN Backup Manager";
        Icon = Theme.LoadAppIcon();
        Size = new Size(420, 420);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterScreen;
        MaximizeBox = false;
        MinimizeBox = false;
        BackColor = Theme.BgWindow;
        ForeColor = Theme.TextPrimary;
        Font = Theme.FontBody;
        DoubleBuffered = true;

        var card = new CardPanel
        {
            Location = new Point(24, 24),
            Size = new Size(356, 334),
            Padding = new Padding(28, 24, 28, 24),
            AccentTopColor = Theme.Primary
        };

        // Brand badge centered at top
        var badge = new Panel
        {
            Location = new Point((card.Width - 46) / 2, 22),
            Size = new Size(46, 46),
            BackColor = Theme.BgCard
        };
        badge.Paint += (_, e) =>
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using var path = Theme.CreateRoundedRect(new Rectangle(0, 0, 45, 45), 11);
            using var brush = new SolidBrush(Theme.Primary);
            e.Graphics.FillPath(brush, path);
            TextRenderer.DrawText(e.Graphics, "ADN", new Font("Segoe UI", 9.5f, FontStyle.Bold),
                new Rectangle(0, 0, 46, 46), Color.White,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        };

        var lblTitle = new Label
        {
            Text = "ADN Backup Manager",
            Font = Theme.FontBrand,
            ForeColor = Theme.TextPrimary,
            BackColor = Theme.BgCard,
            Location = new Point(24, 78),
            Size = new Size(card.Width - 48, 26),
            TextAlign = ContentAlignment.MiddleCenter
        };

        var lblSub = new Label
        {
            Text = "Ingresa tus credenciales de soporte para continuar",
            Font = Theme.FontSubtitle,
            ForeColor = Theme.TextSecondary,
            BackColor = Theme.BgCard,
            Location = new Point(20, 105),
            Size = new Size(card.Width - 40, 20),
            TextAlign = ContentAlignment.MiddleCenter
        };

        var lblUser = new Label
        {
            Text = "Usuario",
            Font = Theme.FontBodyBold,
            ForeColor = Theme.TextSecondary,
            BackColor = Theme.BgCard,
            Location = new Point(28, 138),
            AutoSize = true
        };

        var boxUser = Theme.CreateStyledTextBox(out _txtUser);
        boxUser.Dock = DockStyle.None;
        boxUser.Location = new Point(28, 160);
        boxUser.Size = new Size(300, 34);
        boxUser.Margin = new Padding(0);

        var lblPass = new Label
        {
            Text = "Contraseña",
            Font = Theme.FontBodyBold,
            ForeColor = Theme.TextSecondary,
            BackColor = Theme.BgCard,
            Location = new Point(28, 204),
            AutoSize = true
        };

        var boxPass = Theme.CreateStyledTextBox(out _txtPass, isPassword: true);
        boxPass.Dock = DockStyle.None;
        boxPass.Location = new Point(28, 226);
        boxPass.Size = new Size(300, 34);
        boxPass.Margin = new Padding(0);

        var chkShow = new CheckBox
        {
            Text = "Mostrar contraseña",
            AutoSize = true,
            Font = new Font("Segoe UI", 8.2f),
            ForeColor = Theme.TextSecondary,
            BackColor = Theme.BgCard,
            Location = new Point(28, 264)
        };
        chkShow.CheckedChanged += (_, _) => _txtPass.UseSystemPasswordChar = !chkShow.Checked;

        _lblError = new Label
        {
            Text = string.Empty,
            Font = new Font("Segoe UI", 8.4f, FontStyle.Bold),
            ForeColor = Theme.Danger,
            BackColor = Theme.BgCard,
            Location = new Point(28, 286),
            Size = new Size(300, 18),
            TextAlign = ContentAlignment.MiddleLeft
        };

        var btnLogin = Theme.CreateButton("Iniciar sesión", Theme.Primary, Theme.PrimaryHover, Color.White, 186, 36);
        btnLogin.Location = new Point(142, 284);
        btnLogin.Click += (_, _) => TryLogin();

        var btnCancel = Theme.CreateSecondaryButton("Salir", 104, 36);
        btnCancel.Location = new Point(28, 284);
        btnCancel.Click += (_, _) =>
        {
            DialogResult = DialogResult.Cancel;
            Close();
        };

        // Adjust card height to fit error message cleanly above buttons
        card.Height = 356;
        Height = 442;
        btnCancel.Location = new Point(28, 306);
        btnLogin.Location = new Point(142, 306);

        card.Controls.AddRange(new Control[]
        {
            badge, lblTitle, lblSub,
            lblUser, boxUser,
            lblPass, boxPass,
            chkShow, _lblError,
            btnCancel, btnLogin
        });

        Controls.Add(card);

        AcceptButton = btnLogin;
        CancelButton = btnCancel;
        Shown += (_, _) => _txtUser.Focus();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Theme.EnableDarkTitleBar(Handle);
    }

    private void TryLogin()
    {
        string user = _txtUser.Text.Trim();
        string pass = _txtPass.Text;

        bool userOk = FixedEquals(user, ExpectedUser);
        bool passOk = FixedEquals(pass, ExpectedPass);

        if (userOk && passOk)
        {
            DialogResult = DialogResult.OK;
            Close();
            return;
        }

        _lblError.Text = "Usuario o contraseña incorrectos.";
        _txtPass.Clear();
        _txtPass.Focus();
    }

    private static bool FixedEquals(string a, string b)
    {
        byte[] ba = Encoding.UTF8.GetBytes(a);
        byte[] bb = Encoding.UTF8.GetBytes(b);
        return ba.Length == bb.Length && CryptographicOperations.FixedTimeEquals(ba, bb);
    }
}
