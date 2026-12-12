using System;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace PowerAuto
{
    /// <summary>把自身安装到 %LOCALAPPDATA%\Programs\PowerAuto，并建快捷方式 / 开机自启。</summary>
    internal static class Installer
    {
        public static string TargetDir
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                    "Programs", "PowerAuto");
            }
        }

        public static string TargetExe { get { return Path.Combine(TargetDir, "PowerAuto.exe"); } }

        public static string ShortcutPath
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.StartMenu),
                                    "Programs", "PowerAuto.lnk");
            }
        }

        private static string RunKeyPath
        {
            get { return @"Software\Microsoft\Windows\CurrentVersion\Run"; }
        }

        public static int Install()
        {
            string src = Startup.ExePath;
            Console.WriteLine("PowerAuto 安装");
            Console.WriteLine("  来源: " + src);
            Console.WriteLine("  目标: " + TargetDir);
            Console.WriteLine();

            KillOtherInstances();

            try
            {
                Directory.CreateDirectory(TargetDir);
            }
            catch (Exception ex)
            {
                Console.WriteLine("[失败] 无法创建目录: " + ex.Message);
                return 1;
            }

            if (!string.Equals(src, TargetExe, StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    File.Copy(src, TargetExe, true);
                    Console.WriteLine("[1/3] 已复制程序文件");
                }
                catch (Exception ex)
                {
                    Console.WriteLine("[失败] 复制文件出错: " + ex.Message);
                    return 1;
                }
            }
            else
            {
                Console.WriteLine("[1/3] 已经在安装目录里，跳过复制");
            }

            SetRun(true);
            Console.WriteLine("[2/3] 已设为开机自启（HKCU Run）");

            try
            {
                CreateShortcut(ShortcutPath, TargetExe);
                Console.WriteLine("[3/3] 已创建开始菜单快捷方式");
            }
            catch (Exception ex)
            {
                Console.WriteLine("[3/3] 快捷方式创建失败（不影响使用）: " + ex.Message);
            }

            try
            {
                Process.Start(new ProcessStartInfo(TargetExe) { WorkingDirectory = TargetDir, UseShellExecute = true });
                Console.WriteLine();
                Console.WriteLine("完成，已启动。看右下角托盘图标（可能在 ^ 溢出区里）。");
            }
            catch (Exception ex)
            {
                Console.WriteLine("已安装，但启动失败: " + ex.Message);
            }
            return 0;
        }

        public static int Uninstall()
        {
            Console.WriteLine("PowerAuto 卸载");

            SetRun(false);
            Console.WriteLine("  已移除开机自启");

            try
            {
                if (File.Exists(ShortcutPath)) { File.Delete(ShortcutPath); Console.WriteLine("  已删除开始菜单快捷方式"); }
            }
            catch { }

            KillOtherInstances();
            Thread.Sleep(400);

            string current = Startup.ExePath;
            bool runningFromTarget = current.StartsWith(TargetDir, StringComparison.OrdinalIgnoreCase);

            if (!Directory.Exists(TargetDir))
            {
                Console.WriteLine("  安装目录不存在，结束");
                return 0;
            }

            try
            {
                if (runningFromTarget)
                {
                    // 自己就在要删的目录里：交给 cmd 延迟删除
                    var psi = new ProcessStartInfo("cmd.exe")
                    {
                        Arguments = "/c ping -n 3 127.0.0.1 >nul & rmdir /s /q \"" + TargetDir + "\"",
                        UseShellExecute = false,
                        CreateNoWindow = true
                    };
                    Process.Start(psi);
                    Console.WriteLine("  目录将在程序退出后删除");
                }
                else
                {
                    Directory.Delete(TargetDir, true);
                    Console.WriteLine("  已删除安装目录");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("  删除目录失败: " + ex.Message);
            }

            Console.WriteLine();
            Console.WriteLine("卸载完成。配置文件保留在 " + Config.Dir);
            return 0;
        }

        private static void SetRun(bool on)
        {
            try
            {
                using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKeyPath, true))
                {
                    if (k == null) return;
                    if (on) k.SetValue("PowerAuto", "\"" + TargetExe + "\"");
                    else if (k.GetValue("PowerAuto") != null) k.DeleteValue("PowerAuto", false);
                }
            }
            catch { }
        }

        private static void KillOtherInstances()
        {
            int me = Process.GetCurrentProcess().Id;
            foreach (var p in Process.GetProcessesByName("PowerAuto"))
            {
                try
                {
                    if (p.Id == me) continue;
                    p.Kill();
                    p.WaitForExit(2000);
                }
                catch { }
            }
        }

        private static void CreateShortcut(string lnk, string target)
        {
            string script =
                "$ws = New-Object -ComObject WScript.Shell; " +
                "$sc = $ws.CreateShortcut('" + lnk.Replace("'", "''") + "'); " +
                "$sc.TargetPath = '" + target.Replace("'", "''") + "'; " +
                "$sc.WorkingDirectory = '" + Path.GetDirectoryName(target).Replace("'", "''") + "'; " +
                "$sc.IconLocation = '" + target.Replace("'", "''") + ",0'; " +
                "$sc.Description = 'PowerAuto 按负载自动切换电源计划'; " +
                "$sc.Save()";

            var psi = new ProcessStartInfo("powershell.exe")
            {
                UseShellExecute = false,
                CreateNoWindow = true
            };
            psi.ArgumentList.Add("-NoProfile");
            psi.ArgumentList.Add("-ExecutionPolicy");
            psi.ArgumentList.Add("Bypass");
            psi.ArgumentList.Add("-Command");
            psi.ArgumentList.Add(script);

            using (var p = Process.Start(psi))
            {
                p.WaitForExit(8000);
            }
        }
    }
}
