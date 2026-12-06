using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using Microsoft.Win32;
using Windows.Foundation;
using Windows.Media.Control;

namespace AuraBarStudio
{
    public class InstalledMusicApp
    {
        public string Name { get; set; }
        public string ExecutablePath { get; set; }
        public string Arguments { get; set; }
        public string SourceHint { get; set; }
    }

    public class LyricLine
    {
        public double TimeSec { get; set; }
        public string Text { get; set; }
    }

    public class MusicState
    {
        public string Title { get; set; }
        public string Artist { get; set; }
        public string DisplayLine { get; set; }
        public string SubLine { get; set; }
        public bool IsPlaying { get; set; }
        public bool HasTrack { get; set; }
        public bool HasSyncedLyrics { get; set; }
        public double PositionSec { get; set; }

        public MusicState()
        {
            Title = "";
            Artist = "";
            DisplayLine = "等待音乐律动";
            SubLine = "无播放 · 点击选择音乐软件";
            IsPlaying = false;
            HasTrack = false;
            HasSyncedLyrics = false;
            PositionSec = 0;
        }
    }

    internal sealed class AudioPeakMeter : IDisposable
    {
        [ComImport]
        [Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        private class MMDeviceEnumeratorCom
        {
        }

        [ComImport]
        [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceEnumerator
        {
            int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);
            int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice endpoint);
        }

        [ComImport]
        [Guid("D666063F-1587-4E43-81F1-B948E807363F")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDevice
        {
            int Activate(ref Guid iid, int dwClsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object interfacePointer);
        }

        [ComImport]
        [Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioMeterInformation
        {
            int GetPeakValue(out float peak);
        }

        private readonly object _lock = new object();
        private IAudioMeterInformation _meter;
        private DateTime _lastInitAttemptUtc = DateTime.MinValue;

        public float GetPeak()
        {
            lock (_lock)
            {
                try
                {
                    if (_meter == null)
                    {
                        if ((DateTime.UtcNow - _lastInitAttemptUtc).TotalMilliseconds < 1500)
                        {
                            return 0f;
                        }
                        _lastInitAttemptUtc = DateTime.UtcNow;
                        EnsureMeterLocked();
                    }
                    if (_meter != null)
                    {
                        float peak = 0f;
                        int hr = _meter.GetPeakValue(out peak);
                        if (hr == 0)
                        {
                            if (peak < 0f) return 0f;
                            if (peak > 1f) return 1f;
                            return peak;
                        }
                        ReleaseLocked();
                    }
                }
                catch
                {
                    ReleaseLocked();
                }
                return 0f;
            }
        }

        private void EnsureMeterLocked()
        {
            IMMDeviceEnumerator enumerator = null;
            IMMDevice device = null;
            try
            {
                enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
                // eRender = 0, eMultimedia = 1
                int hr = enumerator.GetDefaultAudioEndpoint(0, 1, out device);
                if (hr != 0 || device == null)
                {
                    // Fallback to eConsole = 0
                    enumerator.GetDefaultAudioEndpoint(0, 0, out device);
                }
                if (device == null) return;

                Guid iid = new Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064");
                object unk = null;
                hr = device.Activate(ref iid, 23, IntPtr.Zero, out unk);
                if (hr == 0 && unk != null)
                {
                    _meter = (IAudioMeterInformation)unk;
                }
            }
            catch
            {
                ReleaseLocked();
            }
            finally
            {
                if (device != null) { try { Marshal.ReleaseComObject(device); } catch { } }
                if (enumerator != null) { try { Marshal.ReleaseComObject(enumerator); } catch { } }
            }
        }

        private void ReleaseLocked()
        {
            if (_meter != null)
            {
                try { Marshal.ReleaseComObject(_meter); } catch { }
                _meter = null;
            }
        }

        public void Dispose()
        {
            lock (_lock)
            {
                ReleaseLocked();
            }
        }
    }

    public sealed class MusicEngine : IDisposable
    {
        [DllImport("user32.dll")]
        private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

        private const byte VK_MEDIA_NEXT_TRACK = 0xB0;
        private const byte VK_MEDIA_PREV_TRACK = 0xB1;
        private const byte VK_MEDIA_PLAY_PAUSE = 0xB3;
        private const uint KEYEVENTF_KEYUP = 0x0002;

        private static readonly Regex LrcTagRegex = new Regex(@"\[(\d{1,3}):(\d{1,2})(?:\.(\d{1,3}))?\]", RegexOptions.Compiled);

        private readonly AudioPeakMeter _peakMeter = new AudioPeakMeter();
        private readonly object _stateLock = new object();
        private readonly Dictionary<string, List<LyricLine>> _lrcCache = new Dictionary<string, List<LyricLine>>();
        private readonly HashSet<string> _lrcInFlight = new HashSet<string>();

        private MusicState _latestState = new MusicState();
        private string _activeTrackKey = "";
        private double _trackPosBaseSec = 0;
        private DateTime _trackPosStampUtc = DateTime.UtcNow;
        private bool _disposed;
        private Thread _pollThread;

        public MusicEngine()
        {
            _pollThread = new Thread(new ThreadStart(PollLoop));
            _pollThread.IsBackground = true;
            _pollThread.Name = "AuraBar_MusicEngine";
            _pollThread.Start();
        }

        public float SamplePeak()
        {
            if (_disposed) return 0f;
            return _peakMeter.GetPeak();
        }

        public static float SampleAudioPeakOnce()
        {
            using (AudioPeakMeter m = new AudioPeakMeter())
            {
                return m.GetPeak();
            }
        }

        public MusicState GetSnapshot()
        {
            lock (_stateLock)
            {
                MusicState copy = new MusicState();
                copy.Title = _latestState.Title;
                copy.Artist = _latestState.Artist;
                copy.IsPlaying = _latestState.IsPlaying;
                copy.HasTrack = _latestState.HasTrack;
                copy.HasSyncedLyrics = _latestState.HasSyncedLyrics;
                copy.SubLine = _latestState.SubLine;

                double livePos = _trackPosBaseSec;
                if (_latestState.IsPlaying)
                {
                    livePos += (DateTime.UtcNow - _trackPosStampUtc).TotalSeconds;
                }
                copy.PositionSec = livePos;

                List<LyricLine> cachedLines;
                if (!string.IsNullOrEmpty(_activeTrackKey) &&
                    _lrcCache.TryGetValue(_activeTrackKey, out cachedLines) &&
                    cachedLines != null && cachedLines.Count > 0)
                {
                    copy.HasSyncedLyrics = true;
                    string line = ResolveLyricAt(cachedLines, livePos);
                    copy.DisplayLine = string.IsNullOrEmpty(line) ? _latestState.DisplayLine : line;
                }
                else
                {
                    copy.DisplayLine = _latestState.DisplayLine;
                }
                return copy;
            }
        }

        public static void PlayPause()
        {
            SendMediaKey(VK_MEDIA_PLAY_PAUSE);
        }

        public static void NextTrack()
        {
            SendMediaKey(VK_MEDIA_NEXT_TRACK);
        }

        public static void PrevTrack()
        {
            SendMediaKey(VK_MEDIA_PREV_TRACK);
        }

        private static void SendMediaKey(byte vk)
        {
            try
            {
                keybd_event(vk, 0, 0, UIntPtr.Zero);
                keybd_event(vk, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
            }
            catch { }
        }

        public static List<LyricLine> ParseLrc(string lrcText)
        {
            List<LyricLine> list = new List<LyricLine>();
            if (string.IsNullOrEmpty(lrcText)) return list;

            string[] rawLines = lrcText.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < rawLines.Length; i++)
            {
                string raw = rawLines[i].Trim();
                if (raw.Length == 0) continue;

                MatchCollection matches = LrcTagRegex.Matches(raw);
                if (matches.Count == 0) continue;

                string textOnly = LrcTagRegex.Replace(raw, "").Trim();
                if (textOnly.Length == 0) continue;

                for (int m = 0; m < matches.Count; m++)
                {
                    Match mt = matches[m];
                    int min = 0;
                    int sec = 0;
                    double frac = 0;
                    int.TryParse(mt.Groups[1].Value, out min);
                    int.TryParse(mt.Groups[2].Value, out sec);
                    if (mt.Groups[3].Success)
                    {
                        string msStr = mt.Groups[3].Value;
                        double rawMs = 0;
                        double.TryParse(msStr, NumberStyles.Any, CultureInfo.InvariantCulture, out rawMs);
                        if (msStr.Length == 1) frac = rawMs / 10.0;
                        else if (msStr.Length == 2) frac = rawMs / 100.0;
                        else frac = rawMs / 1000.0;
                    }
                    LyricLine ll = new LyricLine();
                    ll.TimeSec = min * 60.0 + sec + frac;
                    ll.Text = textOnly;
                    list.Add(ll);
                }
            }

            list.Sort(delegate(LyricLine a, LyricLine b)
            {
                return a.TimeSec.CompareTo(b.TimeSec);
            });
            return list;
        }

        public static string ResolveLyricAt(List<LyricLine> lines, double posSec)
        {
            if (lines == null || lines.Count == 0) return "";
            string best = "";
            for (int i = 0; i < lines.Count; i++)
            {
                if (lines[i].TimeSec <= posSec + 0.35)
                {
                    best = lines[i].Text;
                }
                else
                {
                    break;
                }
            }
            if (string.IsNullOrEmpty(best) && lines.Count > 0)
            {
                best = lines[0].Text;
            }
            return best;
        }

        private void PollLoop()
        {
            GlobalSystemMediaTransportControlsSessionManager manager = null;
            while (!_disposed)
            {
                try
                {
                    if (manager == null)
                    {
                        manager = AwaitWinRt(GlobalSystemMediaTransportControlsSessionManager.RequestAsync(), 1500);
                    }

                    bool gotSmtc = false;
                    if (manager != null)
                    {
                        GlobalSystemMediaTransportControlsSession session = manager.GetCurrentSession();
                        if (session != null)
                        {
                            gotSmtc = UpdateFromSmtcSession(session);
                        }
                    }

                    if (!gotSmtc)
                    {
                        if (!TryUpdateFromPlayerWindow())
                        {
                            lock (_stateLock)
                            {
                                _latestState.HasTrack = false;
                                _latestState.IsPlaying = false;
                                _latestState.Title = "";
                                _latestState.Artist = "";
                                _latestState.DisplayLine = "等待音乐律动";
                                _latestState.SubLine = "无播放 · 点击选择音乐软件";
                                _latestState.HasSyncedLyrics = false;
                                _activeTrackKey = "";
                            }
                        }
                    }
                }
                catch
                {
                    manager = null;
                }

                for (int s = 0; s < 7; s++)
                {
                    if (_disposed) break;
                    Thread.Sleep(100);
                }
            }
        }

        private bool UpdateFromSmtcSession(GlobalSystemMediaTransportControlsSession session)
        {
            GlobalSystemMediaTransportControlsSessionMediaProperties props = AwaitWinRt(session.TryGetMediaPropertiesAsync(), 1200);
            if (props == null) return false;

            string title = (props.Title ?? "").Trim();
            string artist = (props.Artist ?? "").Trim();
            if (string.IsNullOrEmpty(title)) return false;

            GlobalSystemMediaTransportControlsSessionPlaybackInfo pb = session.GetPlaybackInfo();
            bool isPlaying = (pb != null && pb.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing);

            double posSec = 0;
            try
            {
                GlobalSystemMediaTransportControlsSessionTimelineProperties tl = session.GetTimelineProperties();
                if (tl != null)
                {
                    posSec = tl.Position.TotalSeconds;
                    if (isPlaying && tl.LastUpdatedTime.Year > 2000)
                    {
                        double delta = (DateTimeOffset.UtcNow - tl.LastUpdatedTime).TotalSeconds;
                        if (delta > 0 && delta < 3600)
                        {
                            posSec += delta;
                        }
                    }
                }
            }
            catch { }

            CommitTrackSnapshot(title, artist, isPlaying, posSec);
            return true;
        }

        private bool TryUpdateFromPlayerWindow()
        {
            string[] procNames = new string[] { "cloudmusic", "QQMusic", "Spotify", "KuGou", "foobar2000" };
            for (int i = 0; i < procNames.Length; i++)
            {
                try
                {
                    Process[] ps = Process.GetProcessesByName(procNames[i]);
                    for (int j = 0; j < ps.Length; j++)
                    {
                        string winTitle = "";
                        try { winTitle = ps[j].MainWindowTitle ?? ""; } catch { }
                        try { ps[j].Dispose(); } catch { }

                        winTitle = winTitle.Trim();
                        if (winTitle.Length > 0 && winTitle != "Spotify" && winTitle != "Spotify Free" && winTitle != "网易云音乐" && winTitle != "QQ音乐")
                        {
                            string title = winTitle;
                            string artist = "";
                            int sep = winTitle.IndexOf(" - ");
                            if (sep > 0)
                            {
                                title = winTitle.Substring(0, sep).Trim();
                                artist = winTitle.Substring(sep + 3).Trim();
                            }
                            bool activeAudio = (_peakMeter.GetPeak() > 0.008f);
                            CommitTrackSnapshot(title, artist, activeAudio, _trackPosBaseSec);
                            return true;
                        }
                    }
                }
                catch { }
            }
            return false;
        }

        private void CommitTrackSnapshot(string title, string artist, bool isPlaying, double posSec)
        {
            string trackKey = title + "|" + artist;
            bool needFetch = false;

            lock (_stateLock)
            {
                bool trackChanged = !string.Equals(_activeTrackKey, trackKey, StringComparison.Ordinal);
                _activeTrackKey = trackKey;
                _latestState.Title = title;
                _latestState.Artist = artist;
                _latestState.HasTrack = true;
                _latestState.IsPlaying = isPlaying;

                if (posSec > 0 || trackChanged)
                {
                    _trackPosBaseSec = posSec;
                    _trackPosStampUtc = DateTime.UtcNow;
                }

                _latestState.DisplayLine = title;
                _latestState.SubLine = string.IsNullOrEmpty(artist) ? title : (artist + " · " + title);

                List<LyricLine> cached;
                if (_lrcCache.TryGetValue(trackKey, out cached) && cached != null && cached.Count > 0)
                {
                    _latestState.HasSyncedLyrics = true;
                }
                else
                {
                    _latestState.HasSyncedLyrics = false;
                    if (!_lrcInFlight.Contains(trackKey))
                    {
                        _lrcInFlight.Add(trackKey);
                        needFetch = true;
                    }
                }
            }

            if (needFetch)
            {
                Thread t = new Thread(new ThreadStart(delegate
                {
                    FetchLyricsWorker(trackKey, title, artist);
                }));
                t.IsBackground = true;
                t.Start();
            }
        }

        private void FetchLyricsWorker(string trackKey, string title, string artist)
        {
            List<LyricLine> parsed = new List<LyricLine>();
            try
            {
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | SecurityProtocolType.Tls11 | SecurityProtocolType.Tls;
                string url = "https://lrclib.net/api/get?track_name=" + Uri.EscapeDataString(title ?? "");
                if (!string.IsNullOrEmpty(artist))
                {
                    url += "&artist_name=" + Uri.EscapeDataString(artist);
                }

                using (HttpClient client = new HttpClient())
                {
                    client.Timeout = TimeSpan.FromMilliseconds(3500);
                    client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "GezhiAuraBarStudio/1.1.0");
                    string json = client.GetStringAsync(url).GetAwaiter().GetResult();
                    if (!string.IsNullOrEmpty(json))
                    {
                        JavaScriptSerializer ser = new JavaScriptSerializer();
                        Dictionary<string, object> dict = ser.Deserialize<Dictionary<string, object>>(json);
                        if (dict != null && dict.ContainsKey("syncedLyrics"))
                        {
                            string lrc = dict["syncedLyrics"] as string;
                            if (!string.IsNullOrEmpty(lrc))
                            {
                                parsed = ParseLrc(lrc);
                            }
                        }
                    }
                }
            }
            catch { }

            lock (_stateLock)
            {
                _lrcCache[trackKey] = parsed;
                _lrcInFlight.Remove(trackKey);
            }
        }

        private static T AwaitWinRt<T>(IAsyncOperation<T> op, int timeoutMs) where T : class
        {
            if (op == null) return null;
            using (ManualResetEventSlim done = new ManualResetEventSlim(false))
            {
                op.Completed = delegate(IAsyncOperation<T> asyncInfo, AsyncStatus status)
                {
                    try { done.Set(); } catch { }
                };
                if (op.Status != AsyncStatus.Started)
                {
                    done.Set();
                }
                if (!done.Wait(timeoutMs)) return null;
                if (op.Status == AsyncStatus.Completed)
                {
                    return op.GetResults();
                }
                return null;
            }
        }

        public void Dispose()
        {
            _disposed = true;
            _peakMeter.Dispose();
        }

        private class MusicSignature
        {
            public string ExeName;
            public string DisplayName;
            public string SubDirHint;

            public MusicSignature(string exe, string name, string subDir)
            {
                ExeName = exe;
                DisplayName = name;
                SubDirHint = subDir;
            }
        }

        private static readonly MusicSignature[] KnownPlayers = new MusicSignature[]
        {
            new MusicSignature("QQMusic.exe", "QQ 音乐", "Tencent\\QQMusic"),
            new MusicSignature("cloudmusic.exe", "网易云音乐", "Netease\\CloudMusic"),
            new MusicSignature("cloudmusic.exe", "网易云音乐", "CloudMusic"),
            new MusicSignature("KuGou.exe", "酷狗音乐", "KuGou\\KGMusic"),
            new MusicSignature("kwmusic.exe", "酷我音乐", "kwmusic"),
            new MusicSignature("SodaMusic.exe", "汽水音乐", "SodaMusic"),
            new MusicSignature("Spotify.exe", "Spotify", "Spotify"),
            new MusicSignature("lx-music-desktop.exe", "洛雪音乐 (LX Music)", "lx-music-desktop"),
            new MusicSignature("Listen1.exe", "Listen 1", "Listen1"),
            new MusicSignature("foobar2000.exe", "foobar2000", "foobar2000"),
            new MusicSignature("MusicBee.exe", "MusicBee", "MusicBee"),
            new MusicSignature("AIMP.exe", "AIMP", "AIMP"),
            new MusicSignature("MiguMusic.exe", "咪咕音乐", "MiguMusic"),
            new MusicSignature("PotPlayerMini64.exe", "PotPlayer", "DAUM\\PotPlayer"),
            new MusicSignature("PotPlayerMini.exe", "PotPlayer", "DAUM\\PotPlayer")
        };

        public static List<InstalledMusicApp> DiscoverInstalledMusicApps()
        {
            List<InstalledMusicApp> results = new List<InstalledMusicApp>();
            HashSet<string> seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // 1. Running known music processes
            for (int i = 0; i < KnownPlayers.Length; i++)
            {
                string procName = System.IO.Path.GetFileNameWithoutExtension(KnownPlayers[i].ExeName);
                try
                {
                    Process[] ps = Process.GetProcessesByName(procName);
                    for (int j = 0; j < ps.Length; j++)
                    {
                        try
                        {
                            string full = ps[j].MainModule != null ? ps[j].MainModule.FileName : "";
                            if (!string.IsNullOrEmpty(full) && File.Exists(full))
                            {
                                AddDiscoveredApp(results, seenPaths, KnownPlayers[i].DisplayName, full, "", "正在后台运行 · " + System.IO.Path.GetDirectoryName(full));
                            }
                        }
                        catch { }
                        finally { try { ps[j].Dispose(); } catch { } }
                    }
                }
                catch { }
            }

            // 2. Registry Uninstall + App Paths
            ScanRegistryAppPaths(Registry.CurrentUser, results, seenPaths);
            ScanRegistryAppPaths(Registry.LocalMachine, results, seenPaths);
            ScanRegistryUninstall(Registry.CurrentUser, "Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall", results, seenPaths);
            ScanRegistryUninstall(Registry.LocalMachine, "Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall", results, seenPaths);
            ScanRegistryUninstall(Registry.LocalMachine, "Software\\WOW6432Node\\Microsoft\\Windows\\CurrentVersion\\Uninstall", results, seenPaths);

            // 3. Common installation directories across fixed drives (C:, D:, E:)
            List<string> roots = new List<string>();
            string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string roamApp = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            if (!string.IsNullOrEmpty(localApp)) roots.Add(localApp);
            if (!string.IsNullOrEmpty(roamApp)) roots.Add(roamApp);
            try
            {
                DriveInfo[] drives = DriveInfo.GetDrives();
                for (int d = 0; d < drives.Length; d++)
                {
                    if (drives[d].DriveType == DriveType.Fixed && drives[d].IsReady)
                    {
                        string r = drives[d].RootDirectory.FullName;
                        roots.Add(System.IO.Path.Combine(r, "Program Files"));
                        roots.Add(System.IO.Path.Combine(r, "Program Files (x86)"));
                        roots.Add(System.IO.Path.Combine(r, "Programs"));
                    }
                }
            }
            catch { }

            for (int r = 0; r < roots.Count; r++)
            {
                string rootDir = roots[r];
                if (string.IsNullOrEmpty(rootDir) || !Directory.Exists(rootDir)) continue;
                for (int k = 0; k < KnownPlayers.Length; k++)
                {
                    try
                    {
                        string candidate = System.IO.Path.Combine(System.IO.Path.Combine(rootDir, KnownPlayers[k].SubDirHint), KnownPlayers[k].ExeName);
                        if (File.Exists(candidate))
                        {
                            AddDiscoveredApp(results, seenPaths, KnownPlayers[k].DisplayName, candidate, "", candidate);
                        }
                    }
                    catch { }
                }
            }

            // 4. Start Menu & Desktop music shortcuts
            ScanShortcutsForMusic(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu), results, seenPaths);
            ScanShortcutsForMusic(Environment.GetFolderPath(Environment.SpecialFolder.StartMenu), results, seenPaths);
            ScanShortcutsForMusic(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), results, seenPaths);

            // 5. Built-in Windows Media Player fallback
            InstalledMusicApp builtIn = new InstalledMusicApp();
            builtIn.Name = "Windows 媒体播放器";
            builtIn.ExecutablePath = "mswindowsmusic:";
            builtIn.Arguments = "";
            builtIn.SourceHint = "Windows 11 系统自带播放器";
            results.Add(builtIn);

            return results;
        }

        private static void AddDiscoveredApp(List<InstalledMusicApp> list, HashSet<string> seen, string name, string exePath, string args, string hint)
        {
            if (string.IsNullOrEmpty(exePath)) return;
            string cleanPath = exePath.Trim().Trim('"');
            if (!seen.Add(cleanPath)) return;
            InstalledMusicApp app = new InstalledMusicApp();
            app.Name = string.IsNullOrEmpty(name) ? System.IO.Path.GetFileNameWithoutExtension(cleanPath) : name;
            app.ExecutablePath = cleanPath;
            app.Arguments = args ?? "";
            app.SourceHint = string.IsNullOrEmpty(hint) ? cleanPath : hint;
            list.Add(app);
        }

        private static void ScanRegistryAppPaths(RegistryKey hive, List<InstalledMusicApp> list, HashSet<string> seen)
        {
            try
            {
                using (RegistryKey baseKey = hive.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\App Paths"))
                {
                    if (baseKey == null) return;
                    for (int i = 0; i < KnownPlayers.Length; i++)
                    {
                        try
                        {
                            using (RegistryKey sub = baseKey.OpenSubKey(KnownPlayers[i].ExeName))
                            {
                                if (sub == null) continue;
                                string val = sub.GetValue("") as string;
                                if (!string.IsNullOrEmpty(val))
                                {
                                    val = val.Trim().Trim('"');
                                    if (File.Exists(val))
                                    {
                                        AddDiscoveredApp(list, seen, KnownPlayers[i].DisplayName, val, "", val);
                                    }
                                }
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
        }

        private static void ScanRegistryUninstall(RegistryKey hive, string subKeyPath, List<InstalledMusicApp> list, HashSet<string> seen)
        {
            try
            {
                using (RegistryKey root = hive.OpenSubKey(subKeyPath))
                {
                    if (root == null) return;
                    string[] subNames = root.GetSubKeyNames();
                    for (int i = 0; i < subNames.Length; i++)
                    {
                        try
                        {
                            using (RegistryKey sk = root.OpenSubKey(subNames[i]))
                            {
                                if (sk == null) continue;
                                string disp = (sk.GetValue("DisplayName") as string) ?? "";
                                string icon = (sk.GetValue("DisplayIcon") as string) ?? "";
                                string loc = (sk.GetValue("InstallLocation") as string) ?? "";

                                // Match against known players by icon exe or install location
                                string iconExe = CleanExePathFromIcon(icon);
                                if (!string.IsNullOrEmpty(iconExe) && File.Exists(iconExe))
                                {
                                    string file = System.IO.Path.GetFileName(iconExe);
                                    for (int k = 0; k < KnownPlayers.Length; k++)
                                    {
                                        if (string.Equals(file, KnownPlayers[k].ExeName, StringComparison.OrdinalIgnoreCase))
                                        {
                                            AddDiscoveredApp(list, seen, KnownPlayers[k].DisplayName, iconExe, "", iconExe);
                                        }
                                    }
                                }
                                if (!string.IsNullOrEmpty(loc) && Directory.Exists(loc))
                                {
                                    for (int k = 0; k < KnownPlayers.Length; k++)
                                    {
                                        string cand = System.IO.Path.Combine(loc, KnownPlayers[k].ExeName);
                                        if (File.Exists(cand))
                                        {
                                            string friendly = string.IsNullOrEmpty(disp) ? KnownPlayers[k].DisplayName : KnownPlayers[k].DisplayName;
                                            AddDiscoveredApp(list, seen, friendly, cand, "", cand);
                                        }
                                    }
                                }
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
        }

        private static string CleanExePathFromIcon(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            string s = raw.Trim();
            int comma = s.LastIndexOf(',');
            if (comma > 0 && s.IndexOf(".exe", StringComparison.OrdinalIgnoreCase) < comma)
            {
                s = s.Substring(0, comma).Trim();
            }
            return s.Trim('"');
        }

        private static void ScanShortcutsForMusic(string folder, List<InstalledMusicApp> list, HashSet<string> seen)
        {
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return;
            string[] keywords = new string[] {
                "music", "音乐", "spotify", "kugou", "kuwo", "netease", "网易", "qqmusic", "qq音乐",
                "汽水", "foobar", "aimp", "listen", "lx-music", "洛雪", "potplayer", "migu"
            };
            try
            {
                string[] lnks = Directory.GetFiles(folder, "*.lnk", SearchOption.AllDirectories);
                if (lnks == null || lnks.Length == 0) return;
                Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                if (shellType == null) return;
                object shell = Activator.CreateInstance(shellType);

                for (int i = 0; i < lnks.Length; i++)
                {
                    string lnkName = System.IO.Path.GetFileNameWithoutExtension(lnks[i]);
                    if (string.IsNullOrEmpty(lnkName)) continue;
                    string lower = lnkName.ToLowerInvariant();
                    if (lower.Contains("uninstall") || lower.Contains("卸载") || lower.Contains("updater")) continue;

                    bool matchedKw = false;
                    for (int k = 0; k < keywords.Length; k++)
                    {
                        if (lower.Contains(keywords[k])) { matchedKw = true; break; }
                    }
                    if (!matchedKw) continue;

                    try
                    {
                        object sc = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnks[i] });
                        string target = (sc.GetType().InvokeMember("TargetPath", BindingFlags.GetProperty, null, sc, null) as string) ?? "";
                        if (!string.IsNullOrEmpty(target) && File.Exists(target) && target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                        {
                            string fn = System.IO.Path.GetFileName(target);
                            if (fn.ToLowerInvariant().Contains("uninst")) continue;
                            AddDiscoveredApp(list, seen, lnkName, target, "", "快捷方式 · " + target);
                        }
                    }
                    catch { }
                }
            }
            catch { }
        }

        public static bool LaunchMusicApp(string targetPath, string args)
        {
            if (string.IsNullOrEmpty(targetPath)) return false;
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = targetPath;
                psi.Arguments = args ?? "";
                psi.UseShellExecute = true;
                Process.Start(psi);
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
