using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace NovaStudio;

internal sealed record ExportMetadata(string Version, string Description)
{
    public string? DescriptionLine
    {
        get
        {
            if (Description.Length == 0) return null;
            if (Description.Any(char.IsControl) || Description.Contains('\\') ||
                (Description.Contains('"') && Description.Contains('\'')))
                throw new InvalidDataException("简介请用单行文字和中文引号，避免反斜杠。");
            char quote = Description.Contains('"') ? '\'' : '"';
            return $"description: {quote}{Description}{quote}";
        }
    }
}

// Keep the published version separate from the native editor's positive revision counter.
internal static class PluginVersion
{
    private static readonly Regex Pattern = new(
        @"\Av?([0-9]+(?:\.[0-9]+)*)(?:-(alpha|beta|rc)(?:\.?([0-9]+))?)?\z", RegexOptions.CultureInvariant);

    private static (ulong[] Core, int Rank, ulong Serial) Parse(string value)
    {
        var match = Pattern.Match(value);
        if (!match.Success || !ulong.TryParse("0" + match.Groups[3].Value, out ulong serial))
            throw new InvalidDataException("请填写数字版本，如 1.0.0 或 1.0.0-beta.1。");
        var core = match.Groups[1].Value.Split('.').Select(s => ulong.TryParse(s, out var n) ? n :
            throw new InvalidDataException("版本号中的数字过大。")).ToArray();
        int rank = match.Groups[2].Value switch { "alpha" => 0, "beta" => 1, "rc" => 2, _ => 3 };
        return (core, rank, serial);
    }

    public static ulong Revision(string value) => Math.Max(1UL, Parse(value).Core.ElementAtOrDefault(2));

    public static string Next(string value)
    {
        var (core, rank, serial) = Parse(value);
        if (rank < 3)
            return value[..value.IndexOf('-')] + "-" + new[] { "alpha", "beta", "rc" }[rank] + "." + checked(serial + 1);
        if (core.Length < 3) Array.Resize(ref core, 3);
        core[^1] = checked(core[^1] + 1);
        return string.Join(".", core);
    }

    public static int Compare(string left, string right)
    {
        var a = Parse(left);
        var b = Parse(right);
        for (int i = 0; i < Math.Max(a.Core.Length, b.Core.Length); ++i)
        {
            int delta = a.Core.ElementAtOrDefault(i).CompareTo(b.Core.ElementAtOrDefault(i));
            if (delta != 0) return delta;
        }
        return (a.Rank, a.Serial).CompareTo((b.Rank, b.Serial));
    }
}

internal static class MarketSubmission
{
    private const string Registry = "https://raw.githubusercontent.com/nova-ime/nova-plugins/main/registry.json";
    private const string Form = "https://github.com/nova-ime/nova-plugins/issues/new?template=submit-plugin.yml";
    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromSeconds(10), MaxResponseContentBufferSize = 8 * 1024 * 1024 };

    internal static Task<string> RegistryAsync(CancellationToken cancel) => Client.GetStringAsync(Registry, cancel);

    internal static bool Listed(string? json, GalleryExample example)
    {
        if (json == null || !Gallery.Id(example.Id)) return false;
        try
        {
            using var registry = JsonDocument.Parse(json);
            return registry.RootElement.GetProperty("plugins").EnumerateArray().Any(p =>
                p.GetProperty("id").GetString() == example.Id && p.GetProperty("type").GetString() == "theme" &&
                p.GetProperty("version").GetString() is { } v && PluginVersion.Compare(v, example.Version) >= 0);
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException or InvalidOperationException or KeyNotFoundException)
        { return false; }
    }

    public static async Task<string?> PublishedAsync(string id, CancellationToken cancel) =>
        Published(await Client.GetStringAsync(Registry, cancel), id);

    internal static string? Published(string json, string id)
    {
        using var registry = JsonDocument.Parse(json);
        foreach (var item in registry.RootElement.GetProperty("plugins").EnumerateArray())
            if (item.GetProperty("id").GetString() == id)
                return item.GetProperty("version").GetString() ?? throw new JsonException();
        return null;
    }

    public static string? VersionError(string version, string? published) =>
        published != null && PluginVersion.Compare(version, published) <= 0
            ? $"同 ID 已上架 {published}。请在投稿页提高发布版本。" : null;

    public static string? LinkError(string link)
    {
        if (!Uri.TryCreate(link, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps ||
            uri.IsLoopback || uri.UserInfo.Length != 0 || uri.Fragment.Length != 0 ||
            link.Any(char.IsWhiteSpace) || link.Contains('\\') ||
            !uri.AbsolutePath.EndsWith(".novaplugin", StringComparison.OrdinalIgnoreCase) ||
            (uri.Host == "github.com" && uri.AbsolutePath.Contains("/blob/")))
            return "请填写公开的 HTTPS 文件直链，路径以 .novaplugin 结尾。可使用 GitHub Release 附件。";
        return null;
    }

    public static string FormUrl(string title, string link, string notes)
    {
        if (LinkError(link) is string error) throw new InvalidDataException(error);
        return Form + "&title=" + Uri.EscapeDataString("[插件投稿] " + title)
            + "&url=" + Uri.EscapeDataString(link) + "&notes=" + Uri.EscapeDataString(notes);
    }
}
