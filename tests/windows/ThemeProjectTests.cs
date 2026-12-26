using NovaStudio;
using System.IO;
using System.IO.Compression;

internal static partial class Program
{
    static void TestProjects(Document sample, string dir)
    {
        var root = ThemeProject.Create(dir, "向日葵");
        var folder = Path.Combine(root, "examples");
        var path = Path.Combine(folder, "花朵.novaplugin");
        var preview = Path.ChangeExtension(path, ".png");
        var edited = Artwork.Flip(Artwork.Replace(sample, 1, sample.Layers[1] with { Opacity = 0 }), 0);
        edited = Artwork.Replace(edited, 0, edited.Layers[0] with { Angle = 17.8, X = 6.5, Opacity = 0.45 });
        var session = new Session(edited);
        var lib = new Library(session);
        lib.Scan(root);
        lib.Save(path);
        Check(lib.Folder == folder && lib.Files.Single() == path && File.Exists(preview), "theme folder, plugin, preview");
        Check(Native.Open(path).Layers is [{ Mirrored: false, Opacity: 1 }], "only visible layers compiled");
        var original = Native.Open(path).Origin!;
        var other = new Library(new Session(Artwork.Blank()));
        other.Open(path);
        var restored = other.Selected.Current;
        Check(restored.Layers.SequenceEqual(edited.Layers) && restored.Style.Rows == edited.Style.Rows &&
            restored.Assets.Keys.Order().SequenceEqual(edited.Assets.Keys.Order()) && restored.Frame!.Corner.SequenceEqual(sample.Frame!.Corner),
            "draft restores original PNG, sampling, hidden, mirror, opacity and fractional coordinates");
        var backup = File.ReadAllBytes(path);
        lib.Save();
        Check(File.ReadAllBytes(path).SequenceEqual(backup), "save unchanged is byte stable");
        var custom = sample.Assets[sample.Frame!.Asset];
        File.WriteAllBytes(preview, custom);
        session.Commit(Artwork.Blank() with { Id = edited.Id });
        lib.Save();
        var plain = Native.Open(path);
        Check(plain.Frame == null && plain.Origin!.Id != original.Id && File.ReadAllBytes(preview).SequenceEqual(custom),
            "automatic variant, preserves custom preview");
        session.Commit(edited);
        lib.Save();
        Check(Native.Open(path).Origin!.Id == original.Id, "static ID reused after format change");
        var valid = File.ReadAllBytes(path);
        var pending = (edited with { Frame = null }).Pruned();
        session.Commit(pending);
        lib.Save();
        Check(!session.Dirty && session.Pending && File.ReadAllBytes(path).SequenceEqual(valid) &&
            ThemeProject.Open(path).Frame == null, "pending draft retained, previous plugin intact");
        Reject(() => SubmissionPlan.Scan(root));
        Reject(() => lib.ApplySaved());
        session.Commit(edited);
        lib.Save();
        var second = Path.Combine(folder, "晚霞.novaplugin");
        lib.SaveAs(second);
        Check(ThemeProject.Open(second).Origin!.Id != original.Id, "independent ID");
        var mats = Directory.CreateDirectory(Path.Combine(root, "materials", "花瓣", "备用")).FullName;
        File.WriteAllBytes(Path.Combine(mats, "花.png"), custom);
        var reference = Path.Combine(root, "references");
        File.WriteAllBytes(Path.Combine(reference, "原画.png"), custom);
        Reject(() => SubmissionPlan.Scan(root));
        File.WriteAllText(Path.Combine(reference, "README.md"), "原作者　工坊测试。授权　可再分发。");
        var problem = Path.Combine(mats, "fake.gif");
        File.WriteAllBytes(problem, custom);
        Reject(() => SubmissionPlan.Scan(root));
        File.Delete(problem);
        var extra = Path.Combine(reference, "other.txt");
        File.WriteAllText(extra, "not an image");
        Reject(() => SubmissionPlan.Scan(root));
        File.Delete(extra);
        var plan = SubmissionPlan.Scan(path);
        Check(plan.Materials == 1 && plan.Plugins.Count == 2, "recursive materials and paired examples");
        var dialog = new SubmissionDialog(plan, edited);
        dialog.Community.IsChecked = false;
        dialog.Official.IsChecked = true;
        Check(dialog.Community.IsChecked == true && !dialog.Community.IsEnabled && !dialog.Submit.IsEnabled, "official requires community, offline");
        dialog.Official.IsChecked = false;
        Check(dialog.Community.IsChecked == true && dialog.Community.IsEnabled, "community remains checked");
        dialog.Close();
        var info = new SubmissionInfo("花朵", "作者", "测试简介", "2.0.0", "原创", "CC0-1.0", true, true, true);
        var archive = Path.Combine(dir, "bundle.zip");
        Reject(() => plan.Build(archive, info with { Author = "" }));
        Reject(() => plan.Build(archive, info with { Authorized = false }));
        var first = plan.Versions.First();
        var registry = System.Text.Json.JsonSerializer.Serialize(new { plugins = new[] { new { id = first.Id, version = first.Version } } });
        Reject(() => plan.CheckVersions(info, registry));
        info = info with { Versions = new Dictionary<string, string> { [first.Id] = PluginVersion.Next(first.Version) } };
        plan.CheckVersions(info, registry);
        var pack = plan.Build(archive, info);
        Check(pack.Official.First().Version == info.Versions[first.Id] && pack.Official.Last().Version == plan.Versions.Last().Version,
            "independent official versions");
        var community = plan.Build(Path.Combine(dir, "only-community.zip"), info with { Official = false, Versions = null });
        Check(community.Official.Count == 0 && !Directory.Exists(Path.ChangeExtension(community.Archive, ".official")),
            "no official staging for community-only submission");
        Reject(() => plan.Build(archive, info));
        using (var zip = ZipFile.OpenRead(archive))
        {
            Check(zip.GetEntry("references/README.md") != null && zip.GetEntry("materials/花瓣/备用/花.png") != null &&
                zip.Entries.All(e => !e.FullName.Contains(".nova/") && !e.FullName.Contains("原画")), "only public assets, no private originals");
            Check(zip.Entries.All(e => !e.Name.EndsWith(".novaplugin")) && zip.Entries.Count(e => e.Name == "design.json") == 2,
                "only designs in community zip");
            Check(pack.Official.Count == 2 && pack.Official.All(o => o.Entry.EndsWith(".novaplugin") && File.Exists(o.Entry) && PublicFile.Digest(o.Entry) == o.Hash && ThemePackage.Open(o.Entry, true).Origin!.Version == o.Version),
                "official jobs contain individual plugins only");
        }
        if (Environment.GetEnvironmentVariable("STUDIO_PR_FIXTURE") is { Length: > 0 } staging)
        {
            Directory.CreateDirectory(staging);
            plan.Build(Path.Combine(staging, "test.zip"), info);
        }
        var extracted = Path.Combine(dir, "download");
        ZipFile.ExtractToDirectory(archive, extracted);
        var example = Path.Combine(extracted, "examples", "花朵", "design.json");
        var publicDoc = PublicDesign.Open(example);
        Check(publicDoc.Layers.Length == 1 && publicDoc.Style.Rows == edited.Style.Rows &&
            publicDoc.Frame!.Corner.SequenceEqual(edited.Frame!.Corner) && !publicDoc.Assets.ContainsKey(edited.Layers[1].Asset),
            "design references public corner and no hidden image");
        var derived = new Library(new Session(sample)) { DerivativesFolder = dir };
        derived.Scan(extracted);
        derived.Open(example);
        derived.Save();
        Check(derived.Selected.FileName == example && derived.Files.Count == 2, "open and save unchanged design");
        derived.Selected.Commit(publicDoc with { Title = "新创作" });
        derived.Save();
        Check(derived.Selected.FileName != example && derived.Selected.Current.Origin?.Id != publicDoc.Id &&
            derived.Selected.Current.Source.Contains(publicDoc.Id), "new project and attribution");
        var designText = File.ReadAllText(example);
        File.WriteAllText(example, designText.Replace("materials/", "../materials/"));
        Reject(() => PublicDesign.Open(example));
        File.WriteAllText(example, designText);
        lib.Selected.Commit(lib.Selected.Current with { Title = "修改" });
        lib.Save();
        Reject(() => plan.Build(Path.Combine(dir, "outdated.zip"), info));
        plan = SubmissionPlan.Scan(root);
        File.WriteAllText(Path.Combine(mats, "花.png"), "edited");
        Reject(() => plan.Build(Path.Combine(dir, "changed.zip"), info));
        var noProduct = ThemeProject.Create(dir, "单独草稿");
        var newFile = Path.Combine(noProduct, "examples", "草稿.novaplugin");
        var draft = new Session(pending);
        draft.Save(newFile);
        lib.Scan(noProduct);
        Check(!File.Exists(newFile) && lib.Files.Single() == newFile && ThemeProject.Open(newFile).Layers.Length == 2,
            "unsampled draft discoverable before first plugin");
        TestCollection(dir);
    }

    static void ConvertGallery(string input, string output)
    {
        if (Directory.Exists(output)) throw new InvalidDataException("请选择空的新目录。");
        Directory.CreateDirectory(output);
        foreach (string root in Directory.EnumerateDirectories(input))
        {
            var plan = SubmissionPlan.Scan(root);
            string stem = Path.Combine(output, Path.GetFileName(root));
            var bundle = plan.Build(stem + ".zip", null);
            ZipFile.ExtractToDirectory(bundle.Archive, stem);
            var converted = SubmissionPlan.Scan(stem);
            Check(converted.Materials == plan.Materials && converted.Designs.Count == plan.Plugins.Count, "conversion");
            foreach (var file in converted.Designs)
            {
                var doc = PublicDesign.Open(file.Path);
                var plugin = plan.Plugins.Single(p => Native.Open(p.Path).Origin!.Id == doc.Id);
                var before = Native.Open(plugin.Path);
                Check(doc.Title == before.Title && doc.Layers.Length == before.Layers.Length &&
                    doc.Style.Colors.SequenceEqual(before.Style.Colors) && doc.Assets.Keys.Order().SequenceEqual(before.Assets.Keys.Order()),
                    "round-trip " + doc.Title);
            }
            Console.WriteLine($"{converted.Title} · {converted.Designs.Count} designs, {converted.Materials} materials");
        }
    }

    static void TestCollection(string dir)
    {
        TestGalleryCache(dir);
        var local = Environment.GetEnvironmentVariable("STUDIO_GALLERY_PATH");
        if (string.IsNullOrEmpty(local)) return;
        var folder = Path.Combine(local, "skins");
        var store = new GalleryStore(Path.Combine(dir, "local-cache"), (url, _, _) =>
        {
            var name = Uri.UnescapeDataString(string.Join("", url.Segments.Skip(4)));
            return Task.FromResult(File.ReadAllBytes(Path.Combine(local, name)));
        });
        Gallery.Store = store;
        store.Refresh().GetAwaiter().GetResult();
        var themes = Directory.EnumerateDirectories(folder).Where(ThemeProject.IsRoot).Select(SubmissionPlan.Scan).ToArray();
        Check(themes.Length == store.Current!.Themes.Length &&
            themes.Sum(t => t.Materials) == store.Current.Themes.Sum(t => t.Materials), "gallery inventory");
        foreach (var theme in store.Current.Themes)
        {
            var archive = Path.Combine(dir, "local-" + theme.Id + ".zip");
            store.GetPack(store.Current, theme, archive, null, default).GetAwaiter().GetResult();
            if (Environment.GetEnvironmentVariable("STUDIO_GALLERY_EXPORT") is { Length: > 0 } output)
            {
                Directory.CreateDirectory(output);
                File.Copy(archive, Path.Combine(output, theme.Id + ".zip"));
            }
            using var zip = ZipFile.OpenRead(archive);
            Check(zip.Entries.All(e => !e.FullName.EndsWith(".novaplugin") && !e.FullName.Contains(".nova/")) &&
                zip.Entries.Count(e => e.Name == "design.json") == (store.Current.Schema == 2 ? theme.Examples.Length : 0),
                "public pack has only editable examples");
            Check(zip.GetEntry("theme.json") != null && zip.Entries.Count(e => e.FullName.StartsWith("materials/") &&
                e.Name.Length > 0) == theme.Materials, "all public material entries included");
        }
        foreach (var plan in themes)
        {
            string packagePath = Path.Combine(dir, Guid.NewGuid().ToString("N") + ".zip");
            var assets = plan.Build(packagePath, null);
            using (var localPack = ZipFile.OpenRead(packagePath))
            using (var stream = localPack.GetEntry("theme.json")!.Open())
            {
                var metadata = System.Text.Json.JsonDocument.Parse(stream);
                Check(metadata.RootElement.GetProperty("author").GetString() == plan.Credits!.Author, "local copy keeps display credit");
            }
            Check(assets.Official.Count == 0, "download archive never submits " + plan.Title);
            foreach (var plugin in plan.Plugins)
            {
                var doc = Native.Open(plugin.Path);
                Check(Gallery.Original(doc) != null, "catalog hash " + plugin.Name);
                string download = Path.Combine(dir, Guid.NewGuid().ToString("N") + ".novaplugin");
                File.Copy(plugin.Path, download);
                var lib = new Library(new Session(doc, download)) { DerivativesFolder = dir };
                var original = lib.Selected;
                original.Commit(doc with { Title = "临时" });
                original.Undo();
                lib.Save();
                Check(lib.Selected == original && !original.Dirty, "undo before saving never forks");
                original.Commit(doc with { Title = "改编版" });
                lib.Save();
                Check(lib.Selected != original && !lib.Selected.Pending && lib.Selected.Current.Origin!.Id != doc.Origin!.Id &&
                    File.Exists(lib.Selected.FileName) && PublicFile.Digest(download) == plugin.Hash, "fork original " + plugin.Name +
                    " " + lib.Selected.Current.Local.Pending);
                var copied = ThemeProject.Open(lib.Selected.FileName!);
                Check(copied.Source.Contains(doc.Origin!.Id) && !lib.Dirty.Any() &&
                    Native.Open(lib.Selected.FileName!).Source.Contains(doc.Origin.Id), "source survives draft restore and plugin export");
                var copy = Gallery.Copy(doc);
                Check(copy.Source.Contains(doc.Origin!.Id) && copy.Id != doc.Id && copy.Author == doc.Author, "derivative attribution");
            }
            foreach (var design in plan.Designs)
            {
                var doc = PublicDesign.Open(design.Path);
                var library = new Library(new Session(Artwork.Blank())) { DerivativesFolder = dir };
                library.Open(design.Path);
                library.Selected.Commit(library.Selected.Current with { Title = "改编版" });
                library.Save();
                var copy = ThemeProject.Open(library.Selected.FileName!);
                Check(copy.Origin != null && copy.Origin.Id != doc.Id && copy.Source.Contains(doc.Id)
                    && PublicFile.Digest(design.Path) == design.Hash, "re-edit " + design.Name);
            }
            if (plan.Plugins.Count == 0 && plan.Designs.Count == 0)
            {
                using var zip = ZipFile.OpenRead(assets.Archive);
                Check(zip.GetEntry("examples/") != null, "empty examples directory retained on download");
                var dialog = new SubmissionDialog(plan, Artwork.Blank());
                Check(!dialog.Official.IsEnabled, "materials-only theme is community only");
                dialog.Close();
            }
        }
        var gallery = new LocalGalleryDialog(folder);
        gallery.Close();
        if (Environment.GetEnvironmentVariable("STUDIO_TEST_GALLERY_ONLINE") == "1") TestPublishedGallery(dir);
    }
}
