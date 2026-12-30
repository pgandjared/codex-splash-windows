using System;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Text;
using System.Linq;
using System.IO;
using System.Collections.Generic;
using System.Threading;

namespace CodexSplash
{
    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("2e941141-7f97-4756-ba1d-9decde894a3d")]
    internal interface IActivationManager
    {
        [PreserveSig]
        int ActivateApplication([MarshalAs(UnmanagedType.LPWStr)] string userModelId,
            [MarshalAs(UnmanagedType.LPWStr)] string arguments, uint options, out int processId);
    }

    internal sealed partial class Target
    {
        const string AppsFolder = @"shell:AppsFolder\";
        const string SandboxPath = @"\.codex\.sandbox-bin\";
        readonly TargetConfig config;
        readonly string file;
        int pid;
        string processName, package, terminalTitle;
        IntPtr consoleWindow;
        int consoleOwner;
        Process bridgeProcess;
        public volatile bool Started;
        public volatile string Error;
        public bool Finished { get; private set; }
        public bool Focused { get; private set; }
        IntPtr lastCandidate;
        int attempts;

        public Target(TargetConfig config, string file)
        {
            this.config = config;
            this.file = file;
            // Obtain a window identity before dispatch for previews and warm launches.
            // Constructing this object must never start a process.
            if (config.mode != "desktop") return;
            string command = config.command.Trim();
            try
            {
                if (!String.IsNullOrWhiteSpace(config.windowProcess))
                    processName = Path.GetFileNameWithoutExtension(config.windowProcess.Trim());
                if (command.StartsWith(AppsFolder, StringComparison.OrdinalIgnoreCase))
                {
                    int end = command.IndexOf('!');
                    if (end > AppsFolder.Length) package = command.Substring(AppsFolder.Length, end - AppsFolder.Length);
                }
                else if (processName == null)
                    processName = Path.GetFileNameWithoutExtension(Environment.ExpandEnvironmentVariables(command));
            }
            catch (ArgumentException) { } // Start() reports bad command lines to the caller.
        }

        internal static string Quote(string value) { return WindowsArgs.Quote(value); }
        static string Join(IEnumerable<string> args) { return String.Join(" ", args.Select(Quote)); }

        internal static string Executable(string name, string file, bool terminal)
        {
            name = Environment.ExpandEnvironmentVariables(name.Trim());
            var extensions = !String.IsNullOrEmpty(Path.GetExtension(name)) ? new[] { "" } :
                terminal ? new[] { ".exe", ".cmd", ".bat" } : new[] { ".exe" };
            // Bare command names are resolved against absolute PATH entries only.
            bool explicitPath = name.IndexOfAny(new[] { '\\', '/', ':' }) >= 0;
            string[] paths = explicitPath ? new[] { Path.GetDirectoryName(file) } :
                (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';');
            foreach (string raw in paths)
            {
                string dir = raw.Trim().Trim('"');
                if (dir.Length < 3 || !Path.IsPathRooted(dir)) continue;
                foreach (string ext in extensions)
                {
                    string path;
                    try { path = Path.GetFullPath(Path.Combine(dir, name + ext)); }
                    catch (ArgumentException) { continue; }
                    if (!explicitPath && path.IndexOf(SandboxPath, StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    if (!File.Exists(path)) continue;
                    if (String.Equals(path, System.Windows.Forms.Application.ExecutablePath, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("目标不能指向启动器自身。");
                    string type = Path.GetExtension(path).ToLowerInvariant();
                    if (type == ".exe" || (terminal && (type == ".cmd" || type == ".bat"))) return path;
                }
            }
            throw new FileNotFoundException("找不到可执行程序 " + name + "。请在 target.command 中指定实际路径，或检查 PATH。");
        }

        public void Start()
        {
            var worker = new Thread(delegate()
            {
                try
                {
                    Log.Write("target start mode=" + config.mode);
                    string cwd = String.IsNullOrWhiteSpace(config.workingDirectory) ?
                        Environment.CurrentDirectory : Config.Absolute(config.workingDirectory, file);
                    if (!Directory.Exists(cwd)) throw new DirectoryNotFoundException("工作目录不存在：" + cwd);
                    string command = config.command.Trim();
                    if (config.mode == "desktop" && command.StartsWith(AppsFolder, StringComparison.OrdinalIgnoreCase))
                    {
                        Activate(command.Substring(AppsFolder.Length));
                    }
                    else
                    {
                        string exe = Executable(command, file, config.mode == "terminal");
                        if (config.mode == "terminal") Terminal(exe, cwd);
                        else
                        {
                            if (processName == null) processName = Path.GetFileNameWithoutExtension(exe);
                            Run(exe, Join(config.arguments), cwd);
                        }
                    }
                    Log.Write("target dispatched pid=" + pid);
                }
                catch (Exception e)
                {
                    Error = e.Message;
                    Log.Write("target error: " + Error);
                }
                finally { Started = true; }
            });
            worker.SetApartmentState(ApartmentState.STA);
            worker.IsBackground = true;
            worker.Start();
        }

        void Activate(string appId)
        {
            int pos = appId.IndexOf('!');
            if (pos <= 0) throw new InvalidDataException("应用标识应包含包系列名称和 !App。");
            var cls = Type.GetTypeFromCLSID(new Guid("45ba127d-10a8-46ea-8ab7-56ea9078943c"), true);
            var manager = (IActivationManager)Activator.CreateInstance(cls);
            try
            {
                int hr = manager.ActivateApplication(appId, Join(config.arguments), 0, out pid);
                if (hr < 0) Marshal.ThrowExceptionForHR(hr);
            }
            finally { Marshal.ReleaseComObject(manager); }
        }

        void Run(string exe, string args, string cwd)
        {
            var start = new ProcessStartInfo(exe, args) { WorkingDirectory = cwd, UseShellExecute = false };
            using (Process p = Process.Start(start)) { pid = p.Id; }
        }

        void Terminal(string exe, string cwd)
        {
            string bridge = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "codex-console.exe");
            if (!File.Exists(bridge)) throw new FileNotFoundException("请将 codex-console.exe 放在启动器旁边。");
            if (String.Equals(exe, bridge, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("请将目标改为真实的 CLI 命令。");
            if (WindowsArgs.IsBatch(exe)) WindowsArgs.CheckBatch(config.arguments.Concat(new[] { exe }));
            terminalTitle = "Codex - " + Guid.NewGuid().ToString("N").Substring(0, 8);
            var start = new ProcessStartInfo(bridge, Join(new[] { terminalTitle, exe }.Concat(config.arguments)))
                { WorkingDirectory = cwd, UseShellExecute = false };
            bridgeProcess = Process.Start(start);
            pid = bridgeProcess.Id;
        }

        delegate bool EnumProc(IntPtr h, IntPtr arg);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc proc, IntPtr arg);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr h, int show);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int ht, uint flags);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out int id);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int size);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(int rights, bool inherit, int id);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern int GetPackageFamilyName(IntPtr handle, ref int count, StringBuilder family);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int value, int size);

        bool MatchPackage(int id)
        {
            IntPtr handle = OpenProcess(0x1000, false, id);
            if (handle == IntPtr.Zero) return false;
            try
            {
                int n = 128;
                var name = new StringBuilder(n);
                return GetPackageFamilyName(handle, ref n, name) == 0 &&
                    String.Equals(name.ToString(), package, StringComparison.OrdinalIgnoreCase);
            }
            finally { CloseHandle(handle); }
        }

        IntPtr FindWindow()
        {
            if (consoleWindow != IntPtr.Zero && IsWindowVisible(consoleWindow))
            {
                int owner;
                GetWindowThreadProcessId(consoleWindow, out owner);
                if (owner == consoleOwner) return consoleWindow;
            }
            IntPtr best = IntPtr.Zero;
            int score = 0;
            EnumWindows(delegate(IntPtr h, IntPtr ignored)
            {
                int cloaked;
                if (!IsWindowVisible(h) || (DwmGetWindowAttribute(h, 14, out cloaked, 4) == 0 && cloaked != 0)) return true;
                int id;
                GetWindowThreadProcessId(h, out id);
                var title = new StringBuilder(512);
                if (GetWindowText(h, title, title.Capacity) == 0) return true;
                int rank = 0;
                if (terminalTitle != null)
                {
                    if (title.ToString().IndexOf(terminalTitle, StringComparison.Ordinal) >= 0) rank = 3;
                }
                else if (id == pid && pid > 0) rank = 3;
                else if (package != null && MatchPackage(id)) rank = 2;
                else if (processName != null && score == 0)
                {
                    try
                    {
                        using (var p = Process.GetProcessById(id))
                            if (String.Equals(p.ProcessName, processName, StringComparison.OrdinalIgnoreCase)) rank = 1;
                    }
                    catch (Exception) { }
                }
                if (rank > score) { best = h; score = rank; }
                return score < 3;
            }, IntPtr.Zero);
            if (terminalTitle != null && best != IntPtr.Zero)
            {
                consoleWindow = best;
                GetWindowThreadProcessId(best, out consoleOwner);
            }
            return best;
        }

        public void ObserveConsole()
        {
            if (Started && terminalTitle != null && consoleWindow == IntPtr.Zero && !Finished)
                FindWindow();
        }

        public bool ConsoleExited
        {
            get { return Started && bridgeProcess != null && !Finished && bridgeProcess.HasExited; }
        }

        // The caller polls only after the splash is leaving, including for late-arriving windows.
        public void TryFocus()
        {
            if (Finished || !Started) return;
            if (Error != null) { Finished = true; return; }
            if (bridgeProcess != null && bridgeProcess.HasExited)
            {
                int code = bridgeProcess.ExitCode;
                Log.Write("console exited before focus, code=" + code);
                if (code != 0) Error = "终端命令提前退出，退出码 " + code + "。请检查 target.command 和 arguments。";
                bridgeProcess.Dispose();
                Finished = true;
                return;
            }
            IntPtr h = FindWindow();
            if (h == IntPtr.Zero) return;
            if (lastCandidate != h) { attempts = 0; lastCandidate = h; }
            if (IsIconic(h)) { ShowWindowAsync(h, 9); return; }
            if (GetForegroundWindow() != h && attempts == 0)
            {
                // Stage the target below the topmost splash. Its position and size are unchanged.
                SetWindowPos(h, IntPtr.Zero, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010 | 0x4000);
                ShowWindowAsync(h, 5);
            }
            if (GetForegroundWindow() != h && (attempts == 0 || attempts == 3))
                SetForegroundWindow(h);
            Focused = GetForegroundWindow() == h;
            if (Focused || ++attempts >= 8)
            {
                Finished = true;
                Log.Write("focus=" + (Focused ? "ok" : "denied") + " hwnd=" + h);
            }
        }
    }
}
