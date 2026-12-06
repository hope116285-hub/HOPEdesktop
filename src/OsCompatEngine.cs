using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace AuraBarStudio
{
    public static class OsCompatEngine
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct RTL_OSVERSIONINFOEXW
        {
            public int dwOSVersionInfoSize;
            public int dwMajorVersion;
            public int dwMinorVersion;
            public int dwBuildNumber;
            public int dwPlatformId;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string szCSDVersion;
            public ushort wServicePackMajor;
            public ushort wServicePackMinor;
            public ushort wSuiteMask;
            public byte wProductType;
            public byte wReserved;
        }

        [DllImport("ntdll.dll", SetLastError = true)]
        private static extern int RtlGetVersion(ref RTL_OSVERSIONINFOEXW versionInfo);

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        private static readonly int _osMajor;
        private static readonly int _osMinor;
        private static readonly int _osBuild;

        static OsCompatEngine()
        {
            _osMajor = 10;
            _osMinor = 0;
            _osBuild = 19045;
            try
            {
                RTL_OSVERSIONINFOEXW info = new RTL_OSVERSIONINFOEXW();
                info.dwOSVersionInfoSize = Marshal.SizeOf(typeof(RTL_OSVERSIONINFOEXW));
                if (RtlGetVersion(ref info) == 0 && info.dwBuildNumber > 0)
                {
                    _osMajor = info.dwMajorVersion;
                    _osMinor = info.dwMinorVersion;
                    _osBuild = info.dwBuildNumber;
                }
            }
            catch { }
        }

        public static int OsMajor { get { return _osMajor; } }
        public static int OsMinor { get { return _osMinor; } }
        public static int OsBuild { get { return _osBuild; } }
        public static bool IsWin11 { get { return _osBuild >= 22000; } }

        public static string EditionTag
        {
            get
            {
#if TARGET_WIN11
                return "Win11 专属版";
#elif TARGET_WIN10
                return "Win10 兼容版";
#else
                return "Win10/Win11 通用版";
#endif
            }
        }

        public static string OsDisplayName
        {
            get
            {
                if (IsWin11) return string.Format("Windows 11 (Build {0})", _osBuild);
                if (_osMajor >= 10) return string.Format("Windows 10 (Build {0})", _osBuild);
                return string.Format("Windows {0}.{1} (Build {2})", _osMajor, _osMinor, _osBuild);
            }
        }

        public static void ApplyWindowCorners(IntPtr hwnd, bool maximized)
        {
            if (hwnd == IntPtr.Zero || !IsWin11) return;
            try
            {
                int corner = maximized ? 1 : 2;
                DwmSetWindowAttribute(hwnd, 33, ref corner, sizeof(int));
            }
            catch { }
        }

        public static void ApplyDarkTitleBar(IntPtr hwnd, bool dark)
        {
            if (hwnd == IntPtr.Zero) return;
            try
            {
                int val = dark ? 1 : 0;
                int attr = (_osBuild >= 19041) ? 20 : 19;
                DwmSetWindowAttribute(hwnd, attr, ref val, sizeof(int));
            }
            catch { }
        }

        public static string GetDefaultTerminalCommand()
        {
            try
            {
                string localApps = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft\\WindowsApps\\wt.exe");
                if (File.Exists(localApps)) return "wt.exe";
            }
            catch { }
            return IsWin11 ? "wt.exe" : "powershell.exe";
        }

        public static void LogCrashSafe(string context, Exception ex)
        {
            try
            {
                string dir = AppConfig.GetConfigDirectory();
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                string logPath = Path.Combine(dir, "crash.log");
                if (File.Exists(logPath) && new FileInfo(logPath).Length > 256 * 1024)
                {
                    File.WriteAllText(logPath, "", Encoding.UTF8);
                }
                string entry = string.Format("[{0}] [{1}] [{2}] {3}\r\n{4}\r\n----------------------------------------\r\n",
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                    EditionTag,
                    context ?? "Unknown",
                    ex != null ? ex.Message : "Null",
                    ex != null ? ex.ToString() : "");
                File.AppendAllText(logPath, entry, Encoding.UTF8);
            }
            catch { }
        }
    }
}
