using Microsoft.Win32;
using System.Reflection;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace NovaStudio;

public partial class Editor : Window
{
    internal static string TitleForVersion(string version) =>
        $"星语皮肤工坊 · {(version.Contains('-') ? "实验版" : "正式版")} {version}";
    private static readonly string StudioTitle = TitleForVersion(NovaVersion);
    internal static string NovaCore => NovaVersion.Split('-')[0];
    internal static string NovaVersion =>
        typeof(Editor).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;
    internal Library Works { get; }
    internal Session Work => Works.Selected;
    private Document Doc => Work.Current;
    internal const int TextStyle = -3, PanelStyle = -4, Parts = -5, StageStyle = -6;
    private const int Project = -2, Frame = -1;
    private int selection, scene = 1;
    private bool switching;
    private static readonly string[] scenarios = ["短输入", "长候选", "多行", "向上展开", "竖排候选", "设置竖排", "长句折行", "预测列", "状态提示", "五态对照", "混合输入", "单字选中"];
    private static readonly Brush Selected = new SolidColorBrush(Color.FromRgb(225, 245, 241));
    private Brush Accent => (Brush)Resources["Accent"];
    private Brush Muted => (Brush)Resources["Muted"];
    private Brush Edge => (Brush)Resources["Edge"];

    internal Editor(Document initial, string? file = null)
    {
        Works = new(new Session(initial, file == null ? null : Path.GetFullPath(file)));
        InitializeComponent();
        AddRegionSamples();
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        CanvasView.SelectionChanged += SelectItem;
        CanvasView.ComponentPicked += key => { activePart = key; SelectItem(Parts); };
        CanvasView.Edited += next => Commit(next);
        CanvasView.Info += message => { if (message.Length > 0) Hint.Text = message; else ShowHint(); };
        for (int i = 0; i < scenarios.Length; ++i)
        {
            int id = i;
            var button = new Button { Content = scenarios[i], Margin = new Thickness(2, 1, 2, 1),
                                      Padding = new Thickness(1, 6, 1, 6) };
            button.Click += (_, _) => { scene = id; RenderPreview(); };
            Scenes.Children.Add(button);
        }
        SelectInitial(initial);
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
        NextCandidate.Content = CanvasView.CyclesAlternatives ? "换备选" : "切词";
        NextCandidate.ToolTip = CanvasView.CyclesAlternatives ? "将当前项装饰移到下一条备选。点击主词块可以更换焦点。" :
            "切换模拟选中词。也可以直接点击候选词。";
        NextCandidate.Visibility = CanvasView.CanCycle ? Visibility.Visible : Visibility.Collapsed;
        if (selection is Project or Parts or PanelStyle or StageStyle) ShowHint();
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
            1 => "长候选",
            3 => Doc.Style.Panel.Mode != "segmented" ? "向上展开 · 保持行序" :
                Doc.Style.Rows.Fixed ? "向上展开 · 拼音固定在上" : "向上展开 · 拼音在下",
            Preview.ListScene => "翻页 · 五项候选",
            Preview.SettingsScene => "设置 · 拼音与三项候选",
            6 => "长句折行 · 多排主词块", 7 => "预测列 · 长备选", 8 => "状态提示 · 文字卡片",
            2 => "多行备选", 9 => "五种词块状态", 10 => "混合输入",
            11 => "单字选中 · 焦点词首字",
            _ => "短输入"
        };
        ScenarioLabel.Text = ModeLabel(Doc.Style.Panel.Mode) + "  ·  " + ScenarioLabel.Text +
            (CanvasView.Official == null ? "  ·  模拟排版" : "  ·  Nova 排版");
        if (CanvasView.PredictionCrossesFrame)
            MeasureText.Text = "备选跨过框线，可将包围范围改为「全部内容」";
    }

    private void ClipChanged(object sender, RoutedEventArgs e) => RenderPreview();
    private void ShowHint() => Hint.Text = selection switch
    {
        StageStyle or Project when Doc.Stage != null => "上沿显示静态回退图，实时联动需 v2-pre 宿主。可再次导入 NOVASTAGE 替换。",
        Parts when CanvasView.Official?.V2 == true => "右键点画布上的拼音、词块或备选栏，直接编辑对应贴图。左键仍可试选。",
        Parts => "点击右侧的部件名称可切换贴图。切片线可拖动，四角会保留原形。",
        PanelStyle when Doc.Style.Panel.Mode == "input_box" => "输入框会暂存数字和标点。可用「混合输入」检查正文与拼音的位置。",
        PanelStyle when CanvasView.Official?.V2 == true => "右键点选画布上的部件可编辑贴图。用「长句折行」检查备选与边框。",
        PanelStyle => "可在「五态对照」查看词块，在「长句折行」检查备选与边框。",
        Project when Doc.FocusDecoration?.Target == EffectTarget.Current => "点击不同备选项查看装饰移动。收起备选栏时，当前项装饰一起隐藏。",
        Project when Doc.Motion != null => MotionHint(Doc.Motion),
        TextStyle => "切换候选场景，检查中英文、拼音与边框的距离。",
        Project when CanvasView.Official?.V2 == true => "右键点选画布上的部件可编辑贴图。切换到「五态对照」查看不同词块。",
        Project when CanvasView.CanCycle => "点击候选词可以模拟切词，在「面板布局」切换候选形态。",
        Project when Doc.FocusDecoration != null => "选择「长候选」场景，点击候选词试切换。",
        Project => "点击图层选择素材，或导入一张静态 PNG。",
        Frame => "拖动上下手柄调整高度，双击恢复自动。",
        _ => "上沿居中点击镜像，拖动右上旋转、右下缩放。Esc 取消拖动。"
    };

    internal void SelectItem(int index)
    {
        if (index == TextStyle && selection != TextStyle) bodyExpanded = metricsExpanded = styleExpanded = false;
        selection = index;
        PropertiesScroll.ScrollToTop();
        Refresh();
    }

    private bool CommunityCopy => Work.FileName == null && Work.Home == null && Doc.Parent != null;

    private void Refresh(bool rebuild = true)
    {
        if (selection >= Doc.Layers.Length || (selection == Frame && Doc.Frame == null) ||
            (selection == StageStyle && Doc.Stage == null)) selection = Project;
        string state = Work.Dirty ? "有未保存的修改" : CommunityCopy ? "社区副本 · 首次保存时选择位置" :
            Work.FileName == null ? "新皮肤" :
            Doc.Local.Pending is { } reason ? "草稿已保存 · " + reason : Works.IsOriginal ?
            (Doc.HasEffects ? "动效原作" : "静态原作") + " · 修改后将在原作旁保存二创" :
            $"修订 {Doc.Revision} · " + (Doc.HasEffects ? "动效皮肤" : Doc.HasImages ? "静态皮肤 · 显示图片需静态皮肤组件" : "基础主题");
        if (Doc.UsesV2) state += " · 外观 v2";
        if (Doc.Stage != null) state += " · 上沿静态预览，联动需 v2-pre 宿主";
        else if (Doc.HasPlayback) state += " · 播放动效需要配套输入法和动效组件";
        PartsButton.Content = Doc.Components.Count == 0 ? "部件贴图" : $"部件贴图 {Doc.Components.Count}";
        PanelButton.ToolTip = ModeLabel(Doc.Style.Panel.Mode) + " · 面板形态、候选与词块";
        MotionRow.ToolTip = "导入或替换 GIF、NOVAFX 或上沿动效 NOVASTAGE。" +
            (Doc.Motion == null ? "固定动效外的候选沿用皮肤底色。" : MotionHint(Doc.Motion));
        FocusRow.ToolTip = Doc.FocusDecoration is { Target: EffectTarget.Current } fx
            ? $"当前备选项 · {fx.Kind}。点击备选词切换，无当前项时隐藏。"
            : "给焦点词块叠加透明 PNG 或 NOVAFX 装饰。点击词块可试切换。";
        FocusRow.Visibility = Native.FocusAvailable ? Visibility.Visible : Visibility.Collapsed;
        ClearFocus.Visibility = Doc.FocusDecoration == null ? Visibility.Collapsed : Visibility.Visible;
        FocusButton.Content = Doc.FocusDecoration == null ? "＋  候选框装饰" : "选框 · " + Doc.FocusDecoration.Label;
        StageRow.Visibility = Doc.Stage == null ? Visibility.Collapsed : Visibility.Visible;
        StageButton.Content = $"上沿参数 · {Doc.Stage?.Operations.Length} 项";
        PlayEffect.Visibility = Doc.HasPlayback ? Visibility.Visible : Visibility.Collapsed;
        PlayEffect.Content = CanvasView.Playing ? "暂停" : "播放";
        MotionRow.Visibility = Native.EffectsAvailable ? Visibility.Visible : Visibility.Collapsed;
        ClearMotion.Visibility = Doc.Motion == null ? Visibility.Collapsed : Visibility.Visible;
        MotionButton.Content = Doc.Motion == null ? "＋  导入动效" : Doc.Motion.Label;
        WorkName.Text = Doc.Title;
        Title = $"{(Work.Dirty ? "* " : "")}{Doc.Title}  ·  {StudioTitle}";
        Status.Text = (Work.FileName == null ? Doc.Title : Path.GetFileName(Work.FileName)) + "    ·    " + state;
        Status.ToolTip = PublicDesign.IsDesign(Work.FileName) ? Work.FileName : Work.FileName is { } file ? file + "\n编辑记录  " + ThemeProject.DraftPath(file) : Work.Home;
        UndoButton.IsEnabled = Work.CanUndo;
        RedoButton.IsEnabled = Work.CanRedo;
        RefreshLibrary();
        RenderPreview();
        if (!rebuild)
        {
            sliceView?.UpdateData(selection == Frame ? Doc.Frame?.Slice : CurrentComponent?.Slice);
            return;
        }
        sliceView = null;
        Highlight(PanelButton, selection == PanelStyle, Accent, Edge);
        Highlight(PartsButton, selection == Parts, Accent, Edge);
        Highlight(StageButton, selection == StageStyle, Accent, Edge);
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
            var button = new Button { Content = row, Margin = new Thickness(0, 0, 0, 6), Padding = new Thickness(7, 6, 4, 6),
                                      HorizontalContentAlignment = HorizontalAlignment.Left };
            Highlight(button, selection == index, Accent, Edge);
            button.Click += (_, _) => { SelectItem(index); CanvasView.Focus(); };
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
            else if (selection == PanelStyle) PanelFields();
            else if (selection == Parts) ComponentFields();
            else if (selection == StageStyle) StageFields();
            else if (selection == Frame) FrameFields();
            else LayerFields(selection);
        }
        finally { switching = false; }
    }

    private string LayerName(int i) => Doc.Layers[i].Id switch { "lamp" => "灯", "glow" => "光晕", _ => $"装饰 {i + 1}" };
    internal void Commit(Document next, bool rebuild = true)
    {
        if (Doc.Stage is { } stage && next.Stage == stage &&
            (next.Frame != Doc.Frame || next.Layers != Doc.Layers))
        {
            try
            {
                stage.Validate(next);
                if (stage.Operations.Any(op => op.Layer > 0 &&
                    Doc.Layers[op.Layer - 1].Id != next.Layers[op.Layer - 1].Id))
                    throw new InvalidDataException("此操作会改变上沿动效引用的图层编号。请先移除上沿动效，调整后再导入。");
            }
            catch (InvalidDataException ex)
            {
                Refresh();
                Status.Text = ex.Message;
                return;
            }
        }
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
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or OverflowException or ArgumentException or System.ComponentModel.Win32Exception)
        {
            MessageBox.Show(this, ex.Message, "操作未完成", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
    }

    private const string Filter = "星语皮肤插件 (*.novaplugin)|*.novaplugin";
    private bool Save()
    {
        CanvasView.Focus();
        // A direct Gallery open has no project directory. Never add it to the last browsed project.
        if (CommunityCopy) return SaveCopy();
        return TryFile(() =>
        {
            var path = Work.FileName;
            if (path == null)
            {
                var folder = Work.Home ?? Works.Folder ?? ThemeProject.Local;
                Directory.CreateDirectory(folder);
                path = ThemeProject.Unique(folder, Doc.Title);
            }
            var original = Work;
            Works.Save(path);
            Refresh();
            if (original != Work) Status.Text = "二创已保存到  " + ThemeProject.Root(Work.FileName!);
        });
    }

    private void SaveMenu(object sender, RoutedEventArgs e)
    {
        var button = (Button)sender;
        button.ContextMenu.PlacementTarget = button;
        button.ContextMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        button.ContextMenu.IsOpen = true;
    }

    private void ShowLocation(object sender, RoutedEventArgs e) => TryFile(() =>
    {
        string folder = Work.FileName != null ? Path.GetDirectoryName(Work.FileName)! : Work.Home ?? Works.Folder ?? ThemeProject.Local;
        if (Directory.Exists(folder)) System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe")
            { ArgumentList = { folder }, UseShellExecute = false });
        else Status.Text = "首次保存后可打开所在位置。";
    });

    private void SaveAs(object sender, RoutedEventArgs e) => SaveCopy();

    private bool SaveCopy()
    {
        CanvasView.Focus();
        bool saved = false;
        return TryFile(() =>
        {
            var folder = Works.IsOriginal ? ThemeProject.DerivativeLocation(Work.FileName!).Parent :
                Path.GetDirectoryName(Work.FileName) ?? Work.Home ?? Works.Folder ?? ThemeProject.Local;
            var dialog = new SaveFileDialog { Title = "另存为独立皮肤", Filter = Filter, DefaultExt = ".novaplugin",
                FileName = Path.GetFileName(ThemeProject.Unique(folder, Doc.Title)), InitialDirectory = folder };
            if (dialog.ShowDialog(this) != true) return;
            SwitchWork(() => Works.SaveAs(dialog.FileName));
            saved = true;
        }) && saved;
    }

    private bool Leave()
    {
        if (!Work.Dirty) return true;
        return MessageBox.Show(this, $"要保存《{Doc.Title}》的修改吗？\n{Work.FileName ?? "新皮肤"}", "未保存的皮肤",
            MessageBoxButton.YesNoCancel, MessageBoxImage.Question) switch
        {
            MessageBoxResult.Yes => Save(), MessageBoxResult.No => true, _ => false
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
        SelectInitial(Doc);
    }
    private void NewFile(object sender, RoutedEventArgs e)
    {
        var dialog = new NewThemeDialog { Owner = this };
        if (dialog.ShowDialog() == true)
            TryFile(() => OpenTheme(ThemeProject.Create(dialog.ParentFolder, dialog.ThemeName)));
    }

    internal void OpenTheme(string folder)
    {
        if (!ThemeProject.IsRoot(folder)) throw new InvalidDataException("请选择有效的主题目录。");
        Works.Scan(folder);
        if (Works.Files.Count == 0 && File.Exists(Path.Combine(folder, "theme.json")))
        {
            Status.Text = "纯素材主题。可从 materials 中选取框体或装饰。";
            return;
        }
        if (Works.Files.Count == 0)
            SwitchWork(() => Works.New(Artwork.Blank() with { Title = Path.GetFileName(folder) }, Works.Folder));
        else SwitchWork(() => Works.Open(Works.Files[0]));
        if (Works.Files.Count > 1 && LibraryPanel.Visibility != Visibility.Visible) ToggleLibrary(this, new RoutedEventArgs());
    }
    private void SampleFile(object sender, RoutedEventArgs e) => SwitchWork(() => Works.New(Artwork.Sample()));
    private void OpenFile(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "皮肤或创作案例|*.novaplugin;design.json;theme.json;project.json|" + Filter + "|本地编辑草稿 (*.novaplugin.zip)|*.novaplugin.zip|主题工程 (project.json)|project.json",
            Title = "打开皮肤或草稿 · 也可从作品库选择主题目录" };
        if (dialog.ShowDialog(this) != true) return;
        TryFile(() =>
        {
            var path = dialog.FileName;
            if (Path.GetFileName(path).Equals("theme.json", StringComparison.OrdinalIgnoreCase))
            {
                OpenTheme(Path.GetDirectoryName(path)!);
                return;
            }
            if (!PublicDesign.IsDesign(path) && path.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            {
                var root = Directory.GetParent(path)?.Parent?.FullName;
                if (root == null || !ThemeProject.IsRoot(root)) throw new InvalidDataException("请选择主题工程下的 .nova/project.json。");
                OpenTheme(root);
                return;
            }
            if (path.EndsWith(".novaplugin.zip", StringComparison.OrdinalIgnoreCase))
            {
                var folder = Directory.GetParent(path)?.Parent?.Parent?.FullName ?? throw new InvalidDataException("草稿路径无效。");
                string file = Path.Combine(ThemeProject.IsRoot(folder) ? Path.Combine(folder, "examples") : folder, Path.GetFileNameWithoutExtension(path));
                if (!StringComparer.OrdinalIgnoreCase.Equals(path, ThemeProject.DraftPath(file))) throw new InvalidDataException("请从 .nova/drafts 打开本地草稿。");
                path = file;
            }
            SwitchWork(() => Works.Open(path));
        });
    }
    private void SaveFile(object sender, RoutedEventArgs e) => Save();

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
    private void ToggleEffect(object sender, RoutedEventArgs e)
    {
        CanvasView.Playing = !CanvasView.Playing;
        PlayEffect.Content = CanvasView.Playing ? "暂停" : "播放";
    }

    private void CycleCandidate(object sender, RoutedEventArgs e) => CanvasView.CycleCandidate();

    private void ImportFocus(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "候选框装饰与静态 PNG|*.novafx;*.png", Title = "导入候选框装饰" };
        if (dialog.ShowDialog(this) == true)
            TryFile(() =>
            {
                var effect = SkinEffect.Import(dialog.FileName, true);
                if (effect.Target == EffectTarget.Current && CanvasView.Official?.CurrentItem == null) scene = 9;
                Commit(Doc with { FocusDecoration = effect });
                if (effect.Target == EffectTarget.Current) Hint.Text = "点击列表中的不同备选项，观察当前项装饰移动。";
            });
    }
    private void RemoveFocus(object sender, RoutedEventArgs e) => Commit(Doc with { FocusDecoration = null });

    private void EditStage(object sender, RoutedEventArgs e) => SelectItem(StageStyle);
    private void RemoveStage(object sender, RoutedEventArgs e) => Commit(Doc with { Stage = null });

    private void ImportMotion(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "动效包与 GIF|*.novafx;*.gif", Title = "导入皮肤动效" };
        if (dialog.ShowDialog(this) == true)
            TryFile(() =>
            {
                if (StageEffect.TryImport(dialog.FileName) is { } stage)
                {
                    var next = Doc with { Stage = stage };
                    Native.Validate(next);
                    selection = StageStyle;
                    PropertiesScroll.ScrollToTop();
                    Commit(next);
                    return;
                }
                var effect = SkinEffect.Import(dialog.FileName);
                if (effect.Target == EffectTarget.CandidateList && CanvasView.Official?.CandidateList == null) scene = 9;
                Commit(Doc with { Motion = effect });
                Hint.Text = MotionHint(effect);
            });
    }
    private void RemoveMotion(object sender, RoutedEventArgs e) => Commit(Doc with { Motion = null });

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

    internal void DeleteSelection()
    {
        if (selection == Frame && Doc.Frame != null)
        {
            if (Doc.Stage != null)
            {
                Status.Text = "上沿动效依赖这个框体。请先移除上沿动效，再删除框体。";
                return;
            }
            Commit((Doc with { Frame = null, SkinVersion = Doc.Components.Count == 0 ? 1 : Doc.SkinVersion,
                Frameless = Doc.Components.Count == 0 ? null : new FrameData
                {
                    Padding = Doc.Frame.Padding, Height = Doc.Frame.Height,
                    MinWidth = Doc.Frame.MinWidth, Layout = Doc.Frame.Layout
                }
            }).Pruned());
            if (!Doc.HasImages && Doc.Layers.Any(l => l.Opacity > 0)) Status.Text = "已保留装饰。保存将写入草稿，取样建框后再更新成品。";
        }
        else if (selection >= 0 && selection < Doc.Layers.Length)
        {
            int index = selection;
            selection = Doc.Frame == null ? Project : Frame;
            Commit((Doc with { Layers = [..Doc.Layers.Where((_, k) => k != index)] }).Pruned());
        }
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
        if (Keyboard.Modifiers == ModifierKeys.None && e.Key is Key.Back or Key.Delete &&
            (CanvasView.IsKeyboardFocusWithin || LayerItems.IsKeyboardFocusWithin) && selection >= Frame)
        {
            e.Handled = true;
            if (!e.IsRepeat) DeleteSelection();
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
            case Key.S when Keyboard.Modifiers.HasFlag(ModifierKeys.Shift): SaveAs(this, e); break;
            case Key.S: Save(); break;
            case Key.Z: History(false); break;
            case Key.Y: History(true); break;
        }
    }
}
