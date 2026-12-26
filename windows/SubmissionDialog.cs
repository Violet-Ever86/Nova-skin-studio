using Microsoft.Win32;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace NovaStudio;

public partial class Editor
{
    private void QuickSubmit(object sender, RoutedEventArgs e)
    {
        CanvasView.Focus();
        TryFile(() =>
        {
            bool materialsOnly = Work.Home != null && Work.FileName == null && !Work.Dirty &&
                Directory.EnumerateFileSystemEntries(Path.Combine(Directory.GetParent(Work.Home)!.FullName, "materials")).Any() &&
                !Directory.EnumerateFiles(Work.Home, "*.novaplugin").Any();
            if (!materialsOnly && (Work.Dirty || Work.FileName == null) && !Save()) return;
            if (Work.Pending) throw new InvalidDataException("草稿已保存，请先更新成品。" + Doc.Local.Pending);
            if (PublicDesign.IsDesign(Work.FileName)) throw new InvalidDataException("请先修改案例并保存自己的副本，再投稿。");
            var root = materialsOnly ? Directory.GetParent(Work.Home!)!.FullName : ThemeProject.Root(Work.FileName!);
            if (root != null && Works.Dirty.Any(d => string.Equals(
                d.FileName == null ? (d.Home == null ? null : Directory.GetParent(d.Home)?.FullName) : ThemeProject.Root(d.FileName),
                root, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("该主题中还有未保存的修改，请先保存其他案例。");
            var plan = SubmissionPlan.Scan(root ?? Work.FileName!);
            new SubmissionDialog(plan, Doc) { Owner = this }.ShowDialog();
        });
    }
}

internal sealed class SubmissionDialog : PackageDialog
{
    internal readonly CheckBox Community = new() { Content = "投稿至社区", IsChecked = true };
    internal readonly CheckBox Official = new() { Content = "投稿至官方插件市场" };
    internal readonly Button Submit = ActionButton("确认投稿", true);
    private readonly CheckBox authorized = new() { Content = "确认有权公开案例和素材，并同意所选投稿范围" };
    private readonly CheckBox remix = new() { Content = "许可允许他人在保留署名的前提下改编" };

    internal SubmissionDialog(SubmissionPlan plan, Document doc, ISubmissionService? service = null) : base("快速投稿")
    {
        Width = Math.Min(618, SystemParameters.WorkArea.Width);
        Note($"{plan.Title}　·　{plan.Plugins.Count} 个案例　{plan.Materials} 件素材", true);
        var entries = plan.Entries.Order().ToArray();
        Body.Children.Add(new Expander { Header = "查看公开文件清单", Content = new ListBox { ItemsSource = entries, MaxHeight = 132 } });
        Note("社区包包含可编辑案例、预览、使用的图片和公开素材。隐藏图层、参考原图和本地草稿不会上传。");
        var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2, Margin = new Thickness(-5, 0, -5, 0) };
        Body.Children.Add(grid);
        TextBox Field(string label, string value)
        {
            var cell = new StackPanel { Margin = new Thickness(5, 0, 5, 0) };
            cell.Children.Add(new TextBlock { Text = label, Margin = new Thickness(0, 0, 0, 3) });
            var box = Input(value);
            System.Windows.Automation.AutomationProperties.SetName(box, label);
            cell.Children.Add(box);
            grid.Children.Add(cell);
            return box;
        }
        Note("以上资料均为必填。来源请写明原创、生成方式或原作者及取得的授权。涉及参考时请核对 references/README.md。");
        var credits = plan.Credits;
        var title = Field("作品名", credits?.Title ?? (plan.Plugins.Count == 1 ? doc.Title : plan.Title));
        string by = credits?.Author ?? doc.Author;
        var author = Field("作者", by == "未署名" ? "" : by);
        var description = Field("简介", credits?.Description ?? doc.Origin?.Description ?? "");
        var version = Field("主题版本", credits?.Version ?? doc.Origin?.Version ?? "1.0.0");
        var source = Field("来源", credits?.Source ?? doc.Source);
        string terms = credits?.License ?? doc.License;
        var license = Field("许可", terms == "NOASSERTION" ? "" : terms);
        string? readme = doc.Readme;
        if (plan.Plugins.Count == 1)
        {
            var edit = ActionButton("编辑插件 README");
            edit.HorizontalAlignment = HorizontalAlignment.Left;
            edit.Margin = new Thickness(0, 0, 0, 6);
            edit.Click += (_, _) =>
            {
                var dialog = new ReadmeDialog(doc with { Title = title.Text, Source = source.Text, Readme = readme }) { Owner = this };
                if (dialog.ShowDialog() == true) readme = dialog.Result;
            };
            Body.Children.Add(edit);
        }
        else readme = null;
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        Official.Margin = new Thickness(24, 0, 0, 0);
        Official.IsEnabled = plan.Plugins.Count > 0;
        row.Children.Add(Community);
        row.Children.Add(Official);
        Body.Children.Add(row);
        var versions = new Dictionary<string, TextBox>();
        var versionsPanel = new StackPanel();
        var versionGroup = new Expander { Header = "各案例的官方发布版本", Content = versionsPanel };
        Body.Children.Add(versionGroup);
        if (plan.Plugins.Count > 1)
            foreach (var item in plan.Versions)
            {
                var line = new DockPanel { Margin = new Thickness(0, 2, 0, 3) };
                var field = Input(item.Version);
                field.Width = 115;
                DockPanel.SetDock(field, Dock.Right);
                versions[item.Id] = field;
                line.Children.Add(field);
                line.Children.Add(new TextBlock { Text = item.Title, ToolTip = item.Id, VerticalAlignment = VerticalAlignment.Center });
                versionsPanel.Children.Add(line);
            }
        var destinations = Note("");
        remix.Margin = new Thickness(0, 0, 0, 6);
        Body.Children.Add(remix);
        if (plan.Files.SingleOrDefault(f => f.Name == "references/README.md") is { } declaration)
        {
            var text = new TextBox { Text = System.Text.Encoding.UTF8.GetString(declaration.Bytes()), IsReadOnly = true,
                MaxHeight = 120, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            Body.Children.Add(new Expander { Header = "核对参考原图的来源与授权说明", Content = text, Margin = new Thickness(0, 0, 0, 6) });
            authorized.Content = new TextBlock { Text = "确认说明已列出原作者、出处与获得的授权，且有权按所选范围公开成品和素材。",
                TextWrapping = TextWrapping.Wrap, MaxWidth = 475 };
        }
        Body.Children.Add(authorized);
        var status = Note(service == null ? "当前可离线预检和保存投稿包。社区上传、官方代投尚未接通。" : "");
        var save = ActionButton("保存投稿包", service == null);
        if (service == null) Submit.Content = "投稿待接入";
        var close = ActionButton("关闭");
        close.IsCancel = true;
        Actions.Children.Add(close);
        Actions.Children.Add(save);
        Actions.Children.Add(Submit);
        void Update()
        {
            bool direct = Official.IsChecked == true;
            versionGroup.Visibility = direct && versions.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            Community.IsEnabled = !direct;
            if (direct) Community.IsChecked = true;
            destinations.Text = direct ? $"另存 {plan.Plugins.Count} 个插件到同名 .official 目录，供官方 PR 校验。"
                : Official.IsEnabled ? "社区收录整套主题。勾选官方投稿将同时选择社区。" : "当前主题仅有素材，可单独投稿至社区。";
            Submit.IsEnabled = service != null && Community.IsChecked == true && authorized.IsChecked == true;
            save.IsEnabled = Community.IsChecked == true;
        }
        foreach (var box in new[] { Official, Community, authorized })
        {
            box.Checked += (_, _) => Update();
            box.Unchecked += (_, _) => Update();
        }
        Update();
        SubmissionInfo Info() => new(title.Text.Trim(), author.Text.Trim(), description.Text.Trim(), version.Text.Trim(),
            source.Text.Trim(), license.Text.Trim(), authorized.IsChecked == true, Official.IsChecked == true, remix.IsChecked == true, readme,
            Official.IsChecked == true ? versions.ToDictionary(p => p.Key, p => p.Value.Text.Trim()) : null);
        var lifetime = new CancellationTokenSource();
        Closed += (_, _) => lifetime.Cancel();
        save.Click += async (_, _) =>
        {
            try
            {
                var info = Info();
                info.Validate();
                var choose = new SaveFileDialog { Filter = "主题投稿包 (*.zip)|*.zip", FileName = Path.GetFileName(ThemeProject.Unique(ThemeProject.Local, info.Title, ".zip")) };
                if (choose.ShowDialog(this) != true) return;
                if (File.Exists(choose.FileName)) throw new InvalidDataException("请选用新文件名，已有投稿包将保留。");
                save.IsEnabled = Submit.IsEnabled = Body.IsEnabled = false;
                var note = "";
                if (info.Official)
                {
                    status.Text = "正在核对官方市场版本…";
                    try
                    {
                        var registry = await MarketSubmission.RegistryAsync(lifetime.Token);
                        plan.CheckVersions(info, registry);
                        note = "官方版本已核对。";
                    }
                    catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or OperationCanceledException
                        or System.Text.Json.JsonException or KeyNotFoundException or InvalidOperationException)
                    {
                        note = "暂时无法核对官方版本。";
                    }
                    if (lifetime.IsCancellationRequested) return;
                }
                var bundle = plan.Build(choose.FileName, info);
                status.Text = "已保存到本地，未上传。" + (info.Official ? $"已独立保存 {bundle.Official.Count} 个插件，本地格式检查通过。{note}" : "") + "\n" + bundle.Archive;
                status.ToolTip = bundle.Sha256;
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or UnauthorizedAccessException or OverflowException)
            { status.Text = ex.Message; }
            finally { Body.IsEnabled = true; Update(); }
        };
        if (service != null) Submit.Click += async (_, _) =>
        {
            var temp = Directory.CreateTempSubdirectory("nova-submit-");
            Submit.IsEnabled = Body.IsEnabled = save.IsEnabled = false;
            try
            {
                var bundle = plan.Build(Path.Combine(temp.FullName, "theme.zip"), Info());
                status.Text = await service.SubmitAsync(bundle, CancellationToken.None);
            }
            catch (Exception ex) { status.Text = ex.Message; }
            finally { temp.Delete(true); Body.IsEnabled = true; Update(); }
        };
    }
}
