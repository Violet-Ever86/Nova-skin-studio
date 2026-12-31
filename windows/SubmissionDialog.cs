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
            new SubmissionDialog(plan, Doc, SubmissionService.Configured()) { Owner = this }.ShowDialog();
        });
    }
}

internal sealed class SubmissionDialog : PackageDialog
{
    internal readonly CheckBox Community = new() { Content = "投稿至社区", IsChecked = true };
    internal readonly CheckBox Official = new() { Content = "投稿至官方插件市场" };
    internal readonly Dictionary<string, (CheckBox Include, TextBox Version)> OfficialCases = [];
    internal readonly Button Submit = ActionButton("确认投稿", true);
    internal readonly CheckBox authorized = new() { Content = "确认有权公开案例和素材，并同意所选投稿范围" };
    private readonly CheckBox remix = new() { Content = "许可允许他人在保留署名的前提下改编" };

    internal SubmissionDialog(SubmissionPlan plan, Document doc, SubmissionService? service = null) : base("快速投稿")
    {
        Width = Math.Min(618, SystemParameters.WorkArea.Width);
        var relayCases = plan.RelayCases.ToArray();
        string motion = plan.MotionCount == 0 ? "" : $"（含 {plan.MotionCount} 个动效案例）";
        Note($"{plan.Title}　·　{plan.Plugins.Count} 个案例{motion}　{plan.Materials} 件素材", true);
        var entries = plan.Entries.Order().ToArray();
        Body.Children.Add(new Expander { Header = "查看公开文件清单", Content = new ListBox { ItemsSource = entries, MaxHeight = 132 } });
        Note("社区包包含可编辑案例、预览、部件贴图、动效附件和公开素材。隐藏图层、参考原图和本地草稿不会上传。");
        if (relayCases.Length < plan.Plugins.Count)
            Note("新版面板、部件贴图和动效案例仅在工坊社区收录。官方代投仅列出兼容的案例。");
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
        if (plan.Plugins.Count == 1 && relayCases.Length == 1)
        {
            var edit = ActionButton("编辑插件 README");
            edit.HorizontalAlignment = HorizontalAlignment.Left;
            edit.Margin = new Thickness(0, 0, 0, 6);
            edit.Click += (_, _) =>
            {
                var dialog = new ReadmeDialog(doc with { Title = title.Text, Source = source.Text, Readme = readme }) { Owner = this };
                if (dialog.ShowDialog() == true)
                {
                    readme = dialog.Result;
                    authorized.IsChecked = false;
                }
            };
            Body.Children.Add(edit);
        }
        else readme = null;
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        Official.Margin = new Thickness(24, 0, 0, 0);
        Official.IsEnabled = relayCases.Length > 0;
        row.Children.Add(Community);
        row.Children.Add(Official);
        Body.Children.Add(row);
        var versionsPanel = new StackPanel();
        var selectAll = ActionButton("清空选择");
        selectAll.HorizontalAlignment = HorizontalAlignment.Right;
        versionsPanel.Children.Add(selectAll);
        var versionGroup = new Expander { Header = "选择官方代投案例及版本", Content = versionsPanel, IsExpanded = true };
        Body.Children.Add(versionGroup);
        if (plan.Plugins.Count > 1)
            foreach (var item in relayCases)
            {
                var line = new DockPanel { Margin = new Thickness(0, 2, 0, 3) };
                var field = Input(item.Version);
                field.Width = 115;
                DockPanel.SetDock(field, Dock.Right);
                System.Windows.Automation.AutomationProperties.SetName(field, item.Doc.Title + " 发布版本");
                var include = new CheckBox { Content = item.Doc.Title, ToolTip = item.Doc.Id, IsChecked = true,
                    VerticalAlignment = VerticalAlignment.Center };
                OfficialCases.Add(item.Doc.Id, (include, field));
                line.Children.Add(field);
                line.Children.Add(include);
                versionsPanel.Children.Add(line);
            }
        selectAll.Click += (_, _) =>
        {
            bool select = OfficialCases.Values.Any(item => item.Include.IsChecked != true);
            foreach (var item in OfficialCases.Values) item.Include.IsChecked = select;
        };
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
        var account = new StackPanel { Orientation = Orientation.Horizontal };
        var mine = ActionButton("我的投稿 ↗");
        var forget = ActionButton("清除此电脑的授权");
        account.Children.Add(mine);
        account.Children.Add(forget);
        Body.Children.Add(account);
        var status = Note(service == null ? "当前为离线模式。尚未配置工坊的 GitHub 授权应用，可先保存投稿包。" :
            "首次在线投稿需在浏览器授权 GitHub。社区工程、账号与送审信息在提交时即公开。");
        var save = ActionButton("保存投稿包", service == null);
        if (service == null) Submit.Content = "GitHub 未配置";
        else Submit.Content = service.Auth.Saved ? "确认投稿" : "授权并投稿";
        void Visit(string path)
        {
            try { GitHubLoginDialog.Browse($"https://github.com/{SubmissionService.Studio}/{path}"); }
            catch (Exception) { status.Text = "请在浏览器打开工坊仓库的 Pull requests。"; }
        }
        int resultNumber = 0;
        mine.Click += (_, _) => Visit(resultNumber > 0 ? $"pull/{resultNumber}" : "pulls?q=is%3Apr+base%3Agallery+author%3A%40me");
        forget.Click += (_, _) =>
        {
            try
            {
                service?.Auth.Forget();
                forget.Visibility = Visibility.Collapsed;
                Submit.Content = "授权并投稿";
                status.Text = "已清除本机授权。彻底撤销请前往 GitHub 设置中的 Applications。";
            }
            catch (Exception ex) { status.Text = ex.Message; }
        };
        var close = ActionButton("关闭");
        close.IsCancel = true;
        Actions.Children.Add(close);
        Actions.Children.Add(save);
        Actions.Children.Add(Submit);
        void Update()
        {
            bool direct = Official.IsChecked == true;
            int selected = OfficialCases.Count == 0 ? relayCases.Length :
                OfficialCases.Values.Count(item => item.Include.IsChecked == true);
            versionGroup.Visibility = direct && OfficialCases.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            selectAll.Content = selected == OfficialCases.Count ? "清空选择" : "全部选择";
            Community.IsEnabled = !direct;
            if (direct) Community.IsChecked = true;
            destinations.Text = direct ? selected == 0 ? "请选择至少一个代投案例，或取消官方投稿。"
                : $"社区收录整套主题（{plan.Plugins.Count} 个案例），官方仅代投选中的 {selected} 个案例。审核后从工程复建，插件及 README 将在官方仓库的公开 Fork 中送审。保存投稿包会另存本地 .official 目录。"
                : Official.IsEnabled ? "社区收录整套主题。勾选官方投稿将同时选择社区。"
                : plan.Plugins.Count == 0 ? "当前主题仅有素材，可单独投稿至社区。" : "整套主题将投稿至工坊社区。";
            forget.Visibility = service?.Auth.Saved == true ? Visibility.Visible : Visibility.Collapsed;
            bool valid = Community.IsChecked == true && (!direct || selected > 0);
            authorized.IsEnabled = save.IsEnabled = valid;
            Submit.IsEnabled = service != null && valid && authorized.IsChecked == true;
        }
        void ScopeChanged(object sender, RoutedEventArgs e)
        {
            authorized.IsChecked = false;
            Update();
        }
        foreach (var box in new[] { Official, Community, remix }.Concat(OfficialCases.Values.Select(item => item.Include)))
        {
            box.Checked += ScopeChanged;
            box.Unchecked += ScopeChanged;
        }
        foreach (var item in OfficialCases.Values)
        {
            item.Include.Checked += (_, _) => item.Version.IsEnabled = true;
            item.Include.Unchecked += (_, _) => item.Version.IsEnabled = false;
        }
        foreach (var field in new[] { title, author, description, version, source, license }.Concat(OfficialCases.Values.Select(item => item.Version)))
            field.TextChanged += (_, _) => authorized.IsChecked = false;
        authorized.Checked += (_, _) => Update();
        authorized.Unchecked += (_, _) => Update();
        Update();
        SubmissionInfo Info()
        {
            var selected = Official.IsChecked == true && OfficialCases.Count > 0 ?
                OfficialCases.Where(p => p.Value.Include.IsChecked == true).ToDictionary(p => p.Key, p => p.Value.Version.Text.Trim()) : null;
            return new(title.Text.Trim(), author.Text.Trim(), description.Text.Trim(), version.Text.Trim(),
                source.Text.Trim(), license.Text.Trim(), authorized.IsChecked == true, Official.IsChecked == true,
                remix.IsChecked == true, readme, selected, selected?.Keys.ToArray());
        }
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
        if (service == null) return;
        Submit.Click += async (_, _) =>
        {
            Submit.IsEnabled = Body.IsEnabled = save.IsEnabled = false;
            DirectoryInfo? temp = null;
            try
            {
                var info = Info();
                info.Validate();
                temp = Directory.CreateTempSubdirectory("nova-submit-");
                var bundle = plan.Build(Path.Combine(temp.FullName, "theme.zip"), info);
                var login = new GitHubLoginDialog(service.Auth) { Owner = this };
                if (login.ShowDialog() != true || login.Account is not { } user) return;
                string scope = info.Official
                    ? $"社区收录全部 {plan.Plugins.Count} 个案例，另授权代投以下 {bundle.Official.Count} 个案例，公开插件 README 和复建摘要。\n" +
                        string.Join("、", bundle.Official.Select(job =>
                            $"《{(plan.Plugins.Count == 1 ? info.Title : plan.Versions.Single(v => v.Id == job.Id).Title)}》{job.Version}"))
                    : "仅投稿社区，不申请官方代投。";
                string target = SubmissionService.Studio.StartsWith(user.Login + "/", StringComparison.OrdinalIgnoreCase)
                    ? "工坊仓库的新分支" : "你账号下的公开工坊 Fork（缺少时自动创建）";
                if (MessageBox.Show(this, $"以 @{user.Login} 提交《{info.Title}》？\n\n" +
                    $"可编辑工程将上传至{target}，并向社区发起 PR。审核前即公开，不上传插件文件。\n\n{scope}",
                    "确认公开投稿", MessageBoxButton.OKCancel, MessageBoxImage.Question, MessageBoxResult.Cancel)
                    != MessageBoxResult.OK) return;
                int number = await service.SubmitAsync(user, plan.ThemeId, bundle, message => status.Text = message, lifetime.Token);
                authorized.IsChecked = false;
                status.Text = $"社区投稿 PR #{number}　请查看 GitHub 审核状态。";
                mine.Content = $"查看 PR #{number} ↗";
                resultNumber = number;
            }
            catch (OperationCanceledException) { status.Text = "请求中断，可在「我的投稿」核对状态。"; }
            catch (Exception ex) { status.Text = ex.Message; }
            finally
            {
                Body.IsEnabled = true;
                Submit.Content = service.Auth.Saved ? "确认投稿" : "授权并投稿";
                Update();
                try { temp?.Delete(true); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                { status.Text += "　请检查系统临时目录。"; }
            }
        };
    }
}
