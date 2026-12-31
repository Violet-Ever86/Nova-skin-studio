using NovaStudio;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

internal static partial class Program
{
    private static void TestStagePackage(string source, string target)
    {
        var doc = Native.Open(source);
        var stage = doc.Stage ?? throw new InvalidDataException("Expected an imported stage.");
        var editor = new Editor(doc, source);
        editor.SelectItem(Editor.StageStyle);
        var inspector = Path.ChangeExtension(target, ".inspector.png");
        Check(!File.Exists(inspector) && !File.Exists(target), "choose a fresh output path");
        Render(editor.Surface, 1194, 717, inspector);
        var fields = editor.Properties.Children.OfType<DockPanel>().SelectMany(row => row.Children.OfType<TextBox>()).ToArray();
        Check(fields.Length == stage.Operations.Length, "one stage control per operation");
        int index = Array.FindIndex(stage.Operations, op => op.Name == "gather");
        if (index >= 0)
        {
            int threshold = stage.Operations[index].Args[6] % 128 + 1;
            fields[index].Text = threshold.ToString();
            fields[index].RaiseEvent(new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice, 0, fields[index], editor.CanvasView)
                { RoutedEvent = Keyboard.LostKeyboardFocusEvent });
            Check(editor.Work.Current.Stage!.Operations[index].Args[6] == threshold, "edit imported threshold");
            editor.Work.Undo();
        }
        editor.Work.Save(target);
        Check(!editor.Work.Pending, editor.Work.Current.Local.Pending ?? "no pending changes");
        foreach (var reopened in new[] { Native.Open(target), ThemeProject.Open(target) })
            Check(reopened.Stage?.Hash == stage.Hash && reopened.Motion?.Hash == doc.Motion?.Hash &&
                reopened.FocusDecoration?.Hash == doc.FocusDecoration?.Hash && reopened.Layers.Length == doc.Layers.Length,
                "reopen saved package and draft with all effect bytes unchanged");
    }

    private static void TestStage(string root)
    {
        const string header = "NOVASTAGE 1\r\nheight 107\n";
        const string body = "image 1 3 0 0 128 107\nblink 2 2 -5 0 40 62 4200 360\r\n" +
            "gather 2 1 0 4 60 32  16 900 512\r\npulse 41 46 22 480\nwave 62 75 47 8 65\n" +
            "emit 4 5 89 3 1 8 20\nsparkle 0 0 0 102 512\nripple 0 0 85 12 1024\nmeter 0 98 120 7 16 1";
        var bytes = Encoding.ASCII.GetBytes(header + body);
        var path = Path.Combine(root, "sample.novafx");
        File.WriteAllBytes(path, bytes);
        var stage = StageEffect.TryImport(path)!;
        Check(stage.Height == 107 && stage.Operations.Length == 9 && stage.Data.SequenceEqual(bytes), "stage import");
        var edited = stage.WithValue(2, 6, 21);
        Check(Encoding.ASCII.GetString(edited.Data) == (header + body).Replace("  16 ", "  21 "),
            "single edit preserves formatting and all other values");
        Reject(() => stage.WithValue(2, 6, 0));
        foreach (var invalid in new[] { "", "\n" + body, body + "\n\n", body + "\r", body + " ", " pulse 0 0 1 50",
            "image ../file 0 0 0 5 5", "image 17 1 0 0 1 1", "image 1 0 -513 0 1 1", "blink 1 3 0 0 1 1 500 50",
            "blink 1 1 0 0 1 1 50 51", "pulse +0 0 5 50", "pulse 0 0 5 2147483648", "pulse 0\t0 5 500",
            "gather 1 1 0 0 1 1 129 100 1", "wave 0 0 10 10 257", "emit 0 1 5 9 1 8 5", body + "\nemit 0 1 5 1 1 8 5",
            body + "\nripple 0 0 0 1 1", "meter 0 0 0 1 1 1", "meter 0 0 1 1 1 2", "unknown 1 2 3",
            string.Concat(Enumerable.Repeat("pulse 0 0 1 50\n", 33)) })
            Reject(() => new StageEffect(Encoding.ASCII.GetBytes(header + invalid)));
        Reject(() => new StageEffect([0xef, 0xbb, 0xbf, .. bytes]));
        Reject(() => new StageEffect(new byte[StageEffect.Limit + 1]));
        Reject(() => new StageEffect(Encoding.ASCII.GetBytes(header.Replace("107", "513") + body)));
        File.WriteAllText(path, "NOVAFX 1\n");
        Check(StageEffect.TryImport(path) == null, "legacy import remains separate");
        var sample = Artwork.Sample();
        var doc = sample with { Stage = stage, Frame = sample.Frame! with { Padding = [4, 107, 4, 4] } };
        Native.Validate(doc);
        Reject(() => Native.Validate(doc with { Frame = null }));
        Reject(() => Native.Validate(doc with { Frame = doc.Frame with { Padding = [4, 106, 4, 4] } }));
        Reject(() => Native.Validate(doc with { Layers = [doc.Layers[0]] }));
        Reject(() => Native.Export(doc, Path.Combine(root, "no-stage-frame.novaplugin"), false));
        var plugin = Path.Combine(root, "stage.novaplugin");
        var session = new Session(doc);
        session.Save(plugin);
        Check(!session.Pending && Native.Open(plugin).Stage!.Data.SequenceEqual(bytes) &&
            ThemeProject.Open(plugin).Stage!.Data.SequenceEqual(bytes), "stage retained by package and draft");
        Reject(() => ThemePackage.Open(plugin, true));
        session.Commit(session.Current with { Stage = edited });
        session.Undo();
        Check(session.Current.Stage?.Hash == stage.Hash, "undo stage replacement");
        session.Redo();
        session.Save(plugin);
        Check(Native.Open(plugin).Stage?.Hash == edited.Hash && ThemeProject.Open(plugin).Stage?.Hash == edited.Hash,
            "edited stage saved");
        var editor = new Editor(Native.Open(plugin));
        editor.SelectItem(Editor.StageStyle);
        var fields = editor.Properties.Children.OfType<DockPanel>().SelectMany(row => row.Children.OfType<TextBox>()).ToArray();
        Check(fields.Length == 9 && fields[2].Text == "21" && editor.PlayEffect.Visibility == Visibility.Collapsed,
            "inspector displays imported values without implying stage playback");
        fields[2].Text = "18";
        fields[2].RaiseEvent(new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice, 0, fields[2], editor.CanvasView)
            { RoutedEvent = Keyboard.LostKeyboardFocusEvent });
        Check(editor.Work.Current.Stage!.Operations[2].Args[6] == 18 && editor.Work.Dirty, "edit threshold in inspector");
        var first = editor.Work.Current.Layers[0];
        editor.Commit(editor.Work.Current with { Layers = editor.Work.Current.Layers.Reverse().ToArray() });
        Check(editor.Work.Current.Layers[0] == first, "prevent accidental rebind");
        editor.SelectItem(-1);
        editor.DeleteSelection();
        Check(editor.Work.Current.Frame != null && editor.Status.Text.Contains("先移除上沿动效"), "protect stage frame");
        var current = editor.Work.Current;
        editor.Commit(current with { Frame = current.Frame! with { Padding = [4, 106, 4, 4] } });
        Check(editor.Work.Current == current, "prevent stage overlap");
        editor.Commit(current with { Layers = [first with { Opacity = 0 }, current.Layers[1]] });
        Check(editor.Work.Current == current, "prevent implicit renumbering on export");
        editor.Commit(current with { Stage = null });
        editor.DeleteSelection();
        Check(editor.Work.Current.Frame == null && editor.StageRow.Visibility == Visibility.Collapsed,
            "remove stage to release frame");
        session.Commit(session.Current with { Stage = null });
        session.Save(plugin);
        Check(!Native.Open(plugin).HasEffects && ThemeProject.Open(plugin).Stage == null, "remove stage");
        session.Commit(session.Current with { Stage = stage });
        session.Save(plugin);
        foreach (var file in new[] { ThemeProject.DraftPath(plugin), plugin })
        {
            using (var zip = ZipFile.Open(file, ZipArchiveMode.Update))
            {
                zip.GetEntry("stage.novafx")!.Delete();
                using var entry = zip.CreateEntry("stage.novafx").Open();
                entry.Write(edited.Data);
            }
            Reject(() => ThemeProject.Open(plugin));
        }
        Reject(() => Native.Open(plugin));
    }
}
