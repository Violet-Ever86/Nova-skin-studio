using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace NovaStudio;

public partial class Editor
{
    private void ReviewPreview(object sender, RoutedEventArgs e)
    {
        CanvasView.Focus();
        new PreviewReview(Doc) { Owner = this }.ShowDialog();
    }
}

internal partial class PreviewReview : Window
{
    private readonly Document original;
    private readonly List<(int Scene, Preview View, TextBlock Caption)> cells = [];
    internal IEnumerable<Preview> Samples => cells.Select(c => c.View);

    internal PreviewReview(Document doc)
    {
        InitializeComponent();
        original = doc;
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        WorkTitle.Text = doc.Title + "  ·  预览检查";
        if (doc.Stage != null) WorkTitle.Text += "  ·  上沿为静态预览，联动需 v2-pre 宿主";
        WithArt.IsEnabled = doc.HasImages;
        WithArt.IsChecked = doc.HasImages;
        WithFront.IsChecked = doc.Layers.Any(l => l.Plane == "foreground");
        WithFX.IsEnabled = doc.HasPlayback;
        WithFX.IsChecked = doc.HasPlayback;
        AddCell("短句收起", 13);
        AddCell(doc.Style.Panel.Mode == "input_box" ? "混合输入" : "预测列", doc.Style.Panel.Mode == "input_box" ? 10 : 7);
        AddCell("向下展开", 9);
        AddCell("向上展开", 12);
        AddCell("长句折行", 6);
        AddCell("单字选中", 11);
        RefreshSamples();
    }

    private void AddCell(string name, int scene)
    {
        var view = new Preview { Playing = false, IsHitTestVisible = false, Compact = true };
        var caption = new TextBlock { Foreground = new SolidColorBrush(Color.FromRgb(80, 104, 124)),
            FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
        var heading = new DockPanel { Margin = new Thickness(12, 8, 12, 0) };
        DockPanel.SetDock(caption, Dock.Right);
        heading.Children.Add(caption);
        heading.Children.Add(new TextBlock { Text = name, FontWeight = FontWeights.SemiBold, FontSize = 14 });
        DockPanel.SetDock(heading, Dock.Top);
        var stack = new DockPanel();
        stack.Children.Add(heading);
        stack.Children.Add(new Border { Background = (Brush)Resources["GridPaper"], Child = view, Height = 165 });
        Cards.Children.Add(new Border { CornerRadius = new CornerRadius(8), Background = Brushes.White,
            Margin = new Thickness(4), Child = stack });
        cells.Add((scene, view, caption));
    }

    private void ResizeCells(object sender, RoutedEventArgs e)
    {
        bool large = Magnify.IsChecked == true;
        Cards.Columns = large ? 1 : 2;
        foreach (var view in Samples) ((Border)view.Parent).Height = large ? 360 : 165;
    }

    private void ChangeLayers(object sender, RoutedEventArgs e) => RefreshSamples();
    private void ReturnToEditor(object sender, RoutedEventArgs e) => Close();

    internal void RefreshSamples()
    {
        // The review never commits a document or touches its undo history.
        bool art = WithArt.IsChecked == true;
        WithFront.IsEnabled = art && original.Layers.Any(l => l.Plane == "foreground");
        var model = original;
        if (!art) model = model with { Frame = null, Frameless = null, Layers = [], Components = [] };
        else if (WithFront.IsChecked != true)
            model = model with { Layers = original.Layers.Where(l => l.Plane != "foreground").ToArray() };
        if (WithFX.IsChecked != true) model = model with { Motion = null, FocusDecoration = null, Stage = null };

        var messages = new List<string>();
        var warnings = new HashSet<string>();
        foreach (var (scene, view, caption) in cells)
        {
            view.Set(model, -2, scene, false);
            bool overlap = view.ForegroundCoversText();
            if (overlap) warnings.Add("前景可能遮字");
            if (view.PredictionCrossesFrame) warnings.Add("备选跨框");
            string flag = overlap ? "前景可能遮字" : view.PredictionCrossesFrame ? "备选跨框" : "";
            caption.Text = $"{flag}    {view.Frame.Width:0} × {view.Frame.Height:0}";
            caption.Foreground = new SolidColorBrush(flag.Length == 0 ?
                Color.FromRgb(80, 104, 124) : Color.FromRgb(163, 65, 12));
        }
        if (Samples.Any(v => v.Official == null))
            messages.Add("当前使用模拟排版，无法完整检查配色、单字标记和遮挡。");
        else
        {
            var detail = Samples.First().Official!.ThemeAdvice.Trim();
            if (detail.Length > 0) messages.Add(detail);
        }
        if (warnings.Contains("前景可能遮字")) messages.Add("有前景像素覆盖文字，请关闭前景装饰对照，必要时移动装饰。");
        if (warnings.Contains("备选跨框")) messages.Add("部分备选跨越主框边缘，请检查包围范围和留白。");
        ReviewTitle.Text = messages.Count == 0 ? "未发现明显的配色或前景遮字问题" : "请检查下列位置";
        ReviewTitle.Foreground = new SolidColorBrush(messages.Count == 0 ? Color.FromRgb(0, 104, 95) : Color.FromRgb(163, 65, 12));
        messages.Add("配色由 Nova 内核按主题色检查。前景只检查当前六幅样图，贴图和动态背景的实际对比度请在画布上确认。");
        Advice.Text = string.Join("\n", messages);
    }
}

internal sealed partial class Preview
{
    internal bool Compact { get; init; }

    internal bool ForegroundCoversText()
    {
        if (!doc.UsesSkinV2 || display is not { } view ||
            !doc.Layers.Any(l => l.Plane == "foreground" && VisibleLayer(l))) return false;
        // Sample alpha at actual glyphs. Transparent holes and whitespace in
        // lettering should not report a collision with the whole layer box.
        double scale = Math.Min(1, Math.Min(1024 / content.Width, 512 / content.Height));
        int w = Math.Max(1, (int)Math.Ceiling(content.Width * scale));
        int h = Math.Max(1, (int)Math.Ceiling(content.Height * scale));
        byte[] Mask(Action<DrawingContext> draw)
        {
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen())
            {
                dc.PushTransform(new ScaleTransform(scale, scale));
                draw(dc);
                dc.Pop();
            }
            var bitmap = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(visual);
            var pixels = new byte[w * h * 4];
            bitmap.CopyPixels(pixels, w * 4, 0);
            return pixels;
        }
        var art = Mask(dc => DrawLayers(dc, "foreground"));
        var letters = Mask(dc =>
        {
            foreach (var run in view.Runs)
            {
                var text = FormatRun(run.Text, run.Font, run.Size, Brushes.White);
                dc.DrawText(text, new Point(run.X, run.Baseline - text.Baseline));
            }
        });
        for (int i = 3; i < art.Length; i += 4)
            if (art[i] >= 100 && letters[i] >= 100) return true;
        return false;
    }
}
