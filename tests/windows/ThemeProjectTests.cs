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
        Check(dialog.Submit.IsEnabled == false && (string)dialog.Submit.Content == "GitHub 未配置", "offline dialog without GitHub");
        string? originalClient = Environment.GetEnvironmentVariable("STUDIO_GITHUB_CLIENT_ID");
        try
        {
            Environment.SetEnvironmentVariable("STUDIO_GITHUB_CLIENT_ID", "offline-test-client");
            Check(SubmissionService.Configured() != null, "runtime client ID configuration");
        }
        finally { Environment.SetEnvironmentVariable("STUDIO_GITHUB_CLIENT_ID", originalClient); }
        using var client = new System.Net.Http.HttpClient(new GitHubStub());
        var login = new GitHubAuth("test-client-id", client, dir);
        var online = new SubmissionDialog(plan, edited, new SubmissionService(login));
        Check(!online.Submit.IsEnabled && (string)online.Submit.Content == "授权并投稿", "first time GitHub prompt");
        online.authorized.IsChecked = true;
        Check(online.Submit.IsEnabled, "online without invitation");
        online.Official.IsChecked = true;
        Check(!online.Submit.IsEnabled && !online.Community.IsEnabled, "scope change resets consent");
        var cases = online.OfficialCases.Values.ToArray();
        Check(cases.Length == 2 && cases.All(c => c.Include.IsChecked == true), "all cases available for relay");
        online.authorized.IsChecked = true;
        cases[0].Include.IsChecked = false;
        Check(!online.Submit.IsEnabled && online.authorized.IsChecked == false && !cases[0].Version.IsEnabled,
            "case removal invalidates consent and disables its version");
        online.authorized.IsChecked = true;
        Check(online.Submit.IsEnabled && online.Community.IsChecked == true, "selected case plus whole theme");
        cases[1].Version.Text = "3.0.0";
        Check(online.authorized.IsChecked == false, "version changes invalidate consent");
        cases[1].Include.IsChecked = false;
        Check(!online.authorized.IsEnabled && !online.Submit.IsEnabled, "empty official selection blocked");
        cases[0].Include.IsChecked = true;
        Check(online.authorized.IsEnabled && cases[0].Version.IsEnabled && !online.Submit.IsEnabled,
            "new scope needs fresh consent");
        var prompt = new GitHubLoginDialog(login);
        var content = (System.Windows.FrameworkElement)prompt.Content;
        content.Measure(new System.Windows.Size(prompt.Width, double.PositiveInfinity));
        int height = (int)Math.Ceiling(content.DesiredSize.Height);
        Check(height > 120 && height < 600, "GitHub dialog fits desktop");
        Render(content, (int)prompt.Width, height, Environment.GetEnvironmentVariable("STUDIO_TEST_AUTH_PREVIEW"));
        prompt.Close();
        online.Close();
        Check(dialog.Community.IsChecked == true && dialog.Community.IsEnabled, "community remains checked");
        dialog.Close();
        var info = new SubmissionInfo("花朵", "作者", "测试简介", "2.0.0", "原创", "CC0-1.0", true, true, true);
        var archive = Path.Combine(dir, "bundle.zip");
        Reject(() => plan.Build(archive, info with { Author = "" }));
        Reject(() => plan.Build(archive, info with { Authorized = false }));
        var first = plan.Versions.First();
        var last = plan.Versions.Last();
        var registry = System.Text.Json.JsonSerializer.Serialize(new { plugins = new[] { new { id = first.Id, version = first.Version } } });
        Reject(() => plan.CheckVersions(info, registry));
        Reject(() => plan.Build(archive, info with { OfficialIds = [] }));
        Reject(() => plan.Build(archive, info with { OfficialIds = [first.Id, first.Id] }));
        Reject(() => plan.Build(archive, info with { OfficialIds = ["not-in-this-theme"] }));
        Reject(() => plan.Build(archive, info with { Official = false, OfficialIds = [first.Id] }));
        var partialInfo = info with { OfficialIds = [last.Id] };
        plan.CheckVersions(partialInfo, registry);
        var limited = plan.Build(Path.Combine(dir, "partial.zip"), partialInfo);
        Check(limited.Official.Single().Id == last.Id &&
            Directory.GetFiles(Path.ChangeExtension(limited.Archive, ".official"), "*.novaplugin").Length == 1,
            "only selected case is staged");
        using (var zip = ZipFile.OpenRead(limited.Archive))
            Check(zip.Entries.Count(e => e.Name == "design.json") == 2, "partial relay retains all community designs");
        info = info with { Versions = new Dictionary<string, string> { [first.Id] = PluginVersion.Next(first.Version) } };
        Reject(() => plan.Build(archive, info with { OfficialIds = [last.Id] }));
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
        var extracted = Path.Combine(dir, "Nova-skins", "三人合影");
        ZipFile.ExtractToDirectory(archive, extracted);
        var example = Path.Combine(extracted, "examples", "花朵", "design.json");
        TestGitHub(pack, community, dir);
        TestGitHub(limited, community, dir);
        Check(!System.Text.Encoding.UTF8.GetString(pack.Receipt()).Contains(".novaplugin") &&
            !System.Text.Encoding.UTF8.GetString(pack.Receipt()).Contains(dir), "private receipt excludes local paths");
        foreach (var job in pack.Official)
        {
            var name = plan.Versions.Single(x => x.Id == job.Id).Title;
            var file = Directory.GetFiles(extracted, "design.json", SearchOption.AllDirectories)
                .Single(path => PublicDesign.Open(path).Id == job.Id);
            var recipe = Path.Combine(dir, "recipe.json");
            var product = Path.Combine(dir, job.Id + ".novaplugin");
            var build = new ReviewBuild.Recipe(job.Id, job.Version, job.Hash, job.Readme, job.Minimum);
            void Write(ReviewBuild.Recipe data) => File.WriteAllBytes(recipe,
                System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(data, PublicDesign.Metadata));
            Write(build with { Sha256 = new string('0', 64) });
            Reject(() => ReviewBuild.Run(file, recipe, product));
            Check(!File.Exists(product), "discard mismatched rebuild");
            Write(build);
            ReviewBuild.Run(file, recipe, product);
            Check(PublicFile.Digest(product) == job.Hash, "reproducible reviewed build " + name);
            var fullPackage = Path.Combine(dir, job.Id + "-full.novaplugin");
            var restoredPackage = Path.Combine(dir, job.Id + "-restored.novaplugin");
            var originalHash = ReviewBuild.Export(PublicDesign.Open(file, true), job.Version, name, job.Readme,
                job.Minimum, fullPackage, preserveResolution: true);
            Write(build with { Description = name, PreserveResolution = true, Sha256 = originalHash });
            ReviewBuild.Run(file, recipe, restoredPackage);
            Check(PublicFile.Digest(restoredPackage) == originalHash && ThemePackage.Open(restoredPackage).Origin!.Description == name,
                "review with original resolution and case description " + name);
        }
        var publicDoc = PublicDesign.Open(example);
        Check(publicDoc.Layers.Length == 1 && publicDoc.Style.Rows == edited.Style.Rows &&
            publicDoc.Frame!.Corner.SequenceEqual(edited.Frame!.Corner) && !publicDoc.Assets.ContainsKey(edited.Layers[1].Asset),
            "design references public corner and no hidden image");
        var derived = new Library(new Session(sample));
        var sibling = extracted + "-二创";
        var longName = new string('花', 92);
        var longFile = Path.Combine(dir, longName + "🌙月光.novaplugin");
        Check(ThemeProject.DerivativeLocation(longFile) == (dir, longName + "-二创"),
            "long names keep the derivative suffix without splitting a surrogate pair");
        var designHash = PublicFile.Digest(example);
        derived.Scan(extracted);
        derived.Open(example);
        derived.Save();
        Check(derived.Selected.FileName == example && derived.Files.Count == 2 && !Directory.Exists(sibling),
            "open and save unchanged design without creating a project");
        derived.Scan(root);
        derived.Selected.Commit(publicDoc with { Title = "新创作" });
        derived.Save();
        var remix = derived.Selected.FileName!;
        Check(ThemeProject.Root(remix) == sibling && File.Exists(remix) && File.Exists(ThemeProject.DraftPath(remix)) &&
            derived.Selected.Current.Origin?.Id != publicDoc.Id && derived.Selected.Current.Source.Contains(publicDoc.Id),
            "fork beside the source project regardless of the current library folder and edited title");
        derived.Selected.Commit(derived.Selected.Current with { Title = "继续创作" });
        derived.Save();
        Check(derived.Selected.FileName == remix && ThemeProject.Open(remix).Title == "继续创作",
            "later saves update the remix in place");
        derived.Open(example);
        derived.Selected.Commit(derived.Selected.Current with { Title = "另一版" });
        derived.Save();
        Check(ThemeProject.Root(derived.Selected.FileName!) == sibling + " (2)" &&
            ThemeProject.Open(remix).Title == "继续创作" && PublicFile.Digest(example) == designHash,
            "a second fork preserves both the original and the first remix");
        TestLocalVariant(extracted, example, publicDoc);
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

    private static void TestLocalVariant(string root, string example, Document original)
    {
        var hash = PublicFile.Digest(example);
        var variants = Directory.CreateDirectory(Path.Combine(root, ".nova", "variants")).FullName;
        var package = Path.Combine(variants, hash + ".novaplugin");
        var checksum = Path.Combine(variants, hash + ".sha256");
        var template = Native.TargetsAvailable ? Editor.LoadPanelSample("aurora") : Artwork.Sample();
        var variant = template with
        {
            Origin = new(original.Id, "", "1.0.1", []),
            Frame = template.Frame! with { Padding = [2, 16, 2, 2] },
            Stage = new StageEffect("NOVASTAGE 1\nheight 16\nmeter 0 10 50 6 16 1"u8.ToArray())
        };
        var digest = Native.Save(variant, package).Hash;
        Reject(() => PublicDesign.Open(example));
        File.WriteAllText(checksum, new string('0', 64));
        Reject(() => PublicDesign.Open(example));
        Check(!PublicDesign.Open(example, forReview: true).HasEffects &&
            SubmissionPlan.Scan(root).Files.All(file => !file.Name.StartsWith(".nova/")),
            "review and public scans ignore broken private variants");
        File.WriteAllText(checksum, digest.ToUpperInvariant() + "\r\n");
        var library = new Library(new Session(Artwork.Blank()));
        library.Open(example);
        var opened = library.Selected.Current;
        Check(library.IsOriginal && opened.Id == original.Id && opened.Parent == original.Parent &&
            opened.Source == original.Source && opened.Origin == null && opened.Stage?.Hash == variant.Stage.Hash,
            "open validated local variant as the protected public design");
        library.Selected.Commit(opened with { Title = "改编动效" });
        library.Save();
        var remix = library.Selected.FileName!;
        Check(ThemeProject.Root(remix) == root + "-二创 (3)" && PublicFile.Digest(package) == digest &&
            PublicFile.Digest(example) == hash && ThemeProject.Open(remix).Parent == original.Parent,
            "save local variant beside the unchanged public design");
        foreach (var saved in new[] { Native.Open(remix), ThemeProject.Open(remix) })
            Check(saved.Origin!.Id != original.Id && saved.Stage?.Hash == variant.Stage.Hash &&
                saved.Motion?.Hash == variant.Motion?.Hash && saved.FocusDecoration?.Hash == variant.FocusDecoration?.Hash &&
                saved.Components.Count == variant.Components.Count && saved.Style.Panel == variant.Style.Panel,
                "preserve editable layout and all effect attachments in package and draft");
        var wrong = Path.Combine(variants, "other.novaplugin");
        File.WriteAllText(checksum, Native.Save(variant with { Origin = null }, wrong).Hash);
        File.Copy(wrong, package, true);
        Reject(() => PublicDesign.Open(example));
        var plain = Path.Combine(variants, "plain.novaplugin");
        File.WriteAllText(checksum, Native.Save(variant with { Stage = null, Motion = null, FocusDecoration = null }, plain).Hash);
        File.Copy(plain, package, true);
        Reject(() => PublicDesign.Open(example));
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
        // Reuse the cached original from TestGalleryCache even without an external gallery checkout.
        var previous = Gallery.Store;
        try
        {
            Gallery.Store = new GalleryStore(Path.Combine(dir, "test-cache"));
            var standalone = Path.Combine(dir, "gallery-cached-test.novaplugin");
            var project = ThemeProject.Create(dir, "下载的工程");
            var bundled = Path.Combine(project, "examples", "成品.novaplugin");
            File.Copy(standalone, bundled);
            var hash = PublicFile.Digest(standalone);
            foreach (var (file, sibling) in new[]
                { (standalone, Path.Combine(dir, "gallery-cached-test-二创")), (bundled, project + "-二创") })
            {
                var library = new Library(new Session(Artwork.Blank()));
                library.Open(file);
                library.Selected.Commit(library.Selected.Current with { Title = "改编版" });
                library.Save();
                Check(ThemeProject.Root(library.Selected.FileName!) == sibling && PublicFile.Digest(file) == hash,
                    "protected plugin forks beside its project or standalone file " + file);
            }
        }
        finally { Gallery.Store = previous; }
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
                var lib = new Library(new Session(doc, download));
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
            // Saving creates siblings; never open the real checkout for editing.
            var source = Path.ChangeExtension(packagePath, null);
            if (plan.Designs.Count != 0) ZipFile.ExtractToDirectory(assets.Archive, source);
            foreach (var design in plan.Designs)
            {
                var file = Path.Combine(source, design.Name);
                var doc = PublicDesign.Open(file);
                var library = new Library(new Session(Artwork.Blank()));
                library.Open(file);
                library.Selected.Commit(library.Selected.Current with { Title = "改编版" });
                library.Save();
                var copy = ThemeProject.Open(library.Selected.FileName!);
                Check(copy.Origin != null && copy.Origin.Id != doc.Id && copy.Source.Contains(doc.Id) && copy.Parent == new DesignParent(doc.Id, design.Hash)
                    && PublicFile.Digest(file) == design.Hash, "re-edit " + design.Name);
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
