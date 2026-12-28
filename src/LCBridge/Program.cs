using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.ServiceProcess;
using System.Globalization;
using Newtonsoft.Json.Linq;

namespace LCBridge
{
    public static class Bridge
    {
        static string BaseDir { get { return AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\'); } }
        static string SensorDir { get { return Path.Combine(BaseDir, "sensor"); } }
        static string SiExe { get { return Path.Combine(SensorDir, "SystemInfos.exe"); } }
        static string ShmPath { get { return Path.Combine(BaseDir, "si.bin"); } }
        static string SiLogPath { get { return Path.Combine(BaseDir, "si.log"); } }
        static string OutLog { get { return Path.Combine(BaseDir, "bridge.log"); } }

        static volatile bool stop;
        static Process siProc;
        static DateTime siLastExit = DateTime.MinValue;
        static IntPtr hidHandle = IntPtr.Zero;
        static string hidPath = null;
        static int seq = 0;
        static byte[] shmBuf = new byte[1048576];
        static DateTime lastLog = DateTime.MinValue;

        public static void Log(string msg)
        {
            try { File.AppendAllText(OutLog, "[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + "] " + msg + "\r\n"); }
            catch (Exception) { }
        }

        [DllImport("hid.dll")]
        static extern void HidD_GetHidGuid(out Guid g);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr SetupDiGetClassDevs(ref Guid g, IntPtr enumerator, IntPtr hwndParent, uint flags);
        [DllImport("setupapi.dll", SetLastError = true)]
        static extern bool SetupDiEnumDeviceInterfaces(IntPtr hDevInfo, IntPtr devInfo, ref Guid interfaceClassGuid, uint memberIndex, ref SP_DEVICE_INTERFACE_DATA did);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr hDevInfo, ref SP_DEVICE_INTERFACE_DATA did, IntPtr detailData, uint detailSize, out uint requiredSize, IntPtr devInfo);
        [DllImport("setupapi.dll")]
        static extern bool SetupDiDestroyDeviceInfoList(IntPtr hDevInfo);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr CreateFileW(string name, uint access, uint share, IntPtr sa, uint disp, uint flags, IntPtr tmpl);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool WriteFile(IntPtr h, byte[] buf, uint n, out uint written, IntPtr ov);
        [DllImport("kernel32.dll")]
        static extern bool CloseHandle(IntPtr h);

        [StructLayout(LayoutKind.Sequential)]
        struct SP_DEVICE_INTERFACE_DATA
        {
            public uint cbSize;
            public Guid InterfaceClassGuid;
            public uint Flags;
            public IntPtr Reserved;
        }

        static string FindHidPath()
        {
            Guid g; HidD_GetHidGuid(out g);
            IntPtr hdev = SetupDiGetClassDevs(ref g, IntPtr.Zero, IntPtr.Zero, 0x12);
            if (hdev == IntPtr.Zero || hdev.ToInt64() == -1) return null;
            try
            {
                for (uint i = 0; ; i++)
                {
                    SP_DEVICE_INTERFACE_DATA did = new SP_DEVICE_INTERFACE_DATA();
                    did.cbSize = (uint)Marshal.SizeOf(typeof(SP_DEVICE_INTERFACE_DATA));
                    if (!SetupDiEnumDeviceInterfaces(hdev, IntPtr.Zero, ref g, i, ref did)) break;
                    uint req = 0;
                    SetupDiGetDeviceInterfaceDetail(hdev, ref did, IntPtr.Zero, 0, out req, IntPtr.Zero);
                    if (req == 0) continue;
                    IntPtr buf = Marshal.AllocHGlobal((int)req);
                    try
                    {
                        Marshal.WriteInt32(buf, IntPtr.Size == 8 ? 8 : 6);
                        uint req2;
                        if (SetupDiGetDeviceInterfaceDetail(hdev, ref did, buf, req, out req2, IntPtr.Zero))
                        {
                            string p = Marshal.PtrToStringUni(new IntPtr(buf.ToInt64() + 4));
                            if (p != null)
                            {
                                string pl = p.ToLowerInvariant();
                                if (pl.IndexOf("vid_5131") >= 0 && pl.IndexOf("pid_2007") >= 0) return p;
                            }
                        }
                    }
                    finally { Marshal.FreeHGlobal(buf); }
                }
            }
            finally { SetupDiDestroyDeviceInfoList(hdev); }
            return null;
        }

        static bool EnsureHid()
        {
            if (hidHandle != IntPtr.Zero && hidHandle.ToInt64() != -1) return true;
            hidHandle = IntPtr.Zero;
            try
            {
                if (hidPath == null) hidPath = FindHidPath();
                if (hidPath == null) return false;
                IntPtr h = CreateFileW(hidPath, 0xC0000000, 3, IntPtr.Zero, 3, 0x80, IntPtr.Zero);
                if (h.ToInt64() == -1) { Log("HID open fail err=" + Marshal.GetLastWin32Error()); hidPath = null; return false; }
                hidHandle = h;
                Log("HID opened " + hidPath);
                return true;
            }
            catch (Exception e) { Log("HID err " + e.Message); return false; }
        }

        static bool WriteFrame(byte[] frame)
        {
            if (!EnsureHid()) return false;
            byte[] buf = new byte[65];
            Array.Copy(frame, 0, buf, 0, 64);
            uint written;
            bool ok = WriteFile(hidHandle, buf, 65, out written, IntPtr.Zero);
            if (!ok)
            {
                Log("HID write fail err=" + Marshal.GetLastWin32Error());
                try { CloseHandle(hidHandle); } catch (Exception) { }
                hidHandle = IntPtr.Zero; hidPath = null;
                return false;
            }
            return true;
        }

        static JObject ReadShm()
        {
            try
            {
                using (FileStream fs = new FileStream(ShmPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    int total = 0;
                    while (total < shmBuf.Length)
                    {
                        int r = fs.Read(shmBuf, total, shmBuf.Length - total);
                        if (r <= 0) break;
                        total += r;
                    }
                    if (total < 4) return null;
                    uint len = BitConverter.ToUInt32(shmBuf, 0);
                    if (len == 0 || len > 1048572 || 4 + len > (uint)total) return null;
                    string json = Encoding.UTF8.GetString(shmBuf, 4, (int)len);
                    return JObject.Parse(json);
                }
            }
            catch (Exception) { return null; }
        }

        static double Val(JToken t)
        {
            if (t == null) return 0;
            double d;
            if (double.TryParse(t.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out d)) return d;
            return 0;
        }

        static double? PickTemp(JArray arr)
        {
            if (arr == null || arr.Count == 0) return null;
            foreach (JToken it in arr)
            {
                string n = (it["sensorname"] != null) ? it["sensorname"].ToString() : "";
                if (n.IndexOf("Tctl", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Tdie", StringComparison.OrdinalIgnoreCase) >= 0)
                    return Val(it["value"]);
            }
            return Val(arr[0]["value"]);
        }

        static double FirstVal(JObject o, string path)
        {
            JArray a = o.SelectToken(path) as JArray;
            if (a == null || a.Count == 0) return 0;
            return Val(a[0]["value"]);
        }

        static int RoundJs(double v) { return (int)Math.Floor(v + 0.5); }

        static void Tick(JObject o)
        {
            JArray tl = o.SelectToken("cpuLayout.temperature_list") as JArray;
            double? tv = PickTemp(tl);
            if (!tv.HasValue) return;
            int temp = RoundJs(tv.Value);
            if (temp < 0) temp = 0;
            if (temp > 99) temp = 99;

            int cpuUtil = RoundJs(FirstVal(o, "cpuLayout.utilization_list"));
            int memUtil = RoundJs(FirstVal(o, "memLayout.utilization_list"));
            int cpuFreq = RoundJs(FirstVal(o, "cpuLayout.currentRefreshRate_list"));
            int gpuTemp = RoundJs(FirstVal(o, "graphics.temperature_list"));
            int gpuUtil = RoundJs(FirstVal(o, "graphics.utilization_list"));
            if (cpuUtil < 0) cpuUtil = 0;
            if (memUtil < 0) memUtil = 0;
            if (cpuFreq < 0) cpuFreq = 0;
            if (gpuTemp < 0) gpuTemp = 0;
            if (gpuUtil < 0) gpuUtil = 0;

            byte[] f = Frame.BuildReport(seq, temp, cpuUtil, memUtil, cpuFreq, gpuTemp, gpuUtil, 0, 0);
            f[2] = (byte)temp;
            WriteFrame(f);
            seq = (seq + 1) & 0xff;

            DateTime now = DateTime.Now;
            if ((now - lastLog).TotalSeconds >= 5)
            {
                lastLog = now;
                Log("temp=" + temp + " (raw " + tv.Value.ToString(CultureInfo.InvariantCulture) + ")");
            }
        }

        static void EnsureSi()
        {
            if (siProc != null)
            {
                if (!siProc.HasExited) return;
                Log("SystemInfos exited code=" + siProc.ExitCode);
                try { siProc.Dispose(); } catch (Exception) { }
                siProc = null;
                siLastExit = DateTime.Now;
            }
            if ((DateTime.Now - siLastExit).TotalSeconds < 3) return;
            if (!File.Exists(SiExe)) { Log("missing " + SiExe); return; }
            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = SiExe;
            psi.Arguments = "\"LCBridge\" \"300\" \"0\" \"" + SiLogPath + "\" \"1\" \"" + ShmPath + "\"";
            psi.WorkingDirectory = SensorDir;
            psi.CreateNoWindow = true;
            psi.UseShellExecute = false;
            siProc = Process.Start(psi);
            Log("SystemInfos spawned pid=" + siProc.Id);
        }

        static void Loop()
        {
            try { if (File.Exists(ShmPath)) File.Delete(ShmPath); } catch (Exception) { }
            while (!stop)
            {
                try { EnsureSi(); } catch (Exception e) { Log("ensure si err " + e.Message); }
                try
                {
                    JObject o = ReadShm();
                    if (o != null) Tick(o);
                }
                catch (Exception e) { Log("tick err " + e.Message); }
                Thread.Sleep(500);
            }
        }

        public static void Start()
        {
            stop = false;
            Thread t = new Thread(Loop);
            t.IsBackground = true;
            t.Start();
        }

        public static void StopAll()
        {
            stop = true;
            try { if (siProc != null && !siProc.HasExited) siProc.Kill(); } catch (Exception) { }
            try { if (hidHandle != IntPtr.Zero) CloseHandle(hidHandle); } catch (Exception) { }
            hidHandle = IntPtr.Zero;
        }
    }

    public class BridgeService : ServiceBase
    {
        public BridgeService() { this.ServiceName = "LCBridge"; }
        protected override void OnStart(string[] args) { Bridge.Log("service start"); Bridge.Start(); }
        protected override void OnStop() { Bridge.Log("service stop"); Bridge.StopAll(); }
    }

    static class Program
    {
        static void Main(string[] args)
        {
            if (args.Length > 0 && args[0] == "--selftest")
            {
                int seq = args.Length > 1 ? int.Parse(args[1]) : 1;
                int t = args.Length > 2 ? int.Parse(args[2]) : 55;
                int cu = args.Length > 3 ? int.Parse(args[3]) : 7;
                int mu = args.Length > 4 ? int.Parse(args[4]) : 80;
                int fq = args.Length > 5 ? int.Parse(args[5]) : 5300;
                int gt = args.Length > 6 ? int.Parse(args[6]) : 36;
                int gu = args.Length > 7 ? int.Parse(args[7]) : 1;
                byte[] f = Frame.BuildReport(seq, t, cu, mu, fq, gt, gu, 0, 0);
                StringBuilder sb = new StringBuilder();
                for (int i = 0; i < f.Length; i++) sb.Append(f[i].ToString("x2"));
                Console.WriteLine(sb.ToString());
                return;
            }
            if (args.Length > 0 && args[0] == "--service") { ServiceBase.Run(new BridgeService()); return; }
            Bridge.Log("console start pid=" + Process.GetCurrentProcess().Id);
            Bridge.Start();
            while (true) Thread.Sleep(1000);
        }
    }
}
