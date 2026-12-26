using NovaStudio;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Text.Json;

internal static partial class Program
{
    static void TestGalleryCache(string dir)
    {
        var cache = Path.Combine(dir, "test-cache");
        string file = Path.Combine(dir, "gallery-cached-test.novaplugin");
        var sample = Artwork.Sample();
        Native.Save(sample, file);
        var doc = Native.Open(file);
        var data = File.ReadAllBytes(file);
        var preview = ThemeProject.Preview(file);
        var art = sample.Assets.Values.First();
        var bytes = new Dictionary<string, byte[]>();
        GalleryFile Entry(string name, byte[] content)
        {
            bytes[name] = content;
            return new GalleryFile(name, Native.Digest(content));
        }
        var plugin = new GalleryExample(doc.Origin!.Id, "示例成品", doc.Origin.Version,
            Entry("examples/demo.novaplugin", data), Entry("examples/demo.png", preview));
        var asset = Entry("materials/花与光/暖黄 #1.png", art);
        var manifest = new GalleryManifest("studio", "示例主题", "1.0.0", "主题作者", [plugin.File, plugin.Preview, asset]);
        var themeFile = Entry("theme.json", JsonSerializer.SerializeToUtf8Bytes(manifest));
        var theme = new GalleryTheme(manifest.Id, manifest.Title, manifest.Author, manifest.Version, "测试用例", "授权说明",
            "CC0-1.0", 1, [plugin], plugin.Preview, themeFile.Sha256);
        var index = new GalleryIndex(1, new string('a', 40), [theme]);
        byte[] catalog = System.Text.Encoding.UTF8.GetBytes(JsonSerializer.Serialize(index).Replace("\"Examples\"", "\"plugins\""));
        bool fail = false;
        int requests = 0;
        var store = new GalleryStore(cache, (uri, _, _) =>
        {
            if (fail) throw new HttpRequestException("offline");
            if (uri.AbsolutePath.EndsWith("/gallery/catalog.json")) return Task.FromResult(catalog);
            string prefix = $"/Violet-Ever86/Nova-skin-studio/{index.Revision}/skins/studio/";
            if (uri.Host != "raw.githubusercontent.com" || !uri.AbsolutePath.StartsWith(prefix))
                throw new InvalidOperationException("untrusted asset URL");
            Interlocked.Increment(ref requests);
            return Task.FromResult(bytes[Uri.UnescapeDataString(uri.AbsolutePath[prefix.Length..])]);
        });
        store.Refresh().GetAwaiter().GetResult();
        Check(store.Current?.Themes.Single().Author == manifest.Author && requests == 0, "runtime credits without bundled art");
        Check(typeof(Editor).Assembly.GetManifestResourceStream("gallery.json") == null, "no embedded community index");
        var ui = new GalleryDialog(store);
        ui.Close();
        var pack = Path.Combine(dir, "public-pack.zip");
        store.GetPack(index, theme, pack, null, default).GetAwaiter().GetResult();
        Check(requests == 2 && store.Recognize(plugin.Id, plugin.File.Sha256)?.Author == "主题作者", "pinned download and recognition");
        fail = true;
        var offline = new GalleryStore(cache, (_, _, _) => throw new HttpRequestException("offline"));
        var cached = Path.Combine(dir, "cached-pack.zip");
        offline.GetPack(offline.Current!, theme, cached, null, default).GetAwaiter().GetResult();
        using (var zip = ZipFile.OpenRead(cached))
        {
            var credit = JsonSerializer.Deserialize<GalleryManifest>(zip.GetEntry("theme.json")!.Open(), new JsonSerializerOptions(JsonSerializerDefaults.Web));
            Check(credit?.Author == "主题作者" && zip.GetEntry(asset.Path) != null, "offline archive contains author and nested material");
        }
        using (var zip = ZipFile.OpenRead(cached))
            Check(!zip.Entries.Any(e => e.FullName.EndsWith(".novaplugin")) &&
                !new StreamReader(zip.GetEntry("theme.json")!.Open()).ReadToEnd().Contains(".novaplugin"), "legacy archive excludes plugins");
        Reject(() => offline.Read(index, theme, plugin.File, default).GetAwaiter().GetResult());
        var published = JsonSerializer.Serialize(new { plugins = new[] { new { type = "theme", id = plugin.Id, version = plugin.Version } } });
        Check(MarketSubmission.Listed(published, plugin) && !MarketSubmission.Listed("{}", plugin) &&
            !MarketSubmission.Listed(published, plugin with { Version = "999.0" }), "market links require published version");
        fail = false;
        catalog = "{}"u8.ToArray();
        Reject(() => store.Refresh().GetAwaiter().GetResult());
        Check(store.Current!.Revision == index.Revision, "bad refresh keeps previous cache");
        File.WriteAllText(Path.Combine(cache, "objects", asset.Sha256), "corrupt");
        bytes[asset.Path] = [1, 2, 3];
        string bad = Path.Combine(dir, "failed.zip");
        Reject(() => store.GetPack(index, theme, bad, null, default).GetAwaiter().GetResult());
        Check(!File.Exists(bad), "invalid local and remote payload rejected before writing");
        foreach (var path in new[] { "materials/../x.png", "materials/C:/x.png", "materials/.nova/a.png",
            "references/photo.png", "examples/test.exe", "materials/PRN.png", "materials/a\\b.png" })
            Check(!new GalleryFile(path, asset.Sha256).Valid(), "rejected archive path " + path);
        catalog = JsonSerializer.SerializeToUtf8Bytes(index with { Revision = new string('b', 40),
            Themes = [theme with { Examples = [], Cover = asset }] });
        store.Refresh().GetAwaiter().GetResult();
        Check(new GalleryStore(cache).Recognize(plugin.Id, plugin.File.Sha256)?.Author == manifest.Author,
            "earlier downloads still open as originals after index update");
    }

    static void TestPublishedGallery(string dir)
    {
        string cache = Path.Combine(dir, "live-cache");
        var online = new GalleryStore(cache);
        online.Refresh().GetAwaiter().GetResult();
        var index = online.Current!;
        Check(index.Schema is 1 or 2, "remote catalog supported");
        foreach (var theme in index.Themes)
        {
            online.Read(index, theme, theme.Cover, default).GetAwaiter().GetResult();
            string target = Path.Combine(dir, "live-" + theme.Id + ".zip");
            online.GetPack(index, theme, target, null, default).GetAwaiter().GetResult();
            using var zip = ZipFile.OpenRead(target);
            Check(zip.Entries.Count(e => e.FullName.EndsWith(".novaplugin")) == 0 &&
                zip.Entries.All(e => !e.FullName.StartsWith("references/") || e.Name is "" or "README.md"), "live " + theme.Title);
            Console.WriteLine($"Online: {theme.Id} ({theme.Examples.Length} examples, {theme.Materials} materials)");
        }
        var offline = new GalleryStore(cache, (_, _, _) => throw new HttpRequestException("offline"));
        foreach (var theme in index.Themes)
        {
            string pack = Path.Combine(dir, "offline-" + theme.Id + ".zip");
            offline.GetPack(offline.Current!, theme, pack, null, default).GetAwaiter().GetResult();
            using var zip = ZipFile.OpenRead(pack);
            Check(zip.Entries.All(e => !e.Name.EndsWith(".novaplugin")), "offline creative pack " + theme.Id);
        }
    }
}
