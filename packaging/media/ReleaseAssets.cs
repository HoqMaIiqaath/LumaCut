using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Threading;
using System.Web.Script.Serialization;

internal sealed class ReleaseAsset
{
    public string url { get; set; }
    public string sha256 { get; set; }
    public string prefix { get; set; }
    public string folder { get; set; }
    public bool keepPaths { get; set; }
    public string[] files { get; set; }
}

internal static class ReleaseAssets
{
    internal static Dictionary<string, ReleaseAsset> Read(string manifest)
    {
        return new JavaScriptSerializer().Deserialize<Dictionary<string, ReleaseAsset>>(File.ReadAllText(manifest));
    }

    internal static string Fetch(ReleaseAsset asset, string cache, Action<long, long> progress, CancellationToken cancel)
    {
        var uri = new Uri(asset.url);
        string name = Path.GetFileName(uri.LocalPath);
        string dest = Path.Combine(cache, name);
        bool cached = File.Exists(dest);
        string candidate = cached ? dest : dest + "." + Guid.NewGuid().ToString("N") + ".partial";
        try
        {
            if (!cached)
            {
                var request = (HttpWebRequest)WebRequest.Create(uri);
                request.UserAgent = "LumaCut";
                request.Timeout = request.ReadWriteTimeout = 30000;
                using (cancel.Register(request.Abort))
                using (var response = request.GetResponse())
                using (var input = response.GetResponseStream())
                using (var output = File.Create(candidate))
                {
                    var buffer = new byte[65536];
                    var clock = Stopwatch.StartNew();
                    int count;
                    while ((count = input.Read(buffer, 0, buffer.Length)) != 0)
                    {
                        cancel.ThrowIfCancellationRequested();
                        output.Write(buffer, 0, count);
                        if (progress != null && clock.ElapsedMilliseconds >= 100)
                        {
                            progress(output.Position, response.ContentLength);
                            clock.Restart();
                        }
                    }
                }
            }
            cancel.ThrowIfCancellationRequested();
            using (var stream = File.OpenRead(candidate))
            using (var sha = SHA256.Create())
            {
                string digest = BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "");
                if (!digest.Equals(asset.sha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("校验不符：" + name + (cached ? "。将它移出下载缓存后重试。" : "。请重新下载。"));
            }
            if (!cached) File.Move(candidate, dest);
            return dest;
        }
        catch (WebException e)
        {
            cancel.ThrowIfCancellationRequested();
            throw new IOException("无法从 " + uri.Host + " 下载 " + name + "：" + e.Message, e);
        }
        finally { if (!cached && File.Exists(candidate)) File.Delete(candidate); }
    }

    internal static void Extract(string decoder, ReleaseAsset asset, string archive, string runtime)
    {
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
        var args = new[] { asset.keepPaths ? "x" : "e", archive, "-o" + folder, "-y", "-bso0", "-bsp0" };
        var quoted = args.Concat(entries.Select(name => name.Replace('/', '\\'))).Select(arg => "\"" + arg + "\"");
        using (var proc = Process.Start(new ProcessStartInfo(decoder, string.Join(" ", quoted))
            { UseShellExecute = false, CreateNoWindow = true }))
        {
            proc.WaitForExit();
            if (proc.ExitCode != 0) throw new IOException("无法展开 " + Path.GetFileName(archive) + "：" + proc.ExitCode);
        }
        foreach (string name in asset.files)
            if (!File.Exists(Path.Combine(folder, asset.keepPaths ? name : Path.GetFileName(name))))
                throw new InvalidDataException("压缩包缺少 " + name);
    }
}
