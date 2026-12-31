using NovaStudio;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

internal static partial class Program
{
    static class CanvasEditingTests
    {
        internal static void Run(string dir)
        {
            var doc = Editor.LoadPanelSample("rail");
            var editor = new Editor(doc);
            var canvas = editor.CanvasView;
            Render(editor.Surface, 1194, 717);
            var frame = doc.Frame!;
            var initial = frame.Slice!;
            var point = canvas.Screen(canvas.Frame.TopLeft + new Vector(2, 2));
            Check(canvas.PickPart(point) && editor.Properties.Children.OfType<SliceView>().Count() == 1,
                "canvas selects imported frame and displays editable cuts");
            var field = editor.Properties.Children.OfType<UniformGrid>().SelectMany(g => g.Children.OfType<DockPanel>())
                .SelectMany(cell => cell.Children.OfType<TextBox>())
                .Single(t => AutomationProperties.GetName(t) == "九宫格切片左");
            void Edit(int n)
            {
                field.Text = n.ToString();
                field.RaiseEvent(new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice, 0, field, canvas)
                    { RoutedEvent = Keyboard.LostKeyboardFocusEvent });
            }
            int max = frame.Corner[2] - initial[2] - 1;
            Edit(max + 1);
            Check(editor.Work.Current.Frame!.Slice!.SequenceEqual(initial) &&
                field.Text == initial[0].ToString(), "frame cuts require at least one center pixel");
            Edit(max);
            Check(editor.Work.Current.Frame!.Slice![0] == max && frame.Slice![0] != max &&
                editor.Work.Current.Frame.Asset == frame.Asset, "frame cuts retain the original artwork");
            editor.UndoButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(editor.Work.Current.Frame!.Slice!.SequenceEqual(initial), "undo frame cuts");
            editor.RedoButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var path = Path.Combine(dir, "frame-cuts.novaplugin");
            editor.Work.Save(path);
            foreach (var opened in new[] { Native.Open(path), ThemeProject.Open(path) })
                Check(opened.Frame!.Slice![0] == max && opened.Frame.Slice[1..].SequenceEqual(initial[1..]) &&
                    opened.Frame.Asset == frame.Asset, "frame cuts survive draft and plugin round trip");
            if (canvas.Official is { V2: true } layout)
            {
                var focus = layout.Chips.Single(c => c.Focused);
                Check(canvas.PickPart(canvas.Screen(Center(focus.Rect))) &&
                    editor.Properties.Children.OfType<SliceView>().Count() == 1 && editor.Work.Current.Frame!.Slice![0] == max,
                    "right click switches from frame to component without editing it");
                CheckParts(doc);
            }
            editor.Close();
        }

        private static Point Center(double[] r) => new(r[0] + r[2] / 2, r[1] + r[3] / 2);

        private static void CheckParts(Document sample)
        {
            var canvas = new Preview { Playing = false };
            string? selected = null;
            canvas.ComponentPicked += slot => selected = slot;
            var blank = Artwork.Blank();
            var id = sample.Components["chip_focus_skin"].Asset;
            var chips = ComponentArt.Put(blank, "chip_skin", sample.Assets[id]);
            var shared = ComponentArt.Put(chips, "chip_focus_skin", sample.Assets[id]);
            void Pick(double[] rect, string key)
            {
                selected = null;
                Check(canvas.PickPart(canvas.Screen(Center(rect))) && selected == key, "pick " + key);
            }
            foreach (int scene in new[] { 9, 3, 6 })
            {
                canvas.Set(shared, Editor.Parts, scene, false);
                Render(canvas, scene == 6 ? 320 : 820, 450);
                var view = canvas.Official!;
                Pick(view.Input, "preedit_skin");
                Pick(view.CandidateList!, "candidates_skin");
                foreach (var chip in view.Chips) Pick(chip.Rect, chip.Focused ? "chip_focus_skin" : "chip_skin");
                Check(ReferenceEquals(view, canvas.Official), "picking a component preserves preview focus");
            }
            canvas.Set(blank, Editor.Parts, 9, false);
            Render(canvas, 510, 330);
            var layout = canvas.Official!;
            foreach (var chip in layout.Chips) Pick(chip.Rect, Document.ComponentKeys[chip.Tone + 3]);
            Check(canvas.SelectPreviewWord(canvas.Screen(Center(layout.Chips[1].Rect))) &&
                canvas.Official!.Chips[1].Focused, "left click still changes the selected word");
            canvas.Set(Editor.LoadPanelSample("memo"), Editor.Parts, 10, false);
            Render(canvas, 600, 380);
            Pick(canvas.Official!.Chips.Single(c => c.Focused).Rect, "chip_focus_skin");
            Check(!canvas.PickPart(new Point(0, 0)), "ignore clicks outside the rendered skin");
        }
    }
}
