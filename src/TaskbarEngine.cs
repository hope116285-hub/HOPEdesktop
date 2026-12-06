using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace AuraBarStudio
{
    public class GlobalMemorySnapshot
    {
        public double TotalPhysMb { get; set; }
        public double AvailPhysMb { get; set; }
        public double UsedPhysMb { get; set; }
        public int MemoryLoadPct { get; set; }
        public double SelfWorkingSetMb { get; set; }
    }

    public class MemoryTrimReport
    {
        public double BeforeMb { get; set; }
        public double AfterMb { get; set; }
        public double SavedMb { get; set; }
        public int ProcessesTrimmed { get; set; }
        public double TotalPhysMb { get; set; }
        public int LoadBeforePct { get; set; }
        public int LoadAfterPct { get; set; }
        public double SelfAfterMb { get; set; }
    }

    public static class TaskbarEngine
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct MEMORYSTATUSEX
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct ACCENT_POLICY
        {
            public int AccentState;
            public int AccentFlags;
            public uint GradientColor;
            public int AnimationId;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct WINDOWCOMPOSITIONATTRIBDATA
        {
            public int Attribute;
            public IntPtr Data;
            public int SizeOfData;
        }

        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindowW(string lpClassName, string lpWindowName);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindowExW(IntPtr parent, IntPtr childAfter, string className, string winName);

        [DllImport("user32.dll")]
        private static extern int SetWindowCompositionAttribute(IntPtr hwnd, ref WINDOWCOMPOSITIONATTRIBDATA data);

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc enumProc, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        private static bool _nativeTaskbarHidden = false;

        [DllImport("user32.dll")]
        private static extern bool IsZoomed(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromWindow(IntPtr hWnd, uint dwFlags);

        [DllImport("dwmapi.dll")]
        private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out int val, int size);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint desiredAccess, bool inherit, int pid);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr h);

        [DllImport("psapi.dll", SetLastError = true)]
        private static extern bool EmptyWorkingSet(IntPtr hProcess);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetProcessWorkingSetSizeEx(IntPtr hProcess, IntPtr minSize, IntPtr maxSize, uint flags);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr SendMessageTimeoutW(IntPtr hWnd, uint Msg, UIntPtr wParam, string lParam, uint fuFlags, uint uTimeout, out UIntPtr lpdwResult);

        private static DateTime _lastTtbCheckUtc = DateTime.MinValue;
        private static bool _cachedTtbRunning = false;

        public static bool IsTranslucentTBRunning()
        {
            if ((DateTime.UtcNow - _lastTtbCheckUtc).TotalMilliseconds < 1500)
            {
                return _cachedTtbRunning;
            }
            try
            {
                Process[] ps = Process.GetProcessesByName("TranslucentTB");
                bool any = (ps != null && ps.Length > 0);
                if (ps != null)
                {
                    for (int i = 0; i < ps.Length; i++)
                    {
                        try { ps[i].Dispose(); } catch { }
                    }
                }
                _cachedTtbRunning = any;
                _lastTtbCheckUtc = DateTime.UtcNow;
                return any;
            }
            catch { return false; }
        }

        public static bool IsTranslucentTBInstalled()
        {
            if (IsTranslucentTBRunning()) return true;
            try
            {
                string pkgs = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Packages");
                if (System.IO.Directory.Exists(pkgs))
                {
                    string[] dirs = System.IO.Directory.GetDirectories(pkgs, "*TranslucentTB*");
                    if (dirs != null && dirs.Length > 0) return true;
                }
                string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
                if (System.IO.Directory.Exists(System.IO.Path.Combine(pf, "TranslucentTB"))) return true;
            }
            catch { }
            return false;
        }

        public static bool HasPrimaryTaskbar()
        {
            return FindWindowW("Shell_TrayWnd", null) != IntPtr.Zero;
        }

        public static void EnsureWindowsTransparencyEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Themes\\Personalize"))
                {
                    if (key != null)
                    {
                        object v = key.GetValue("EnableTransparency");
                        if (v == null || Convert.ToInt32(v) == 0)
                        {
                            key.SetValue("EnableTransparency", 1, RegistryValueKind.DWord);
                            UIntPtr res = UIntPtr.Zero;
                            SendMessageTimeoutW(new IntPtr(-1), 0x001A, UIntPtr.Zero, "ImmersiveColorSet", 2, 1200, out res);
                        }
                    }
                }
            }
            catch { }
        }

        public static bool IsMaximizedWindowOnPrimary()
        {
            IntPtr tray = FindWindowW("Shell_TrayWnd", null);
            if (tray == IntPtr.Zero) return false;
            IntPtr trayMon = MonitorFromWindow(tray, 1);
            bool found = false;
            EnumWindows(delegate(IntPtr hWnd, IntPtr lp)
            {
                if (!IsWindowVisible(hWnd) || !IsZoomed(hWnd)) return true;
                int cloaked = 0;
                if (DwmGetWindowAttribute(hWnd, 14, out cloaked, sizeof(int)) == 0 && cloaked != 0)
                {
                    return true;
                }
                if (MonitorFromWindow(hWnd, 1) == trayMon)
                {
                    found = true;
                    return false;
                }
                return true;
            }, IntPtr.Zero);
            return found;
        }

        private static string _lastAppliedKey = "";
        private static string _lastAppliedDesc = "智能全透";

        public static string ApplyStyle(string style, bool isLightTheme)
        {
            return ApplyStyle(style, isLightTheme, false);
        }

        public static string ApplyStyle(string style, bool isLightTheme, bool forceReapply)
        {
            if (IsTranslucentTBRunning())
            {
                _lastAppliedKey = "";
                return "检测到本机 TranslucentTB 运行中 · 已自动避让不干扰";
            }

            if (style == "Native")
            {
                if (forceReapply || _lastAppliedKey != "Native")
                {
                    ApplyAccentToAllTaskbars(0, 0);
                    _lastAppliedKey = "Native";
                    _lastAppliedDesc = "原生任务栏样式";
                }
                return _lastAppliedDesc;
            }

            EnsureWindowsTransparencyEnabled();

            string effective = style;
            if (style == "SmartDynamic")
            {
                effective = IsMaximizedWindowOnPrimary() ? "LiquidGlass" : "Clear";
            }

            string key = style + "|" + effective + "|" + (isLightTheme ? "L" : "D");
            if (!forceReapply && _lastAppliedKey == key)
            {
                return _lastAppliedDesc;
            }

            _lastAppliedKey = key;
            if (effective == "Clear")
            {
                ApplyAccentToAllTaskbars(2, 0x01000000);
                _lastAppliedDesc = style == "SmartDynamic" ? "智能全透（桌面纯清透壁纸）" : "极清全透";
                return _lastAppliedDesc;
            }
            int blurState = OsCompatEngine.IsWin11 ? 4 : 3;
            if (effective == "ObsidianTint")
            {
                ApplyAccentToAllTaskbars(blurState, 0x72120B26);
                _lastAppliedDesc = "曜紫流光磨砂";
                return _lastAppliedDesc;
            }

            // LiquidGlass
            uint glassColor = isLightTheme ? 0x5EEEF2FAu : 0x4E101828u;
            ApplyAccentToAllTaskbars(blurState, glassColor);
            _lastAppliedDesc = style == "SmartDynamic" ? "智能全透（窗口最大化自动液态玻璃）" : "液态玻璃磨砂";
            return _lastAppliedDesc;
        }

        public static bool IsNativeTaskbarHidden()
        {
            return _nativeTaskbarHidden;
        }

        public static void SetNativeTaskbarVisible(bool visible)
        {
            try
            {
                int cmd = visible ? 5 : 0;
                IntPtr mainTray = FindWindowW("Shell_TrayWnd", null);
                if (mainTray != IntPtr.Zero) ShowWindow(mainTray, cmd);

                IntPtr sec = IntPtr.Zero;
                while (true)
                {
                    sec = FindWindowExW(IntPtr.Zero, sec, "Shell_SecondaryTrayWnd", null);
                    if (sec == IntPtr.Zero) break;
                    ShowWindow(sec, cmd);
                }
                _nativeTaskbarHidden = !visible;
            }
            catch { }
        }

        public static void RestoreNative()
        {
            _lastAppliedKey = "";
            SetNativeTaskbarVisible(true);
            if (!IsTranslucentTBRunning())
            {
                ApplyAccentToAllTaskbars(0, 0);
            }
        }

        private static void ApplyAccentToAllTaskbars(int accentState, uint abgrColor)
        {
            IntPtr mainTray = FindWindowW("Shell_TrayWnd", null);
            if (mainTray != IntPtr.Zero) SetAccent(mainTray, accentState, abgrColor);

            IntPtr sec = IntPtr.Zero;
            while (true)
            {
                sec = FindWindowExW(IntPtr.Zero, sec, "Shell_SecondaryTrayWnd", null);
                if (sec == IntPtr.Zero) break;
                SetAccent(sec, accentState, abgrColor);
            }
        }

        private static void SetAccent(IntPtr hwnd, int accentState, uint abgrColor)
        {
            try
            {
                ACCENT_POLICY accent = new ACCENT_POLICY();
                accent.AccentState = accentState;
                accent.AccentFlags = (accentState == 0) ? 0 : 2;
                accent.GradientColor = abgrColor;
                int sz = Marshal.SizeOf(accent);
                IntPtr ptr = Marshal.AllocHGlobal(sz);
                try
                {
                    Marshal.StructureToPtr(accent, ptr, false);
                    WINDOWCOMPOSITIONATTRIBDATA data = new WINDOWCOMPOSITIONATTRIBDATA();
                    data.Attribute = 19;
                    data.SizeOfData = sz;
                    data.Data = ptr;
                    SetWindowCompositionAttribute(hwnd, ref data);
                }
                finally
                {
                    Marshal.FreeHGlobal(ptr);
                }
            }
            catch { }
        }

        public static double GetSelfWorkingSetMb()
        {
            try
            {
                using (Process p = Process.GetCurrentProcess())
                {
                    p.Refresh();
                    return p.WorkingSet64 / (1024.0 * 1024.0);
                }
            }
            catch { return 0; }
        }

        public static double GetShellWorkingSetMb()
        {
            string[] names = new string[] {
                "AuraBarStudio", "explorer", "StartMenuExperienceHost",
                "SearchHost", "ShellExperienceHost", "ShellHost", "ApplicationFrameHost"
            };
            double total = 0;
            for (int i = 0; i < names.Length; i++)
            {
                try
                {
                    Process[] ps = Process.GetProcessesByName(names[i]);
                    for (int j = 0; j < ps.Length; j++)
                    {
                        try { total += ps[j].WorkingSet64; } catch { }
                        try { ps[j].Dispose(); } catch { }
                    }
                }
                catch { }
            }
            return total / (1024.0 * 1024.0);
        }

        public static GlobalMemorySnapshot GetGlobalMemorySnapshot()
        {
            GlobalMemorySnapshot snap = new GlobalMemorySnapshot();
            snap.SelfWorkingSetMb = GetSelfWorkingSetMb();
            try
            {
                MEMORYSTATUSEX ms = new MEMORYSTATUSEX();
                ms.dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
                if (GlobalMemoryStatusEx(ref ms))
                {
                    double mb = 1024.0 * 1024.0;
                    snap.TotalPhysMb = ms.ullTotalPhys / mb;
                    snap.AvailPhysMb = ms.ullAvailPhys / mb;
                    snap.UsedPhysMb = Math.Max(0, snap.TotalPhysMb - snap.AvailPhysMb);
                    snap.MemoryLoadPct = (int)ms.dwMemoryLoad;
                }
            }
            catch { }
            return snap;
        }

        public static void TrimSelf()
        {
            try
            {
                System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, true, true);
                GC.WaitForPendingFinalizers();
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, true, true);
            }
            catch { }
            TrimWorkingSetFast();
        }

        public static void TrimWorkingSetFast()
        {
            try
            {
                using (Process cur = Process.GetCurrentProcess())
                {
                    EmptyWorkingSet(cur.Handle);
                    SetProcessWorkingSetSizeEx(cur.Handle, new IntPtr(-1), new IntPtr(-1), 0);
                }
            }
            catch { }
        }

        public static MemoryTrimReport TrimShellAndSelf()
        {
            return TrimGlobalMemory();
        }

        public static MemoryTrimReport TrimGlobalMemory()
        {
            GlobalMemorySnapshot before = GetGlobalMemorySnapshot();
            MemoryTrimReport rpt = new MemoryTrimReport();
            rpt.BeforeMb = before.UsedPhysMb;
            rpt.TotalPhysMb = before.TotalPhysMb;
            rpt.LoadBeforePct = before.MemoryLoadPct;

            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();

            int count = 0;
            try
            {
                if (EmptyWorkingSet(Process.GetCurrentProcess().Handle)) count++;
            }
            catch { }

            Process[] all = null;
            try
            {
                all = Process.GetProcesses();
                for (int i = 0; i < all.Length; i++)
                {
                    Process p = all[i];
                    try
                    {
                        if (p.Id <= 4) continue;
                        IntPtr h = OpenProcess(0x1100, false, p.Id);
                        if (h == IntPtr.Zero) h = OpenProcess(0x0500, false, p.Id);
                        if (h != IntPtr.Zero)
                        {
                            try
                            {
                                bool ok = EmptyWorkingSet(h);
                                SetProcessWorkingSetSizeEx(h, new IntPtr(-1), new IntPtr(-1), 0);
                                if (ok) count++;
                            }
                            finally { CloseHandle(h); }
                        }
                    }
                    catch { }
                    finally
                    {
                        try { p.Dispose(); } catch { }
                    }
                }
            }
            catch { }

            try { System.Threading.Thread.Sleep(80); } catch { }

            GlobalMemorySnapshot after = GetGlobalMemorySnapshot();
            rpt.ProcessesTrimmed = count;
            rpt.AfterMb = after.UsedPhysMb;
            rpt.LoadAfterPct = after.MemoryLoadPct;
            rpt.SelfAfterMb = after.SelfWorkingSetMb;
            rpt.SavedMb = Math.Max(0, before.UsedPhysMb - after.UsedPhysMb);
            return rpt;
        }
    }
}
