using System.IO;

namespace NovaStudio;

// A scan stores names only. Drafts own the edit history of explicitly opened
// projects and survive switching folders. The simulated client lives in memory.
internal sealed class Library(Session initial, Func<Document?, bool>? accept = null)
{
    private const string Extension = ".novaskinproj";
    private static readonly StringComparer Paths = StringComparer.OrdinalIgnoreCase;
    private readonly List<Session> drafts = [initial];

    public Session Selected { get; private set; } = initial;
    public string? Folder { get; private set; }
    public IReadOnlyList<string> Files { get; private set; } = [];
    public IReadOnlyList<Session> Drafts => drafts;
    public IEnumerable<Session> Dirty => drafts.Where(d => d.Dirty).ToArray();
    public Document? Active { get; private set; }

    public void Scan(string folder)
    {
        string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        var files = Directory.EnumerateFiles(full, "*", SearchOption.TopDirectoryOnly)
            .Where(f => Paths.Equals(Path.GetExtension(f), Extension)).Order(Paths).ToArray();
        Folder = full;
        Files = files;
    }

    public ulong? SavedRevision(Session draft) => draft.Saved?.Revision;

    public void Select(Session draft)
    {
        if (!drafts.Contains(draft)) throw new InvalidDataException("此草稿已移出作品库。");
        Selected = draft;
    }

    private void Add(Session draft)
    {
        drafts.Add(draft);
        Selected = draft;
    }

    public void New(Document document)
    {
        Add(new Session(document with { Id = Guid.NewGuid().ToString("N"), Revision = 1 }));
    }

    private static string ProjectPath(string path)
    {
        string full = Path.GetFullPath(path);
        if (!Paths.Equals(Path.GetExtension(full), Extension))
            throw new InvalidDataException("请选择 .novaskinproj 工程文件。");
        return full;
    }

    private Session? Find(string full) => drafts.Find(d => d.FileName != null &&
        Paths.Equals(Path.GetFullPath(d.FileName), full));

    public void Open(string path)
    {
        string full = ProjectPath(path);
        if (Find(full) is { } existing)
        {
            Select(existing);
            return;
        }
        var document = Native.Open(full);
        if (drafts.Any(d => d.Current.Id == document.Id))
            throw new InvalidDataException("已打开相同作品 ID 的工程。请在原作品上使用另存为来创建独立副本。");
        Add(new Session(document, full));
    }

    public void Save(string? path = null)
    {
        string full = ProjectPath(path ?? Selected.FileName ?? throw new InvalidDataException("请先选择保存位置。"));
        if (Selected.FileName != null && !Paths.Equals(Path.GetFullPath(Selected.FileName), full))
            throw new InvalidDataException("要保存为独立副本，请使用另存为。");
        SaveTo(Selected, full);
    }

    public void SaveAs(string path)
    {
        string full = ProjectPath(path);
        if (Selected.FileName == null || Paths.Equals(Path.GetFullPath(Selected.FileName), full))
        {
            Save(full);
            return;
        }
        // Publish the new identity only after native validation and replacement succeed.
        var copy = new Session(Selected.Current with { Id = Guid.NewGuid().ToString("N"), Revision = 1 });
        SaveTo(copy, full);
        Add(copy);
    }

    private void SaveTo(Session draft, string full)
    {
        if (Find(full) is { } other && other != draft)
            throw new InvalidDataException("该文件已在另一份草稿中打开。请选择其他位置。");
        if (draft.Saved is { } saved && File.Exists(full))
        {
            var disk = Native.Open(full);
            if (disk.Id != saved.Id || disk.Revision != saved.Revision)
                throw new InvalidDataException("磁盘上的作品或修订已变化。请另存草稿后重新打开工程。");
        }
        draft.Save(full);
        if (Paths.Equals(Path.GetDirectoryName(full), Folder) && !Files.Contains(full, Paths))
            Files = Files.Append(full).Order(Paths).ToArray();
    }

    // The immutable saved snapshot can differ from both the current draft and
    // the earlier revision that is still active after a rejected request.
    public bool ApplySaved() => Switch(Selected.Saved ?? throw new InvalidDataException("请先保存作品。"));
    public bool Deactivate() => Active == null || Switch(null);

    private bool Switch(Document? target)
    {
        if (accept?.Invoke(target) == false) return false;
        Active = target;
        return true;
    }

    // An explicit confirmation also covers discarding this draft and, when
    // applicable, switching back to the simulated default. Never delete files.
    public bool RemoveSelected(bool confirmed)
    {
        if (!confirmed) return false;
        var removed = Selected;
        if (Active?.Id == removed.Current.Id && !Deactivate()) return false;
        if (removed.FileName != null)
        {
            var full = Path.GetFullPath(removed.FileName);
            Files = Files.Where(f => !Paths.Equals(f, full)).ToArray();
        }
        drafts.Remove(removed);
        if (drafts.Count == 0) Add(new Session(Artwork.Blank()));
        else Selected = drafts[^1];
        return true;
    }
}
