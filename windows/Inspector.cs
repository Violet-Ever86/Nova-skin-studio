using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace NovaStudio;

public partial class Editor
{
    private void Heading(string label, int top = 0) => Properties.Children.Add(new TextBlock
    {
        Text = label, Style = (Style)Resources["Heading"], Margin = new Thickness(0, top, 0, 9)
    });
    private void Note(string label, Panel? parent = null) => (parent ?? Properties).Children.Add(new TextBlock
    {
        Text = label, Foreground = Muted, TextWrapping = TextWrapping.Wrap, FontSize = 12,
        Margin = new Thickness(0, 4, 0, 10), LineHeight = 20
    });
    private void Row(string label, Control control, Panel? parent = null)
    {
        bool stacked = parent is UniformGrid;
        var row = new DockPanel { Margin = stacked ? new Thickness(5, 0, 5, 7) : new Thickness(0, 5, 0, 5) };
        var caption = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, Foreground = Muted };
        if (stacked)
        {
            DockPanel.SetDock(caption, Dock.Top);
            caption.Margin = new Thickness(0, 0, 0, 4);
        }
        else caption.Width = 81;
        row.Children.Add(caption);
        row.Children.Add(control);
        (parent ?? Properties).Children.Add(row);
        System.Windows.Automation.AutomationProperties.SetName(control, label);
    }
    private void Field(string label, string initial, Func<string, Document?> edit, Panel? parent = null)
    {
        var input = new TextBox { Text = initial };
        input.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) input.Text = initial;
            if (e.Key is Key.Enter or Key.Escape) { e.Handled = true; CanvasView.Focus(); }
        };
        input.LostKeyboardFocus += (_, _) =>
        {
            if (switching || initial == input.Text) return;
            var next = Encoding.UTF8.GetByteCount(input.Text) <= 4096 ? edit(input.Text) : null;
            if (next == null)
            {
                input.Text = initial;
                Status.Text = $"「{label}」输入无效，已恢复原值。请检查范围、长度或颜色格式。";
                return;
            }
            initial = input.Text;
            Commit(next, false);
        };
        Row(label, input, parent);
    }
    private void Number(string label, int value, Func<int, Document> edit, int max = 65536) =>
        Field(label, value.ToString(), s => int.TryParse(s, out int n) && n >= 0 && n <= max ? edit(n) : null);

    private void StageFields()
    {
        var stage = Doc.Stage!;
        Heading("上沿动效 · v2-pre");
        Note($"上沿高度 {stage.Height}。画布显示静态回退图，实时联动需 v2-pre 宿主。重新导入可替换整份动效。");
        foreach (var (index, op) in stage.Operations.Index())
        {
            if (op.Name == "wake")
            {
                Heading($"{index + 1}  输入词块涟漪", 8);
                Note("相对正在输入的主词块底边中点偏移。正数向右、向下。");
                var grid = new UniformGrid { Columns = 2, Margin = new Thickness(-5, 0, -5, 0) };
                Properties.Children.Add(grid);
                string[] labels = ["横向偏移", "纵向偏移", "最大宽度 (%)", "高度 (px)", "时长 (ms)", "粒子数", "颜色 A", "颜色 B"];
                foreach (var (argIndex, caption) in labels.Index())
                {
                    bool color = argIndex >= 6;
                    var initial = color ? $"#{op.Args[argIndex]:X6}" : op.Args[argIndex].ToString();
                    Field(caption, initial, input =>
                    {
                        int value;
                        if (color)
                        {
                            if (input.Length != 7 || input[0] != '#' || !int.TryParse(input.AsSpan(1),
                                    NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out value)) return null;
                        }
                        else if (!int.TryParse(input, out value)) return null;
                        return ChangeParameter(argIndex, value);
                    }, grid);
                }
                Note("偏移 −512 至 512，宽度为词块的 10% 至 300%，高度 1 至 64。时长 100 至 3000 毫秒，粒子 1 至 96 个，颜色使用 #RRGGBB。");
                continue;
            }
            var (name, label, arg, range) = op.Name switch
            {
                "image" => ("图像", "纵向偏移", 3, "-512 至 512"),
                "blink" => ("间歇显示", "周期 (ms)", 6, $"{op.Args[7]} 至 60000"),
                "gather" => ("粒子聚合", "触发键数", 6, "1 至 128"),
                "pulse" => ("键入脉冲", "时长 (ms)", 3, "50 至 60000"),
                "halo" => ("常驻光晕", "半径", 2,
                    "半径 1 至 128 个逻辑像素。连打时逐渐增亮，停键后在 50 至 60000 毫秒内回落。亮度按百分比填写，基础亮度至少为 1，须低于上限。上限最高为 100。"),
                "meter" when op.Args is [_, _, _, _, _, _, 1] => ("行间进度指示", "点亮步数", 4,
                    "1 至 128。跟随编码行和主词块之间的空隙，间距为零时隐藏。"),
                "meter" => ("进度指示", "点亮步数", 4, "1 至 128"),
                "wave" when op.Args.Length == 8 => ("波形与音符", "波幅", 3,
                    "波幅、音符上限和每音键数均为 1 至 128，音符高度为 4 至 32 个逻辑像素。每累计指定键数，粒子便聚合成一个音符。"),
                "wave" => ("波形", "波幅", 3, "1 至 128"),
                "emit" => ("上升粒子", "每秒数量", 3, $"0 至 {Math.Min(op.Args[5], 20)}"),
                "sparkle" => ("闪光", "粒子数", 4, "1 至 1024，全局最多 2048"),
                "ripple" => ("水波", "粒子数", 4, "1 至 1024，全局最多 2048"),
                _ => throw new InvalidDataException("未知上沿动效。")
            };
            Heading($"{index + 1}  {name}" + (op.Layer > 0 ? $" · 图层 {op.Layer}" : ""), 8);
            ParameterField(label, arg);
            if (op.Name == "halo")
            {
                ParameterField("回落时长", 3);
                ParameterField("基础亮度", 4);
                ParameterField("亮度上限", 5);
            }
            else if (op.Name == "wave" && op.Args.Length == 8)
            {
                ParameterField("音符上限", 5);
                ParameterField("音符高度", 6);
                ParameterField("每音键数", 7);
            }
            Note(range);

            void ParameterField(string caption, int parameter) =>
                Field(caption, op.Args[parameter].ToString(), input =>
                    int.TryParse(input, out var value) ? ChangeParameter(parameter, value) : null);

            Document? ChangeParameter(int parameter, int value)
            {
                try { return Doc with { Stage = Doc.Stage!.WithValue(index, parameter, value) }; }
                catch (InvalidDataException) { return null; }
            }
        }
    }

    private void Choice(string label, string current, (string Key, string Name)[] options, Func<string, Document?> edit,
                        Panel? parent = null)
    {
        var box = new ComboBox { ItemsSource = options.Select(x => x.Name), Padding = new Thickness(7, 5, 7, 5),
                                 SelectedIndex = Array.FindIndex(options, x => x.Key == current) };
        box.SelectionChanged += (_, _) =>
        {
            if (switching || box.SelectedIndex < 0 || options[box.SelectedIndex].Key == current) return;
            var next = edit(options[box.SelectedIndex].Key);
            if (next != null) Commit(next);
            else box.SelectedIndex = Array.FindIndex(options, x => x.Key == current);
        };
        Row(label, box, parent);
    }
    private void Actions(params (string Label, Action Command, bool Enabled)[] actions) => Actions(Properties, actions);
    private static void Actions(Panel parent, params (string Label, Action Command, bool Enabled)[] actions)
    {
        bool compact = parent is UniformGrid;
        var group = new UniformGrid { Rows = 1, VerticalAlignment = VerticalAlignment.Bottom,
            Margin = compact ? new Thickness(2, 0, 2, 7) : new Thickness(-3, 8, -3, 0) };
        var padding = compact ? new Thickness(3, 5, 3, 5) : new Thickness(3, 7, 3, 7);
        foreach (var (label, run, enabled) in actions)
        {
            var button = new Button { Content = label, Padding = padding, IsEnabled = enabled,
                                      Margin = new Thickness(3, 0, 3, 0) };
            button.Click += (_, _) => run();
            group.Children.Add(button);
        }
        parent.Children.Add(group);
    }

    private void ProjectFields()
    {
        Heading("当前皮肤");
        Field("作品名称", Doc.Title, s => string.IsNullOrWhiteSpace(s) ? null : Doc with { Title = s });
        Heading("基础样式", 19);
        Choice("外观", Doc.Style.Appearance, [("dark", "深色"), ("light", "浅色")],
            s => Doc with { Style = Doc.Style with { Appearance = s } });
        Field("内容边距", Doc.Style.Edge.ToString(), s => int.TryParse(s, out int n) && n is >= 2 and <= 30 ? Doc with { Style = Doc.Style with { Edge = n } } : null);
        Field("词块边距", Doc.Style.ChipPadding.ToString(), s => int.TryParse(s, out int n) && n is >= 2 and <= 24 ? Doc with { Style = Doc.Style with { ChipPadding = n } } : null);
        Heading("主题色", 19);
        ThemeColors();
    }

    private void FrameFields()
    {
        var f = Doc.Frame!;
        Heading("框体与留白");
        if (f.Slice != null)
            SliceFields(f.Asset, () => Doc.Frame!.Slice!, v => Doc with { Frame = Doc.Frame! with { Slice = v } });
        else
        {
            var size = Native.SampleSize(f.Corner, f.Recipe);
            Note($"{CornerDialog.SideName(f.Recipe.Side)}取样   {f.Corner[2]} × {f.Corner[3]} px\n九宫格   {size.Width} × {size.Height} px");
        }
        Choice("包围范围", f.Layout, [("classic", "全部内容"), ("layered", "仅主词块")],
            s => Doc with { Frame = Doc.Frame! with { Layout = s } });
        Number("最小宽度", f.MinWidth, n => Doc with { Frame = Doc.Frame! with { MinWidth = n } }, 2048);
        Number("最小高度", f.Height, n => Doc with { Frame = Doc.Frame! with { Height = n } }, 2048);
        Note("先留出四边，再补足最小高度。填 0 时自动适应内容。竖排列表始终包住全部候选，内容过高时会撑高框体。");
        Actions(("调整字体与正文位置", () => SelectItem(TextStyle), true));
        Heading("手动留白下限", 10);
        Note("开启图层避让时取较大值。画布下方显示实际四边留白。");
        string[] names = ["左侧", "上方", "右侧", "下方"];
        for (int i = 0; i < 4; i++)
        {
            int side = i;
            Number(names[i], f.Padding[i], n =>
            {
                int[] padding = [..Doc.Frame!.Padding];
                padding[side] = n;
                return Doc with { Frame = Doc.Frame with { Padding = padding } };
            }, 256);
        }
        Actions(("重新取样", () => TryFile(() => SampleCorner(Doc.Assets[f.Asset], f.Corner)), true),
                ("移除框体", DeleteSelection, true));
    }

    private void LayerFields(int i)
    {
        LayerData Layer() => Doc.Layers[i];
        Document Change(LayerData layer) => Artwork.Replace(Doc, i, layer);
        var image = CanvasView.Original(Doc, Layer().Asset);
        Heading(LayerName(i));
        Note($"原图   {image.PixelWidth} × {image.PixelHeight} px    ·    {Layer().Angle:0.#}°    ·    {Layer().Scale:P0}");
        Choice("位置", Layer().Plane, [("foreground", "前景"), ("background", "背景")], s => Change(Layer() with { Plane = s }));
        Document? Anchor(string side, string align)
        {
            var next = CanvasView.Reanchor(i, side, align);
            if (Math.Abs(next.X) <= 512 && Math.Abs(next.Y) <= 512)
            {
                if (!Clearance.Supports(next, next.Avoid))
                {
                    var padding = CanvasView.Insets.Select(n => Math.Min(256, n)).ToArray();
                    var changed = Change(next with { Avoid = "none" });
                    return changed.Frame == null ? changed : changed with { Frame = changed.Frame with { Padding = padding } };
                }
                return Change(next);
            }
            Status.Text = "新锚点距离超过 512，请选择更近的边。";
            return null;
        }
        Choice("锚定边", Layer().Side, [("left", "左侧"), ("right", "右侧"), ("top", "上方"), ("bottom", "下方")],
            side => Anchor(side, Layer().Align));
        bool vertical = Layer().Side is "left" or "right";
        (string Key, string Name)[] modes = [("start", vertical ? "起点 · 上沿" : "起点 · 左沿"),
            ("center", "居中"), ("end", vertical ? "终点 · 下沿" : "终点 · 右沿")];
        if (!vertical) modes = [..modes, ("repeat", "固定间距重复"), ("space-between", "均匀分布"), ("stretch", "横向拉伸")];
        Choice("对齐", Layer().Align, modes, align => Anchor(Layer().Side, align));
        if (Layer().Align == "repeat")
        {
            Field("间距", Layer().Spacing.ToString(), s => int.TryParse(s, out int n) && n is >= 4 and <= 2048
                ? Change(Layer() with { Spacing = n }) : null);
            Note("相邻图案起点相距 4 到 2048 像素。框体比图案窄时隐藏，最多重复 128 次。");
        }
        if (Layer().Align == "space-between")
        {
            Field("最多个数", Layer().Count.ToString(), s => int.TryParse(s, out int n) && n is >= 2 and <= 64
                ? Change(Layer() with { Count = n }) : null);
            Note("可填 2 到 64。宽度不足时自动减少，只放一张时居中。");
        }
        if (Layer().Align == "stretch") Note("图案随框体宽度拉伸，缩放可调整高度。");
        var choices = new (string Key, string Name)[] { ("none", "关闭"), ("left", "左侧"), ("top", "上方"), ("right", "右侧"), ("bottom", "下方") };
        Choice("自动避让", Layer().Avoid, choices.Where(o => Clearance.Supports(Layer(), o.Key) || o.Key == Layer().Avoid).ToArray(),
            side => Change(Layer() with { Avoid = side }));
        Note(Clearance.Supports(Layer(), Layer().Avoid)
            ? "沿固定锚边为正文留出 2 像素。改到不相邻的锚边时，转为手动留白。"
            : "当前锚点无法固定这条边的距离，使用四边留白。请重选避让方向。");
        Actions(("就近贴角", () =>
        {
            var (side, align) = CanvasView.NearestCorner(i);
            if (Anchor(side, align) is { } next) Commit(next);
        }, Doc.Frame != null));
        Note("切换为平铺或拉伸时从框体左沿开始。切到竖排候选，可检查装饰是否挡住序号和文字。");
        void Offset(string label, double value, Func<double, LayerData> edit, bool opacity = false) =>
            Field(label, value.ToString("0.###", CultureInfo.InvariantCulture), s =>
                double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double n) &&
                (opacity ? n >= 0 && n <= 100 : Math.Abs(n) <= 65536) ? Change(edit(n)) : null);
        Offset("水平偏移", Layer().X, n => Layer() with { X = n });
        Offset("垂直偏移", Layer().Y, n => Layer() with { Y = n });
        Offset("不透明度 %", Layer().Opacity * 100, n => Layer() with { Opacity = n / 100 }, true);
        Heading("图层顺序", 20);
        Note("列表靠上的装饰后绘制。前景位于框体上方，文字始终在最上方。");
        var plane = Enumerable.Range(0, Doc.Layers.Length).Where(k => Doc.Layers[k].Plane == Layer().Plane).ToList();
        int pos = plane.IndexOf(i);
        void Move(int delta)
        {
            int to = plane[pos + delta];
            LayerData[] copy = [..Doc.Layers];
            (copy[to], copy[i]) = (copy[i], copy[to]);
            selection = to;
            Commit(Doc with { Layers = copy });
        }
        void Duplicate()
        {
            var layer = Layer() with { Id = Guid.NewGuid().ToString("N"), X = Math.Min(65536, Layer().X + 8) };
            selection = Doc.Layers.Length;
            Commit(Doc with { Layers = [..Doc.Layers, layer] });
        }
        Actions(("上移", () => Move(1), pos < plane.Count - 1), ("下移", () => Move(-1), pos > 0));
        Actions((Layer().Mirrored ? "恢复水平镜像" : "水平镜像", () => Commit(Artwork.Flip(Doc, i)), true));
        Actions(("复制", Duplicate, Doc.Layers.Length < 256), ("删除", DeleteSelection, true));
    }
}
