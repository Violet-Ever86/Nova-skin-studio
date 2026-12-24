using Microsoft.Win32;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace NovaStudio;

internal abstract class PackageDialog : Window
{
    protected readonly StackPanel Body = new() { Margin = new Thickness(24, 18, 24, 4) };
    protected readonly StackPanel Actions = new()
    {
        Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
        Margin = new Thickness(16, 10, 24, 18)
    };
    protected static readonly Brush Accent = new SolidColorBrush(Color.FromRgb(0, 105, 96));

    protected PackageDialog(string title)
    {
        Title = title;
        FontFamily = new FontFamily("Microsoft YaHei UI");
        FontSize = 14;
        Foreground = new SolidColorBrush(Color.FromRgb(29, 48, 58));
        Width = Math.Min(554, SystemParameters.WorkArea.Width);
        MaxHeight = SystemParameters.WorkArea.Height;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        var root = new DockPanel { Background = Brushes.White };
        DockPanel.SetDock(Actions, Dock.Bottom);
        root.Children.Add(Actions);
        root.Children.Add(new ScrollViewer { Content = Body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Content = root;
    }

    protected TextBlock Note(string text, bool heading = false)
    {
        var block = new TextBlock
        {
            Text = text, TextWrapping = TextWrapping.Wrap, LineHeight = 21,
            Foreground = heading ? Foreground : Brushes.DimGray,
            FontWeight = heading ? FontWeights.SemiBold : FontWeights.Normal,
            FontSize = heading ? 14 : 13, Margin = new Thickness(0, 4, 0, heading ? 5 : 12)
        };
        Body.Children.Add(block);
        return block;
    }

    protected static Button ActionButton(string title, bool primary = false) => new()
    {
        Content = title, Padding = new Thickness(14, 6, 14, 6), Margin = new Thickness(8, 0, 0, 0),
        Foreground = primary ? Brushes.White : Brushes.Black, Background = primary ? Accent : Brushes.White,
        BorderBrush = primary ? Accent : Brushes.LightGray
    };

    protected static TextBox Input(string text = "") => new()
    {
        Text = text, Padding = new Thickness(7, 5, 7, 5), BorderBrush = Brushes.Silver,
        Margin = new Thickness(0, 0, 0, 7), VerticalContentAlignment = VerticalAlignment.Center
    };
}

internal sealed class ExportDialog : PackageDialog
{
    private readonly RadioButton images = new() { Content = "静态图片皮肤" };
    private readonly CheckBox source = new() { Content = "包含来源说明" };
    private readonly CheckBox readme = new() { Content = "附上自定义 README" };
    private readonly CheckBox independent = new() { Content = "创建独立副本并打开（生成新 ID，适合二创）" };
    private readonly CheckBox submit = new() { Content = "导出后投稿至官方插件市场", FontWeight = FontWeights.SemiBold };
    private readonly TextBox version = Input(), description = Input(), path = Input();
    private readonly Document doc;
    internal bool Independent => independent.IsChecked == true;
    private bool Submit => submit.IsChecked == true;
    private string selectedPath = "";
    internal string OutputPath { get; private set; } = "";

    public ExportDialog(Document doc) : base("导出主题插件")
    {
        this.doc = doc;
        Note($"{doc.Title}    ·    {(doc.Author == "" ? "未署名" : doc.Author)}    ·    {(doc.License == "" ? "NOASSERTION" : doc.License)}", true);
        Note($"工坊适配 Nova {Editor.NovaVersion}，外观 API v1。导出包含 README 和候选窗预览图，原文件保持不变。");
        images.IsEnabled = doc.Frame != null;
        images.IsChecked = images.IsEnabled;
        var formats = new StackPanel { Orientation = Orientation.Horizontal };
        formats.Children.Add(images);
        formats.Children.Add(new RadioButton { Content = "仅基础主题", IsChecked = !images.IsEnabled, Margin = new Thickness(32, 0, 0, 0) });
        Body.Children.Add(formats);
        var hint = Note("");
        void Explain()
        {
            hint.Text = images.IsChecked == true
                ? "含基础主题、框体和装饰。显示图片需要静态皮肤组件。偏移取整，大图可能缩小，请保留原始 PNG。"
                : "保留字体、配色、排版和线条，去掉框体与装饰。" + (images.IsEnabled ? "两种格式的插件 ID 不同。" : "取样建框后可导出图片皮肤。");
        }
        images.Checked += (_, _) => Explain();
        images.Unchecked += (_, _) => Explain();
        Explain();
        version.Text = doc.Origin?.Version ?? $"1.0.{doc.Revision}";
        description.Text = doc.Origin?.Description ?? "";
        Note("插件版本", true);
        Body.Children.Add(version);
        Note("由作品作者设定，例如 1.0.0 或 1.1.0-beta.1。更新同一插件时需高于市场版本。");
        Note("插件简介（投稿必填）", true);
        Body.Children.Add(description);
        if (doc.Source.Length > 0)
        {
            source.IsChecked = doc.Origin != null;
            Body.Children.Add(source);
            Note(doc.Source);
        }
        if (doc.Readme != null)
        {
            readme.IsChecked = doc.Source.Length == 0 || source.IsChecked == true;
            source.Unchecked += (_, _) => readme.IsChecked = false;
            Body.Children.Add(readme);
            Note("自定义正文会原样公开，包括署名和链接。取消勾选将自动生成说明。");
        }
        Note("导出位置", true);
        var location = new DockPanel();
        var browse = ActionButton("选择位置…");
        browse.Margin = new Thickness(8, 0, 0, 7);
        browse.Click += (_, _) => ChoosePath();
        DockPanel.SetDock(browse, Dock.Right);
        location.Children.Add(browse);
        path.IsReadOnly = true;
        path.Text = "导出时选择新文件";
        location.Children.Add(path);
        Body.Children.Add(location);
        independent.Margin = new Thickness(0, 5, 0, 14);
        Body.Children.Add(independent);
        Body.Children.Add(submit);
        Note("先检查导出包并查询市场版本。请自行上传文件，再用公开直链预填 GitHub 表单，核对授权后提交。");
        var cancel = ActionButton("取消");
        cancel.IsCancel = true;
        Actions.Children.Add(cancel);
        var save = ActionButton("导出", true);
        save.IsDefault = true;
        submit.Checked += (_, _) => save.Content = "导出并预检";
        submit.Unchecked += (_, _) => save.Content = "导出";
        save.Click += (_, _) => Export();
        Actions.Children.Add(save);
    }

    private bool ChoosePath()
    {
        string title = string.Concat(doc.Title.Split(Path.GetInvalidFileNameChars()));
        var target = new SaveFileDialog
        {
            Filter = "Nova 主题插件|*.novaplugin", DefaultExt = ".novaplugin", Title = "导出到新文件",
            FileName = selectedPath.Length == 0 ? title + ".novaplugin" : selectedPath, OverwritePrompt = false
        };
        if (target.ShowDialog(this) != true) return false;
        if (File.Exists(target.FileName))
        {
            MessageBox.Show(this, "请使用新的文件名，以保留原文件。", "文件已存在");
            return false;
        }
        path.Text = selectedPath = target.FileName;
        path.ToolTip = selectedPath;
        return true;
    }

    private void Export()
    {
        try
        {
            var metadata = new ExportMetadata(version.Text.Trim(), description.Text.Trim());
            PluginVersion.Revision(metadata.Version);
            if (Submit && metadata.DescriptionLine == null)
            {
                description.Focus();
                throw new InvalidDataException("请先填写插件简介，简述皮肤的配色或风格。");
            }
            if (selectedPath.Length == 0 && !ChoosePath()) return;
            var snapshot = Independent ? doc with { Id = Guid.NewGuid().ToString("N"), Origin = doc.Origin?.Copy() } : doc;
            Native.Export(snapshot, selectedPath, images.IsChecked == true, source.IsChecked == true,
                readme.IsChecked == true, metadata);
            OutputPath = selectedPath;
            selectedPath = "";
            path.ToolTip = null;
            path.Text = "再次导出请选择新文件";
            if (Submit)
            {
                try
                {
                    var submission = new SubmissionDialog(OutputPath) { Owner = this };
                    if (submission.ShowDialog() == true) return;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
                {
                    MessageBox.Show(this, ex.Message, "文件已导出，投稿预检未完成", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
            }
            DialogResult = true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
        {
            MessageBox.Show(this, ex.Message, "未导出", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}
