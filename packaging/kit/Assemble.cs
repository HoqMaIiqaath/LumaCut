using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

// The kit runs with the Windows .NET Framework. No SDK, PowerShell script policy
// change or machine-wide installation is needed on the user's computer.
internal static class Assemble
{
    private sealed class Asset
    {
        public string url { get; set; }
        public string sha256 { get; set; }
        public string prefix { get; set; }
        public string folder { get; set; }
        public bool keepPaths { get; set; }
        public string[] files { get; set; }
    }

    private static readonly string Root = Directory.GetParent(AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\')).FullName;
    private static readonly string Tools = Path.Combine(Root, "tools");
    private static readonly string Cache = Path.Combine(Root, "downloads");

    private static int Main()
    {
        try
        {
            Build();
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("未能生成发行包：" + ex.GetBaseException().Message);
            return 1;
        }
    }

    private static void Build()
    {
        ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
        string version = File.ReadAllText(Path.Combine(Tools, "version.txt")).Trim();
        string stem = "LumaCut-" + version + "-win-x64-";
        string dist = Directory.CreateDirectory(Path.Combine(Root, "dist")).FullName;
        string[] names = { stem + "Portable.exe", stem + "Setup.exe" };
        if (names.All(name => File.Exists(Path.Combine(dist, name)))) { ShowOutput(dist); return; }
        if (names.Any(name => File.Exists(Path.Combine(dist, name))))
            throw new IOException("dist 中已有同名文件，请将它移出后重试。");

        Directory.CreateDirectory(Cache);
        string buildId = Guid.NewGuid().ToString("N");
        string work = Directory.CreateDirectory(Path.Combine(Root, ".build-" + buildId)).FullName;
        try
        {
            Console.WriteLine("准备播放器与编码器…");
            var buildTools = Assets("tools.json");
            string decoder = Download(buildTools["sevenZip"]);
            var nsis = buildTools["nsis"];
            ZipFile.ExtractToDirectory(Download(nsis), work);
            string compiler = Path.Combine(work, nsis.prefix, "makensis.exe");
            string payload = Path.Combine(work, "payload");
            CopyTree(Path.Combine(Root, "core"), payload);
            string runtime = Path.Combine(payload, "runtime");
            CopyTree(Path.Combine(Tools, "media-notices"), runtime);
            foreach (var media in Assets("media-assets.json").Values)
                ExtractMedia(decoder, media, runtime);

            string cleanup = Path.Combine(work, "cleanup.nsh");
            var files = Directory.GetFiles(payload, "*", SearchOption.AllDirectories);
            var dirs = Directory.GetDirectories(payload, "*", SearchOption.AllDirectories);
            Func<string, string> owned = path => "\"$INSTDIR\\" + path.Substring(payload.Length + 1).Replace("$", "$$") + "\"";
            File.WriteAllLines(cleanup, files.Select(p => "Delete " + owned(p))
                .Concat(dirs.OrderByDescending(p => p.Length).Select(p => "RMDir " + owned(p))), new UTF8Encoding(true));
            string archive = Path.Combine(work, "payload.exe");
            string[] parameters = {
                "/V2", "/INPUTCHARSET", "UTF8", "/DVERSION=" + version, "/DFILE_VERSION=" + new Version(version).ToString(3) + ".0",
                "/DBUILD_ID=" + buildId, "/DSIZE_KIB=" + ((files.Sum(p => new FileInfo(p).Length) + 1023) / 1024),
                "/DICON=" + Path.Combine(Tools, "LumaCut.ico"), "/DPAYLOAD=" + payload, "/DARCHIVE=" + archive, "/DCLEAN_FILES=" + cleanup
            };
            Console.WriteLine("压缩离线程序需要几分钟，请保留这个窗口。");
            Compile(compiler, "payload", archive, parameters);
            Compile(compiler, "portable", Path.Combine(work, names[0]), parameters);
            string archiveSize = "/DARCHIVE_KIB=" + ((new FileInfo(archive).Length + 1023) / 1024);
            Compile(compiler, "setup", Path.Combine(work, names[1]), parameters.Concat(new[] {archiveSize}));
            foreach (string name in names) File.Move(Path.Combine(work, name), Path.Combine(dist, name));
        }
        finally
        {
            // work is a fresh, owned directory, never a path from the download manifest.
            Directory.Delete(work, true);
        }
        ShowOutput(dist);
    }

    private static void ShowOutput(string dist)
    {
        Console.WriteLine("安装版和便携版已生成：" + dist);
        if (!Console.IsOutputRedirected)
            Process.Start(new ProcessStartInfo("explorer.exe", "\"" + dist + "\"") { UseShellExecute = false });
    }

    private static Dictionary<string, Asset> Assets(string name)
    {
        return new JavaScriptSerializer().Deserialize<Dictionary<string, Asset>>(File.ReadAllText(Path.Combine(Tools, name)));
    }

    private static string Download(Asset asset)
    {
        var uri = new Uri(asset.url);
        string name = Path.GetFileName(uri.LocalPath);
        string dest = Path.Combine(Cache, name);
        bool cached = File.Exists(dest);
        string checkedPath = cached ? dest : dest + "." + Guid.NewGuid().ToString("N") + ".partial";
        try
        {
            if (!cached)
            {
                Console.WriteLine("下载 " + name + " (" + uri.Host + ")");
                using (var client = new WebClient())
                {
                    client.Headers[HttpRequestHeader.UserAgent] = "LumaCut-Kit";
                    client.DownloadFile(uri, checkedPath);
                }
            }
            using (var stream = File.OpenRead(checkedPath))
            using (var sha = SHA256.Create())
            {
                string actual = BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "");
                if (!actual.Equals(asset.sha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("校验不符：" + name + (cached ? "。将它从 downloads 移出后重试。" : "。请检查网络后重试。"));
            }
            if (!cached) File.Move(checkedPath, dest);
            return dest;
        }
        finally { if (!cached && File.Exists(checkedPath)) File.Delete(checkedPath); }
    }

    private static void ExtractMedia(string decoder, Asset asset, string runtime)
    {
        string archive = Download(asset);
        string folder = Directory.CreateDirectory(Path.Combine(runtime, asset.folder)).FullName;
        string[] entries = asset.files.Select(name => asset.prefix + name).ToArray();
        if (Path.GetExtension(archive).Equals(".zip", StringComparison.OrdinalIgnoreCase))
        {
            using (var zip = ZipFile.OpenRead(archive))
                foreach (string name in entries)
                {
                    var entry = zip.GetEntry(name);
                    if (entry == null) throw new InvalidDataException("压缩包缺少 " + name);
                    entry.ExtractToFile(Path.Combine(folder, Path.GetFileName(name)));
                }
            return;
        }
        var arguments = new[] { asset.keepPaths ? "x" : "e", archive, "-o" + folder, "-y", "-bso0", "-bsp0" };
        Run(decoder, arguments.Concat(entries.Select(name => name.Replace('/', '\\'))));
        foreach (string name in asset.files)
            if (!File.Exists(Path.Combine(folder, asset.keepPaths ? name : Path.GetFileName(name))))
                throw new InvalidDataException("压缩包缺少 " + name);
    }

    private static void Compile(string compiler, string template, string destination, IEnumerable<string> common)
    {
        Run(compiler, common.Concat(new[] {"/DOUTFILE=" + destination, Path.Combine(Tools, template + ".nsi")}));
    }

    private static void Run(string exe, IEnumerable<string> args)
    {
        // These are fixed options and Windows filenames. Neither can contain a double quote.
        string commandLine = string.Join(" ", args.Select(a => "\"" + a + "\""));
        using (var proc = Process.Start(new ProcessStartInfo(exe, commandLine) { UseShellExecute = false }))
        {
            proc.WaitForExit();
            if (proc.ExitCode != 0) throw new IOException(Path.GetFileName(exe) + " 退出码：" + proc.ExitCode);
        }
    }

    private static void CopyTree(string source, string target)
    {
        Directory.CreateDirectory(target);
        foreach (string file in Directory.GetFiles(source)) File.Copy(file, Path.Combine(target, Path.GetFileName(file)));
        foreach (string dir in Directory.GetDirectories(source)) CopyTree(dir, Path.Combine(target, Path.GetFileName(dir)));
    }
}
