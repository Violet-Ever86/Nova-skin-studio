using System;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace NovaStudio;

internal sealed class CornerDialog : Window
{
    private static readonly Brush Accent = new SolidColorBrush(Color.FromRgb(0x08, 0x7B, 0x72));
    private static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(0x54, 0x68, 0x7D));
    private readonly int[] full;
    private readonly TextBox[] fields = new TextBox[4];
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap };
    private readonly Button confirm = new() { Content = "使用选区", IsDefault = true, MinWidth = 100 };
    private readonly SampleView original;
    private readonly SampleView preview;
    private bool updating;

    internal int[] Selection { get; private set; } = [];

    internal CornerDialog(BitmapSource source, int[]? initial = null)
    {
        full = [0, 0, source.PixelWidth, source.PixelHeight];
        original = new SampleView(source, SetFields) { Cursor = Cursors.Cross };
        preview = new SampleView(source) { Height = 145 };
        RenderOptions.SetBitmapScalingMode(original, BitmapScalingMode.NearestNeighbor);
        RenderOptions.SetBitmapScalingMode(preview, BitmapScalingMode.NearestNeighbor);
        RenderOptions.SetEdgeMode(preview, EdgeMode.Aliased);
        Title = "建框取样";
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        Width = Math.Min(860, SystemParameters.WorkArea.Width);
        Height = Math.Min(570, SystemParameters.WorkArea.Height);
        MinWidth = Math.Min(560, Width);
        MinHeight = Math.Min(370, Height);
        FontFamily = new FontFamily("Microsoft YaHei UI");
        FontSize = 14;
        Background = new SolidColorBrush(Color.FromRgb(0xF4, 0xF7, 0xFA));
        Foreground = new SolidColorBrush(Color.FromRgb(0x19, 0x2C, 0x41));
        UseLayoutRounding = true;

        var layout = new DockPanel { Margin = new Thickness(20) };
        Content = layout;
        var title = new TextBlock
        {
            Text = $"选取左上角图案     ·     原图 {full[2]} × {full[3]} px",
            FontSize = 18, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 14)
        };
        DockPanel.SetDock(title, Dock.Top);
        layout.Children.Add(title);

        var actions = new DockPanel { Margin = new Thickness(0, 14, 0, 0) };
        DockPanel.SetDock(actions, Dock.Bottom);
        layout.Children.Add(actions);
        var reset = new Button { Content = "重置为整图" };
        reset.Click += (_, _) => SetFields(full);
        var cancel = new Button { Content = "取消", IsCancel = true, MinWidth = 76 };
        confirm.Click += (_, _) => DialogResult = true;
        confirm.Background = confirm.BorderBrush = Accent;
        confirm.Foreground = Brushes.White;
        foreach (var button in new[] { confirm, cancel, reset })
        {
            button.TabIndex = button == reset ? 4 : button == cancel ? 5 : 6;
            button.Padding = new Thickness(12, 6, 12, 6);
            button.Margin = new Thickness(8, 0, 0, 0);
            DockPanel.SetDock(button, Dock.Right);
            actions.Children.Add(button);
        }
        actions.Children.Add(new TextBlock
        {
            Text = "拖动框选，也可输入原图像素值。", Foreground = Muted,
            VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap
        });

        var panel = new StackPanel();
        var controls = Card(new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        controls.Width = 252;
        controls.Margin = new Thickness(16, 0, 0, 0);
        DockPanel.SetDock(controls, Dock.Right);
        layout.Children.Add(controls);
        layout.Children.Add(Card(original));

        var inputs = new UniformGrid { Columns = 2 };
        panel.Children.Add(inputs);
        string[] labels = ["起点 X", "起点 Y", "宽度", "高度"];
        for (int i = 0; i < fields.Length; i++)
        {
            var slot = new StackPanel { Margin = new Thickness(4, 0, 4, 10) };
            slot.Children.Add(new TextBlock { Text = labels[i], Foreground = Muted });
            var field = fields[i] = new TextBox
            {
                Padding = new Thickness(6, 4, 6, 4), Margin = new Thickness(0, 5, 0, 0), TabIndex = i
            };
            AutomationProperties.SetName(field, labels[i]);
            field.TextChanged += (_, _) => ValidateFields();
            int index = i;
            field.PreviewKeyDown += (_, e) => Step(index, e);
            slot.Children.Add(field);
            inputs.Children.Add(slot);
        }
        panel.Children.Add(new TextBlock
        {
            Text = "镜像预览", FontWeight = FontWeights.SemiBold, Margin = new Thickness(4, 6, 4, 6)
        });
        panel.Children.Add(preview);
        status.Margin = new Thickness(4, 8, 4, 0);
        panel.Children.Add(status);
        panel.Children.Add(new TextBlock
        {
            Text = "沿选区末列、末行对称展开，轴上的像素只保留一次。可单独取一行或一列。",
            FontSize = 12, Foreground = Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4, 6, 4, 0)
        });
        SetFields(initial is { Length: 4 } && InBounds(initial) ? initial : full);
        FocusManager.SetFocusedElement(this, fields[0]);
    }

    private static Border Card(UIElement child) => new()
    {
        Child = child, Padding = new Thickness(12), CornerRadius = new CornerRadius(12), Background = Brushes.White
    };

    private bool InBounds(int[] r) => r[0] >= 0 && r[1] >= 0 && r[2] > 0 && r[3] > 0 &&
        r[0] <= full[2] - r[2] && r[1] <= full[3] - r[3];

    private void Step(int index, KeyEventArgs e)
    {
        if (e.Key is not (Key.Up or Key.Down)) return;
        var field = fields[index];
        if (!int.TryParse(field.Text, out int value)) return;
        long next = (long)value + (e.Key == Key.Up ? 1 : -1);
        int min = index < 2 ? 0 : 1;
        field.Text = Math.Clamp(next, min, full[2 + index % 2] - 1 + min).ToString(CultureInfo.InvariantCulture);
        field.SelectAll();
        e.Handled = true;
    }

    private void SetFields(int[] values)
    {
        updating = true;
        for (int i = 0; i < fields.Length; i++)
            fields[i].Text = values[i].ToString(CultureInfo.InvariantCulture);
        updating = false;
        ValidateFields();
    }

    private void ValidateFields()
    {
        if (updating) return;
        var r = new int[4];
        bool parsed = true;
        for (int i = 0; i < fields.Length; i++)
            parsed &= int.TryParse(fields[i].Text, NumberStyles.None, CultureInfo.InvariantCulture, out r[i]);

        bool inside = parsed && InBounds(r);
        long width = 2L * r[2] - 1, height = 2L * r[3] - 1;
        // Same bounds as studio::check_corner and studio::rgba_size.
        bool valid = inside && width <= 8192 && height <= 8192 && width * height <= (16L << 20);
        confirm.IsEnabled = valid;
        status.Foreground = valid ? Accent : Brushes.Firebrick;
        status.Text = !parsed ? "请输入非负整数。"
            : !inside ? "选区须在原图内，宽高至少为 1。"
            : !valid ? $"{width} × {height} px 超出上限。每边最多 8192 px，合计最多 16,777,216 像素。"
            : $"{width} × {height} px";
        original.Select(inside ? r : null);
        preview.Select(valid ? r : null);
        if (valid) Selection = r;
    }

    private sealed class SampleView(BitmapSource source, Action<int[]>? pick = null) : FrameworkElement
    {
        private static readonly Brush Checker = Checkerboard();
        private int[]? region;
        private (int X, int Y) start;

        private static Brush Checkerboard()
        {
            var tile = new DrawingGroup();
            using (var dc = tile.Open())
            {
                var shade = new SolidColorBrush(Color.FromRgb(0xE0, 0xE7, 0xEE));
                dc.DrawRectangle(Brushes.WhiteSmoke, null, new Rect(0, 0, 16, 16));
                dc.DrawRectangle(shade, null, new Rect(0, 0, 8, 8));
                dc.DrawRectangle(shade, null, new Rect(8, 8, 8, 8));
            }
            var brush = new DrawingBrush(tile)
            {
                Viewport = new Rect(0, 0, 16, 16), ViewportUnits = BrushMappingMode.Absolute, TileMode = TileMode.Tile
            };
            brush.Freeze();
            return brush;
        }

        internal void Select(int[]? value)
        {
            region = value;
            InvalidateVisual();
        }

        private Rect Fit(int width, int height)
        {
            double scale = Math.Min(ActualWidth / width, ActualHeight / height);
            // Keep even a single long row or column visible and clickable when scaled down.
            double w = Math.Max(1, width * scale), h = Math.Max(1, height * scale);
            return new Rect((ActualWidth - w) / 2, (ActualHeight - h) / 2, w, h);
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (ActualWidth <= 0 || ActualHeight <= 0) return;
            dc.DrawRectangle(Checker, null, new Rect(RenderSize));
            if (pick == null)
            {
                if (region != null) DrawMirror(dc, region);
                return;
            }
            Rect image = Fit(source.PixelWidth, source.PixelHeight);
            dc.DrawImage(source, image);
            if (region == null) return;
            double sx = image.Width / source.PixelWidth, sy = image.Height / source.PixelHeight;
            var box = new Rect(image.X + region[0] * sx, image.Y + region[1] * sy,
                               region[2] * sx, region[3] * sy);
            var outside = new CombinedGeometry(GeometryCombineMode.Exclude,
                new RectangleGeometry(image), new RectangleGeometry(box));
            dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(108, 0x19, 0x2C, 0x41)), null, outside);
            dc.DrawRectangle(null, new Pen(Brushes.White, 4), box);
            dc.DrawRectangle(null, new Pen(Accent, 2), box);
        }

        private void DrawMirror(DrawingContext dc, int[] r)
        {
            int width = 2 * r[2] - 1, height = 2 * r[3] - 1;
            var frame = Fit(width, height);
            double sx = frame.Width / width, sy = frame.Height / height;
            var brush = new ImageBrush(source)
            {
                Viewbox = new Rect((double)r[0] / source.PixelWidth, (double)r[1] / source.PixelHeight,
                                   (double)r[2] / source.PixelWidth, (double)r[3] / source.PixelHeight)
            };
            var corner = new Rect(frame.X, frame.Y, r[2] * sx, r[3] * sy);
            // Clip the common last row/column out of the reflected copies, including for transparent art.
            for (int y = 0; y <= 1 && y < r[3]; y++)
            for (int x = 0; x <= 1 && x < r[2]; x++)
            {
                dc.PushTransform(new ScaleTransform(1 - x * 2, 1 - y * 2, ActualWidth / 2, ActualHeight / 2));
                dc.PushClip(new RectangleGeometry(new Rect(frame.X, frame.Y, (r[2] - x) * sx, (r[3] - y) * sy)));
                dc.DrawRectangle(brush, null, corner);
                dc.Pop();
                dc.Pop();
            }
        }

        private (int X, int Y) Pixel(Point p)
        {
            var bounds = Fit(source.PixelWidth, source.PixelHeight);
            int x = (int)((p.X - bounds.X) * source.PixelWidth / bounds.Width);
            int y = (int)((p.Y - bounds.Y) * source.PixelHeight / bounds.Height);
            return (Math.Clamp(x, 0, source.PixelWidth - 1), Math.Clamp(y, 0, source.PixelHeight - 1));
        }

        private void Drag(Point point)
        {
            var end = Pixel(point);
            int x = Math.Min(start.X, end.X), y = Math.Min(start.Y, end.Y);
            int w = Math.Abs(end.X - start.X) + 1, h = Math.Abs(end.Y - start.Y) + 1;
            if (region != null && region[0] == x && region[1] == y && region[2] == w && region[3] == h) return;
            pick?.Invoke([x, y, w, h]);
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            var point = e.GetPosition(this);
            if (pick == null || !Fit(source.PixelWidth, source.PixelHeight).Contains(point) || !CaptureMouse()) return;
            start = Pixel(point);
            Drag(point);
            e.Handled = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (IsMouseCaptured && e.LeftButton == MouseButtonState.Pressed) Drag(e.GetPosition(this));
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            if (!IsMouseCaptured) return;
            Drag(e.GetPosition(this));
            ReleaseMouseCapture();
            e.Handled = true;
        }
    }
}
