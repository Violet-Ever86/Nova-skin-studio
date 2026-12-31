using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace NovaStudio;

internal sealed class GitHubLoginDialog : PackageDialog
{
    internal GitHubUser? Account { get; private set; }
    internal static void Browse(string url) => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });

    internal GitHubLoginDialog(GitHubAuth auth) : base("授权 GitHub")
    {
        Width = Math.Min(488, SystemParameters.WorkArea.Width);
        Note("使用你的 GitHub 账号投稿", true);
        Note("GitHub 会请求 public_repo 权限，可读写你有权限的公开仓库。工坊只用于社区投稿，不需要私有仓库权限。授权令牌由当前 Windows 用户加密保存。");
        var code = new TextBox { FontFamily = new FontFamily("Consolas"), FontSize = 26,
            FontWeight = FontWeights.Bold, HorizontalContentAlignment = HorizontalAlignment.Center,
            Padding = new Thickness(8), IsReadOnly = true, Visibility = Visibility.Collapsed };
        Body.Children.Add(code);
        var status = Note("点击下方按钮开始。仅在 github.com/login/device 输入本次工坊显示的设备码。");
        var cancel = ActionButton("取消");
        cancel.IsCancel = true;
        var open = ActionButton("打开授权页");
        open.Visibility = Visibility.Collapsed;
        var sign = ActionButton("使用 GitHub 授权", true);
        Actions.Children.Add(cancel);
        Actions.Children.Add(open);
        Actions.Children.Add(sign);
        var lifetime = new CancellationTokenSource();
        Closed += (_, _) => lifetime.Cancel();
        void OpenPage()
        {
            try { Browse(GitHubAuth.Verification); }
            catch (Exception) { status.Text = "请在浏览器打开 " + GitHubAuth.Verification; }
        }
        open.Click += (_, _) => OpenPage();
        async void Start()
        {
            sign.Visibility = Visibility.Collapsed;
            open.Visibility = code.Visibility = Visibility.Collapsed;
            status.Text = "正在连接 GitHub…";
            try
            {
                Account = await auth.SignIn(value =>
                {
                    if (lifetime.IsCancellationRequested) return;
                    code.Text = value;
                    open.Visibility = code.Visibility = Visibility.Visible;
                    status.Text = "请将上面的设备码输入 GitHub 授权页。完成后工坊会自动继续。";
                    OpenPage();
                }, lifetime.Token);
                if (!lifetime.IsCancellationRequested) DialogResult = true;
            }
            catch (Exception ex)
            {
                status.Text = ex.Message;
                code.Visibility = open.Visibility = Visibility.Collapsed;
                sign.Visibility = Visibility.Visible;
            }
        }
        sign.Click += (_, _) => Start();
        if (auth.Saved) Loaded += (_, _) => Start();
    }
}
