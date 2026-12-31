using Microsoft.Win32;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace NovaStudio;

internal sealed class LocalGalleryDialog : PackageDialog
{
    public LocalGalleryDialog(string folder) : base("社区作品 · 本地主题库")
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
        var materials = ActionButton("获取创作素材", true);
        Actions.Children.Add(materials);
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
            bool design = PublicDesign.IsDesign(item.Path);
            var doc = design ? PublicDesign.Open(item.Path) : Native.Open(item.Path);
            string kind = Gallery.KindName(doc.HasEffects ? "motion" : doc.HasImages ? "static" : "basic");
            summary.Text = $"{doc.Title}　·　{kind}　·　{plan?.Credits?.Author ?? doc.Author}　·　{doc.Origin?.Version ?? plan?.Credits?.Version}　·　{plan?.Credits?.License ?? doc.License}";
            using var stream = new MemoryStream(design ? plan!.Files.Single(f => f.Name == item.Name[..^11] + "preview.png").Bytes() : ThemeProject.Preview(item.Path));
            preview.Source = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        });
        themes.SelectionChanged += (_, _) => Try(() =>
        {
            plan = null;
            materials.Visibility = preview.Visibility = variants.Visibility = Visibility.Collapsed;
            summary.Text = credit.Text = "";
            plan = SubmissionPlan.Scan(roots[themes.SelectedIndex]);
            var references = plan.Files.FirstOrDefault(f => f.Name == "references/README.md");
            credit.Text = references == null ? plan.Credits?.Source ?? "" : System.Text.Encoding.UTF8.GetString(references.Bytes());
            summary.Text = $"{plan.Title}　·　{plan.Credits?.Author}　·　{plan.Materials} 件素材";
            materials.Visibility = Visibility.Visible;
            var items = plan.Plugins.Concat(plan.Designs).ToArray();
            variants.ItemsSource = items;
            variants.DisplayMemberPath = nameof(PublicFile.Name);
            if (items.Length == 0) return;
            preview.Visibility = Visibility.Visible;
            variants.Visibility = items.Length > 1 ? Visibility.Visible : Visibility.Collapsed;
            variants.SelectedIndex = 0;
        });
        materials.Click += (_, _) => Try(() =>
        {
            if (plan == null) return;
            var save = new SaveFileDialog { Filter = "完整素材包 (*.zip)|*.zip", FileName = Path.GetFileName(ThemeProject.Unique(ThemeProject.Local, plan.Title, ".zip")) };
            if (save.ShowDialog(this) != true) return;
            plan.Build(save.FileName, null);
            state.Text = plan.Designs.Count + plan.Plugins.Count > 0 ? "已保存创作素材。解压后打开 design.json 进行编辑。" : "已保存素材。";
        });
        themes.SelectedIndex = 0;
    }
}
