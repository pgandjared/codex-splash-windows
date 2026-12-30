using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace CodexSplash
{
    internal sealed class Splash : Form
    {
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int code);
        readonly Config config;
        readonly string file;
        readonly Target target;
        readonly WindowProbe probe;
        readonly bool welcome, square;
        readonly Image poster;
        readonly Panel videoHost;
        readonly PictureBox posterLayer;
        bool awaitingFrame, rippleFinished;
        const int RippleMs = 420;
        readonly Timer pulse = new Timer { Interval = 12 };
        readonly Stopwatch watch = new Stopwatch();
        Player player;
        bool leaving, canClose, escDown, buttonDown, fading;
        long nextFocus, nextObservation, readyFadeAt = -1;
        const long ReadyTimeout = 30000;
        public string Failure { get; private set; }
        public string PlaybackFailure { get; private set; }

        public Splash(Config config, string file, bool preview)
        {
            if (preview && config.untilReady)
            {
                // A preview has no launch to synchronize with. Always play one complete pass.
                config = config.Clone();
                config.durationSeconds = 0;
                config.untilReady = false;
            }
            this.file = file;
            var candidate = new Target(config.target, file);
            if (!preview) target = candidate;
            if (config.matchWindow || config.untilReady) probe = new WindowProbe(candidate, config, file);
            Text = "Codex Splash";
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Color.Black;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            var display = Screen.FromPoint(Cursor.Position);
            Rectangle r = config.matchWindow ? display.WorkingArea : display.Bounds;
            if (config.matchWindow || !config.fullscreen) r.Inflate(-r.Width / 10, -r.Height / 10);
            if (config.matchWindow) r = probe.Initial(r);
            Bounds = r;
            try
            {
                // The matching poster and safe crop area belong only to the bundled film.
                string intro = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "media", "Codex-Welcome.mp4");
                welcome = String.Equals(Config.Absolute(config.media, file), intro, StringComparison.OrdinalIgnoreCase);
                if (welcome)
                {
                    // Pick one edit at startup. Do not seek/restart a moving
                    // video on resize and never persist this internal layout.
                    string alternate = Path.Combine(Path.GetDirectoryName(intro), "layouts", "Codex-Welcome-square.mp4");
                    if (ClientSize.Width < 1.46 * ClientSize.Height && File.Exists(alternate))
                    {
                        config = config.Clone();
                        config.media = intro = alternate;
                        square = true;
                    }
                    BackColor = Color.FromArgb(238, 241, 250);
                    string path = Path.ChangeExtension(intro, ".jpg");
                    if (File.Exists(path))
                        using (var image = Image.FromFile(path)) poster = new Bitmap(image);
                }
            }
            catch (Exception) { } // A missing poster must never prevent launching the target.
            this.config = config;
            if (poster != null)
            {
                // A video child HWND paints over its parent's background. Isolate
                // it under a sibling cover until mpv presents a real first frame.
                videoHost = new Panel { Dock = DockStyle.Fill, BackColor = BackColor };
                posterLayer = new PictureBox { Dock = DockStyle.Fill, BackColor = BackColor };
                posterLayer.Paint += DrawPoster;
                posterLayer.MouseDown += delegate(object s, MouseEventArgs e) { OnMouseDown(e); };
                Controls.Add(videoHost);
                Controls.Add(posterLayer);
                posterLayer.BringToFront();
            }
            else if (config.untilReady)
            {
                // For a warm activation the app can be ready before the decoder.
                // Keep the HWND alive for MPV, Esc and close without a black flash.
                awaitingFrame = true;
                Opacity = 0;
            }
            TopMost = true;
            KeyPreview = true;
            pulse.Tick += Step;
        }

        bool SafeCrop
        {
            get
            {
                if (ClientSize.Height <= 0) return false;
                double ratio = (double)ClientSize.Width / ClientSize.Height;
                if (square) return ratio >= .82 && ratio <= 1.50;
                ratio *= 9.0 / 16.0;
                return ratio >= 1.0 / 1.22 && ratio <= 1.22;
            }
        }
        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            if (welcome && player != null) player.FillWelcome = SafeCrop;
        }
        RectangleF PosterBounds()
        {
            float x = (float)ClientSize.Width / poster.Width;
            float y = (float)ClientSize.Height / poster.Height;
            float scale = SafeCrop ? Math.Max(x,y) : Math.Min(x,y);
            float w = scale * poster.Width, h = scale * poster.Height;
            return new RectangleF((ClientSize.Width-w)/2, (ClientSize.Height-h)/2, w, h);
        }
        void DrawPoster(object sender, PaintEventArgs e)
        {
            RectangleF bounds = PosterBounds();
            e.Graphics.DrawImage(poster, bounds);
            long ms = watch.ElapsedMilliseconds;
            if (ms <= 0 || ms >= RippleMs || bounds.Width < 1) return;
            var state = e.Graphics.Save();
            e.Graphics.TranslateTransform(bounds.X + bounds.Width / 2, bounds.Y + bounds.Height / 2);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            float radius = bounds.Width * .04983f;
            Ripple.Draw(e.Graphics, radius, (double)ms / RippleMs, .49, 173);
            if (ms > 80) Ripple.Draw(e.Graphics, radius, (ms - 80.0) / (RippleMs - 80), .34, 115);
            e.Graphics.Restore(state);
        }

        // Same six tangent arcs as the first frame of the bundled film.
        static class Ripple
        {
            static readonly PointF[] Cloud = Outline();
            static PointF[] Outline()
            {
                const double pi = Math.PI, tau = pi * 2;
                var points = new PointF[288];
                for (int i = 0; i < points.Length; i++)
                {
                    double a = pi * .5 + i * tau / points.Length;
                    double local = (a - pi / 12 + tau * 3 + pi / 6) % (pi / 3) - pi / 6;
                    double c = .477 * Math.Cos(local);
                    double r = c + Math.Sqrt(.523 * .523 - .477 * .477 + c * c);
                    points[i] = new PointF((float)(Math.Cos(a) * r), (float)(Math.Sin(a) * r));
                }
                return points;
            }
            public static void Draw(Graphics g, float radius, double t, double spread, int opacity)
            {
                double decay = Math.Pow(1 - t, 1.6);
                int alpha = (int)(opacity * decay * Math.Sin(Math.Min(1, 7 * t) * Math.PI / 2));
                if (alpha < 1) return;
                float size = radius * (float)(1.056 + spread * (1 - decay));
                var state = g.Save();
                g.ScaleTransform(size, size);
                using (var gradient = new LinearGradientBrush(new PointF(-1,-.35f), new PointF(1,.35f),
                    Color.FromArgb(alpha, 128, 82, 204), Color.FromArgb(alpha, 48, 131, 205)))
                using (var line = new Pen(gradient, Math.Max(1.15f, radius * .021f) / size))
                {
                    line.LineJoin = LineJoin.Round;
                    g.DrawPolygon(line, Cloud);
                }
                g.Restore(state);
            }
        }
        void AnimatePoster(long now)
        {
            if (posterLayer == null || rippleFinished || !posterLayer.Visible) return;
            // Invalidate only the mark and its widest halo, once more at the
            // endpoint to erase the last contour even when the decoder is late.
            int pad = (int)Math.Ceiling(PosterBounds().Width * .08) + 4;
            posterLayer.Invalidate(new Rectangle(ClientSize.Width/2-pad, ClientSize.Height/2-pad, pad*2, pad*2));
            if (now >= RippleMs)
            {
                rippleFinished = true;
                Log.Write("ripple finished");
            }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            watch.Start();
            Activate();
            if (target != null) target.Start();
            escDown = Down(27);
            buttonDown = Down(1) || Down(2) || Down(4);
            IntPtr surface = videoHost == null ? Handle : videoHost.Handle;
            player = new Player(config, surface, file, welcome) { FillWelcome = SafeCrop };
            player.Start();
            Log.Write("splash " + Width + "x" + Height + " hwnd=" + Handle + " limit=" + config.durationSeconds +
                " fade=" + config.fadeMs + " skip=" + config.allowSkip +
                " matchWindow=" + config.matchWindow + " untilReady=" + config.untilReady +
                " x=" + Left + " y=" + Top + " poster=" + (poster != null) + " awaitFrame=" + awaitingFrame +
                " layout=" + (square ? "square" : welcome ? "wide" : "original"));
            pulse.Start();
        }

        static bool Down(int key) { return GetAsyncKeyState(key) < 0; }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x100 && m.WParam.ToInt32() == 27 && config.allowSkip && player != null)
            {
                LeaveSplash("Esc");
                return;
            }
            base.WndProc(ref m);
        }
        protected override bool ProcessCmdKey(ref Message msg, Keys key)
        {
            if (key == Keys.Escape && config.allowSkip && player != null) { LeaveSplash("Esc"); return true; }
            return base.ProcessCmdKey(ref msg, key);
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (config.allowSkip && player != null) LeaveSplash("click");
            base.OnMouseDown(e);
        }
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!canClose && player != null && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                LeaveSplash("close");
            }
            base.OnFormClosing(e);
        }
        void LeaveSplash(string reason)
        {
            if (leaving) return;
            leaving = true;
            player.Stop = true;
            // Activate the target while we may still hold foreground rights.
            if (target != null) target.TryFocus();
            Hide();
            Log.Write("splash hidden reason=" + reason);
            if (target != null && config.matchWindow) probe.Save();
            watch.Restart();
        }
        void Step(object sender, EventArgs e)
        {
            if (leaving)
            {
                long ms = watch.ElapsedMilliseconds;
                if (target != null && !target.Finished && ms >= nextFocus)
                {
                    target.TryFocus();
                    nextFocus = ms + 100;
                }
                if (!player.Done && ms < 1800) return;
                if (target != null && !target.Finished && ms < 10000) return;
                if (target != null)
                {
                    Failure = target.Error;
                    if (!target.Started) Failure = "启动请求超时，请检查目标程序。";
                    else if (!target.Finished) Log.Write("focus timeout: window unavailable");
                }
                pulse.Stop();
                canClose = true;
                Close();
                return;
            }
            if (target != null && target.Error != null) { LeaveSplash("target-error"); return; }
            if (player.Ended)
            {
                PlaybackFailure = player.Error;
                LeaveSplash(player.Error == null ? "eof" : "media-error");
                return;
            }
            // A newly activated target or a video child HWND can receive keyboard input.
            // Test only these keys while the splash is visible. Ignore the launching click.
            if (config.allowSkip)
            {
                bool esc = Down(27), button = Down(1) || Down(2) || Down(4);
                if (esc && !escDown) { LeaveSplash("Esc"); return; }
                if (button && !buttonDown && Bounds.Contains(Cursor.Position)) { LeaveSplash("click"); return; }
                escDown = esc; buttonDown = button;
            }
            long now = watch.ElapsedMilliseconds;
            AnimatePoster(now);
            if (target != null && now >= nextObservation)
            {
                if (probe == null) target.ObserveConsole();
                else
                {
                    if (config.untilReady && target.ConsoleExited) { LeaveSplash("target-exit"); return; }
                    probe.Observe(now, config.matchWindow, config.untilReady);
                    var r = probe.Bounds;
                    if (config.matchWindow && !r.IsEmpty && Bounds != r) Bounds = r;
                }
                nextObservation = now + (probe == null ? 100 : 70);
            }
            if (config.untilReady)
            {
                if (now >= ReadyTimeout) { LeaveSplash("ready-timeout"); return; }
                if (probe.Ready)
                {
                    if (awaitingFrame)
                    {
                        Log.Write("warm handoff before video reveal");
                        LeaveSplash("ready");
                        return;
                    }
                    if (readyFadeAt < 0)
                    {
                        readyFadeAt = now;
                        target.TryFocus();
                        Log.Write("fade start at=" + now + "ms (window ready)");
                    }
                    int quickFade = Math.Min(180, config.fadeMs);
                    long passed = now - readyFadeAt;
                    if (passed >= quickFade) { LeaveSplash("ready"); return; }
                    Fade(1.0 - (double)passed / quickFade);
                    return;
                }
            }
            var clock = player.Clock;
            if (clock == null)
            {
                if (watch.ElapsedMilliseconds >= 8000) Timeout("等待视频首帧超时。");
                return;
            }
            if (awaitingFrame)
            {
                awaitingFrame = false;
                Opacity = 1;
                Log.Write("video revealed");
            }
            if (posterLayer != null && posterLayer.Visible)
            {
                posterLayer.Hide();
                Log.Write("poster to video");
            }
            double elapsed = clock.Elapsed.TotalMilliseconds;
            if (elapsed - player.LastProgress > 8000) { Timeout("视频播放停滞。"); return; }
            if (config.untilReady) return; // Ignore clip length and stale time limits across loops.
            double limit = config.durationSeconds * 1000;
            if (limit > 0 && elapsed >= limit) { LeaveSplash("limit"); return; }
            double duration = player.LengthSeconds * 1000;
            // Full playback follows the media timeline, so stalls cannot fade a running video early.
            // A time cap is deliberately a wall-clock deadline measured from the first frame.
            double remaining = limit > 0 ? limit - elapsed : Double.PositiveInfinity;
            if (duration > 0) remaining = Math.Min(remaining, duration - player.PositionSeconds * 1000);
            double fade = config.fadeMs;
            if (limit > 0) fade = Math.Min(fade, limit);
            if (duration > 0) fade = Math.Min(fade, duration);
            if (fade > 0 && remaining < fade && remaining >= -100)
            {
                if (!fading)
                {
                    fading = true;
                    Log.Write("fade start at=" + clock.ElapsedMilliseconds + "ms");
                    if (target != null) target.TryFocus();
                }
                Fade(Math.Max(0, remaining / fade));
            }
            else if (fading)
            {
                // Some containers under-report their duration.
                fading = false;
                player.Opacity = 1;
                Opacity = 1;
            }
        }

        void Fade(double x)
        {
            double opacity = x * x * (3 - 2 * x);
            player.Opacity = (float)opacity;
            Opacity = Math.Max(0.002, opacity);
        }

        void Timeout(string message)
        {
            PlaybackFailure = message;
            Log.Write("media error: " + message);
            LeaveSplash("timeout");
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                pulse.Dispose();
                if (player != null) player.Stop = true;
                if (poster != null) poster.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
