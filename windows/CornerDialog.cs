using System;
using System.Globalization;
using System.IO;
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
    private static readonly string[] Sides = ["上边", "下边", "左边", "右边", "左上角", "右上角", "左下角", "右下角"];
    private readonly byte[] png;
    private readonly int[] full;
    private readonly TextBox[] fields = new TextBox[4];
    private readonly Button[] positions = new Button[8];
    private readonly DockPanel edgeOptions = new() { Margin = new Thickness(4, 8, 4, 2) };
    private readonly TextBox radius = new() { Width = 58, Padding = new Thickness(6, 4, 6, 4), TabIndex = 12 };
    private readonly ComboBox repeat = new() { ItemsSource = new[] { "镜像", "拉伸" }, Padding = new Thickness(7, 4, 7, 4), TabIndex = 13 };
    private readonly TextBlock caption = new() { FontWeight = FontWeights.SemiBold };
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap };
    private readonly Button confirm = new() { Content = "使用选区", IsDefault = true, MinWidth = 100 };
    private readonly SampleView original;
    private readonly Image preview = new() { Stretch = Stretch.Uniform };
    private int side;
    private bool updating;

    internal int[] Selection { get; private set; } = [];
    internal Sampling Sampling { get; private set; } = new();

    internal static string SideName(int id) => Sides[id];

    internal CornerDialog(byte[] png, int[]? initial = null, Sampling? sampling = null)
    {
        sampling ??= new Sampling();
        var source = Native.Pixels(png);
        this.png = png;
        full = [0, 0, source.PixelWidth, source.PixelHeight];
        original = new SampleView(source, SetFields) { Cursor = Cursors.Cross };
        original.LostMouseCapture += (_, _) => ValidateFields();
        RenderOptions.SetBitmapScalingMode(original, BitmapScalingMode.NearestNeighbor);
        RenderOptions.SetBitmapScalingMode(preview, BitmapScalingMode.NearestNeighbor);
        RenderOptions.SetEdgeMode(preview, EdgeMode.Aliased);
        Title = "建框取样";
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        Width = Math.Min(900, SystemParameters.WorkArea.Width);
        Height = Math.Min(670, SystemParameters.WorkArea.Height);
        MinWidth = Math.Min(560, Width);
        MinHeight = Math.Min(370, Height);
        FontFamily = new FontFamily("Microsoft YaHei UI");
        FontSize = 14;
        Background = new SolidColorBrush(Color.FromRgb(0xF4, 0xF7, 0xFA));
        Foreground = new SolidColorBrush(Color.FromRgb(0x19, 0x2C, 0x41));
        UseLayoutRounding = true;

        var layout = new DockPanel { Margin = new Thickness(20) };
        Content = new Border { Background = Background, Child = layout };
        var title = new TextBlock
        {
            Text = $"框体取样     ·     原图 {full[2]} × {full[3]} px",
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
            button.TabIndex = button == reset ? 14 : button == cancel ? 15 : 16;
            button.Padding = new Thickness(12, 6, 12, 6);
            button.Margin = new Thickness(8, 0, 0, 0);
            DockPanel.SetDock(button, Dock.Right);
            actions.Children.Add(button);
        }
        actions.Children.Add(new TextBlock
        {
            Text = "拖动框选，松开后预览。切换位置会保留选区。", Foreground = Muted,
            VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap
        });

        var panel = new StackPanel();
        var controls = Card(new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        controls.Width = 278;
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
            Text = "选区在原图中的位置", FontWeight = FontWeights.SemiBold, Margin = new Thickness(4, 3, 4, 6)
        });
        var grid = new UniformGrid { Columns = 3 };
        panel.Children.Add(grid);
        int tab = 4;
        foreach (int id in new[] { 4, 0, 5, 2, -1, 3, 6, 1, 7 })
        {
            if (id < 0) { grid.Children.Add(new Border()); continue; }
            var button = positions[id] = new Button
            {
                Content = Sides[id], Padding = new Thickness(2, 5, 2, 5), Margin = new Thickness(3, 2, 3, 2),
                TabIndex = tab++
            };
            button.Click += (_, _) => { SelectSide(id); ValidateFields(); };
            grid.Children.Add(button);
        }
        radius.Text = sampling.Radius.ToString(CultureInfo.InvariantCulture);
        radius.ToolTip = "圆角半径为 0 至 256 像素。输入 0 时使用直角。";
        repeat.SelectedIndex = sampling.Mirror ? 0 : 1;
        AutomationProperties.SetName(radius, "圆角半径（像素）");
        AutomationProperties.SetName(repeat, "边段填充方式");
        radius.TextChanged += (_, _) => ValidateFields();
        radius.PreviewKeyDown += (_, e) => Step(radius, 0, 256, e);
        repeat.SelectionChanged += (_, _) => ValidateFields();
        edgeOptions.Children.Add(new TextBlock { Text = "圆角", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 7, 0) });
        edgeOptions.Children.Add(radius);
        edgeOptions.Children.Add(new TextBlock { Text = "px", Foreground = Muted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 12, 0) });
        edgeOptions.Children.Add(repeat);
        panel.Children.Add(edgeOptions);
        caption.Margin = new Thickness(4, 12, 4, 5);
        panel.Children.Add(caption);
        status.Margin = new Thickness(4, 0, 4, 7);
        panel.Children.Add(status);
        panel.Children.Add(new Border { Background = SampleView.Checker, Height = 120, Margin = new Thickness(4, 0, 4, 0), Child = preview });
        SelectSide(sampling.Side is >= 0 and < 8 ? sampling.Side : 4);
        SetFields(initial is { Length: 4 } && InBounds(initial) ? initial : full);
        FocusManager.SetFocusedElement(this, fields[0]);
    }

    private void SelectSide(int id)
    {
        side = id;
        edgeOptions.Visibility = id < 4 ? Visibility.Visible : Visibility.Collapsed;
        for (int i = 0; i < positions.Length; ++i)
        {
            positions[i].Background = i == id ? Accent : Brushes.White;
            positions[i].Foreground = i == id ? Brushes.White : Foreground;
            positions[i].BorderBrush = i == id ? Accent : Brushes.LightGray;
            AutomationProperties.SetItemStatus(positions[i], i == id ? "已选中" : "");
        }
    }

    private static Border Card(UIElement child) => new()
    {
        Child = child, Padding = new Thickness(12), CornerRadius = new CornerRadius(12), Background = Brushes.White
    };

    private bool InBounds(int[] r) => r[0] >= 0 && r[1] >= 0 && r[2] > 0 && r[3] > 0 &&
        r[0] <= full[2] - r[2] && r[1] <= full[3] - r[3];

    private void Step(int index, KeyEventArgs e)
    {
        int min = index < 2 ? 0 : 1;
        Step(fields[index], min, full[2 + index % 2] - 1 + min, e);
    }

    private static void Step(TextBox field, int min, int max, KeyEventArgs e)
    {
        if (e.Key is not (Key.Up or Key.Down)) return;
        if (!int.TryParse(field.Text, out int value)) return;
        long next = (long)value + (e.Key == Key.Up ? 1 : -1);
        field.Text = Math.Clamp(next, min, max).ToString(CultureInfo.InvariantCulture);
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
        original.Select(inside ? r : null);
        bool edge = side < 4, mirror = !edge || repeat.SelectedIndex == 0;
        caption.Text = $"{Sides[side]}  ·  {(mirror ? "镜像" : "拉伸")}预览";
        confirm.IsEnabled = false;
        preview.Source = null;
        status.Foreground = Brushes.Firebrick;
        int rounding = 0;
        if (!parsed) status.Text = "请输入非负整数。";
        else if (!inside) status.Text = "选区须在原图内，宽高至少为 1。";
        else if (edge && (r[2] < 2 || r[3] < 2)) status.Text = "取样边段的宽高至少为 2 像素。";
        else if (edge && (!int.TryParse(radius.Text, NumberStyles.None, CultureInfo.InvariantCulture, out rounding) || rounding > 256))
            status.Text = "圆角半径须为 0 至 256 的整数。";
        else
        {
            var recipe = new Sampling(side, rounding, mirror);
            try
            {
                var size = Native.SampleSize(r, recipe);
                status.Text = $"{size.Width} × {size.Height} px";
                status.Foreground = Accent;
                // Only the size is needed while dragging. LostMouseCapture rebuilds the image once.
                if (original.IsMouseCaptured) return;
                preview.Source = Native.Sample(png, r, recipe);
                Selection = r;
                Sampling = recipe;
                confirm.IsEnabled = true;
            }
            catch (InvalidDataException ex)
            {
                status.Foreground = Brushes.Firebrick;
                status.Text = ex.Message;
            }
        }
    }

    private sealed class SampleView(BitmapSource source, Action<int[]> pick) : FrameworkElement
    {
        internal static readonly Brush Checker = Checkerboard();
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
            pick([x, y, w, h]);
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            var point = e.GetPosition(this);
            if (!Fit(source.PixelWidth, source.PixelHeight).Contains(point) || !CaptureMouse()) return;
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
