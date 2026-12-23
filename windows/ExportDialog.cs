using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace NovaStudio;

internal sealed class ExportDialog : Window
{
    private readonly CheckBox source = new() { Content = "包含来源说明" };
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
        panel.Children.Add(new TextBlock { Text = "基础主题 · Nova 正式版", FontWeight = FontWeights.SemiBold });
        Note("保留配色、主字体、等宽字体和基础间距。正式版输入法不显示图片框体、装饰和自定义拼音排版。请另存草稿保留这些编辑内容。");
        Note($"导出当前草稿，插件版本为 {doc.Origin?.VersionPrefix ?? "1.0."}{doc.Revision}。导出后当前文件不变。包内附说明和用示例文字生成的候选窗预览图。作品名、作者和许可会随包分享。\n{doc.Title}    ·    {(doc.Author == "" ? "未署名" : doc.Author)}    ·    {(doc.License == "" ? "NOASSERTION" : doc.License)}");
        if (doc.Source.Length > 0) { source.IsChecked = doc.Origin != null; panel.Children.Add(source); Note(doc.Source); }
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        actions.Children.Add(new Button { Content = "取消", IsCancel = true, Padding = new Thickness(15, 6, 15, 6) });
        var save = new Button { Content = "选择位置…", IsDefault = true, Padding = new Thickness(15, 6, 15, 6), Margin = new Thickness(10, 0, 0, 0) };
        save.Click += (_, _) => DialogResult = true;
        actions.Children.Add(save);
        panel.Children.Add(actions);
    }
}
