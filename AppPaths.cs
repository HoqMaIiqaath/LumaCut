using System;
using System.IO;

namespace LumaCut
{
    internal static class AppPaths
    {
        static string PortableHome()
        {
            // The portable launcher and the extracted editor live in different folders.
            string home = Environment.GetEnvironmentVariable("LUMACUT_PORTABLE_HOME");
            if (string.IsNullOrEmpty(home))
                return null;

            // On Windows, "C:" and "\" are rooted but depend on the current directory.
            if (Path.GetPathRoot(home).Length < 3)
                throw new InvalidOperationException("便携版目录不是完整路径，请从便携版 EXE 启动。");
            return Path.GetFullPath(home);
        }

        internal static string DataFile(string name)
        {
            string home = PortableHome();
            if (home != null) return Path.Combine(home, "LumaCut-data", name);
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LumaCut", name);
        }

        internal static string PortableMediaPath(string fullPath)
        {
            string home = PortableHome();
            if (home == null) return null;
            string prefix = home.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            return fullPath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? fullPath.Substring(prefix.Length) : null;
        }

        internal static string FfmpegTool(string name)
        {
            string folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "runtime", "ffmpeg");
            // The source build uses PATH. Never mix tools from a partial bundle with a system installation.
            return Directory.Exists(folder) ? Path.Combine(folder, name) : name;
        }
    }
}
