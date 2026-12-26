using System.Text.Json;

namespace NovaStudio;

internal sealed record GalleryItem(string Id, string File, string Title, string Author, string License, string Sha256);

internal static class Gallery
{
    private static readonly Lazy<GalleryItem[]> items = new(() =>
    {
        using var input = typeof(Gallery).Assembly.GetManifestResourceStream("gallery.json")!;
        return JsonSerializer.Deserialize<GalleryItem[]>(input, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
    });

    internal static GalleryItem? Original(Document doc) => doc.Origin == null ? null :
        items.Value.FirstOrDefault(i => i.Sha256 == doc.Origin.Hash && i.Id == doc.Origin.Id);

    internal static Document Copy(Document doc)
    {
        string source = doc.Source;
        if (Original(doc) is { } original)
            source = $"改编自《{original.Title}》 · {original.Author} · {original.Id}" + (source == "" ? "" : " · " + source);
        return doc with { Id = Guid.NewGuid().ToString("N"), Revision = 1, Source = source, Origin = doc.Origin?.Copy(), Local = new() };
    }
}
