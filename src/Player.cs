using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.ApplicationDirectory | DllImportSearchPath.System32)]

namespace CodexSplash
{
    // One owner thread for libmpv. The form must keep pumping messages while mpv creates
    // and destroys its native child HWND. No native waits or GPU calls run on the UI thread.
    internal sealed class Player
    {
        const string Lib = "libmpv-2.dll";
        [StructLayout(LayoutKind.Sequential)]
        struct Event { public int Id, Error; public ulong Reply; public IntPtr Data; }
        [DllImport(Lib)] static extern IntPtr mpv_create();
        [DllImport(Lib)] static extern int mpv_initialize(IntPtr h);
        [DllImport(Lib)] static extern void mpv_terminate_destroy(IntPtr h);
        [DllImport(Lib)] static extern int mpv_set_option_string(IntPtr h, string name, string value);
        [DllImport(Lib)] static extern int mpv_set_property_string(IntPtr h, string name, string value);
        [DllImport(Lib)] static extern int mpv_command(IntPtr h, IntPtr[] args);
        [DllImport(Lib)] static extern IntPtr mpv_wait_event(IntPtr h, double seconds);
        [DllImport(Lib)] static extern IntPtr mpv_error_string(int code);
        [DllImport(Lib)] static extern IntPtr mpv_get_property_string(IntPtr h, string name);
        [DllImport(Lib)] static extern void mpv_free(IntPtr p);
        [DllImport(Lib)] static extern int mpv_request_log_messages(IntPtr h, string level);

        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        readonly Config config;
        readonly IntPtr hwnd;
        readonly string file;
        readonly bool welcome;
        public volatile bool FillWelcome;
        IntPtr handle;
        public volatile bool Stop, Done;
        public volatile string Error;
        public volatile Stopwatch Clock;
        public volatile float LengthSeconds, PositionSeconds, Opacity = 1;
        public volatile int LastProgress;
        public volatile bool Ended;

        public Player(Config config, IntPtr hwnd, string file, bool welcome)
        {
            this.config = config;
            this.hwnd = hwnd;
            this.file = file;
            this.welcome = welcome;
        }
        public void Start()
        {
            var worker = new Thread(Play) { IsBackground = true, Name = "libmpv" };
            worker.Start();
        }

        static void Check(int result, string name)
        {
            if (result < 0) throw new InvalidOperationException(name + " / " + Marshal.PtrToStringAnsi(mpv_error_string(result)));
        }
        void Set(string key, string value) { Check(mpv_set_option_string(handle, key, value), key); }
        string Property(string name)
        {
            IntPtr data = mpv_get_property_string(handle, name);
            if (data == IntPtr.Zero) return "?";
            try { return Marshal.PtrToStringAnsi(data); }
            finally { mpv_free(data); }
        }
        static IntPtr Utf8(string s)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(s + "\0");
            IntPtr p = Marshal.AllocHGlobal(bytes.Length);
            Marshal.Copy(bytes, 0, p, bytes.Length);
            return p;
        }
        void Load(string path)
        {
            // Use argv, not mpv's command parser. A path may contain spaces, #, or non-ASCII characters.
            var args = new[] { Utf8("loadfile"), Utf8(path), Utf8("replace"), IntPtr.Zero };
            try { Check(mpv_command(handle, args), "loadfile"); }
            finally { foreach (IntPtr arg in args) Marshal.FreeHGlobal(arg); }
        }
        void Initialize()
        {
            handle = mpv_create();
            if (handle == IntPtr.Zero) throw new InvalidOperationException("无法创建播放器。");
            Set("config", "no");
            Set("load-scripts", "no");
            Set("ytdl", "no");
            Set("terminal", "no");
            Set("input-default-bindings", "no");
            Set("input-vo-keyboard", "no");
            Set("osc", "no");
            Set("osd-level", "0");
            Set("sub-auto", "no");
            Set("sid", "no");
            Set("audio-file-auto", "no");
            Set("autoload-files", "no");
            Set("access-references", "no");
            Set("keep-open", "no");
            Set("idle", "yes");
            Set("wid", hwnd.ToInt64().ToString(Inv));
            Set("vo", "gpu-next");
            Set("gpu-api", "d3d11");
            Set("gpu-context", "d3d11");
            Set("hwdec", "d3d11va,auto");
            Set("keepaspect", "yes");
            if (config.untilReady)
            {
                Set("loop-file", "inf");
                Log.Write("loop-file=inf until target is ready");
            }
            if (welcome)
            {
                Set("background", "color");
                Set("background-color", "#eef1fa");
            }
            Set("volume", config.volume.ToString(Inv));
            if (config.mute || config.volume == 0) Set("aid", "no");
            Check(mpv_initialize(handle), "mpv_initialize");
            mpv_request_log_messages(handle, "error");
        }
        void Play()
        {
            try
            {
                string video = Media.Resolve(Config.Absolute(config.media, file));
                if (Stop) return;
                Initialize();
                if (Stop) return;
                bool filling = welcome && FillWelcome;
                if (filling) mpv_set_property_string(handle, "panscan", "1");
                Load(video);
                string lastPos = null, lastDrop = "?", lastDecoderDrop = "?", decoder = "?";
                int nextStats = 0, nextPosition = 0, lastVolume = config.volume;
                while (!Stop && !Ended)
                {
                    if (welcome && FillWelcome != filling)
                    {
                        filling = FillWelcome;
                        mpv_set_property_string(handle, "panscan", filling ? "1" : "0");
                    }
                    var ev = (Event)Marshal.PtrToStructure(mpv_wait_event(handle, 0.012), typeof(Event));
                    switch (ev.Id)
                    {
                        case 1: Ended = true; break;
                        case 2: // MPV_EVENT_LOG_MESSAGE, only errors requested
                            string msg = Marshal.PtrToStringAnsi(Marshal.ReadIntPtr(ev.Data, 2 * IntPtr.Size));
                            if (msg != null) Log.Write("mpv " + msg.Trim());
                            break;
                        case 7: // MPV_EVENT_END_FILE
                            int reason = Marshal.ReadInt32(ev.Data);
                            if (reason == 4) Check(Marshal.ReadInt32(ev.Data, 4), "播放失败");
                            if (reason == 5) throw new InvalidDataException("请选择本地视频文件，无法加载播放列表。");
                            if (Clock == null && !Stop) throw new InvalidDataException("视频未能开始播放。");
                            Ended = true;
                            break;
                        case 21: // MPV_EVENT_PLAYBACK_RESTART, first frame presented
                            if (Clock != null) { LastProgress = (int)Clock.ElapsedMilliseconds; break; }
                            if (Property("width") == "?") throw new InvalidDataException("文件没有可播放的视频轨。");
                            float duration;
                            if (Single.TryParse(Property("duration"), NumberStyles.Float, Inv, out duration))
                                LengthSeconds = duration;
                            Clock = Stopwatch.StartNew();
                            Log.Write("first frame " + Property("width") + "x" + Property("height") +
                                " fps=" + Property("container-fps") + " codec=" + Property("video-codec") +
                                " hwdec=" + Property("hwdec-current") + " vo=" + Property("current-vo") +
                                " duration=" + LengthSeconds.ToString(Inv) + " audio=" + Property("aid"));
                            break;
                    }
                    if (Clock == null || Ended) continue;
                    int elapsed = (int)Clock.ElapsedMilliseconds;
                    if (elapsed >= nextPosition)
                    {
                        string pos = Property("time-pos");
                        if (pos != lastPos) { LastProgress = elapsed; lastPos = pos; }
                        float position;
                        if (Single.TryParse(pos, NumberStyles.Float, Inv, out position)) PositionSeconds = position;
                        nextPosition = elapsed + ((LengthSeconds - PositionSeconds) * 1000 < config.fadeMs + 300 ? 12 : 120);
                    }
                    if (elapsed >= nextStats)
                    {
                        lastDrop = Property("frame-drop-count");
                        lastDecoderDrop = Property("decoder-frame-drop-count");
                        decoder = Property("hwdec-current");
                        nextStats = elapsed + 200;
                    }
                    int volume = (int)Math.Round(config.volume * Opacity);
                    if (!config.mute && volume != lastVolume)
                    {
                        mpv_set_property_string(handle, "volume", volume.ToString(Inv));
                        lastVolume = volume;
                    }
                }
                if (Stop && !config.mute) mpv_set_property_string(handle, "mute", "yes");
                if (Clock != null) Log.Write("player end at=" + Clock.ElapsedMilliseconds + "ms hwdec=" + decoder +
                    " dropped=" + lastDrop + " decoder-dropped=" + lastDecoderDrop);
            }
            catch (Exception ex)
            {
                Error = ex is DllNotFoundException ? "未找到可用的 libmpv-2.dll，请按 README 恢复播放库。" : ex.Message;
                Log.Write("media error: " + Error);
            }
            finally
            {
                Ended = true;
                if (handle != IntPtr.Zero) mpv_terminate_destroy(handle);
                Done = true;
            }
        }
    }
}
