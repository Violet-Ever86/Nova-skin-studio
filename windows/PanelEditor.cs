using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace NovaStudio;

public partial class Editor
{
    internal static readonly (string Key, string Name)[] PanelModes =
        [("segmented", "分词树"), ("classic", "经典整句"), ("horizontal", "横排候选"), ("input_box", "输入框")];
    internal static readonly (string Id, string Name)[] PanelSamples =
        [("rail", "山海车票"), ("night", "月下观星"), ("fm", "午后电台"), ("memo", "草莓手帐")];
    private static string ModeLabel(string mode) => PanelModes.FirstOrDefault(m => m.Key == mode).Name ?? "分词树";
    private static string MotionHint(SkinEffect effect)
    {
        if (effect.Viewport)
            return "视窗背景按原比例取景。请用多行和向上展开检查画面边缘及文字对比度。";
        return "候选可以超出固定动效区域，展开不会拉高动效。请检查超出部分的底色和文字颜色。";
    }

    private void SelectInitial(Document doc)
    {
        if (doc.UsesV2) scene = doc.Style.Panel.Mode == "input_box" ? 10 : 9;
        else if (scene is 9 or 10) scene = 1;
        activePart = Document.ComponentKeys.FirstOrDefault(doc.Components.ContainsKey) ?? "chip_focus_skin";
        SelectItem(doc.UsesV2 ? PanelStyle : doc.Frame == null ? Project : Frame);
    }
    internal static Document LoadPanelSample(string key)
    {
        if (!PanelSamples.Any(sample => sample.Id == key)) throw new InvalidDataException("示例不存在。");
        using var input = typeof(Editor).Assembly.GetManifestResourceStream($"panel.studio-{key}.novaplugin")
            ?? throw new InvalidDataException("找不到对应的面板示例。");
        byte[] bytes = new byte[input.Length];
        input.ReadExactly(bytes);
        var sample = ThemePackage.OpenExample(bytes);
        return sample with { Readme = null };
    }

    private void PanelSample(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { Tag: string key })
            TryFile(() => SwitchWork(() => Works.New(LoadPanelSample(key))));
    }

    private void EditPanel(object sender, RoutedEventArgs e) => SelectItem(PanelStyle);
    private void EditComponents(object sender, RoutedEventArgs e) => SelectItem(Parts);

    internal void SetPanelMode(string mode)
    {
        if (Doc.Style.Panel.Mode == mode || !PanelModes.Any(m => m.Key == mode)) return;
        if (mode == "input_box") scene = 10;
        else if (scene is 1 or 4 or 5 or 8 or 10) scene = 9;
        Commit(Doc with { Style = Doc.Style with { Panel = Doc.Style.Panel with { Mode = mode } } });
    }

    private void PanelFields()
    {
        PanelOptions P() => Doc.Style.Panel;
        Document Set(PanelOptions panel) => Doc with { Style = Doc.Style with { Panel = panel } };
        Heading("面板形态");
        var modes = new UniformGrid { Columns = 2, Margin = new Thickness(-3, 0, -3, 4) };
        Properties.Children.Add(modes);
        foreach (var (key, name) in PanelModes)
        {
            var b = new Button { Content = name, Tag = key, Margin = new Thickness(3), Padding = new Thickness(3, 8, 3, 8) };
            Highlight(b, P().Mode == key, Accent, Edge);
            b.Click += (_, _) => SetPanelMode(key);
            modes.Children.Add(b);
        }
        Note(P().Mode switch
        {
            "input_box" => "当前输入和暂存前文共用底板。未聚焦词块时，数字、英文和标点可留在框内，按 Tab 后可用数字选词。",
            "horizontal" => "候选始终横排。宽度不足时整项折行，编码行保持在上方。",
            "classic" => "整句下方只显示当前词的备选。可切换横排或竖排。",
            _ => "各个词块独立展开备选。切换「向上展开」检查光标附近的布局。"
        });
        Heading("候选栏", 5);
        if (P().Mode != "horizontal")
            Choice("备选方向", P().CandidateDirection, [("vertical", "竖排"), ("horizontal", "横排")],
                v => Set(P() with { CandidateDirection = v }));
        Choice("排列样式", P().CandidateContainer, [("pills", "独立胶囊"), ("card", "连续卡片")],
            v => Set(P() with { CandidateContainer = v }));
        Choice("高亮", P().Highlight, [("fill", "实底"), ("indicator", "指示条"), ("border", "边框"), ("text", "仅字色")],
            v => Set(P() with { Highlight = v }));
        Choice("序号", P().LabelFormat, [("plain", "1  词"), ("dot", "1. 词"), ("none", "隐藏")],
            v => Set(P() with { LabelFormat = v }));
        Field("项间距", P().ItemGap?.ToString() ?? "自动", text =>
            text.Trim() is "" or "自动" ? Set(P() with { ItemGap = null }) :
            int.TryParse(text, out int n) && n is >= 0 and <= 24 ? Set(P() with { ItemGap = n }) : null);
        Note("间距 0–24 像素，清空后按面板默认值排列。");
        Heading("词块与底板", 6);
        Choice("词块填充", P().ChipFill, [("solid", "实底"), ("tint", "浅色填充"), ("none", "无底色")],
            v => Set(P() with { ChipFill = v }));
        void Stroke(string label, double current, Func<double, PanelOptions> change) =>
            Field(label, current.ToString("0.#", CultureInfo.InvariantCulture), s =>
                double.TryParse(s, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double width) &&
                    width is >= 0 and <= 4 && width * 2 == Math.Truncate(width * 2) ? Set(change(width)) : null);
        Stroke("词块描边", P().ChipBorder, n => P() with { ChipBorder = n });
        Stroke("底板描边", P().CardBorder, n => P() with { CardBorder = n });
        Note("线宽 0–4 像素，步长 0.5，填 0 关闭。在「基础样式与配色」中调整描边色，词块默认按状态着色。");
        Actions(("五态对照", () => { scene = 9; RenderPreview(); }, true),
                ("编辑部件贴图", () => SelectItem(Parts), true));
        if (Doc.Frame != null)
        {
            Heading("图片层次", 12);
            if (Doc.Components.Count == 0)
                Choice("框体版本", Doc.UsesSkinV2 ? "2" : "1", [("1", "v1 · 原有顺序"), ("2", "v2 · 前景置顶")],
                    v => Doc with { SkinVersion = v == "2" ? 2 : 1 });
            Note(Doc.UsesSkinV2 ? "v2 的前景装饰会盖在文字上方，请为正文留出空间。" :
                "v1 的装饰保留原有顺序。添加任一部件贴图后，将使用 v2 前景层。");
        }
    }
}
