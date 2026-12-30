using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace CodexSplash
{
    internal sealed class CoverData
    {
        public int Width, Height;
        public double Fps, Seconds;
        [ScriptIgnore] public string ImagePath;
    }

    internal static class Covers
    {
        static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

        // Never search the caller's working directory or a dropped video's directory.
        static IEnumerable<string> ToolDirectories()
        {
            string app = AppDomain.CurrentDomain.BaseDirectory;
            yield return app;
            yield return Path.Combine(app, "tools");
            yield return Path.Combine(app, @"ffmpeg\bin");
            foreach (string part in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
            {
                string dir = Environment.ExpandEnvironmentVariables(part.Trim().Trim('"'));
                if (dir.Length >= 3 && dir[1] == ':' && (dir[2] == '\\' || dir[2] == '/')) yield return dir;
            }
            foreach (string root in new[] { @"C:\ffmpeg", Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "ffmpeg") })
            {
                yield return root;
                yield return Path.Combine(root, "bin");
                string[] children;
                try { children = Directory.GetDirectories(root, "ffmpeg*"); }
                catch (IOException) { continue; }
                catch (UnauthorizedAccessException) { continue; }
                foreach (string sub in children.OrderByDescending(p => p, StringComparer.OrdinalIgnoreCase))
                    yield return Path.Combine(sub, "bin");
            }
        }

        static string Tool(string exe)
        {
            foreach (string dir in ToolDirectories())
            {
                string file;
                try { file = Path.Combine(dir, exe); }
                catch (ArgumentException) { continue; }
                if (File.Exists(file)) return file;
            }
            throw new FileNotFoundException("生成封面需要 " + exe + "，请将 FFmpeg 与 FFprobe 放在管理器旁或加入 PATH。");
        }

        static string Run(string program, params string[] args)
        {
            var output = new StringBuilder();
            var start = new ProcessStartInfo(program, String.Join(" ", args.Select(WindowsArgs.Quote))) {
                UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetDirectoryName(program),
                WindowStyle = ProcessWindowStyle.Hidden, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
            };
            using (var child = new Process { StartInfo = start })
            {
                child.OutputDataReceived += (s,e) => { if (e.Data != null && output.Length < 32768) output.AppendLine(e.Data); };
                child.Start();
                child.BeginOutputReadLine();
                child.BeginErrorReadLine();
                if (!child.WaitForExit(15000))
                {
                    try { child.Kill(); } catch (InvalidOperationException) { }
                    throw new TimeoutException("提取视频信息超时，请确认原视频可正常读取。");
                }
                child.WaitForExit(); // Drain outstanding redirected output callbacks.
                return child.ExitCode == 0 ? output.ToString() : null;
            }
        }

        static double Number(string value)
        {
            double n;
            return Double.TryParse(value, NumberStyles.Float, Invariant, out n) &&
                !Double.IsNaN(n) && !Double.IsInfinity(n) ? n : 0;
        }

        static double Rate(string value)
        {
            var parts = value.Split('/');
            double denominator = parts.Length == 2 ? Number(parts[1]) : 1;
            return denominator > 0 ? Number(parts[0]) / denominator : 0;
        }

        static CoverData Probe(string path)
        {
            var text = Run(Tool("ffprobe.exe"), "-v", "error", "-protocol_whitelist", "file",
                "-select_streams", "V:0", "-show_entries",
                "stream=width,height,avg_frame_rate,r_frame_rate,duration:stream_side_data=rotation:format=duration",
                "-of", "default=nw=1", "-i", path);
            var data = new CoverData();
            int angle = 0;
            foreach (string line in (text ?? "").Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string[] field = line.Split('=');
                if (field.Length != 2) continue;
                switch (field[0])
                {
                    case "width": data.Width = (int)Number(field[1]); break;
                    case "height": data.Height = (int)Number(field[1]); break;
                    case "rotation": angle = (int)Number(field[1]); break;
                    case "avg_frame_rate": if (Rate(field[1]) > 0) data.Fps = Rate(field[1]); break;
                    case "r_frame_rate": if (data.Fps <= 0) data.Fps = Rate(field[1]); break;
                    case "duration": if (Number(field[1]) > 0) data.Seconds = Number(field[1]); break;
                }
            }
            if (data.Width <= 0 || data.Height <= 0)
                throw new InvalidDataException("无法读取视频轨，请确认文件完整且可播放。");
            if (angle % 180 != 0 && angle % 90 == 0)
            {
                int width = data.Width; data.Width = data.Height; data.Height = width;
            }
            return data;
        }

        static bool IsJpeg(string path)
        {
            if (!File.Exists(path)) return false;
            using (var file = File.OpenRead(path))
            {
                if (file.Length < 4 || file.ReadByte() != 255 || file.ReadByte() != 216) return false;
                file.Position = file.Length - 2;
                return file.ReadByte() == 255 && file.ReadByte() == 217;
            }
        }

        static void Capture(string path, string output, double duration)
        {
            string ffmpeg = Tool("ffmpeg.exe");
            double position = duration > 0 ? Math.Min(1.7, duration * 0.4) : 0;
            // The bundled signature finishes at 4s. Earlier frames show partial words.
            if (duration > 4.1 && string.Equals(path,
                Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, Store.Welcome)),
                StringComparison.OrdinalIgnoreCase)) position = 4.04;
            // A very short or imperfectly indexed file can return success but produce no frame.
            foreach (double time in new[] { position, 0d }.Distinct())
            {
                string result = Run(ffmpeg, "-nostdin", "-v", "error", "-y", "-protocol_whitelist", "file",
                    "-threads", "2", "-ss", time.ToString("0.######", Invariant), "-i", path, "-map", "0:V:0",
                    "-an", "-sn", "-frames:v", "1", "-filter_threads", "1", "-vf",
                    "scale=840:540:force_original_aspect_ratio=decrease:force_divisible_by=2:flags=lanczos,setsar=1",
                    "-q:v", "2", "-pix_fmt", "yuvj444p", "-update", "1", output);
                if (result != null && IsJpeg(output)) return;
            }
            throw new InvalidDataException("无法生成视频封面，请确认视频能正常解码。");
        }

        static void Publish(string temp, string path)
        {
            try { File.Move(temp, path); }
            catch (IOException)
            {
                if (!File.Exists(path)) throw;
                File.Replace(temp, path, null);
            }
        }

        public static CoverData Read(string video, string cacheRoot)
        {
            var source = new FileInfo(video);
            if (!source.Exists) throw new FileNotFoundException("原视频已移动或丢失。");
            string signature = "v1\n" + source.FullName.ToUpperInvariant() + "\n" + source.Length + "\n" + source.LastWriteTimeUtc.Ticks;
            string key;
            using (var hash = SHA256.Create())
                key = BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(signature))).Replace("-", "");
            string prefix = Path.Combine(Directory.CreateDirectory(cacheRoot).FullName, key);
            string json = prefix + ".json", image = prefix + ".jpg";
            var serializer = new JavaScriptSerializer();
            if (File.Exists(json) && IsJpeg(image))
            {
                try
                {
                    var hit = serializer.Deserialize<CoverData>(File.ReadAllText(json, Encoding.UTF8));
                    if (hit != null && hit.Width > 0 && hit.Height > 0)
                    {
                        hit.ImagePath = image;
                        return hit;
                    }
                }
                catch (ArgumentException) { }
                catch (InvalidOperationException) { }
            }
            var data = Probe(source.FullName);
            string temp = prefix + "." + Guid.NewGuid().ToString("N");
            try
            {
                Capture(source.FullName, temp + ".jpg", data.Seconds);
                File.WriteAllText(temp + ".json", serializer.Serialize(data), new UTF8Encoding(false));
                Publish(temp + ".jpg", image);
                Publish(temp + ".json", json);
                data.ImagePath = image;
                return data;
            }
            finally
            {
                // Only this request's private cache staging files may be removed.
                File.Delete(temp + ".jpg");
                File.Delete(temp + ".json");
            }
        }
    }
}
