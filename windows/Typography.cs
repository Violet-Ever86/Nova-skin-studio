using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;
using System.Windows.Media;

namespace NovaStudio;

// Resolve only installed families. An imported name is data, never a URI
// to load a font from. Preserve unresolved names until the user changes them.
internal static class SystemFontsList
{
    internal sealed record Entry(string Name, FontFamily? Family);
    private static readonly XmlLanguage Chinese = XmlLanguage.GetLanguage("zh-CN");
    private static readonly XmlLanguage English = XmlLanguage.GetLanguage("en-US");
    internal static readonly Entry[] Installed = Fonts.SystemFontFamilies
        .Select(f => new Entry(f.FamilyNames.TryGetValue(Chinese, out var zh) ? zh :
            f.FamilyNames.TryGetValue(English, out var en) ? en : f.Source, f))
        .Where(x => x.Name.Length > 0 && !x.Name.StartsWith('@'))
        .DistinctBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
        .OrderBy(x => x.Name, StringComparer.Create(CultureInfo.GetCultureInfo("zh-CN"), true)).ToArray();

    private static readonly Dictionary<string, Entry> Aliases = new(StringComparer.OrdinalIgnoreCase);
    static SystemFontsList()
    {
        foreach (var entry in Installed)
        {
            Aliases[entry.Name] = entry;
            foreach (string alias in entry.Family!.FamilyNames.Values) Aliases.TryAdd(alias, entry);
        }
    }

    public static Entry? Find(string value) => Aliases.GetValueOrDefault(value.Split(',', ':')[0].Trim());
    public static FontFamily Resolve(string value, string fallback) =>
        Find(value)?.Family ?? new FontFamily(fallback);
}

public partial class Editor
{
    private bool bodyExpanded, styleExpanded;

    private StackPanel TextSection(string title, bool expanded, Action<bool> remember)
    {
        var panel = new StackPanel();
        var section = new Expander
        {
            Header = title, Content = panel, IsExpanded = expanded, Style = (Style)Resources["TextSection"]
        };
        section.Expanded += (_, _) => remember(true);
        section.Collapsed += (_, _) => remember(false);
        Properties.Children.Add(section);
        return panel;
    }

    private void TextFields()
    {
        var body = TextSection("正文", bodyExpanded, open => bodyExpanded = open);
        var columns = new UniformGrid { Columns = 2, Margin = new Thickness(-5, 0, -5, 0) };
        body.Children.Add(columns);
        ThemeFont FontNow() => Doc.Style.Font ?? new();
        Document Update(ThemeFont font) => Doc with { Style = Doc.Style with { Font = font } };
        void Picker(string label, string current, Func<string, ThemeFont> change)
        {
            var list = new List<SystemFontsList.Entry> { new("系统默认", null) };
            var selected = current.Length == 0 ? list[0] : SystemFontsList.Find(current);
            if (selected == null)
            {
                selected = new(current + "（本机缺失）", null);
                list.Add(selected);
            }
            list.AddRange(SystemFontsList.Installed);
            var box = new ComboBox
            {
                ItemsSource = list, ItemTemplate = (DataTemplate)Resources["FontName"], SelectedItem = selected,
                MaxDropDownHeight = 320, Padding = new Thickness(6, 5, 4, 5),
                ToolTip = selected.Name, IsTextSearchEnabled = true
            };
            TextSearch.SetTextPath(box, "Name");
            VirtualizingPanel.SetIsVirtualizing(box, true);
            box.SelectionChanged += (_, _) =>
            {
                if (switching || box.SelectedItem is not SystemFontsList.Entry item) return;
                box.ToolTip = item.Name;
                string name = item.Family != null ? item.Name : box.SelectedIndex == 0 ? "" : current;
                Commit(Update(change(name)), false);
            };
            Row(label, box, columns);
        }

        Picker("中文字体", FontNow().Face, s => FontNow() with { Face = s });
        Picker("英文字体", FontNow().Latin, s => FontNow() with { Latin = s });
        Picker("等宽字体", FontNow().Mono, s => FontNow() with { Mono = s });
        Field("候选字号", FontNow().Size.ToString(CultureInfo.InvariantCulture), s =>
            double.TryParse(s, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double size) &&
            size is >= 10 and <= 40 ? Update(FontNow() with { Size = size }) : null, columns);
        InputRows Rows() => Doc.Style.Rows;
        Document Change(InputRows r) => Doc with { Style = Doc.Style with { Rows = r } };
        static bool NumberIn(string s, double min, double max, out double n) =>
            double.TryParse(s, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out n) && n >= min && n <= max;
        Field("拼音字号", Rows().Size == 0 ? "自动" : Rows().Size.ToString(CultureInfo.InvariantCulture), text =>
            text.Trim() is "自动" or "" or "0" ? Change(Rows() with { Size = 0 }) :
            NumberIn(text, 8, 40, out double pt) ? Change(Rows() with { Size = pt }) : null, columns);
        Field("两行间距", Rows().Gap.ToString(CultureInfo.InvariantCulture), text =>
            NumberIn(text, 0, 64, out double gap) ? Change(Rows() with { Gap = gap }) : null, columns);
        Choice("排列方式", Rows().Fixed ? "top" : "auto",
            [("auto", "靠近光标"), ("top", "固定在上")], mode => Change(Rows() with { Fixed = mode == "top" }), columns);
        Actions(columns, ("恢复默认排列", () => Commit(Change(new InputRows())), true));
        Note("候选 10–40 磅，拼音 8–40 磅。\n拼音留空跟随候选。间距 0–64 像素。", body);

        var style = TextSection("样式", styleExpanded, open => styleExpanded = open);
        Elements E() => Doc.Style.Elements;
        Document Set(Elements e) => Doc with { Style = Doc.Style with { Elements = e } };
        Choice("底板范围", E().Backdrop, [("auto", "仅列表"), ("panel", "整窗"), ("main_row", "主词块和编码行")],
            s => Set(E() with { Backdrop = s }), style);
        Choice("分词连线", E().Connector, [("bar", "粗线"), ("line", "细线"), ("dot", "圆点"), ("none", "隐藏")],
            s => Set(E() with { Connector = s }), style);
        Choice("树分支线", E().Branch, [("rounded", "圆角"), ("square", "直角"), ("none", "隐藏")],
            s => Set(E() with { Branch = s }), style);
        Choice("分割线", E().Divider, [("none", "隐藏"), ("line", "细线")], s => Set(E() with { Divider = s }), style);
        Choice("音节间隔", E().Separator, [("space", "空格"), ("apostrophe", "撇号"), ("dot", "中点"), ("none", "紧凑")],
            s => Set(E() with { Separator = s }), style);
        Note("在「长候选」中查看音节和连线，在「预测列」中查看树分支。图片框体会替代底板。", style);
        style.Children.Add(new TextBlock { Text = "正文位置", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 6, 0, 4) });
        if (Doc.Frame is not { } frame)
        {
            Note("取样建框后，可以调整正文在框体内的位置。", style);
            return;
        }
        void Offset(string label, int axis) =>
            Field(label, frame.Offset(axis).ToString(CultureInfo.InvariantCulture), s =>
                double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double n) &&
                n is >= -128 and <= 128 && n * 2 == Math.Truncate(n * 2)
                    ? Doc with { Frame = Doc.Frame!.MoveContent(axis, n) } : null, style);
        Offset("水平偏移", 0);
        Offset("垂直偏移", 1);
        Note("正值向右、向下。范围 ±128，步长 0.5。正文和编码行一起移动。", style);
        if (frame.Height > 0)
            Note("当前最小高度 " + frame.Height + "。内容较多时框体会自动撑高。", style);
        Actions(style, ("偏移归零", () => Commit(Doc with { Frame = Doc.Frame!.MoveContent(0, 0).MoveContent(1, 0) }), true),
                ("四周留白", () => SelectItem(Frame), true));
    }
}
