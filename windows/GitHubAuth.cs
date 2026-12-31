using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace NovaStudio;

internal sealed record GitHubUser(long Id, string Login);

// Client ID is public. Only the per-user grant goes into the current Windows profile.
internal sealed class GitHubAuth
{
    private readonly string clientId;
    private readonly string path;
    private readonly HttpClient client;
    private readonly Func<TimeSpan, CancellationToken, Task> delay;
    private string? token;
    internal const string Verification = "https://github.com/login/device";
    internal bool Saved => File.Exists(path);
    internal static bool ValidClient(string? id) => id != null && Regex.IsMatch(id, @"\A[a-zA-Z0-9_.-]{10,64}\z");

    internal GitHubAuth(string id, HttpClient http, string folder,
        Func<TimeSpan, CancellationToken, Task>? wait = null)
    {
        if (!ValidClient(id)) throw new ArgumentException("GitHub Client ID 格式错误。");
        clientId = id;
        path = Path.Combine(folder, "github-" + id + ".bin");
        client = http;
        delay = wait ?? Task.Delay;
    }

    internal void Forget()
    {
        token = null;
        File.Delete(path);
    }

    private void Remember(string value)
    {
        var data = ProtectedData.Protect(Encoding.UTF8.GetBytes(value), Encoding.UTF8.GetBytes(clientId),
            DataProtectionScope.CurrentUser);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp = path + "." + Guid.NewGuid().ToString("N");
        try { File.WriteAllBytes(temp, data); File.Move(temp, path, true); }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    private async Task<JsonElement> OAuth(string url, Dictionary<string, string> fields, CancellationToken cancel)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://github.com/login/" + url);
        request.Headers.Accept.ParseAdd("application/json");
        request.Headers.UserAgent.ParseAdd("NovaSkinStudio");
        request.Content = new FormUrlEncodedContent(fields);
        using var response = await client.SendAsync(request, cancel);
        if (!response.IsSuccessStatusCode)
            throw new InvalidDataException($"GitHub 授权失败（{(int)response.StatusCode}），请检查网络和应用配置。");
        return await response.Content.ReadFromJsonAsync<JsonElement>(cancel);
    }

    private async Task<string> RequestToken(Action<string> prompt, CancellationToken cancel)
    {
        var device = await OAuth("device/code", new() { ["client_id"] = clientId, ["scope"] = "public_repo" }, cancel);
        if (device.TryGetProperty("error", out _) || device.GetProperty("verification_uri").GetString() != Verification)
            throw new InvalidDataException("请核对 OAuth App 的 Client ID 并开启 Device Flow。");
        var code = device.GetProperty("user_code").GetString();
        if (!Regex.IsMatch(code ?? "", @"\A[A-Z0-9-]{6,16}\z"))
            throw new InvalidDataException("GitHub 设备码无效。");
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        deadline.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(device.GetProperty("expires_in").GetInt32(), 1, 1800)));
        int interval = Math.Clamp(device.GetProperty("interval").GetInt32(), 1, 60);
        prompt(code!);
        try
        {
            while (true)
            {
                await delay(TimeSpan.FromSeconds(interval), deadline.Token);
                var result = await OAuth("oauth/access_token", new()
                {
                    ["client_id"] = clientId, ["device_code"] = device.GetProperty("device_code").GetString()!,
                    ["grant_type"] = "urn:ietf:params:oauth:grant-type:device_code"
                }, deadline.Token);
                if (!result.TryGetProperty("error", out var error))
                {
                    if (result.GetProperty("scope").GetString() != "public_repo" ||
                        result.GetProperty("access_token").GetString() is not { Length: > 0 } grant)
                        throw new InvalidDataException("需要仅含 public_repo 权限的工坊专用授权。");
                    return grant;
                }
                switch (error.GetString())
                {
                    case "authorization_pending": continue;
                    case "slow_down": interval += 5; continue;
                    case "access_denied": throw new InvalidDataException("已拒绝 GitHub 授权。");
                    case "expired_token": throw new InvalidDataException("设备码已过期，请重新授权。");
                    default: throw new InvalidDataException("GitHub 未完成授权，请重新尝试。");
                }
            }
        }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested && deadline.IsCancellationRequested)
        { throw new InvalidDataException("授权超时，请重新获取设备码。"); }
    }

    internal async Task<GitHubUser> SignIn(Action<string> prompt, CancellationToken cancel)
    {
        if (Saved)
        {
            try
            {
                token = Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(path),
                    Encoding.UTF8.GetBytes(clientId), DataProtectionScope.CurrentUser));
            }
            catch (CryptographicException) { Forget(); }
        }
        if (token != null)
        {
            try { return await User(cancel); }
            catch (UnauthorizedAccessException) { Forget(); }
        }
        token = await RequestToken(prompt, cancel);
        var user = await User(cancel);
        Remember(token!);
        return user;
    }

    private async Task<GitHubUser> User(CancellationToken cancel)
    {
        var user = (await Api("user", cancel)).Deserialize<GitHubUser>(JsonSerializerOptions.Web);
        return user is { Id: > 0 } && Regex.IsMatch(user.Login, @"\A[a-zA-Z0-9-]{1,39}\z") ? user :
            throw new InvalidDataException("未能确认 GitHub 账号。");
    }

    internal Task Wait(CancellationToken cancel) => delay(TimeSpan.FromSeconds(2), cancel);

    internal async Task<JsonElement> Api(string endpoint, CancellationToken cancel, object? body = null, bool optional = false)
    {
        if (token == null) throw new UnauthorizedAccessException("请先授权 GitHub。");
        using var request = new HttpRequestMessage(body == null ? HttpMethod.Get : HttpMethod.Post,
            "https://api.github.com/" + endpoint);
        request.Headers.UserAgent.ParseAdd("NovaSkinStudio");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        if (body != null) request.Content = JsonContent.Create(body);
        using var response = await client.SendAsync(request, cancel);
        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            Forget();
            throw new UnauthorizedAccessException("GitHub 授权已失效，请重新授权。");
        }
        if (optional && response.StatusCode == HttpStatusCode.NotFound) return default;
        if (!response.IsSuccessStatusCode)
            throw new InvalidDataException($"GitHub 请求失败（{(int)response.StatusCode}）。请检查权限、请求限额和仓库状态。");
        return await response.Content.ReadFromJsonAsync<JsonElement>(cancel);
    }
}
