using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace CodexSplash
{
    internal sealed partial class Manager
    {
        readonly Func<IEnumerable<string>> rootProvider;
        readonly DispatcherTimer fallback = new DispatcherTimer { Interval=TimeSpan.FromSeconds(90) };
        readonly DispatcherTimer retry = new DispatcherTimer { Interval=TimeSpan.FromSeconds(2) };
        WorkshopMonitor monitor;
        bool syncing, queued, retryManual;
        HashSet<string> queuedRestore;
        int generation, retries;
        string syncSummary;

        void StopMonitoring()
        {
            ++generation;
            retry.Stop();
            fallback.Stop();
            queued=false;
            queuedRestore=null;
            if(monitor!=null) { monitor.Dispose(); monitor=null; }
        }

        void StartMonitoring()
        {
            Get<CheckBox>("AutoSync").IsChecked=store.AutoSync;
            if(!store.AutoSync) return;
            monitor=new WorkshopMonitor(Window.Dispatcher,delegate { ScheduleSync(false); });
            fallback.Start();
            ScheduleSync(false);
        }

        void ToggleSync()
        {
            var box=Get<CheckBox>("AutoSync");
            try
            {
                store.SetAutoSync(box.IsChecked==true);
                StopMonitoring();
                syncSummary=null;
                StartMonitoring();
                Notify(store.AutoSync ? "已开启壁纸同步，正在检查更新。" : "已关闭自动同步，仍可点击「立即同步」。");
            }
            catch(Exception ex) { box.IsChecked=store.AutoSync; Notify(ex.Message,true); }
        }

        string[] FindRoots(string optional)
        {
            if(rootProvider!=null) return rootProvider().ToArray();
            return Workshop.Roots(optional,configPath);
        }

        // All mutable state belongs to the WPF dispatcher. One discovery pass runs at a
        // time. A later event requests one trailing pass instead of racing a JSON writer.
        async void ScheduleSync(bool manual,bool repeat=false,HashSet<string> restore=null)
        {
            if(!Ready || closed || (!manual && !store.AutoSync)) return;
            // Only restore cards hidden at the instant of the user's click. A retry
            // must never undo another removal made after the first pass.
            if(manual && !repeat && restore==null) restore=store.HiddenSnapshot();
            if(syncing)
            {
                queued=true;
                if(restore!=null) queuedRestore=restore;
                return;
            }
            if(!repeat) retries=0;
            if(retry.IsEnabled && !manual) manual=retryManual;
            retry.Stop();
            int ticket=generation;
            syncing=true;
            var button=Get<Button>("Scan");
            var caption=Get<TextBlock>("ScanText");
            if(manual) { button.IsEnabled=false; caption.Text="同步中…"; }
            try
            {
                string optional=store.Config.workshopRoot;
                string[] paths=await Task.Run(()=>FindRoots(optional));
                if(closed || ticket!=generation) return;
                if(monitor!=null) monitor.Attach(paths);
                string[] sources=store.Items.Select(e=>Config.Absolute(e.Media,configPath)).ToArray();
                var batch=await Task.Run(()=>Workshop.Snapshot(paths,sources));
                if(closed || ticket!=generation) return;
                ApplyBatch(batch,manual,restore);
                if(batch.Retry && ++retries<=3)
                {
                    retryManual=manual;
                    retry.Start();
                }
            }
            catch(Exception ex)
            {
                if(!closed && ticket==generation) Notify("壁纸同步暂未完成。"+ex.Message,true);
            }
            finally
            {
                syncing=false;
                if(!closed)
                {
                    button.IsEnabled=true;
                    caption.Text="立即同步";
                    if(queued)
                    {
                        var pending=queuedRestore;
                        queued=false;
                        queuedRestore=null;
                        ScheduleSync(pending!=null,false,pending);
                    }
                }
            }
        }

        void SetMissing(Entry entry,Grid card)
        {
            coverJobs.Remove(entry);
            stamps.Remove(entry);
            Part<TextBlock>(card,"Missing").Visibility=Visibility.Visible;
            Part<TextBlock>(card,"Placeholder").Visibility=Visibility.Collapsed;
            Part<Border>(card,"Cover").Opacity=.28;
            Part<Border>(card,"Fresh").Visibility=Visibility.Collapsed;
            Part<Button>(card,"Choose").IsEnabled=false;
            Part<Button>(card,"Preview").IsEnabled=false;
            Part<TextBlock>(card,"Specs").Text="重新订阅后可恢复，或移除此卡片";
        }

        void ApplyBatch(Inventory batch,bool manual,HashSet<string> restore)
        {
            var previous=store.Items;
            var added=store.Merge(batch,restore);
            bool changed=previous!=store.Items;
            if(changed) Draw();
            var fresh=new HashSet<Entry>(added);
            int missing=0;
            foreach(var item in store.Items)
            {
                var card=cards[item];
                string path=Config.Absolute(item.Media,configPath);
                if(!Workshop.IsSource(path)) continue;
                if(fresh.Contains(item)) Part<Border>(card,"Fresh").Visibility=Visibility.Visible;
                if(batch.Missing.Contains(path))
                {
                    SetMissing(item,card);
                    ++missing;
                    continue;
                }
                string stamp,old;
                if(!batch.Stamps.TryGetValue(path,out stamp)) continue;
                bool restored=Part<TextBlock>(card,"Missing").Visibility==Visibility.Visible;
                bool updated=stamps.TryGetValue(item,out old) && old!=stamp;
                stamps[item]=stamp;
                if(restored || updated || (!coverJobs.ContainsKey(item) && Part<Border>(card,"Cover").Background==null))
                {
                    Part<TextBlock>(card,"Missing").Visibility=Visibility.Collapsed;
                    Part<Border>(card,"Cover").Opacity=1;
                    Part<Button>(card,"Choose").IsEnabled=true;
                    Part<Button>(card,"Preview").IsEnabled=true;
                    Part<TextBlock>(card,"Specs").Text="正在更新封面…";
                    Cover(item,card);
                }
            }
            if(changed) Sync();
            syncSummary="已识别 "+batch.Videos.Count+" 个视频壁纸";
            if(batch.Ignored!=0) syncSummary+="   ·   忽略 "+batch.Ignored+" 个非视频项目";
            if(missing!=0) syncSummary+="   ·   "+missing+" 个源壁纸已移除";
            if(manual && removed!=null && store.Contains(removed)) ResetUndo();
            if(removed!=null) return;
            if(added.Count>0) Notify("新增 "+added.Count+" 个视频壁纸，已排在前面。当前片头保持不变。");
            else if(manual) Notify("同步完成   ·   "+syncSummary);
            else if(!clearNote.IsEnabled) Hint();
        }
    }
}
