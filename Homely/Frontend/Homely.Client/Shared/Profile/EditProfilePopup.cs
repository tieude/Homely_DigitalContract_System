using Homely.Client.Shared.UI;

namespace Homely.Client.Shared.Profile;

/// <summary>
/// Popup "Chỉnh sửa hồ sơ" dùng chung Admin/User: điền sẵn dữ liệu hiện tại,
/// cho chọn nhanh ảnh 4 loại giấy tờ, "Lưu thay đổi" gọi PUT /api/profile/me (+ upload ảnh đã chọn).
/// </summary>
public sealed class EditProfilePopup : Form
{
    private static readonly string[] GenderOptions = { "Nam", "Nữ", "Khác" };
    private static readonly string[] MaritalOptions = { "Độc thân", "Đã kết hôn", "Ly hôn", "Góa", "Khác" };

    private readonly ThemePalette _palette;
    private readonly ProfileDetailDto _profile;

    private readonly TextBox _txtFullName = NewText(150);
    private readonly DateTimePicker _dtpDob = new()
    {
        Format = DateTimePickerFormat.Custom,
        CustomFormat = "dd/MM/yyyy",
        ShowCheckBox = true,
        Dock = DockStyle.Fill,
        MaxDate = DateTime.Today,
        MinDate = new DateTime(1900, 1, 1)
    };
    private readonly ComboBox _cboGender = NewCombo(GenderOptions);
    private readonly TextBox _txtEthnicity = NewText(50);
    private readonly TextBox _txtReligion = NewText(50);
    private readonly TextBox _txtNationality = NewText(80);
    private readonly ComboBox _cboMarital = NewCombo(MaritalOptions);
    private readonly TextBox _txtPlaceOfBirth = NewText(150);
    private readonly TextBox _txtEmail = NewText(150);
    private readonly TextBox _txtPhone = NewText(20);

    private readonly TextBox _txtPermCountry = NewText(80);
    private readonly TextBox _txtPermProvince = NewText(100);
    private readonly TextBox _txtPermWard = NewText(100);
    private readonly TextBox _txtPermStreet = NewText(200);
    private readonly TextBox _txtTempAddress = NewText(300);

    private readonly TextBox _txtCccd = NewText(20);
    private readonly TextBox _txtDriverLicense = NewText(30);
    private readonly TextBox _txtLicensePlate = NewText(30);

    private readonly TextBox _txtBankNo = NewText(50);
    private readonly TextBox _txtBankName = NewText(100);
    private readonly TextBox _txtBankBranch = NewText(150);

    private readonly Dictionary<string, string> _pendingImages = new();
    private readonly Dictionary<string, Label> _imageStatus = new();
    private readonly Button _btnSave;
    private readonly Button _btnCancel;

    public EditProfilePopup(ThemePalette palette, ProfileDetailDto profile)
    {
        _palette = palette;
        _profile = profile;

        Text = "Chỉnh sửa hồ sơ cá nhân";
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(900, 760);
        MinimumSize = new Size(720, 520);
        BackColor = ThemeHelper.PageBg;
        Font = HomelyUi.FontBody;
        ShowInTaskbar = false;
        MaximizeBox = true;
        MinimizeBox = false;

        // ---------- Header ----------
        var header = new Panel { Dock = DockStyle.Top, Height = 64, BackColor = _palette.Primary, Padding = new Padding(20, 10, 20, 8) };
        var lblTitle = ProfileUi.MakeLabel("Chỉnh sửa hồ sơ cá nhân", new Font("Segoe UI", 14F, FontStyle.Bold), Color.White);
        lblTitle.Location = new Point(20, 8);
        var lblSub = ProfileUi.MakeLabel("Cập nhật thông tin rồi bấm \"Lưu thay đổi\". Các ô để trống sẽ được lưu là \"Chưa cập nhật\".", HomelyUi.FontSubtitle, Color.FromArgb(235, 245, 255));
        lblSub.Location = new Point(22, 38);
        header.Controls.Add(lblTitle);
        header.Controls.Add(lblSub);

        // ---------- Footer ----------
        var footer = new Panel { Dock = DockStyle.Bottom, Height = 60, BackColor = Color.White, Padding = new Padding(20, 12, 20, 12) };
        footer.Paint += (_, e) =>
        {
            using var pen = new Pen(ThemeHelper.Border);
            e.Graphics.DrawLine(pen, 0, 0, footer.Width, 0);
        };
        _btnSave = HomelyUi.MakePrimaryButton("Lưu thay đổi", _palette, 150, 36);
        _btnSave.Dock = DockStyle.Right;
        _btnSave.Click += async (_, _) => await SaveAsync();
        _btnCancel = HomelyUi.MakeOutlineButton("Hủy", 100, 36);
        _btnCancel.Dock = DockStyle.Right;
        _btnCancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        var spacer = new Panel { Dock = DockStyle.Right, Width = 10 };
        footer.Controls.Add(_btnCancel);
        footer.Controls.Add(spacer);
        footer.Controls.Add(_btnSave);

        // ---------- Body (AutoScroll) ----------
        var body = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(20, 16, 12, 16) };
        var form = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            BackColor = Color.Transparent
        };
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));

        AddSection(form, "1. Thông tin định danh & liên hệ");
        AddPair(form, "Họ và tên *", _txtFullName, "Ngày tháng năm sinh (bỏ tick nếu chưa có)", _dtpDob);
        AddPair(form, "Giới tính", _cboGender, "Dân tộc", _txtEthnicity);
        AddPair(form, "Tôn giáo", _txtReligion, "Quốc tịch", _txtNationality);
        AddPair(form, "Tình trạng hôn nhân", _cboMarital, "Nơi sinh", _txtPlaceOfBirth);
        AddPair(form, "Mail cá nhân", _txtEmail, "Số điện thoại cá nhân", _txtPhone);

        AddSection(form, "2. Hộ khẩu thường trú & Tạm trú");
        AddPair(form, "Quốc gia", _txtPermCountry, "Thành phố / Tỉnh", _txtPermProvince);
        AddPair(form, "Xã / Phường", _txtPermWard, "Số nhà / Đường", _txtPermStreet);
        AddFull(form, "Địa chỉ tạm trú hiện tại", _txtTempAddress);

        AddSection(form, "3. Giấy tờ & Phương tiện");
        AddPair(form, "Số CCCD (9-12 chữ số)", _txtCccd, "Số bằng lái (nếu có)", _txtDriverLicense);
        AddPair(form, "Biển số xe", _txtLicensePlate, null, null);

        AddSection(form, "4. Thông tin ngân hàng");
        AddPair(form, "Số tài khoản (STK)", _txtBankNo, "Ngân hàng", _txtBankName);
        AddFull(form, "Chi nhánh", _txtBankBranch);

        AddSection(form, "5. Ảnh giấy tờ (chọn nhanh — tải lên khi bấm \"Lưu thay đổi\")");
        AddPair(form, null, MakeImagePicker(ProfileDocTypes.CccdFront), null, MakeImagePicker(ProfileDocTypes.CccdBack));
        AddPair(form, null, MakeImagePicker(ProfileDocTypes.DriverLicense), null, MakeImagePicker(ProfileDocTypes.VehiclePlate));

        body.Controls.Add(form);

        Controls.Add(body);
        Controls.Add(footer);
        Controls.Add(header);

        AcceptButton = null;
        CancelButton = _btnCancel;

        _txtPhone.KeyPress += DigitsAndPhoneChars;
        _txtCccd.KeyPress += (_, e) => { if (!char.IsControl(e.KeyChar) && !char.IsDigit(e.KeyChar)) e.Handled = true; };
        _txtBankNo.KeyPress += (_, e) => { if (!char.IsControl(e.KeyChar) && !char.IsDigit(e.KeyChar)) e.Handled = true; };

        FillData();
    }

    // ======================================================================
    // Builders
    // ======================================================================
    private static TextBox NewText(int maxLength) => new() { Dock = DockStyle.Fill, MaxLength = maxLength, Font = HomelyUi.FontBody };

    private static ComboBox NewCombo(string[] items)
    {
        var cbo = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList, Font = HomelyUi.FontBody };
        cbo.Items.Add("(Chưa chọn)");
        cbo.Items.AddRange(items);
        cbo.SelectedIndex = 0;
        return cbo;
    }

    private void AddSection(TableLayoutPanel form, string title)
    {
        var bar = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Dock = DockStyle.Fill, Margin = new Padding(0, form.Controls.Count == 0 ? 0 : 14, 0, 8) };
        bar.Controls.Add(new Panel { Width = 4, Height = 20, BackColor = _palette.Primary, Margin = new Padding(0, 2, 8, 0) });
        bar.Controls.Add(ProfileUi.MakeLabel(title, HomelyUi.FontSection, ThemeHelper.TextPrimary));
        int row = form.RowCount;
        form.RowCount = row + 1;
        form.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        form.Controls.Add(bar, 0, row);
        form.SetColumnSpan(bar, 2);
    }

    private static Control MakeFieldBlock(string? caption, Control input)
    {
        var block = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            ColumnCount = 1,
            RowCount = caption == null ? 1 : 2,
            Margin = new Padding(0, 0, 14, 10)
        };
        block.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        if (caption != null)
        {
            block.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            var lbl = ProfileUi.MakeLabel(caption, HomelyUi.FontBodyBold, ThemeHelper.TextPrimary);
            lbl.Margin = new Padding(0, 0, 0, 4);
            block.Controls.Add(lbl, 0, 0);
        }
        block.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        input.Margin = new Padding(0);
        block.Controls.Add(input, 0, caption == null ? 0 : 1);
        return block;
    }

    private static void AddPair(TableLayoutPanel form, string? cap1, Control? in1, string? cap2, Control? in2)
    {
        int row = form.RowCount;
        form.RowCount = row + 1;
        form.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        if (in1 != null) form.Controls.Add(MakeFieldBlock(cap1, in1), 0, row);
        if (in2 != null) form.Controls.Add(MakeFieldBlock(cap2, in2), 1, row);
    }

    private static void AddFull(TableLayoutPanel form, string caption, Control input)
    {
        int row = form.RowCount;
        form.RowCount = row + 1;
        form.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var block = MakeFieldBlock(caption, input);
        form.Controls.Add(block, 0, row);
        form.SetColumnSpan(block, 2);
    }

    private Control MakeImagePicker(string docType)
    {
        var panel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Color.White,
            Padding = new Padding(10, 8, 10, 8)
        };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        panel.Paint += (_, e) =>
        {
            using var pen = new Pen(ThemeHelper.Border);
            e.Graphics.DrawRectangle(pen, 0, 0, panel.Width - 1, panel.Height - 1);
        };

        var btn = HomelyUi.MakeOutlineButton("Chọn ảnh", 96, 32);
        btn.ForeColor = _palette.Primary;
        btn.FlatAppearance.BorderColor = _palette.Primary;
        btn.Margin = new Padding(0, 0, 10, 0);

        var hasExisting = !string.IsNullOrWhiteSpace(_profile.GetImagePath(docType));
        var info = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Dock = DockStyle.Fill, Margin = new Padding(0) };
        info.Controls.Add(ProfileUi.MakeLabel(ProfileDocTypes.DisplayName(docType), HomelyUi.FontBodyBold, ThemeHelper.TextPrimary));
        var status = ProfileUi.MakeLabel(hasExisting ? "Đã có ảnh trên hệ thống" : "Chưa có ảnh", new Font("Segoe UI", 8.5F), hasExisting ? _palette.Primary : ThemeHelper.Warning);
        status.MaximumSize = new Size(260, 0);
        info.Controls.Add(status);
        _imageStatus[docType] = status;

        btn.Click += (_, _) =>
        {
            var file = ProfileUi.PickImageFile(this, "Chọn ảnh " + ProfileDocTypes.DisplayName(docType));
            if (file == null) return;
            _pendingImages[docType] = file;
            status.Text = "Sẽ tải lên: " + Path.GetFileName(file);
            status.ForeColor = ThemeHelper.TextPrimary;
        };

        panel.Controls.Add(btn, 0, 0);
        panel.Controls.Add(info, 1, 0);
        return panel;
    }

    private static void DigitsAndPhoneChars(object? sender, KeyPressEventArgs e)
    {
        if (char.IsControl(e.KeyChar) || char.IsDigit(e.KeyChar) || e.KeyChar is '+' or ' ' or '-' or '.' or '(' or ')') return;
        e.Handled = true;
    }

    // ======================================================================
    // Data
    // ======================================================================
    private void FillData()
    {
        var p = _profile;
        _txtFullName.Text = p.FullName ?? string.Empty;
        if (!string.IsNullOrWhiteSpace(p.DateOfBirth) && DateTime.TryParse(p.DateOfBirth, out var dob) && dob >= _dtpDob.MinDate && dob <= _dtpDob.MaxDate)
        {
            _dtpDob.Value = dob;
            _dtpDob.Checked = true;
        }
        else
        {
            _dtpDob.Value = new DateTime(2000, 1, 1);
            _dtpDob.Checked = false;
        }
        SelectCombo(_cboGender, p.Gender);
        _txtEthnicity.Text = p.Ethnicity ?? string.Empty;
        _txtReligion.Text = p.Religion ?? string.Empty;
        _txtNationality.Text = p.Nationality ?? string.Empty;
        SelectCombo(_cboMarital, p.MaritalStatus);
        _txtPlaceOfBirth.Text = p.PlaceOfBirth ?? string.Empty;
        _txtEmail.Text = p.Email ?? string.Empty;
        _txtPhone.Text = p.Phone ?? string.Empty;

        _txtPermCountry.Text = p.PermCountry ?? string.Empty;
        _txtPermProvince.Text = p.PermProvince ?? string.Empty;
        _txtPermWard.Text = p.PermWard ?? string.Empty;
        _txtPermStreet.Text = p.PermStreet ?? string.Empty;
        _txtTempAddress.Text = p.TempAddress ?? string.Empty;

        _txtCccd.Text = p.Cccd ?? string.Empty;
        _txtDriverLicense.Text = p.DriverLicenseNo ?? string.Empty;
        _txtLicensePlate.Text = p.LicensePlate ?? string.Empty;

        _txtBankNo.Text = p.BankAccountNo ?? string.Empty;
        _txtBankName.Text = p.BankName ?? string.Empty;
        _txtBankBranch.Text = p.BankBranch ?? string.Empty;
    }

    private static void SelectCombo(ComboBox cbo, string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) { cbo.SelectedIndex = 0; return; }
        var idx = cbo.FindStringExact(value.Trim());
        if (idx < 0)
        {
            cbo.Items.Add(value.Trim());
            idx = cbo.Items.Count - 1;
        }
        cbo.SelectedIndex = idx;
    }

    private static string ComboValue(ComboBox cbo) => cbo.SelectedIndex <= 0 ? string.Empty : cbo.SelectedItem?.ToString() ?? string.Empty;

    private string? ValidateInputs()
    {
        if (_txtFullName.Text.Trim().Length < 2) return "Họ và tên phải có ít nhất 2 ký tự.";
        var email = _txtEmail.Text.Trim();
        if (email.Length > 0 && !System.Text.RegularExpressions.Regex.IsMatch(email, @"^[^@\s]+@[^@\s]+\.[^@\s]+$"))
            return "Mail cá nhân không hợp lệ.";
        var phone = _txtPhone.Text.Trim();
        if (phone.Length > 0 && (phone.Count(char.IsDigit) < 8)) return "Số điện thoại không hợp lệ (tối thiểu 8 chữ số).";
        var cccd = _txtCccd.Text.Trim();
        if (cccd.Length > 0 && (cccd.Length < 9 || cccd.Length > 12 || !cccd.All(char.IsDigit))) return "Số CCCD phải gồm 9-12 chữ số.";
        return null;
    }

    private async Task SaveAsync()
    {
        var err = ValidateInputs();
        if (err != null) { HomelyUi.ShowError(err, "Dữ liệu chưa hợp lệ"); return; }

        _btnSave.Enabled = false;
        _btnCancel.Enabled = false;
        var oldText = _btnSave.Text;
        _btnSave.Text = "Đang lưu...";
        UseWaitCursor = true;
        try
        {
            await ProfileApi.UpdateMyProfileAsync(new
            {
                full_name = _txtFullName.Text.Trim(),
                date_of_birth = _dtpDob.Checked ? _dtpDob.Value.ToString("yyyy-MM-dd") : string.Empty,
                gender = ComboValue(_cboGender),
                ethnicity = _txtEthnicity.Text.Trim(),
                religion = _txtReligion.Text.Trim(),
                nationality = _txtNationality.Text.Trim(),
                marital_status = ComboValue(_cboMarital),
                place_of_birth = _txtPlaceOfBirth.Text.Trim(),
                email = _txtEmail.Text.Trim(),
                phone = _txtPhone.Text.Trim(),
                perm_country = _txtPermCountry.Text.Trim(),
                perm_province = _txtPermProvince.Text.Trim(),
                perm_ward = _txtPermWard.Text.Trim(),
                perm_street = _txtPermStreet.Text.Trim(),
                temp_address = _txtTempAddress.Text.Trim(),
                cccd = _txtCccd.Text.Trim(),
                driver_license_no = _txtDriverLicense.Text.Trim(),
                license_plate = _txtLicensePlate.Text.Trim(),
                bank_account_no = _txtBankNo.Text.Trim(),
                bank_name = _txtBankName.Text.Trim(),
                bank_branch = _txtBankBranch.Text.Trim()
            });

            var failed = new List<string>();
            foreach (var (docType, file) in _pendingImages)
            {
                try
                {
                    _imageStatus[docType].Text = "Đang tải lên...";
                    await ProfileApi.UploadImageAsync(docType, file);
                    _imageStatus[docType].Text = "Đã tải lên thành công";
                }
                catch (Exception ex)
                {
                    failed.Add($"{ProfileDocTypes.DisplayName(docType)}: {ex.Message}");
                }
            }

            if (failed.Count > 0)
                HomelyUi.ShowError("Đã lưu thông tin hồ sơ nhưng một số ảnh tải lên thất bại:\n" + string.Join("\n", failed));
            else
                HomelyUi.ShowInfo("Đã lưu thay đổi hồ sơ cá nhân.");

            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception ex)
        {
            HomelyUi.ShowError("Không lưu được hồ sơ: " + ex.Message);
        }
        finally
        {
            UseWaitCursor = false;
            if (!IsDisposed)
            {
                _btnSave.Text = oldText;
                _btnSave.Enabled = true;
                _btnCancel.Enabled = true;
            }
        }
    }
}
