using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Threading;

namespace CodexSplash
{
    internal static class ManagerApp
    {
        [STAThread]
        public static int Main(string[] args)
        {
            string root=AppDomain.CurrentDomain.BaseDirectory;
            bool prepare=args.Length==1 && args[0]=="--prepare";
            try
            {
                if (prepare)
                {
                    // Warm a new local installation without changing launcher settings.
                    var store=new Store(root);
                    store.Load();
                    if(store.AutoSync)
                    {
                        string config=Path.Combine(root,"config.json");
                        var roots=Workshop.Roots(store.Config.workshopRoot,config);
                        var existing=store.Items.Select(e=>Config.Absolute(e.Media,config)).ToArray();
                        store.Merge(Workshop.Snapshot(roots,existing),null);
                    }
                    int errors=0;
                    foreach(var entry in store.Items)
                    {
                        try { Covers.Read(store.Resolve(entry),Path.Combine(root,"covers")); }
                        catch(Exception e) { Console.Error.WriteLine(e.Message); errors++; }
                    }
                    return errors==0 ? 0 : 2;
                }
                string id=@"Local\CodexSplashManager-"+root.ToUpperInvariant().GetHashCode().ToString("X8");
                bool fresh;
                using (var gate=new Mutex(true,id,out fresh))
                using (var request=new EventWaitHandle(false,EventResetMode.AutoReset,id+"-Open"))
                {
                    if(!fresh) { request.Set(); return 0; }
                    var app=new Application();
                    var view=new Manager(root);
                    var win=view.Window;
                    var signal=ThreadPool.RegisterWaitForSingleObject(request,delegate {
                        if(app.Dispatcher.HasShutdownStarted) return;
                        app.Dispatcher.BeginInvoke(new Action(delegate {
                            if(win.WindowState==WindowState.Minimized) win.WindowState=WindowState.Normal;
                            win.Activate();
                        }));
                    },null,Timeout.Infinite,false);
                    try { return app.Run(win); }
                    finally { signal.Unregister(null); }
                }
            }
            catch(Exception ex)
            {
                if(!prepare) MessageBox.Show(ex.GetBaseException().Message,"Codex 动画切换",MessageBoxButton.OK,MessageBoxImage.Warning);
                else Console.Error.WriteLine(ex.Message);
                return 1;
            }
        }
    }
}
