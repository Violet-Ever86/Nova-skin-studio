// Compiled with the Windows .NET Framework compiler. The editor requires .NET 10.
using Microsoft.Win32;
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

#if STUDIO_BETA8
[assembly: AssemblyFileVersion("1.0.6.3")]
[assembly: AssemblyInformationalVersion("1.0.6.3-beta.8")]
#endif

internal static class Launcher
{
    // SHA-512 values from the Windows x64 ZIP entries in Microsoft's .NET 10 releases.json.
    const string Patch = "10.0.16";
    const string Server = "https://builds.dotnet.microsoft.com/dotnet/";
    const string CoreHash = "49d59abed15d08c1369a9b8b4441dc472ef95a915d38c0c1090d0b2d6b5fa9e430cf4e6a410629afeab54dac4b3b0d102ebcdc07ae3930f5954dcf8fe0c30858";
    const string DesktopHash = "081637c3a6da892d79d44b7590bbfb5d773788999b91b56dc3a944bc292f5c52a158861b3d71f685037702604aec89e48b2d938407d44b582eb80513de361a76";

    static string Digest(Stream stream)
    {
        using (var sha = SHA512.Create())
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
    }

    internal static bool Ready(string root)
    {
        if (String.IsNullOrWhiteSpace(root) || !Path.IsPathRooted(root)) return false;
        string desktop = Path.Combine(root, "shared", "Microsoft.WindowsDesktop.App");
        if (!Directory.Exists(desktop)) return false;
        foreach (string folder in Directory.GetDirectories(desktop, "10.0.*"))
        {
            string name = Path.GetFileName(folder);
            Version version;
            if (!Version.TryParse(name, out version) || version.Major != 10 || version.Minor != 0) continue;
            string core = Path.Combine(root, "shared", "Microsoft.NETCore.App", name);
            if (File.Exists(Path.Combine(folder, "PresentationFramework.dll")) &&
                File.Exists(Path.Combine(folder, "PresentationCore.dll")) &&
                File.Exists(Path.Combine(core, "coreclr.dll")) &&
                File.Exists(Path.Combine(core, "hostpolicy.dll")) &&
                File.Exists(Path.Combine(root, "host", "fxr", name, "hostfxr.dll"))) return true;
        }
        return false;
    }

    static string Installed()
    {
        string registered = Registry.GetValue(
            @"HKEY_LOCAL_MACHINE\SOFTWARE\dotnet\Setup\InstalledVersions\x64", "InstallLocation", null) as string;
        foreach (var root in new[] { registered, Path.Combine(Environment.GetFolderPath(
                Environment.SpecialFolder.ProgramFiles), "dotnet"), Environment.GetEnvironmentVariable("DOTNET_ROOT_X64"),
                Environment.GetEnvironmentVariable("DOTNET_ROOT") })
            if (Ready(root)) return root;
        return null;
    }

    // The payload stays in a versioned directory so an update can run beside an open editor.
    internal static string Editor(string cache)
    {
        using (var content = Assembly.GetExecutingAssembly().GetManifestResourceStream("Studio.exe"))
        {
            string hash = Digest(content);
            string folder = Path.Combine(cache, "app", hash.Substring(0, 24));
            Directory.CreateDirectory(folder);
            string file = Path.Combine(folder, "NovaSkinStudio.exe");
            if (File.Exists(file))
            {
                using (var input = File.OpenRead(file))
                    if (Digest(input) == hash) return file;
            }
            string temp = Path.Combine(folder, Path.GetRandomFileName());
            try
            {
                content.Position = 0;
                using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write))
                    content.CopyTo(output);
                if (File.Exists(file)) File.Replace(temp, file, null);
                else File.Move(temp, file);
            }
            catch (IOException)
            {
                using (var input = File.OpenRead(file))
                    if (Digest(input) != hash) throw;
            }
            finally { File.Delete(temp); }
            return file;
        }
    }

    internal static void Unpack(string file, string expected, string target)
    {
        using (var data = File.OpenRead(file))
            if (Digest(data) != expected) throw new InvalidDataException("运行库校验失败，请检查网络后重试。");
        ZipFile.ExtractToDirectory(file, target);
    }

    internal delegate Task Fetch(string url, string file, string label);
    internal static async Task<string> Prepare(string cache, Fetch download, CancellationToken token)
    {
        string root = Path.Combine(cache, "runtime", Patch);
        if (Ready(root)) return root;
        string temp = Path.Combine(cache, "tmp-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        try
        {
            string staging = Path.Combine(temp, "runtime");
            string zip = Path.Combine(temp, "runtime.zip");
            await download(Server + "Runtime/" + Patch + "/dotnet-runtime-" + Patch + "-win-x64.zip", zip, "基础运行库（1/2）");
            token.ThrowIfCancellationRequested();
            await Task.Run(() => Unpack(zip, CoreHash, staging));
            File.Delete(zip);
            token.ThrowIfCancellationRequested();
            await download(Server + "WindowsDesktop/" + Patch + "/windowsdesktop-runtime-" + Patch + "-win-x64.zip", zip, "桌面组件（2/2）");
            token.ThrowIfCancellationRequested();
            await Task.Run(() => Unpack(zip, DesktopHash, staging));
            token.ThrowIfCancellationRequested();
            if (!Ready(staging)) throw new InvalidDataException("运行库文件不完整。");
            Directory.CreateDirectory(Path.GetDirectoryName(root));
            // Only publish complete installations. Another instance may have finished first.
            try
            {
                if (Directory.Exists(root) && !Ready(root))
                    Directory.Move(root, Path.Combine(temp, "incomplete"));
                Directory.Move(staging, root);
            }
            catch (IOException) { if (!Ready(root)) throw; }
            return root;
        }
        finally
        {
            try { Directory.Delete(temp, true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    static string Download(string cache)
    {
        ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
        using (var form = new Form { Text = "星语皮肤工坊", ClientSize = new Size(462, 156),
            StartPosition = FormStartPosition.CenterScreen, FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false, MinimizeBox = false, Font = SystemFonts.MessageBoxFont })
        using (var cancel = new CancellationTokenSource())
        using (var client = new WebClient())
        {
            var info = new Label { Left = 18, Top = 15, Width = 432, Height = 26,
                Text = "未检测到 .NET 10 桌面运行时，正在从微软下载到当前用户目录。" };
            var status = new Label { Left = 18, Top = 49, Width = 430 };
            var bar = new ProgressBar { Left = 18, Top = 76, Width = 426, Height = 16 };
            var stop = new Button { Text = "取消", Left = 354, Top = 106, Width = 90, Height = 32 };
            form.Controls.AddRange(new Control[] { info, status, bar, stop });
            stop.Click += (sender, e) => form.Close();
            bool done = false;
            string result = null;
            Exception failure = null;
            form.FormClosing += (sender, e) =>
            {
                if (done) return;
                e.Cancel = true;
                cancel.Cancel();
                client.CancelAsync();
                stop.Enabled = false;
                status.Text = "正在取消…";
            };
            client.DownloadProgressChanged += (sender, e) => bar.Value = Math.Max(0, Math.Min(100, e.ProgressPercentage));
            form.Shown += async (sender, e) =>
            {
                try
                {
                    result = await Prepare(cache, async (url, file, label) =>
                    {
                        bar.Value = 0;
                        status.Text = "正在下载" + label;
                        await client.DownloadFileTaskAsync(new Uri(url), file);
                        status.Text = "正在校验并解压" + label;
                    }, cancel.Token);
                }
                catch (Exception ex) { failure = ex; }
                finally { done = true; form.Close(); }
            };
            form.ShowDialog();
            if (cancel.IsCancellationRequested) return null;
            if (failure != null) throw failure;
            return result;
        }
    }

    internal static Process Start(string editor, string root, string[] args)
    {
        var start = new ProcessStartInfo(editor) { UseShellExecute = false };
        if (args.Length > 0) start.Arguments = "\"" + Path.GetFullPath(args[0]) + "\"";
        start.EnvironmentVariables["DOTNET_ROOT_X64"] = root;
        start.EnvironmentVariables["DOTNET_ROOT"] = root;
        return Process.Start(start);
    }

    [STAThread]
    static int Main(string[] args)
    {
        Application.EnableVisualStyles();
        try
        {
            string cache = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NovaSkinStudio");
            string root = Installed() ?? Download(cache);
            if (root == null) return 0;
            using (Start(Editor(cache), root, args)) { }
            return 0;
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message + "\n\n请重试，或在工坊发布页下载自带运行库的 NovaSkinStudio.exe。",
                "未能启动星语皮肤工坊", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }
}
