using System;
using System.IO;
using System.Diagnostics;
using System.Web.Script.Serialization;
using System.Threading;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("Codex Splash")]
[assembly: System.Reflection.AssemblyProduct("Codex Splash")]
[assembly: System.Reflection.AssemblyVersion("1.1.0.0")]
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]

namespace CodexSplash
{
    internal static class Program
    {
        [STAThread]
        static int Main(string[] argv)
        {
            bool quiet = Array.IndexOf(argv, "--quiet") >= 0;
            try
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                string file = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config.json");
                string media = null, action = "launch", previewData = null;
                bool bypass = false;
                for (int i = 0; i < argv.Length; i++)
                {
                    string key = argv[i];
                    switch (key)
                    {
                        case "--preview-data":
                            if (action != "launch" || ++i == argv.Length) throw new ArgumentException("预览参数无效。");
                            previewData = argv[i];
                            action = "--preview";
                            break;
                        case "--settings": case "--preview":
                            if (action != "launch") throw new ArgumentException("只能选择一个操作。");
                            action = key; break;
                        case "--quiet": break;
                        case "--no-splash": bypass = true; break;
                        case "--config": case "--media": case "--log":
                            if (++i == argv.Length) throw new ArgumentException(key + " 需要路径。");
                            string value = Path.GetFullPath(argv[i]);
                            if (key == "--config") file = value;
                            if (key == "--media") media = value;
                            if (key == "--log")
                            {
                                if (!value.EndsWith(".log", StringComparison.OrdinalIgnoreCase))
                                    throw new ArgumentException("日志文件需要 .log 扩展名。");
                                Log.FileName = value;
                            }
                            break;
                        default: throw new ArgumentException("未知参数 " + key + "，请查阅 README.md。");
                    }
                }
                Log.Write("begin " + action);
                Config config = previewData == null ? Config.Load(file) :
                    new JavaScriptSerializer().Deserialize<Config>(previewData);
                config.Validate();
                if (media != null) config.media = media;
                if (action == "--settings")
                {
                    using (var settings = new Settings(config, file)) Application.Run(settings);
                }
                else if (action == "--preview") Preview(config, file);
                else if (bypass || !config.enabled)
                {
                    var target = new Target(config.target, file);
                    target.Start();
                    var wait = Stopwatch.StartNew();
                    while (wait.ElapsedMilliseconds < 10000 && !target.Finished)
                    {
                        target.TryFocus();
                        Thread.Sleep(70);
                    }
                    if (!target.Started || target.Error != null) throw new Exception(target.Error ?? "启动请求超时。");
                }
                else
                {
                    using (var splash = new Splash(config, file, false))
                    {
                        Application.Run(splash);
                        if (splash.Failure != null) throw new Exception("启动目标程序失败。\n" + splash.Failure);
                        if (splash.PlaybackFailure != null) return 2;
                    }
                }
                return 0;
            }
            catch (Exception e)
            {
                Log.Write("error: " + e.Message);
                if (!quiet) MessageBox.Show(e.Message + "\n\n日志文件\n" + Log.FileName, "Codex Splash",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return 1;
            }
        }

        public static void Preview(Config config, string configFile)
        {
            // Run on a separate process when invoked by Settings, isolating GPU or decoder failures.
            if (Application.MessageLoop)
            {
                var copy = config.Clone();
                copy.media = Config.Absolute(copy.media, configFile);
                copy.workshopRoot = "";
                // A preview may inspect the chosen window's bounds. It never dispatches the target.
                copy.target.arguments = new string[0];
                copy.target.workingDirectory = "";
                string data = new JavaScriptSerializer().Serialize(copy);
                var info = new ProcessStartInfo(Application.ExecutablePath, "--preview-data " + Target.Quote(data))
                    { UseShellExecute = false };
                using (Process.Start(info)) { }
                return;
            }
            using (var splash = new Splash(config, configFile, true))
            {
                Application.Run(splash);
                if (splash.PlaybackFailure != null) throw new Exception(splash.PlaybackFailure);
            }
        }
    }
}
