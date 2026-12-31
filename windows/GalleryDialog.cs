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
        var gallery = new GalleryDialog(Gallery.Store) { Owner = this };
        gallery.ShowDialog();
        if (gallery.Opened is { } example)
            TryFile(() => SwitchWork(() => Works.New(example)));
        Refresh();
    }
}

internal sealed class GalleryDialog : PackageDialog
{
    private readonly GalleryStore store;
    private readonly ComboBox themes = new() { Padding = new Thickness(8, 6, 8, 6), DisplayMemberPath = nameof(GalleryTheme.Title) };
    private readonly ComboBox examples = new() { Padding = new Thickness(8, 6, 8, 6), DisplayMemberPath = nameof(GalleryExample.Title) };
    private readonly Image preview = new() { Height = 160, Stretch = Stretch.Uniform, Margin = new Thickness(0, 9, 0, 9) };
    private readonly TextBlock connection, summary, detail, credit, status;
    private readonly Button refresh = ActionButton("刷新"), local = ActionButton("本地目录…"),
        market = ActionButton("前往官方市场 ↗"), pack = ActionButton("获取创作素材"), open = ActionButton("打开案例", true);
    private readonly CancellationTokenSource lifetime = new();
    private CancellationTokenSource? image;
    private GalleryIndex? index;
    private bool loading, busy;
    private string? registry;
    private readonly TextBlock publication;
    private GalleryTheme? Theme => themes.SelectedItem as GalleryTheme;
    private GalleryExample? Example => examples.SelectedItem as GalleryExample;
    internal Document? Opened { get; private set; }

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
        Body.Children.Add(examples);
        Body.Children.Add(preview);
        credit = Note("");
        publication = Note("");
        status = Note("");
        Actions.Children.Add(pack);
        Actions.Children.Add(market);
        Actions.Children.Add(open);
        open.ToolTip = "核对公开文件后，在工坊打开独立副本。请遵守作者的授权范围。";
        themes.SelectionChanged += (_, _) => SelectTheme();
        examples.SelectionChanged += (_, _) => ShowPreview();
        refresh.Click += async (_, _) => await Reload();
        local.Click += (_, _) =>
        {
            var dialog = new OpenFolderDialog { Title = "选择本地主题库 skins 或单个主题目录" };
            if (dialog.ShowDialog(this) != true) return;
            try { new LocalGalleryDialog(dialog.FolderName) { Owner = this }.ShowDialog(); }
            catch (Exception ex) when (GalleryStore.IsUnavailable(ex) || ex is ArgumentException) { status.Text = ex.Message; }
        };
        market.Click += OpenMarket;
        pack.Click += async (_, _) => await Get(false);
        open.Click += async (_, _) => await Get(true);
        Closed += (_, _) => { lifetime.Cancel(); image?.Cancel(); };
        market.Visibility = pack.Visibility = open.Visibility = examples.Visibility = Visibility.Collapsed;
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
        refresh.IsEnabled = market.IsEnabled = pack.IsEnabled = open.IsEnabled = false;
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
        finally { refresh.IsEnabled = market.IsEnabled = pack.IsEnabled = open.IsEnabled = true; }
        if (index == null || lifetime.IsCancellationRequested) return;
        try
        {
            registry = await MarketSubmission.RegistryAsync(lifetime.Token);
            UpdateMarket();
        }
        catch (Exception ex) when (GalleryStore.IsUnavailable(ex)) { publication.ToolTip = ex.Message; }
    }

    private void SelectTheme()
    {
        if (Theme is not { } t) return;
        loading = true;
        examples.ItemsSource = t.Examples;
        examples.SelectedIndex = t.Examples.Length == 0 ? -1 : 0;
        loading = false;
        summary.Text = $"{t.Author}　·　主题 {t.Version}　·　{t.Examples.Length} 个案例　{t.Materials} 件素材";
        detail.Text = t.Description;
        credit.Text = (t.License == "NOASSERTION" ? "许可范围见来源说明" : t.License) + "\n" + t.Source;
        pack.Visibility = index?.Schema == 2 || t.Materials > 0 ? Visibility.Visible : Visibility.Collapsed;
        examples.Visibility = t.Examples.Length > 1 ? Visibility.Visible : Visibility.Collapsed;
        ShowPreview();
    }

    private void OpenMarket(object sender, RoutedEventArgs args)
    {
        if (Example is not { } example || !MarketSubmission.Listed(registry, example)) return;
        try
        {
            var url = $"https://github.com/nova-ime/nova-plugins/tree/main/plugins/{example.Id}";
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (System.ComponentModel.Win32Exception ex) { status.Text = ex.Message; }
    }

    private void UpdateMarket()
    {
        var example = Example;
        bool listed = example != null && MarketSubmission.Listed(registry, example);
        open.Visibility = index?.Schema == 2 && example != null ? Visibility.Visible : Visibility.Collapsed;
        market.Visibility = listed ? Visibility.Visible : Visibility.Collapsed;
        publication.Text = example == null ? "纯素材主题" : $"{example.Title}　·　{example.Version}" +
            (example.Kind != null ? "　·　" + Gallery.KindName(example.Kind) : "") +
            (listed ? "　·　官方已上架" : example.Review is int number ? $"　·　已投官方 PR #{number}" : "");
        if (index?.Schema == 1) publication.Text += "　·　旧版目录仅提供素材";
    }

    private async void ShowPreview()
    {
        if (loading || Theme is not { } t || index == null) return;
        image?.Cancel();
        var request = image = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        preview.Source = null;
        status.Text = "";
        UpdateMarket();
        try
        {
            byte[] data = await store.Read(index, t, Example?.Preview ?? t.Cover, request.Token);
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

    private async Task Get(bool edit)
    {
        if (index == null || Theme is not { } theme || busy) return;
        var snapshot = index;
        var example = Example;
        if (edit && example == null) return;
        string? target = null;
        if (!edit)
        {
            var save = new SaveFileDialog
            {
                Filter = "创作素材包 (*.zip)|*.zip",
                FileName = theme.Id + ".zip",
                OverwritePrompt = false
            };
            if (save.ShowDialog(this) != true) return;
            target = save.FileName;
            if (File.Exists(target)) { status.Text = "请使用新文件名，已有文件将保留。"; return; }
        }
        busy = true;
        Body.IsEnabled = Actions.IsEnabled = false;
        try
        {
            status.Text = "正在获取并校验文件…";
            if (target == null)
            {
                var doc = await store.OpenExample(snapshot, theme, example!, lifetime.Token);
                if (lifetime.IsCancellationRequested) return;
                Opened = doc;
                Close();
                return;
            }
            await store.GetPack(snapshot, theme, target, new Progress<string>(s => { if (busy) status.Text = s; }), lifetime.Token);
            status.Text = "已保存到 " + target + (snapshot.Schema == 2 && theme.Examples.Length > 0 ? "。解压后打开 theme.json。" : "");
        }
        catch (Exception ex) when (GalleryStore.IsUnavailable(ex) || ex is ArgumentException or OverflowException)
        {
            status.Text = ex is HttpRequestException or OperationCanceledException
                ? "缓存中还没有全部文件。联网后重试，已校验的文件会继续使用。" : ex.Message;
        }
        finally { busy = false; Body.IsEnabled = Actions.IsEnabled = refresh.IsEnabled = true; }
    }
}
