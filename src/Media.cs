using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace CodexSplash
{
    internal sealed class Wallpaper
    {
        public string Title, Project, Video, Error;
        public bool NonVideo;
    }

    internal static class Media
    {
        private const string Scene = "场景类壁纸需先导出为视频";
        private const string Project = "project.json";
        private static readonly HashSet<string> Formats = new HashSet<string>(
            new[] { ".mp4", ".webm", ".mkv", ".mov", ".m4v", ".avi", ".ts", ".m2ts", ".mpg", ".mpeg", ".wmv" },
            StringComparer.OrdinalIgnoreCase);

        private static bool Same(string a, string b)
        {
            return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }

        internal static string Local(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new InvalidDataException("请选择本地视频或壁纸项目。");
            string full = Path.GetFullPath(path);
            if (!Regex.IsMatch(full, @"^[A-Za-z]:\\[^:]*$") ||
                new DriveInfo(full.Substring(0, 1)).DriveType == DriveType.Network)
                throw new InvalidDataException("仅支持本地磁盘上的视频和壁纸项目。");
            return full;
        }

        private static string Video(string path)
        {
            string ext = Path.GetExtension(path);
            if (Same(ext, ".pkg")) throw new InvalidDataException(Scene);
            if (!Formats.Contains(ext)) throw new InvalidDataException("不支持的媒体类型，请选择 MP4、WebM、MKV 或 MOV 等本地视频。");
            if (!File.Exists(path)) throw new FileNotFoundException("找不到视频文件：" + path);
            return path;
        }

        public static string Resolve(string path)
        {
            string full = Local(path);
            if (Directory.Exists(full)) full = Path.Combine(full, Project);
            if (!Same(Path.GetFileName(full), Project)) return Video(full);
            return ReadProject(new Wallpaper { Project = full });
        }

        private static string Field(Dictionary<string, object> data, string key)
        {
            object value;
            return data.TryGetValue(key, out value) ? value as string : null;
        }

        private static string ReadProject(Wallpaper item)
        {
            string dir = Path.GetDirectoryName(item.Project);
            FileInfo info = new FileInfo(item.Project);
            if (!info.Exists)
            {
                if (Directory.Exists(dir) && Directory.GetFiles(dir, "*.pkg").Length != 0)
                {
                    item.NonVideo = true;
                    throw new InvalidDataException(Scene);
                }
                throw new FileNotFoundException("找不到壁纸的 project.json：" + dir);
            }
            if ((info.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("project.json 不能为符号链接。");
            const int maxBytes = 4 * 1024 * 1024;
            if (info.Length > maxBytes) throw new InvalidDataException("project.json 超过 4 MiB，已略过。");

            string json = File.ReadAllText(item.Project, Encoding.UTF8);
            Dictionary<string, object> data;
            try
            {
                var reader = new JavaScriptSerializer { MaxJsonLength = maxBytes };
                data = reader.DeserializeObject(json) as Dictionary<string, object>;
                if (data == null) throw new FormatException();
                data = new Dictionary<string, object>(data, StringComparer.OrdinalIgnoreCase);
            }
            catch (Exception e)
            {
                throw new InvalidDataException("无法解析壁纸的 project.json。", e);
            }

            string title = Field(data, "title");
            if (!string.IsNullOrWhiteSpace(title)) item.Title = title;
            string type = (Field(data, "type") ?? "").Trim();
            string file = Field(data, "file") ?? "";
            bool scene = Same(type, "scene") || file.EndsWith(".pkg", StringComparison.OrdinalIgnoreCase);
            if (scene || !Same(type, "video"))
            {
                item.NonVideo = true;
                throw new InvalidDataException(scene ? Scene : "此项目不是视频壁纸，已略过。");
            }
            if (string.IsNullOrWhiteSpace(file)) throw new InvalidDataException("视频壁纸的 project.json 缺少 file 字段。");

            // Workshop metadata is external input. Only follow relative files inside this project.
            if (Path.IsPathRooted(file) || file.Contains(":"))
                throw new InvalidDataException("壁纸的 file 必须是项目内的相对路径。");
            string path = dir;
            foreach (string part in file.Split('\\', '/'))
            {
                if (part == "." || part.Length == 0) continue;
                if (part == ".." || part != part.TrimEnd(' ', '.') || part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                    throw new InvalidDataException("壁纸的 file 包含越界或无效路径。");
                path = Path.Combine(path, part);
                if ((File.Exists(path) || Directory.Exists(path)) &&
                    (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidDataException("壁纸的 file 不能经过符号链接或联接点。");
            }
            string safe = Local(path);
            if (!safe.StartsWith(dir.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("壁纸的 file 指向项目之外。");
            return Video(safe);
        }

        internal static IEnumerable<string> Libraries(string selected)
        {
            var roots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (selected != null) roots.Add(selected);
            else
            {
                foreach (string key in new[] { @"HKEY_CURRENT_USER\Software\Valve\Steam",
                    @"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", @"HKEY_LOCAL_MACHINE\SOFTWARE\Valve\Steam" })
                {
                    try
                    {
                        string path = Registry.GetValue(key, key.StartsWith("HKEY_CURRENT_USER") ? "SteamPath" : "InstallPath", null) as string;
                        if (!string.IsNullOrWhiteSpace(path)) roots.Add(Local(path));
                    }
                    catch (Exception) { } // A missing or unreadable Steam installation is optional.
                }
                roots.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam"));
            }
            var libraries = new HashSet<string>(roots, StringComparer.OrdinalIgnoreCase);
            // New Steam uses "path" in a nested object. Older VDF files use numbered keys.
            foreach (string root in roots)
            {
                string vdf = Path.Combine(root, @"steamapps\libraryfolders.vdf");
                if (!File.Exists(vdf)) continue;
                try
                {
                    foreach (string line in File.ReadLines(vdf, Encoding.UTF8))
                    {
                        Match match = Regex.Match(line, @"^\s*""(?:path|\d+)""\s+""([a-z]:[\\/][^""]*)""", RegexOptions.IgnoreCase);
                        if (!match.Success) continue;
                        try { libraries.Add(Local(match.Groups[1].Value.Replace(@"\\", @"\"))); }
                        catch (Exception) { } // Ignore an invalid drive without losing the next library.
                    }
                }
                catch (Exception) { } // The main library remains usable if libraryfolders.vdf is inaccessible.
            }
            return libraries;
        }

        private static IEnumerable<string> Projects(string root, bool manual)
        {
            if (Same(Path.GetFileName(root), Project)) return new[] { root };
            string direct = Path.Combine(root, Project);
            if (File.Exists(direct)) return new[] { direct };
            string folder = null;
            foreach (string suffix in new[] { @"steamapps\workshop\content\431960", @"workshop\content\431960", @"content\431960", "431960" })
            {
                string candidate = Path.Combine(root, suffix);
                if (Directory.Exists(candidate)) { folder = candidate; break; }
            }
            if (folder == null)
            {
                if (!manual || File.Exists(Path.Combine(root, @"steamapps\libraryfolders.vdf"))) return new string[0];
                folder = root;
                if (Directory.GetFiles(folder, "*.pkg").Length != 0) return new[] { direct };
            }
            // Stay one level below 431960. Never recurse into arbitrary project contents.
            var projects = new List<string>();
            foreach (string child in Directory.GetDirectories(folder))
            {
                string project = Path.Combine(child, Project);
                if (File.Exists(project) || Regex.IsMatch(Path.GetFileName(child), @"^\d+$")) projects.Add(project);
            }
            projects.Sort(StringComparer.OrdinalIgnoreCase);
            return projects;
        }

        public static IEnumerable<Wallpaper> Scan(string root)
        {
            string selected = null;
            string invalid = null;
            try { if (!string.IsNullOrWhiteSpace(root)) selected = Local(root); }
            catch (Exception e) { invalid = e.Message; }
            if (invalid != null)
            {
                yield return new Wallpaper { Title = root, Project = root, Error = invalid };
                yield break;
            }
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string library in Libraries(selected))
            {
                IEnumerable<string> projects = null;
                string error = null;
                try { projects = Projects(library, Same(library, selected)); }
                catch (Exception e) { error = e.Message; }
                if (error != null)
                {
                    yield return new Wallpaper { Title = library, Project = library, Error = error };
                    continue;
                }
                foreach (string project in projects)
                {
                    if (!seen.Add(project)) continue;
                    var item = new Wallpaper { Title = new DirectoryInfo(Path.GetDirectoryName(project)).Name, Project = project };
                    try { item.Video = ReadProject(item); }
                    catch (Exception e) { item.Error = e.Message; }
                    yield return item;
                }
            }
        }
    }
}
