using NovaStudio;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

internal static partial class Program
{
    private sealed class GitHubStub : HttpMessageHandler
    {
        public const string Head = "1111111111111111111111111111111111111111";
        public int Poll, Uploads, Pulls;
        public bool Fork, Deny, WrongOwner, Expire;
        public string? Folder, Branch;
        public Dictionary<string, byte[]> Blobs = new();
        public Dictionary<string, byte[]> Files = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            var uri = request.RequestUri!;
            string path = uri.AbsolutePath;
            string body = request.Content == null ? "" : await request.Content.ReadAsStringAsync(cancel);
            HttpResponseMessage Ok(object o) => new(HttpStatusCode.OK) { Content = JsonContent.Create(o) };
            if (uri.Host == "github.com")
            {
                Check(request.Headers.Authorization == null && !body.Contains("client_secret"), "device auth isolation");
                if (path == "/login/device/code")
                {
                    Check(body.Contains("scope=public_repo"), "request public repo scope");
                    return Ok(new { device_code = "test-device", verification_uri = GitHubAuth.Verification,
                        user_code = "TEST-CODE", expires_in = 900, interval = 5 });
                }
                Check(path == "/login/oauth/access_token" && body.Contains("test-device"), "polling grant");
                if (Deny) return Ok(new { error = "access_denied" });
                return ++Poll switch
                {
                    1 => Ok(new { error = "authorization_pending" }),
                    2 => Ok(new { error = "slow_down" }),
                    _ => Ok(new { access_token = "mock-grant", scope = "public_repo" })
                };
            }
            Check(uri.Host == "api.github.com" && request.Headers.Authorization?.Parameter == "mock-grant", "API grant");
            if (Expire) { Expire = false; return new(HttpStatusCode.Unauthorized); }
            if (path == "/user") return Ok(new { id = 42, login = "Creator" });
            const string upstream = "/repos/" + SubmissionService.Studio;
            const string fork = "/repos/Creator/Nova-skin-studio";
            if (path == upstream + "/branches/gallery")
                return Ok(new { commit = new { sha = Head, commit = new { tree = new { sha = Head } } } });
            if (path == upstream + "/contents/catalog.json")
            {
                var index = new { schema = 2, revision = Head, themes = new[] {
                    new { id = "seed", title = "Seed", author = "Test", version = "1", source = "Test",
                          description = "Sample", license = "MIT", materials = 1, examples = Array.Empty<object>(),
                          cover = new { path = "materials/seed.png", sha256 = new string('a', 64) },
                          manifestSha256 = new string('b', 64) }
                } };
                return Ok(new { encoding = "base64", content = Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(index)) });
            }
            if (path.StartsWith(upstream + "/contents/skins/")) return new(HttpStatusCode.NotFound);
            if (path == fork) return !Fork ? new(HttpStatusCode.NotFound) : Ok(new { full_name = fork[7..], fork = true,
                owner = new { id = WrongOwner ? 43 : 42 }, parent = new { full_name = SubmissionService.Studio } });
            if (path == upstream + "/forks") { Fork = true; return Ok(new { }); }
            if (path == fork + "/git/commits/" + Head) return Ok(new { sha = Head, tree = new { sha = Head } });
            if (path.StartsWith(fork + "/git/ref/heads/"))
                return Branch == null ? new(HttpStatusCode.NotFound) : Ok(new { @object = new { sha = Head } });
            if (path == upstream + "/pulls" && request.Method == HttpMethod.Get)
                return Ok(Pulls == 0 ? Array.Empty<object>() : new object[] { new { number = 81 } });
            using var doc = JsonDocument.Parse(body);
            var data = doc.RootElement;
            if (path == fork + "/git/blobs")
            {
                Uploads++;
                var sha = Uploads.ToString("x40");
                Blobs.Add(sha, Convert.FromBase64String(data.GetProperty("content").GetString()!));
                return Ok(new { sha });
            }
            if (path == fork + "/git/trees")
            {
                var entries = data.GetProperty("tree");
                if (data.TryGetProperty("base_tree", out _))
                {
                    Check(entries.GetArrayLength() == 1, "single folder change");
                    Folder = entries[0].GetProperty("path").GetString();
                }
                else foreach (var entry in entries.EnumerateArray())
                {
                    var name = entry.GetProperty("path").GetString()!;
                    Check(new GalleryFile(name, new string('0', 64)).Valid(), "public files only");
                    Files[name] = Blobs[entry.GetProperty("sha").GetString()!];
                }
                return Ok(new { sha = Head });
            }
            if (path == fork + "/git/commits")
            {
                Check(data.GetProperty("parents")[0].GetString() == Head, "gallery parent");
                return Ok(new { sha = Head });
            }
            if (path == fork + "/git/refs")
            {
                Branch = data.GetProperty("ref").GetString();
                Check(Branch!.StartsWith("refs/heads/studio/"), "new branch only");
                return Ok(new { });
            }
            if (path == upstream + "/pulls")
            {
                Check(data.GetProperty("base").GetString() == "gallery" &&
                    data.GetProperty("head").GetString() == "Creator:" + Branch![11..], "target community only");
                Pulls++;
                return Ok(new { number = 81 });
            }
            throw new InvalidOperationException("Unexpected endpoint " + uri);
        }
    }

    private static void TestGitHub(SubmissionBundle pack, SubmissionBundle community, string dir, string? export = null)
    {
        Task.Run(async () =>
        {
            var fake = new GitHubStub();
            using var http = new HttpClient(fake);
            List<int> delays = [];
            GitHubAuth Auth() => new("studio-test-client", http, dir, (t, _) =>
            {
                delays.Add((int)t.TotalSeconds);
                return Task.CompletedTask;
            });
            var auth = Auth();
            fake.Deny = true;
            Reject(() => auth.SignIn(_ => { }, default).GetAwaiter().GetResult());
            Check(!auth.Saved, "denied grant is not saved");
            fake.Deny = false;
            delays.Clear();
            var user = await auth.SignIn(code => Check(code == "TEST-CODE", "device code"), default);
            Check(delays.SequenceEqual([5, 5, 10]) && auth.Saved, "GitHub poll backoff and protected storage");
            auth = Auth();
            Check(user == await auth.SignIn(_ => throw new Exception("unexpected reauth"), default), "restore account");
            fake.Expire = true;
            await auth.SignIn(_ => { }, default);
            Check(fake.Poll == 4, "expired grant reauthorized");
            var service = new SubmissionService(auth);
            Task<int> Send(SubmissionBundle item) => service.SubmitAsync(user, "test-theme", item, _ => { }, default);
            var job = pack.Official.First();
            Reject(() => Send(pack with { Official = [job, job] }).GetAwaiter().GetResult());
            Reject(() => Send(pack with { Official = [job with { Id = "unknown" }] }).GetAwaiter().GetResult());
            Reject(() => Send(pack with { Official = [job with { Version = "wrong" }] }).GetAwaiter().GetResult());
            Check(!fake.Fork && fake.Uploads == 0, "reject invalid official scope before creating a fork");
            fake.WrongOwner = true;
            Reject(() => Send(pack).GetAwaiter().GetResult());
            Check(fake.Uploads == 0, "no upload to untrusted fork");
            fake.WrongOwner = false;
            Check(await Send(pack) == 81 && await Send(pack) == 81 && fake.Pulls == 1, "one PR on retry");
            Check(fake.Folder == "skins/test-theme" && !fake.Files.Keys.Any(n => n.Contains(".novaplugin")), "source only");
            using var meta = JsonDocument.Parse(fake.Files["theme.json"]);
            var consent = meta.RootElement.GetProperty("submission");
            Check(consent.GetProperty("githubUserId").GetInt64() == user.Id && consent.GetProperty("official").GetBoolean(),
                "official authorization and account");
            Check(consent.GetProperty("plugins").EnumerateArray().Select(p => p.GetProperty("id").GetString())
                .SequenceEqual(pack.Official.Select(p => p.Id)) &&
                meta.RootElement.GetProperty("examples").EnumerateObject().Count() ==
                fake.Files.Keys.Count(name => name.EndsWith("/design.json")), "exact relay scope in community manifest");
            if (export != null)
                foreach (var (name, contents) in fake.Files)
                {
                    string path = Path.Combine(export, fake.Folder!, name);
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    using var file = new FileStream(path, FileMode.CreateNew);
                    file.Write(contents);
                }
            fake.Branch = null;
            fake.Pulls = 0;
            await Send(community);
            using var only = JsonDocument.Parse(fake.Files["theme.json"]);
            Check(!only.RootElement.GetProperty("submission").GetProperty("official").GetBoolean(),
                "community does not grant official consent");
            auth.Forget();
            Check(!auth.Saved, "forget local account");
        }).GetAwaiter().GetResult();
    }
}
