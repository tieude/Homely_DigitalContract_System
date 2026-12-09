using Homely.Client.Admin.Forms;
using Homely.Client.Auth.Forms;
using Homely.Client.Shared.Auth;
using Homely.Client.User.Forms;

namespace Homely.Client;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();

        while (true)
        {
            using var login = new LoginForm();
            if (login.ShowDialog() != DialogResult.OK || !AuthSession.IsLoggedIn)
            {
                break;
            }

            Form mainForm = AuthSession.IsAdmin
                ? new AdminMainForm()
                : new UserMainForm();

            var result = mainForm.ShowDialog();
            mainForm.Dispose();

            // DialogResult.Retry means user clicked "Đăng xuất" -> return to LoginForm
            if (result != DialogResult.Retry)
            {
                break;
            }
        }
    }
}
