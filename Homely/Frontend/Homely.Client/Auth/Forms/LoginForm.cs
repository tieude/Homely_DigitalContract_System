using Homely.Client.Auth.Api;
using Homely.Client.Shared.UI;

namespace Homely.Client.Auth.Forms;

public sealed class LoginForm : Form
{
    private readonly TextBox _txtIdentifier = new();
    private readonly TextBox _txtPassword = new();
    private readonly CheckBox _chkShowPassword = new();
    private readonly Button _btnLogin;
    private readonly Label _lblError = new();

    public LoginForm()
    {
        Text = "Homely — Đăng nhập hệ thống";
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        ClientSize = new Size(440, 470);
        BackColor = ThemeHelper.PageBg;
        AutoScaleMode = AutoScaleMode.Dpi;

        var banner = new Panel
        {
            Dock = DockStyle.Top,
            Height = 96,
            BackColor = ThemeHelper.AuthRed.Primary,
            Padding = new Padding(24, 20, 24, 16)
        };
        banner.Controls.Add(new Label
        {
            Text = "Quản lý căn hộ, hợp đồng số & thanh toán",
            Font = HomelyUi.FontSubtitle,
            ForeColor = Color.FromArgb(254, 226, 226),
            Dock = DockStyle.Bottom,
            Height = 22
        });
        banner.Controls.Add(new Label
        {
            Text = "HOMELY PORTAL",
            Font = new Font("Segoe UI", 18F, FontStyle.Bold),
            ForeColor = Color.White,
            Dock = DockStyle.Top,
            Height = 36
        });

        var card = HomelyUi.MakeCardPanel(new Padding(24));
        card.Location = new Point(24, 116);
        card.Size = new Size(392, 330);

        var lblTitle = new Label
        {
            Text = "Đăng nhập tài khoản",
            Font = HomelyUi.FontSection,
            ForeColor = ThemeHelper.TextPrimary,
            Location = new Point(24, 18),
            AutoSize = true
        };

        var lblId = new Label { Text = "Tên đăng nhập / Email / SĐT", Font = HomelyUi.FontBodyBold, Location = new Point(24, 56), AutoSize = true };
        _txtIdentifier.Location = new Point(24, 78);
        _txtIdentifier.Size = new Size(344, 28);
        _txtIdentifier.Font = HomelyUi.FontBody;
        _txtIdentifier.PlaceholderText = "admin hoặc user";

        var lblPw = new Label { Text = "Mật khẩu", Font = HomelyUi.FontBodyBold, Location = new Point(24, 118), AutoSize = true };
        _txtPassword.Location = new Point(24, 140);
        _txtPassword.Size = new Size(344, 28);
        _txtPassword.Font = HomelyUi.FontBody;
        _txtPassword.UseSystemPasswordChar = true;
        _txtPassword.PlaceholderText = "Nhập mật khẩu...";

        _chkShowPassword.Text = "Hiện mật khẩu";
        _chkShowPassword.Location = new Point(24, 174);
        _chkShowPassword.AutoSize = true;
        _chkShowPassword.Font = HomelyUi.FontSubtitle;
        _chkShowPassword.CheckedChanged += (_, _) => _txtPassword.UseSystemPasswordChar = !_chkShowPassword.Checked;

        _lblError.Location = new Point(24, 200);
        _lblError.Size = new Size(344, 22);
        _lblError.ForeColor = ThemeHelper.Danger;
        _lblError.Font = new Font("Segoe UI", 8.5F);

        _btnLogin = HomelyUi.MakePrimaryButton("Đăng nhập", ThemeHelper.AuthRed, 344, 38);
        _btnLogin.Location = new Point(24, 228);
        _btnLogin.Click += async (_, _) => await HandleLoginAsync();

        var lnkRegister = new LinkLabel
        {
            Text = "Đăng ký tài khoản mới",
            Location = new Point(24, 282),
            AutoSize = true,
            LinkColor = ThemeHelper.AuthRed.Primary
        };
        lnkRegister.Click += (_, _) =>
        {
            using var f = new RegisterForm();
            f.ShowDialog(this);
        };

        var lnkForgot = new LinkLabel
        {
            Text = "Quên mật khẩu?",
            Location = new Point(268, 282),
            AutoSize = true,
            LinkColor = ThemeHelper.TextMuted
        };
        lnkForgot.Click += (_, _) =>
        {
            using var f = new ForgotPasswordForm();
            f.ShowDialog(this);
        };

        card.Controls.AddRange(new Control[]
        {
            lblTitle, lblId, _txtIdentifier, lblPw, _txtPassword,
            _chkShowPassword, _lblError, _btnLogin, lnkRegister, lnkForgot
        });

        Controls.Add(card);
        Controls.Add(banner);
        AcceptButton = _btnLogin;
    }

    private async Task HandleLoginAsync()
    {
        _lblError.Text = string.Empty;
        var ident = _txtIdentifier.Text.Trim();
        var pw = _txtPassword.Text;

        if (string.IsNullOrWhiteSpace(ident) || string.IsNullOrWhiteSpace(pw))
        {
            _lblError.Text = "Vui lòng nhập đầy đủ tên đăng nhập và mật khẩu.";
            return;
        }

        _btnLogin.Enabled = false;
        _btnLogin.Text = "Đang đăng nhập...";
        try
        {
            await AuthApi.LoginAsync(ident, pw);
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception ex)
        {
            _lblError.Text = ex.Message;
        }
        finally
        {
            _btnLogin.Enabled = true;
            _btnLogin.Text = "Đăng nhập";
        }
    }
}
