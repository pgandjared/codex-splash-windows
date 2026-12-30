using System;
using System.IO;
using System.Linq;
using System.Text;

namespace CodexSplash
{
    // No UI, video decoding or process startup. These fixtures are private to this run.
    internal static class Unit
    {
        private static int passed;

        private static void Check(bool value, string name)
        {
            if (!value) throw new Exception("FAILED: " + name);
            Console.WriteLine("OK  " + name);
            ++passed;
        }

        private static void Reject<T>(Action action, string name, string message = null) where T : Exception
        {
            try { action(); }
            catch (T e)
            {
                if (message != null && !e.Message.Contains(message)) throw;
                Check(true, name);
                return;
            }
            throw new Exception("Expected " + typeof(T).Name + ": " + name);
        }

        private static string Project(string root, int id, string json)
        {
            string path = Directory.CreateDirectory(Path.Combine(root, id.ToString())).FullName;
            File.WriteAllText(Path.Combine(path, "project.json"), json, Encoding.UTF8);
            return path;
        }

        private static void TestMedia(string temp)
        {
            const string scene = "场景类壁纸需先导出为视频";
            const string workshop = @"steamapps\workshop\content\431960";
            string other = Path.Combine(temp, "其他库");
            string root = Path.Combine(temp, workshop);
            string root2 = Path.Combine(other, workshop);
            string video = Project(root, 1, @"{""type"":""video"",""file"":""./sub/蓝色 月亮.MP4"",""title"":""测试 1""}");
            Directory.CreateDirectory(Path.Combine(video, "sub"));
            string movie = Path.Combine(video, @"sub\蓝色 月亮.MP4");
            File.WriteAllText(movie, "");
            string sceneDir = Project(root, 2, @"{""type"":""scene"",""file"":""scene.json""}");
            string package = Project(root2, 3, @"{""type"":""Video"",""file"":""scene.PKG""}");
            string broken = Project(root2, 4, "Not JSON");
            string web = Project(root, 5, @"{""type"":""web"",""file"":""index.html""}");
            string traversal = Project(root, 6, @"{""type"":""Video"",""file"":""../1/sub/蓝色 月亮.MP4""}");
            string url = Project(root, 7, @"{""type"":""Video"",""file"":""https://localhost/a.mp4""}");
            string absolute = Project(root, 8, @"{""type"":""Video"",""file"":""C:/absolute.mp4""}");
            string missing = Project(root, 9, @"{""type"":""video"",""file"":""missing.mp4""}");
            string mkv = Project(root2, 10, @"{""TYPE"":""VIDEO"",""file"":""2.mkv""}");
            File.WriteAllText(Path.Combine(mkv, "2.mkv"), "");
            string noJson = Directory.CreateDirectory(Path.Combine(root2, "11")).FullName;
            string pkg = Path.Combine(noJson, "scene.pkg");
            File.WriteAllText(pkg, "");
            string rooted = Project(root, 12, @"{""type"":""video"",""file"":""\\rooted.mp4""}");
            string stream = Project(root, 13, @"{""type"":""video"",""file"":""test.mp4:alt.mp4""}");
            // Cover modern nested VDF and legacy numbered entries, including duplicate paths.
            File.WriteAllText(Path.Combine(temp, @"steamapps\libraryfolders.vdf"),
                "\"libraryfolders\"\n{\n\"0\" {\n  \"path\" \"" + temp.Replace(@"\", @"\\") +
                "\"\n}\n\"1\"  \"" + other.Replace(@"\", @"\\") + "\"\n}");

            foreach (string ext in new[] { ".mp4", ".WebM", ".mkv", ".MOV" })
            {
                string file = Path.Combine(temp, "有空格 test" + ext);
                File.WriteAllText(file, "");
                Check(Media.Resolve(file) == file, "Direct " + ext);
            }
            Check(Media.Resolve(video) == movie, "Project directory");
            Check(Media.Resolve(Path.Combine(video, "project.json")) == movie, "Project file");
            Reject<InvalidDataException>(() => Media.Resolve(sceneDir), "Scene project", scene);
            Reject<InvalidDataException>(() => Media.Resolve(package), "Package reference", scene);
            Reject<InvalidDataException>(() => Media.Resolve(pkg), "Direct package", scene);
            Reject<InvalidDataException>(() => Media.Resolve(noJson), "Folder containing a package", scene);
            Reject<InvalidDataException>(() => Media.Resolve(broken), "Malformed JSON", "无法解析");
            Reject<InvalidDataException>(() => Media.Resolve(web), "Web wallpaper", "不是视频");
            Reject<InvalidDataException>(() => Media.Resolve(traversal), "Directory traversal", "越界");
            Reject<InvalidDataException>(() => Media.Resolve(url), "URL in project");
            Reject<InvalidDataException>(() => Media.Resolve(absolute), "Absolute path in project");
            Reject<FileNotFoundException>(() => Media.Resolve(missing), "Missing video", "找不到");
            Reject<InvalidDataException>(() => Media.Resolve(rooted), "Rooted path in project");
            Reject<InvalidDataException>(() => Media.Resolve(stream), "Alternate data stream");
            Reject<InvalidDataException>(() => Media.Resolve(@"\\server\share\film.mp4"), "UNC path");
            Reject<NotSupportedException>(() => Media.Resolve("https://localhost/film.mp4"), "Direct URL");

            Wallpaper[] items = Media.Scan(temp).ToArray();
            Check(items.Length == 13 && items.Count(i => i.Error == null) == 2 &&
                items.Any(i => i.Title == "测试 1" && i.Video == movie), "Two libraries, per-item errors and Unicode titles");
            Check(items.All(i => i.Error != null || i.Video == Media.Resolve(i.Project)), "Reopen listed projects");
            Check(Media.Scan(root).Count() == 9, "Scan 431960");
            Check(Media.Scan(Path.GetDirectoryName(root)).Count() == 9, "Scan content");
            Check(Media.Scan(Path.GetDirectoryName(Path.GetDirectoryName(root))).Count() == 9, "Scan workshop");
            Check(Media.Scan(Path.Combine(temp, "steamapps")).Count() == 9, "Scan steamapps");
            Check(Media.Scan(video).Single().Video == movie, "Scan project directory");
            Check(Media.Scan(Path.Combine(video, "project.json")).Single().Video == movie, "Scan project file");
            Check(Media.Scan(@"\\server\share\wallpaper").Single().Error != null, "Reject UNC scan");
            Check(Media.Scan(Path.Combine(root, "missing")).Single().Error != null, "Report missing directory");
        }

        private static void TestConfig(string temp)
        {
            string file = Path.Combine(temp, "config.json");
            var config = new Config {
                media = @"视频\片头 1.mkv", durationSeconds = 3.5, allowSkip = false, mute = false,
                target = new TargetConfig { mode = "terminal", command = "demo", arguments = new[] { "", "含 空格", "\"quoted\"", @"C:\test\" } }
            };
            config.Save(file);
            Config loaded = Config.Load(file);
            Check(loaded.media == config.media && loaded.durationSeconds == 3.5 && !loaded.allowSkip && !loaded.mute &&
                loaded.target.mode == "terminal" && loaded.target.command == "demo" &&
                loaded.target.arguments.SequenceEqual(config.target.arguments), "JSON round trip with arguments");
            loaded.volume = 0;
            loaded.Save(file);
            Check(Config.Load(file).volume == 0, "Replace saved config");
            Check(Config.Absolute(loaded.media, file) == Path.Combine(temp, loaded.media), "Media relative to config");
            Reject<InvalidDataException>(() => new Config { volume = 101 }.Validate(), "Reject excessive volume");
            Reject<InvalidDataException>(() => new Config { durationSeconds = -1 }.Validate(), "Reject negative duration");
            Reject<InvalidDataException>(() => new Config { fadeMs = 3001 }.Validate(), "Reject excessive fade");
            loaded.target.arguments = new[] { "a\0b" };
            Reject<InvalidDataException>(() => loaded.Save(file), "Reject NUL in argument");
            loaded.target.arguments = new string[] { null };
            Reject<InvalidDataException>(loaded.Validate, "Reject null argument");
        }

        private static void TestTarget(string temp)
        {
            Check(Target.Quote("") == "\"\"" && Target.Quote("--quiet") == "--quiet", "Empty and simple arguments");
            Check(Target.Quote(@"C:\two words\") == "\"C:\\two words\\\\\"", "Trailing backslash in quoted path");
            Check(Target.Quote("a\\\"b") == "\"a\\\\\\\"b\"", "Backslash before embedded quote");
            string file = Path.Combine(temp, "config.json");
            string exe = Path.Combine(temp, "mock target.exe");
            string cmd = Path.Combine(temp, "mock.cmd");
            File.WriteAllText(exe, "");
            File.WriteAllText(cmd, "");
            Check(Target.Executable(@".\mock target", file, false) == exe, "Relative executable with spaces");
            string oldPath = Environment.GetEnvironmentVariable("PATH");
            try
            {
                Environment.SetEnvironmentVariable("PATH", temp);
                Check(Target.Executable("mock", file, true) == cmd, "Terminal command lookup");
                Reject<FileNotFoundException>(() => Target.Executable("mock.cmd", file, false), "Reject batch in desktop mode");
            }
            finally { Environment.SetEnvironmentVariable("PATH", oldPath); }
            Reject<InvalidDataException>(() => Target.Executable(typeof(Unit).Assembly.Location, file, false), "Reject self-launch");
        }

        public static int Main()
        {
            try
            {
                string temp = Directory.CreateDirectory(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,
                    "模拟 Steam " + Guid.NewGuid().ToString("N"))).FullName;
                TestMedia(temp);
                TestConfig(temp);
                TestTarget(temp);
                Console.WriteLine("{0} tests passed", passed);
                return 0;
            }
            catch (Exception e)
            {
                Console.Error.WriteLine(e);
                return 1;
            }
        }
    }
}
