using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

// Compiled twice under distinct names. ProbeWindow is the only desktop target,
// and ProbeRunner only inspects or posts messages to HWNDs owned by this run.
namespace SplashTests
{
    static class ProbeWindow
    {
        [STAThread]
        public static int Main(string[] args)
        {
            if (args.Length != 2 || !Regex.IsMatch(args[0],"^[a-z]+$")) return 2;
            string test = args[0];
            if (args[1] == "dispatch") return 0; // Another instance is already open.
            Thread.Sleep(int.Parse(args[1]));
            if (File.Exists(test+".stop")) return 0;
            using (var view = new Form())
            using (var pulse = new System.Windows.Forms.Timer { Interval = 12 })
            {
                var area = Screen.PrimaryScreen.WorkingArea;
                view.Text = "Splash QA " + test;
                view.AutoScaleMode = AutoScaleMode.None;
                view.FormBorderStyle = FormBorderStyle.None;
                view.BackColor = Color.FromArgb(20,24,27);
                view.StartPosition = FormStartPosition.Manual;
                view.ShowInTaskbar = false;
                view.Bounds = new Rectangle(area.Left+24,area.Top+32,512,304);
                view.Controls.Add(new Label { Text = "Codex Splash   /   window test", ForeColor = Color.Silver,
                    Dock=DockStyle.Fill, TextAlign=ContentAlignment.MiddleCenter });
                var clock = new Stopwatch();
                view.Shown += delegate {
                    File.WriteAllText(test+".hwnd",Process.GetCurrentProcess().Id+" "+view.Handle);
                    clock.Start();
                    pulse.Start();
                };
                bool moved = false;
                pulse.Tick += delegate {
                    if (File.Exists(test+".stop") || clock.ElapsedMilliseconds>16000)
                    {
                        pulse.Stop();
                        view.Close();
                        return;
                    }
                    if (!moved && clock.ElapsedMilliseconds>=160)
                    {
                        moved=true;
                        view.Bounds = test=="square" ? new Rectangle(area.Left+80, area.Top+62, 468, 468) :
                            test=="warm" ? new Rectangle(area.Left+76, area.Top+88, 708, 420) :
                            new Rectangle(area.Left+102, area.Top+93, 632, 394);
                        File.WriteAllText(test+".moved","1");
                        // This simulated app is visible before its dispatcher is responsive.
                        if(test=="delayed") Thread.Sleep(650);
                    }
                };
                Application.Run(view);
            }
            return 0;
        }
    }

    static class ProbeRunner
    {
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, int message, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out int pid);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Box rect);
        [DllImport("user32.dll")] static extern bool GetLayeredWindowAttributes(IntPtr h, out uint key, out byte alpha, out uint flags);
        [StructLayout(LayoutKind.Sequential)]
        struct Box
        {
            public int left,top,right,bottom;
            public override string ToString() { return left+","+top+" "+(right-left)+"x"+(bottom-top); }
        }
        static bool Visible(IntPtr h,int pid)
        {
            int owner;
            return h!=IntPtr.Zero && IsWindowVisible(h) && GetWindowThreadProcessId(h,out owner)!=0 && owner==pid;
        }
        static string Read(string file)
        {
            try
            {
                // The launcher appends from multiple threads. Never take the writer's share.
                using(var input = new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
                using(var reader = new StreamReader(input)) return reader.ReadToEnd();
            }
            catch (IOException) { return ""; }
        }
        static string target;
        static int passed;
        static void Check(bool ok,string description)
        {
            if (!ok) throw new Exception("FAIL "+description);
            Console.WriteLine("PASS "+description);
            passed++;
        }
        static Process Start(string binary,string args)
        {
            return Process.Start(new ProcessStartInfo(binary,args) {
                UseShellExecute=false, WindowStyle=ProcessWindowStyle.Hidden, CreateNoWindow=true,
                WorkingDirectory=Environment.CurrentDirectory });
        }
        static void Run(string name,int delay,bool preview,bool match,bool ready,double seconds,string reason)
        {
            Console.WriteLine("Testing "+name);
            bool warm=name=="warm", legacy=name=="legacy", early=name=="early";
            bool square=name=="square";
            bool skip=name=="esc" || name=="click" || early;
            string log=name+".log", input=name+".json";
            var settings = new {
                media= (name=="poster" || square) ? "media/Codex-Welcome.mp4" :
                    (name=="delayed" || preview || name=="timing") ? "brief.mp4" : "intro.mp4",
                durationSeconds=seconds, fullscreen=false, fadeMs=120, allowSkip=skip, mute=true,
                target=new { mode="desktop", command=target, workingDirectory=Environment.CurrentDirectory,
                    arguments=new[]{name,(warm || square) ? "dispatch" : delay.ToString()} } };
            var js=new JavaScriptSerializer();
            string json=js.Serialize(settings);
            if(!legacy)
            {
                var data=js.Deserialize<System.Collections.Generic.Dictionary<string,object>>(json);
                data["matchWindow"]=match;
                data["untilReady"]=ready;
                json=js.Serialize(data);
            }
            File.WriteAllText(input,json);
            Process existing=null;
            try
            {
                if (warm || square)
                {
                    existing=Start(target,name+" 0");
                    var waiting=Stopwatch.StartNew();
                    while (!File.Exists(name+".moved") && waiting.ElapsedMilliseconds<4500) Thread.Sleep(20);
                    Check(File.Exists(name+".moved"),name+" fixture is ready before launching");
                }
                using(var p=Start(Path.GetFullPath("codex-launch.exe"),"--quiet --config "+input+" --log "+log+(preview?" --preview":"")))
                {
                    bool first=false,second=false,sent=false,transparent=false;
                    int appPid=0;
                    IntPtr splash=IntPtr.Zero,window=IntPtr.Zero;
                    string finalSize="";
                    var elapsed=Stopwatch.StartNew();
                    while(!p.HasExited && elapsed.ElapsedMilliseconds<15000)
                    {
                        Thread.Sleep(12);
                        if(window==IntPtr.Zero)
                        {
                            string[] meta=Read(name+".hwnd").Split(' ');
                            long raw;
                            if(meta.Length==2 && int.TryParse(meta[0],out appPid) && long.TryParse(meta[1],out raw))
                                window=new IntPtr(raw);
                        }
                        string trace=Read(log);
                        if(splash==IntPtr.Zero)
                        {
                            var m=Regex.Match(trace,@"splash \d+x\d+ hwnd=(\d+)");
                            if(m.Success) splash=new IntPtr(long.Parse(m.Groups[1].Value));
                        }
                        if (!Visible(splash,p.Id)) continue;
                        uint color,flags;
                        byte alpha;
                        if(!trace.Contains("first frame") &&
                            GetLayeredWindowAttributes(splash,out color,out alpha,out flags) && (flags&2)!=0 && alpha==0)
                            transparent=true;
                        if (skip && !sent && (early || trace.Contains("first frame")))
                        {
                            bool key=name=="esc" || early;
                            sent=PostMessage(splash,key?0x100:0x201,new IntPtr(key?27:1),new IntPtr(1));
                            PostMessage(splash,key?0x101:0x202,new IntPtr(key?27:0),IntPtr.Zero);
                        }
                        Box a,b;
                        if(Visible(window,appPid) && GetWindowRect(window,out a) && GetWindowRect(splash,out b) && a.Equals(b))
                        {
                            if(a.right-a.left==512) first=true;
                            if(a.right-a.left==632) { second=true; finalSize=b.ToString(); }
                            if(square && a.right-a.left==468 && a.bottom-a.top==468) finalSize=b.ToString();
                        }
                    }
                    string record=Read(log);
                    Console.WriteLine(record);
                    Check(p.HasExited && p.ExitCode==0 && record.Contains("reason="+reason),name+" exit reason "+reason);
                    Check(Read(input)==json,name+" leaves configuration unchanged");
                    if (!warm && !early) Check(record.Contains("first frame") && record.Contains("gpu-next"),name+" decoded frames");
                    if (preview) Check(!record.Contains("target start") && !File.Exists(name+".hwnd"),name+" never starts a target");
                    if (skip) Check(sent && window!=IntPtr.Zero,name+" skips but does not cancel target");
                    if (early) Check(transparent && !record.Contains("video revealed"),"Esc works on transparent host before first frame");
                    if (name=="poster" || square) Check(record.Contains("poster=True") && record.Contains("poster to video") &&
                        !transparent,name+" poster remains visible until the welcome video's first frame");
                    if (name=="poster") Check(record.Contains("layout=wide") && record.Contains("first frame 640x360"),
                        "wide window selects the widescreen welcome video");
                    if (square)
                    {
                        Check(finalSize.Length>0 && record.Contains("splash 468x468"),"square target and splash both measured "+finalSize);
                        Check(record.Contains("layout=square") && record.Contains("first frame 360x360"),
                            "matching a square window decodes the dedicated square welcome clip");
                    }
                    if (reason=="ready")
                        Check(record.Contains("target ready") && record.Contains("focus=ok"),name+" ready and handoff");
                    if (name=="delayed")
                    {
                        var m=Regex.Match(record,@"player end at=(\d+)ms");
                        Check(record.Contains("loop-file=inf") && m.Success && int.Parse(m.Groups[1].Value)>1050,
                            "short clip loops past EOF while waiting");
                        var shown=Regex.Match(record,@"\+(\d+)ms\] window match .*size=632x394");
                        var readyLine=Regex.Match(record,@"\+(\d+)ms\] target ready");
                        Check(shown.Success && readyLine.Success &&
                            int.Parse(readyLine.Groups[1].Value)-int.Parse(shown.Groups[1].Value)>=850,
                            "visible but blocked window must become responsive and stable");
                        Check(first,"launch surface matched first HWND rectangle");
                        Check(transparent && record.Contains("video revealed"),"ordinary clip remains transparent until the first frame");
                    }
                    if ((name=="delayed" || name=="sizing") && match)
                        Check(second,"after moving and resizing both HWNDs are at "+finalSize);
                    if (name=="preview") Check(record.Contains("splash 632x394") && !record.Contains("loop-file=inf"),
                        "preview uses the cold-launch cache and runs exactly once");
                    if (name=="warm") Check(record.Contains("splash 708x420"),"pre-existing window overrides cached bounds");
                    if (name=="timing") Check(!first && !second && !record.Contains("window match"),"timing alone leaves size independent");
                    if (legacy) Check(record.Contains("fade start"),"legacy duration fade");
                }
            }
            finally
            {
                File.WriteAllText(name+".stop","1");
                if(existing!=null){ existing.WaitForExit(2000); existing.Dispose(); }
                Thread.Sleep(160);
            }
        }
        [STAThread]
        public static int Main(string[] args)
        {
            try
            {
                if(args.Length!=2 || !Regex.IsMatch(args[0],@"^Probe[A-Za-z0-9]+\.exe$") ||
                   !new DirectoryInfo(Environment.CurrentDirectory).Name.StartsWith("WindowTest-")) return 2;
                target=Path.GetFullPath(args[0]);
                Run("legacy",0,true,false,false,0.35,"limit");
                if(args[1]=="legacy") return 0;
                Run("delayed",2400,false,true,true,0.15,"ready");
                Run("preview",0,true,true,true,0.15,"eof");
                Run("sizing",0,false,true,false,1.2,"limit");
                Run("timing",1350,false,false,true,0.15,"ready");
                Run("warm",0,false,true,true,0,"ready");
                Run("poster",1350,false,true,true,0,"ready");
                Run("square",0,false,true,false,0,"eof");
                Run("early",800,false,true,true,0,"Esc");
                Run("esc",1700,false,true,true,0,"Esc");
                Run("click",1700,false,true,true,0,"click");
                Console.WriteLine(passed+" launch checks passed.");
                return 0;
            }
            catch(Exception e){Console.Error.WriteLine(e);return 1;}
        }
    }
}
