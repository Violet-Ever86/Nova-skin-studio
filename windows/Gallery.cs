using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace NovaStudio;

// Attribution is separate from the GitHub account that submitted the community PR.
internal sealed record GalleryFile(string Path, string Sha256)
{
    internal static int SizeLimit(string path) =>
        path.EndsWith("/effects/stage.novafx", StringComparison.Ordinal) ? StageEffect.Limit :
        path.EndsWith(".novafx", StringComparison.Ordinal) ? SkinEffect.Limit :
        path == "theme.json" || path.EndsWith("/design.json", StringComparison.Ordinal) ? 4 << 20 : 64 << 20;

    public bool Valid(bool legacy = false)
    {
        if (Path is not { Length: > 0 and <= 1024 } || Path.Contains('\\') || !Gallery.Hash(Sha256)) return false;
        foreach (var part in Path.Split('/'))
            if (part.Length is 0 or > 255 || part.StartsWith('.') || part.EndsWith('.') || part.EndsWith(' ') ||
                part.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) >= 0 ||
                Regex.IsMatch(part, @"\A(con|prn|aux|nul|com\d|lpt\d)(\.|\z)", RegexOptions.IgnoreCase))
                return false;
        return Path is "README.md" or "references/README.md" or "theme.json" ||
               Path.StartsWith("examples/", StringComparison.Ordinal) && (legacy
                   ? Path.Count(c => c == '/') == 1 && System.IO.Path.GetExtension(Path).ToLowerInvariant() is ".novaplugin" or ".png"
                   : Regex.IsMatch(Path, @"\Aexamples/[^/]+/(design\.json|preview\.png|assets/[a-f0-9]{64}\.png|effects/(motion|focus|stage)\.novafx)\z")) ||
               Path.StartsWith("materials/", StringComparison.Ordinal) &&
               System.IO.Path.GetExtension(Path).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg" or ".gif" or ".webp";
    }
}

internal sealed record GalleryExample(string Id, string Title, string Version, GalleryFile File, GalleryFile Preview,
    string? PluginSha256 = null, int? Review = null, string? Kind = null)
{
    internal string? Fingerprint => PluginSha256 ?? (File.Path.EndsWith(".novaplugin") ? File.Sha256 : null);
}
internal sealed record GalleryTheme(string Id, string Title, string Author, string Version, string Description,
    string Source, string License, int Materials, GalleryExample[] Examples, GalleryFile Cover, string ManifestSha256)
{
    // Read old cached catalogs for attribution and previews only.
    [System.Text.Json.Serialization.JsonPropertyName("plugins")]
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public GalleryExample[]? Legacy { get => null; init { if (Examples == null && value != null) Examples = value; } }
}
internal sealed record GalleryManifest(string Id, string Title, string Version, string Author, GalleryFile[] Files,
    Dictionary<string, string>? Examples = null);
internal sealed record GalleryIndex(int Schema, string Revision, GalleryTheme[] Themes)
{
    internal static GalleryIndex Parse(byte[] bytes)
    {
        var index = Gallery.Parse<GalleryIndex>(bytes);
        var ids = new HashSet<string>();
        var plugins = new HashSet<string>();
        bool legacy = index.Schema == 1;
        if (index.Schema is not (1 or 2) || !Gallery.Hash(index.Revision, 40) || index.Themes is not { Length: > 0 })
            throw new InvalidDataException("社区索引格式无效。");
        foreach (var t in index.Themes)
        {
            if (t == null || !Gallery.Id(t.Id) || !ids.Add(t.Id) || !Gallery.Hash(t.ManifestSha256) ||
                new[] { t.Title, t.Version, t.Author, t.Description, t.Source, t.License }.Any(string.IsNullOrWhiteSpace) ||
                t.Cover?.Valid(legacy) != true || !t.Cover.Path.StartsWith("materials/") && !t.Cover.Path.EndsWith(".png") || t.Materials < 0 || t.Examples == null ||
                (t.Materials == 0 && t.Examples.Length == 0))
                throw new InvalidDataException("主题信息不完整。");
            foreach (var p in t.Examples)
                if (p == null || !Gallery.Id(p.Id) || !plugins.Add(p.Id) || string.IsNullOrWhiteSpace(p.Title) ||
                    string.IsNullOrWhiteSpace(p.Version) || p.File?.Valid(legacy) != true || p.Preview?.Valid(legacy) != true ||
                    p.Kind is not (null or "basic" or "static" or "motion") ||
                    p.Review is <= 0 || (p.PluginSha256 != null && !Gallery.Hash(p.PluginSha256)) ||
                    (legacy ? !p.File.Path.EndsWith(".novaplugin") || p.Preview.Path != Path.ChangeExtension(p.File.Path, ".png")
                        : !p.File.Path.EndsWith("/design.json") || p.Preview.Path != p.File.Path[..^11] + "preview.png"))
                    throw new InvalidDataException("案例或预览记录无效。");
        }
        return index;
    }
}

internal static class Gallery
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { AllowDuplicateProperties = false };
    internal static bool Id(string? s) => s != null && Regex.IsMatch(s, @"\A[a-z0-9_-]{1,64}\z");
    internal static bool Hash(string? s, int length = 64) =>
        s?.Length == length && s.All(c => c is >= 'a' and <= 'f' or >= '0' and <= '9');

    internal static string KindName(string kind) => kind switch
    {
        "motion" => "动效皮肤", "static" => "静态皮肤", "basic" => "基础主题",
        _ => throw new InvalidDataException("无法识别案例类别。")
    };

    internal static T Parse<T>(byte[] bytes) where T : class
    {
        try { return JsonSerializer.Deserialize<T>(bytes, Json) ?? throw new InvalidDataException("社区数据为空。"); }
        catch (JsonException ex) { throw new InvalidDataException("无法读取社区数据。", ex); }
        catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException)
        {
            throw new InvalidDataException($"工坊无法解析 {typeof(T).Name} 数据。请检查工坊版本。", ex);
        }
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
            var plugin = original.Examples.Single(p => p.Id == doc.Origin!.Id);
            doc = doc with { Parent = new(plugin.Id, plugin.File.Sha256) };
            source = $"改编自《{plugin.Title}》 · {original.Author} · {plugin.Id}" + (source == "" ? "" : " · " + source);
        }
        return doc with { Id = Guid.NewGuid().ToString("N"), Revision = 1, Source = source, Origin = doc.Origin?.Copy(), Local = new() };
    }
}
