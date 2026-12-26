using Microsoft.Win32;
using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace NovaStudio;

public partial class Editor
{
    private void BrowseGallery(object sender, RoutedEventArgs e)
    {
        new GalleryDialog(Gallery.Store) { Owner = this }.ShowDialog();
        Refresh();
    }
}

internal sealed class GalleryDialog : PackageDialog
{
    private readonly GalleryStore store;
    private readonly ComboBox themes = new() { Padding = new Thickness(8, 6, 8, 6), DisplayMemberPath = nameof(GalleryTheme.Title) };
    private readonly ComboBox plugins = new() { Padding = new Thickness(8, 6, 8, 6), DisplayMemberPath = nameof(GalleryPlugin.Title) };
    private readonly Image preview = new() { Height = 160, Stretch = Stretch.Uniform, Margin = new Thickness(0, 9, 0, 9) };
    private readonly TextBlock connection, summary, detail, credit, status;
    private readonly Button refresh = ActionButton("刷新"), local = ActionButton("本地目录…"),
        skin = ActionButton("获取皮肤", true), pack = ActionButton("获取完整素材");
    private readonly CancellationTokenSource lifetime = new();
    private CancellationTokenSource? image;
    private GalleryIndex? index;
    private bool loading, busy;
    private GalleryTheme? Theme => themes.SelectedItem as GalleryTheme;
    private GalleryPlugin? Plugin => plugins.SelectedItem as GalleryPlugin;

    internal GalleryDialog(GalleryStore store) : base("社区作品")
    {
        this.store = store;
        connection = Note("正在读取社区目录…");
        var row = new DockPanel();
        foreach (var button in new[] { local, refresh })
        {
            DockPanel.SetDock(button, Dock.Right);
            row.Children.Add(button);
        }
        row.Children.Add(themes);
        Body.Children.Add(row);
        summary = Note("", true);
        detail = Note("");
        Body.Children.Add(plugins);
        Body.Children.Add(preview);
        credit = Note("");
        status = Note("");
        Actions.Children.Add(pack);
        Actions.Children.Add(skin);
        themes.SelectionChanged += (_, _) => SelectTheme();
        plugins.SelectionChanged += (_, _) => ShowPreview();
        refresh.Click += async (_, _) => await Reload();
        local.Click += (_, _) =>
        {
            var dialog = new OpenFolderDialog { Title = "选择本地主题库 skins 或单个主题目录" };
            if (dialog.ShowDialog(this) != true) return;
            try { new LocalGalleryDialog(dialog.FolderName) { Owner = this }.ShowDialog(); }
            catch (Exception ex) when (GalleryStore.IsUnavailable(ex) || ex is ArgumentException) { status.Text = ex.Message; }
        };
        skin.Click += async (_, _) => await Get(false);
        pack.Click += async (_, _) => await Get(true);
        Closed += (_, _) => { lifetime.Cancel(); image?.Cancel(); };
        skin.Visibility = pack.Visibility = plugins.Visibility = Visibility.Collapsed;
        Loaded += async (_, _) =>
        {
            if (store.Current != null) Display(store.Current);
            await Reload();
        };
    }

    private void Display(GalleryIndex snapshot)
    {
        string? selected = Theme?.Id;
        index = snapshot;
        themes.ItemsSource = snapshot.Themes;
        themes.SelectedItem = snapshot.Themes.FirstOrDefault(t => t.Id == selected) ?? snapshot.Themes[0];
    }

    private async Task Reload()
    {
        refresh.IsEnabled = skin.IsEnabled = pack.IsEnabled = false;
        connection.Text = index == null ? "正在读取社区目录…" : "正在更新社区目录，当前显示缓存。";
        try
        {
            await store.Refresh(lifetime.Token);
            if (lifetime.IsCancellationRequested) return;
            var snapshot = store.Current!;
            if (snapshot.Revision != index?.Revision) Display(snapshot);
            else ShowPreview();
            connection.Text = $"社区作品　·　{snapshot.Themes.Length} 套主题　·　已同步";
        }
        catch (Exception ex) when (GalleryStore.IsUnavailable(ex))
        {
            connection.Text = index == null ? "暂时无法获取社区目录。可以重试或打开本地目录。" : "暂时无法更新，正在使用本地缓存。";
            connection.ToolTip = ex.Message;
        }
        finally { refresh.IsEnabled = skin.IsEnabled = pack.IsEnabled = true; }
    }

    private void SelectTheme()
    {
        if (Theme is not { } t) return;
        loading = true;
        plugins.ItemsSource = t.Plugins;
        plugins.SelectedIndex = t.Plugins.Length == 0 ? -1 : 0;
        loading = false;
        summary.Text = $"{t.Author}　·　主题 {t.Version}　·　{t.Plugins.Length} 个成品　{t.Materials} 件素材";
        detail.Text = t.Description;
        credit.Text = (t.License == "NOASSERTION" ? "许可范围见来源说明" : t.License) + "\n" + t.Source;
        skin.Visibility = t.Plugins.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        pack.Visibility = t.Materials > 0 ? Visibility.Visible : Visibility.Collapsed;
        plugins.Visibility = t.Plugins.Length > 1 ? Visibility.Visible : Visibility.Collapsed;
        ShowPreview();
    }

    private async void ShowPreview()
    {
        if (loading || Theme is not { } t || index == null) return;
        image?.Cancel();
        var request = image = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        preview.Source = null;
        status.Text = Plugin is { } plugin ? $"{plugin.Title}　·　插件 {plugin.Version}" : "纯素材主题";
        try
        {
            byte[] data = await store.Read(index, t, Plugin?.Preview ?? t.Cover, request.Token);
            if (!request.IsCancellationRequested)
            {
                using var stream = new MemoryStream(data);
                var bitmap = new System.Windows.Media.Imaging.BitmapImage();
                bitmap.BeginInit();
                bitmap.StreamSource = stream;
                bitmap.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
                bitmap.DecodePixelWidth = 720;
                bitmap.EndInit();
                preview.Source = bitmap;
            }
        }
        catch (Exception ex) when (GalleryStore.IsUnavailable(ex) || ex is ArgumentException or System.Runtime.InteropServices.COMException)
        {
            if (!request.IsCancellationRequested && !busy) status.Text = "预览暂不可用，联网后可刷新。";
        }
        finally
        {
            if (image == request) image = null;
            request.Dispose();
        }
    }

    private async Task Get(bool complete)
    {
        if (index == null || Theme is not { } theme || busy) return;
        var snapshot = index;
        var plugin = Plugin;
        if (!complete && plugin == null) return;
        var save = new SaveFileDialog
        {
            Filter = complete ? "完整素材包 (*.zip)|*.zip" : "星语皮肤插件 (*.novaplugin)|*.novaplugin",
            FileName = complete ? theme.Id + ".zip" : Path.GetFileName(plugin!.File.Path),
            OverwritePrompt = false
        };
        if (save.ShowDialog(this) != true) return;
        if (File.Exists(save.FileName)) { status.Text = "请使用新文件名，已有文件将保留。"; return; }
        busy = true;
        Body.IsEnabled = Actions.IsEnabled = false;
        try
        {
            status.Text = "正在获取并校验文件…";
            if (complete)
                await store.GetPack(snapshot, theme, save.FileName, new Progress<string>(s => { if (busy) status.Text = s; }), lifetime.Token);
            else
                await store.GetPlugin(snapshot, theme, plugin!, save.FileName, lifetime.Token);
            status.Text = "已保存到 " + save.FileName;
        }
        catch (Exception ex) when (GalleryStore.IsUnavailable(ex) || ex is ArgumentException or OverflowException)
        {
            status.Text = ex is HttpRequestException or OperationCanceledException
                ? "缓存中还没有全部文件。联网后重试，已校验的文件会继续使用。" : ex.Message;
        }
        finally { busy = false; Body.IsEnabled = Actions.IsEnabled = refresh.IsEnabled = true; }
    }
}
