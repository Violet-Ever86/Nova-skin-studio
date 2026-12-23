using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace NovaStudio;

internal sealed class ExportDialog : Window
{
    private readonly RadioButton images = new() { Content = "静态图片皮肤    ·    外观 v1 预览版" };
    private readonly CheckBox source = new() { Content = "包含来源说明" };
    private readonly CheckBox readme = new() { Content = "附上自定义 README" };
    internal bool IncludeReadme => readme.IsChecked == true;
    internal bool Images => images.IsChecked == true;
    internal bool CreditSource => source.IsChecked == true;

    public ExportDialog(Document doc)
    {
        Title = "导出主题插件";
        FontFamily = new FontFamily("Microsoft YaHei UI");
        FontSize = 14;
        Width = 468;
        MaxHeight = SystemParameters.WorkArea.Height;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        var panel = new StackPanel { Margin = new Thickness(24) };
        Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        void Note(string text) => panel.Children.Add(new TextBlock
        {
            Text = text, TextWrapping = TextWrapping.Wrap, LineHeight = 22, Foreground = Brushes.SlateGray,
            Margin = new Thickness(0, 6, 0, 16)
        });
        images.IsEnabled = doc.Frame != null;
        images.IsChecked = images.IsEnabled;
        panel.Children.Add(images);
        Note(images.IsEnabled ? "含基础主题、框体和装饰。需要支持静态图片的渲染组件。图层偏移会取整。大图按最高 200% 显示需求缩小，超出插件总量限制时会进一步缩小。请单独保留原始素材。"
                              : "需要先取样建框才能导出静态图片皮肤。");
        panel.Children.Add(new RadioButton { Content = "仅基础主题", IsChecked = !images.IsEnabled });
        Note("保留字体、配色、排版和线条，无需图片组件。两种格式都需要支持外观 v1 的新版 Nova。");
        Note($"导出当前草稿，插件版本为 {doc.Origin?.VersionPrefix ?? "1.0."}{doc.Revision}。导出后当前文件不变。包内附说明和用示例文字生成的候选窗预览图。作品名、作者和许可会随包分享。\n{doc.Title}    ·    {(doc.Author == "" ? "未署名" : doc.Author)}    ·    {(doc.License == "" ? "NOASSERTION" : doc.License)}");
        if (doc.Source.Length > 0) { source.IsChecked = doc.Origin != null; panel.Children.Add(source); Note(doc.Source); }
        if (doc.Readme != null)
        {
            readme.IsChecked = doc.Source.Length == 0 || CreditSource;
            source.Unchecked += (_, _) => readme.IsChecked = false;
            panel.Children.Add(readme);
            Note("自定义正文将原样公开，包括手写的署名和链接。取消勾选后，本次导出将使用自动说明。");
        }
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        actions.Children.Add(new Button { Content = "取消", IsCancel = true, Padding = new Thickness(15, 6, 15, 6) });
        var save = new Button { Content = "选择位置…", IsDefault = true, Padding = new Thickness(15, 6, 15, 6), Margin = new Thickness(10, 0, 0, 0) };
        save.Click += (_, _) => DialogResult = true;
        actions.Children.Add(save);
        panel.Children.Add(actions);
    }
}
