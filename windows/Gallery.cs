using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace NovaStudio;

// Only public display credits travel with a theme. Account ownership belongs to the submission service.
internal sealed record GalleryFile(string Path, string Sha256)
{
    public bool Valid()
    {
        if (Path is not { Length: > 0 and <= 1024 } || Path.Contains('\\') || !Gallery.Hash(Sha256)) return false;
        foreach (var part in Path.Split('/'))
            if (part.Length is 0 or > 255 || part.StartsWith('.') || part.EndsWith('.') || part.EndsWith(' ') ||
                part.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) >= 0 ||
                Regex.IsMatch(part, @"\A(con|prn|aux|nul|com\d|lpt\d)(\.|\z)", RegexOptions.IgnoreCase))
                return false;
        return Path is "README.md" or "references/README.md" or "theme.json" ||
               Path.StartsWith("examples/", StringComparison.Ordinal) && Path.Count(c => c == '/') == 1 &&
               System.IO.Path.GetExtension(Path).ToLowerInvariant() is ".novaplugin" or ".png" ||
               Path.StartsWith("materials/", StringComparison.Ordinal) &&
               System.IO.Path.GetExtension(Path).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg" or ".gif" or ".webp";
    }
}

internal sealed record GalleryPlugin(string Id, string Title, string Version, GalleryFile File, GalleryFile Preview);
internal sealed record GalleryTheme(string Id, string Title, string Author, string Version, string Description,
    string Source, string License, int Materials, GalleryPlugin[] Plugins, GalleryFile Cover, string ManifestSha256);
internal sealed record GalleryManifest(string Id, string Title, string Version, string Author, GalleryFile[] Files);
internal sealed record GalleryIndex(int Schema, string Revision, GalleryTheme[] Themes)
{
    internal static GalleryIndex Parse(byte[] bytes)
    {
        var index = Gallery.Parse<GalleryIndex>(bytes);
        var ids = new HashSet<string>();
        var plugins = new HashSet<string>();
        if (index.Schema != 1 || !Gallery.Hash(index.Revision, 40) || index.Themes is not { Length: > 0 })
            throw new InvalidDataException("社区索引格式无效。");
        foreach (var t in index.Themes)
        {
            if (t == null || !Gallery.Id(t.Id) || !ids.Add(t.Id) || !Gallery.Hash(t.ManifestSha256) ||
                new[] { t.Title, t.Version, t.Author, t.Description, t.Source, t.License }.Any(string.IsNullOrWhiteSpace) ||
                t.Cover?.Valid() != true || t.Materials < 0 || t.Plugins == null ||
                (t.Materials == 0 && t.Plugins.Length == 0))
                throw new InvalidDataException("主题信息不完整。");
            foreach (var p in t.Plugins)
                if (p == null || !Gallery.Id(p.Id) || !plugins.Add(p.Id) || string.IsNullOrWhiteSpace(p.Title) ||
                    string.IsNullOrWhiteSpace(p.Version) || p.File?.Valid() != true || p.Preview?.Valid() != true ||
                    !p.File.Path.EndsWith(".novaplugin", StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(p.Preview.Path, Path.ChangeExtension(p.File.Path, ".png"), StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("成品或预览记录无效。");
        }
        return index;
    }
}

internal static class Gallery
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    internal static bool Id(string? s) => s != null && Regex.IsMatch(s, @"\A[a-z0-9_-]{1,64}\z");
    internal static bool Hash(string? s, int length = 64) =>
        s?.Length == length && s.All(c => c is >= 'a' and <= 'f' or >= '0' and <= '9');

    internal static T Parse<T>(byte[] bytes) where T : class
    {
        try { return JsonSerializer.Deserialize<T>(bytes, Json) ?? throw new InvalidDataException("社区数据为空。"); }
        catch (JsonException ex) { throw new InvalidDataException("无法读取社区数据。", ex); }
    }

    internal static GalleryStore Store { get; set; } = new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NovaSkinStudio", "gallery"));
    internal static GalleryTheme? Original(Document doc) => doc.Origin is { } origin
        ? Store.Recognize(origin.Id, origin.Hash) : null;

    internal static Document Copy(Document doc)
    {
        string source = doc.Source;
        if (Original(doc) is { } original)
        {
            var plugin = original.Plugins.Single(p => p.Id == doc.Origin!.Id);
            source = $"改编自《{plugin.Title}》 · {original.Author} · {plugin.Id}" + (source == "" ? "" : " · " + source);
        }
        return doc with { Id = Guid.NewGuid().ToString("N"), Revision = 1, Source = source, Origin = doc.Origin?.Copy(), Local = new() };
    }
}
