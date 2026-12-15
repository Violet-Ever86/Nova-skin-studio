using System.Globalization;
using System.Windows;
using System.Windows.Controls;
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
    private void TextFields()
    {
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
                ItemsSource = list, DisplayMemberPath = "Name", SelectedItem = selected,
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
            Row(label, box);
        }

        Heading("本机字体");
        Picker("中文字体", FontNow().Face, s => FontNow() with { Face = s });
        Picker("英文字体", FontNow().Mono, s => FontNow() with { Mono = s });
        Field("候选字号", FontNow().Size.ToString(CultureInfo.InvariantCulture), s =>
            double.TryParse(s, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double size) &&
            size is >= 10 and <= 40 ? Update(FontNow() with { Size = size }) : null);
        InputRows Rows() => Doc.Style.Rows;
        Document? Change(InputRows r) => r.X + r.CandidateX < 0 ? null :
            Doc with { Style = Doc.Style with { Rows = r } };
        void Option(string name, int n, int min, int max, Func<int, InputRows> update) =>
            Field(name, n.ToString(CultureInfo.InvariantCulture), text =>
                int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) &&
                value >= min && value <= max ? Change(update(value)) : null);
        Field("拼音字号", Rows().Size == 0 ? "自动" : Rows().Size.ToString(), text =>
            text.Trim() is "自动" or "" or "0" ? Change(Rows() with { Size = 0 }) :
            int.TryParse(text, out int pt) && pt is >= 8 and <= 40 ? Change(Rows() with { Size = pt }) : null);
        Option("两行间距", Rows().Gap, 0, 64, n => Rows() with { Gap = n });
        Note("候选 10–40 磅。拼音 8–40 磅，清空恢复自动。行距 0–64 像素。");
        Heading("拼音与候选", 8);
        Choice("排列方式", Rows().Fixed ? "fixed" : "auto",
            [("auto", "拼音靠近光标"), ("fixed", "固定拼音在上")], mode =>
            {
                var rows = Rows();
                if (mode == "fixed" && rows is { X: 0, Y: 0, CandidateX: 0 })
                {
                    var start = CanvasView.DefaultInputOrigin();
                    rows = rows with { X = (int)start.X, Y = (int)start.Y };
                }
                return Change(rows with { Fixed = mode == "fixed" });
            });
        if (Rows().Fixed)
        {
            Option("拼音距左", Rows().X, 0, 512, n => Rows() with { X = n });
            Option("拼音距顶", Rows().Y, 0, 512, n => Rows() with { Y = n });
            Option("候选横移", Rows().CandidateX, -256, 256, n => Rows() with { CandidateX = n });
            Note("拼音行距框体左、上沿 0–512 像素。候选相对拼音左沿移动，右正左负，不能移出左边界。");
        }
        else Note("向上展开时拼音在下。选「固定拼音在上」可分别调整两行的位置。");
        Actions(("恢复默认排列", () => Commit(Change(new InputRows())!), true));
        Heading(Rows().Fixed ? "无拼音时的正文位置" : "正文位置", 12);
        if (Doc.Frame is not { } frame)
        {
            Note("取样建框后，可以调整正文在框体内的位置。");
            return;
        }
        void Offset(string label, int axis) =>
            Field(label, frame.Offset(axis).ToString(CultureInfo.InvariantCulture), s =>
                double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double n) &&
                n is >= -128 and <= 128 && n * 2 == Math.Truncate(n * 2)
                    ? Doc with { Frame = Doc.Frame!.MoveContent(axis, n) } : null);
        Offset("水平偏移", 0);
        Offset("垂直偏移", 1);
        Note(Rows().Fixed ? "无拼音的列表沿用四周留白。正值向右、向下，步长 0.5。" :
            "正值向右、向下。范围 ±128，步长 0.5。正文与拼音一起移动，优先使用现有留白。");
        if (frame.Height > 0)
            Note("当前目标高度 " + frame.Height + "。内容较多时框体会自动撑高。");
        Actions(("偏移归零", () => Commit(Doc with { Frame = Doc.Frame!.MoveContent(0, 0).MoveContent(1, 0) }), true),
                ("四周留白", () => SelectItem(Frame), true));
    }
}
