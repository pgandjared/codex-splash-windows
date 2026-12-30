using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;

namespace CodexSplash
{
    // This test drives only the WPF controls of the Manager instance it constructs.
    // It never sends input to other windows and never invokes Launch or Preview.
    internal static class ManagerTests
    {
        static readonly string Root = AppDomain.CurrentDomain.BaseDirectory;
        static string stateFolder = Root;
        static string Settings { get { return Path.Combine(stateFolder, "config.json"); } }
        static string Library { get { return Path.Combine(stateFolder, "library.json"); } }
        static readonly JavaScriptSerializer Json = new JavaScriptSerializer();
        static Window shell;
        static int passed;

        static void Check(bool result, string label)
        {
            if (!result) throw new Exception(label);
            Console.WriteLine("PASS " + label);
            passed++;
        }

        static void Pump()
        {
            var frame = new DispatcherFrame();
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background,
                new Action(() => frame.Continue = false));
            Dispatcher.PushFrame(frame);
        }

        static void PumpFor(int milliseconds)
        {
            var timer = Stopwatch.StartNew();
            while (timer.ElapsedMilliseconds < milliseconds) { Pump(); Thread.Sleep(16); }
        }

        static Manager Open(params string[] workshopRoots)
        {
            // Always inject an explicit set. No test should enumerate the user's Steam libraries.
            var manager = new Manager(stateFolder, () => workshopRoots);
            shell = manager.Window;
            shell.WindowStartupLocation = WindowStartupLocation.Manual;
            shell.Left = -24000;
            shell.Top = -24000;
            shell.ShowInTaskbar = shell.ShowActivated = false;
            shell.Opacity = 0;
            shell.Show();
            WaitFor(() => manager.Ready, "Manager ready");
            return manager;
        }

        static void WaitFor(Func<bool> ready, string label, int timeout = 10000)
        {
            var timer = Stopwatch.StartNew();
            do
            {
                Pump();
                if (ready()) return;
                Thread.Sleep(12);
            } while (timer.ElapsedMilliseconds < timeout);
            var note = shell.FindName("Note") as TextBlock;
            var titles = Cards().Select(c => Find<TextBlock>(c, "Title")).Where(t => t != null);
            throw new TimeoutException(label + (note == null ? "" : " / " + note.Text) +
                " / cards: " + String.Join(", ", titles.Select(t => t.Text)));
        }

        static T Find<T>(DependencyObject root, string name) where T : FrameworkElement
        {
            T item = root as T;
            if (item != null && item.Name == name) return item;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                var found = Find<T>(VisualTreeHelper.GetChild(root, i), name);
                if (found != null) return found;
            }
            return null;
        }

        static T Control<T>(string name) where T : FrameworkElement
        {
            T control = shell.FindName(name) as T;
            if (control == null) throw new Exception("Missing control: " + name);
            return control;
        }

        static FrameworkElement[] Cards()
        {
            return Control<UniformGrid>("Cards").Children.Cast<FrameworkElement>().ToArray();
        }

        static FrameworkElement Card(string title)
        {
            return Cards().Single(c => Find<TextBlock>(c, "Title").Text.Contains(title));
        }

        static bool Loaded(FrameworkElement card)
        {
            var cover = Find<Border>(card, "Cover");
            var brush = cover == null ? null : cover.Background as ImageBrush;
            return brush != null && brush.ImageSource != null && brush.ImageSource.Width > 0;
        }

        static void Click(ButtonBase control)
        {
            if (control == null || !control.IsEnabled || !control.IsVisible)
                throw new Exception("Control unavailable: " + (control == null ? "null" : control.Name));
            // Invoke WPF's normal click path including ToggleButton.OnToggle.
            typeof(ButtonBase).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(control, null);
            Pump();
        }

        static void DropFile(string path)
        {
            var data = new DataObject(DataFormats.FileDrop, new[] { path });
            var ctor = typeof(DragEventArgs).GetConstructor(
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null,
                new[] { typeof(IDataObject), typeof(DragDropKeyStates), typeof(DragDropEffects),
                    typeof(DependencyObject), typeof(Point) }, null);
            if (ctor == null) throw new Exception("WPF DragEventArgs constructor not found.");
            foreach (var ev in new[] { DragDrop.PreviewDragOverEvent, DragDrop.PreviewDropEvent })
            {
                var args = (DragEventArgs)ctor.Invoke(new object[] {
                    data, DragDropKeyStates.None, DragDropEffects.Copy, shell, new Point(180, 230) });
                args.RoutedEvent = ev;
                shell.RaiseEvent(args);
            }
            Pump();
        }

        static string Digest(string path)
        {
            using (var stream = File.OpenRead(path))
            using (var sha = SHA256.Create()) return Convert.ToBase64String(sha.ComputeHash(stream));
        }

        static int SavedCount()
        {
            var data = Json.Deserialize<Dictionary<string, object>>(File.ReadAllText(Library));
            return ((System.Collections.ICollection)data["items"]).Count;
        }

        static void Verify()
        {
            string original = Path.Combine(Root, "media", "intro.mp4");
            string dragged = Path.Combine(Root, "拖入 样片.mp4");
            string first = Path.Combine(Root, "本地 甲.mp4");
            string second = Path.Combine(Root, "本地 乙.mp4");
            var copies = new[] { dragged, first, second };
            foreach (string copy in copies) File.Copy(original, copy);
            string hash = Digest(original);
            // No launchable target or launcher binary is installed in the test directory.
            var target = new { mode = "desktop", command = "nonexistent-test-target.exe",
                arguments = new[] { "--option", "参数 示例" }, workingDirectory = "", windowProcess = "",
                preserved = 999 };
            var config = new { media = "media/intro.mp4", target, enabled = true, allowSkip = false,
                fadeMs = 543, durationSeconds = 0, volume = 65, mute = false, extra = "unchanged" };
            File.WriteAllText(Settings, Json.Serialize(config));
            File.WriteAllText(Library, Json.Serialize(new { version = 1,
                items = new[] { new { Media = config.media, Title = "intro" } } }));
            var manager = Open();
            WaitFor(() => Cards().Length == 1, "Initial card");
            WaitFor(() => Loaded(Cards()[0]), "Initial thumbnail (FFmpeg/FFprobe required)", 40000);
            Check(Find<Border>(Card("intro"), "Badge").IsVisible, "Current card has its badge");
            Check(File.ReadAllText(Settings) == Json.Serialize(config), "Loading does not change preferences");
            Check(Control<RadioButton>("Fullscreen").IsChecked==true &&
                Control<RadioButton>("Full").IsChecked==true && !Control<RadioButton>("Custom").IsVisible &&
                Control<RadioButton>("MatchWindow").IsChecked==false && Control<RadioButton>("UntilReady").IsChecked==false,
                "Legacy config keeps fullscreen and complete playback without either override");

            DropFile(dragged);
            WaitFor(() => Cards().Length == 2, "PreviewDrop");
            Check(SavedCount() == 2, "WPF FileDrop appends a persisted card");
            WaitFor(() => Cards().All(Loaded), "Dropped video cover", 40000);
            manager.AddFiles(new[] { first, second, first, dragged });
            WaitFor(() => Cards().Length == 4, "Multiple selection");
            Check(SavedCount() == 4, "File picker import path deduplicates and appends both new videos");
            WaitFor(() => Cards().All(Loaded), "Real covers on all cards", 80000);
            var local = Card("本地 甲");
            string specs = Find<TextBlock>(local, "Specs").Text;
            Check(specs.Contains("3840") && specs.Contains("2160") && specs.Contains("60")
                && Find<TextBlock>(local, "Duration").Text.Length > 0, "Cover metadata displays resolution, fps and duration");
            Check(Config.Load(Settings).media == config.media, "Import keeps the existing choice");

            Click(Find<Button>(Card("拖入 样片"), "Choose"));
            WaitFor(() => Config.Absolute(Config.Load(Settings).media, Settings) == dragged, "Selected media");
            Check(Cards().Count(c => Find<Border>(c, "Badge").IsVisible) == 1 &&
                Find<Border>(Card("拖入 样片"), "Badge").IsVisible, "Card click saves media and moves the current badge");
            var outline = Find<Border>(Card("拖入 样片"), "Outline").BorderBrush as SolidColorBrush;
            Check(outline != null && outline.Color.A > 0, "Selected card has a visible outline");

            Click(Control<RadioButton>("Centered"));
            Click(Control<RadioButton>("Short"));
            Check(Config.Load(Settings).durationSeconds == 4 && !Config.Load(Settings).fullscreen,
                "Centered window and four-second cap saved immediately");
            Click(Control<RadioButton>("MatchWindow"));
            var follow=Config.Load(Settings);
            Check(follow.matchWindow && !follow.fullscreen && !follow.untilReady && follow.durationSeconds==4,
                "Follow Codex changes only the frame override and preserves the four-second cap");
            Click(Control<RadioButton>("UntilReady"));
            follow=Config.Load(Settings);
            Check(follow.matchWindow && !follow.fullscreen && follow.untilReady && follow.durationSeconds==4 &&
                Find<Button>(Card("intro"),"Preview").ToolTip.ToString().Contains("完整"),
                "Follow loading independently overrides the cap and explains full previews");
            string beforeRestart=File.ReadAllText(Settings);
            shell.Close();
            shell=null;
            Pump();
            Open();
            Check(Control<RadioButton>("MatchWindow").IsChecked==true &&
                Control<RadioButton>("UntilReady").IsChecked==true &&
                Control<RadioButton>("Short").IsChecked==false && Control<RadioButton>("Centered").IsChecked==false &&
                File.ReadAllText(Settings)==beforeRestart, "Both overrides survive restart without rewriting settings");
            Click(Control<RadioButton>("Fullscreen"));
            follow=Config.Load(Settings);
            Check(!follow.matchWindow && follow.fullscreen && follow.untilReady && follow.durationSeconds==4,
                "Returning to fullscreen keeps follow loading");
            Click(Control<RadioButton>("Full"));
            Check(Config.Load(Settings).durationSeconds == 0 && !Config.Load(Settings).untilReady,
                "Full playback disables follow loading and clears the cap immediately");
            Click(Control<RadioButton>("Mute"));
            Check(Config.Load(Settings).mute, "Mute saved immediately");
            Click(Control<RadioButton>("Sound"));
            Check(!Config.Load(Settings).mute, "Sound enabled immediately");
            Control<Slider>("Volume").Value = 37;
            WaitFor(() => Config.Load(Settings).volume == 37, "Volume save", 1000);
            Check(Control<TextBlock>("Percent").Text.Contains("37"), "Volume slider updates the label and config");
            string persisted = File.ReadAllText(Settings);
            var data = Json.Deserialize<Dictionary<string, object>>(persisted);
            Check(Json.Serialize(data["target"]) == Json.Serialize(target) && (string)data["extra"] == config.extra &&
                Config.Load(Settings).fadeMs == 543 && !Config.Load(Settings).allowSkip, "Target, skip, fade and extra fields preserved");

            Click(Find<Button>(Card("本地 乙"), "Remove"));
            WaitFor(() => Cards().Length == 3, "Remove a card");
            Check(SavedCount() == 3 && Digest(second) == hash, "Remove changes the library only");
            Click(Control<Button>("Undo"));
            WaitFor(() => Cards().Length == 4, "Undo card removal");
            Check(SavedCount() == 4 && Card("本地 乙") != null, "Undo persists the restored card");
            Check(File.ReadAllText(Settings) == persisted && copies.All(p => Digest(p) == hash)
                && Digest(original) == hash, "All source files intact and settings unchanged after remove/undo");
            WaitFor(() => Cards().All(Loaded), "Restored cover", 40000);
            shell.Close();
            shell = null;
            Pump();

            data["durationSeconds"]=2.75;
            data["fullscreen"]=false;
            File.WriteAllText(Settings,Json.Serialize(data));
            Open();
            shell.Width=shell.MinWidth;
            shell.Height=shell.MinHeight;
            shell.UpdateLayout();
            Check(Control<RadioButton>("Centered").IsChecked==true && Control<RadioButton>("Custom").IsChecked==true &&
                Control<RadioButton>("Custom").Content.ToString().Contains("2.75"),
                "Custom durations and centered mode render correctly after opening the manager");
            var controls = new FrameworkElement[] {
                Control<RadioButton>("MatchWindow"), Control<RadioButton>("UntilReady"),
                Control<RadioButton>("Custom"), Control<Slider>("Volume"),
                Control<CheckBox>("AutoSync"), Control<Button>("Add")
            };
            Check(controls.All(c => c.IsVisible && c.ActualWidth>0 &&
                c.TranslatePoint(new Point(c.ActualWidth,c.ActualHeight),shell).X<=shell.ActualWidth &&
                c.TranslatePoint(new Point(c.ActualWidth,c.ActualHeight),shell).Y<=shell.ActualHeight),
                "All follow controls and original toolbar fit even at minimum size");
            Click(Control<RadioButton>("UntilReady"));
            Click(Control<RadioButton>("MatchWindow"));
            Click(Find<Button>(Card("intro"),"Choose"));
            follow=Config.Load(Settings);
            Check(follow.matchWindow && follow.untilReady && follow.durationSeconds==2.75 && !follow.fullscreen &&
                follow.media=="media/intro.mp4" && follow.volume==37, "Card selection preserves follow modes and custom duration");
            Click(Control<RadioButton>("Custom"));
            follow=Config.Load(Settings);
            Check(follow.matchWindow && !follow.untilReady && follow.durationSeconds==2.75,
                "Custom duration can be restored without changing frame mode");
            Click(Control<RadioButton>("UntilReady"));
            Click(Control<RadioButton>("Short"));
            Click(Control<RadioButton>("Centered"));
            follow=Config.Load(Settings);
            Check(!follow.matchWindow && !follow.untilReady && !follow.fullscreen && follow.durationSeconds==4,
                "Centered and four-second options fully replace both overrides in the saved config");
            WaitFor(() => Cards().All(Loaded), "Final cached covers", 40000);
            shell.Close();
            shell=null;
            Pump();
        }

        static string Project(string workshop, string id, string title, string type, string name)
        {
            var directory = Directory.CreateDirectory(Path.Combine(workshop, id)).FullName;
            File.WriteAllText(Path.Combine(directory, "project.json"),
                Json.Serialize(new { title, type, file = name }));
            return Path.Combine(directory, name);
        }

        sealed class LibraryView
        {
            public List<Entry> items { get; set; }
        }

        static List<Entry> SavedEntries()
        {
            return Json.Deserialize<LibraryView>(File.ReadAllText(Library)).items;
        }

        static bool IsFile(Entry entry, string path)
        {
            return String.Equals(Media.Resolve(Config.Absolute(entry.Media, Settings)), path,
                StringComparison.OrdinalIgnoreCase);
        }

        static bool HasCard(string title)
        {
            return Cards().Any(c => Find<TextBlock>(c, "Title").Text.Contains(title));
        }

        static void VerifySync()
        {
            stateFolder = Directory.CreateDirectory(Path.Combine(Root, "sync")).FullName;
            string workshop = Path.Combine(stateFolder, @"测试 库\steamapps\workshop\content\431960");
            string other = Path.Combine(stateFolder, @"第二库\steamapps\workshop\content\431960");
            string emptyLibrary = Directory.CreateDirectory(Path.Combine(stateFolder,"新建库")).FullName;
            string firstSubscription = Path.Combine(emptyLibrary,@"steamapps\workshop\content\431960");
            string original = Path.Combine(Root, "media", "intro.mp4");
            string direct = Project(workshop, "1001", "直接路径", "video", "直接 视频.mp4");
            string known = Project(workshop, "1002", "已收录", "video", "known.mp4");
            string newVideo = Project(workshop, "1003", "启动发现", "video", "discover.mp4");
            // A mirrored subscription has a distinct path and file name, but the same Steam ID.
            string mirror = Project(other, "1002", "镜像副本", "video", "mirror.mp4");
            foreach (string output in new[] { direct, known, newVideo, mirror }) File.Copy(original, output);
            File.WriteAllText(Project(workshop, "1004", "场景项目", "scene", "scene.pkg"), "scene fixture");
            File.WriteAllText(Project(workshop, "1005", "网页项目", "web", "index.html"), "web fixture");
            // A valid MP4 beside a web/scene project is not itself a video wallpaper.
            File.Copy(original, Path.Combine(workshop, "1005", "preview.mp4"));
            string project = Path.Combine(workshop, "1002", "project.json");
            File.WriteAllText(Library, Json.Serialize(new { version = 1, items = new[] {
                new Entry { Media = original, Title = "intro" },
                new Entry { Media = direct, Title = "直接路径" },
                new Entry { Media = project, Title = "已收录" } } }));
            File.WriteAllText(Settings, Json.Serialize(new {
                media = original, volume = 33, mute = false, enabled = true, allowSkip = true, durationSeconds = 4,
                target = new { mode = "desktop", command = "no-real-target.exe", arguments = new string[0] },
                futureOption = "must remain byte-for-byte identical"
            }) + Environment.NewLine);
            byte[] configBefore = File.ReadAllBytes(Settings);
            string videoHash = Digest(original);

            Open(workshop, other);
            var toggle = Control<CheckBox>("AutoSync");
            Check(toggle.IsChecked == true, "Existing v1 libraries default to automatic workshop sync");
            WaitFor(() => HasCard("启动发现"), "Startup scan", 25000);
            Check(Cards().Length == 4 && SavedCount() == 4, "Startup adds to an existing library");
            var entries = SavedEntries();
            Check(entries.Count(e => IsFile(e, direct)) == 1 && entries.Count(e => IsFile(e, known)) == 1 &&
                  entries.Count(e => IsFile(e, newVideo)) == 1, "Direct file and manifest entries deduplicate by video");
            Check(!HasCard("镜像副本") && entries.Count(e => IsFile(e, known) || IsFile(e, mirror)) == 1,
                "One Steam subscription ID across two libraries has only one card");
            Check(!HasCard("场景项目") && !HasCard("网页项目"), "Scene and web projects ignored");
            WaitFor(() => Cards().All(Loaded), "Startup scan covers", 60000);

            // Use real file system events only. No calls to manager scan or watcher internals.
            string live = Project(other, "1006", "实时新增", "video", "延迟 视频.mp4");
            PumpFor(2600);
            Check(!HasCard("实时新增") && SavedCount() == 4, "Manifest alone is not a complete download");
            string staged = live + ".part";
            File.Copy(original, staged);
            File.Move(staged, live);
            // Keep an otherwise valid file open for writing past the normal debounce interval.
            // No bytes are changed while releasing the lock, so the deferred retry matters.
            using (File.Open(live, FileMode.Open, FileAccess.Write, FileShare.Read))
            {
                PumpFor(2800);
                Check(!HasCard("实时新增") && SavedCount() == 4, "Writer lock prevents importing an unfinished video");
            }
            WaitFor(() => HasCard("实时新增"), "Watching a delayed MP4 rename", 25000);
            Check(SavedCount() == 5, "Second library retries successfully after the writer closes");
            Check(Find<Border>(Card("实时新增"), "Fresh").IsVisible, "Automatically discovered card has its new badge");
            WaitFor(() => Loaded(Card("实时新增")), "Watcher thumbnail", 40000);
            Check(SavedEntries().Count(e => IsFile(e, live)) == 1 && Cards().Length == 5,
                "Watcher persisted the new wallpaper and displayed its real thumbnail");
            string manifest = Path.Combine(Path.GetDirectoryName(live), "project.json");
            string text = File.ReadAllText(manifest);
            for (int i = 0; i < 4; i++) File.WriteAllText(manifest, text);
            PumpFor(3500);
            Check(Cards().Length == 5 && SavedCount() == 5 && SavedEntries().Count(e => IsFile(e, live)) == 1,
                "Repeated change events never duplicate the card");
            Check(File.ReadAllBytes(Settings).SequenceEqual(configBefore), "Auto-sync preserves config bytes");

            // Remove only the synthetic files created above, exactly as an unsubscribe would.
            File.Delete(manifest);
            File.Delete(live);
            Directory.Delete(Path.GetDirectoryName(live));
            WaitFor(() => HasCard("实时新增") && Find<TextBlock>(Card("实时新增"), "Missing").IsVisible,
                "Deleted project status", 25000);
            Check(Find<TextBlock>(Card("实时新增"), "Missing").Text.Contains("源壁纸已移除")
                && SavedCount() == 5, "Deleted wallpaper stays in the library with a missing-source label");
            Project(other, "1006", "实时新增", "video", "延迟 视频.mp4");
            File.Copy(original, live);
            WaitFor(() => !Find<TextBlock>(Card("实时新增"), "Missing").IsVisible && Loaded(Card("实时新增")),
                "Resubscribed wallpaper status", 40000);
            Check(SavedCount() == 5 && Cards().Length == 5, "Returning source restores its original card");

            Click(Find<Button>(Card("启动发现"), "Remove"));
            WaitFor(() => !HasCard("启动发现") && SavedCount() == 4, "Hide a synced card");
            string hiddenManifest = Path.Combine(workshop, "1003", "project.json");
            File.WriteAllText(hiddenManifest, File.ReadAllText(hiddenManifest));
            PumpFor(3500);
            Check(!HasCard("启动发现") && SavedCount() == 4 && Digest(newVideo) == videoHash,
                "Removing a card is respected by automatic sync");

            Click(toggle);
            Check(toggle.IsChecked == false, "Automatic sync can be disabled");
            string manual = Project(workshop, "1007", "手动同步", "video", "manual.mp4");
            File.Copy(original, manual);
            PumpFor(4500);
            Check(!HasCard("手动同步") && SavedCount() == 4, "Disabled watcher does not import a new subscription");
            shell.Close();
            shell = null;
            Pump();
            Open(workshop, other, firstSubscription);
            toggle = Control<CheckBox>("AutoSync");
            PumpFor(2900);
            Check(toggle.IsChecked == false && !HasCard("手动同步") && SavedCount() == 4,
                "Disabled state survives a restart and suppresses startup import");
            // This pending item forces the explicit sync to schedule another pass. Between
            // passes the user hides a just-restored wallpaper again. The newest choice wins.
            string pending = Project(other, "1008", "等候下载", "video", "pending.mp4");
            File.Copy(original, pending);
            using (File.Open(pending, FileMode.Open, FileAccess.Write, FileShare.Read))
            {
                Click(Control<Button>("Scan"));
                WaitFor(() => HasCard("手动同步") && HasCard("启动发现"), "Manual workshop sync", 25000);
                Check(HasCard("启动发现"), "Manual sync also restores deliberately hidden wallpapers");
                Check(toggle.IsChecked == false && Cards().Length == 6 && SavedCount() == 6 && !HasCard("等候下载"),
                    "Manual sync imports while automatic sync stays off");
                Click(Find<Button>(Card("启动发现"), "Remove"));
                WaitFor(() => !HasCard("启动发现") && SavedCount() == 5, "Hide a just-restored card");
            }
            WaitFor(() => HasCard("等候下载"), "Retry of manual sync after pending download completes", 20000);
            WaitFor(() => Cards().All(Loaded), "Manual sync thumbnails", 40000);
            Check(!HasCard("启动发现") && Cards().Length == 6 && SavedCount() == 6 &&
                SavedEntries().All(e => !IsFile(e, newVideo)),
                "Manual sync retry respects removal after the first pass");
            Check(File.ReadAllBytes(Settings).SequenceEqual(configBefore) &&
                Find<Border>(Card("intro"), "Badge").IsVisible, "Sync never changes the active intro or config bytes");
            Check(new[] { original, direct, known, newVideo, mirror, live, manual, pending }.All(file => Digest(file) == videoHash),
                "Source videos remain intact");

            Click(toggle);
            PumpFor(2100);
            Check(toggle.IsChecked == true && !Directory.Exists(firstSubscription) && !HasCard("启动发现"),
                "Re-enabling sync respects hidden entries and leaves empty Steam libraries untouched");
            string first = Project(firstSubscription,"1009","新库首张","video","first.mp4");
            File.Copy(original,first);
            WaitFor(() => HasCard("新库首张"), "First subscription in a new 431960 directory", 18000);
            WaitFor(() => Loaded(Card("新库首张")), "First subscription thumbnail", 40000);
            Check(Cards()[0]==Card("新库首张") && SavedCount()==7 && SavedEntries().Count(e=>IsFile(e,first))==1,
                "A newly created workshop directory adds its first subscription at the front");
            string late = Project(firstSubscription,"1010","修复后的视频","video","late.mp4");
            string incomplete=Path.Combine(Path.GetDirectoryName(late),"project.json");
            File.WriteAllText(incomplete,"{\"type\":\"video\",");
            File.Copy(original,late);
            PumpFor(2300);
            Check(SavedCount()==7 && !HasCard("修复后的视频"), "Partial JSON never adds an incomplete card");
            Project(firstSubscription,"1010","修复后的视频","video","late.mp4");
            WaitFor(()=>HasCard("修复后的视频") && Loaded(Card("修复后的视频")), "Manifest completion", 30000);
            Check(SavedCount()==8 && File.ReadAllBytes(Settings).SequenceEqual(configBefore),
                "A completed manifest updates the card wall without switching the current intro");
        }

        [STAThread]
        public static int Main(string[] args)
        {
            // Never run against an existing config, even if the test binary is copied next to the launcher.
            if (!new DirectoryInfo(Root).Name.StartsWith("CodexSplash-UI-", StringComparison.Ordinal) ||
                File.Exists(Settings) || File.Exists(Library)) return 2;
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
            try
            {
                if (!args.Contains("--sync-only")) Verify();
                VerifySync();
                Console.WriteLine("{0} WPF integration checks passed.", passed);
                return 0;
            }
            catch (Exception e)
            {
                Console.Error.WriteLine(e);
                return 1;
            }
            finally
            {
                if (shell != null) shell.Close();
                app.Shutdown();
            }
        }
    }
}
