using Microsoft.Win32;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace NovaStudio;

public partial class Editor
{
    private void BrowseGallery(object sender, RoutedEventArgs e)
    {
        string skins = Path.Combine(AppContext.BaseDirectory, "skins");
        if (!Directory.Exists(skins))
        {
            var browse = new OpenFolderDialog { Title = "选择已下载的工坊主题库 skins 或其中一个主题" };
            if (browse.ShowDialog(this) != true) return;
            skins = browse.FolderName;
        }
        TryFile(() => new GalleryDialog(skins) { Owner = this }.ShowDialog());
    }
}

internal sealed class GalleryDialog : PackageDialog
{
    public GalleryDialog(string folder) : base("社区作品 · 本地主题库")
    {
        string[] roots = ThemeProject.IsRoot(folder) ? [folder] : Directory.EnumerateDirectories(folder)
            .Where(ThemeProject.IsRoot).Order().ToArray();
        if (roots.Length == 0) throw new InvalidDataException("未找到主题目录。请检查 examples、materials、references。");
        var themes = new ComboBox { ItemsSource = roots.Select(Path.GetFileName), Padding = new Thickness(9, 6, 9, 6) };
        Body.Children.Add(themes);
        var summary = Note("", true);
        var variants = new ComboBox { Padding = new Thickness(9, 6, 9, 6) };
        Body.Children.Add(variants);
        var preview = new Image { Height = 155, Stretch = Stretch.Uniform, Margin = new Thickness(0, 8, 0, 8) };
        Body.Children.Add(preview);
        var credit = Note("");
        var state = Note("");
        var skin = ActionButton("获取皮肤", true);
        var materials = ActionButton("获取完整素材");
        Actions.Children.Add(materials);
        Actions.Children.Add(skin);
        SubmissionPlan? plan = null;
        void Try(Action action)
        {
            try { state.Text = ""; action(); }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            { state.Text = ex.Message; }
        }
        variants.SelectionChanged += (_, _) => Try(() =>
        {
            preview.Source = null;
            if (variants.SelectedItem is not PublicFile item) return;
            var doc = Native.Open(item.Path);
            summary.Text = $"{doc.Title}　·　{doc.Author}　·　{doc.Origin!.Version}　·　{doc.License}";
            using var stream = new MemoryStream(ThemeProject.Preview(item.Path));
            preview.Source = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        });
        themes.SelectionChanged += (_, _) => Try(() =>
        {
            plan = null;
            skin.Visibility = materials.Visibility = preview.Visibility = variants.Visibility = Visibility.Collapsed;
            summary.Text = credit.Text = "";
            plan = SubmissionPlan.Scan(roots[themes.SelectedIndex]);
            var references = plan.Files.FirstOrDefault(f => f.Name == "references/README.md");
            credit.Text = references == null ? "" : System.Text.Encoding.UTF8.GetString(references.Bytes());
            summary.Text = $"{plan.Title}　·　{plan.Materials} 件素材";
            if (plan.Materials > 0) materials.Visibility = Visibility.Visible;
            variants.ItemsSource = plan.Plugins;
            variants.DisplayMemberPath = nameof(PublicFile.Name);
            if (plan.Plugins.Count == 0) return;
            skin.Visibility = preview.Visibility = Visibility.Visible;
            variants.Visibility = plan.Plugins.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
            variants.SelectedIndex = 0;
        });
        skin.Click += (_, _) => Try(() =>
        {
            if (variants.SelectedItem is not PublicFile item) return;
            var save = new SaveFileDialog { Filter = "星语皮肤插件 (*.novaplugin)|*.novaplugin", FileName = Path.GetFileName(item.Name) };
            if (save.ShowDialog(this) != true) return;
            var bytes = item.Bytes();
            using var stream = new FileStream(save.FileName, FileMode.CreateNew);
            stream.Write(bytes);
            state.Text = "已获取皮肤。用工坊打开并修改已收录原作，保存时会自动生成独立副本。";
        });
        materials.Click += (_, _) => Try(() =>
        {
            if (plan == null) return;
            var save = new SaveFileDialog { Filter = "完整素材包 (*.zip)|*.zip", FileName = plan.Title + ".zip" };
            if (save.ShowDialog(this) != true) return;
            plan.Build(save.FileName, null);
            state.Text = "已保存完整素材包，使用时请遵循各作品的许可。";
        });
        themes.SelectedIndex = 0;
    }
}
