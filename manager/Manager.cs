using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Threading;
using Microsoft.Win32;

[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]
[assembly: AssemblyProduct("Codex Splash")]
[assembly: AssemblyTitle("Codex 动画切换")]
[assembly: AssemblyVersion("1.2.0.0")]

namespace CodexSplash
{
    internal sealed partial class Manager
    {
        public Window Window { get; private set; }
        public bool Ready { get; private set; }
        readonly string root, configPath, cache;
        readonly Store store;
        readonly SemaphoreSlim workers = new SemaphoreSlim(2);
        readonly Dictionary<Entry, Grid> cards = new Dictionary<Entry, Grid>();
        readonly UniformGrid wall;
        readonly ScrollViewer scroll;
        readonly Border overlay;
        readonly Slider volume;
        readonly DispatcherTimer clearNote = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
        bool closed, updating, busy;
        Entry removed;
        static readonly string[] Formats = { ".mp4",".webm",".mkv",".mov",".m4v",".avi",".ts",".m2ts",".mpg",".mpeg",".wmv" };
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        T Get<T>(string name) where T : FrameworkElement { return (T)Window.FindName(name); }
        static T Part<T>(FrameworkElement item, string name) where T : FrameworkElement
        {
            return (T)item.FindName(name);
        }
        Brush Paint(string name) { return (Brush)Window.Resources[name]; }
        static Visibility Show(bool on) { return on ? Visibility.Visible : Visibility.Collapsed; }

        public Manager(string directory) : this(directory,null) { }
        internal Manager(string directory, Func<IEnumerable<string>> workshopRoots)
        {
            rootProvider=workshopRoots;
            root = Path.GetFullPath(directory);
            store = new Store(root);
            configPath = Path.Combine(root,"config.json");
            cache = Path.Combine(root,"covers");
            using (var xaml = typeof(Manager).Assembly.GetManifestResourceStream("Shell.xaml"))
                Window = (Window)XamlReader.Load(xaml);
            var area = SystemParameters.WorkArea;
            Window.Width = Math.Min(924,area.Width - 26);
            Window.Height = Math.Min(840,area.Height - 28);
            WindowChrome.SetWindowChrome(Window, new WindowChrome {
                CaptionHeight = 40, CornerRadius = new CornerRadius(0), GlassFrameThickness = new Thickness(0),
                ResizeBorderThickness = new Thickness(6), UseAeroCaptionButtons = false
            });
            WindowChrome.SetIsHitTestVisibleInChrome(Get<StackPanel>("WindowButtons"), true);
            Get<Button>("Min").Click += delegate { SystemCommands.MinimizeWindow(Window); };
            Get<Button>("Max").Click += delegate {
                if (Window.WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(Window);
                else SystemCommands.MaximizeWindow(Window);
            };
            Get<Button>("Quit").Click += delegate { Window.Close(); };
            Window.StateChanged += delegate {
                bool max = Window.WindowState == WindowState.Maximized;
                Get<Button>("Max").Content = max ? "\uE923" : "\uE922";
                Get<Button>("Max").ToolTip = max ? "还原" : "最大化";
                Get<Grid>("Shell").Margin = new Thickness(max ? 7 : 0);
            };
            wall = Get<UniformGrid>("Cards");
            scroll = Get<ScrollViewer>("Scroll");
            overlay = Get<Border>("DropShade");
            volume = Get<Slider>("Volume");
            Get<Button>("Add").Click += delegate { ChooseFiles(); };
            Get<Button>("Scan").Click += delegate { ScheduleSync(true); };
            Get<CheckBox>("AutoSync").Click += delegate { ToggleSync(); };
            fallback.Tick += delegate { ScheduleSync(false); };
            retry.Tick += delegate { retry.Stop(); ScheduleSync(retryManual,true); };
            Get<Button>("Launch").Click += delegate { Run(null); };
            Get<Button>("Undo").Click += delegate { Undo(); };
            Get<RadioButton>("Fullscreen").Checked += delegate { Update("fullscreen",true); };
            Get<RadioButton>("Centered").Checked += delegate { Update("fullscreen",false); };
            Get<RadioButton>("MatchWindow").Checked += delegate { Update("matchWindow",true); };
            Get<RadioButton>("Full").Checked += delegate { Update("durationSeconds",0); };
            Get<RadioButton>("Short").Checked += delegate { Update("durationSeconds",4); };
            Get<RadioButton>("Custom").Checked += delegate { Update("untilReady",false); };
            Get<RadioButton>("UntilReady").Checked += delegate { Update("untilReady",true); };
            Get<RadioButton>("Mute").Checked += delegate { Update("mute",true); };
            Get<RadioButton>("Sound").Checked += delegate { Update("mute",false); };
            volume.ValueChanged += delegate { Update("volume",(int)Math.Round(volume.Value)); };
            Window.PreviewDragEnter += DragOver;
            Window.PreviewDragOver += DragOver;
            Window.PreviewDragLeave += delegate { overlay.Visibility = Visibility.Collapsed; };
            Window.PreviewDrop += Drop;
            Window.Deactivated += delegate { overlay.Visibility = Visibility.Collapsed; };
            Window.Closed += delegate { closed=true; StopMonitoring(); clearNote.Stop(); };
            Window.Activated += delegate { if (Ready) Refresh(); };
            scroll.SizeChanged += delegate { SizeCards(); };
            Get<Grid>("Main").IsEnabled=false;
            clearNote.Tick += delegate { clearNote.Stop(); Hint(); };
            Window.Loaded += delegate { Initialize(); };
        }

        async void Initialize()
        {
            if (busy || Ready) return;
            busy = true;
            try
            {
                await Task.Run(() => store.Load());
                if (closed) return;
                Draw();
                Ready = true;
                Get<Grid>("Main").IsEnabled=true;
                Sync();
                Hint();
                StartMonitoring();
            }
            catch (Exception ex)
            {
                Get<TextBlock>("EmptyText").Text="无法打开动画库";
                Notify(ex.Message,true);
                MessageBox.Show(Window,ex.Message,"Codex 动画切换",MessageBoxButton.OK,MessageBoxImage.Warning);
                Window.Close();
            }
            finally { busy = false; }
        }

        void Notify(string text, bool error=false)
        {
            clearNote.Stop();
            var label = Get<TextBlock>("Note");
            label.Text = text;
            label.ToolTip = text;
            label.Foreground = error ? Brushes.LightSalmon : Paint("Mint");
            if (removed == null && !error) clearNote.Start();
        }
        void Hint()
        {
            if (removed != null) return;
            var label = Get<TextBlock>("Note");
            label.Text = syncSummary ?? "拖入视频即可添加，单击卡片切换启动动画。";
            if (!store.Config.enabled) label.Text = "启动动画已停用，点击任意卡片即可启用。";
            else if (!store.Items.Any(store.IsCurrent)) label.Text = "当前片头不在库中，单击任意卡片即可切换。";
            label.ToolTip=null;
            label.Foreground=Paint("Soft");
        }
        void ResetUndo()
        {
            removed=null;
            Get<Button>("Undo").Visibility = Visibility.Collapsed;
            Get<StackPanel>("Sync").Visibility = Visibility.Visible;
        }
        void Refresh()
        {
            try { store.Refresh(); Sync(); }
            catch (Exception ex) { Notify(ex.Message,true); }
        }
        void Sync()
        {
            updating = true;
            try
            {
                Config c = store.Config;
                Get<RadioButton>("Fullscreen").IsChecked = !c.matchWindow && c.fullscreen;
                Get<RadioButton>("Centered").IsChecked = !c.matchWindow && !c.fullscreen;
                Get<RadioButton>("MatchWindow").IsChecked = c.matchWindow;
                Get<RadioButton>("Full").IsChecked = !c.untilReady && c.durationSeconds == 0;
                Get<RadioButton>("Short").IsChecked = !c.untilReady && c.durationSeconds == 4;
                bool custom = c.durationSeconds!=0 && c.durationSeconds!=4;
                var cap=Get<RadioButton>("Custom");
                cap.Content = "前 " + c.durationSeconds.ToString(Inv) + " 秒";
                cap.Visibility = Show(custom);
                cap.IsChecked = !c.untilReady && custom;
                Get<RadioButton>("UntilReady").IsChecked = c.untilReady;
                Get<RadioButton>("Mute").IsChecked = c.mute;
                Get<RadioButton>("Sound").IsChecked = !c.mute;
                volume.Value = c.volume;
                volume.Opacity = c.mute ? 0.56 : 1;
                Get<TextBlock>("Percent").Text=c.volume+"%";
                Get<TextBlock>("Speaker").Text = (c.mute || c.volume == 0) ? "\uE74F" : "\uE995";
                foreach (var pair in cards)
                {
                    bool current = store.IsCurrent(pair.Key);
                    Part<Button>(pair.Value,"Preview").ToolTip = c.untilReady
                        ? "仅预览完整视频，不启动 Codex" : "按所选时长预览，不启动 Codex";
                    Part<Border>(pair.Value,"Badge").Visibility = Show(current);
                    Part<Border>(pair.Value,"Outline").BorderBrush = current ? Paint("Mint") : Brushes.Transparent;
                    System.Windows.Automation.AutomationProperties.SetName(Part<Button>(pair.Value,"Choose"),
                        current ? pair.Key.Title+"，使用中" : "切换到"+pair.Key.Title);
                }
            }
            finally { updating=false; }
        }
        void Update(string key,object value)
        {
            if (updating || !Ready) return;
            try
            {
                store.Update(key,value);
                if (key=="volume")
                {
                    Get<TextBlock>("Percent").Text=store.Config.volume+"%";
                    Get<TextBlock>("Speaker").Text=store.Config.mute || store.Config.volume==0 ? "\uE74F" : "\uE995";
                }
                else Sync();
            }
            catch(Exception ex) { Refresh(); Notify(ex.Message,true); }
        }

        void Select(Entry entry)
        {
            try
            {
                store.Select(entry);
                if (cards.ContainsKey(entry)) Part<Border>(cards[entry],"Fresh").Visibility=Visibility.Collapsed;
                ResetUndo();
                Sync();
                Notify("已切换到「"+entry.Title+"」");
            }
            catch (Exception ex) { Notify(ex.Message,true); }
        }
        void Remove(Entry entry)
        {
            try
            {
                bool active=store.IsCurrent(entry);
                store.Remove(entry);
                removed=entry;
                Draw();
                Sync();
                Get<Button>("Undo").Visibility = Visibility.Visible;
                Get<StackPanel>("Sync").Visibility = Visibility.Collapsed;
                Notify(active ? "已从列表移除，当前启动配置保持不变。" : "已从动画库移除「"+entry.Title+"」，不会删除原文件。");
            }
            catch(Exception ex) { Notify(ex.Message,true); }
        }
        void Undo()
        {
            if (removed==null) return;
            try
            {
                store.Add(new[] { removed });
                ResetUndo(); Draw(); Sync(); Notify("已恢复到动画库。");
                scroll.ScrollToEnd();
            }
            catch(Exception ex) { Notify(ex.Message,true); }
        }
        void SizeCards()
        {
            if (scroll.ActualWidth<1) return;
            int count=store.Items.Count;
            int cols=Math.Max(2,Math.Min(6,(int)(scroll.ActualWidth/365)));
            if (count == 4 && (cols == 3 || scroll.ActualWidth < 2.38 * scroll.ActualHeight)) cols=2;
            wall.Columns=cols;
            int lines=Math.Max(1,(count+cols-1)/cols);
            double ideal=(scroll.ActualWidth/cols-20)*9/16;
            double fit = Math.Floor(scroll.ActualHeight/lines)-91;
            // A fifth card starts a third row. Fit that row in the default window.
            double imageH=Math.Floor(Math.Max(118,Math.Min(ideal,Math.Max(ideal*.50,fit))));
            foreach(var card in cards.Values) Part<Grid>(card,"Art").Height=imageH;
        }
        void Draw()
        {
            var present = new HashSet<Entry>(store.Items);
            var missing = cards.Keys.Where(item=>!present.Contains(item)).ToArray();
            foreach(var key in missing)
            {
                wall.Children.Remove(cards[key]); cards.Remove(key);
                coverJobs.Remove(key); stamps.Remove(key);
            }
            int slot=0;
            foreach(var entry in store.Items)
            {
                int index=slot++;
                if (cards.ContainsKey(entry)) continue;
                var card=(Grid)((DataTemplate)Window.Resources["CardTemplate"]).LoadContent();
                card.Tag=entry;
                cards.Add(entry,card);
                Part<TextBlock>(card,"Title").Text=entry.Media=="media/intro.mp4" ? "intro.mp4  ·  4K 示例" : entry.Title;
                Part<TextBlock>(card,"Specs").Text="读取视频信息…";
                Part<Button>(card,"Choose").ToolTip=entry.Title+"\n"+entry.Media;
                Part<Button>(card,"Choose").Click += delegate { Select(entry); };
                Part<Button>(card,"Preview").Click += delegate { Run(entry); };
                Part<Button>(card,"Remove").Click += delegate { Remove(entry); };
                wall.Children.Insert(index,card);
                Cover(entry,card);
            }
            SizeCards();
            Get<TextBlock>("Count").Text=store.Items.Count.ToString(Inv);
            Get<StackPanel>("Empty").Visibility=Show(store.Items.Count==0);
            Get<TextBlock>("EmptyText").Text="拖入视频，或点击上方的「添加视频」「立即同步」。";
        }

        sealed class Photo
        {
            public ImageBrush Image;
            public string Spec, Duration;
        }
        Photo ReadPhoto(Entry entry)
        {
            CoverData data=Covers.Read(store.Resolve(entry),cache);
            var img=new BitmapImage();
            using(var input=File.OpenRead(data.ImagePath))
            {
                img.BeginInit();
                img.CacheOption=BitmapCacheOption.OnLoad;
                img.StreamSource=input;
                img.EndInit();
            }
            img.Freeze();
            var brush=new ImageBrush(img) { Stretch=Stretch.UniformToFill };
            brush.Freeze();
            string spec=data.Width+" × "+data.Height+(data.Fps>0 ? "   ·   "+data.Fps.ToString("0.##",Inv)+" fps" : "");
            string time=data.Seconds>0 ? data.Seconds.ToString("0.#",Inv)+" 秒" : "";
            if (data.Seconds>=60 && data.Seconds<86400)
                time=TimeSpan.FromSeconds(data.Seconds).ToString(data.Seconds>=3600 ? @"h\:mm\:ss" : @"m\:ss");
            return new Photo { Image=brush,Spec=spec,Duration=time };
        }
        readonly Dictionary<Entry,object> coverJobs=new Dictionary<Entry,object>();
        readonly Dictionary<Entry,string> stamps=new Dictionary<Entry,string>();

        bool CurrentJob(Entry entry, object token)
        {
            object pending;
            return !closed && coverJobs.TryGetValue(entry,out pending) && pending==token;
        }

        async void Cover(Entry entry,Grid item)
        {
            object token = new object();
            coverJobs[entry]=token;
            await workers.WaitAsync();
            try
            {
                if (!CurrentJob(entry,token)) return;
                var photo=await Task.Run(()=>ReadPhoto(entry));
                if (!CurrentJob(entry,token)) return;
                Part<TextBlock>(item,"Placeholder").Visibility=Visibility.Collapsed;
                Part<Border>(item,"Cover").Background=photo.Image;
                Part<TextBlock>(item,"Specs").Text=photo.Spec;
                Part<TextBlock>(item,"Duration").Text=photo.Duration;
                Part<Border>(item,"TimeTag").Visibility=Show(photo.Duration.Length>0);
                Part<Button>(item,"Choose").ToolTip=entry.Title+"\n"+entry.Media;
            }
            catch(Exception ex)
            {
                if(!CurrentJob(entry,token)) return;
                string file=Config.Absolute(entry.Media,configPath);
                bool sourceGone=!File.Exists(file) && !Directory.Exists(file);
                if(!sourceGone && ex is FileNotFoundException)
                {
                    // FFmpeg or a cache file may be missing while the video is playable.
                    try { store.Resolve(entry); }
                    catch(FileNotFoundException) { sourceGone=true; }
                    catch(Exception) { }
                }
                if (Workshop.IsSource(file) && sourceGone)
                    SetMissing(entry,item);
                else
                {
                    Part<TextBlock>(item,"Placeholder").Text="暂无封面";
                    Part<TextBlock>(item,"Specs").Text=ex.Message;
                    Part<Button>(item,"Choose").ToolTip=entry.Title+"\n"+ex.Message;
                }
            }
            finally
            {
                if(CurrentJob(entry,token)) coverJobs.Remove(entry);
                workers.Release();
            }
        }

        void ChooseFiles()
        {
            var dialog = new OpenFileDialog {
                Title="添加视频到动画库",Multiselect=true,CheckFileExists=true,RestoreDirectory=true,
                Filter="视频文件|"+String.Join(";",Formats.Select(f=>"*"+f))+"|所有文件|*.*"
            };
            if (dialog.ShowDialog(Window)==true) AddFiles(dialog.FileNames);
        }
        static bool Supported(string path)
        {
            try { return Formats.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase); }
            catch(ArgumentException) { return false; }
        }
        public void AddFiles(string[] paths)
        {
            if (!Ready || paths==null || paths.Length==0) return;
            var valid=new List<Entry>();
            foreach (string path in paths)
            {
                if(!Supported(path)) continue;
                try
                {
                    string file=Media.Resolve(path);
                    valid.Add(new Entry { Media=file,Title=Path.GetFileNameWithoutExtension(file) });
                }
                catch(Exception) { }
            }
            Add(valid,paths.Length-valid.Count);
        }
        void Add(IList<Entry> entries,int skipped)
        {
            try
            {
                int added=store.Add(entries);
                ResetUndo();
                Draw();
                Sync();
                if (added!=0) scroll.ScrollToEnd();
                string msg=added>0 ? "已添加 "+added+" 个视频" : "没有新增视频";
                if(entries.Count>added) msg+="，"+(entries.Count-added)+" 个已在库中";
                if(skipped>0) msg+="，已忽略 "+skipped+" 个不支持或不可用的文件";
                Notify(msg+"。",added==0 && skipped>0);
            }
            catch(Exception ex) { Notify(ex.Message,true); }
        }
        string[] DroppedFiles(DragEventArgs e)
        {
            if(!Ready || !e.Data.GetDataPresent(DataFormats.FileDrop)) return null;
            try { return e.Data.GetData(DataFormats.FileDrop) as string[]; }
            catch(Exception) { return null; }
        }
        void DragOver(object sender, DragEventArgs e)
        {
            var files=DroppedFiles(e);
            bool allowed=files!=null && files.Any(Supported) && (e.AllowedEffects & DragDropEffects.Copy)!=0;
            e.Effects=allowed ? DragDropEffects.Copy : DragDropEffects.None;
            overlay.Visibility=Show(allowed);
            e.Handled=true;
        }
        void Drop(object sender, DragEventArgs e)
        {
            overlay.Visibility=Visibility.Collapsed;
            var files=DroppedFiles(e);
            e.Effects=DragDropEffects.None;
            if(files!=null && (e.AllowedEffects & DragDropEffects.Copy)!=0)
            {
                if(files.Any(Supported)) e.Effects=DragDropEffects.Copy;
                AddFiles(files);
            }
            e.Handled=true;
        }
        void Run(Entry entry)
        {
            try
            {
                string args = entry==null ? "" : "--preview --media "+WindowsArgs.Quote(store.Resolve(entry));
                string cwd = entry==null ? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) : root;
                var info=new ProcessStartInfo(Path.Combine(root,"codex-launch.exe"),args) {
                    UseShellExecute=false,WorkingDirectory=cwd
                };
                using(Process.Start(info)) { }
            }
            catch(Exception ex) { Notify("启动失败，"+ex.Message,true); }
        }
    }
}
