using NovaStudio;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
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
        static int RowCount(StageEffect.Op op) => op.Name switch
        {
            "wake" => 0, // Separate two-column grid.
            "halo" => 4,
            "wave" when op.Args.Length == 8 => 4,
            _ => 1
        };
        Check(fields.Length == stage.Operations.Sum(RowCount), "stage parameter rows");
        Check(WakeFields(editor).Length == stage.Operations.Count(op => op.Name == "wake") * 8, "wake parameter controls");
        int index = Array.FindIndex(stage.Operations, op => op.Name == "gather");
        if (index >= 0)
        {
            int threshold = stage.Operations[index].Args[6] % 128 + 1;
            var field = fields[stage.Operations.Take(index).Sum(RowCount)];
            SetStageField(editor, field, threshold.ToString());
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

    private static TextBox[] WakeFields(Editor editor) => editor.Properties.Children.OfType<UniformGrid>()
        .SelectMany(grid => grid.Children.OfType<DockPanel>()).SelectMany(row => row.Children.OfType<TextBox>()).ToArray();

    private static void SetStageField(Editor editor, TextBox field, string text)
    {
        field.Text = text;
        field.RaiseEvent(new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice, 0, field, editor.CanvasView)
            { RoutedEvent = Keyboard.LostKeyboardFocusEvent });
    }

    private static void TestWake(string root, Document doc)
    {
        const string header = "NOVASTAGE 1\r\nheight 107\n";
        const string wake = "wake -512 512 10 1 100 1 0 16777215";
        const string field = "ripple 0 0 0 1 1024\nsparkle 0 0 0 1 1024";
        var bytes = Encoding.ASCII.GetBytes(header + wake + "\r\n");
        var path = Path.Combine(root, "wake.novafx");
        File.WriteAllBytes(path, bytes);
        var effect = StageEffect.TryImport(path)!;
        Check(effect.Data.SequenceEqual(bytes) && effect.Operations.Single().Layer == 0, "wake import without a layer");
        var maxima = new StageEffect(Encoding.ASCII.GetBytes(header + "sparkle 0 0 0 1 1024\nripple 0 0 0 1 928\n" +
            "wake 512 -512 300 64 3000 96 16777215 0"));
        Check(maxima.Operations[^1].Args[6] == 0xffffff, "wake upper bounds and exact shared particle budget");
        foreach (string invalid in new[] { wake + "\n" + wake, field + "\n" + wake, wake + "\n" + field,
            wake + " 0", "wake 0 0 100 8 500 6 0", "wake 0 0 100 8 500 6 0 #abcdef" })
            Reject(() => new StageEffect(Encoding.ASCII.GetBytes(header + invalid)));
        foreach (var (index, low, high) in new[] { (0, -512, 512), (1, -512, 512), (2, 10, 300), (3, 1, 64),
            (4, 100, 3000), (5, 1, 96), (6, 0, 0xffffff), (7, 0, 0xffffff) })
        {
            Reject(() => effect.WithValue(0, index, low - 1));
            Reject(() => effect.WithValue(0, index, high + 1));
        }

        var editor = new Editor(doc with { Stage = effect });
        editor.SelectItem(Editor.StageStyle);
        var fields = WakeFields(editor);
        Check(fields.Length == 8 && fields[6].Text == "#000000" && fields[7].Text == "#FFFFFF", "wake RGB display");
        SetStageField(editor, fields[6], "#00FFFFFF");
        SetStageField(editor, fields[4], "99");
        Check(fields[6].Text == "#000000" && fields[4].Text == "100" && !editor.Work.Dirty, "invalid wake parameters restored");
        string[] values = ["-2", "3", "140", "12", "750", "22", "#00ccff", "#FFCC00"];
        foreach (var (index, value) in values.Index()) SetStageField(editor, fields[index], value);
        var expected = Encoding.ASCII.GetBytes(header + "wake -2 3 140 12 750 22 52479 16763904\r\n");
        Check(editor.Work.Current.Stage!.Data.SequenceEqual(expected), "edit all wake parameters and encode decimal colors");
        string plugin = Path.Combine(root, "wake.novaplugin");
        editor.Work.Save(plugin);
        Check(Native.Open(plugin).Stage!.Data.SequenceEqual(expected) && ThemeProject.Open(plugin).Stage!.Data.SequenceEqual(expected),
            "edited wake survives package and draft export");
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
        TestHalo(root, doc);
        TestWaveNotes(root, doc);
        TestMeterPlacement(root, doc);
        TestWake(root, doc);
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

    private static void TestHalo(string root, Document sample)
    {
        const string header = "NOVASTAGE 1\nheight 107\n";
        const string body = "pulse 61 45 25 510\nhalo 61 45 25  1400 32 92\r\n";
        var source = Path.Combine(root, "halo.novafx");
        File.WriteAllBytes(source, Encoding.ASCII.GetBytes(header + body));
        var stage = StageEffect.TryImport(source)!;
        Check(stage.Operations[0].Args.Length == 4 && stage.Operations[1].Args is [61, 45, 25, 1400, 32, 92]
            && stage.Operations[1].Layer == 0, "pulse and halo import independently");
        var limits = new StageEffect(Encoding.ASCII.GetBytes(header + "sparkle 0 0 0 1 1024\nripple 0 0 0 1 1024\n" +
            "halo -512 512 1 50 1 2\nhalo 512 -512 128 60000 99 100"));
        Check(limits.Operations.Length == 4, "multiple halos at bounds consume no particle budget");
        foreach (string invalid in new[] { "halo 61 45 25 1400 32", "halo 61 45 25 1400 32 92 0",
            "halo -513 45 25 1400 32 92", "halo 61 513 25 1400 32 92", "halo 61 45 0 1400 32 92",
            "halo 61 45 129 1400 32 92", "halo 61 45 25 49 32 92", "halo 61 45 25 60001 32 92",
            "halo 61 45 25 1400 0 92", "halo 61 45 25 1400 32 101", "halo 61 45 25 1400 32 32", "halo 61 45 25 1400 92 32" })
            Reject(() => new StageEffect(Encoding.ASCII.GetBytes(header + invalid)));
        var editor = new Editor(sample with { Stage = stage });
        editor.SelectItem(Editor.StageStyle);
        var fields = editor.Properties.Children.OfType<DockPanel>().SelectMany(row => row.Children.OfType<TextBox>()).ToArray();
        Check(fields.Select(f => f.Text).SequenceEqual(["510", "25", "1400", "32", "92"]), "pulse and halo inspector fields");
        SetStageField(editor, fields[3], "92");
        SetStageField(editor, fields[4], "31");
        Check(fields[3].Text == "32" && fields[4].Text == "92" && !editor.Work.Dirty, "restore invalid brightness edits");
        SetStageField(editor, fields[1], "24");
        SetStageField(editor, fields[2], "1900");
        SetStageField(editor, fields[3], "42");
        SetStageField(editor, fields[4], "98");
        var expected = Encoding.ASCII.GetBytes(header + body.Replace("25  1400 32 92", "24  1900 42 98"));
        Check(editor.Work.Current.Stage!.Data.SequenceEqual(expected), "edit halo while preserving pulse and spacing");
        string plugin = Path.Combine(root, "halo.novaplugin");
        editor.Work.Save(plugin);
        Check(Native.Open(plugin).Stage!.Data.SequenceEqual(expected) && ThemeProject.Open(plugin).Stage!.Data.SequenceEqual(expected),
            "halo parameters survive package and draft export");
    }

    private static void TestWaveNotes(string root, Document sample)
    {
        const string header = "NOVASTAGE 1\nheight 107\n";
        const string body = "wave 84 86 51 7 32\nwave 84 86 51 7 32  8 11 2\r\n";
        var path = Path.Combine(root, "notes.novafx");
        File.WriteAllBytes(path, Encoding.ASCII.GetBytes(header + body));
        var stage = StageEffect.TryImport(path)!;
        Check(stage.Operations[0].Args.Length == 5 && stage.Operations[1].Args is [84, 86, 51, 7, 32, 8, 11, 2],
            "optional wave note parameters");
        var bounds = new StageEffect(Encoding.ASCII.GetBytes(header + "wave 0 0 -512 1 1 1 4 1\nwave 512 512 512 128 256 128 32 128"));
        Check(bounds.Operations.Length == 2, "wave note lower and upper bounds");
        foreach (string invalid in new[] { "wave 84 86 51 7 32 8", "wave 84 86 51 7 32 8 11", "wave 84 86 51 7 32 8 11 2 1",
            "wave 84 86 51 7 32 0 11 2", "wave 84 86 51 7 32 129 11 2", "wave 84 86 51 7 32 8 3 2",
            "wave 84 86 51 7 32 8 33 2", "wave 84 86 51 7 32 8 11 0", "wave 84 86 51 7 32 8 11 129",
            "wave -1 86 51 7 32 8 11 2", "wave 84 86 51 0 32 8 11 2", "wave 84 86 51 7 257 8 11 2" })
            Reject(() => new StageEffect(Encoding.ASCII.GetBytes(header + invalid)));
        var editor = new Editor(sample with { Stage = stage });
        editor.SelectItem(Editor.StageStyle);
        var fields = editor.Properties.Children.OfType<DockPanel>().SelectMany(row => row.Children.OfType<TextBox>()).ToArray();
        Check(fields.Select(f => f.Text).SequenceEqual(["7", "7", "8", "11", "2"]), "wave controls follow optional arguments");
        SetStageField(editor, fields[2], "129");
        SetStageField(editor, fields[3], "3");
        SetStageField(editor, fields[4], "0");
        Check(fields[2].Text == "8" && fields[3].Text == "11" && fields[4].Text == "2" && !editor.Work.Dirty,
            "invalid note edits roll back");
        SetStageField(editor, fields[1], "5");
        SetStageField(editor, fields[2], "18");
        SetStageField(editor, fields[3], "12");
        SetStageField(editor, fields[4], "3");
        var expected = Encoding.ASCII.GetBytes(header + body.Replace("7 32  8 11 2", "5 32  18 12 3"));
        Check(editor.Work.Current.Stage!.Data.SequenceEqual(expected), "edit all note parameters without touching legacy wave");
        string plugin = Path.Combine(root, "notes.novaplugin");
        editor.Work.Save(plugin);
        Check(Native.Open(plugin).Stage!.Data.SequenceEqual(expected) && ThemeProject.Open(plugin).Stage!.Data.SequenceEqual(expected),
            "wave note parameters survive package and draft export");
    }

    private static void TestMeterPlacement(string root, Document sample)
    {
        const string header = "NOVASTAGE 1\nheight 107\n";
        const string body = "meter 0 98 68 7 16 1\nmeter -512 512 1 512 128 1 0\n" +
            "meter 512 -512 512 1 1 0 1\nmeter 0 0 68 7  16 1 1\r\n";
        var source = Path.Combine(root, "meter.novafx");
        File.WriteAllBytes(source, Encoding.ASCII.GetBytes(header + body));
        var stage = StageEffect.TryImport(source)!;
        Check(stage.Operations[0].Args.Length == 6 && stage.Operations[1].Args[6] == 0 &&
            stage.Operations[2].Args[6] == 1 && stage.Operations[3].Args[6] == 1, "meter default, explicit top and between rows");
        foreach (string invalid in new[] { "meter 0 0 68 7 16", "meter 0 0 68 7 16 1 -1", "meter 0 0 68 7 16 1 2",
            "meter 0 0 68 7 16 1 0 1", "meter 0 0 68 7 16 2 1", "meter 0 513 68 7 16 1 1" })
            Reject(() => new StageEffect(Encoding.ASCII.GetBytes(header + invalid)));
        var editor = new Editor(sample with { Stage = stage });
        editor.SelectItem(Editor.StageStyle);
        var fields = editor.Properties.Children.OfType<DockPanel>().SelectMany(row => row.Children.OfType<TextBox>()).ToArray();
        Check(fields.Length == 4 && fields[0].Text == fields[3].Text, "meter step editor accepts all placements");
        SetStageField(editor, fields[3], "24");
        var expected = Encoding.ASCII.GetBytes(header + body.Replace("  16 ", "  24 "));
        Check(editor.Work.Current.Stage!.Data.SequenceEqual(expected), "editing steps preserves anchors and legacy bytes");
        string plugin = Path.Combine(root, "meter.novaplugin");
        editor.Work.Save(plugin);
        Check(Native.Open(plugin).Stage!.Data.SequenceEqual(expected) && ThemeProject.Open(plugin).Stage!.Data.SequenceEqual(expected),
            "meter placement survives package and draft export");
    }
}
