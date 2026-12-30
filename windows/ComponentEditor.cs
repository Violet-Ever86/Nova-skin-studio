using Microsoft.Win32;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace NovaStudio;

// Static v2 component slots have their own slice and insets even when the PNG is reused.
internal static class ComponentArt
{
    internal static readonly (string Key, string Label)[] Slots =
    [
        ("preedit_skin", "拼音区"), ("candidates_skin", "备选栏"),
        ("chip_skin", "通用词块"), ("chip_focus_skin", "焦点词"),
        ("chip_blue_skin", "普通词"), ("chip_purple_skin", "校正词"),
        ("chip_orange_skin", "存疑词"), ("chip_green_skin", "手选词")
    ];

    internal static Document Put(Document doc, string slot, byte[] data)
    {
        if (!Document.ComponentKeys.Contains(slot)) throw new InvalidDataException("请选择部件。");
        if (data.Length > 8 << 20) throw new InvalidDataException("单张部件图片不能超过 8 MiB。");
        var image = Native.Pixels(data);
        int w = image.PixelWidth, h = image.PixelHeight;
        if (w > 2048 || h > 2048) throw new InvalidDataException("部件图片的宽和高都不能超过 2048 像素。");
        string id = Native.Digest(data);
        var old = doc.Components.GetValueOrDefault(slot);
        int[] slice = [w / 3, h / 3, w / 3, h / 3];
        if (old != null && old.Slice[0] + old.Slice[2] < w && old.Slice[1] + old.Slice[3] < h)
            slice = old.Slice;
        var part = new ComponentData(id, slice, old?.Padding ?? new int[4], old?.Opacity ?? 100);
        var next = (doc with
        {
            Assets = new Dictionary<string, byte[]>(doc.Assets) { [id] = data },
            Components = new Dictionary<string, ComponentData>(doc.Components) { [slot] = part }
        }).Pruned();
        long size = 0, pixels = 0;
        foreach (string hash in next.Components.Values.Select(c => c.Asset).Distinct())
        {
            var png = next.Assets[hash];
            var bitmap = hash == id ? image : Native.Pixels(png);
            size += png.Length;
            pixels += (long)bitmap.PixelWidth * bitmap.PixelHeight;
        }
        if (size > 8 << 20 || pixels > 4194304)
            throw new InvalidDataException("部件图片去重后不能超过 8 MiB 或 4,194,304 像素。请减少图片或降低分辨率。");
        Native.Validate(next);
        return next;
    }

    internal static Document Remove(Document doc, string key)
    {
        var parts = new Dictionary<string, ComponentData>(doc.Components);
        if (!parts.Remove(key)) return doc;
        bool basic = parts.Count == 0 && doc.Frame == null;
        return (doc with
        {
            Components = parts,
            Frameless = basic ? null : doc.Frameless,
            SkinVersion = basic ? 1 : doc.SkinVersion
        }).Pruned();
    }
}

public partial class Editor
{
    private string activePart = "chip_focus_skin";
    private SliceView? sliceView;
    private ComponentData? CurrentComponent => Doc.Components.GetValueOrDefault(activePart);

    private Document AdjustPart(Func<ComponentData, ComponentData> edit)
    {
        var components = new Dictionary<string, ComponentData>(Doc.Components)
            { [activePart] = edit(CurrentComponent!) };
        return Doc with { Components = components };
    }

    private void ImportComponent()
    {
        var open = new OpenFileDialog { Filter = "静态 PNG 图片|*.png", Title = "选择部件贴图" };
        if (open.ShowDialog(this) != true) return;
        TryFile(() => Commit(ComponentArt.Put(Doc, activePart, Artwork.ReadPng(open.FileName))));
    }

    private void FourSides(string label, Func<int[]> get, Func<int[], Document?> edit, int max)
    {
        var grid = new UniformGrid { Columns = 4, Margin = new Thickness(-4, 0, -4, 0) };
        Heading(label, 10);
        Properties.Children.Add(grid);
        string[] sides = ["左", "上", "右", "下"];
        for (int i = 0; i < 4; i++)
        {
            int index = i;
            Field(sides[i], get()[i].ToString(), text =>
            {
                if (!int.TryParse(text, out int number) || number < 0 || number > max) return null;
                int[] changed = [..get()];
                changed[index] = number;
                return edit(changed);
            }, grid);
            var input = (TextBox)((DockPanel)grid.Children[i]).Children[1];
            input.Padding = new Thickness(2, 5, 2, 5);
            input.HorizontalContentAlignment = HorizontalAlignment.Center;
            System.Windows.Automation.AutomationProperties.SetName(input, label + sides[i]);
        }
    }

    // Imported whole frames and component PNGs both use original-pixel cuts.
    // Sampled corners still derive their slices from the sampling recipe.
    private void SliceFields(string asset, Func<int[]> get, Func<int[], Document> update)
    {
        var bitmap = CanvasView.Original(Doc, asset);
        int w = bitmap.PixelWidth, h = bitmap.PixelHeight;
        sliceView = new SliceView(bitmap, get(), slice => Commit(update(slice)));
        Properties.Children.Add(sliceView);
        Note($"{w} × {h} 像素。拖动虚线或修改四边数值，中间至少保留 1 像素。");
        FourSides("九宫格切片", get, v =>
            v[0] + v[2] < w && v[1] + v[3] < h ? update(v) : null, 2048);
        void Reset() => Commit(update([w / 3, h / 3, w / 3, h / 3]));
        if (selection == Parts)
            Actions(("恢复三等分", Reset, true), ("五态对照", () => { scene = 9; RenderPreview(); }, true));
        else Actions(("恢复三等分", Reset, true));
    }

    private void ComponentFields()
    {
        Heading("部件贴图");
        var list = new UniformGrid { Columns = 2, Margin = new Thickness(-3, 0, -3, 5) };
        Properties.Children.Add(list);
        foreach (var (key, text) in ComponentArt.Slots)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            if (Doc.Components.TryGetValue(key, out var c))
                row.Children.Add(new Image { Width = 21, Height = 21, Margin = new Thickness(0, 0, 5, 0),
                    Source = CanvasView.Original(Doc, c.Asset) });
            row.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
            var b = new Button { Content = row, Tag = key, ToolTip = key, Margin = new Thickness(3),
                Padding = new Thickness(2), Height = 34 };
            System.Windows.Automation.AutomationProperties.SetName(b, text);
            Highlight(b, activePart == key, Accent, Edge);
            b.Click += (_, _) => { activePart = key; Refresh(); PropertiesScroll.ScrollToTop(); };
            list.Children.Add(b);
        }
        var part = CurrentComponent;
        if (part == null)
        {
            Note(activePart switch
            {
                "preedit_skin" => "为编码行添加底图。输入框模式下会同时包住暂存前文、当前分句和拼音。",
                "candidates_skin" => "包住整组备选。折行或改变候选数量时，贴图随备选范围变化。",
                "chip_skin" => "没有独立贴图的词块将共用这张底图。请保留能辨别五种状态的描边或下划线。",
                _ => "单独设置该状态的底图。未导入时沿用通用词块贴图，没有通用贴图时按主题配色显示。"
            });
            Actions(("＋  导入 PNG", ImportComponent, true));
        }
        else
        {
            SliceFields(part.Asset, () => CurrentComponent!.Slice, v => AdjustPart(p => p with { Slice = v }));
            Actions(("替换图片", ImportComponent, true),
                ("移除贴图", () => Commit(ComponentArt.Remove(Doc, activePart)), true));
            FourSides("向外扩展", () => CurrentComponent!.Padding,
                v => AdjustPart(p => p with { Padding = v }), 256);
            Number("不透明度 %", part.Opacity, n => AdjustPart(p => p with { Opacity = n }), 100);
        }
        if (Doc.Frame == null && Doc.Components.Count > 0)
        {
            FrameData Box() => Doc.Frameless ?? new FrameData();
            Note("没有图片外框时，仍可为前景与背景装饰预留位置。");
            FourSides("外框留白", () => Box().Padding,
                v => Doc with { Frameless = Box() with { Padding = v } }, 256);
            Choice("包围范围", Box().Layout, [("classic", "全部内容"), ("layered", "仅主词块")],
                v => Doc with { Frameless = Box() with { Layout = v } });
            Number("最小宽度", Box().MinWidth, n => Doc with { Frameless = Box() with { MinWidth = n } }, 2048);
            Number("最小高度", Box().Height, n => Doc with { Frameless = Box() with { Height = n } }, 2048);
        }
        Note("部件使用 v2 静态图片组件，可独立于外框使用。v2 前景绘制在文字上方，请避开正文。");
    }
}
