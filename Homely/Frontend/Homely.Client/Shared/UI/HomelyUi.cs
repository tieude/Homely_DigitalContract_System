namespace Homely.Client.Shared.UI;

public static class HomelyUi
{
    public static Font FontTitle => new("Segoe UI", 16F, FontStyle.Bold);
    public static Font FontSubtitle => new("Segoe UI", 9.5F, FontStyle.Regular);
    public static Font FontSection => new("Segoe UI", 11F, FontStyle.Bold);
    public static Font FontBody => new("Segoe UI", 9.5F, FontStyle.Regular);
    public static Font FontBodyBold => new("Segoe UI", 9.5F, FontStyle.Bold);
    public static Font FontKpiValue => new("Segoe UI", 22F, FontStyle.Bold);

    public static Panel MakeCardPanel(Padding? padding = null)
    {
        var p = new Panel
        {
            BackColor = ThemeHelper.CardBg,
            Padding = padding ?? new Padding(16),
            Margin = new Padding(0),
        };
        p.Paint += (_, e) =>
        {
            using var pen = new Pen(ThemeHelper.Border, 1);
            e.Graphics.DrawRectangle(pen, 0, 0, p.Width - 1, p.Height - 1);
        };
        return p;
    }

    public static Panel MakeKpiCard(string title, out Label lblValue, string subtitle, ThemePalette palette, bool filled = false)
    {
        var card = new Panel
        {
            BackColor = filled ? palette.Primary : ThemeHelper.CardBg,
            Padding = new Padding(14, 10, 14, 10),
            Dock = DockStyle.Fill,
            MinimumSize = new Size(0, 96),
            Margin = new Padding(0, 0, 12, 0)
        };
        if (!filled)
        {
            card.Paint += (_, e) =>
            {
                using var pen = new Pen(ThemeHelper.Border, 1);
                e.Graphics.DrawRectangle(pen, 0, 0, card.Width - 1, card.Height - 1);
            };
        }

        var lblTitle = new Label
        {
            Text = title,
            Font = FontBodyBold,
            ForeColor = filled ? Color.White : ThemeHelper.TextPrimary,
            Dock = DockStyle.Fill,
            AutoSize = false,
            TextAlign = ContentAlignment.MiddleLeft,
            UseMnemonic = false
        };

        lblValue = new Label
        {
            Text = "0",
            Font = FontKpiValue,
            ForeColor = filled ? Color.White : ThemeHelper.TextPrimary,
            Dock = DockStyle.Fill,
            AutoSize = false,
            AutoEllipsis = true,
            TextAlign = ContentAlignment.MiddleLeft,
            UseMnemonic = false
        };

        var lblSub = new Label
        {
            Text = subtitle,
            Font = new Font("Segoe UI", 8.5F),
            ForeColor = filled ? Color.FromArgb(224, 242, 254) : palette.Primary,
            Dock = DockStyle.Fill,
            AutoSize = false,
            TextAlign = ContentAlignment.MiddleLeft,
            UseMnemonic = false
        };

        var tbl = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = Color.Transparent,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        tbl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        tbl.RowStyles.Add(new RowStyle(SizeType.Absolute, 20));
        tbl.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        tbl.RowStyles.Add(new RowStyle(SizeType.Absolute, 20));
        tbl.Controls.Add(lblTitle, 0, 0);
        tbl.Controls.Add(lblValue, 0, 1);
        tbl.Controls.Add(lblSub, 0, 2);

        card.Controls.Add(tbl);
        return card;
    }

    public static Label FindKpiSubLabel(Control root)
    {
        var labels = new List<Label>();
        void Collect(Control c)
        {
            foreach (Control child in c.Controls)
            {
                if (child is Label lbl) labels.Add(lbl);
                if (child.HasChildren) Collect(child);
            }
        }
        Collect(root);
        return labels.LastOrDefault() ?? new Label();
    }

    public static Button MakePrimaryButton(string text, ThemePalette palette, int width = 140, int height = 34)
    {
        var btn = new Button
        {
            Text = text,
            Width = width,
            Height = height,
            BackColor = palette.Primary,
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
            Font = FontBodyBold,
            Cursor = Cursors.Hand
        };
        btn.FlatAppearance.BorderSize = 0;
        btn.FlatAppearance.MouseOverBackColor = palette.PrimaryHover;
        return btn;
    }

    public static Button MakeOutlineButton(string text, int width = 120, int height = 34)
    {
        var btn = new Button
        {
            Text = text,
            Width = width,
            Height = height,
            BackColor = Color.White,
            ForeColor = ThemeHelper.TextPrimary,
            FlatStyle = FlatStyle.Flat,
            Font = FontBodyBold,
            Cursor = Cursors.Hand
        };
        btn.FlatAppearance.BorderColor = ThemeHelper.Border;
        btn.FlatAppearance.BorderSize = 1;
        return btn;
    }

    public static Button MakeDangerOutlineButton(string text, int width = 110, int height = 34)
    {
        var btn = new Button
        {
            Text = text,
            Width = width,
            Height = height,
            BackColor = Color.White,
            ForeColor = ThemeHelper.Danger,
            FlatStyle = FlatStyle.Flat,
            Font = FontBodyBold,
            Cursor = Cursors.Hand
        };
        btn.FlatAppearance.BorderColor = Color.FromArgb(252, 165, 165);
        btn.FlatAppearance.BorderSize = 1;
        return btn;
    }

    public static void StyleGrid(DataGridView grid, ThemePalette palette)
    {
        grid.BackgroundColor = Color.White;
        grid.BorderStyle = BorderStyle.None;
        grid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
        grid.GridColor = ThemeHelper.Border;
        grid.EnableHeadersVisualStyles = false;
        grid.AllowUserToAddRows = false;
        grid.AllowUserToDeleteRows = false;
        grid.AllowUserToResizeRows = false;
        grid.ReadOnly = true;
        grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        grid.MultiSelect = false;
        grid.RowHeadersVisible = false;
        grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        grid.RowTemplate.Height = 38;
        grid.ColumnHeadersHeight = 36;
        grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single;
        grid.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
        {
            BackColor = Color.FromArgb(249, 250, 251),
            ForeColor = ThemeHelper.TextMuted,
            Font = new Font("Segoe UI", 8.5F, FontStyle.Bold),
            Alignment = DataGridViewContentAlignment.MiddleLeft,
            Padding = new Padding(8, 0, 8, 0)
        };
        grid.DefaultCellStyle = new DataGridViewCellStyle
        {
            BackColor = Color.White,
            ForeColor = ThemeHelper.TextPrimary,
            Font = FontBody,
            SelectionBackColor = palette.PrimarySoft,
            SelectionForeColor = ThemeHelper.TextPrimary,
            Padding = new Padding(8, 0, 8, 0)
        };
    }

    public static string FormatVnd(decimal amount) => $"{amount:N0}đ";

    public static void ShowInfo(string message, string title = "Thông báo") =>
        MessageBox.Show(message, title, MessageBoxButtons.OK, MessageBoxIcon.Information);

    public static void ShowError(string message, string title = "Lỗi") =>
        MessageBox.Show(message, title, MessageBoxButtons.OK, MessageBoxIcon.Error);

    public static bool Confirm(string message, string title = "Xác nhận") =>
        MessageBox.Show(message, title, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
}

public sealed class OtpResendResult
{
    public int ExpiresInSeconds { get; set; } = 300;
    public int ResendAfterSeconds { get; set; } = 60;
    public string? Message { get; set; }
    public string? DebugOtp { get; set; }
}

/// <summary>
/// Popup Modal nhập mã OTP 6 chữ số dùng chung (Đăng ký CA 5050, Ký số CA 5050, Quên/Đổi mật khẩu Backend 5000).
/// </summary>
public sealed class OtpVerificationDialog : Form
{
    private readonly ThemePalette _palette;
    private readonly Func<string, Task> _onVerifyAsync;
    private readonly Func<Task<OtpResendResult?>>? _onResendAsync;
    private readonly TextBox _txtOtp;
    private readonly Label _lblError;
    private readonly Label _lblCountdown;
    private readonly Button _btnConfirm;
    private readonly Button _btnResend;
    private readonly Button _btnClose;
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 1000 };
    private int _expiresRemaining;
    private int _resendRemaining;
    private bool _verifying;

    public OtpVerificationDialog(
        ThemePalette palette,
        string title,
        string subtitle,
        string targetEmail,
        Func<string, Task> onVerifyAsync,
        Func<Task<OtpResendResult?>>? onResendAsync = null,
        int expiresInSeconds = 300,
        int resendAfterSeconds = 60,
        string? debugOtp = null)
    {
        _palette = palette;
        _onVerifyAsync = onVerifyAsync;
        _onResendAsync = onResendAsync;
        _expiresRemaining = Math.Max(60, expiresInSeconds);
        _resendRemaining = Math.Max(0, resendAfterSeconds);

        Text = title;
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(448, 336);
        BackColor = Color.White;
        Font = HomelyUi.FontBody;

        var header = new Panel { Dock = DockStyle.Top, Height = 56, BackColor = _palette.Primary, Padding = new Padding(20, 12, 20, 10) };
        header.Controls.Add(new Label
        {
            Text = title,
            Font = HomelyUi.FontSection,
            ForeColor = Color.White,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            UseMnemonic = false
        });

        var body = new Panel { Dock = DockStyle.Fill, Padding = new Padding(24, 16, 24, 12) };

        var lblSub = new Label
        {
            Text = string.IsNullOrWhiteSpace(targetEmail) ? subtitle : $"{subtitle}\nEmail nhận mã: {targetEmail}",
            Font = HomelyUi.FontBody,
            ForeColor = ThemeHelper.TextPrimary,
            Location = new Point(24, 14),
            MaximumSize = new Size(400, 0),
            AutoSize = true,
            UseMnemonic = false
        };

        var lblPrompt = new Label
        {
            Text = "Nhập mã OTP gồm 6 chữ số:",
            Font = HomelyUi.FontBodyBold,
            ForeColor = ThemeHelper.TextPrimary,
            Location = new Point(24, 68),
            AutoSize = true,
            UseMnemonic = false
        };

        _txtOtp = new TextBox
        {
            MaxLength = 6,
            Font = new Font("Segoe UI", 16F, FontStyle.Bold),
            TextAlign = HorizontalAlignment.Center,
            Location = new Point(24, 92),
            Size = new Size(400, 38),
            PlaceholderText = "••••••"
        };
        if (!string.IsNullOrWhiteSpace(debugOtp))
            _txtOtp.Text = debugOtp.Trim();

        _txtOtp.KeyPress += (_, e) =>
        {
            if (!char.IsControl(e.KeyChar) && !char.IsDigit(e.KeyChar))
                e.Handled = true;
        };

        _lblCountdown = new Label
        {
            Location = new Point(24, 138),
            AutoSize = true,
            Font = new Font("Segoe UI", 8.8F, FontStyle.Bold),
            ForeColor = _palette.Primary,
            UseMnemonic = false
        };

        _lblError = new Label
        {
            Text = string.Empty,
            Location = new Point(24, 162),
            MaximumSize = new Size(400, 44),
            AutoSize = true,
            Font = new Font("Segoe UI", 8.8F, FontStyle.Regular),
            ForeColor = ThemeHelper.Danger,
            Visible = false,
            UseMnemonic = false
        };

        var btnRow = new FlowLayoutPanel
        {
            Location = new Point(24, 214),
            Size = new Size(400, 42),
            WrapContents = false
        };

        _btnConfirm = HomelyUi.MakePrimaryButton("Xác nhận", _palette, 150, 36);
        _btnConfirm.Margin = new Padding(0, 0, 10, 0);

        _btnResend = HomelyUi.MakeOutlineButton("Gửi lại mã OTP", 150, 36);
        _btnResend.ForeColor = _palette.Primary;
        _btnResend.FlatAppearance.BorderColor = _palette.Primary;
        _btnResend.Margin = new Padding(0, 0, 10, 0);
        _btnResend.Visible = _onResendAsync != null;

        _btnClose = HomelyUi.MakeOutlineButton("Đóng", 80, 36);
        _btnClose.Margin = new Padding(0);
        _btnClose.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };

        btnRow.Controls.Add(_btnConfirm);
        if (_onResendAsync != null) btnRow.Controls.Add(_btnResend);
        btnRow.Controls.Add(_btnClose);

        body.Controls.AddRange(new Control[] { lblSub, lblPrompt, _txtOtp, _lblCountdown, _lblError, btnRow });

        Controls.Add(body);
        Controls.Add(header);

        AcceptButton = _btnConfirm;
        CancelButton = _btnClose;

        _btnConfirm.Click += async (_, _) => await ConfirmAsync();
        _btnResend.Click += async (_, _) => await ResendAsync();
        _timer.Tick += (_, _) => Tick();
        Shown += (_, _) => { _txtOtp.Focus(); _txtOtp.SelectAll(); };
        FormClosed += (_, _) => _timer.Stop();

        UpdateCountdownLabels();
        _timer.Start();
    }

    private void Tick()
    {
        if (_expiresRemaining > 0) _expiresRemaining--;
        if (_resendRemaining > 0) _resendRemaining--;
        UpdateCountdownLabels();
    }

    private void UpdateCountdownLabels()
    {
        if (_expiresRemaining > 0)
        {
            var ts = TimeSpan.FromSeconds(_expiresRemaining);
            _lblCountdown.Text = $"Mã OTP còn hiệu lực: {ts:mm\\:ss}";
            _lblCountdown.ForeColor = _expiresRemaining <= 30 ? ThemeHelper.Warning : _palette.Primary;
        }
        else
        {
            _lblCountdown.Text = "Mã OTP đã hết hạn. Vui lòng bấm \"Gửi lại mã OTP\".";
            _lblCountdown.ForeColor = ThemeHelper.Danger;
        }

        if (_onResendAsync != null && !_verifying)
        {
            if (_resendRemaining > 0)
            {
                _btnResend.Enabled = false;
                _btnResend.Text = $"Gửi lại ({_resendRemaining}s)";
            }
            else
            {
                _btnResend.Enabled = true;
                _btnResend.Text = "Gửi lại mã OTP";
            }
        }
    }

    private void ShowInlineError(string message)
    {
        _lblError.Text = "✖ " + message;
        _lblError.Visible = true;
    }

    private async Task ConfirmAsync()
    {
        if (_verifying) return;
        var otp = _txtOtp.Text.Trim();
        if (otp.Length != 6 || !otp.All(char.IsDigit))
        {
            ShowInlineError("Vui lòng nhập đủ 6 chữ số OTP.");
            _txtOtp.Focus();
            _txtOtp.SelectAll();
            return;
        }

        _verifying = true;
        _lblError.Visible = false;
        _btnConfirm.Enabled = false;
        _btnConfirm.Text = "Đang xác minh...";
        _btnResend.Enabled = false;
        _txtOtp.Enabled = false;
        try
        {
            await _onVerifyAsync(otp);
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception ex)
        {
            if (IsDisposed) return;
            ShowInlineError(ex.Message);
            _txtOtp.Enabled = true;
            _txtOtp.Clear();
            _txtOtp.Focus();
        }
        finally
        {
            _verifying = false;
            if (!IsDisposed)
            {
                _btnConfirm.Enabled = true;
                _btnConfirm.Text = "Xác nhận";
                _txtOtp.Enabled = true;
                UpdateCountdownLabels();
            }
        }
    }

    private async Task ResendAsync()
    {
        if (_onResendAsync == null || _verifying || _resendRemaining > 0) return;
        _btnResend.Enabled = false;
        _btnResend.Text = "Đang gửi...";
        _lblError.Visible = false;
        try
        {
            var res = await _onResendAsync();
            _expiresRemaining = res?.ExpiresInSeconds > 0 ? res.ExpiresInSeconds : 300;
            _resendRemaining = res?.ResendAfterSeconds > 0 ? res.ResendAfterSeconds : 60;
            if (!string.IsNullOrWhiteSpace(res?.DebugOtp))
                _txtOtp.Text = res.DebugOtp.Trim();
            else
                _txtOtp.Clear();
            UpdateCountdownLabels();
            _txtOtp.Focus();
        }
        catch (Exception ex)
        {
            if (IsDisposed) return;
            ShowInlineError(ex.Message);
            _resendRemaining = 0;
            UpdateCountdownLabels();
        }
    }
}
