using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace CodexSplash
{
    internal sealed partial class Target
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Rect { public int Left, Top, Right, Bottom; }

        [DllImport("dwmapi.dll", EntryPoint="DwmGetWindowAttribute")]
        static extern int FrameBounds(IntPtr window, int attribute, out Rect bounds, int bytes);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window, out Rect bounds);
        [DllImport("user32.dll", CharSet=CharSet.Unicode)]
        static extern IntPtr SendMessageTimeout(IntPtr window, uint message, IntPtr w, IntPtr l,
            uint flags, uint timeout, out IntPtr result);

        IntPtr restored;

        // The launcher is PerMonitorV2. The DWM bounds are physical pixels without
        // Win11's invisible resize margins, including for negative monitor coordinates.
        public IntPtr ObserveWindow(bool restore, out Rectangle bounds)
        {
            bounds = Rectangle.Empty;
            if (config.mode == "terminal" && !Started) return IntPtr.Zero;
            IntPtr h = FindWindow();
            if (h == IntPtr.Zero) return IntPtr.Zero;
            if (IsIconic(h))
            {
                if (restore && h != restored) { restored = h; ShowWindowAsync(h, 9); }
                return IntPtr.Zero;
            }
            Rect rect;
            if (FrameBounds(h, 9, out rect, 16) != 0 && !GetWindowRect(h, out rect))
                return IntPtr.Zero;
            var r = Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);
            if (r.Width < 64 || r.Height < 64 || !Screen.FromRectangle(r).Bounds.IntersectsWith(r))
                return IntPtr.Zero;
            bounds = r;
            return h;
        }

        // WM_NULL has no side effects. Use a short bounded check because a visible
        // top-level window may still be blocked initializing its message loop.
        public static bool Responsive(IntPtr window)
        {
            IntPtr result;
            const uint blockAbortOnHangOrExit = 0x0001 | 0x0002 | 0x0020;
            return SendMessageTimeout(window, 0, IntPtr.Zero, IntPtr.Zero,
                blockAbortOnHangOrExit, 24, out result) != IntPtr.Zero;
        }
    }

    // Only geometry and a target identifier are cached. Never write launcher
    // settings while launching, and never use cached geometry as a ready signal.
    internal sealed class WindowProbe
    {
        sealed class Placement
        {
            public string Key { get; set; }
            public int X { get; set; }
            public int Y { get; set; }
            public int Width { get; set; }
            public int Height { get; set; }
        }

        readonly Target target;
        readonly string cache, key;
        Rectangle cached;
        public Rectangle Bounds { get; private set; }
        IntPtr observed;
        long stableSince = -1;
        public bool Ready { get; private set; }

        public WindowProbe(Target target, Config cfg, string file)
        {
            this.target = target;
            cache = Path.Combine(Path.GetDirectoryName(file), ".splash-window.json");
            string identity = cfg.target.mode + "\n" + cfg.target.command + "\n" + cfg.target.windowProcess;
            using (var sha = System.Security.Cryptography.SHA256.Create())
                key = Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(identity.ToUpperInvariant())));
        }

        public Rectangle Initial(Rectangle fallback)
        {
            Rectangle live;
            if (target.ObserveWindow(false, out live) != IntPtr.Zero) return live;
            try
            {
                var data = new FileInfo(cache);
                if (!data.Exists || data.Length > 4096 || (data.Attributes & FileAttributes.ReparsePoint) != 0)
                    return fallback;
                var p = new JavaScriptSerializer().Deserialize<Placement>(File.ReadAllText(cache));
                if (p != null && p.Key == key && p.Width >= 64 && p.Height >= 64 && p.Width <= 32768 && p.Height <= 32768)
                {
                    var r = new Rectangle(p.X, p.Y, p.Width, p.Height);
                    var visible = Rectangle.Intersect(r, Screen.FromRectangle(r).Bounds);
                    if (visible.Width >= 64 && visible.Height >= 64 && SystemInformation.VirtualScreen.Contains(r))
                        return cached = r;
                }
            }
            catch (Exception) { } // An unavailable or out-of-date cache never blocks launch.
            return fallback;
        }

        public void Observe(long now, bool match, bool waitReady)
        {
            if (!target.Started || target.Error != null) return;
            Rectangle r;
            IntPtr h = target.ObserveWindow(true, out r);
            if (h != observed || r != Bounds)
            {
                stableSince = -1;
                observed = h;
                Bounds = r;
                if (match && h != IntPtr.Zero)
                    Log.Write("window match hwnd=" + h + " x=" + r.X + " y=" + r.Y + " size=" + r.Width + "x" + r.Height);
            }
            if (!waitReady || Ready) return;
            if (h == IntPtr.Zero || !Target.Responsive(h)) { stableSince = -1; return; }
            if (stableSince < 0) stableSince = now;
            if (now - stableSince < 320) return;
            Ready = true;
            Log.Write("target ready hwnd=" + h + " after=" + now + "ms stable=" + (now - stableSince) + "ms");
        }

        public void Save()
        {
            if (Bounds.IsEmpty || cached == Bounds) return;
            string temp = cache + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                var p = new Placement { Key=key, X=Bounds.X, Y=Bounds.Y, Width=Bounds.Width, Height=Bounds.Height };
                File.WriteAllText(temp, new JavaScriptSerializer().Serialize(p));
                if (!File.Exists(cache)) File.Move(temp, cache);
                else if ((File.GetAttributes(cache) & FileAttributes.ReparsePoint) == 0)
                    File.Replace(temp, cache, null);
            }
            catch (Exception e) { Log.Write("window cache skipped: " + e.Message); }
            finally { try { if (File.Exists(temp)) File.Delete(temp); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        }
    }
}
