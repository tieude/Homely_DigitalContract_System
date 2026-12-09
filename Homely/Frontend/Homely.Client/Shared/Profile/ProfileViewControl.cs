using System.Drawing.Drawing2D;
using Homely.Client.Shared.Auth;
using Homely.Client.Shared.UI;

namespace Homely.Client.Shared.Profile;

/// <summary>Tiện ích dựng giao diện dùng chung cho module Hồ sơ cá nhân.</summary>
internal static class ProfileUi
{
    public static Label MakeLabel(string text, Font font, Color color, bool autoSize = true) => new()
    {
        Text = text,
        Font = font,
        ForeColor = color,
        AutoSize = autoSize,
        UseMnemonic = false,
        BackColor = Color.Transparent
    };

    public static string Display(string? value) => string.IsNullOrWhiteSpace(value) ? "Chưa cập nhật" : value.Trim();

    public static string DisplayDate(string? iso)
    {
        if (string.IsNullOrWhiteSpace(iso)) return "Chưa cập nhật";
        return DateTime.TryParse(iso, out var d) ? d.ToString("dd/MM/yyyy") : iso;
    }

    public static string? PickImageFile(IWin32Window owner, string title)
    {
        using var dlg = new OpenFileDialog
        {
            Title = title,
            Filter = "Ảnh (*.jpg;*.jpeg;*.png)|*.jpg;*.jpeg;*.png",
            Multiselect = false,
            CheckFileExists = true
        };
        if (dlg.ShowDialog(owner) != DialogResult.OK) return null;
        var fi = new FileInfo(dlg.FileName);
        if (fi.Length > 8 * 1024 * 1024)
        {
            HomelyUi.ShowError("Ảnh vượt quá dung lượng tối đa 8MB.");
            return null;
        }
        return dlg.FileName;
    }
}

/// <summary>
/// Màn hình xem Hồ sơ cá nhân dùng chung cho Admin (#2563EB) và User (#16A34A).
/// </summary>
public sealed class ProfileViewControl : UserControl
{
    private readonly ThemePalette _palette;
    private readonly ToolTip _toolTip = new();
    private readonly Dictionary<string, Label> _values = new();
    private readonly Dictionary<string, DocumentImageCard> _docCards = new();
    private readonly Label _lblHeroName;
    private readonly Label _lblHeroMeta;
    private readonly Label _lblAvatar;
    private readonly Label _lblStatus;
    private ProfileDetailDto? _profile;
    private bool _loading;

    public ProfileViewControl(ThemePalette palette)
    {
        _palette = palette;
        Dock = DockStyle.Fill;
        BackColor = ThemeHelper.PageBg;
        AutoScroll = true;
        DoubleBuffered = true;
        Padding = new Padding(0, 0, 8, 12);

        var content = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            BackColor = Color.Transparent,
            Padding = new Padding(0)
        };
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        // ---------- Thanh tiêu đề + nút hành động ----------
        var header = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0, 0, 0, 12)
        };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        var titleBox = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Dock = DockStyle.Fill, Margin = new Padding(0) };
        titleBox.Controls.Add(ProfileUi.MakeLabel(AuthSession.IsAdmin ? "Hồ sơ cá nhân (Quản trị viên)" : "Hồ sơ cá nhân (Cư dân)", HomelyUi.FontTitle, ThemeHelper.TextPrimary));
        titleBox.Controls.Add(ProfileUi.MakeLabel("Thông tin định danh, địa chỉ cư trú, ngân hàng và giấy tờ tùy thân của bạn.", HomelyUi.FontSubtitle, ThemeHelper.TextMuted));

        var actions = new FlowLayoutPanel { FlowDirection = FlowDirection.LeftToRight, AutoSize = true, WrapContents = false, Anchor = AnchorStyles.Right | AnchorStyles.Top, Margin = new Padding(0, 6, 0, 0) };
        var btnRefresh = HomelyUi.MakeOutlineButton("Làm mới", 100, 36);
        btnRefresh.Click += async (_, _) => await LoadProfileAsync();
        var btnPassword = HomelyUi.MakeOutlineButton("Đổi mật khẩu", 140, 36);
        btnPassword.ForeColor = _palette.Primary;
        btnPassword.FlatAppearance.BorderColor = _palette.Primary;
        btnPassword.Click += (_, _) => OpenChangePassword();
        var btnEdit = HomelyUi.MakePrimaryButton("Chỉnh sửa hồ sơ", _palette, 160, 36);
        btnEdit.Click += async (_, _) => await OpenEditAsync();
        btnRefresh.Margin = btnPassword.Margin = new Padding(0, 0, 10, 0);
        btnEdit.Margin = new Padding(0);
        actions.Controls.AddRange(new Control[] { btnRefresh, btnPassword, btnEdit });

        header.Controls.Add(titleBox, 0, 0);
        header.Controls.Add(actions, 1, 0);
        content.Controls.Add(header);

        // ---------- Thẻ tóm tắt ----------
        var hero = MakeCard();
        var heroLayout = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 3, RowCount = 1, BackColor = Color.Transparent };
        heroLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 76));
        heroLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        heroLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _lblAvatar = new Label
        {
            Size = new Size(60, 60),
            Font = new Font("Segoe UI", 18F, FontStyle.Bold),
            ForeColor = Color.White,
            BackColor = _palette.Primary,
            TextAlign = ContentAlignment.MiddleCenter,
            UseMnemonic = false,
            Margin = new Padding(0, 0, 12, 0)
        };
        using (var avatarPath = new GraphicsPath())
        {
            // bo tròn avatar
            avatarPath.AddEllipse(0, 0, _lblAvatar.Width - 1, _lblAvatar.Height - 1);
            _lblAvatar.Region = new Region(avatarPath);
        }
        var heroText = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Dock = DockStyle.Fill, Margin = new Padding(0, 4, 0, 0) };
        _lblHeroName = ProfileUi.MakeLabel("Đang tải...", new Font("Segoe UI", 14F, FontStyle.Bold), ThemeHelper.TextPrimary);
        _lblHeroMeta = ProfileUi.MakeLabel("", HomelyUi.FontBody, ThemeHelper.TextMuted);
        heroText.Controls.Add(_lblHeroName);
        heroText.Controls.Add(_lblHeroMeta);
        _lblStatus = ProfileUi.MakeLabel("", HomelyUi.FontBodyBold, _palette.PrimaryText);
        _lblStatus.BackColor = _palette.PrimarySoft;
        _lblStatus.Padding = new Padding(10, 5, 10, 5);
        _lblStatus.Anchor = AnchorStyles.Right;
        heroLayout.Controls.Add(_lblAvatar, 0, 0);
        heroLayout.Controls.Add(heroText, 1, 0);
        heroLayout.Controls.Add(_lblStatus, 2, 0);
        hero.Controls.Add(heroLayout);
        content.Controls.Add(hero);

        // ---------- Nhóm 1: định danh & liên hệ ----------
        content.Controls.Add(MakeSection("1. Thông tin định danh & liên hệ", new[]
        {
            ("full_name", "Họ và tên", 1), ("date_of_birth", "Ngày tháng năm sinh", 1), ("gender", "Giới tính", 1),
            ("ethnicity", "Dân tộc", 1), ("religion", "Tôn giáo", 1), ("nationality", "Quốc tịch", 1),
            ("marital_status", "Tình trạng hôn nhân", 1), ("place_of_birth", "Nơi sinh", 2),
            ("email", "Mail cá nhân", 1), ("phone", "Số điện thoại cá nhân", 1), ("account_email", "Email tài khoản (nhận OTP)", 1),
        }));

        // ---------- Nhóm 2: địa chỉ ----------
        content.Controls.Add(MakeSection("2. Địa chỉ cư trú", new[]
        {
            ("perm_country", "Hộ khẩu thường trú — Quốc gia", 1), ("perm_province", "Hộ khẩu thường trú — Thành phố / Tỉnh", 1), ("perm_ward", "Hộ khẩu thường trú — Xã / Phường", 1),
            ("perm_street", "Hộ khẩu thường trú — Số nhà / Đường", 3),
            ("temp_address", "Địa chỉ tạm trú hiện tại", 3),
        }));

        // ---------- Nhóm 3: ngân hàng ----------
        content.Controls.Add(MakeSection("3. Thông tin ngân hàng", new[]
        {
            ("bank_account_no", "Số tài khoản (STK)", 1), ("bank_name", "Ngân hàng", 1), ("bank_branch", "Chi nhánh", 1),
        }));

        // ---------- Nhóm 4: giấy tờ & phương tiện ----------
        content.Controls.Add(MakeDocumentsSection());

        Controls.Add(content);
        Load += async (_, _) => await LoadProfileAsync();
    }

    // ======================================================================
    // Dựng UI
    // ======================================================================
    private static TableLayoutPanel MakeCard()
    {
        var card = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            BackColor = ThemeHelper.CardBg,
            Padding = new Padding(20, 16, 20, 16),
            Margin = new Padding(0, 0, 0, 14)
        };
        card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        card.Paint += (_, e) =>
        {
            using var pen = new Pen(ThemeHelper.Border, 1);
            e.Graphics.DrawRectangle(pen, 0, 0, card.Width - 1, card.Height - 1);
        };
        return card;
    }

    private Control MakeSectionTitle(string title)
    {
        var bar = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 10) };
        var accent = new Panel { Width = 4, Height = 22, BackColor = _palette.Primary, Margin = new Padding(0, 1, 8, 0) };
        bar.Controls.Add(accent);
        bar.Controls.Add(ProfileUi.MakeLabel(title, HomelyUi.FontSection, ThemeHelper.TextPrimary));
        return bar;
    }

    private Control MakeSection(string title, (string key, string caption, int span)[] fields)
    {
        var card = MakeCard();
        card.Controls.Add(MakeSectionTitle(title));

        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 3,
            Margin = new Padding(0)
        };
        for (int i = 0; i < 3; i++) grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.333F));

        int col = 0, row = 0;
        foreach (var (key, caption, span) in fields)
        {
            if (col + span > 3) { col = 0; row++; }
            var cell = MakeFieldCell(key, caption);
            grid.Controls.Add(cell, col, row);
            if (span > 1) grid.SetColumnSpan(cell, span);
            col += span;
            if (col >= 3) { col = 0; row++; }
        }
        grid.RowCount = row + (col > 0 ? 1 : 0);
        for (int r = 0; r < grid.RowCount; r++) grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        card.Controls.Add(grid);
        return card;
    }

    private Control MakeFieldCell(string key, string caption)
    {
        var cell = new Panel { Dock = DockStyle.Fill, Height = 66, Margin = new Padding(0, 0, 16, 8), BackColor = Color.Transparent };
        var lblCaption = ProfileUi.MakeLabel(caption, new Font("Segoe UI", 8.5F), ThemeHelper.TextMuted, autoSize: false);
        lblCaption.Dock = DockStyle.Top;
        lblCaption.Height = 20;
        lblCaption.AutoEllipsis = true;
        var lblValue = ProfileUi.MakeLabel("—", HomelyUi.FontBodyBold, ThemeHelper.TextPrimary, autoSize: false);
        lblValue.Dock = DockStyle.Fill;
        lblValue.AutoEllipsis = true;
        lblValue.Padding = new Padding(0, 2, 0, 0);
        var line = new Panel { Dock = DockStyle.Bottom, Height = 1, BackColor = ThemeHelper.Border };
        cell.Controls.Add(lblValue);
        cell.Controls.Add(line);
        cell.Controls.Add(lblCaption);
        _values[key] = lblValue;
        return cell;
    }

    private Control MakeDocumentsSection()
    {
        var card = MakeCard();
        card.Controls.Add(MakeSectionTitle("4. Giấy tờ tùy thân & Phương tiện"));
        card.Controls.Add(ProfileUi.MakeLabel("Ảnh hỗ trợ định dạng .jpg, .jpeg, .png (tối đa 8MB). Bấm vào khung trống để thêm ảnh.", HomelyUi.FontSubtitle, ThemeHelper.TextMuted));

        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            RowCount = 2,
            Margin = new Padding(0, 10, 0, 0)
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        for (int i = 0; i < ProfileDocTypes.All.Length; i++)
        {
            var docType = ProfileDocTypes.All[i];
            var docCard = new DocumentImageCard(docType, ProfileDocTypes.DisplayName(docType), _palette)
            {
                Margin = new Padding(i % 2 == 0 ? 0 : 8, 0, i % 2 == 0 ? 8 : 0, 16)
            };
            docCard.UploadRequested += async (_, _) => await UploadDocumentAsync(docType);
            _docCards[docType] = docCard;
            grid.Controls.Add(docCard, i % 2, i / 2);
        }
        card.Controls.Add(grid);
        return card;
    }

    // ======================================================================
    // Dữ liệu
    // ======================================================================
    public async Task LoadProfileAsync()
    {
        if (_loading) return;
        _loading = true;
        try
        {
            var p = await ProfileApi.GetMyProfileAsync();
            if (p == null) return;
            _profile = p;
            BindProfile(p);
            await LoadAllImagesAsync(p);
        }
        catch (Exception ex)
        {
            HomelyUi.ShowError("Không tải được hồ sơ cá nhân: " + ex.Message);
        }
        finally
        {
            _loading = false;
        }
    }

    private void BindProfile(ProfileDetailDto p)
    {
        SetValue("full_name", p.FullName);
        SetValue("date_of_birth", ProfileUi.DisplayDate(p.DateOfBirth));
        SetValue("gender", p.Gender);
        SetValue("ethnicity", p.Ethnicity);
        SetValue("religion", p.Religion);
        SetValue("nationality", p.Nationality);
        SetValue("marital_status", p.MaritalStatus);
        SetValue("place_of_birth", p.PlaceOfBirth);
        SetValue("email", p.Email);
        SetValue("phone", p.Phone);
        SetValue("account_email", p.AccountEmail);
        SetValue("perm_country", p.PermCountry);
        SetValue("perm_province", p.PermProvince);
        SetValue("perm_ward", p.PermWard);
        SetValue("perm_street", p.PermStreet);
        SetValue("temp_address", p.TempAddress);
        SetValue("bank_account_no", p.BankAccountNo);
        SetValue("bank_name", p.BankName);
        SetValue("bank_branch", p.BankBranch);

        var name = string.IsNullOrWhiteSpace(p.FullName) ? (p.Username ?? "Người dùng") : p.FullName.Trim();
        _lblHeroName.Text = name;
        _lblAvatar.Text = GetInitials(name);
        var roleText = string.Equals(p.Role, "ADMIN", StringComparison.OrdinalIgnoreCase) ? "Quản trị viên" : "Cư dân";
        var room = p.CurrentRoom?.RoomCode is { Length: > 0 } rc ? $"  •  Phòng {rc}" : string.Empty;
        _lblHeroMeta.Text = $"{roleText}  •  {p.AccountEmail ?? "-"}{room}";
        _lblStatus.Text = string.Equals(p.Status, "ACTIVE", StringComparison.OrdinalIgnoreCase) ? "Đang hoạt động" : (p.Status ?? "-");

        _docCards[ProfileDocTypes.CccdFront].SetCaption(string.IsNullOrWhiteSpace(p.Cccd) ? "Số CCCD: Chưa cập nhật" : $"Số CCCD: {p.Cccd}");
        _docCards[ProfileDocTypes.CccdBack].SetCaption(string.IsNullOrWhiteSpace(p.Cccd) ? "Số CCCD: Chưa cập nhật" : $"Số CCCD: {p.Cccd}");
        _docCards[ProfileDocTypes.DriverLicense].SetCaption(string.IsNullOrWhiteSpace(p.DriverLicenseNo) ? "Số bằng lái: Chưa cập nhật" : $"Số bằng lái: {p.DriverLicenseNo}");
        _docCards[ProfileDocTypes.VehiclePlate].SetCaption(string.IsNullOrWhiteSpace(p.LicensePlate) ? "Biển số: Chưa cập nhật" : $"Biển số: {p.LicensePlate}");
    }

    private void SetValue(string key, string? value)
    {
        if (!_values.TryGetValue(key, out var lbl)) return;
        var text = ProfileUi.Display(value);
        lbl.Text = text;
        lbl.ForeColor = string.IsNullOrWhiteSpace(value) || text == "Chưa cập nhật" ? ThemeHelper.TextMuted : ThemeHelper.TextPrimary;
        _toolTip.SetToolTip(lbl, text);
    }

    private static string GetInitials(string name)
    {
        var parts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return "?";
        if (parts.Length == 1) return parts[0][..Math.Min(2, parts[0].Length)].ToUpperInvariant();
        return (parts[0][0].ToString() + parts[^1][0]).ToUpperInvariant();
    }

    private async Task LoadAllImagesAsync(ProfileDetailDto p)
    {
        var tasks = ProfileDocTypes.All.Select(dt => LoadImageIntoCardAsync(dt, p.GetImagePath(dt)));
        await Task.WhenAll(tasks);
    }

    private async Task LoadImageIntoCardAsync(string docType, string? path)
    {
        var card = _docCards[docType];
        if (string.IsNullOrWhiteSpace(path))
        {
            card.SetImage(null);
            return;
        }
        card.SetLoading();
        try
        {
            var img = await ProfileApi.DownloadImageAsync(path);
            card.SetImage(img);
        }
        catch
        {
            card.SetImage(null, "Không tải được ảnh — vui lòng thêm lại");
        }
    }

    private async Task UploadDocumentAsync(string docType)
    {
        var file = ProfileUi.PickImageFile(FindForm() ?? (IWin32Window)this, "Chọn ảnh " + ProfileDocTypes.DisplayName(docType));
        if (file == null) return;
        var card = _docCards[docType];
        card.SetLoading("Đang tải ảnh lên...");
        try
        {
            var res = await ProfileApi.UploadImageAsync(docType, file);
            await LoadImageIntoCardAsync(docType, res?.Url);
            if (_profile != null && res?.Url != null)
            {
                switch (docType)
                {
                    case ProfileDocTypes.CccdFront: _profile.CccdFrontImage = res.Url; break;
                    case ProfileDocTypes.CccdBack: _profile.CccdBackImage = res.Url; break;
                    case ProfileDocTypes.DriverLicense: _profile.DriverLicenseImage = res.Url; break;
                    case ProfileDocTypes.VehiclePlate: _profile.VehiclePlateImage = res.Url; break;
                }
            }
        }
        catch (Exception ex)
        {
            await LoadImageIntoCardAsync(docType, _profile?.GetImagePath(docType));
            HomelyUi.ShowError("Tải ảnh thất bại: " + ex.Message);
        }
    }

    private async Task OpenEditAsync()
    {
        if (_profile == null)
        {
            await LoadProfileAsync();
            if (_profile == null) return;
        }
        using var dlg = new EditProfilePopup(_palette, _profile);
        if (dlg.ShowDialog(FindForm()) == DialogResult.OK)
        {
            await LoadProfileAsync();
        }
    }

    private void OpenChangePassword()
    {
        var email = _profile?.AccountEmail ?? AuthSession.Email;
        using var dlg = new ChangePasswordOtpPopup(_palette, email);
        dlg.ShowDialog(FindForm());
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _toolTip.Dispose();
        base.Dispose(disposing);
    }
}

/// <summary>
/// Thẻ ảnh giấy tờ: hiển thị PictureBox (Zoom) + nút "Thay đổi ảnh" khi đã có ảnh,
/// hoặc khung viền nét đứt + nút "Vui lòng thêm ảnh" khi chưa có ảnh.
/// </summary>
public sealed class DocumentImageCard : Panel
{
    private readonly ThemePalette _palette;
    private readonly PictureBox _picture;
    private readonly Panel _placeholder;
    private readonly Label _lblPlaceholderHint;
    private readonly Button _btnAdd;
    private readonly Button _btnChange;
    private readonly Label _lblCaption;
    private readonly Label _lblBadge;
    private bool _hasImage;

    public string DocType { get; }
    public event EventHandler? UploadRequested;

    public DocumentImageCard(string docType, string title, ThemePalette palette)
    {
        DocType = docType;
        _palette = palette;
        Dock = DockStyle.Fill;
        Height = 300;
        BackColor = Color.White;
        Padding = new Padding(12);
        DoubleBuffered = true;
        Paint += (_, e) =>
        {
            using var pen = new Pen(ThemeHelper.Border, 1);
            e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        };

        // Header
        var top = new Panel { Dock = DockStyle.Top, Height = 28 };
        var lblTitle = ProfileUi.MakeLabel(title, HomelyUi.FontBodyBold, ThemeHelper.TextPrimary);
        lblTitle.Location = new Point(0, 4);
        _lblBadge = ProfileUi.MakeLabel("", new Font("Segoe UI", 8F, FontStyle.Bold), Color.White);
        _lblBadge.Padding = new Padding(6, 2, 6, 2);
        _lblBadge.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        top.Controls.Add(lblTitle);
        top.Controls.Add(_lblBadge);
        top.Resize += (_, _) => _lblBadge.Location = new Point(top.Width - _lblBadge.Width, 4);

        // Footer
        var bottom = new Panel { Dock = DockStyle.Bottom, Height = 40, Padding = new Padding(0, 6, 0, 0) };
        _lblCaption = ProfileUi.MakeLabel("", HomelyUi.FontBody, ThemeHelper.TextMuted, autoSize: false);
        _lblCaption.Dock = DockStyle.Fill;
        _lblCaption.TextAlign = ContentAlignment.MiddleLeft;
        _lblCaption.AutoEllipsis = true;
        _btnChange = HomelyUi.MakeOutlineButton("Thay đổi ảnh", 120, 32);
        _btnChange.Dock = DockStyle.Right;
        _btnChange.ForeColor = _palette.Primary;
        _btnChange.FlatAppearance.BorderColor = _palette.Primary;
        _btnChange.Click += (_, _) => UploadRequested?.Invoke(this, EventArgs.Empty);
        bottom.Controls.Add(_lblCaption);
        bottom.Controls.Add(_btnChange);

        // Body: ảnh
        _picture = new PictureBox
        {
            Dock = DockStyle.Fill,
            SizeMode = PictureBoxSizeMode.Zoom,
            BackColor = Color.FromArgb(249, 250, 251),
            Visible = false,
            Cursor = Cursors.Hand
        };
        _picture.DoubleClick += (_, _) => ShowPreview();

        // Body: khung trống nét đứt
        _placeholder = new Panel { Dock = DockStyle.Fill, BackColor = _palette.PrimarySoft, Cursor = Cursors.Hand };
        _placeholder.Paint += (_, e) =>
        {
            using var pen = new Pen(_palette.Primary, 2) { DashStyle = DashStyle.Dash };
            e.Graphics.DrawRectangle(pen, 1, 1, _placeholder.Width - 3, _placeholder.Height - 3);
        };
        _placeholder.Resize += (_, _) => { LayoutPlaceholder(); _placeholder.Invalidate(); };
        _placeholder.Click += (_, _) => UploadRequested?.Invoke(this, EventArgs.Empty);

        _btnAdd = HomelyUi.MakePrimaryButton("+  Vui lòng thêm ảnh", _palette, 190, 38);
        _btnAdd.Click += (_, _) => UploadRequested?.Invoke(this, EventArgs.Empty);
        _lblPlaceholderHint = ProfileUi.MakeLabel("Chưa có ảnh (.jpg, .jpeg, .png)", HomelyUi.FontBody, ThemeHelper.TextMuted);
        _placeholder.Controls.Add(_btnAdd);
        _placeholder.Controls.Add(_lblPlaceholderHint);

        Controls.Add(_picture);
        Controls.Add(_placeholder);
        Controls.Add(bottom);
        Controls.Add(top);

        SetImage(null);
    }

    private void LayoutPlaceholder()
    {
        _btnAdd.Location = new Point(Math.Max(0, (_placeholder.Width - _btnAdd.Width) / 2), Math.Max(0, (_placeholder.Height - _btnAdd.Height) / 2 - 10));
        _lblPlaceholderHint.Location = new Point(Math.Max(0, (_placeholder.Width - _lblPlaceholderHint.Width) / 2), _btnAdd.Bottom + 8);
    }

    public void SetCaption(string text) => _lblCaption.Text = text;

    public void SetLoading(string text = "Đang tải ảnh...")
    {
        _picture.Visible = false;
        _placeholder.Visible = true;
        _btnAdd.Visible = false;
        _lblPlaceholderHint.Text = text;
        LayoutPlaceholder();
    }

    public void SetImage(Image? image, string? emptyHint = null)
    {
        var old = _picture.Image;
        _picture.Image = image;
        old?.Dispose();
        _hasImage = image != null;

        _picture.Visible = _hasImage;
        _placeholder.Visible = !_hasImage;
        _btnAdd.Visible = !_hasImage;
        _btnChange.Visible = _hasImage;
        _lblPlaceholderHint.Text = emptyHint ?? "Chưa có ảnh (.jpg, .jpeg, .png)";
        _lblBadge.Text = _hasImage ? "Đã có ảnh" : "Trống";
        _lblBadge.BackColor = _hasImage ? _palette.Primary : ThemeHelper.Warning;
        _lblBadge.Location = new Point(_lblBadge.Parent?.Width - _lblBadge.Width ?? 0, 4);
        LayoutPlaceholder();
    }

    private void ShowPreview()
    {
        if (_picture.Image == null) return;
        using var f = new Form
        {
            Text = "Xem ảnh",
            Size = new Size(900, 640),
            StartPosition = FormStartPosition.CenterParent,
            BackColor = Color.Black,
            ShowInTaskbar = false
        };
        f.Controls.Add(new PictureBox { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, Image = _picture.Image });
        f.ShowDialog(FindForm());
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _picture.Image?.Dispose();
            _picture.Image = null;
        }
        base.Dispose(disposing);
    }
}
