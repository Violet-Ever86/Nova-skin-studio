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

internal sealed class NewThemeDialog : PackageDialog
{
    private readonly TextBox name = Input("未命名主题");
    internal string ParentFolder { get; private set; } = ThemeProject.Local;
    internal string ThemeName => name.Text.Trim();

    internal NewThemeDialog() : base("新建主题")
    {
        Note("主题文件夹名称", true);
        Body.Children.Add(name);
        Note("保存位置", true);
        var folder = ActionButton(ParentFolder);
        folder.Margin = new Thickness(0);
        folder.Content = new TextBlock { Text = ParentFolder, TextTrimming = TextTrimming.CharacterEllipsis };
        folder.Click += (_, _) =>
        {
            var choose = new OpenFolderDialog { Title = "选择存放主题的上级目录", InitialDirectory = ParentFolder };
            if (choose.ShowDialog(this) == true)
                ((TextBlock)folder.Content).Text = ParentFolder = choose.FolderName;
        };
        Body.Children.Add(folder);
        Note("点击路径更改位置。将自动创建 examples、materials 和 references，重名时自动加序号。");
        var cancel = ActionButton("取消");
        cancel.IsCancel = true;
        var create = ActionButton("新建主题", true);
        create.IsDefault = true;
        create.Click += (_, _) => DialogResult = true;
        name.TextChanged += (_, _) => create.IsEnabled = ThemeName.Length > 0 && ThemeName.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;
        Actions.Children.Add(cancel);
        Actions.Children.Add(create);
        Loaded += (_, _) => { name.Focus(); name.SelectAll(); };
    }
}
