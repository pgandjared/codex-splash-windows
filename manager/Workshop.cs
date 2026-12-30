using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Threading;

namespace CodexSplash
{
    // A snapshot is produced on a worker. It contains no executable settings or UI objects.
    internal sealed class Inventory
    {
        public readonly List<Wallpaper> Videos = new List<Wallpaper>();
        public readonly HashSet<string> Missing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string,string> Resolved = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string,string> Stamps = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        public int Ignored;
        public bool Retry;
    }

    internal static class Workshop
    {
        static readonly StringComparer Paths=StringComparer.OrdinalIgnoreCase;
        static readonly Regex WorkshopPath=new Regex(@"(?:^|[\\/])431960[\\/](\d+)(?:[\\/]|$)",RegexOptions.CultureInvariant);
        const string Suffix=@"steamapps\workshop\content\431960";

        public static string Id(string path)
        {
            Match match=WorkshopPath.Match(path);
            return match.Success ? "steam:"+match.Groups[1].Value : null;
        }
        public static bool IsSource(string path)
        {
            return Id(path)!=null || Paths.Equals(Path.GetFileName(path),"project.json");
        }

        // Keep non-existent roots too. The monitor can watch the nearest existing
        // parent for the very first Workshop download on another disk.
        public static string[] Roots(string optional, string configPath)
        {
            var roots=new HashSet<string>(Paths);
            foreach (string library in Media.Libraries(null)) roots.Add(Path.Combine(library,Suffix));
            string selected=null;
            if(!String.IsNullOrWhiteSpace(optional))
            {
                try { selected=Media.Local(Config.Absolute(optional,configPath)); }
                catch(Exception) { } // A stale custom path must not suppress Steam discovery.
            }
            if(selected!=null)
            {
                if(Paths.Equals(Path.GetFileName(selected),"project.json")) selected=Path.GetDirectoryName(selected);
                if(File.Exists(Path.Combine(selected,@"steamapps\libraryfolders.vdf")))
                {
                    foreach(string library in Media.Libraries(selected)) roots.Add(Path.Combine(library,Suffix));
                }
                else
                {
                    string folder=new[]{Suffix,@"workshop\content\431960",@"content\431960","431960"}
                        .Select(s=>Path.Combine(selected,s)).FirstOrDefault(Directory.Exists);
                    roots.Add(folder ?? selected);
                }
            }
            return roots.Select(p=>p.TrimEnd('\\','/')).Where(p=>p.Length>3).Distinct(Paths).ToArray();
        }

        static bool Settled(string file,out string stamp)
        {
            stamp=null;
            try
            {
                var info=new FileInfo(file);
                if (!info.Exists || info.Length==0) return false;
                TimeSpan age=DateTime.UtcNow-info.LastWriteTimeUtc;
                if(age.TotalMilliseconds>=0 && age.TotalMilliseconds<1100) return false;
                // A downloader can keep a handle open without changing the size for a while.
                using (var input=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read))
                {
                    if(input.Length!=info.Length) return false;
                    stamp=file+"|"+info.Length+"|"+info.LastWriteTimeUtc.Ticks;
                    return true;
                }
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        public static Inventory Snapshot(string[] folders, string[] existing)
        {
            var batch=new Inventory();
            var seen=new HashSet<string>(Paths);
            var videos=new HashSet<string>(Paths);
            var ids=new HashSet<string>(Paths);
            foreach (string root in folders)
            {
                if(!Directory.Exists(root)) continue;
                foreach(var w in Media.Scan(root))
                {
                    if(w.Project==null || !seen.Add(w.Project)) continue;
                    if(w.Error!=null)
                    {
                        if(w.NonVideo) ++batch.Ignored;
                        else if(File.Exists(w.Project))
                        {
                            try { if(DateTime.UtcNow-File.GetLastWriteTimeUtc(w.Project)<TimeSpan.FromSeconds(20)) batch.Retry=true; }
                            catch(IOException) { batch.Retry=true; }
                            catch(UnauthorizedAccessException) { }
                        }
                        continue;
                    }
                    string manifest,stamp;
                    if(!Settled(w.Project,out manifest) || !Settled(w.Video,out stamp))
                    {
                        batch.Retry=true;
                        continue;
                    }
                    batch.Resolved[w.Project]=w.Video;
                    batch.Stamps[w.Project]=stamp;
                    batch.Stamps[w.Video]=stamp;
                    string id=Id(w.Project);
                    if(videos.Add(w.Video) && (id==null || ids.Add(id))) batch.Videos.Add(w);
                }
            }
            foreach(string path in existing)
            {
                if(!IsSource(path) || batch.Resolved.ContainsKey(path)) continue;
                try
                {
                    string video=Media.Resolve(path);
                    batch.Resolved[path]=video;
                    string stamp;
                    if(!batch.Stamps.ContainsKey(path) && Settled(video,out stamp)) batch.Stamps[path]=stamp;
                }
                catch (FileNotFoundException) { batch.Missing.Add(path); }
                catch (Exception)
                {
                    // Don't treat a parse error, in-use file or a changed wall type as deletion.
                    if(!File.Exists(path)) batch.Missing.Add(path);
                }
            }
            return batch;
        }
    }

    internal sealed class WorkshopMonitor : IDisposable
    {
        sealed class Watch
        {
            public FileSystemWatcher Observer;
            public bool Recursive;
        }
        readonly Dictionary<string,Watch> active=new Dictionary<string,Watch>(StringComparer.OrdinalIgnoreCase);
        readonly Dispatcher dispatcher;
        readonly Action refresh;
        readonly Timer debounce;
        readonly object gate=new object();
        bool stopped;
        long due;
        int pendingReset;
        public WorkshopMonitor(Dispatcher dispatcher,Action refresh)
        {
            this.dispatcher=dispatcher;
            this.refresh=refresh;
            debounce=new Timer(Fire,null,Timeout.Infinite,Timeout.Infinite);
        }
        void Change(object sender, FileSystemEventArgs args)
        {
            // Coalesce callbacks on the thread pool, not the UI message queue.
            // All extensions are accepted so renames and directory moves count too.
            lock(gate)
            {
                if(stopped) return;
                due=DateTime.UtcNow.Ticks+TimeSpan.FromMilliseconds(1450).Ticks;
                debounce.Change(1450,Timeout.Infinite);
            }
        }
        void Error(object sender,ErrorEventArgs args)
        {
            Interlocked.Exchange(ref pendingReset,1);
            Change(sender,null);
        }
        void Fire(object ignored)
        {
            lock(gate)
            {
                if(stopped || dispatcher.HasShutdownStarted) return;
                var ms=(due-DateTime.UtcNow.Ticks)/TimeSpan.TicksPerMillisecond;
                if(ms>0) { debounce.Change((int)Math.Min(ms+1,1450),Timeout.Infinite); return; }
            }
            dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(delegate {
                lock(gate) { if(stopped || DateTime.UtcNow.Ticks<due) return; }
                refresh();
            }));
        }
        void Detach(string path)
        {
            active[path].Observer.Dispose();
            active.Remove(path);
        }

        public void Attach(string[] roots)
        {
            var desired=new Dictionary<string,bool>(StringComparer.OrdinalIgnoreCase);
            foreach(string path in roots)
            {
                string dir=path;
                while(!String.IsNullOrEmpty(dir) && !Directory.Exists(dir)) dir=Path.GetDirectoryName(dir);
                if(String.IsNullOrEmpty(dir) || dir.Length<=3) continue;
                bool exact=String.Equals(dir,path,StringComparison.OrdinalIgnoreCase);
                if(exact || !desired.ContainsKey(dir)) desired[dir]=exact;
            }
            bool reset=Interlocked.Exchange(ref pendingReset,0)!=0;
            foreach(string dir in active.Keys.ToArray())
                if(reset || !desired.ContainsKey(dir) || active[dir].Recursive!=desired[dir]) Detach(dir);
            foreach(var pair in desired)
            {
                if(active.ContainsKey(pair.Key)) continue;
                FileSystemWatcher observer=null;
                try
                {
                    observer=new FileSystemWatcher(pair.Key,"*");
                    observer.IncludeSubdirectories=pair.Value;
                    observer.NotifyFilter=pair.Value ?
                        NotifyFilters.FileName|NotifyFilters.DirectoryName|NotifyFilters.LastWrite|NotifyFilters.Size :
                        NotifyFilters.DirectoryName;
                    observer.InternalBufferSize=32768;
                    observer.Created+=Change; observer.Renamed+=Change;
                    observer.Changed+=Change; observer.Deleted+=Change;
                    observer.Error+=Error;
                    observer.EnableRaisingEvents=true;
                    active[pair.Key]=new Watch { Observer=observer, Recursive=pair.Value };
                }
                catch(Exception)
                {
                    if(observer!=null) observer.Dispose();
                    // The safety pass will try the directory again after remounts.
                }
            }
        }
        public void Dispose()
        {
            lock(gate) { stopped=true; debounce.Dispose(); }
            foreach(var watcher in active.Values) watcher.Observer.Dispose();
            active.Clear();
        }
    }
}
