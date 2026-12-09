using Homely.Client.Auth.Api;
using Homely.Client.Shared.Auth;
using Homely.Client.Shared.UI;

namespace Homely.Client.Admin.Forms;

public sealed class AdminMainForm : Form
{
    private readonly Panel _sidebar = new();
    private readonly Panel _topBar = new();
    private readonly Panel _contentHost = new();
    private readonly Label _lblBreadcrumb = new();
    private readonly Label _lblAccount = new();
    private readonly List<Button> _navButtons = new();

    public AdminMainForm()
    {
        Text = "Hệ thống quản lý cho thuê căn hộ chung cư — Quản trị viên";
        StartPosition = FormStartPosition.CenterScreen;
        WindowState = FormWindowState.Maximized;
        MinimumSize = new Size(1200, 720);
        BackColor = ThemeHelper.PageBg;
        AutoScaleMode = AutoScaleMode.Dpi;

        BuildSidebar();
        BuildTopBar();

        _contentHost.Dock = DockStyle.Fill;
        _contentHost.BackColor = ThemeHelper.PageBg;
        _contentHost.Padding = new Padding(16);

        Controls.Add(_contentHost);
        Controls.Add(_topBar);
        Controls.Add(_sidebar);

        Navigate("Dashboard", new AdminDashboardView());
    }

    private void BuildSidebar()
    {
        _sidebar.Dock = DockStyle.Left;
        _sidebar.Width = 252;
        _sidebar.BackColor = Color.White;
        _sidebar.Padding = new Padding(10, 0, 10, 12);
        _sidebar.Paint += (_, e) =>
        {
            using var pen = new Pen(ThemeHelper.Border, 1);
            e.Graphics.DrawLine(pen, _sidebar.Width - 1, 0, _sidebar.Width - 1, _sidebar.Height);
        };

        var logoPanel = new Panel
        {
            Dock = DockStyle.Top,
            Height = 52,
            BackColor = ThemeHelper.AdminBlue.Primary,
            Margin = new Padding(0, 0, 0, 10)
        };
        logoPanel.Controls.Add(new Label
        {
            Text = "HOMELY - ADMIN",
            Font = new Font("Segoe UI", 12F, FontStyle.Bold),
            ForeColor = Color.White,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleCenter
        });

        var menuPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoScroll = true,
            Padding = new Padding(0, 10, 0, 0)
        };

        AddNavItem(menuPanel, "Dashboard", () => new AdminDashboardView());
        AddNavItem(menuPanel, "Quản lý phòng ở", () => new AdminRoomsView());
        AddNavItem(menuPanel, "Quản lý cư dân", () => new AdminUsersView());
        AddContractDropdown(menuPanel);
        AddNavItem(menuPanel, "Hóa đơn / Thanh toán", () => new AdminBillingView());
        AddNavItem(menuPanel, "Dịch vụ", () => new AdminServicesView());
        AddNavItem(menuPanel, "Thông báo", () => new AdminNotificationsView());
        AddNavItem(menuPanel, "Hồ sơ cá nhân", () => new Homely.Client.Shared.Profile.ProfileViewControl(ThemeHelper.AdminBlue));

        var btnLogout = CreateMenuButton("Đăng xuất");
        btnLogout.ForeColor = ThemeHelper.Danger;
        btnLogout.Click += async (_, _) =>
        {
            await AuthApi.LogoutAsync();
            DialogResult = DialogResult.Retry;
            Close();
        };
        menuPanel.Controls.Add(btnLogout);

        _sidebar.Controls.Add(menuPanel);
        _sidebar.Controls.Add(logoPanel);
    }

    private void AddContractDropdown(FlowLayoutPanel host)
    {
        bool expanded = false;
        var rootBtn = CreateMenuButton("Hợp đồng                        ▶");
        var subPanel = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoSize = true,
            Visible = false,
            Margin = new Padding(14, 0, 0, 4),
            Padding = new Padding(0)
        };

        Button MakeSubBtn(string title, Func<UserControl> factory)
        {
            var sub = new Button
            {
                Text = "  •  " + title,
                Width = 212,
                Height = 34,
                UseMnemonic = false,
                FlatStyle = FlatStyle.Flat,
                Font = HomelyUi.FontBody,
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = Color.White,
                ForeColor = ThemeHelper.TextPrimary,
                Margin = new Padding(0, 0, 0, 4),
                Cursor = Cursors.Hand
            };
            sub.FlatAppearance.BorderColor = ThemeHelper.Border;
            sub.FlatAppearance.BorderSize = 1;
            sub.Click += (_, _) =>
            {
                HighlightNav(sub);
                Navigate($"Hợp đồng  ›  {title}", factory());
            };
            _navButtons.Add(sub);
            return sub;
        }

        subPanel.Controls.Add(MakeSubBtn("Quản lý hợp đồng", () => new AdminContractsView()));
        subPanel.Controls.Add(MakeSubBtn("Xác thực chứng từ", () => new Homely.Client.Shared.Contracts.ContractVerificationControl(ThemeHelper.AdminBlue)));

        rootBtn.Click += (_, _) =>
        {
            expanded = !expanded;
            subPanel.Visible = expanded;
            rootBtn.Text = expanded ? "  Hợp đồng                        ▼" : "  Hợp đồng                        ▶";
        };

        host.Controls.Add(rootBtn);
        host.Controls.Add(subPanel);
    }

    private void AddNavItem(FlowLayoutPanel host, string title, Func<UserControl> factory)
    {
        var btn = CreateMenuButton(title);
        btn.Click += (_, _) =>
        {
            HighlightNav(btn);
            Navigate(title, factory());
        };
        _navButtons.Add(btn);
        host.Controls.Add(btn);
    }

    private static Button CreateMenuButton(string text)
    {
        var btn = new Button
        {
            Text = "  " + text,
            Width = 228,
            Height = 38,
            UseMnemonic = false,
            FlatStyle = FlatStyle.Flat,
            Font = HomelyUi.FontBody,
            TextAlign = ContentAlignment.MiddleLeft,
            BackColor = Color.White,
            ForeColor = ThemeHelper.TextPrimary,
            Margin = new Padding(0, 0, 0, 6),
            Cursor = Cursors.Hand
        };
        btn.FlatAppearance.BorderColor = ThemeHelper.Border;
        btn.FlatAppearance.BorderSize = 1;
        return btn;
    }

    private void HighlightNav(Button active)
    {
        foreach (var b in _navButtons)
        {
            bool isMe = b == active;
            b.BackColor = isMe ? ThemeHelper.AdminBlue.PrimarySoft : Color.White;
            b.ForeColor = isMe ? ThemeHelper.AdminBlue.Primary : ThemeHelper.TextPrimary;
            b.Font = isMe ? HomelyUi.FontBodyBold : HomelyUi.FontBody;
        }
    }

    private void BuildTopBar()
    {
        _topBar.Dock = DockStyle.Top;
        _topBar.Height = 46;
        _topBar.BackColor = Color.White;
        _topBar.Padding = new Padding(18, 0, 18, 0);
        _topBar.Paint += (_, e) =>
        {
            using var pen = new Pen(ThemeHelper.Border, 1);
            e.Graphics.DrawLine(pen, 0, _topBar.Height - 1, _topBar.Width, _topBar.Height - 1);
        };

        _lblBreadcrumb.Dock = DockStyle.Left;
        _lblBreadcrumb.AutoSize = true;
        _lblBreadcrumb.TextAlign = ContentAlignment.MiddleLeft;
        _lblBreadcrumb.Font = HomelyUi.FontBody;
        _lblBreadcrumb.ForeColor = ThemeHelper.TextMuted;

        _lblAccount.Dock = DockStyle.Right;
        _lblAccount.AutoSize = true;
        _lblAccount.TextAlign = ContentAlignment.MiddleRight;
        _lblAccount.Font = HomelyUi.FontBodyBold;
        _lblAccount.ForeColor = ThemeHelper.AdminBlue.Primary;
        _lblAccount.Text = $"Tài khoản: {AuthSession.FullName} (Quản trị viên)";

        _topBar.Controls.Add(_lblAccount);
        _topBar.Controls.Add(_lblBreadcrumb);
    }

    private void Navigate(string title, UserControl view)
    {
        _lblBreadcrumb.Text = $"Trang chủ  ›  {title}";
        Text = $"Hệ thống quản lý cho thuê căn hộ chung cư — {title}";
        _contentHost.Controls.Clear();
        view.Dock = DockStyle.Fill;
        _contentHost.Controls.Add(view);
    }
}
