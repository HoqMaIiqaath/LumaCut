using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace LumaCut
{
    internal static class FfmpegProcess
    {
        // Quote Windows argv according to CommandLineToArgvW; never execute through a shell.
        static string Quote(string arg)
        {
            var b = new StringBuilder("\"");
            int slashes = 0;
            foreach (char c in arg)
            {
                if (c == '\\')
                {
                    slashes++;
                    continue;
                }

                b.Append('\\', c == '"' ? slashes * 2 + 1 : slashes);
                b.Append(c);
                slashes = 0;
            }

            b.Append('\\', slashes * 2);
            return b.Append('"').ToString();
        }

        internal static byte[] Run(string exe, IList<string> args, Action<string> line, CancellationToken token, string workingDirectory = null)
        {
            token.ThrowIfCancellationRequested();
            string executable = AppPaths.FfmpegTool(exe);
            var pi = new ProcessStartInfo(executable, string.Join(" ", args.Select(Quote)))
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardErrorEncoding = Encoding.UTF8
            };
            if (workingDirectory != null)
                pi.WorkingDirectory = workingDirectory;
            using (var p = new Process
            {
                StartInfo = pi
            })
            using (var bytes = new MemoryStream())
            {
                try
                {
                    p.Start();
                }
                catch (Win32Exception e)
                {
                    string recovery = executable == exe ? "请安装完整版 FFmpeg 并将 bin 目录加入 PATH。"
                        : "请检查程序目录中的 runtime\\ffmpeg 是否完整。";
                    throw new InvalidOperationException("无法启动 " + exe + "。" + recovery, e);
                }

                using (token.Register(delegate
                {
                    try
                    {
                        if (!p.HasExited)
                            p.Kill();
                    }
                    catch (InvalidOperationException)
                    {
                    }
                    catch (Win32Exception)
                    {
                    }
                }))
                {
                    Task<string> errors = p.StandardError.ReadToEndAsync();
                    if (line == null)
                        p.StandardOutput.BaseStream.CopyTo(bytes);
                    else
                    {
                        string s;
                        while ((s = p.StandardOutput.ReadLine()) != null)
                            line(s);
                    }

                    p.WaitForExit();
                    string details = errors.GetAwaiter().GetResult();
                    token.ThrowIfCancellationRequested();
                    if (p.ExitCode != 0)
                    {
                        if (details.Length > 2200)
                            details = details.Substring(details.Length - 2200);
                        throw new IOException(exe + " 处理失败：" + details.Trim());
                    }

                    return bytes.ToArray();
                }
            }
        }
    }
}
