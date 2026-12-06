using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using LibreHardwareMonitor.Hardware;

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
        AppDomain.CurrentDomain.ProcessExit += delegate { FpsTracker.Stop(); };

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
        sys["fps"] = FpsTracker.Snapshot();
    }

    private static Dictionary<string, object> CollectSystemInfo()
    {
        var sys = new Dictionary<string, object>();
        sys["host"] = Environment.MachineName;
        sys["uptimeSec"] = (long)(Native.GetTickCount64() / 1000UL);
        sys["cores"] = Environment.ProcessorCount;
        sys["fps"] = FpsTracker.Snapshot();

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

                string status = "200 OK";
                string responseBody;
                string contentType;

                if (path == "/api/actions")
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

                byte[] bytes = Encoding.UTF8.GetBytes(responseBody);
                string header = "HTTP/1.1 " + status + "\r\nContent-Type: " + contentType +
                                "\r\nContent-Length: " + bytes.Length +
                                "\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n";
                byte[] hb = Encoding.ASCII.GetBytes(header);
                stream.Write(hb, 0, hb.Length);
                stream.Write(bytes, 0, bytes.Length);
            }
        }
        catch { }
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
            msList.Sort((a, b) => b.CompareTo(a)); // slowest frames first

            int c1 = Math.Max(1, (int)Math.Ceiling(msList.Count * 0.01));
            int c01 = Math.Max(1, (int)Math.Ceiling(msList.Count * 0.001));
            double sum1 = 0.0;
            for (int i = 0; i < c1; i++) sum1 += msList[i];
            double sum01 = 0.0;
            for (int i = 0; i < c01; i++) sum01 += msList[i];

            double avgFps = 1000.0 / avgMs;
            double low1 = 1000.0 / (sum1 / c1);
            double low01 = 1000.0 / (sum01 / c01);

            return new Dictionary<string, object>
            {
                { "active", true },
                { "status", _status },
                { "fps", Math.Round(avgFps, 1) },
                { "fps1", Math.Round(low1, 1) },
                { "fps01", Math.Round(low01, 1) },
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

        yield return A("micmute", "Микрофон", "\uD83C\uDF99\uFE0F", "mic", "mute", "#351e2e", "Медиа");
        yield return A("mixer", "Микшер звука", "\uD83C\uDF9A\uFE0F", "run", "ms-settings:apps-volume", "#162b38", "Медиа");
        yield return A("snip", "Ножницы", "\u2702\uFE0F", "key", "Win+Shift+S", "#18332c", "Система");
        yield return A("screenshot", "Скриншот PNG", "\uD83D\uDCF8", "screenshot", "", "#18332c", "Система");
        yield return A("clip", "Буфер обмена", "\uD83D\uDCCB", "key", "Win+V", "#1c273b", "Система");
        yield return A("desktop", "Свернуть всё", "\uD83D\uDDA5", "key", "Win+D", "#1c273b", "Система");

        yield return A("qalc", "Qalculate!", "\uD83E\uDDEE", "run", @"E:\Android\tools\Qalculate\qalculate\qalculate-qt.exe", "#1e3226", "Программы");
        yield return A("taskmgr", "Диспетчер", "\uD83D\uDCCA", "run", "taskmgr.exe", "#23253a", "Программы");
        yield return A("explorer", "Проводник", "\uD83D\uDCC1", "run", "explorer.exe", "#2d261c", "Программы");
        yield return A("terminal", "Терминал", "\u2328", "run", "wt.exe", "#2d261c", "Программы");
        yield return A("monoff", "Погасить экран", "\uD83C\uDF11", "monoff", "", "#2d2238", "Питание");
        yield return A("lock", "Блокировка", "\uD83D\uDD12", "lock", "", "#342038", "Питание");
    }

    private static MacroAction A(string id, string label, string icon, string kind, string arg, string color, string group)
    {
        return new MacroAction { Id = id, Label = label, Icon = icon, Kind = kind, Arg = arg, Color = color, Group = group };
    }

    public static string Execute(string body)
    {
        string id = "";
        int val = -1;
        try
        {
            var dict = Ser.Deserialize<Dictionary<string, object>>(body);
            if (dict != null)
            {
                if (dict.ContainsKey("id")) id = Convert.ToString(dict["id"]);
                if (dict.ContainsKey("value")) int.TryParse(Convert.ToString(dict["value"]), out val);
            }
        }
        catch { }

        if (id == "volset" && val >= 0 && val <= 100)
        {
            if (Audio.SetVolume(val)) return "{\"ok\":true}";
            return "{\"ok\":false,\"error\":\"audio unavailable\"}";
        }
        if (id == "volmute")
        {
            if (Audio.ToggleMute()) return "{\"ok\":true}";
            Keys.Send("VolumeMute");
            return "{\"ok\":true}";
        }
        if (id == "micmute")
        {
            if (Audio.ToggleMicMute()) return "{\"ok\":true}";
            return "{\"ok\":false,\"error\":\"mic unavailable\"}";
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
                case "screenshot":
                    Native.Screenshot();
                    break;
                case "run":
                    Native.StartSomething(action.Arg);
                    break;
                case "cmd":
                    Native.RunHidden(action.Arg);
                    break;
                case "mic":
                    Audio.ToggleMicMute();
                    break;
                case "vol":
                    if (action.Arg == "mute") Audio.ToggleMute();
                    else
                    {
                        int target;
                        if (int.TryParse(action.Arg, out target)) Audio.SetVolume(target);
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

    private static IAudioEndpointVolume GetEndpoint(int dataFlow)
    {
        Type t = Type.GetTypeFromCLSID(ClsidMmDeviceEnumerator);
        var enumerator = (IMMDeviceEnumerator)Activator.CreateInstance(t);
        IMMDevice dev;
        if (enumerator.GetDefaultAudioEndpoint(dataFlow, 1, out dev) != 0 || dev == null) return null;
        object ep;
        Guid iid = IidIAudioEndpointVolume;
        if (dev.Activate(ref iid, 23, IntPtr.Zero, out ep) != 0) return null;
        return ep as IAudioEndpointVolume;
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

    public static void Screenshot()
    {
        string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "screenshots");
        Directory.CreateDirectory(dir);
        Rectangle b = System.Windows.Forms.SystemInformation.VirtualScreen;
        using (var bmp = new Bitmap(b.Width, b.Height))
        {
            using (var g = Graphics.FromImage(bmp))
            {
                g.CopyFromScreen(b.Left, b.Top, 0, 0, bmp.Size);
            }
            bmp.Save(Path.Combine(dir, "shot-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".png"), ImageFormat.Png);
        }
    }
}
