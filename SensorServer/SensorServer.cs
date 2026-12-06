using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using LibreHardwareMonitor.Hardware;
using Microsoft.Win32;
using Windows.Foundation;
using Windows.Media.Control;
using Windows.Storage.Streams;

internal static class SensorServer
{
    private static Computer _computer;
    private static readonly object Sync = new object();
    private static string _json = "{\"time\":\"--\",\"hardware\":[],\"sys\":{}}";
    private static int _port = 8090;
    private static readonly Dictionary<int, TimeSpan> PrevCpu = new Dictionary<int, TimeSpan>();
    private static DateTime _prevSampleUtc = DateTime.UtcNow;
    private static Dictionary<string, object> _cachedSys = new Dictionary<string, object>();
    private static int _tickCount = 0;

    private static void Main(string[] args)
    {
        if (args.Length > 0) int.TryParse(args[0], out _port);
        string dir = AppDomain.CurrentDomain.BaseDirectory;
        Actions.Load(dir);

        _computer = new Computer
        {
            IsCpuEnabled = true,
            IsGpuEnabled = true,
            IsMemoryEnabled = true,
            IsMotherboardEnabled = true,
            IsStorageEnabled = true,
            IsNetworkEnabled = true,
            IsPsuEnabled = true,
            IsBatteryEnabled = true,
            IsControllerEnabled = true
        };
        _computer.Open();

        FpsTracker.Start(dir);
        PhoneBattery.Start();
        PhonePower.Init();
        ScreenRecorder.Init(dir);
        AppDomain.CurrentDomain.ProcessExit += delegate
        {
            FpsTracker.Stop();
            ScreenRecorder.Stop();
        };

        var t = new Thread(UpdateLoop) { IsBackground = true, Name = "sensors" };
        t.Start();

        var listener = new TcpListener(IPAddress.Loopback, _port);
        listener.Server.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
        for (int attempt = 0; attempt < 10; attempt++)
        {
            try { listener.Start(); break; }
            catch (SocketException) { if (attempt == 9) throw; Thread.Sleep(500); }
        }
        Console.WriteLine("SensorServer on http://127.0.0.1:" + _port);
        while (true)
        {
            TcpClient client = listener.AcceptTcpClient();
            ThreadPool.QueueUserWorkItem(Handle, client);
        }
    }

    private static void UpdateLoop()
    {
        var ser = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        while (true)
        {
            try
            {
                var hwList = new List<object>();
                foreach (IHardware hw in _computer.Hardware)
                {
                    AddHardware(hw, hwList);
                }

                if (_tickCount % 2 == 0)
                {
                    _cachedSys = CollectSystemInfo();
                }
                else
                {
                    UpdateLiveFields(_cachedSys);
                }
                _tickCount++;

                var payload = new Dictionary<string, object>
                {
                    { "time", DateTime.Now.ToString("HH:mm:ss") },
                    { "hardware", hwList },
                    { "sys", _cachedSys }
                };
                string text = ser.Serialize(payload);
                lock (Sync) _json = text;
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex.Message);
            }
            Thread.Sleep(1000);
        }
    }

    private static void UpdateLiveFields(Dictionary<string, object> sys)
    {
        if (sys == null) return;
        int vol;
        bool muted;
        if (Audio.GetVolume(out vol, out muted))
        {
            sys["vol"] = vol;
            sys["muted"] = muted;
        }
        bool micMuted;
        if (Audio.GetMicMute(out micMuted))
        {
            sys["micMuted"] = micMuted;
        }
        sys["sessions"] = Audio.GetSessions();
        sys["media"] = MediaBridge.Snapshot();
        sys["yt"] = YtBridge.Snapshot();
        sys["fps"] = FpsTracker.Snapshot();
        sys["phone"] = PhoneBattery.Snapshot();
        sys["rec"] = ScreenRecorder.Status();
    }

    private static Dictionary<string, object> CollectSystemInfo()
    {
        var sys = new Dictionary<string, object>();
        sys["host"] = Environment.MachineName;
        sys["uptimeSec"] = (long)(Native.GetTickCount64() / 1000UL);
        sys["cores"] = Environment.ProcessorCount;
        sys["fps"] = FpsTracker.Snapshot();
        sys["media"] = MediaBridge.Snapshot();
        sys["yt"] = YtBridge.Snapshot();
        sys["sessions"] = Audio.GetSessions();
        sys["phone"] = PhoneBattery.Snapshot();
        sys["screens"] = ScreenRecorder.ListScreens();
        sys["rec"] = ScreenRecorder.Status();

        int vol;
        bool muted;
        if (Audio.GetVolume(out vol, out muted))
        {
            sys["vol"] = vol;
            sys["muted"] = muted;
        }
        else
        {
            sys["vol"] = -1;
            sys["muted"] = false;
        }

        bool micMuted;
        if (Audio.GetMicMute(out micMuted))
        {
            sys["micMuted"] = micMuted;
        }

        DateTime now = DateTime.UtcNow;
        double elapsedMs = Math.Max(200.0, (now - _prevSampleUtc).TotalMilliseconds);
        _prevSampleUtc = now;

        var rows = new List<ProcRow>();
        var seen = new HashSet<int>();
        Process[] procs = Process.GetProcesses();
        sys["procCount"] = procs.Length;

        foreach (Process p in procs)
        {
            try
            {
                int pid = p.Id;
                if (pid == 0) continue;
                seen.Add(pid);
                TimeSpan total = p.TotalProcessorTime;
                double cpuPct = 0.0;
                TimeSpan prev;
                if (PrevCpu.TryGetValue(pid, out prev))
                {
                    double deltaMs = (total - prev).TotalMilliseconds;
                    if (deltaMs > 0)
                    {
                        cpuPct = (deltaMs / (elapsedMs * Environment.ProcessorCount)) * 100.0;
                        if (cpuPct > 100.0) cpuPct = 100.0;
                    }
                }
                PrevCpu[pid] = total;
                double memMb = p.WorkingSet64 / (1024.0 * 1024.0);
                rows.Add(new ProcRow
                {
                    Name = p.ProcessName,
                    Pid = pid,
                    Cpu = Math.Round(cpuPct, 1),
                    MemMb = Math.Round(memMb, 0)
                });
            }
            catch { }
            finally
            {
                try { p.Dispose(); } catch { }
            }
        }

        var stale = new List<int>();
        foreach (int k in PrevCpu.Keys)
        {
            if (!seen.Contains(k)) stale.Add(k);
        }
        foreach (int k in stale) PrevCpu.Remove(k);

        var byCpu = new List<ProcRow>(rows);
        byCpu.Sort((a, b) => b.Cpu.CompareTo(a.Cpu));

        var byMem = new List<ProcRow>(rows);
        byMem.Sort((a, b) => b.MemMb.CompareTo(a.MemMb));

        sys["topCpu"] = ToProcList(byCpu, 8);
        sys["topMem"] = ToProcList(byMem, 8);
        return sys;
    }

    private static List<object> ToProcList(List<ProcRow> src, int max)
    {
        var list = new List<object>();
        int count = Math.Min(max, src.Count);
        for (int i = 0; i < count; i++)
        {
            ProcRow r = src[i];
            list.Add(new Dictionary<string, object>
            {
                { "name", r.Name },
                { "pid", r.Pid },
                { "cpu", r.Cpu },
                { "mem", r.MemMb }
            });
        }
        return list;
    }

    private sealed class ProcRow
    {
        public string Name;
        public int Pid;
        public double Cpu;
        public double MemMb;
    }

    private static void AddHardware(IHardware hw, List<object> list)
    {
        hw.Update();
        var sensors = new List<object>();
        foreach (ISensor s in hw.Sensors)
        {
            sensors.Add(new Dictionary<string, object>
            {
                { "name", s.Name },
                { "type", s.SensorType.ToString() },
                { "value", Clean(s.Value) },
                { "min", Clean(s.Min) },
                { "max", Clean(s.Max) }
            });
        }
        list.Add(new Dictionary<string, object>
        {
            { "name", hw.Name },
            { "type", hw.HardwareType.ToString() },
            { "sensors", sensors }
        });
        foreach (IHardware sub in hw.SubHardware)
        {
            AddHardware(sub, list);
        }
    }

    private static string ReadPage(string name, string fallback)
    {
        try
        {
            string p = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, name);
            if (File.Exists(p)) return File.ReadAllText(p, Encoding.UTF8);
        }
        catch { }
        return fallback;
    }

    private static object Clean(float? v)
    {
        if (!v.HasValue) return null;
        float f = v.Value;
        if (float.IsNaN(f) || float.IsInfinity(f)) return null;
        return Math.Round(f, 2);
    }

    private static void Handle(object state)
    {
        var client = (TcpClient)state;
        try
        {
            using (client)
            using (NetworkStream stream = client.GetStream())
            {
                var reader = new StreamReader(stream, Encoding.UTF8, false, 1024, true);
                string request = reader.ReadLine();
                if (string.IsNullOrEmpty(request)) return;
                string[] parts = request.Split(' ');
                string method = parts.Length > 0 ? parts[0] : "GET";
                string path = parts.Length > 1 ? parts[1] : "/";
                int qIdx = path.IndexOf('?');
                if (qIdx >= 0) path = path.Substring(0, qIdx);

                int contentLength = 0;
                string line;
                while (!string.IsNullOrEmpty(line = reader.ReadLine()))
                {
                    if (line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
                    {
                        int.TryParse(line.Substring(15).Trim(), out contentLength);
                    }
                }
                if (method == "OPTIONS")
                {
                    WriteBytes(stream, "204 No Content", "text/plain", new byte[0]);
                    return;
                }
                string body = "";
                if (contentLength > 0)
                {
                    var buf = new char[contentLength];
                    int read = 0;
                    while (read < contentLength)
                    {
                        int n = reader.Read(buf, read, contentLength - read);
                        if (n <= 0) break;
                        read += n;
                    }
                    body = new string(buf, 0, read);
                }

                if (path == "/api/cover")
                {
                    byte[] coverBytes;
                    string coverType;
                    if (MediaBridge.GetCover(out coverBytes, out coverType) && coverBytes != null && coverBytes.Length > 0)
                    {
                        WriteBytes(stream, "200 OK", coverType, coverBytes);
                    }
                    else
                    {
                        WriteBytes(stream, "404 Not Found", "text/plain", new byte[0]);
                    }
                    return;
                }

                string status = "200 OK";
                string responseBody;
                string contentType;

                if (path == "/api/yt")
                {
                    responseBody = YtBridge.HandlePost(body);
                    contentType = "application/json; charset=utf-8";
                }
                else if (path == "/api/actions")
                {
                    Actions.ReloadIfChanged(AppDomain.CurrentDomain.BaseDirectory);
                    responseBody = Actions.Json;
                    contentType = "application/json; charset=utf-8";
                }
                else if (path == "/api/action")
                {
                    responseBody = Actions.Execute(body);
                    contentType = "application/json; charset=utf-8";
                }
                else if (path == "/data.json")
                {
                    lock (Sync) responseBody = _json;
                    contentType = "application/json; charset=utf-8";
                }
                else if (path == "/manifest.json")
                {
                    responseBody = ReadPage("manifest.json", "{}");
                    contentType = "application/manifest+json; charset=utf-8";
                }
                else if (path == "/sw.js")
                {
                    responseBody = ReadPage("sw.js", "self.addEventListener('fetch',function(){});");
                    contentType = "application/javascript; charset=utf-8";
                }
                else if (path == "/icon.svg")
                {
                    responseBody = ReadPage("icon.svg", "<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 64 64'></svg>");
                    contentType = "image/svg+xml; charset=utf-8";
                }
                else if (path == "/macro" || path == "/macro.html")
                {
                    responseBody = ReadPage("macro.html", "<h1>macro.html not found</h1>");
                    contentType = "text/html; charset=utf-8";
                }
                else if (path == "/favicon.ico")
                {
                    responseBody = "";
                    contentType = "image/x-icon";
                }
                else if (path == "/" || path == "/index.html")
                {
                    responseBody = ReadPage("index.html", "<h1>index.html not found</h1>");
                    contentType = "text/html; charset=utf-8";
                }
                else
                {
                    status = "404 Not Found";
                    responseBody = "Not found";
                    contentType = "text/plain; charset=utf-8";
                }

                WriteBytes(stream, status, contentType, Encoding.UTF8.GetBytes(responseBody));
            }
        }
        catch { }
    }

    private static void WriteBytes(NetworkStream stream, string status, string contentType, byte[] bytes)
    {
        string header = "HTTP/1.1 " + status + "\r\nContent-Type: " + contentType +
                        "\r\nContent-Length: " + bytes.Length +
                        "\r\nAccess-Control-Allow-Origin: *\r\nAccess-Control-Allow-Methods: GET, POST, OPTIONS\r\nAccess-Control-Allow-Headers: Content-Type" +
                        "\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n";
        byte[] hb = Encoding.ASCII.GetBytes(header);
        stream.Write(hb, 0, hb.Length);
        if (bytes.Length > 0) stream.Write(bytes, 0, bytes.Length);
    }
}

internal static class MediaBridge
{
    private static readonly object Sync = new object();
    private static GlobalSystemMediaTransportControlsSessionManager _mgr;
    private static string _lastCoverKey = "";
    private static int _coverRetries = 0;
    private static byte[] _coverBytes = null;
    private static string _coverType = "image/png";
    private static int _coverVer = 0;
    private static string _coverSig = "";

    private static R Wait<R>(IAsyncOperation<R> op, int ms)
    {
        var ev = new ManualResetEventSlim(false);
        op.Completed = delegate { ev.Set(); };
        if (!ev.Wait(ms)) return default(R);
        return op.GetResults();
    }

    private static R WaitProg<R, P>(IAsyncOperationWithProgress<R, P> op, int ms)
    {
        var ev = new ManualResetEventSlim(false);
        op.Completed = delegate { ev.Set(); };
        if (!ev.Wait(ms)) return default(R);
        return op.GetResults();
    }

    private static GlobalSystemMediaTransportControlsSession GetSession()
    {
        try
        {
            if (_mgr == null)
            {
                _mgr = Wait(GlobalSystemMediaTransportControlsSessionManager.RequestAsync(), 1500);
            }
            if (_mgr == null) return null;
            var cur = _mgr.GetCurrentSession();
            if (cur != null) return cur;
            var list = _mgr.GetSessions();
            return (list != null && list.Count > 0) ? list[0] : null;
        }
        catch
        {
            _mgr = null;
            return null;
        }
    }

    private static string PrettyApp(string raw)
    {
        if (string.IsNullOrEmpty(raw)) return "MEDIA";
        string s = raw;
        int bang = s.IndexOf('!');
        if (bang > 0) s = s.Substring(0, bang);
        if (s.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) s = s.Substring(0, s.Length - 4);
        int dot = s.LastIndexOf('.');
        if (dot >= 0 && dot + 1 < s.Length) s = s.Substring(dot + 1);
        int und = s.IndexOf('_');
        if (und > 0) s = s.Substring(0, und);
        return s.ToUpperInvariant();
    }

    private static string ByteSig(byte[] b)
    {
        if (b == null || b.Length == 0) return "";
        int n = b.Length;
        int a = b[0], mid = b[n / 2], z = b[n - 1];
        int sum = 0;
        int step = Math.Max(1, n / 64);
        for (int i = 0; i < n; i += step) sum = (sum * 31) ^ b[i];
        return n + ":" + a + ":" + mid + ":" + z + ":" + sum;
    }

    public static Dictionary<string, object> Snapshot()
    {
        var res = new Dictionary<string, object>
        {
            { "active", false },
            { "app", "" },
            { "title", "" },
            { "artist", "" },
            { "album", "" },
            { "status", "Stopped" },
            { "posSec", 0 },
            { "endSec", 0 },
            { "seekable", false },
            { "hasCover", false },
            { "coverVer", _coverVer }
        };
        try
        {
            var s = GetSession();
            if (s == null)
            {
                lock (Sync) { _coverBytes = null; _lastCoverKey = ""; _coverSig = ""; }
                return res;
            }
            var props = Wait(s.TryGetMediaPropertiesAsync(), 800);
            if (props == null) return res;

            string title = props.Title ?? "";
            string artist = props.Artist ?? "";
            string album = props.AlbumTitle ?? "";
            string app = PrettyApp(s.SourceAppUserModelId ?? "");
            var pb = s.GetPlaybackInfo();
            var tl = s.GetTimelineProperties();

            string status = pb != null ? pb.PlaybackStatus.ToString() : "Stopped";
            bool seekable = pb != null && pb.Controls != null && pb.Controls.IsPlaybackPositionEnabled;

            double startSec = tl != null ? tl.StartTime.TotalSeconds : 0;
            double endSec = tl != null ? Math.Max(0, (tl.EndTime - tl.StartTime).TotalSeconds) : 0;
            double posSec = tl != null ? Math.Max(0, (tl.Position - tl.StartTime).TotalSeconds) : 0;
            if (status == "Playing" && tl != null && tl.LastUpdatedTime > DateTimeOffset.MinValue)
            {
                double elapsed = (DateTimeOffset.UtcNow - tl.LastUpdatedTime).TotalSeconds;
                if (elapsed > 0 && elapsed < 43200) posSec += elapsed;
            }
            if (endSec > 0 && posSec > endSec) posSec = endSec;

            string key = app + "|" + title + "|" + artist;
            if (key != _lastCoverKey)
            {
                _lastCoverKey = key;
                _coverRetries = 5;
            }

            // Re-check cover when track changed, during the 5s window after track change (async thumbnail updates!), or if missing
            if (_coverRetries > 0 || _coverBytes == null)
            {
                if (_coverRetries > 0) _coverRetries--;
                try
                {
                    if (props.Thumbnail != null)
                    {
                        using (var st = Wait(props.Thumbnail.OpenReadAsync(), 900))
                        {
                            if (st != null && st.Size > 0 && st.Size < 6 * 1024 * 1024)
                            {
                                uint sz = (uint)st.Size;
                                var buf = new Windows.Storage.Streams.Buffer(sz);
                                WaitProg(st.ReadAsync(buf, sz, InputStreamOptions.None), 900);
                                byte[] bytes = new byte[sz];
                                using (var dr = DataReader.FromBuffer(buf)) { dr.ReadBytes(bytes); }
                                string sig = ByteSig(bytes);
                                string ctype = !string.IsNullOrEmpty(st.ContentType) ? st.ContentType : "image/png";
                                lock (Sync)
                                {
                                    if (sig != _coverSig)
                                    {
                                        _coverBytes = bytes;
                                        _coverType = ctype;
                                        _coverSig = sig;
                                        _coverVer++;
                                    }
                                }
                            }
                        }
                    }
                    else if (_coverRetries == 4)
                    {
                        // Track just changed and new thumbnail is null: clear stale cover
                        lock (Sync)
                        {
                            if (_coverBytes != null)
                            {
                                _coverBytes = null;
                                _coverSig = "";
                                _coverVer++;
                            }
                        }
                    }
                }
                catch { }
            }

            bool hasCover;
            int ver;
            lock (Sync)
            {
                hasCover = _coverBytes != null && _coverBytes.Length > 0;
                ver = _coverVer;
            }

            res["active"] = !string.IsNullOrEmpty(title) || !string.IsNullOrEmpty(artist);
            res["app"] = app;
            res["title"] = title;
            res["artist"] = artist;
            res["album"] = album;
            res["status"] = status;
            res["posSec"] = Math.Round(posSec, 1);
            res["endSec"] = Math.Round(endSec, 1);
            res["seekable"] = seekable;
            res["hasCover"] = hasCover;
            res["coverVer"] = ver;
        }
        catch { }
        return res;
    }

    public static bool GetCover(out byte[] bytes, out string contentType)
    {
        lock (Sync)
        {
            bytes = _coverBytes;
            contentType = _coverType;
            return bytes != null && bytes.Length > 0;
        }
    }

    public static bool Control(string cmd, double seekSec)
    {
        try
        {
            var s = GetSession();
            if (s == null) return false;
            switch (cmd)
            {
                case "toggle": return Wait(s.TryTogglePlayPauseAsync(), 1000);
                case "next": return Wait(s.TrySkipNextAsync(), 1000);
                case "prev": return Wait(s.TrySkipPreviousAsync(), 1000);
                case "seek":
                    var tl = s.GetTimelineProperties();
                    long baseTicks = tl != null ? tl.StartTime.Ticks : 0;
                    long targetTicks = baseTicks + (long)(Math.Max(0, seekSec) * TimeSpan.TicksPerSecond);
                    return Wait(s.TryChangePlaybackPositionAsync(targetTicks), 1000);
            }
        }
        catch { }
        return false;
    }
}

internal static class PhonePower
{
    private const string AdbExe = @"E:\Android\platform-tools\adb.exe";

    public static void Init()
    {
        var th = new Thread(delegate()
        {
            try
            {
                SystemEvents.PowerModeChanged += OnPowerModeChanged;
                SystemEvents.SessionEnding += OnSessionEnding;
                WakePhone(false);
                Application.Run();
            }
            catch { }
        });
        th.IsBackground = true;
        th.SetApartmentState(ApartmentState.STA);
        th.Name = "power";
        th.Start();
    }

    private static void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Suspend)
        {
            SleepPhone(true);
        }
        else if (e.Mode == PowerModes.Resume)
        {
            WakePhone(true);
        }
    }

    private static void OnSessionEnding(object sender, SessionEndingEventArgs e)
    {
        SleepPhone(true);
    }

    public static void SleepPhone(bool sync)
    {
        RunAdb("shell input keyevent 223", sync ? 1500 : 0);
    }

    public static void WakePhone(bool openKiosk)
    {
        if (openKiosk)
        {
            RunAdb("shell \"input keyevent 224 && am start -n uk.nktnet.webviewkiosk/.MainActivity\"", 0);
        }
        else
        {
            RunAdb("shell input keyevent 224", 0);
        }
    }

    public static string LaunchApp(string pkg)
    {
        if (string.IsNullOrEmpty(pkg) || !Regex.IsMatch(pkg, @"^[a-zA-Z0-9_.]+$"))
        {
            return "invalid package";
        }
        string outText = RunAdbCapture("shell \"am task lock stop >/dev/null 2>&1; monkey -p " + pkg + " -c android.intent.category.LAUNCHER 1\"", 4000);
        if (outText != null && outText.IndexOf("No activities found", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            return "Приложение " + pkg + " не установлено на телефоне";
        }
        return "";
    }

    private static void RunAdb(string args, int waitMs)
    {
        try
        {
            if (!File.Exists(AdbExe)) return;
            var psi = new ProcessStartInfo(AdbExe, args);
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            var p = Process.Start(psi);
            if (p != null && waitMs > 0)
            {
                p.WaitForExit(waitMs);
            }
        }
        catch { }
    }

    private static string RunAdbCapture(string args, int waitMs)
    {
        try
        {
            if (!File.Exists(AdbExe)) return "adb not found";
            var psi = new ProcessStartInfo(AdbExe, args);
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            using (var p = Process.Start(psi))
            {
                string o = p.StandardOutput.ReadToEnd() + "\n" + p.StandardError.ReadToEnd();
                p.WaitForExit(waitMs);
                return o;
            }
        }
        catch (Exception ex) { return ex.Message; }
    }
}

internal static class YtBridge
{
    private static readonly object Sync = new object();
    private static readonly JavaScriptSerializer Ser = new JavaScriptSerializer();
    private static readonly List<Dictionary<string, object>> CmdQueue = new List<Dictionary<string, object>>();
    private static DateTime _lastSeenUtc = DateTime.MinValue;
    private static string _site = "";
    private static int _vol = 100;
    private static bool _muted = false;
    private static bool _liked = false;
    private static bool _disliked = false;

    public static string HandlePost(string body)
    {
        try
        {
            var d = Ser.Deserialize<Dictionary<string, object>>(body);
            if (d != null)
            {
                lock (Sync)
                {
                    _lastSeenUtc = DateTime.UtcNow;
                    if (d.ContainsKey("site")) _site = Convert.ToString(d["site"]) ?? "";
                    if (d.ContainsKey("vol"))
                    {
                        int v;
                        if (int.TryParse(Convert.ToString(d["vol"]), out v)) _vol = Math.Max(0, Math.Min(100, v));
                    }
                    if (d.ContainsKey("muted")) _muted = Convert.ToBoolean(d["muted"]);
                    if (d.ContainsKey("liked")) _liked = Convert.ToBoolean(d["liked"]);
                    if (d.ContainsKey("disliked")) _disliked = Convert.ToBoolean(d["disliked"]);
                }
            }
        }
        catch { }

        List<Dictionary<string, object>> outCmds;
        lock (Sync)
        {
            outCmds = new List<Dictionary<string, object>>(CmdQueue);
            CmdQueue.Clear();
        }
        return Ser.Serialize(new Dictionary<string, object> { { "ok", true }, { "cmds", outCmds } });
    }

    public static void Queue(string cmd, int value)
    {
        lock (Sync)
        {
            if (cmd == "vol")
            {
                _vol = Math.Max(0, Math.Min(100, value));
                _muted = false;
                CmdQueue.RemoveAll(c => Convert.ToString(c["cmd"]) == "vol");
            }
            else if (cmd == "mute")
            {
                _muted = !_muted;
            }
            else if (cmd == "like")
            {
                _liked = !_liked;
                if (_liked) _disliked = false;
            }
            else if (cmd == "dislike")
            {
                _disliked = !_disliked;
                if (_disliked) _liked = false;
            }
            CmdQueue.Add(new Dictionary<string, object> { { "cmd", cmd }, { "value", value } });
        }
    }

    public static Dictionary<string, object> Snapshot()
    {
        lock (Sync)
        {
            bool conn = (DateTime.UtcNow - _lastSeenUtc).TotalSeconds < 4.0;
            return new Dictionary<string, object>
            {
                { "connected", conn },
                { "site", conn ? _site : "" },
                { "vol", _vol },
                { "muted", _muted },
                { "liked", _liked },
                { "disliked", _disliked }
            };
        }
    }
}

internal static class PhoneBattery
{
    private static readonly object Sync = new object();
    private static int _level = -1;
    private static double _temp = -1;
    private static bool _charging = false;

    public static void Start()
    {
        var th = new Thread(Loop) { IsBackground = true, Name = "phonebat" };
        th.Start();
    }

    private static void Loop()
    {
        string adb = @"E:\Android\platform-tools\adb.exe";
        while (true)
        {
            try
            {
                if (File.Exists(adb))
                {
                    var psi = new ProcessStartInfo(adb, "shell dumpsys battery");
                    psi.UseShellExecute = false;
                    psi.CreateNoWindow = true;
                    psi.RedirectStandardOutput = true;
                    using (var p = Process.Start(psi))
                    {
                        string outText = p.StandardOutput.ReadToEnd();
                        p.WaitForExit(3000);
                        int lvl = -1, tempRaw = -1, status = 0;
                        var m1 = Regex.Match(outText, @"level:\s*(\d+)");
                        if (m1.Success) int.TryParse(m1.Groups[1].Value, out lvl);
                        var m2 = Regex.Match(outText, @"temperature:\s*(\d+)");
                        if (m2.Success) int.TryParse(m2.Groups[1].Value, out tempRaw);
                        var m3 = Regex.Match(outText, @"status:\s*(\d+)");
                        if (m3.Success) int.TryParse(m3.Groups[1].Value, out status);

                        lock (Sync)
                        {
                            _level = lvl;
                            _temp = tempRaw > 0 ? Math.Round(tempRaw / 10.0, 1) : -1;
                            _charging = (status == 2 || status == 5);
                        }
                    }
                }
            }
            catch { }
            Thread.Sleep(15000);
        }
    }

    public static Dictionary<string, object> Snapshot()
    {
        lock (Sync)
        {
            return new Dictionary<string, object>
            {
                { "level", _level },
                { "temp", _temp },
                { "charging", _charging }
            };
        }
    }
}

internal static class ScreenRecorder
{
    private static readonly object Sync = new object();
    private static string _ffmpeg = "";
    private static string _outDir = @"E:\Android\Recordings";
    private static Process _proc = null;
    private static DateTime _startedUtc;
    private static string _targetName = "";
    private static string _lastFile = "";

    public static void Init(string dir)
    {
        try
        {
            string baseDir = Path.GetFullPath(Path.Combine(dir, ".."));
            string ffRoot = Path.Combine(baseDir, "ffmpeg");
            if (Directory.Exists(ffRoot))
            {
                string[] found = Directory.GetFiles(ffRoot, "ffmpeg.exe", SearchOption.AllDirectories);
                if (found.Length > 0) _ffmpeg = found[0];
            }
        }
        catch { }
    }

    public static List<object> ListScreens()
    {
        var list = new List<object>();
        try
        {
            Screen[] screens = Screen.AllScreens;
            for (int i = 0; i < screens.Length; i++)
            {
                Screen s = screens[i];
                list.Add(new Dictionary<string, object>
                {
                    { "idx", i },
                    { "name", s.Primary ? "Главный (" + s.Bounds.Width + "x" + s.Bounds.Height + ")" : "Экран " + (i + 1) + " (" + s.Bounds.Width + "x" + s.Bounds.Height + ")" },
                    { "primary", s.Primary },
                    { "x", s.Bounds.X },
                    { "y", s.Bounds.Y },
                    { "w", s.Bounds.Width },
                    { "h", s.Bounds.Height }
                });
            }
        }
        catch { }
        return list;
    }

    public static Dictionary<string, object> Status()
    {
        lock (Sync)
        {
            bool active = _proc != null && !_proc.HasExited;
            int sec = active ? (int)Math.Max(0, (DateTime.UtcNow - _startedUtc).TotalSeconds) : 0;
            return new Dictionary<string, object>
            {
                { "available", !string.IsNullOrEmpty(_ffmpeg) && File.Exists(_ffmpeg) },
                { "active", active },
                { "sec", sec },
                { "target", active ? _targetName : "" },
                { "file", _lastFile }
            };
        }
    }

    public static string Start(string target)
    {
        if (string.IsNullOrEmpty(_ffmpeg) || !File.Exists(_ffmpeg)) return "ffmpeg not found";
        lock (Sync)
        {
            if (_proc != null && !_proc.HasExited) return "already recording";
            Directory.CreateDirectory(_outDir);

            Rectangle rect = Screen.PrimaryScreen.Bounds;
            string label = "Главный";

            if (target == "all")
            {
                rect = System.Windows.Forms.SystemInformation.VirtualScreen;
                label = "Все экраны";
            }
            else if (target != null && target.StartsWith("screen:"))
            {
                int idx;
                if (int.TryParse(target.Substring(7), out idx))
                {
                    Screen[] all = Screen.AllScreens;
                    if (idx >= 0 && idx < all.Length)
                    {
                        rect = all[idx].Bounds;
                        label = all[idx].Primary ? "Главный" : "Экран " + (idx + 1);
                    }
                }
            }

            int w = rect.Width & ~1;
            int h = rect.Height & ~1;
            string file = Path.Combine(_outDir, "rec-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".mp4");
            string args = string.Format(CultureInfo.InvariantCulture,
                "-hide_banner -y -probesize 50M -f gdigrab -framerate 60 -offset_x {0} -offset_y {1} -video_size {2}x{3} -i desktop -c:v h264_nvenc -preset p4 -cq 22 -pix_fmt yuv420p \"{4}\"",
                rect.X, rect.Y, w, h, file);

            var psi = new ProcessStartInfo(_ffmpeg, args);
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardInput = true;
            psi.RedirectStandardError = true;

            _proc = Process.Start(psi);
            _startedUtc = DateTime.UtcNow;
            _targetName = label;
            _lastFile = Path.GetFileName(file);
            ThreadPool.QueueUserWorkItem(delegate { try { _proc.StandardError.ReadToEnd(); } catch { } });
        }
        return "";
    }

    public static bool Stop()
    {
        lock (Sync)
        {
            if (_proc == null) return false;
            try
            {
                if (!_proc.HasExited)
                {
                    try { _proc.StandardInput.WriteLine("q"); _proc.StandardInput.Flush(); } catch { }
                    if (!_proc.WaitForExit(4000))
                    {
                        try { _proc.Kill(); } catch { }
                    }
                }
                _proc.Dispose();
                _proc = null;
                return true;
            }
            catch
            {
                _proc = null;
                return false;
            }
        }
    }
}

internal static class FpsTracker
{
    private sealed class FrameSample
    {
        public DateTime Utc;
        public double Ms;
    }

    private sealed class AppStream
    {
        public string Name;
        public string Runtime;
        public readonly Queue<FrameSample> Frames = new Queue<FrameSample>();
        public DateTime LastUtc;
    }

    private static readonly object LockObj = new object();
    private static readonly Dictionary<int, AppStream> Streams = new Dictionary<int, AppStream>();
    private static Process _proc;
    private static bool _running = false;
    private static string _status = "idle";

    public static void Start(string dir)
    {
        string exe = Path.Combine(dir, "PresentMon.exe");
        if (!File.Exists(exe))
        {
            _status = "no_presentmon";
            return;
        }
        try
        {
            foreach (Process p in Process.GetProcessesByName("PresentMon"))
            {
                try { p.Kill(); p.Dispose(); } catch { }
            }
        }
        catch { }

        _running = true;
        var th = new Thread(delegate() { RunLoop(exe); }) { IsBackground = true, Name = "presentmon" };
        th.Start();
    }

    public static void Stop()
    {
        _running = false;
        try
        {
            if (_proc != null && !_proc.HasExited) _proc.Kill();
        }
        catch { }
    }

    private static void RunLoop(string exe)
    {
        while (_running)
        {
            try
            {
                var psi = new ProcessStartInfo(exe,
                    "--output_stdout --v2_metrics --no_console_stats --stop_existing_session --session_name SensorServerPM --exclude_dropped --exclude dwm.exe --exclude csrss.exe");
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;

                using (var p = Process.Start(psi))
                {
                    _proc = p;
                    _status = "listening";
                    string header = p.StandardOutput.ReadLine();
                    if (string.IsNullOrEmpty(header))
                    {
                        Thread.Sleep(2000);
                        continue;
                    }
                    string[] cols = header.Split(',');
                    int idxApp = FindCol(cols, "Application");
                    int idxPid = FindCol(cols, "ProcessID");
                    int idxRt = FindCol(cols, "PresentRuntime");
                    int idxFt = FindCol(cols, "FrameTime");
                    if (idxFt < 0) idxFt = FindCol(cols, "MsBetweenPresents");
                    if (idxFt < 0) idxFt = FindCol(cols, "MsBetweenDisplayChange");

                    if (idxApp < 0 || idxPid < 0 || idxFt < 0)
                    {
                        _status = "bad_header";
                        Thread.Sleep(5000);
                        continue;
                    }

                    string line;
                    while (_running && (line = p.StandardOutput.ReadLine()) != null)
                    {
                        if (line.Length == 0) continue;
                        string[] row = line.Split(',');
                        if (row.Length <= idxFt || row.Length <= idxPid || row.Length <= idxApp) continue;

                        int pid;
                        double ms;
                        if (!int.TryParse(row[idxPid], NumberStyles.Integer, CultureInfo.InvariantCulture, out pid)) continue;
                        if (!double.TryParse(row[idxFt], NumberStyles.Float, CultureInfo.InvariantCulture, out ms)) continue;
                        if (ms <= 0.1 || ms > 2000.0) continue;

                        string app = row[idxApp];
                        if (app.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                        {
                            app = app.Substring(0, app.Length - 4);
                        }
                        string rt = (idxRt >= 0 && idxRt < row.Length) ? row[idxRt] : "";

                        DateTime now = DateTime.UtcNow;
                        lock (LockObj)
                        {
                            AppStream st;
                            if (!Streams.TryGetValue(pid, out st))
                            {
                                st = new AppStream { Name = app, Runtime = rt };
                                Streams[pid] = st;
                            }
                            else
                            {
                                st.Name = app;
                                if (!string.IsNullOrEmpty(rt)) st.Runtime = rt;
                            }
                            st.LastUtc = now;
                            st.Frames.Enqueue(new FrameSample { Utc = now, Ms = ms });
                            while (st.Frames.Count > 360) st.Frames.Dequeue();
                        }
                    }
                }
            }
            catch
            {
                _status = "error";
                Thread.Sleep(3000);
            }
        }
    }

    private static int FindCol(string[] cols, string name)
    {
        for (int i = 0; i < cols.Length; i++)
        {
            if (string.Equals(cols[i].Trim(), name, StringComparison.OrdinalIgnoreCase)) return i;
        }
        return -1;
    }

    public static Dictionary<string, object> Snapshot()
    {
        DateTime now = DateTime.UtcNow;
        DateTime cutoff = now.AddSeconds(-2.0);
        int fgPid = Native.GetForegroundPid();

        lock (LockObj)
        {
            var dead = new List<int>();
            AppStream picked = null;
            int bestCount = 0;

            foreach (var kv in Streams)
            {
                AppStream st = kv.Value;
                while (st.Frames.Count > 0 && st.Frames.Peek().Utc < cutoff)
                {
                    st.Frames.Dequeue();
                }
                if (st.Frames.Count == 0 && (now - st.LastUtc).TotalSeconds > 10.0)
                {
                    dead.Add(kv.Key);
                    continue;
                }
                if (st.Frames.Count < 3) continue;
                if (kv.Key == fgPid)
                {
                    picked = st;
                    bestCount = st.Frames.Count;
                    break;
                }
                if (st.Frames.Count > bestCount && !IsSystemNoise(st.Name))
                {
                    picked = st;
                    bestCount = st.Frames.Count;
                }
            }
            foreach (int k in dead) Streams.Remove(k);

            if (picked == null || picked.Frames.Count < 3)
            {
                return new Dictionary<string, object>
                {
                    { "active", false },
                    { "status", _status },
                    { "fps", 0 },
                    { "fps1", 0 },
                    { "fps01", 0 },
                    { "ft", 0 },
                    { "app", "" },
                    { "runtime", "" }
                };
            }

            var msList = new List<double>(picked.Frames.Count);
            double sum = 0.0;
            foreach (FrameSample s in picked.Frames)
            {
                msList.Add(s.Ms);
                sum += s.Ms;
            }
            double avgMs = sum / msList.Count;
            msList.Sort((a, b) => b.CompareTo(a));

            int c1 = Math.Max(1, (int)Math.Ceiling(msList.Count * 0.01));
            int c01 = Math.Max(1, (int)Math.Ceiling(msList.Count * 0.001));
            double sum1 = 0.0;
            for (int i = 0; i < c1; i++) sum1 += msList[i];
            double sum01 = 0.0;
            for (int i = 0; i < c01; i++) sum01 += msList[i];

            return new Dictionary<string, object>
            {
                { "active", true },
                { "status", _status },
                { "fps", Math.Round(1000.0 / avgMs, 1) },
                { "fps1", Math.Round(1000.0 / (sum1 / c1), 1) },
                { "fps01", Math.Round(1000.0 / (sum01 / c01), 1) },
                { "ft", Math.Round(avgMs, 1) },
                { "app", picked.Name },
                { "runtime", picked.Runtime }
            };
        }
    }

    private static bool IsSystemNoise(string name)
    {
        if (string.IsNullOrEmpty(name)) return true;
        return string.Equals(name, "explorer", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(name, "wallpaper64", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(name, "wallpaper32", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(name, "ShellExperienceHost", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(name, "SearchHost", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(name, "StartMenuExperienceHost", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(name, "ApplicationFrameHost", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(name, "TextInputHost", StringComparison.OrdinalIgnoreCase);
    }
}

internal sealed class MacroAction
{
    public string Id;
    public string Label;
    public string Icon;
    public string Kind;
    public string Arg;
    public string Color;
    public string Group;
}

internal static class Actions
{
    private static readonly List<MacroAction> Items = new List<MacroAction>();
    private static readonly JavaScriptSerializer Ser = new JavaScriptSerializer();
    private static readonly object Sync = new object();
    private static DateTime _lastWrite = DateTime.MinValue;
    public static string Json = "[]";

    public static void Load(string dir)
    {
        lock (Sync)
        {
            string file = Path.Combine(dir, "macro-actions.json");
            Items.Clear();
            try
            {
                if (File.Exists(file))
                {
                    _lastWrite = File.GetLastWriteTimeUtc(file);
                    var list = Ser.Deserialize<List<MacroAction>>(File.ReadAllText(file, Encoding.UTF8));
                    if (list != null && list.Count > 0) Items.AddRange(list);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("macro-actions.json: " + ex.Message);
            }
            if (Items.Count == 0) Items.AddRange(Default());

            var outList = new List<object>();
            foreach (var a in Items)
            {
                outList.Add(new Dictionary<string, object>
                {
                    { "id", a.Id },
                    { "label", a.Label },
                    { "icon", a.Icon },
                    { "kind", a.Kind },
                    { "arg", a.Arg },
                    { "color", a.Color },
                    { "group", string.IsNullOrEmpty(a.Group) ? "Основное" : a.Group }
                });
            }
            Json = Ser.Serialize(outList);
        }
    }

    public static void ReloadIfChanged(string dir)
    {
        try
        {
            string file = Path.Combine(dir, "macro-actions.json");
            if (File.Exists(file))
            {
                DateTime wt = File.GetLastWriteTimeUtc(file);
                if (wt > _lastWrite) Load(dir);
            }
        }
        catch { }
    }

    private static IEnumerable<MacroAction> Default()
    {
        yield return A("play", "Плей / Пауза", "\u23EF", "key", "MediaPlayPause", "#162b38", "Медиа");
        yield return A("prev", "Предыдущий", "\u23EE", "key", "MediaTrackPrevious", "#162b38", "Медиа");
        yield return A("next", "Следующий", "\u23ED", "key", "MediaTrackNext", "#162b38", "Медиа");
        yield return A("voldown", "Тише", "\uD83D\uDD09", "key", "VolumeDown", "#162b38", "Медиа");
        yield return A("mute", "Mute ПК", "\uD83D\uDD07", "vol", "mute", "#3a1e26", "Медиа");
        yield return A("volup", "Громче", "\uD83D\uDD0A", "key", "VolumeUp", "#162b38", "Медиа");
    }

    private static MacroAction A(string id, string label, string icon, string kind, string arg, string color, string group)
    {
        return new MacroAction { Id = id, Label = label, Icon = icon, Kind = kind, Arg = arg, Color = color, Group = group };
    }

    public static string Execute(string body)
    {
        string id = "";
        int val = -1;
        int pid = -1;
        double fval = 0;
        string target = "";
        try
        {
            var dict = Ser.Deserialize<Dictionary<string, object>>(body);
            if (dict != null)
            {
                if (dict.ContainsKey("id")) id = Convert.ToString(dict["id"]);
                if (dict.ContainsKey("value"))
                {
                    string sv = Convert.ToString(dict["value"]);
                    int.TryParse(sv, out val);
                    double.TryParse(sv, NumberStyles.Float, CultureInfo.InvariantCulture, out fval);
                }
                if (dict.ContainsKey("pid")) int.TryParse(Convert.ToString(dict["pid"]), out pid);
                if (dict.ContainsKey("target")) target = Convert.ToString(dict["target"]);
            }
        }
        catch { }

        if (id == "volset" && val >= 0 && val <= 100)
        {
            return Audio.SetVolume(val) ? "{\"ok\":true}" : "{\"ok\":false,\"error\":\"audio unavailable\"}";
        }
        if (id == "volmute")
        {
            if (Audio.ToggleMute()) return "{\"ok\":true}";
            Keys.Send("VolumeMute");
            return "{\"ok\":true}";
        }
        if (id == "micmute")
        {
            return Audio.ToggleMicMute() ? "{\"ok\":true}" : "{\"ok\":false,\"error\":\"mic unavailable\"}";
        }
        if (id == "appvol" && pid >= 0 && val >= 0 && val <= 100)
        {
            return Audio.SetAppVolume(pid, val) ? "{\"ok\":true}" : "{\"ok\":false,\"error\":\"session not found\"}";
        }
        if (id == "appmute" && pid >= 0)
        {
            return Audio.ToggleAppMute(pid) ? "{\"ok\":true}" : "{\"ok\":false,\"error\":\"session not found\"}";
        }
        if (id == "media_toggle") { return MediaBridge.Control("toggle", 0) ? "{\"ok\":true}" : "{\"ok\":false,\"error\":\"no media\"}"; }
        if (id == "media_next") { return MediaBridge.Control("next", 0) ? "{\"ok\":true}" : "{\"ok\":false,\"error\":\"no media\"}"; }
        if (id == "media_prev") { return MediaBridge.Control("prev", 0) ? "{\"ok\":true}" : "{\"ok\":false,\"error\":\"no media\"}"; }
        if (id == "media_seek") { return MediaBridge.Control("seek", fval) ? "{\"ok\":true}" : "{\"ok\":false,\"error\":\"seek failed\"}"; }

        if (id == "yt_like") { YtBridge.Queue("like", 0); return "{\"ok\":true}"; }
        if (id == "yt_dislike") { YtBridge.Queue("dislike", 0); return "{\"ok\":true}"; }
        if (id == "yt_mute") { YtBridge.Queue("mute", 0); return "{\"ok\":true}"; }
        if (id == "yt_vol" && val >= 0 && val <= 100) { YtBridge.Queue("vol", val); return "{\"ok\":true}"; }

        if (id == "rec_start")
        {
            string err = ScreenRecorder.Start(string.IsNullOrEmpty(target) ? "primary" : target);
            return string.IsNullOrEmpty(err) ? "{\"ok\":true}" : "{\"ok\":false,\"error\":" + Ser.Serialize(err) + "}";
        }
        if (id == "rec_stop")
        {
            return ScreenRecorder.Stop() ? "{\"ok\":true}" : "{\"ok\":false,\"error\":\"не идёт запись\"}";
        }

        MacroAction action;
        lock (Sync)
        {
            action = Items.Find(x => x.Id == id);
        }
        if (action == null)
        {
            return "{\"ok\":false,\"error\":\"unknown action\"}";
        }

        try
        {
            switch (action.Kind)
            {
                case "key":
                    Keys.Send(action.Arg);
                    break;
                case "lock":
                    Native.LockWorkStation();
                    break;
                case "sleep":
                    Native.SetSuspendState(false, false, false);
                    break;
                case "monoff":
                    Native.MonitorOff();
                    break;
                case "run":
                    Native.StartSomething(action.Arg);
                    break;
                case "adb_app":
                    string aerr = PhonePower.LaunchApp(action.Arg);
                    if (!string.IsNullOrEmpty(aerr)) return "{\"ok\":false,\"error\":" + Ser.Serialize(aerr) + "}";
                    break;
                case "cmd":
                    Native.RunHidden(action.Arg);
                    break;
                case "tpu_rasp":
                    Native.StartSomething(ComputeTpuScheduleUrl());
                    break;
                case "rec_start":
                    string rerr = ScreenRecorder.Start(string.IsNullOrEmpty(action.Arg) ? "primary" : action.Arg);
                    if (!string.IsNullOrEmpty(rerr)) return "{\"ok\":false,\"error\":" + Ser.Serialize(rerr) + "}";
                    break;
                case "rec_stop":
                    ScreenRecorder.Stop();
                    break;
                case "mic":
                    Audio.ToggleMicMute();
                    break;
                case "vol":
                    if (action.Arg == "mute") Audio.ToggleMute();
                    else
                    {
                        int targetVol;
                        if (int.TryParse(action.Arg, out targetVol)) Audio.SetVolume(targetVol);
                    }
                    break;
                case "nav":
                    break;
            }
            return "{\"ok\":true}";
        }
        catch (Exception ex)
        {
            return "{\"ok\":false,\"error\":" + Ser.Serialize(ex.Message) + "}";
        }
    }

    private static string ComputeTpuScheduleUrl()
    {
        DateTime n = DateTime.Now;
        int y = n.Year;
        int m = n.Month - 1; // JS 0-based month
        int w = 1;
        if (m >= 7)
        {
            DateTime s = new DateTime(y, 9, 1);
            int d = (((int)s.DayOfWeek) + 6) % 7;
            DateTime mon = s.AddDays(-d);
            w = (int)Math.Floor((n - mon).TotalDays / 7.0) + 1;
        }
        else
        {
            DateTime f = new DateTime(y, 2, 1);
            int d = (((int)f.DayOfWeek) + 6) % 7;
            DateTime mon = f.AddDays((7 - d) % 7);
            w = Math.Max(1, (int)Math.Floor((n - mon).TotalDays / 7.0) + 1);
        }
        return "https://ro-rasp.tpu.ru/gruppa_42013/" + y + "/" + w + "/view.html";
    }
}

internal static class Keys
{
    public static void Send(string spec)
    {
        if (string.IsNullOrEmpty(spec)) return;
        string[] parts = spec.Split('+');
        var mods = new List<ushort>();
        for (int i = 0; i < parts.Length - 1; i++)
        {
            switch (parts[i].Trim().ToLowerInvariant())
            {
                case "win": mods.Add(0x5B); break;
                case "ctrl": mods.Add(0x11); break;
                case "shift": mods.Add(0x10); break;
                case "alt": mods.Add(0x12); break;
            }
        }
        string last = parts[parts.Length - 1].Trim();
        ushort vk = VirtualKey(last);
        if (vk == 0) return;

        foreach (ushort m in mods) Native.KeyDown(m, IsExtended(m));
        Native.KeyDown(vk, IsExtended(vk));
        Thread.Sleep(35);
        Native.KeyUp(vk, IsExtended(vk));
        for (int i = mods.Count - 1; i >= 0; i--) Native.KeyUp(mods[i], IsExtended(mods[i]));
    }

    private static bool IsExtended(ushort vk)
    {
        return (vk >= 0xA0 && vk <= 0xB7) || vk == 0x5B || vk == 0x5C ||
               (vk >= 0x21 && vk <= 0x28) || vk == 0x2D || vk == 0x2E;
    }

    private static ushort VirtualKey(string name)
    {
        switch (name)
        {
            case "MediaPlayPause": return 0xB3;
            case "MediaTrackNext": return 0xB0;
            case "MediaTrackPrevious": return 0xB1;
            case "MediaStop": return 0xB2;
            case "VolumeUp": return 0xAF;
            case "VolumeDown": return 0xAE;
            case "VolumeMute": return 0xAD;
            case "PrintScreen": return 0x2C;
            case "Space": return 0x20;
            case "Enter": return 0x0D;
            case "Escape": return 0x1B;
            case "Esc": return 0x1B;
            case "Tab": return 0x09;
            case "Backspace": return 0x08;
            case "Delete": return 0x2E;
            case "Insert": return 0x2D;
            case "Home": return 0x24;
            case "End": return 0x23;
            case "PageUp": return 0x21;
            case "PageDown": return 0x22;
            case "Left": return 0x25;
            case "Up": return 0x26;
            case "Right": return 0x27;
            case "Down": return 0x28;
        }
        if (name.Length >= 2 && (name[0] == 'F' || name[0] == 'f'))
        {
            int fn;
            if (int.TryParse(name.Substring(1), out fn) && fn >= 1 && fn <= 24)
            {
                return (ushort)(0x6F + fn);
            }
        }
        if (name.Length == 1)
        {
            char c = char.ToUpperInvariant(name[0]);
            if (c >= 'A' && c <= 'Z') return (ushort)c;
            if (c >= '0' && c <= '9') return (ushort)c;
        }
        return 0;
    }
}

internal static class Audio
{
    private static readonly Guid ClsidMmDeviceEnumerator = new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E");
    private static readonly Guid IidIAudioEndpointVolume = new Guid("5CDF2C82-841E-4546-9722-0CF74078229A");
    private static readonly Guid IidIAudioSessionManager2 = new Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F");

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        int EnumAudioEndpoints(int dataFlow, int dwStateMask, out IntPtr ppDevices);
        int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice ppEndpoint);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        int Activate(ref Guid iid, int dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioEndpointVolume
    {
        int RegisterControlChangeNotify(IntPtr pNotify);
        int UnregisterControlChangeNotify(IntPtr pNotify);
        int GetChannelCount(out uint pnChannelCount);
        int SetMasterVolumeLevel(float fLevelDB, ref Guid pguidEventContext);
        int SetMasterVolumeLevelScalar(float fLevel, ref Guid pguidEventContext);
        int GetMasterVolumeLevel(out float pfLevelDB);
        int GetMasterVolumeLevelScalar(out float pfLevel);
        int SetChannelVolumeLevel(uint nChannel, float fLevelDB, ref Guid pguidEventContext);
        int SetChannelVolumeLevelScalar(uint nChannel, float fLevel, ref Guid pguidEventContext);
        int GetChannelVolumeLevel(uint nChannel, out float pfLevelDB);
        int GetChannelVolumeLevelScalar(uint nChannel, out float pfLevel);
        int SetMute([MarshalAs(UnmanagedType.Bool)] bool bMute, ref Guid pguidEventContext);
        int GetMute([MarshalAs(UnmanagedType.Bool)] out bool pbMute);
    }

    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionManager2
    {
        int GetAudioSessionControl(IntPtr a, uint f, out IntPtr c);
        int GetSimpleAudioVolume(IntPtr a, uint f, out IntPtr v);
        int GetSessionEnumerator(out IAudioSessionEnumerator e);
    }

    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionEnumerator
    {
        int GetCount(out int count);
        int GetSession(int index, out IAudioSessionControl ctrl);
    }

    [ComImport, Guid("F4B1A599-7266-4319-A8CA-E70ACB11E8CD"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionControl
    {
        int GetState(out int s);
        int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string n);
        int SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string n, ref Guid g);
        int GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string p);
        int SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string p, ref Guid g);
        int GetGroupingParam(out Guid g);
        int SetGroupingParam(ref Guid g, ref Guid e);
        int RegisterAudioSessionNotification(IntPtr n);
        int UnregisterAudioSessionNotification(IntPtr n);
    }

    [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionControl2
    {
        int GetState(out int s);
        int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string n);
        int SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string n, ref Guid g);
        int GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string p);
        int SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string p, ref Guid g);
        int GetGroupingParam(out Guid g);
        int SetGroupingParam(ref Guid g, ref Guid e);
        int RegisterAudioSessionNotification(IntPtr n);
        int UnregisterAudioSessionNotification(IntPtr n);
        int GetSessionIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string id);
        int GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string id);
        int GetProcessId(out uint pid);
        int IsSystemSoundsSession();
    }

    [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISimpleAudioVolume
    {
        int SetMasterVolume(float level, ref Guid g);
        int GetMasterVolume(out float level);
        int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid g);
        int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }

    private static IMMDevice GetDefaultDevice(int dataFlow)
    {
        Type t = Type.GetTypeFromCLSID(ClsidMmDeviceEnumerator);
        var enumerator = (IMMDeviceEnumerator)Activator.CreateInstance(t);
        IMMDevice dev;
        if (enumerator.GetDefaultAudioEndpoint(dataFlow, 1, out dev) != 0 || dev == null) return null;
        return dev;
    }

    private static IAudioEndpointVolume GetEndpoint(int dataFlow)
    {
        var dev = GetDefaultDevice(dataFlow);
        if (dev == null) return null;
        object ep;
        Guid iid = IidIAudioEndpointVolume;
        if (dev.Activate(ref iid, 23, IntPtr.Zero, out ep) != 0) return null;
        return ep as IAudioEndpointVolume;
    }

    public static List<object> GetSessions()
    {
        var list = new List<object>();
        try
        {
            var dev = GetDefaultDevice(0);
            if (dev == null) return list;
            object mgrObj;
            Guid iid = IidIAudioSessionManager2;
            if (dev.Activate(ref iid, 23, IntPtr.Zero, out mgrObj) != 0) return list;
            var mgr = mgrObj as IAudioSessionManager2;
            if (mgr == null) return list;

            IAudioSessionEnumerator se;
            if (mgr.GetSessionEnumerator(out se) != 0 || se == null) return list;
            int cnt;
            se.GetCount(out cnt);
            var seenPids = new HashSet<int>();

            for (int i = 0; i < cnt; i++)
            {
                try
                {
                    IAudioSessionControl ctrl;
                    if (se.GetSession(i, out ctrl) != 0 || ctrl == null) continue;
                    var c2 = ctrl as IAudioSessionControl2;
                    var vol = ctrl as ISimpleAudioVolume;
                    if (c2 == null || vol == null) continue;

                    uint upid;
                    c2.GetProcessId(out upid);
                    int pid = (int)upid;
                    if (seenPids.Contains(pid)) continue;

                    string name = "";
                    if (pid == 0)
                    {
                        name = "Системные звуки";
                    }
                    else
                    {
                        try
                        {
                            using (var p = Process.GetProcessById(pid))
                            {
                                name = p.ProcessName;
                            }
                        }
                        catch { continue; }
                    }

                    seenPids.Add(pid);
                    float lvl;
                    bool muted;
                    vol.GetMasterVolume(out lvl);
                    vol.GetMute(out muted);

                    list.Add(new Dictionary<string, object>
                    {
                        { "pid", pid },
                        { "name", name },
                        { "vol", (int)Math.Round(lvl * 100.0f) },
                        { "muted", muted }
                    });
                }
                catch { }
            }
        }
        catch { }
        return list;
    }

    public static bool SetAppVolume(int targetPid, int percent)
    {
        return MutateAppSession(targetPid, delegate(ISimpleAudioVolume vol)
        {
            float s = Math.Max(0.0f, Math.Min(1.0f, percent / 100.0f));
            Guid g = Guid.Empty;
            vol.SetMasterVolume(s, ref g);
        });
    }

    public static bool ToggleAppMute(int targetPid)
    {
        return MutateAppSession(targetPid, delegate(ISimpleAudioVolume vol)
        {
            bool m;
            vol.GetMute(out m);
            Guid g = Guid.Empty;
            vol.SetMute(!m, ref g);
        });
    }

    private static bool MutateAppSession(int targetPid, Action<ISimpleAudioVolume> fn)
    {
        bool hit = false;
        try
        {
            var dev = GetDefaultDevice(0);
            if (dev == null) return false;
            object mgrObj;
            Guid iid = IidIAudioSessionManager2;
            if (dev.Activate(ref iid, 23, IntPtr.Zero, out mgrObj) != 0) return false;
            var mgr = mgrObj as IAudioSessionManager2;
            if (mgr == null) return false;
            IAudioSessionEnumerator se;
            if (mgr.GetSessionEnumerator(out se) != 0 || se == null) return false;
            int cnt;
            se.GetCount(out cnt);
            for (int i = 0; i < cnt; i++)
            {
                IAudioSessionControl ctrl;
                if (se.GetSession(i, out ctrl) != 0 || ctrl == null) continue;
                var c2 = ctrl as IAudioSessionControl2;
                var vol = ctrl as ISimpleAudioVolume;
                if (c2 == null || vol == null) continue;
                uint upid;
                c2.GetProcessId(out upid);
                if ((int)upid == targetPid)
                {
                    fn(vol);
                    hit = true;
                }
            }
        }
        catch { }
        return hit;
    }

    public static bool GetVolume(out int percent, out bool muted)
    {
        percent = -1;
        muted = false;
        try
        {
            var ep = GetEndpoint(0);
            if (ep == null) return false;
            float scalar;
            bool m;
            ep.GetMasterVolumeLevelScalar(out scalar);
            ep.GetMute(out m);
            percent = (int)Math.Round(scalar * 100.0f);
            muted = m;
            return true;
        }
        catch { return false; }
    }

    public static bool SetVolume(int percent)
    {
        try
        {
            var ep = GetEndpoint(0);
            if (ep == null) return false;
            float s = Math.Max(0.0f, Math.Min(1.0f, percent / 100.0f));
            Guid g = Guid.Empty;
            ep.SetMasterVolumeLevelScalar(s, ref g);
            return true;
        }
        catch { return false; }
    }

    public static bool ToggleMute()
    {
        return ToggleFlowMute(0);
    }

    public static bool GetMicMute(out bool muted)
    {
        muted = false;
        try
        {
            var ep = GetEndpoint(1);
            if (ep == null) return false;
            bool m;
            ep.GetMute(out m);
            muted = m;
            return true;
        }
        catch { return false; }
    }

    public static bool ToggleMicMute()
    {
        return ToggleFlowMute(1);
    }

    private static bool ToggleFlowMute(int dataFlow)
    {
        try
        {
            var ep = GetEndpoint(dataFlow);
            if (ep == null) return false;
            bool m;
            ep.GetMute(out m);
            Guid g = Guid.Empty;
            ep.SetMute(!m, ref g);
            return true;
        }
        catch { return false; }
    }
}

internal static class Native
{
    [DllImport("kernel32.dll")]
    public static extern ulong GetTickCount64();

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    [DllImport("user32.dll")]
    private static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

    [DllImport("user32.dll")]
    public static extern bool LockWorkStation();

    [DllImport("powrprof.dll", SetLastError = true)]
    public static extern bool SetSuspendState(bool hibernate, bool forceCritical, bool disableWakeEvent);

    public static int GetForegroundPid()
    {
        try
        {
            IntPtr h = GetForegroundWindow();
            if (h == IntPtr.Zero) return 0;
            uint pid;
            GetWindowThreadProcessId(h, out pid);
            return (int)pid;
        }
        catch { return 0; }
    }

    public static void MonitorOff()
    {
        PostMessage((IntPtr)0xFFFF, 0x0112, (IntPtr)0xF170, (IntPtr)2);
    }

    public static void KeyDown(ushort vk, bool extended)
    {
        keybd_event((byte)vk, 0, extended ? 0x0001u : 0u, UIntPtr.Zero);
    }

    public static void KeyUp(ushort vk, bool extended)
    {
        keybd_event((byte)vk, 0, 0x0002u | (extended ? 0x0001u : 0u), UIntPtr.Zero);
    }

    public static void StartSomething(string arg)
    {
        var psi = new ProcessStartInfo(arg);
        psi.UseShellExecute = true;
        Process.Start(psi);
    }

    public static void RunHidden(string command)
    {
        var psi = new ProcessStartInfo("cmd.exe", "/c " + command);
        psi.CreateNoWindow = true;
        psi.UseShellExecute = false;
        Process.Start(psi);
    }
}
