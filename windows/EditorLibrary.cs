using Microsoft.Win32;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace NovaStudio;

public partial class Editor
{
    private void ToggleLibrary(object sender, RoutedEventArgs e)
    {
        bool show = LibraryPanel.Visibility != Visibility.Visible;
        LayerPanel.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
        LibraryPanel.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        Sidebar.Width = new GridLength(show ? 246 : 212);
        RefreshLibrary();
    }

    private void ChooseFolder(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "选择作品目录", InitialDirectory = Works.Folder ?? "" };
        if (dialog.ShowDialog(this) != true) return;
        if (ThemeProject.IsRoot(dialog.FolderName)) TryFile(() => OpenTheme(dialog.FolderName));
        else Scan(dialog.FolderName);
    }

    private void Rescan(object sender, RoutedEventArgs e)
    {
        if (Works.Folder is { } folder) Scan(folder);
    }

    internal void Scan(string folder)
    {
        if (TryFile(() => Works.Scan(folder))) RefreshLibrary();
    }

    private void RefreshLibrary()
    {
        var active = Works.Active;
        ActiveWork.Text = active == null ? "默认主题" : $"修订 {active.Revision}  ·  {active.Title}";
        Connection.Text = active == null ? "离线编辑    ·    未连接 Nova" : "未连接 Nova    ·    模拟中    " + ActiveWork.Text;
        Connection.ToolTip = ActiveWork.ToolTip = ActiveWork.Text;
        if (LibraryPanel.Visibility != Visibility.Visible) return;
        FolderName.Text = Works.Folder == null ? "选择皮肤目录…" : Path.GetFileName(Works.Folder) is { Length: > 0 } name ? name : Works.Folder;
        FolderName.ToolTip = Works.Folder ?? "只列出所选目录下的皮肤文件";
        ScanAgain.IsEnabled = Works.Folder != null;
        ApplyButton.IsEnabled = Work.Saved != null && !Work.Pending;
        DefaultButton.IsEnabled = active != null;
        int row = 0;
        void Entry(object key, string title, string detail, string? tip, bool selected, Action choose)
        {
            // Keep existing buttons alive when focus leaves a property field
            // during a click. Changing the title must not cancel that click.
            Button button;
            if (row < LibraryItems.Children.Count && LibraryItems.Children[row] is Button old && Equals(old.Tag, key))
                button = old;
            else
            {
                while (LibraryItems.Children.Count > row) LibraryItems.Children.RemoveAt(row);
                button = new Button { HorizontalContentAlignment = HorizontalAlignment.Stretch, Tag = key,
                    Padding = new Thickness(9, 8, 9, 8), Margin = new Thickness(0, 0, 0, 6) };
                button.Click += (_, _) => TryFile(() => SwitchWork(choose));
                var stack = new StackPanel();
                stack.Children.Add(new TextBlock { FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
                stack.Children.Add(new TextBlock { Foreground = Muted, TextTrimming = TextTrimming.CharacterEllipsis,
                    FontSize = 12, Margin = new Thickness(0, 3, 0, 0) });
                button.Content = stack;
                LibraryItems.Children.Add(button);
            }
            ++row;
            var lines = ((StackPanel)button.Content).Children;
            ((TextBlock)lines[0]).Text = title;
            ((TextBlock)lines[1]).Text = detail;
            button.ToolTip = tip ?? title;
            Highlight(button, selected, Accent, Edge);
        }
        var open = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var draft in Works.Drafts)
        {
            if (draft.FileName != null) open.Add(draft.FileName);
            var info = draft.Saved == null ? "新皮肤" : $"已存第 {draft.Saved.Revision} 版";
            if (active?.Id == draft.Current.Id)
                info = $"模拟第 {active.Revision} 版" + (active.Revision == draft.Saved?.Revision ? "" : "  ·  " + info);
            if (draft.Pending) info = "草稿 · 暂无可更新成品";
            if (draft.Dirty) info = "未保存  ·  " + info;
            Entry(draft, draft.Current.Title, info, draft.FileName, draft == Work, () => Works.Select(draft));
        }
        foreach (var file in Works.Files)
            if (!open.Contains(file)) Entry(file, PublicDesign.IsDesign(file) ? Directory.GetParent(file)!.Name : Path.GetFileNameWithoutExtension(file),
                PublicDesign.IsDesign(file) ? "打开创作案例" : File.Exists(file) ? "点击打开皮肤插件" : "继续编辑草稿", file, false, () => Works.Open(file));
        while (LibraryItems.Children.Count > row) LibraryItems.Children.RemoveAt(row);
    }

    private void ApplySaved(object sender, RoutedEventArgs e)
    {
        if (TryFile(() =>
        {
            if (!Works.ApplySaved()) throw new InvalidDataException("模拟切换失败，已保存的皮肤和原模拟选择均保留。");
        })) RefreshLibrary();
    }

    private void SaveAndApply(object sender, RoutedEventArgs e)
    {
        if (Save()) ApplySaved(sender, e);
    }

    private void RestoreDefault(object sender, RoutedEventArgs e)
    {
        if (TryFile(() =>
        {
            if (!Works.Deactivate()) throw new InvalidDataException("模拟恢复失败，保留原模拟选择。");
        })) RefreshLibrary();
    }

    private void RemoveWork(object sender, RoutedEventArgs e)
    {
        var note = $"从本次作品库移出《{Doc.Title}》？磁盘文件会保留。";
        if (Work.Dirty) note += "\n将丢弃这份草稿的未保存修改。";
        if (Works.Active?.Id == Doc.Id) note += "\n模拟主题会恢复默认。";
        if (MessageBox.Show(this, note, "移出当前作品", MessageBoxButton.OKCancel, MessageBoxImage.Warning,
                            MessageBoxResult.Cancel) != MessageBoxResult.OK) return;
        TryFile(() => SwitchWork(() =>
        {
            if (!Works.RemoveSelected(true)) throw new InvalidDataException("模拟恢复失败，作品仍在库中。");
        }));
    }
}
