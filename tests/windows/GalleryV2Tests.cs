using NovaStudio;
using System.IO;
using System.IO.Compression;
using System.Text.Json;

internal static partial class Program
{
    private static void SamePublicAssets(Document expected, Document actual)
    {
        Check(actual.Motion?.Hash == expected.Motion?.Hash &&
              actual.FocusDecoration?.Hash == expected.FocusDecoration?.Hash &&
              actual.Stage?.Hash == expected.Stage?.Hash, "all effect bytes preserved");
        Check(actual.Assets.Keys.ToHashSet().SetEquals(expected.Assets.Keys) &&
              actual.Layers.Select(l => l.Asset).SequenceEqual(expected.Layers.Select(l => l.Asset)),
              "same referenced artwork and layer order");
        Check(actual.SkinVersion == expected.SkinVersion && actual.Style.Panel == expected.Style.Panel &&
              actual.Components.Count == expected.Components.Count && actual.Components.All(p =>
                  expected.Components.TryGetValue(p.Key, out var other) && other.Asset == p.Value.Asset &&
                  other.Slice.SequenceEqual(p.Value.Slice) && other.Padding.SequenceEqual(p.Value.Padding) &&
                  other.Opacity == p.Value.Opacity), "all component slots and layout");
    }

    private static void TestDesignSchemas(string dir)
    {
        var root = Directory.CreateDirectory(Path.Combine(dir, "public-formats")).FullName;
        const string name = "examples/demo/design.json";
        byte[] Encode(PublicDesign item) => JsonSerializer.SerializeToUtf8Bytes(item, PublicDesign.Json);
        PublicDesign RoundTrip(Document doc, int schema, string kind)
        {
            var items = new Dictionary<string, byte[]>();
            var product = doc with { Origin = new("sample", "", "1.2.3", []) };
            var design = PublicDesign.Create(doc, product, [], "examples/demo/", items.Add);
            var parsed = PublicDesign.Parse(Encode(design), name);
            Check(parsed.Schema == schema && parsed.Kind == kind, "automatic gallery format " + kind);
            Check(items.Count == parsed.Images.Count + (parsed.Effects?.Count ?? 0), "only referenced public assets");
            SamePublicAssets(doc, parsed.Restore((p, _) => items[p], true));
            return parsed;
        }
        RoundTrip(Artwork.Blank(), 1, "basic");
        var legacy = RoundTrip(Artwork.Sample(), 1, "static");
        Check(!System.Text.Encoding.UTF8.GetString(Encode(legacy)).Contains("\"effects\""), "v1 JSON unchanged");
        var panel = RoundTrip(Editor.LoadPanelSample("rail"), 2, "static");
        Reject(() => PublicDesign.Parse(Encode(panel with { Effects = [] }), name));
        if (!Native.TargetsAvailable) return;
        var demo = Editor.LoadPanelSample("aurora");
        var full = demo with
        {
            Frame = demo.Frame! with { Padding = [2, 16, 2, 2] },
            Stage = new StageEffect("NOVASTAGE 1\nheight 16\nmeter 0 10 50 6 16 1"u8.ToArray())
        };
        var complete = RoundTrip(full, 2, "motion");
        Check(complete.Effects?.Count == 3, "all attachment roles");
        RoundTrip(Artwork.Blank() with { Motion = full.Motion }, 2, "motion");
        var single = RoundTrip(full with { Motion = null, FocusDecoration = null }, 2, "motion");
        var stage = single.Effects!["stage"];
        Reject(() => PublicDesign.Parse(Encode(single with { Schema = 1 }), name));
        foreach (string invalidPath in new[] { "../stage.novafx", "examples/other/effects/stage.novafx",
            "examples/demo/effects/focus.novafx", "materials/stage.novafx" })
            Reject(() => PublicDesign.Parse(Encode(single with
                { Effects = new() { ["stage"] = stage with { Path = invalidPath } } }), name));
        Reject(() => single.Restore((path, _) => path == stage.Path ? [0] :
            full.Assets[single.Images.Single(i => i.Value == path).Key], false));

        var path = Path.Combine(root, "motion.novaplugin");
        Native.Save(full, path);
        var saved = Native.Open(path);
        var plan = SubmissionPlan.Scan(path);
        Check(plan.MotionCount == 1 && !plan.RelayCases.Any(), "motion is community only");
        var info = new SubmissionInfo("demo", "Test", "test sample", "1.0.0", "test", "CC0-1.0", true, false, false);
        Reject(() => plan.Build(Path.Combine(root, "refuse.zip"), info with { Official = true }));
        var pack = plan.Build(Path.Combine(root, "public.zip"), info);
        Check(pack.Official.Count == 0, "no implicit official submission");
        TestGalleryV2Submission(root, path, saved, info, pack);
        var output = Path.Combine(root, "clean");
        ZipFile.ExtractToDirectory(pack.Archive, output);
        var file = Path.Combine(output, "examples", "motion", "design.json");
        var opened = PublicDesign.Open(file);
        SamePublicAssets(saved, opened);
        Check(opened.Parent == new DesignParent(saved.Id, PublicFile.Digest(file)), "v2 attribution");
        var local = Directory.CreateDirectory(Path.Combine(output, ".nova", "variants")).FullName;
        File.WriteAllText(Path.Combine(local, PublicFile.Digest(file) + ".sha256"), "broken private file");
        SamePublicAssets(saved, PublicDesign.Open(file));
        var second = SubmissionPlan.Scan(output).Build(Path.Combine(root, "repacked.zip"), null);
        using (var zip = ZipFile.OpenRead(second.Archive))
            Check(zip.Entries.Count(e => e.Name.EndsWith(".novafx")) == 3 &&
                  !zip.Entries.Any(e => e.FullName.Contains(".nova/") || e.Name.EndsWith(".novaplugin")), "clean repack");
        var effect = Path.Combine(Path.GetDirectoryName(file)!, "effects", "stage.novafx");
        File.AppendAllText(effect, "\n");
        Reject(() => PublicDesign.Open(file));
        Reject(() => SubmissionPlan.Scan(output));
    }

    private static void TestGalleryV2Submission(string root, string path, Document saved, SubmissionInfo info,
        SubmissionBundle community)
    {
        var mixed = ThemeProject.Create(root, "mixed");
        File.Copy(path, Path.Combine(mixed, "examples", "motion.novaplugin"));
        var legacy = Native.Save(Artwork.Sample(), Path.Combine(mixed, "examples", "legacy.novaplugin"));
        var plan = SubmissionPlan.Scan(mixed);
        Check(plan.RelayCases.Single().Doc.Id == legacy.Id, "only the legacy case can be nominated");
        Reject(() => plan.Build(Path.Combine(root, "mixed-invalid.zip"),
            info with { Official = true, OfficialIds = [saved.Id] }));
        var partial = plan.Build(Path.Combine(root, "mixed.zip"),
            info with { Official = true, OfficialIds = [legacy.Id] });
        Check(partial.Official.Single().Id == legacy.Id, "mixed relay scope");

        Task.Run(async () =>
        {
            async Task Send(SubmissionBundle bundle, bool relay)
            {
                var stub = new GitHubStub();
                using var http = new System.Net.Http.HttpClient(stub);
                var auth = new GitHubAuth("studio-test-client", http, root, (_, _) => Task.CompletedTask);
                var user = await auth.SignIn(_ => { }, default);
                var service = new SubmissionService(auth);
                int pr = await service.SubmitAsync(user, "test-theme", bundle, _ => { }, default);
                auth.Forget();
                Check(pr == 81 && stub.Pulls == 1 && stub.Folder == "skins/test-theme", "V2 community PR");
                using var manifest = JsonDocument.Parse(stub.Files["theme.json"]);
                var consent = manifest.RootElement.GetProperty("submission");
                var jobs = consent.GetProperty("plugins");
                Check(consent.GetProperty("githubUserId").GetInt64() == user.Id &&
                    consent.GetProperty("authorized").GetBoolean() &&
                    consent.GetProperty("communitySha256").GetString() == bundle.Sha256 &&
                    consent.GetProperty("official").GetBoolean() == relay &&
                    jobs.GetArrayLength() == (relay ? 1 : 0) && (!relay || jobs[0].GetProperty("id").GetString() == legacy.Id),
                    "V2 upload preserves community consent and exact relay scope");
                Check(stub.Files.Keys.Count(n => n.EndsWith(".novafx")) == 3 &&
                    !stub.Files.Keys.Any(n => n.Contains(".nova/") || n.EndsWith(".novaplugin")),
                    "only public attachments uploaded");
                const string prefix = "examples/motion/effects/";
                Check(stub.Files[prefix + "motion.novafx"].SequenceEqual(saved.Motion!.Data) &&
                    stub.Files[prefix + "focus.novafx"].SequenceEqual(saved.FocusDecoration!.Data) &&
                    stub.Files[prefix + "stage.novafx"].SequenceEqual(saved.Stage!.Data), "V2 effect bytes on GitHub");
            }
            await Send(community, false);
            await Send(partial, true);
        }).GetAwaiter().GetResult();
    }

    // Exercise the pinned catalog, both download paths and the editor with no private files in the fixture.
    private static void TestPublicGalleryV2(string galleryRoot, string package, string dir)
    {
        var source = Native.Open(package);
        var store = new GalleryStore(Path.Combine(dir, "clean-cache"), (uri, _, _) =>
        {
            var rel = Uri.UnescapeDataString(string.Join("", uri.Segments.Skip(4)));
            return Task.FromResult(File.ReadAllBytes(Path.Combine(galleryRoot, rel)));
        });
        store.Refresh().GetAwaiter().GetResult();
        var index = store.Current!;
        var theme = index.Themes.Single(t => t.Examples.Any(e => e.Id == source.Id));
        var sample = theme.Examples.Single(e => e.Id == source.Id);
        Check(sample.Kind == "motion", "motion listed in gallery");
        var loaded = store.OpenExample(index, theme, sample, default).GetAwaiter().GetResult();
        Check(loaded.Parent == new DesignParent(source.Id, sample.File.Sha256), "direct open records original");
        SamePublicAssets(source, loaded);
        var archive = Path.Combine(dir, "download.zip");
        store.GetPack(index, theme, archive, null, default).GetAwaiter().GetResult();
        var clean = Path.Combine(dir, "extracted");
        ZipFile.ExtractToDirectory(archive, clean);
        Check(!Directory.Exists(Path.Combine(clean, ".nova")) &&
            !Directory.EnumerateFiles(clean, "*.novaplugin", SearchOption.AllDirectories).Any(), "no private variant");
        var throughEditor = OpenThemePreview(Path.Combine(clean, "theme.json"));
        SamePublicAssets(source, throughEditor!);
        var path = Path.Combine(clean, sample.File.Path);
        var design = PublicDesign.Open(path, true);
        SamePublicAssets(source, design);
        Check(design.Id == source.Id && design.Author == source.Author && design.License == source.License,
            "credits and ID preserved");
        var output = Path.Combine(dir, "roundtrip.novaplugin");
        Native.Save(design, output);
        SamePublicAssets(source, Native.Open(output));
        TestStagePackage(output, Path.Combine(dir, "edition.novaplugin"));
    }
}
