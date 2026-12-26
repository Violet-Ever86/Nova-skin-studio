using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;

namespace NovaStudio;

// The only mutable network path is the catalog. Every asset belongs to one pinned commit.
internal sealed class GalleryStore
{
    private const string Origin = "https://raw.githubusercontent.com/Violet-Ever86/Nova-skin-studio/";
    private const int CatalogLimit = 8 << 20;
    private static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = false })
        { Timeout = TimeSpan.FromSeconds(25) };
    private readonly string root;
    private readonly Func<Uri, int, CancellationToken, Task<byte[]>> fetch;
    private readonly SemaphoreSlim refresh = new(1);
    private volatile GalleryIndex? current;
    private string Catalog => Path.Combine(root, "catalog.json");
    internal GalleryIndex? Current => current;

    internal GalleryStore(string root, Func<Uri, int, CancellationToken, Task<byte[]>>? fetch = null)
    {
        this.root = root;
        this.fetch = fetch ?? Download;
        try
        {
            if (File.Exists(Catalog) && new FileInfo(Catalog).Length <= CatalogLimit)
                current = GalleryIndex.Parse(File.ReadAllBytes(Catalog));
        }
        catch (Exception e) when (IsUnavailable(e)) { } // A damaged cache must not block local editing.
    }

    internal static bool IsUnavailable(Exception e) => e is HttpRequestException or IOException or
        InvalidDataException or UnauthorizedAccessException or OperationCanceledException or NotSupportedException;

    private static async Task<byte[]> Download(Uri url, int limit, CancellationToken token)
    {
        using var response = await Client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        await response.Content.LoadIntoBufferAsync(limit, token).ConfigureAwait(false);
        return await response.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false);
    }

    private static async Task Save(string path, byte[] bytes, CancellationToken token)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await File.WriteAllBytesAsync(temp, bytes, token).ConfigureAwait(false);
            File.Move(temp, path, true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    internal async Task Refresh(CancellationToken token = default)
    {
        var previous = current;
        await refresh.WaitAsync(token).ConfigureAwait(false);
        try
        {
            if (previous != current) return;
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(12));
            var bytes = await fetch(new Uri(Origin + "gallery/catalog.json"), CatalogLimit, timeout.Token).ConfigureAwait(false);
            var index = GalleryIndex.Parse(bytes);
            if (previous != null && previous.Revision != index.Revision)
            {
                // Retain recognition of earlier downloads without showing withdrawn items in the browser.
                var active = index.Themes.SelectMany(t => t.Examples).Select(p => p.Fingerprint).ToHashSet();
                foreach (var theme in previous.Themes)
                    foreach (var plugin in theme.Examples)
                        if (plugin.Fingerprint is { } hash && !active.Contains(hash))
                            await Save(History(hash), System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(theme), token)
                                .ConfigureAwait(false);
            }
            await Save(Catalog, bytes, token).ConfigureAwait(false);
            current = index;
        }
        finally { refresh.Release(); }
    }

    private string History(string hash) => Path.Combine(root, "history", hash + ".json");
    internal GalleryTheme? Recognize(string id, string hash)
    {
        if (!Gallery.Hash(hash)) return null;
        bool Match(GalleryTheme t) => t.Examples.Any(p => p.Id == id && p.Fingerprint == hash);
        var theme = current?.Themes.FirstOrDefault(Match);
        if (theme != null) return theme;
        try
        {
            if (File.Exists(History(hash)) && new FileInfo(History(hash)).Length <= CatalogLimit)
            {
                var old = Gallery.Parse<GalleryTheme>(File.ReadAllBytes(History(hash)));
                if (old.Examples != null && old.Examples.All(p => p?.File != null) && Match(old)) return old;
            }
        }
        catch (Exception e) when (IsUnavailable(e)) { }
        return null;
    }

    private string ObjectFile(GalleryFile file) => Path.Combine(root, "objects", file.Sha256);
    internal async Task<byte[]> Read(GalleryIndex index, GalleryTheme theme, GalleryFile file, CancellationToken token)
    {
        if (!file.Valid(index.Schema == 1) || file.Path.EndsWith(".novaplugin", StringComparison.OrdinalIgnoreCase) || !Gallery.Id(theme.Id) || !Gallery.Hash(index.Revision, 40))
            throw new InvalidDataException("社区文件路径无效。");
        var path = ObjectFile(file);
        int limit = file.Path == "theme.json" ? 4 << 20 : file.Path.EndsWith("/design.json") ? 4 << 20 : 64 << 20;
        bool Matches(byte[] data) => data.Length <= limit && Convert.ToHexStringLower(SHA256.HashData(data)) == file.Sha256;
        if (File.Exists(path) && new FileInfo(path).Length <= limit)
        {
            var cached = await File.ReadAllBytesAsync(path, token).ConfigureAwait(false);
            if (Matches(cached)) return cached;
        }
        var relative = string.Join("/", file.Path.Split('/').Select(Uri.EscapeDataString));
        var uri = new Uri($"{Origin}{index.Revision}/skins/{theme.Id}/{relative}");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(40));
        byte[] data = await fetch(uri, limit, timeout.Token).ConfigureAwait(false);
        if (!Matches(data)) throw new InvalidDataException("社区文件校验失败。" + file.Path);
        await Save(path, data, token).ConfigureAwait(false);
        return data;
    }

    internal async Task GetPack(GalleryIndex index, GalleryTheme theme, string target,
        IProgress<string>? progress, CancellationToken token)
    {
        var manifest = new GalleryFile("theme.json", theme.ManifestSha256);
        byte[] raw = await Read(index, theme, manifest, token).ConfigureAwait(false);
        var info = Gallery.Parse<GalleryManifest>(raw);
        bool legacy = index.Schema == 1;
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { manifest.Path };
        if (info.Id != theme.Id || info.Title != theme.Title || info.Author != theme.Author || info.Version != theme.Version ||
            info.Files is not { Length: > 0 and <= 10000 } ||
            info.Files.Any(f => f?.Valid(legacy) != true || !names.Add(f.Path)) ||
            info.Files.Count(f => f.Path.StartsWith("materials/")) != theme.Materials ||
            info.Files.Count(f => f.Path.StartsWith("examples/") && f.Path.Count(c => c == '/') < 3) != theme.Examples.Length * 2 ||
            theme.Examples.Any(p => !info.Files.Contains(p.File) || !info.Files.Contains(p.Preview)))
            throw new InvalidDataException("主题清单不完整或与索引不一致。");
        if (legacy)
        {
            // The pre-migration manifest and README contain plugin links. Export only public art and credits.
            if (theme.Materials == 0) throw new InvalidDataException("旧版目录没有可获取的素材。");
            info = info with { Files = info.Files.Where(f => f.Path.StartsWith("materials/") || f.Path == "references/README.md").ToArray() };
            raw = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new { theme.Id, theme.Title, theme.Author, theme.Version,
                theme.Source, theme.License, theme.Description, info.Files }, PublicDesign.Metadata);
        }
        int done = 0;
        await Parallel.ForEachAsync(info.Files, new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = token },
            async (file, ct) =>
            {
                await Read(index, theme, file, ct).ConfigureAwait(false);
                progress?.Report($"已核对 {Interlocked.Increment(ref done)} / {info.Files.Length} 个文件");
            }).ConfigureAwait(false);
        if (!legacy)
        {
            var required = new HashSet<string>();
            foreach (var example in theme.Examples)
            {
                var design = PublicDesign.Parse(await Read(index, theme, example.File, token).ConfigureAwait(false), example.File.Path);
                if (design.Doc.Id != example.Id || design.Doc.Title != example.Title || design.Version != example.Version)
                    throw new InvalidDataException("案例与索引不一致。");
                foreach (var (hash, path) in design.Images)
                {
                    if (!info.Files.Contains(new GalleryFile(path, hash))) throw new InvalidDataException("案例图片缺失。");
                    required.Add(path);
                }
            }
            if (info.Files.Any(f => f.Path.StartsWith("examples/") && f.Path.Count(c => c == '/') == 3 && !required.Contains(f.Path)))
                throw new InvalidDataException("发现未使用的案例图片。");
        }
        string temp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var zip = ZipFile.Open(temp, ZipArchiveMode.Create))
            {
                foreach (var folder in new[] { "examples/", "materials/", "references/" })
                    if (!info.Files.Any(f => f.Path.StartsWith(folder))) zip.CreateEntry(folder);
                foreach (var file in info.Files.Prepend(manifest))
                {
                    token.ThrowIfCancellationRequested();
                    var data = file == manifest ? raw : await Read(index, theme, file, token).ConfigureAwait(false);
                    using var entry = zip.CreateEntry(file.Path, CompressionLevel.NoCompression).Open();
                    await entry.WriteAsync(data, token).ConfigureAwait(false);
                }
            }
            token.ThrowIfCancellationRequested();
            File.Move(temp, target);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
