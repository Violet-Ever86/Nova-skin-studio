using NovaStudio;
using System.IO;
using System.IO.Compression;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

internal static partial class Program
{
    static void TestPreeditFont(Document sample, string dir, string? target = null)
    {
        static string Yaml(string path)
        {
            using var archive = ZipFile.OpenRead(path);
            using var reader = new StreamReader(archive.GetEntry("theme.yaml")!.Open());
            return reader.ReadToEnd();
        }
        static IEnumerable<ComboBox> Pickers(DependencyObject element)
        {
            foreach (var child in LogicalTreeHelper.GetChildren(element).OfType<DependencyObject>())
                if (child is ComboBox box) yield return box;
                else if (child is not TextBox)
                    foreach (var nested in Pickers(child)) yield return nested;
        }
        var path = target ?? Path.Combine(dir, "preedit-font.novaplugin");
        var editor = new Editor(sample);
        ((Button)editor.Scenes.Children[1]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        editor.SelectItem(Editor.TextStyle);
        editor.Properties.Children.OfType<Expander>().Single(e => Equals(e.Header, "正文")).IsExpanded = true;
        ComboBox Picker(string name) => Pickers(editor.Properties).Single(c => AutomationProperties.GetName(c) == name);
        var family = SystemFontsList.Find("华文行楷") ?? SystemFontsList.Find("Arial")!;
        Picker("中文字体").SelectedItem = family;
        Picker("英文字体").SelectedItem = family;
        Picker("等宽字体").SelectedItem = SystemFontsList.Find("Consolas")!;
        Picker("编码行字体").SelectedIndex = 0;
        var before = editor.Work.Current.Style.Font!;
        void Shot(string suffix) => Render(editor.Surface, 1194, 717,
            target == null ? null : Path.ChangeExtension(target, suffix + ".png"));
        Shot("before");
        var original = editor.CanvasView.Official!;
        Picker("编码行字体").SelectedItem = family;
        Shot("after");
        var edited = editor.CanvasView.Official!;
        var font = before with { PreeditFace = family.Name };
        Check(before.PreeditFace == "" && editor.Work.Current.Style.Font == font, "edit only the input face");
        editor.Work.Save(path);
        Check(!editor.Work.Pending && Yaml(path).Contains("preedit_face:"), "input face was exported");
        Check(Native.Open(path).Style.Font == font && ThemeProject.Open(path).Style.Font == font, "input font and draft round trip");
        Check(edited.Runs.Any(r => r.Font == 3) && !edited.Runs.Where(r => r.Font == 3).Select(r => r.X)
            .SequenceEqual(original.Runs.Where(r => r.Font == 3).Select(r => r.X)), "remeasure the encoding after changing fonts");
        editor.UndoButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(editor.Work.Current.Style.Font == before, "undo the input face");
        var legacy = Path.Combine(dir, "legacy-font.novaplugin");
        Native.Export(editor.Work.Current, legacy, editor.Work.Current.HasImages);
        Check(!Yaml(legacy).Contains("preedit_face:") && Native.Open(legacy).Style.Font == before, "legacy packages need no input face");
        editor.Work.Redo();
        editor.Close();
    }
}
