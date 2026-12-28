using System;
using System.IO;
using System.IO.Compression;
using System.Diagnostics;
using System.Windows.Forms;
using System.Reflection;
using System.Threading;
using Microsoft.Win32;

static class Setup
{
    const string INSTALL_DIR = @"C:\ProgramData\LCBridge";
    const string SVC_NAME = "LCBridge";
    const string RES_NAME = "payload.zip";
    static bool silent = false;

    [STAThread]
    static int Main(string[] args)
    {
        bool uninstall = false;
        foreach (string a in args)
        {
            if (a == "/uninstall" || a == "-uninstall" || a == "/u") uninstall = true;
            if (a == "/silent" || a == "/s") silent = true;
        }
        string self = Assembly.GetExecutingAssembly().Location;
        if (uninstall && self.StartsWith(INSTALL_DIR, StringComparison.OrdinalIgnoreCase))
        {
            string tmp = Path.Combine(Path.GetTempPath(), "LCBridgeSetup_uninstall.exe");
            try { File.Copy(self, tmp, true); Process.Start(tmp, string.Join(" ", args)); }
            catch (Exception e) { MessageBox.Show("launch uninstall failed: " + e.Message); }
            return 0;
        }
        try
        {
            if (uninstall) DoUninstall();
            else DoInstall();
            return 0;
        }
        catch (Exception e)
        {
            if (!silent) MessageBox.Show("failed:\r\n" + e, "LCBridge Setup", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }

    static void DoInstall()
    {
        KillProc("LCBridge");
        KillProc("SystemInfos");
        RunHidden("schtasks.exe", "/Delete /TN \"LCBridge\" /F");
        RunHidden("schtasks.exe", "/Change /TN \"LOVINGCOOL_Display\" /DISABLE");
        RunHidden("sc.exe", "stop " + SVC_NAME);
        Thread.Sleep(1200);
        RunHidden("sc.exe", "delete " + SVC_NAME);
        Thread.Sleep(800);

        if (Directory.Exists(INSTALL_DIR))
        {
            try { Directory.Delete(INSTALL_DIR, true); } catch (Exception) { }
            if (Directory.Exists(INSTALL_DIR)) Thread.Sleep(1000);
            try { if (Directory.Exists(INSTALL_DIR)) Directory.Delete(INSTALL_DIR, true); } catch (Exception) { }
        }
        Directory.CreateDirectory(INSTALL_DIR);

        string zipPath = Path.Combine(Path.GetTempPath(), "lcbridge_payload_" + Process.GetCurrentProcess().Id + ".zip");
        using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(RES_NAME))
        using (FileStream fs = File.Create(zipPath))
        {
            if (s == null) throw new Exception("payload resource missing");
            s.CopyTo(fs);
        }
        ZipFile.ExtractToDirectory(zipPath, INSTALL_DIR);
        try { File.Delete(zipPath); } catch (Exception) { }

        string exe = Path.Combine(INSTALL_DIR, "LCBridge.exe");
        try { File.Copy(Assembly.GetExecutingAssembly().Location, Path.Combine(INSTALL_DIR, "LCBridgeSetup.exe"), true); } catch (Exception) { }

        RunHidden("sc.exe", "create " + SVC_NAME + " binPath= \"\\\"" + exe + "\\\" --service\" start= auto DisplayName= \"LCBridge Water Cooler Display\"");
        RunHidden("sc.exe", "description " + SVC_NAME + " \"Water cooler LCD display temperature bridge\"");
        RunHidden("sc.exe", "start " + SVC_NAME);
        Thread.Sleep(1500);

        try
        {
            using (RegistryKey k = Registry.LocalMachine.CreateSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\LCBridge"))
            {
                k.SetValue("DisplayName", "LCBridge Water Cooler Display");
                k.SetValue("UninstallString", "\"" + Path.Combine(INSTALL_DIR, "LCBridgeSetup.exe") + "\" /uninstall");
                k.SetValue("DisplayVersion", "1.0");
                k.SetValue("Publisher", "LCBridge");
            }
        }
        catch (Exception) { }

        string q = RunHidden("sc.exe", "query " + SVC_NAME);
        bool running = q.IndexOf("RUNNING", StringComparison.OrdinalIgnoreCase) >= 0;
        if (!silent) MessageBox.Show(
            "LCBridge 安装完成！\r\n\r\n服务名: LCBridge（开机自动启动，无需登录）\r\n服务状态: " + (running ? "运行中" : "未运行，请检查 C:\\ProgramData\\LCBridge\\bridge.log") +
            "\r\n\r\n屏幕应显示 CPU 实时温度。\r\n卸载: 运行 LCBridgeSetup.exe /uninstall",
            "LCBridge Setup", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    static void DoUninstall()
    {
        RunHidden("sc.exe", "stop " + SVC_NAME);
        Thread.Sleep(1200);
        RunHidden("sc.exe", "delete " + SVC_NAME);
        KillProc("LCBridge");
        KillProc("SystemInfos");
        try { Registry.LocalMachine.DeleteSubKeyTree(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\LCBridge", false); } catch (Exception) { }
        Thread.Sleep(500);
        try { if (Directory.Exists(INSTALL_DIR)) Directory.Delete(INSTALL_DIR, true); } catch (Exception) { }
        if (!silent) MessageBox.Show("LCBridge 已卸载。", "LCBridge Setup", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    static void KillProc(string name)
    {
        try
        {
            foreach (Process p in Process.GetProcessesByName(name))
            {
                try { p.Kill(); p.WaitForExit(2000); } catch (Exception) { }
            }
        }
        catch (Exception) { }
    }

    static string RunHidden(string file, string args)
    {
        try
        {
            ProcessStartInfo psi = new ProcessStartInfo(file, args);
            psi.CreateNoWindow = true;
            psi.UseShellExecute = false;
            psi.WindowStyle = ProcessWindowStyle.Hidden;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            Process p = Process.Start(psi);
            string o = p.StandardOutput.ReadToEnd();
            p.WaitForExit(15000);
            return o;
        }
        catch (Exception e) { return e.Message; }
    }
}
