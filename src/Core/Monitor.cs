// 성능: CPU · 메모리 · 네트워크 · 온도 · 배터리 · 프로세스 · 앱 화면 속도(FPS). 한 번에 읽어 이전 값과의 차이로 계산
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using NowKit;

namespace PhoneOnPc
{
    public sealed class Sample
    {
        public DateTime At = DateTime.Now; public double Cpu; public double[] Cores = new double[0]; public long MemTotal, MemUsed, SwapUsed; public double Rx, Tx; public Battery Batt = new Battery();
        public List<(string name, double c)> Temps = new List<(string, double)>(); public double Fps = -1; public string Top = ""; public List<Proc> Procs = new List<Proc>();
        /// <summary>가장 뜨거운 칩 온도 (없으면 배터리)</summary>
        public double Hot => Temps.Count > 0 ? Temps.Max(t => t.c) : Batt.Temp;
        public object Json() => MiniJson.O("cpu", Math.Round(Cpu, 1), "cores", Cores.Select(c => (object)Math.Round(c, 1)).ToList(), "memTotal", MemTotal, "memUsed", MemUsed, "rx", (long)Rx, "tx", (long)Tx, "battery", Batt.Level, "batteryTemp", Batt.Temp, "temp", Hot, "fps", Fps, "app", Top,
            "processes", Procs.OrderByDescending(p => p.Cpu).Take(20).Select(p => (object)MiniJson.O("pid", p.Pid, "name", p.Name, "cpu", Math.Round(p.Cpu, 1), "rss", p.Rss, "user", p.User)).ToList());
    }

    public sealed class Monitor
    {
        readonly string _s; Dictionary<string, CpuTicks> _cpu; Dictionary<int, (ulong t, long r, string c)> _pid; (long rx, long tx) _net; DateTime _at; int _n;
        List<(string, double)> _temps = new List<(string, double)>(); Battery _batt = new Battery();
        /// <summary>FPS 를 볼 앱 (빈칸 = 맨 앞 앱, null = 재지 않음)</summary>
        public string FpsApp = "";
        readonly Dictionary<string, long> _last = new Dictionary<string, long>(); int _gfx = -1; DateTime _gfxAt; string _gfxApp = "";
        public Monitor(string serial) => _s = serial;
        const string M = "@@@";
        public Sample Next()
        {
            bool slow = _n++ % 5 == 0;
            var o = Adb.Shell(_s, "head -n 20 /proc/stat; echo " + M + "; cat /proc/meminfo; echo " + M + "; cat /proc/net/dev; echo " + M + "; cat /proc/[0-9]*/stat 2>/dev/null; echo " + M + "; ps -A -o PID,PPID,USER,S,RSS,NAME; echo " + M + "; " + (slow ? "dumpsys battery; echo " + M + "; dumpsys thermalservice 2>/dev/null; echo " : "echo; echo " + M + "; echo ") + M + "; " + (FpsApp == null ? "" : "dumpsys activity activities | grep -E 'ResumedActivity|mCurrentFocus' | head -n 3"), 20000).Out.Split(new[] { M + "\n" }, StringSplitOptions.None);
            string G(int i) => i < o.Length ? o[i] : "";
            var s = new Sample(); double dt = Math.Max(0.2, (s.At - _at).TotalSeconds);
            var cpu = Parse.CpuStat(G(0));
            double P(string k) { if (_cpu == null || !cpu.TryGetValue(k, out var a) || !_cpu.TryGetValue(k, out var b) || a.Total <= b.Total) return 0; return Math.Max(0, Math.Min(100, 100.0 * ((double)a.Busy - b.Busy) / (a.Total - b.Total))); }
            s.Cpu = P("cpu"); int cores = Math.Max(1, cpu.Keys.Count(k => k.Length > 3)); s.Cores = Enumerable.Range(0, cores).Select(i => P("cpu" + i)).ToArray();
            var mem = Parse.MemInfo(G(1)); long V(string k) => mem.TryGetValue(k, out var v) ? v : 0;
            s.MemTotal = V("MemTotal"); s.MemUsed = s.MemTotal - (V("MemAvailable") > 0 ? V("MemAvailable") : V("MemFree") + V("Cached")); s.SwapUsed = V("SwapTotal") - V("SwapFree");
            var net = Parse.NetDev(G(2)); if (_cpu != null) { s.Rx = Math.Max(0, (net.rx - _net.rx) / dt); s.Tx = Math.Max(0, (net.tx - _net.tx) / dt); }
            var pid = Parse.PidStat(G(3)); s.Procs = Parse.Ps(G(4)); ulong tot = _cpu != null && cpu.ContainsKey("cpu") && _cpu.ContainsKey("cpu") ? cpu["cpu"].Total - _cpu["cpu"].Total : 0;
            foreach (var p in s.Procs) if (tot > 0 && _pid != null && pid.TryGetValue(p.Pid, out var a) && _pid.TryGetValue(p.Pid, out var b) && a.ticks >= b.t) p.Cpu = 100.0 * (a.ticks - b.t) / tot;
            if (slow) { _batt = Parse.Battery(G(5)); _temps = Parse.Thermal(G(6)); }
            s.Batt = _batt; s.Temps = _temps; s.Top = Parse.TopActivity(G(7));
            _cpu = cpu; _pid = pid.ToDictionary(x => x.Key, x => (x.Value.ticks, x.Value.rssPages, x.Value.comm)); _net = net; _at = s.At;
            if (FpsApp != null) { var app = FpsApp.Length > 0 ? FpsApp : s.Top.Split('/')[0]; if (app.Length > 0) try { s.Fps = Fps(app); } catch (AdbException) { } }
            return s;
        }
        /// <summary>앱의 화면 속도: SurfaceFlinger 가 최근 화면에 낸 시각들로. 안 되는 기기는 앱이 그린 장면 수(gfxinfo)로</summary>
        double Fps(string app)
        {
            var q = Adb.Q(app); double best = -1;
            var layers = Adb.Shell(_s, "dumpsys SurfaceFlinger --list | grep -F " + q + " | head -n 12", 8000).Out.Split('\n').Select(l => Regex.Replace(l.Trim(), @"^RequestedLayerState\{(.+?) parentId=.*$", "$1")).Where(l => l.Length > 0).ToList();
            foreach (var l in layers.OrderByDescending(x => x.Contains("SurfaceView")).Take(4))
            {
                var t = Parse.Latency(Adb.Shell(_s, "dumpsys SurfaceFlinger --latency " + Adb.Q(l), 6000).Out); if (t.Count < 2) continue;
                long last = t[t.Count - 1]; _last.TryGetValue(l, out long old); _last[l] = last;
                best = Math.Max(best, last == old ? 0 : t.Count(x => x > last - 1_000_000_000L));   // 지난번과 같은 장면이면 멈춰 있는 화면
            }
            if (best > 0) return best;
            var g = Regex.Match(Adb.Shell(_s, "dumpsys gfxinfo " + q + " | grep -m1 'Total frames rendered'", 8000).Out, @"rendered: (\d+)");
            if (!g.Success) return best;
            var now = DateTime.Now; int n = (int)Parse.L(g.Groups[1].Value); double f = _gfx >= 0 && _gfxApp == app && n >= _gfx ? (n - _gfx) / Math.Max(0.2, (now - _gfxAt).TotalSeconds) : -1;
            _gfx = n; _gfxAt = now; _gfxApp = app; return Math.Max(best, f);
        }
    }
}
