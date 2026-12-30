using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using System.Diagnostics;
using System.Globalization;

namespace CodexSplash
{
    internal sealed class TargetConfig
    {
        public const string App = @"shell:AppsFolder\OpenAI.Codex_2p2nqsd0c76g0!App";
        public string mode = "desktop";
        public string command = App;
        public string[] arguments = new string[0];
        public string workingDirectory = "";
        public string windowProcess = "";
    }

    internal sealed class Config
    {
        public bool enabled = true;
        public string media = "media/intro.mp4";
        public string workshopRoot = "";
        public bool fullscreen = true;
        // Optional overrides. Old files keep their original size and timing.
        public bool matchWindow = false;
        public bool untilReady = false;
        public double durationSeconds;
        public int fadeMs = 350;
        public bool allowSkip = true;
        public bool mute = true;
        public int volume = 65;
        public TargetConfig target = new TargetConfig();

        public static string Absolute(string value, string configFile)
        {
            if (String.IsNullOrWhiteSpace(value)) throw new InvalidDataException("文件路径为空。");
            string expanded = Environment.ExpandEnvironmentVariables(value.Trim());
            return Path.GetFullPath(Path.Combine(Path.GetDirectoryName(configFile), expanded));
        }

        public void Validate()
        {
            if (Double.IsNaN(durationSeconds) || durationSeconds > 86400 ||
                (durationSeconds != 0 && durationSeconds < 0.1))
                throw new InvalidDataException("durationSeconds 应为 0 或 0.1 到 86400 秒。");
            if (volume < 0 || volume > 100 || fadeMs < 0 || fadeMs > 3000)
                throw new InvalidDataException("volume 应在 0 到 100 之间，fadeMs 应在 0 到 3000 之间。");
            if (target == null || (target.mode != "desktop" && target.mode != "terminal") ||
                String.IsNullOrWhiteSpace(target.command))
                throw new InvalidDataException("请检查 target.command 和 target.mode（desktop 或 terminal）。");
            if (target.arguments == null || target.arguments.Any(s => s == null || s.Contains("\0")))
                throw new InvalidDataException("target.arguments 必须是字符串数组。");
        }

        public Config Clone()
        {
            var js = new JavaScriptSerializer();
            return js.Deserialize<Config>(js.Serialize(this));
        }

        public static Config Load(string file)
        {
            string text = File.ReadAllText(file, Encoding.UTF8);
            var value = new JavaScriptSerializer().Deserialize<Config>(text);
            if (value == null) throw new InvalidDataException("配置内容为空。");
            value.Validate();
            return value;
        }

        public void Save(string file)
        {
            Validate();
            var js = new JavaScriptSerializer();
            // Format scalar values separately to keep paths and argument quoting intact.
            var data = new StringBuilder("{\r\n");
            Action<string, object> field = (name, value) =>
                data.Append("  \"").Append(name).Append("\": ").Append(js.Serialize(value)).Append(",\r\n");
            field("enabled", enabled);
            field("media", media);
            field("workshopRoot", workshopRoot);
            field("fullscreen", fullscreen);
            field("matchWindow", matchWindow);
            field("untilReady", untilReady);
            field("durationSeconds", durationSeconds);
            field("fadeMs", fadeMs);
            field("allowSkip", allowSkip);
            field("mute", mute);
            field("volume", volume);
            data.Append("  \"target\": {\r\n");
            data.Append("  "); field("mode", target.mode);
            data.Append("  "); field("command", target.command);
            data.Append("  "); field("arguments", target.arguments);
            data.Append("  "); field("workingDirectory", target.workingDirectory);
            data.Append("    \"windowProcess\": ").Append(js.Serialize(target.windowProcess)).Append("\r\n  }\r\n}\r\n");
            string temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temp, data.ToString(), new UTF8Encoding(false));
                if (File.Exists(file)) File.Replace(temp, file, null);
                else File.Move(temp, file);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
    }

    internal static class Log
    {
        static readonly object Sync = new object();
        static readonly int Pid = Process.GetCurrentProcess().Id;
        static readonly Stopwatch Elapsed = Stopwatch.StartNew();
        internal static string FileName = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "splash.log");

        public static void Write(string message)
        {
            lock (Sync)
            {
                string line = String.Format(CultureInfo.InvariantCulture, "{0:yyyy-MM-dd HH:mm:ss.fff} [{1} +{2}ms] {3}\r\n",
                    DateTime.Now, Pid, Elapsed.ElapsedMilliseconds, message.Replace('\n', ' ').Replace('\r', ' '));
                for (int i = 0; i < 2; ++i)
                {
                    try
                    {
                        if (File.Exists(FileName) && new FileInfo(FileName).Length > 1024 * 1024)
                            File.WriteAllText(FileName, "", Encoding.UTF8);
                        File.AppendAllText(FileName, line, Encoding.UTF8);
                        return;
                    }
                    catch
                    {
                        FileName = Path.Combine(Path.GetTempPath(), "CodexSplash.log");
                    }
                }
            }
        }
    }
}
