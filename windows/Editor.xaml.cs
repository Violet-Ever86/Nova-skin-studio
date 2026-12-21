using Microsoft.Win32;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace NovaStudio;

public partial class Editor : Window
{
#if STUDIO_BETA8
    private const string StudioTitle = "星语皮肤工坊 1.0.6.3-beta.8";
#else
    private const string StudioTitle = "星语皮肤工坊";
#endif
    internal Library Works { get; }
    internal Session Work => Works.Selected;
    private Document Doc => Work.Current;
    internal const int TextStyle = -3;
    private const int Project = -2, Frame = -1;
    private int selection, scene = 1;
    private bool switching;
    private static readonly string[] scenarios = ["短输入", "长候选", "多行", "向上展开", "竖排候选", "设置竖排", "长句折行", "预测列", "状态提示"];
    private static readonly Brush Selected = new SolidColorBrush(Color.FromRgb(225, 245, 241));
    private Brush Accent => (Brush)Resources["Accent"];
    private Brush Muted => (Brush)Resources["Muted"];
    private Brush Edge => (Brush)Resources["Edge"];

    internal Editor(Document initial, string? file = null)
    {
        Works = new(new Session(initial, file == null ? null : Path.GetFullPath(file)));
        InitializeComponent();
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        CanvasView.SelectionChanged += SelectItem;
        CanvasView.Edited += next => Commit(next);
        CanvasView.Info += message => { if (message.Length > 0) Hint.Text = message; else ShowHint(); };
        for (int i = 0; i < scenarios.Length; ++i)
        {
            int id = i;
            var button = new Button { Content = scenarios[i], Margin = new Thickness(2, 1, 2, 1),
                                      Padding = new Thickness(9, 7, 9, 7) };
            button.Click += (_, _) => { scene = id; RenderPreview(); };
            Scenes.Children.Add(button);
        }
        SelectItem(initial.Frame != null ? Frame : Project);
    }

    private static void Highlight(Button button, bool active, Brush accent, Brush edge)
    {
        button.Background = active ? Selected : Brushes.White;
        button.Foreground = active ? accent : new SolidColorBrush(Color.FromRgb(35, 58, 79));
        button.BorderBrush = active ? accent : edge;
    }

    private void RenderPreview()
    {
        for (int i = 0; i < Scenes.Children.Count; ++i)
            Highlight((Button)Scenes.Children[i], i == scene, Accent, Edge);
        CanvasView.Set(Doc, selection, scene, ClipTest.IsChecked == true);
        var f = CanvasView.Frame;
        string height = Doc.Frame is { Height: > 0 } frame && f.Height > frame.Height
            ? $"最小高 {frame.Height}，已随内容撑高" : "96 DPI 逻辑尺寸";
        MeasureText.Text = $"{(Doc.Frame == null ? "底色" : "框体")}   {f.Width:0} × {f.Height:0}    ·    {height}";
        if (Doc.Layers.Any(l => l.Avoid != "none") && Doc.Frame != null)
            MeasureText.Text = CanvasView.Insets.Any(n => n > 256)
                ? "避让超过 256，请外移或缩小装饰"
                : $"框体   {f.Width:0} × {f.Height:0}   ·   左上右下 " + string.Join("/", CanvasView.Insets);
        ScenarioLabel.Text = scene switch
        {
            1 => "向下展开 · 拼音在上",
            3 => Doc.Style.Rows.Fixed ? "向上展开 · 拼音固定在上" : "向上展开 · 拼音在下",
            Preview.ListScene => "翻页 · 五项候选",
            Preview.SettingsScene => "设置 · 拼音与三项候选",
            6 => "长句折行 · 多排主词块", 7 => "预测列 · 长备选", 8 => "状态提示 · 文字卡片",
            2 => "多行备选",
            _ => "短输入"
        };
        ScenarioLabel.Text += CanvasView.Official == null ? "  ·  模拟排版" : "  ·  Nova 排版";
        if (CanvasView.PredictionCrossesFrame)
            MeasureText.Text = "备选跨过框线，可将包围范围改为「全部内容」";
    }

    private void ClipChanged(object sender, RoutedEventArgs e) => RenderPreview();
    private void ShowHint() => Hint.Text = selection switch
    {
        TextStyle => "切换候选场景，检查中英文、拼音与边框的距离。",
        Project => "点击图层选择素材，或导入一张静态 PNG。",
        Frame => "拖动上下手柄调整高度，双击恢复自动。",
        _ => "拖动圆箭头旋转，拖动斜箭头缩放。按 Esc 取消。"
    };

    internal void SelectItem(int index)
    {
        selection = index;
        PropertiesScroll.ScrollToTop();
        Refresh();
    }

    private void Refresh(bool rebuild = true)
    {
        if (selection >= Doc.Layers.Length || (selection == Frame && Doc.Frame == null)) selection = Project;
        string state = Work.Dirty ? "有未保存的修改" : Work.FileName == null ? "新皮肤" : $"已保存    ·    修订 {Doc.Revision}";
        WorkName.Text = Doc.Title;
        Title = $"{(Work.Dirty ? "* " : "")}{Doc.Title}  ·  {StudioTitle}";
        Status.Text = (Work.FileName == null ? Doc.Title : Path.GetFileName(Work.FileName)) + "    ·    " + state;
        if (Doc.Origin?.Migration is { } message) Status.Text = message;
        Status.ToolTip = Work.FileName;
        UndoButton.IsEnabled = Work.CanUndo;
        RedoButton.IsEnabled = Work.CanRedo;
        RefreshLibrary();
        RenderPreview();
        if (!rebuild) return;
        Highlight(ProjectButton, selection == Project, Accent, Edge);
        Highlight(TextButton, selection == TextStyle, Accent, Edge);
        LayerItems.Children.Clear();
        void Add(int index, string label, string hash)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            var thumbnail = new Image { Source = CanvasView.Original(Doc, hash), Width = 30, Height = 30, Stretch = Stretch.Uniform };
            RenderOptions.SetBitmapScalingMode(thumbnail, BitmapScalingMode.HighQuality);
            row.Children.Add(thumbnail);
            row.Children.Add(new TextBlock { Text = label, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
            var button = new Button { Content = row, Margin = new Thickness(0, 0, 0, 6), Padding = new Thickness(9, 7, 6, 7),
                                      HorizontalContentAlignment = HorizontalAlignment.Left };
            Highlight(button, selection == index, Accent, Edge);
            button.Click += (_, _) => SelectItem(index);
            LayerItems.Children.Add(button);
        }
        void Plane(string plane, string label)
        {
            for (int i = Doc.Layers.Length - 1; i >= 0; --i)
                if (Doc.Layers[i].Plane == plane) Add(i, $"{LayerName(i)}  ·  {label}", Doc.Layers[i].Asset);
        }
        Plane("foreground", "前景");
        if (Doc.Frame != null) Add(Frame, "九宫格框体", Doc.Frame.Asset);
        Plane("background", "背景");
        if (LayerItems.Children.Count == 0) LayerItems.Children.Add(new TextBlock { Text = "还没有图片图层", Foreground = Muted, Margin = new Thickness(6) });
        ShowHint();
        switching = true;
        try
        {
            Properties.Children.Clear();
            if (selection == Project) ProjectFields();
            else if (selection == TextStyle) TextFields();
            else if (selection == Frame) FrameFields();
            else LayerFields(selection);
        }
        finally { switching = false; }
    }

    private string LayerName(int i) => Doc.Layers[i].Id switch { "lamp" => "灯", "glow" => "光晕", _ => $"装饰 {i + 1}" };
    internal void Commit(Document next, bool rebuild = true)
    {
        Work.Commit(next);
        Refresh(rebuild);
    }

    private void History(bool forward)
    {
        string? id = selection >= 0 ? Doc.Layers[selection].Id : null;
        if (forward) Work.Redo(); else Work.Undo();
        if (id != null) selection = Array.FindIndex(Doc.Layers, l => l.Id == id);
        Refresh();
    }
    private void Undo(object sender, RoutedEventArgs e) => History(false);
    private void Redo(object sender, RoutedEventArgs e) => History(true);
    private void ProjectPanel(object sender, RoutedEventArgs e) => SelectItem(Project);
    private void TextPanel(object sender, RoutedEventArgs e) => SelectItem(TextStyle);

    private bool TryFile(Action action)
    {
        try { action(); return true; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or OverflowException or ArgumentException)
        {
            MessageBox.Show(this, ex.Message, "操作未完成", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
    }

    private const string Filter = "星语皮肤插件 (*.novaplugin)|*.novaplugin";
    private bool Save(bool choose)
    {
        string? path = Work.FileName;
        bool migrate = Doc.Origin?.Migration != null && path != null;
        if (migrate) choose = true;
        if (choose || path == null)
        {
            var dialog = new SaveFileDialog { Filter = Filter, DefaultExt = ".novaplugin", Title = "保存皮肤插件",
                FileName = path == null ? "" : migrate ? Path.GetFileNameWithoutExtension(path) + "-v1.novaplugin" : Path.GetFileName(path) };
            if (dialog.ShowDialog(this) != true) return false;
            path = dialog.FileName;
        }
        return TryFile(() =>
        {
            var previous = Work;
            if (choose) Works.SaveAs(path); else Works.Save(path);
            if (migrate && Work != previous) previous.RevertToSaved();
            Refresh();
        });
    }

    private bool Leave()
    {
        if (!Work.Dirty) return true;
        return MessageBox.Show(this, $"要保存《{Doc.Title}》的修改吗？\n{Work.FileName ?? "新皮肤"}", "未保存的皮肤",
            MessageBoxButton.YesNoCancel, MessageBoxImage.Question) switch
        {
            MessageBoxResult.Yes => Save(false), MessageBoxResult.No => true, _ => false
        };
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        CanvasView.Finish(true);
        CanvasView.Focus();
        foreach (var draft in Works.Dirty)
        {
            if (Work != draft) SwitchWork(() => Works.Select(draft));
            if (Leave()) continue;
            e.Cancel = true;
            break;
        }
        base.OnClosing(e);
    }

    internal void SwitchWork(Action select)
    {
        CanvasView.Finish(true);
        select();
        SelectItem(Doc.Frame == null ? Project : Frame);
    }
    private void NewFile(object sender, RoutedEventArgs e) => SwitchWork(() => Works.New(Artwork.Blank()));
    private void SampleFile(object sender, RoutedEventArgs e) => SwitchWork(() => Works.New(Artwork.Sample()));
    private void OpenFile(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = Filter, Title = "打开皮肤插件" };
        if (dialog.ShowDialog(this) == true) TryFile(() => SwitchWork(() => Works.Open(dialog.FileName)));
    }
    private void SaveFile(object sender, RoutedEventArgs e) => Save(false);
    private void SaveAs(object sender, RoutedEventArgs e) => Save(true);

    private void ExportPlugin(object sender, RoutedEventArgs e)
    {
        // Keep the plugin identity even when undo restores an older snapshot.
        var snapshot = Doc with
        {
            Revision = Work.Saved is { } saved && Work.Dirty ? checked(saved.Revision + 1) : Work.Saved?.Revision ?? Doc.Revision,
            Origin = Work.Saved?.Origin ?? Doc.Origin
        };
        var dialog = new ExportDialog(snapshot) { Owner = this };
        if (dialog.ShowDialog() != true) return;
        var target = new SaveFileDialog { Filter = "Nova 主题插件|*.novaplugin", DefaultExt = ".novaplugin",
            Title = "导出到新文件", OverwritePrompt = false };
        if (target.ShowDialog(this) != true) return;
        if (File.Exists(target.FileName))
        {
            MessageBox.Show(this, "同名文件已存在，请使用新文件名。", "未导出");
            return;
        }
        if (TryFile(() => Native.Export(snapshot, target.FileName, dialog.Images, dialog.CreditSource)))
            Status.Text = $"已导出 {Path.GetFileName(target.FileName)}    ·    当前文件未变";
    }

    private void Import(bool frame)
    {
        var dialog = new OpenFileDialog { Filter = "静态 PNG 图片|*.png", Title = frame ? "选取框体原图" : "添加装饰" };
        if (dialog.ShowDialog(this) != true) return;
        TryFile(() =>
        {
            var bytes = Artwork.ReadPng(dialog.FileName);
            if (frame) SampleCorner(bytes, null);
            else
            {
                var next = Artwork.Import(Doc, bytes);
                selection = next.Layers.Length - 1;
                Commit(next);
                PropertiesScroll.ScrollToTop();
            }
        });
    }
    private void AddFrame(object sender, RoutedEventArgs e) => Import(true);
    private void AddLayer(object sender, RoutedEventArgs e) => Import(false);
    private void SampleCorner(byte[] png, int[]? initial)
    {
        var previous = initial == null ? null : Doc.Frame?.Recipe;
        var dialog = new CornerDialog(png, initial, previous) { Owner = this };
        if (dialog.ShowDialog() != true ||
            (initial != null && initial.SequenceEqual(dialog.Selection) && previous == dialog.Sampling)) return;
        var next = Artwork.Import(Doc, png, dialog.Selection, dialog.Sampling);
        selection = Frame;
        Commit(next);
        PropertiesScroll.ScrollToTop();
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (CanvasView.Dragging)
        {
            if (e.Key == Key.Escape) CanvasView.Finish(true);
            e.Handled = true;
            return;
        }
        if (!Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) return;
        if (e.Key is Key.Z or Key.Y && Keyboard.FocusedElement is TextBox) return;
        if (e.Key is not (Key.N or Key.O or Key.S or Key.Z or Key.Y)) return;
        CanvasView.Focus();
        e.Handled = true;
        switch (e.Key)
        {
            case Key.N: NewFile(this, e); break;
            case Key.O: OpenFile(this, e); break;
            case Key.S: Save(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)); break;
            case Key.Z: History(false); break;
            case Key.Y: History(true); break;
        }
    }
}
