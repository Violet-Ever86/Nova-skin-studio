using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace NovaStudio;

internal sealed class ReadmeDialog : Window
{
    private readonly TextBox input = new()
    {
        AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        Padding = new Thickness(14), FontFamily = new FontFamily("Consolas, Microsoft YaHei UI"), FontSize = 15,
        IsInactiveSelectionHighlightEnabled = true
    };
    private readonly TextBlock status = new() { VerticalAlignment = VerticalAlignment.Center, FontSize = 13 };
    private readonly Button apply = new() { Content = "应用", Padding = new Thickness(22, 6, 22, 6) };
    private readonly string automatic;
    private readonly string initial;
    private readonly string original;
    internal string? Result { get; private set; }

    public ReadmeDialog(Document doc)
    {
        Title = $"编辑 README · {doc.Title}";
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        FontFamily = new FontFamily("Microsoft YaHei UI");
        FontSize = 14;
        Width = Math.Min(800, SystemParameters.WorkArea.Width);
        Height = Math.Min(610, SystemParameters.WorkArea.Height);
        MinWidth = 540;
        MinHeight = 380;
        automatic = PluginReadme.Automatic(doc);
        original = doc.Readme ?? automatic;
        input.Text = original;
        initial = input.Text;
        var layout = new DockPanel { Margin = new Thickness(20) };
        Content = layout;
        void Place(UIElement control, Dock dock)
        {
            DockPanel.SetDock(control, dock);
            layout.Children.Add(control);
        }
        Place(new TextBlock { Text = "README.md", FontSize = 21, FontWeight = FontWeights.SemiBold }, Dock.Top);
        Place(new TextBlock
        {
            Text = "自定义说明会随插件保存，作品信息变更后请同步修改正文。插件中心以纯文本显示，预览图单独展示。",
            TextWrapping = TextWrapping.Wrap, Foreground = Brushes.DimGray, Margin = new Thickness(0, 6, 0, 14)
        }, Dock.Top);
        var footer = new DockPanel { Margin = new Thickness(0, 14, 0, 0) };
        Place(footer, Dock.Bottom);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        DockPanel.SetDock(buttons, Dock.Right);
        footer.Children.Add(buttons);
        footer.Children.Add(status);
        buttons.Children.Add(new Button { Content = "取消", IsCancel = true, Padding = new Thickness(16, 6, 16, 6),
                                          Margin = new Thickness(0, 0, 10, 0) });
        buttons.Children.Add(apply);
        apply.Click += (_, _) => DialogResult = true;

        var edit = new DockPanel();
        var toolbar = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
        DockPanel.SetDock(toolbar, Dock.Top);
        edit.Children.Add(toolbar);
        edit.Children.Add(input);
        void Tool(string label, Action action)
        {
            var button = new Button { Content = label, Padding = new Thickness(9, 4, 9, 4), Margin = new Thickness(0, 0, 5, 5) };
            button.Click += (_, _) => { action(); input.Focus(); };
            toolbar.Children.Add(button);
        }
        Tool("标题", () => Lines("# ", "标题"));
        Tool("小标题", () => Lines("## ", "小标题"));
        Tool("加粗", () => Wrap("**", "文字", "**"));
        Tool("列表", () => Lines("- ", "列表项"));
        Tool("编号", () => Lines("1. ", "步骤"));
        Tool("代码", () => Wrap("`", "代码", "`"));
        Tool("链接", () => Wrap("[", "链接文字", "](https://)"));
        Tool("预览图", () => Lines("", "![候选窗预览](preview.png)", true));
        Tool("恢复自动生成", () =>
        {
            input.SelectAll();
            input.SelectedText = automatic;
            input.Select(0, 0);
            input.ScrollToHome();
        });
        var client = new TextBox { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, Padding = new Thickness(14),
                                   VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var tabs = new TabControl { Padding = new Thickness(10) };
        layout.Children.Add(tabs);
        tabs.Items.Add(new TabItem { Header = "Markdown 编辑", Content = edit, Padding = new Thickness(12, 6, 12, 6) });
        var preview = new TabItem { Header = "插件中心预览", Content = client, Padding = new Thickness(12, 6, 12, 6) };
        tabs.Items.Add(preview);
        tabs.SelectionChanged += (_, _) =>
        {
            if (!preview.IsSelected) return;
            client.Text = PluginReadme.ClientText(input.Text);
            client.ScrollToHome();
        };
        input.TextChanged += (_, _) => UpdateState();
        input.PreviewKeyDown += (_, e) =>
        {
            if (Keyboard.Modifiers != ModifierKeys.Control) return;
            if (e.Key == Key.B) Wrap("**", "文字", "**");
            else if (e.Key == Key.K) Wrap("[", "链接文字", "](https://)");
            else if (e.Key == Key.Enter && apply.IsEnabled) DialogResult = true;
            else return;
            e.Handled = true;
        };
        Loaded += (_, _) => input.Focus();
        UpdateState();
    }

    private void UpdateState()
    {
        string text = input.Text == initial ? original : input.Text.ReplaceLineEndings("\n");
        Result = text == automatic ? null : text;
        string? error = PluginReadme.Error(text, out int bytes);
        apply.IsEnabled = error == null;
        status.Foreground = error == null ? Brushes.DimGray : Brushes.Firebrick;
        status.Text = error ?? $"{(Result == null ? "自动生成" : "自定义")}    ·    UTF-8    {bytes:N0} / {PluginReadme.Limit:N0} 字节";
    }

    private void Wrap(string before, string fallback, string after)
    {
        int start = input.SelectionStart;
        string text = input.SelectionLength == 0 ? fallback : input.SelectedText;
        input.SelectedText = before + text + after;
        input.Select(start + before.Length, text.Length);
    }

    private void Lines(string prefix, string fallback, bool picture = false)
    {
        if (picture) input.Select(input.SelectionStart + input.SelectionLength, 0);
        int start = input.SelectionStart;
        int end = start + input.SelectionLength;
        string before = start > 0 && input.Text[start - 1] != '\n' ? "\r\n" : "";
        string after = end < input.Text.Length && input.Text[end] is not ('\n' or '\r') ? "\r\n" : "";
        bool placeholder = input.SelectionLength == 0;
        string[] lines = (placeholder ? fallback : input.SelectedText).ReplaceLineEndings("\n").Split('\n');
        string block = string.Join("\r\n", lines.Select((s, i) => (prefix == "1. " ? $"{i + 1}. " : prefix) + s));
        input.SelectedText = before + block + after;
        if (placeholder && !picture) input.Select(start + before.Length + prefix.Length, fallback.Length);
        else input.Select(start + before.Length + block.Length + after.Length, 0);
    }
}
