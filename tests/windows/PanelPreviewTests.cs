using NovaStudio;
using System.Windows;

internal static partial class Program
{
    static void PanelPreviewTests()
    {
        var view = new Preview { Playing = false };
        var plain = Artwork.Blank();
        view.Set(plain, -4, 9, false);
        if (view.Official is not { V2: true }) return; // Optional nova-ui / older cores.
        TestReview();
        var style = plain.Style with { Panel = new(Mode: "classic", CandidateContainer: "card", ChipBorder: 1.5) };
        var doc = plain with { Style = style };
        view.Set(doc, -4, 9, false);
        Render(view, 840, 480);
        var panel = view.Official!;
        Check(panel.Chips.Select(c => c.Tone).Order().SequenceEqual([0, 1, 2, 3, 4]) &&
            panel.Strokes.Any(s => s.Width == 1.5), "five native tones and stroke widths");
        Check(view.CanCycle && panel.CandidateList != null, "interactive alternatives without decoration");
        var alt = Display.Bounds(panel.Hits.Single(h => h.IsAlternative && h.Value == 2).Rect);
        Check(view.SelectPreviewWord(view.Screen(alt.TopLeft + new Vector(alt.Width / 2, alt.Height / 2))) &&
            view.Official!.Runs.Count(r => r.Text == "周沫") == 2, "alternative updates the simulated word");
        view.CycleCandidate();
        Check(view.Official!.Chips[1].Focused && !view.Official.Chips[0].Focused, "simulated word focus advances");
        var shortPanel = new Rect();
        foreach (int scene in new[] { 0, 1, 2, 3, 6, 10 })
        {
            view.Set(doc, -4, scene, false);
            Render(view, 720, 420);
            Check(view.Official != null && view.Official.Upward == (scene == 3), $"direction in scene {scene}");
            if (scene == 0) shortPanel = view.PanelRegion;
            if (scene == 1) Check(view.PanelRegion.Width > shortPanel.Width, "longer spelling widens preview");
            if (scene == 6) Check(view.Official!.Chips.Select(c => c.Rect[1]).Distinct().Count() > 1,
                "narrow preview wraps the main sentence");
        }

        var box = style with { Panel = new(Mode: "input_box", CandidateDirection: "horizontal",
            Highlight: "border", ChipFill: "tint", CardBorder: 2) };
        view.Set(doc with { Style = box }, -4, 10, false);
        panel = view.Official!;
        Check(panel.Backdrop != null && panel.Tints.Length > 0 && panel.Strokes.Any(s => s.Width == 2) &&
            string.Concat(panel.Runs.Select(r => r.Text)).Contains("15:30"), "mixed input, tints and card border");
        Check(panel.Hits.Where(h => h.IsAlternative).Select(h => h.Rect[1]).Distinct().Count() == 1,
            "horizontal candidate direction");

        var sample = Artwork.Sample();
        var id = sample.Frame!.Asset;
        var part = new ComponentData(id, [1, 1, 1, 1], [2, 3, 2, 3], 70);
        var skin = doc with
        {
            Components = new() { ["preedit_skin"] = part, ["candidates_skin"] = part,
                ["chip_skin"] = part, ["chip_focus_skin"] = part with { Opacity = 95 } },
            Frameless = new FrameData { MinWidth = 512, Layout = "layered" },
            Assets = new() { [id] = sample.Assets[id] }
        };
        view.Set(skin, -5, 9, false);
        Render(view, 840, 480);
        panel = view.Official!;
        Check(view.Frame.Width >= 512 && panel.Patches.Length == 7 * 9 && panel.Replaces == 0xfe,
            "frameless component geometry, default chip fallback and replacement bits");
        Check(panel.Patches.Count(p => p.Opacity == .95) == 9 && panel.Patches.All(p => p.Image == 0),
            "focused slot overrides shared fallback without duplicating its image");
        Check(panel.Boxes.Any(b => b.Role == 7 && panel.Suppresses(b)) &&
              !panel.Suppresses(new Display.Box([0, 0, 1, 1], 0, 0, 0)), "retain generic highlights");
        int decodes = view.Decodes;
        view.CycleCandidate();
        Render(view, 840, 480);
        Check(view.Decodes == decodes && view.Official!.Chips[1].Focused, "no component image reload on focus");
        view.Set(skin, -5, 8, false);
        Check(view.Official!.Chips.Length == 0 && (view.Official.Replaces & 0xfc) == 0,
            "status does not consume absent candidate or chip slots");
        Check(Preview.Poster(skin).Length > 100, "component-only exported poster");

        if (!Native.EffectsAvailable) return;
        SkinEffect Effect(string options) => new([
            .."NOVAFX 1\nanchor=background\ncolumns=1\ndurations=100\n"u8,
            ..System.Text.Encoding.ASCII.GetBytes(options + "\n\n"), ..sample.Assets[id]]);
        var fixedBand = Effect("band_height=48");
        view.Set(plain with { Motion = fixedBand }, -5, 3, false);
        Render(view, 840, 480);
        var bounds = view.PanelRegion;
        var down = fixedBand.Sample(bounds, 0, 0);
        var up = fixedBand.Sample(bounds, 0, 0, true);
        Check(view.Official?.Upward == true && view.Official.CandidateList != null &&
              down.Destination.Top == bounds.Top && up.Destination.Bottom == bounds.Bottom &&
              down.Destination.Height == 48 && up.Destination.Size == down.Destination.Size,
            "expanded candidates extend past the fixed background on either side");
        var viewport = Effect("band_height=3\nviewport=1");
        var crop = new Rect(0, 0, 3.75, 4.5);
        down = viewport.Sample(crop, 0, 0);
        up = viewport.Sample(crop, 0, 0, true);
        Check(down.SourceRect.Y > up.SourceRect.Y && up.SourceRect.Size == crop.Size &&
              up.Destination == crop && down.Destination == crop, "viewport preserves fractional 1:1 source edges");
    }
}
