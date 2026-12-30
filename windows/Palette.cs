using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace NovaStudio;

public partial class Editor
{
    internal static readonly (string Key, string Label, int Index)[] ColorFields =
    [
        ("focus", "选中底色", 4), ("focus_text", "选中文字", 12), ("card", "底色", 7), ("text", "正文", 9),
        ("alt_fill", "备选底色", 5), ("alt_hover", "备选悬停", 6), ("chip_text", "词块文字", 13), ("dim", "次要文字", 10),
        ("preedit", "编码行", 14), ("divider", "分割线", 15), ("blue", "普通词块", 0), ("purple", "校正词块", 2),
        ("orange", "不确定词块", 1), ("green", "手选词块", 3), ("share", "共享", 11), ("branch", "分支", 8),
        ("connector", "分词连线", 16), ("chip_border", "词块描边", 17), ("card_border", "底板描边", 18)
    ];

    private void ThemeColors()
    {
        Note("点击色样调色或吸取屏幕颜色。支持 #RRGGBB、#RRGGBBAA，清空恢复自动。");
        var grid = new UniformGrid { Columns = 2, Margin = new Thickness(-4, 0, -4, 0) };
        Properties.Children.Add(grid);
        Action? paintAll = null;
        var defaults = Artwork.Blank().Style.Colors;
        foreach (var (key, label, index) in ColorFields)
        {
            string initial = Doc.Style.Colors.GetValueOrDefault(key, "");
            var cell = new StackPanel { Margin = new Thickness(4, 0, 4, 12) };
            grid.Children.Add(cell);
            cell.Children.Add(new TextBlock { Text = label, Foreground = Muted, Margin = new Thickness(0, 0, 0, 4) });
            var input = new TextBox { Text = initial, Padding = new Thickness(4), FontFamily = new FontFamily("Consolas"),
                FontSize = 13, HorizontalContentAlignment = HorizontalAlignment.Center };
            var patch = new Border { Height = 36, IsHitTestVisible = false };
            var button = new Button { Content = patch, Padding = new Thickness(0), HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Margin = new Thickness(0, 3, 0, 0), Background = ColorPanel.Checker() };
            AutomationProperties.SetName(input, label + "色码");
            AutomationProperties.SetName(button, "调整" + label);
            cell.Children.Add(input);
            cell.Children.Add(button);
            string Actual()
            {
                if (initial != "") return initial;
                if (CanvasView.Official?.Colors is { } colors && index < colors.Length)
                {
                    var c = colors[index];
                    return ColorPanel.Hex(Color.FromArgb((byte)c[3], (byte)c[0], (byte)c[1], (byte)c[2]));
                }
                string fallback = key switch { "preedit" => "text", "divider" or "card_border" => "branch", "connector" or "chip_border" => "blue", _ => key };
                return Doc.Style.Colors.GetValueOrDefault(fallback, defaults[fallback]);
            }
            void Paint()
            {
                var color = ColorPanel.Parse(Actual());
                button.ToolTip = label + "  " + Actual();
                patch.Background = new SolidColorBrush(color);
                patch.Child = initial == "" ? new TextBlock { Text = "自动", FontSize = 12, Background = Brushes.White,
                    Foreground = Muted, Padding = new Thickness(5, 1, 5, 1), HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center } : null;
            }
            Document Change(string code)
            {
                var colors = new Dictionary<string, string>(Doc.Style.Colors);
                if (code == "") colors.Remove(key); else colors[key] = code;
                return Doc with { Style = Doc.Style with { Colors = colors } };
            }
            void Apply(string code)
            {
                input.Text = code;
                if (initial == code) return;
                var next = Change(code);
                if (next.Style.Colors.Count > 64) { input.Text = initial; Status.Text = "最多保留 64 个颜色。"; return; }
                initial = code;
                Commit(next, false);
                paintAll?.Invoke();
            }
            paintAll += Paint;
            Paint();
            input.KeyDown += (_, e) =>
            {
                if (e.Key == Key.Escape) input.Text = initial;
                if (e.Key is Key.Enter or Key.Escape) { e.Handled = true; CanvasView.Focus(); }
            };
            input.LostKeyboardFocus += (_, _) =>
            {
                if (switching || initial == input.Text) return;
                string code = input.Text.Trim().ToUpperInvariant();
                if (code != "" && !Regex.IsMatch(code, @"\A#[A-F0-9]{6}([A-F0-9]{2})?\z"))
                {
                    input.Text = initial;
                    Status.Text = "颜色格式有误，请输入 #RRGGBB 或 #RRGGBBAA。";
                    return;
                }
                Apply(code);
            };
            button.Click += (_, _) =>
            {
                var dialog = new ColorPanel(label, Actual(), c => CanvasView.Set(Change(c), selection, scene, ClipTest.IsChecked == true)) { Owner = this };
                if (dialog.ShowDialog() == true) Apply(dialog.Value);
                RenderPreview();
            };
        }
    }
}

internal sealed class ColorPanel : PackageDialog
{
    private static readonly List<string> recent = [];
    internal string Value { get; private set; }
    internal static Color Parse(string s) => (Color)ColorConverter.ConvertFromString(s.Length == 9 ? "#" + s[7..] + s[1..7] : s);
    internal static string Hex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}" + (c.A == 255 ? "" : $"{c.A:X2}");
    internal static Brush Checker()
    {
        var group = new DrawingGroup();
        using (var dc = group.Open())
        {
            dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, 12, 12));
            dc.DrawRectangle(Brushes.LightGray, null, new Rect(0, 0, 6, 6));
            dc.DrawRectangle(Brushes.LightGray, null, new Rect(6, 6, 6, 6));
        }
        return new DrawingBrush(group) { TileMode = TileMode.Tile, ViewportUnits = BrushMappingMode.Absolute, Viewport = new Rect(0, 0, 12, 12) };
    }

    private readonly Slider[] channels = new Slider[4];
    private bool updating;
    private readonly Action repaint;
    internal ColorPanel(string label, string initial, Action<string> preview) : base("调整" + label)
    {
        Width = Math.Min(392, Width);
        Value = initial;
        var patch = new Border { Height = 52 };
        Body.Children.Add(new Border { Background = Checker(), Child = patch });
        var code = Note(initial, true);
        void Update()
        {
            if (updating) return;
            var c = channels.Select(s => (byte)s.Value).ToArray();
            var color = Color.FromArgb(c[3], c[0], c[1], c[2]);
            patch.Background = new SolidColorBrush(color);
            code.Text = Value = Hex(color);
            preview(Value);
        }
        void Swatches(IEnumerable<string> colors)
        {
            var row = new UniformGrid { Columns = 8, Margin = new Thickness(-2, 0, -2, 10) };
            foreach (var hex in colors)
            {
                var color = Parse(hex);
                var button = new Button { Background = new SolidColorBrush(color), Margin = new Thickness(2), Height = 31,
                    BorderBrush = Brushes.LightGray, ToolTip = hex };
                AutomationProperties.SetName(button, hex);
                button.Click += (_, _) => Set(color);
                row.Children.Add(button);
            }
            Body.Children.Add(row);
        }
        Swatches(["#BD3106", "#D9700E", "#E9A00E", "#EEBE04", "#5B7314", "#C3D6CE", "#89A6BB", "#454B87",
            "#15263D", "#006960", "#47D7C1", "#FFCE54", "#FFE5A6", "#FFF8E5", "#FFFFFF", "#000000"]);
        if (recent.Count > 0) { Note("最近使用", true); Swatches(recent); }
        for (int i = 0; i < 4; i++)
        {
            var row = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
            string name = new[] { "红", "绿", "蓝", "透明度" }[i];
            row.Children.Add(new TextBlock { Text = name, Width = 54 });
            var slider = channels[i] = new Slider { Maximum = 255, IsSnapToTickEnabled = true, TickFrequency = 1, IsMoveToPointEnabled = true };
            AutomationProperties.SetName(slider, name);
            slider.ValueChanged += (_, _) => Update();
            row.Children.Add(slider);
            Body.Children.Add(row);
        }
        repaint = Update;
        Set(Parse(initial));
        var hint = Note("屏幕取色时，左键拾取，Esc 取消。");
        var pick = ActionButton("屏幕取色");
        pick.Click += (_, _) =>
        {
            if (Mouse.Capture(this, CaptureMode.Element)) Cursor = Cursors.Cross;
            else hint.Text = "无法启动取色，请稍后再试。";
        };
        LostMouseCapture += (_, _) => Cursor = null;
        var cancel = ActionButton("取消");
        cancel.IsCancel = true;
        var ok = ActionButton("确定", true);
        ok.IsDefault = true;
        ok.Click += (_, _) =>
        {
            recent.Remove(Value);
            recent.Insert(0, Value);
            if (recent.Count > 8) recent.RemoveAt(8);
            DialogResult = true;
        };
        Actions.Children.Add(pick);
        Actions.Children.Add(cancel);
        Actions.Children.Add(ok);
    }

    private void Set(Color color)
    {
        updating = true;
        channels[0].Value = color.R;
        channels[1].Value = color.G;
        channels[2].Value = color.B;
        channels[3].Value = color.A;
        updating = false;
        repaint();
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (IsMouseCaptured && e.Key == Key.Escape) { e.Handled = true; ReleaseMouseCapture(); }
        else base.OnPreviewKeyDown(e);
    }

    protected override void OnPreviewMouseDown(MouseButtonEventArgs e)
    {
        if (!IsMouseCaptured) { base.OnPreviewMouseDown(e); return; }
        e.Handled = true;
        ReleaseMouseCapture();
        if (e.ChangedButton != MouseButton.Left || !GetPhysicalCursorPos(out var p)) return;
        var dc = GetDC(0);
        if (dc == 0) return;
        try
        {
            uint rgb = GetPixel(dc, p.X, p.Y);
            if (rgb != uint.MaxValue) Set(Color.FromArgb((byte)channels[3].Value, (byte)rgb, (byte)(rgb >> 8), (byte)(rgb >> 16)));
        }
        finally { ReleaseDC(0, dc); }
    }

    [StructLayout(LayoutKind.Sequential)] private struct PointI { public int X, Y; }
    [DllImport("user32.dll")] private static extern bool GetPhysicalCursorPos(out PointI p);
    [DllImport("user32.dll")] private static extern nint GetDC(nint window);
    [DllImport("user32.dll")] private static extern int ReleaseDC(nint window, nint dc);
    [DllImport("gdi32.dll")] private static extern uint GetPixel(nint dc, int x, int y);
}
