using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;

namespace CodexSplash
{
    internal static class ConsoleMain
    {
        // Using a console PE gives the target the user's default Windows console and
        // current token, without invoking the Windows Terminal profile's "elevate" policy.
        public static int Main(string[] args)
        {
            try
            {
                if (args.Length < 2) return 64;
                Console.Title = args[0];
                string exe = Path.GetFullPath(args[1]);
                if (!File.Exists(exe)) throw new FileNotFoundException(exe);
                var start = new ProcessStartInfo { UseShellExecute = false, FileName = exe };
                if (exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    start.Arguments = String.Join(" ", args.Skip(2).Select(WindowsArgs.Quote));
                else if (WindowsArgs.IsBatch(exe))
                {
                    WindowsArgs.CheckBatch(args.Skip(1));
                    start.FileName = Path.Combine(Environment.SystemDirectory, "cmd.exe");
                    start.Arguments = "/d /v:off /s /c \"" +
                        String.Join(" ", args.Skip(1).Select(a => "\"" + a + "\"")) + "\"";
                }
                else throw new InvalidDataException("请选择 EXE、CMD 或 BAT 文件。");
                using (var child = Process.Start(start))
                {
                    child.WaitForExit();
                    return child.ExitCode;
                }
            }
            catch (Exception e) { Console.Error.WriteLine("Codex Splash: " + e.Message); return 1; }
        }
    }
}
