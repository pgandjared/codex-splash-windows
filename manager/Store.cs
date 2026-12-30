using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using ConfigFile = CodexSplash.Config;

namespace CodexSplash
{
    internal sealed class Entry
    {
        public string Media, Title;
    }

    internal sealed class Store
    {
        internal const string Welcome = "media/Codex-Welcome.mp4";
        internal const string WelcomeTitle = "Welcome to Codex · 手写";
        sealed class Library
        {
            public int version { get; set; }
            public List<Entry> items { get; set; }
            public bool? autoSync { get; set; }
            public string[] hidden { get; set; }
        }

        readonly string configPath, libraryPath;
        static readonly StringComparer Paths = StringComparer.OrdinalIgnoreCase;
        string libraryText, currentPath, currentVideo;
        HashSet<string> hidden = new HashSet<string>(Paths);
        public bool AutoSync { get; private set; }

        public Config Config { get; private set; }
        public List<Entry> Items { get; private set; }

        public Store(string root)
        {
            string folder = Path.GetFullPath(root);
            configPath = Path.Combine(folder, "config.json");
            libraryPath = Path.Combine(folder, "library.json");
            Items = new List<Entry>();
            AutoSync = true;
        }

        string Absolute(string path) { return ConfigFile.Absolute(path, configPath); }
        public string Resolve(Entry entry) { return Media.Resolve(Absolute(entry.Media)); }

        static string TryResolve(string path)
        {
            try { return Media.Resolve(path); }
            catch (Exception) { return null; } // Keep offline items removable.
        }

        public bool IsCurrent(Entry entry)
        {
            if (Config == null || !Config.enabled || currentPath == null) return false;
            string path = Absolute(entry.Media);
            if (Paths.Equals(currentPath,path)) return true;
            if (currentVideo==null) return false;
            if (Paths.Equals(currentVideo,path)) return true;
            // A project can only refer to a file inside its own folder. Avoid
            // opening unrelated manifests on the UI thread as the library grows.
            if (!Workshop.IsSource(path)) return false;
            string folder=Paths.Equals(Path.GetFileName(path),"project.json") ? Path.GetDirectoryName(path) : path;
            return currentVideo.StartsWith(folder.TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase) &&
                Paths.Equals(currentVideo,TryResolve(path));
        }

        void SetConfig(Config value)
        {
            string path = null;
            try { path = Absolute(value.media); }
            catch (ArgumentException) { }
            catch (InvalidDataException) { }
            catch (NotSupportedException) { }
            catch (PathTooLongException) { }
            currentPath = path;
            currentVideo = path == null ? null : TryResolve(path);
            Config = value;
        }

        public void Refresh()
        {
            try { SetConfig(ConfigFile.Load(configPath)); }
            catch (Exception ex) { throw new InvalidDataException("无法读取 config.json。" + ex.Message, ex); }
        }

        public void Load()
        {
            Refresh();
            if (File.Exists(libraryPath))
            {
                try
                {
                    string text = File.ReadAllText(libraryPath, Encoding.UTF8);
                    var data = new JavaScriptSerializer().Deserialize<Library>(text);
                    if (data == null || data.version != 1 || data.items == null)
                        throw new InvalidDataException("动画库格式或版本不受支持。");
                    foreach (Entry item in data.items)
                    {
                        if (item == null || String.IsNullOrWhiteSpace(item.Media))
                            throw new InvalidDataException("动画库有空白条目。");
                        Absolute(item.Media);
                        if (String.IsNullOrWhiteSpace(item.Title))
                            item.Title = Path.GetFileNameWithoutExtension(item.Media);
                    }
                    Items = data.items;
                    AutoSync = data.autoSync ?? true;
                    hidden = new HashSet<string>(data.hidden ?? new string[0], Paths);
                    libraryText = text;
                    return; // An empty library is also a user's saved choice.
                }
                catch (Exception ex) { throw new InvalidDataException("无法读取 library.json，原文件已保留。" + ex.Message, ex); }
            }
            var entries = new List<Entry>();
            var keys = new HashSet<string>(Paths);
            // The manager starts the watchers before discovering workshop entries.
            if (File.Exists(Absolute(Welcome)) && keys.Add(Absolute(Welcome)))
                entries.Add(new Entry { Media = Welcome, Title = WelcomeTitle });
            const string sample = "media/intro.mp4";
            if (File.Exists(Absolute(sample)) && keys.Add(Absolute(sample)))
                entries.Add(new Entry { Media = sample, Title = "intro" });
            if (currentVideo != null && keys.Add(currentVideo))
                entries.Add(Normalize(new Entry { Media = Config.media }, currentVideo));
            libraryText = null;
            CommitLibrary(entries);
        }

        Entry Normalize(Entry item, string video)
        {
            string path = Absolute(item.Media);
            if (Paths.Equals(path, Absolute(Welcome)))
                return new Entry { Media = Welcome, Title = WelcomeTitle };
            if (Directory.Exists(path)) path = Path.Combine(path, "project.json");
            string title = item.Title;
            if (String.IsNullOrWhiteSpace(title) && Paths.Equals(Path.GetFileName(path), "project.json"))
            {
                Wallpaper w = Media.Scan(path).FirstOrDefault();
                if (w != null && w.Error == null) title = w.Title;
            }
            if (String.IsNullOrWhiteSpace(title)) title = Path.GetFileNameWithoutExtension(video);
            string media = Paths.Equals(path, Absolute("media/intro.mp4")) ? "media/intro.mp4" : path;
            return new Entry { Media = media, Title = title.Trim() };
        }

        // A workshop manifest, an item folder and its MP4 can describe the same video.
        HashSet<string> Keys()
        {
            var keys = new HashSet<string>(Paths);
            foreach (Entry e in Items)
            {
                string path = Absolute(e.Media);
                keys.Add(path);
                string id = Workshop.Id(path);
                if (id != null) keys.Add(id);
                string video = TryResolve(path);
                if (video != null) keys.Add(video);
            }
            return keys;
        }

        public bool Contains(Entry entry)
        {
            string path = Absolute(entry.Media);
            var keys = Keys();
            return keys.Contains(path) || keys.Contains(Workshop.Id(path)) || keys.Contains(TryResolve(path));
        }

        public int Add(IEnumerable<Entry> entries)
        {
            var keys = Keys();
            var proposed = new List<Entry>(Items);
            var exclusions = new HashSet<string>(hidden,Paths);
            foreach (var e in entries)
            {
                string path = Absolute(e.Media);
                string id = Workshop.Id(path);
                if (keys.Contains(path) || (id != null && keys.Contains(id))) continue;
                string video = Media.Resolve(path);
                if (!keys.Add(video)) continue;
                keys.Add(path);
                if (id != null) keys.Add(id);
                exclusions.Remove(id ?? path);
                exclusions.Remove(video);
                proposed.Add(Normalize(e, video));
            }
            int added = proposed.Count - Items.Count;
            if (added > 0) CommitLibrary(proposed, exclusions);
            return added;
        }

        public void Remove(Entry entry)
        {
            string path = Absolute(entry.Media);
            var proposed = Items.Where(e => !Paths.Equals(path, Absolute(e.Media))).ToList();
            if (proposed.Count == Items.Count) return;
            var exclusions = new HashSet<string>(hidden, Paths);
            if (Workshop.IsSource(path)) exclusions.Add(Workshop.Id(path) ?? path);
            CommitLibrary(proposed, exclusions);
        }

        public void SetAutoSync(bool enabled)
        {
            if (enabled != AutoSync) CommitLibrary(Items, hidden, enabled);
        }

        public HashSet<string> HiddenSnapshot() { return new HashSet<string>(hidden, Paths); }

        // Called on the dispatcher. The scan has already resolved and checked all files.
        // Reconcile against the live list so a concurrent drag, remove or undo always wins.
        public List<Entry> Merge(Inventory batch, HashSet<string> restore)
        {
            var list = new List<Entry>(Items);
            var newItems = new List<Entry>();
            var exclusions = new HashSet<string>(hidden, Paths);
            var keys = new HashSet<string>(Paths);
            var byId = new Dictionary<string,int>(Paths);
            bool repaired = false;
            for (int i=0; i<list.Count; i++)
            {
                string path=Absolute(list[i].Media), id=Workshop.Id(path);
                keys.Add(path);
                if(id!=null) byId[id]=i;
                string video;
                if(batch.Resolved.TryGetValue(path, out video)) keys.Add(video);
            }
            foreach(var w in batch.Videos)
            {
                string id=Workshop.Id(w.Project);
                if(keys.Contains(w.Video) || keys.Contains(w.Project)) continue;
                string key=id ?? w.Project;
                if (exclusions.Contains(key) && (restore==null || !restore.Contains(key))) continue;
                if (exclusions.Contains(w.Video) && (restore==null || !restore.Contains(w.Video))) continue;
                var entry=new Entry { Media=w.Project,Title=w.Title };
                int slot;
                if (id!=null && byId.TryGetValue(id,out slot))
                {
                    // A moved library can restore a missing card by ID, never change the launcher.
                    if(slot>=0 && batch.Missing.Contains(Absolute(list[slot].Media)))
                    {
                        list[slot]=entry;
                        repaired=true;
                    }
                    continue;
                }
                keys.Add(w.Video);
                keys.Add(w.Project);
                if(id!=null) byId[id]=-1;
                exclusions.Remove(id ?? w.Project);
                exclusions.Remove(w.Video);
                newItems.Add(entry);
            }
            if(newItems.Count!=0 || repaired)
            {
                list.InsertRange(0,newItems);
                CommitLibrary(list,exclusions);
            }
            return newItems;
        }

        void CommitLibrary(List<Entry> items, HashSet<string> exclusions=null, bool? auto=null)
        {
            var js = new JavaScriptSerializer();
            exclusions = exclusions ?? hidden;
            bool enabled = auto ?? AutoSync;
            string options = (enabled ? "" : "  \"autoSync\": false,\r\n") +
                (exclusions.Count==0 ? "" : "  \"hidden\": "+js.Serialize(exclusions.OrderBy(s=>s))+",\r\n");
            string text = "{\r\n  \"version\": 1,\r\n" + options + "  \"items\": [\r\n" +
                String.Join(",\r\n", items.Select(e => "    " + js.Serialize(e))) + "\r\n  ]\r\n}\r\n";
            Write(libraryPath, libraryText, text);
            libraryText = text;
            Items = items;
            hidden = exclusions;
            AutoSync = enabled;
        }

        public void Select(Entry entry)
        {
            Resolve(entry);
            Edit(data => { data["media"] = entry.Media; data["enabled"] = true; });
        }

        public void Update(string field, object value)
        {
            bool flag = field=="mute" || field=="fullscreen" || field=="matchWindow" || field=="untilReady";
            if (!flag && field != "volume" && field != "durationSeconds")
                throw new ArgumentException("不支持的播放设置。");
            if (value == null || (flag ? !(value is bool) :
                !(value is int || value is long || value is double || value is decimal || value is float)))
                throw new ArgumentException("播放设置的值无效。");
            Edit(data =>
            {
                // A follow mode overrides the stored fixed option without losing it.
                // Choosing a fixed option deactivates just that override in one write.
                if (field=="fullscreen" && data.ContainsKey("matchWindow")) data["matchWindow"]=false;
                if (field=="durationSeconds" && data.ContainsKey("untilReady")) data["untilReady"]=false;
                data[field] = value;
            });
        }

        // Merge only the changed settings into the latest JSON, including unrecognized fields.
        void Edit(Action<Dictionary<string, object>> change)
        {
            try
            {
                var js = new JavaScriptSerializer();
                string old = File.ReadAllText(configPath, Encoding.UTF8);
                var data = js.DeserializeObject(old) as Dictionary<string, object>;
                if (data == null) throw new InvalidDataException("配置内容无效。");
                change(data);
                string text = "{\r\n" + String.Join(",\r\n",
                    data.Select(kv => "  " + js.Serialize(kv.Key) + ": " + js.Serialize(kv.Value))) + "\r\n}\r\n";
                var parsed = js.Deserialize<Config>(text);
                parsed.Validate();
                Write(configPath, old, text);
                SetConfig(parsed);
            }
            catch (Exception ex) { throw new InvalidDataException("无法更新 config.json。" + ex.Message, ex); }
        }

        // A same-directory temporary file makes a reader see either the old or the new JSON.
        static void Write(string file, string expected, string content)
        {
            string temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temp, content, new UTF8Encoding(false));
                if (expected == null) File.Move(temp, file);
                else
                {
                    if (File.ReadAllText(file, Encoding.UTF8) != expected)
                        throw new IOException("其他程序刚修改了文件，请重新打开管理器。");
                    File.Replace(temp, file, null);
                }
            }
            catch (Exception ex) { throw new IOException("无法保存 " + Path.GetFileName(file) + "。" + ex.Message, ex); }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
    }
}
