using System.Text.RegularExpressions;
using Homely.Client.Auth.Api;
using Homely.Client.Auth.Dtos;
using Homely.Client.Shared.UI;

namespace Homely.Client.Auth.Forms;

public sealed class ForgotPasswordForm : Form
{
    private readonly TextBox _txtIdentifier = new();
    private readonly TextBox _txtNewPassword = new();
    private readonly TextBox _txtConfirmPassword = new();
    private readonly Button _btnReset;

    public ForgotPasswordForm()
    {
        Text = "Homely — Quên mật khẩu";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        ClientSize = new Size(424, 340);
        BackColor = ThemeHelper.CardBg;
        AutoScaleMode = AutoScaleMode.Dpi;

        var header = new Panel { Dock = DockStyle.Top, Height = 52, BackColor = ThemeHelper.AuthRed.Primary, Padding = new Padding(20, 12, 20, 12) };
        header.Controls.Add(new Label { Text = "Khôi phục mật khẩu (OTP Backend 5000)", Font = HomelyUi.FontSection, ForeColor = Color.White, Dock = DockStyle.Fill, UseMnemonic = false });

        Controls.Add(new Label { Text = "Email / Tên đăng nhập / SĐT *", Font = HomelyUi.FontBodyBold, Location = new Point(24, 70), AutoSize = true, UseMnemonic = false });
        _txtIdentifier.Location = new Point(24, 92);
        _txtIdentifier.Size = new Size(372, 26);

        Controls.Add(new Label { Text = "Mật khẩu mới (>= 8 ký tự, hoa/thường/số/đặc biệt) *", Font = HomelyUi.FontBodyBold, Location = new Point(24, 130), AutoSize = true, UseMnemonic = false });
        _txtNewPassword.Location = new Point(24, 152);
        _txtNewPassword.Size = new Size(372, 26);
        _txtNewPassword.UseSystemPasswordChar = true;

        Controls.Add(new Label { Text = "Xác nhận mật khẩu mới *", Font = HomelyUi.FontBodyBold, Location = new Point(24, 190), AutoSize = true, UseMnemonic = false });
        _txtConfirmPassword.Location = new Point(24, 212);
        _txtConfirmPassword.Size = new Size(372, 26);
        _txtConfirmPassword.UseSystemPasswordChar = true;

        _btnReset = HomelyUi.MakePrimaryButton("Gửi mã OTP & Đặt lại mật khẩu", ThemeHelper.AuthRed, 372, 38);
        _btnReset.Location = new Point(24, 262);
        _btnReset.Click += async (_, _) => await ResetWithOtpAsync();

        Controls.AddRange(new Control[] { _txtIdentifier, _txtNewPassword, _txtConfirmPassword, _btnReset, header });
        AcceptButton = _btnReset;
    }

    private static string? ValidateStrongPassword(string pw)
    {
        if (pw.Length < 8) return "Mật khẩu mới phải có ít nhất 8 ký tự.";
        if (!Regex.IsMatch(pw, "[A-Z]")) return "Mật khẩu mới phải có ít nhất 1 chữ viết hoa (A-Z).";
        if (!Regex.IsMatch(pw, "[a-z]")) return "Mật khẩu mới phải có ít nhất 1 chữ viết thường (a-z).";
        if (!Regex.IsMatch(pw, "[0-9]")) return "Mật khẩu mới phải có ít nhất 1 chữ số (0-9).";
        if (!Regex.IsMatch(pw, @"[^A-Za-z0-9\s]")) return "Mật khẩu mới phải có ít nhất 1 ký tự đặc biệt (VD: !@#$%^&*).";
        return null;
    }

    private async Task ResetWithOtpAsync()
    {
        var ident = _txtIdentifier.Text.Trim();
        var newPw = _txtNewPassword.Text;
        if (string.IsNullOrWhiteSpace(ident))
        {
            HomelyUi.ShowError("Vui lòng nhập email, tên đăng nhập hoặc SĐT.");
            return;
        }
        var pwErr = ValidateStrongPassword(newPw);
        if (pwErr != null)
        {
            HomelyUi.ShowError(pwErr);
            return;
        }
        if (newPw != _txtConfirmPassword.Text)
        {
            HomelyUi.ShowError("Mật khẩu xác nhận không khớp.");
            return;
        }

        _btnReset.Enabled = false;
        _btnReset.Text = "Đang gửi OTP...";
        try
        {
            var reqRes = await AuthApi.ForgotPasswordAsync(ident);
            if (reqRes == null) return;

            using var otpDlg = new OtpVerificationDialog(
                ThemeHelper.AuthRed,
                "Xác thực OTP Khôi phục mật khẩu",
                "Backend (5000) đã gửi mã OTP tới email tài khoản. Chứng thư số CA vẫn được giữ nguyên.",
                reqRes.Email ?? ident,
                async otp =>
                {
                    await AuthApi.ResetPasswordAsync(new ResetPasswordRequest
                    {
                        Identifier = ident,
                        OtpCode = otp,
                        NewPassword = newPw
                    });
                },
                async () =>
                {
                    var again = await AuthApi.ForgotPasswordAsync(ident);
                    return new OtpResendResult
                    {
                        ExpiresInSeconds = again?.ExpiresInSeconds > 0 ? again.ExpiresInSeconds : 300,
                        ResendAfterSeconds = again?.ResendAfterSeconds > 0 ? again.ResendAfterSeconds : 60,
                        Message = again?.Message,
                        DebugOtp = again?.DebugOtp
                    };
                },
                reqRes.ExpiresInSeconds > 0 ? reqRes.ExpiresInSeconds : 300,
                reqRes.ResendAfterSeconds > 0 ? reqRes.ResendAfterSeconds : 60,
                reqRes.DebugOtp);

            if (otpDlg.ShowDialog(this) == DialogResult.OK)
            {
                HomelyUi.ShowInfo("Đặt lại mật khẩu thành công. Vui lòng đăng nhập lại bằng mật khẩu mới.");
                DialogResult = DialogResult.OK;
                Close();
            }
        }
        catch (Exception ex)
        {
            HomelyUi.ShowError(ex.Message);
        }
        finally
        {
            if (!IsDisposed)
            {
                _btnReset.Enabled = true;
                _btnReset.Text = "Gửi mã OTP & Đặt lại mật khẩu";
            }
        }
    }
}
