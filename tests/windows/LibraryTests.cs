using NovaStudio;
using System.IO;

internal static class LibraryTests
{
    private static int checks;
    private static void Check(bool ok, string name)
    {
        if (!ok) throw new InvalidOperationException(name);
        ++checks;
    }

    private static void Reject(Action action)
    {
        try { action(); }
        catch (InvalidDataException) { ++checks; return; }
        throw new InvalidOperationException("Expected a rejected library operation");
    }

    public static int Run()
    {
        checks = 0;
        var temp = Directory.CreateTempSubdirectory("studio-library-");
        try
        {
            TestDrafts(temp.FullName);
            TestClient(temp.FullName);
            TestErrors(temp.FullName);
            return checks;
        }
        finally { temp.Delete(true); }
    }

    private static void TestDrafts(string folder)
    {
        var initial = new Session(Artwork.Sample());
        var library = new Library(initial);
        string a = Path.Combine(folder, "甲.novaplugin");
        string b = Path.Combine(folder, "乙.NOVAPLUGIN");
        string broken = Path.Combine(folder, "坏档.novaplugin");
        string nested = Directory.CreateDirectory(Path.Combine(folder, "nested")).FullName;
        File.WriteAllText(Path.Combine(nested, "hidden.novaplugin"), "hidden");
        File.WriteAllText(broken, "broken");
        File.WriteAllText(a + ".bak", "backup");
        library.Scan(folder);
        Check(library.Files.SequenceEqual([broken]) && library.Drafts.Count == 1, "Lazy top-level scan");
        Reject(() => library.Open(broken));
        Reject(() => library.Open(a + ".bak"));
        Reject(() => library.Save());
        Reject(() => library.ApplySaved());
        Check(library.Selected == initial && library.Active == null, "Errors must not switch drafts");

        string id = initial.Current.Id;
        library.SaveAs(a);
        Check(library.Selected == initial && initial.Current.Id == id && library.Files.Contains(a), "First save");
        initial.Commit(initial.Current with { Author = "未存甲" });
        library.SaveAs(b);
        var copy = library.Selected;
        Check(copy.Current.Id != id && copy.Current.Title == initial.Current.Title && copy.Current.Revision == 1,
              "Independent identity with the same title");
        Check(initial.Dirty && Native.Open(a).Author == "未署名" && Native.Open(b).Author == "未存甲", "Copy from draft");
        copy.Commit(copy.Current with { Author = "未存乙" });
        library.Open(Path.Combine(folder, ".", "甲.novaplugin"));
        Check(library.Selected == initial && initial.Current.Author == "未存甲" && library.Dirty.Count() == 2,
              "Reopen restores the existing draft");
        initial.Undo();
        Check(!initial.Dirty && initial.CanRedo && library.Dirty.Single() == copy, "Undo history per project");
        library.Scan(nested);
        Check(library.Files.Count == 1 && library.Selected == initial && library.Drafts.Count == 2, "Folder switch");
        library.Select(copy);
        library.SaveAs(b);
        Check(!copy.Dirty && copy.Current.Revision == 2 && library.Selected == copy, "Same path saves in place");
        copy.Undo();
        Check(copy.Current.Revision == 1 && library.SavedRevision(copy) == 2, "Saved revision after undo");
        library.Scan(folder);
        Check(library.Files.Count == 3 && library.Files.Contains(b), "Extension case and unrelated files");
        library.New(copy.Current);
        Check(library.Selected.Current.Id != copy.Current.Id && library.Selected.Saved == null, "New from sample");
        var blank = library.Selected;
        blank.Commit(blank.Current with { Title = "新作" });
        library.Select(initial);
        Check(library.Dirty.SequenceEqual([copy, blank]), "Closing includes inactive and untitled drafts");
        library.Select(blank);
        Check(library.RemoveSelected(true) && library.Dirty.Single() == copy, "Discard one unsaved draft");
        Reject(() => library.Select(blank));
    }

    private static void TestClient(string folder)
    {
        bool allowed = true;
        int requests = 0;
        var first = new Session(Artwork.Sample());
        var library = new Library(first, _ => { requests++; return allowed; });
        string a = Path.Combine(folder, "模拟 A.novaplugin");
        string b = Path.Combine(folder, "模拟 B.novaplugin");
        library.Scan(folder);
        library.Save(a);
        var old = first.Current;
        var draft = Artwork.Replace(old, 0, old.Layers[0] with { Angle = 17.5 });
        first.Commit(draft);
        Check(library.ApplySaved() && library.Active == old && first.Current == draft && first.Dirty,
              "Apply saved A while editing B");
        library.Save();
        allowed = false;
        Check(!library.ApplySaved() && !first.Dirty && library.Active == old && first.Current.Revision == 2 &&
              Native.Open(a).Layers[0].Angle == 0 && Native.Open(a).Layers[0].Scale == 1, "Saved B survives a rejected apply");
        library.SaveAs(b);
        var copy = library.Selected;
        Check(!library.ApplySaved() && library.Selected == copy && library.Active == old, "Reject a different work");
        int count = requests;
        Check(library.RemoveSelected(true) && requests == count && library.Active == old && File.Exists(b),
              "Removing another work leaves active snapshot alone");
        Check(!library.RemoveSelected(false) && requests == count, "Cancelled removal never requests a switch");
        Check(!library.Deactivate() && !library.RemoveSelected(true) && library.Active == old &&
              library.Selected == first && library.Files.Contains(a), "Rejected restore protects active work");
        allowed = true;
        Check(library.Deactivate() && library.Active == null && library.Selected == first, "Simulated default");
        Check(library.ApplySaved() && library.Active?.Revision == 2, "Apply saved B");
        Check(library.RemoveSelected(true) && library.Active == null && library.Selected != first &&
              !library.Files.Contains(a) && File.Exists(a), "Removal restores default and keeps original");
        library.Scan(folder);
        library.Open(a);
        Check(library.Selected.Current.Origin!.Id == first.Current.Origin!.Id && library.Selected.Current.Revision == 2,
              "Rescan recovers removed file");
    }

    private static void TestErrors(string folder)
    {
        var work = new Session(Artwork.Blank());
        var library = new Library(work);
        string a = Path.Combine(folder, "失败.novaplugin");
        string duplicate = Path.Combine(folder, "复制.novaplugin");
        string missing = Path.Combine(folder, "missing");
        library.Scan(folder);
        library.Save(a);
        library.ApplySaved();
        var old = library.Active;
        File.Copy(a, duplicate);
        Reject(() => library.Open(duplicate));
        Reject(() => library.Select(new Session(Artwork.Blank())));
        work.Commit(work.Current with { Title = "保留草稿" });
        Reject(() => library.SaveAs(Path.Combine(missing, "副本.novaplugin")));
        Reject(() => library.SaveAs(Path.Combine(folder, "坏档.novaplugin")));
        Check(library.Selected == work && work.FileName == a && library.Drafts.Count == 1 && work.Dirty,
              "Failed Save As keeps original session");
        var files = library.Files;
        try { library.Scan(missing); throw new InvalidOperationException("Missing folder accepted"); }
        catch (DirectoryNotFoundException) { }
        Check(library.Folder == folder && library.Files == files, "Failed scan keeps previous listing");
        Native.Save(work.Current with { Revision = 3, Title = "外部修改" }, a);
        Reject(() => library.Save());
        Check(work.Dirty && work.Current.Title == "保留草稿" && library.Active == old &&
              Native.Open(a).Title == "外部修改", "External revision is protected");
        library.New(Artwork.Blank());
        var fresh = library.Selected;
        Reject(() => library.Save(a));
        Check(library.Selected == fresh && fresh.Saved == null, "Do not overwrite another open draft");
    }
}
