using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace NovaStudio;

internal sealed class SubmissionDialog : PackageDialog
{
    private readonly CancellationTokenSource cancellation = new();
    private readonly TextBox url = Input(), notes = Input();
    private readonly Button open = ActionButton("打开 GitHub 投稿表单", true);
    private readonly TextBlock market, problem;
    private bool ready;

    public SubmissionDialog(string path) : base("投稿至官方插件市场")
    {
        var doc = ThemePackage.Open(path, forMarket: true);
        var plugin = doc.Origin!;
        Note($"{doc.Title}    ·    {plugin.Version}    ·    本地预检通过", true);
        Note($"{plugin.Id}\n{Path.GetFileName(path)}    ·    已检查清单、文件哈希、README 和图片");
        market = Note("正在查询官方市场中的同 ID 版本…");
        var retry = ActionButton("重试查询");
        retry.HorizontalAlignment = HorizontalAlignment.Left;
        retry.Visibility = Visibility.Collapsed;
        Body.Children.Add(retry);
        async Task CheckMarket()
        {
            retry.Visibility = Visibility.Collapsed;
            market.Text = "正在查询官方市场中的同 ID 版本…";
            try
            {
                var published = await MarketSubmission.PublishedAsync(plugin.Id, cancellation.Token);
                if (cancellation.IsCancellationRequested) return;
                string? error = MarketSubmission.VersionError(plugin.Version, published);
                market.Text = error ?? (published == null ? "市场索引中未找到同 ID，可按新插件投稿。" :
                    $"市场版本 {published}，本次更新至 {plugin.Version}。");
                market.Foreground = error == null ? Accent : Brushes.Firebrick;
                ready = error == null;
            }
            catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException
                or KeyNotFoundException or InvalidOperationException or InvalidDataException)
            {
                if (cancellation.IsCancellationRequested) return;
                market.Text = "未能读取市场版本。可以复制下方说明，稍后重试查询。";
                market.Foreground = Brushes.DarkGoldenrod;
                retry.Visibility = Visibility.Visible;
            }
            Refresh();
        }
        Loaded += async (_, _) => await CheckMarket();
        retry.Click += async (_, _) => await CheckMarket();
        Closed += (_, _) => { cancellation.Cancel(); cancellation.Dispose(); };

        Note("1    核对署名与再分发许可", true);
        string credit = string.IsNullOrWhiteSpace(doc.Source) ? "未填写来源，请核对 README 署名" : doc.Source;
        Note($"{doc.Author}    ·    {doc.License}\n{credit}\n" +
             (doc.License == "NOASSERTION" ? "当前未声明具体许可，请先核实授权范围。" : "") +
             "使用第三方插画或字体时，请在 README 写明作者及市场再分发授权。");
        Note("2    上传导出的文件并粘贴公开 HTTPS 直链", true);
        Body.Children.Add(url);
        url.TextChanged += (_, _) => Refresh();
        Note("可上传到 GitHub Release。请确认链接可匿名下载同一份插件，勿使用临时或含凭据的链接。");
        Note("3    核对投稿说明", true);
        notes.Text = $"{plugin.Description}\n{(doc.Frame == null ? "基础主题" : "静态图片皮肤（显示图片需安装静态皮肤组件）")} · {plugin.Version}\n" +
                     $"工坊适配 Nova {Editor.NovaVersion}。导入后在「设置 → 外观」应用。\n作者 {doc.Author} · 许可 {doc.License}";
        notes.AcceptsReturn = true;
        notes.TextWrapping = TextWrapping.Wrap;
        notes.Height = 102;
        notes.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        Body.Children.Add(notes);
        Note("浏览器将预填标题、直链与说明。请在 GitHub 亲自勾选授权并提交，最终由维护者审核。");
        problem = Note("");
        problem.Foreground = Brushes.Firebrick;
        var back = ActionButton("返回修改");
        back.Click += (_, _) => DialogResult = true;
        Actions.Children.Add(back);
        var close = ActionButton("完成");
        close.IsCancel = true;
        Actions.Children.Add(close);
        var copy = ActionButton("复制说明");
        copy.Click += (_, _) =>
        {
            try { Clipboard.SetText(notes.Text); copy.Content = "已复制"; }
            catch (ExternalException) { problem.Text = "剪贴板忙，请选中说明后按 Ctrl+C。"; }
        };
        notes.TextChanged += (_, _) => copy.Content = "复制说明";
        Actions.Children.Add(copy);
        open.Click += (_, _) =>
        {
            try
            {
                if (ThemePackage.Open(path, forMarket: true).Origin!.Hash != plugin.Hash)
                    throw new InvalidDataException("文件已更改，请重新导出并预检。");
                string target = MarketSubmission.FormUrl(doc.Title, url.Text.Trim(), notes.Text);
                Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
            }
            catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or IOException or
                UnauthorizedAccessException or InvalidDataException or ArgumentException)
            {
                problem.Text = ex.Message;
            }
        };
        Actions.Children.Add(open);
        Refresh();
    }

    private void Refresh()
    {
        string link = url.Text.Trim();
        string? error = MarketSubmission.LinkError(link);
        problem.Text = link.Length == 0 ? "" : error ?? "";
        open.IsEnabled = ready && error == null;
        open.Foreground = open.IsEnabled ? Brushes.White : Brushes.DimGray;
    }
}
