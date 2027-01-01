// 기기 출력 읽기 (글 → 값). 연결 없이 시험할 수 있게 모두 순수 함수
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace PhoneOnPc
{
    public sealed class MdnsService
    {
        public string Name = "", Type = "", Addr = "";
        public bool Pairing => Type.StartsWith("_adb-tls-pairing");
        public bool Tls => Type.StartsWith("_adb-tls-connect");
        /// <summary>'adb-일련번호-임의글자' 에서 일련번호</summary>
        public string Serial { get { var m = Regex.Match(Name, @"^adb-(.+)-\w{6}$"); return m.Success ? m.Groups[1].Value : Name.StartsWith("adb-") ? Name.Substring(4) : Name; } }
        public string Ip => Addr.Contains(":") ? Addr.Substring(0, Addr.LastIndexOf(':')) : Addr;
    }
    public sealed class Proc { public int Pid, Ppid; public string User = "", Name = "", State = ""; public long Rss; public ulong Ticks; public double Cpu; }
    public sealed class LogLine
    {
        public string Date = "", Time = "", Tag = "", Text = ""; public int Pid, Tid; public char Level = 'I';
        public string Raw;
    }
    public sealed class UiNode
    {
        public readonly Dictionary<string, string> A = new Dictionary<string, string>(); public readonly List<UiNode> Kids = new List<UiNode>(); public UiNode Parent;
        public int X, Y, W, H, Depth;
        public string this[string k] => A.TryGetValue(k, out var v) ? v : "";
        public string Class => this["class"]; public string Short => Class.Substring(Class.LastIndexOf('.') + 1);
        public string Id => this["resource-id"];
        public IEnumerable<UiNode> All() { yield return this; foreach (var k in Kids) foreach (var x in k.All()) yield return x; }
        /// <summary>가장 안쪽 (작은) 요소</summary>
        public UiNode Hit(int x, int y) { UiNode best = null; foreach (var n in All()) if (n.W > 0 && x >= n.X && y >= n.Y && x < n.X + n.W && y < n.Y + n.H && (best == null || (long)n.W * n.H <= (long)best.W * best.H)) best = n; return best; }
        public string XPath { get { if (Parent == null) return "/hierarchy"; int i = 1; foreach (var s in Parent.Kids) { if (s == this) break; if (s.Class == Class) i++; } return Parent.XPath + "/" + Class + "[" + i + "]"; } }
    }
    public sealed class Battery { public int Level = -1; public double Temp, Volt; public bool Charging; public string Plug = "", Health = ""; }
    public sealed class CpuTicks { public ulong Busy, Total; }

    public static class Parse
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        public static string[] LinesOf(string s) => (s ?? "").Replace("\r\n", "\n").Split('\n');
        public static long L(string s) => long.TryParse((s ?? "").Trim(), NumberStyles.Integer, Inv, out var v) ? v : 0;
        public static double D(string s) => double.TryParse((s ?? "").Trim(), NumberStyles.Float, Inv, out var v) ? v : 0;

        /// <summary>host:devices-l</summary>
        public static List<(string serial, string state, Dictionary<string, string> info)> Devices(string s)
        {
            var r = new List<(string, string, Dictionary<string, string>)>();
            foreach (var l in LinesOf(s))
            {
                // 일련번호와 상태 사이는 빈칸 여러 개 또는 탭. 상태 뒤 글(no permissions (...)) 은 버림
                var m = Regex.Match(l, @"^(\S+)\s+(device|offline|unauthorized|authorizing|connecting|bootloader|recovery|sideload|rescue|host|detached|no permissions|\S+)(.*)$"); if (!m.Success) continue;
                var d = new Dictionary<string, string>();
                foreach (Match k in Regex.Matches(m.Groups[3].Value, @"(\w+):(\S+)")) d[k.Groups[1].Value] = k.Groups[2].Value;
                r.Add((m.Groups[1].Value, m.Groups[2].Value, d));
            }
            return r;
        }
        public static List<MdnsService> Mdns(string s)
        {
            var r = new List<MdnsService>();
            foreach (var l in LinesOf(s)) { var p = Regex.Split(l.Trim(), @"\t+|\s{2,}"); if (p.Length < 3) p = l.Trim().Split(' '); if (p.Length >= 3 && p[1].StartsWith("_adb")) r.Add(new MdnsService { Name = p[0], Type = p[1].TrimEnd('.'), Addr = p[2] }); }
            return r;
        }
        public static List<(string serial, string local, string remote)> Forwards(string s) => LinesOf(s).Select(l => l.Trim().Split(' ')).Where(p => p.Length >= 3).Select(p => (p[0], p[1], p[2])).ToList();
        /// <summary>[키]: [값] (값이 여러 줄이어도)</summary>
        public static Dictionary<string, string> GetProp(string s)
        {
            var d = new Dictionary<string, string>();
            foreach (Match m in Regex.Matches(s ?? "", @"^\[([^\]]+)\]: \[(.*?)\]$", RegexOptions.Multiline | RegexOptions.Singleline)) d[m.Groups[1].Value] = m.Groups[2].Value;
            return d;
        }
        public static Battery Battery(string s)
        {
            var b = new Battery(); if (s == null || s.IndexOf("level:", StringComparison.Ordinal) < 0) return b;
            string V(string k) { var m = Regex.Match(s, @"^\s*" + Regex.Escape(k) + @":\s*(.+?)\s*$", RegexOptions.Multiline); return m.Success ? m.Groups[1].Value : ""; }
            long lv = L(V("level")), sc = L(V("scale")); b.Level = sc > 0 ? (int)(lv * 100 / sc) : (int)lv;
            b.Temp = D(V("temperature")) / 10; double v = D(V("voltage")); b.Volt = v > 1000 ? v / 1000 : v;
            var st = V("status"); b.Charging = st == "2" || st == "5";
            b.Plug = V("AC powered") == "true" ? "AC" : V("USB powered") == "true" ? "USB" : V("Wireless powered") == "true" ? "Wireless" : V("Dock powered") == "true" ? "Dock" : "";
            switch (V("health")) { case "2": b.Health = "좋음"; break; case "3": b.Health = "과열"; break; case "4": b.Health = "수명 다함"; break; case "5": b.Health = "과전압"; break; case "7": b.Health = "저온"; break; }
            return b;
        }
        /// <summary>/proc/meminfo (KB → 바이트)</summary>
        public static Dictionary<string, long> MemInfo(string s)
        {
            var d = new Dictionary<string, long>(); foreach (Match m in Regex.Matches(s ?? "", @"^(\w+(?:\(\w+\))?):\s+(\d+)(?: kB)?", RegexOptions.Multiline)) d[m.Groups[1].Value] = L(m.Groups[2].Value) * 1024; return d;
        }
        /// <summary>/proc/stat → 전체와 코어마다</summary>
        public static Dictionary<string, CpuTicks> CpuStat(string s)
        {
            var d = new Dictionary<string, CpuTicks>();
            foreach (var l in LinesOf(s))
            {
                if (!l.StartsWith("cpu")) continue; var p = l.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries); if (p.Length < 5) continue;
                ulong tot = 0, idle = 0; for (int i = 1; i < p.Length && i <= 8; i++) { ulong v = (ulong)L(p[i]); tot += v; if (i == 4 || i == 5) idle += v; }
                d[p[0]] = new CpuTicks { Total = tot, Busy = tot - idle };
            }
            return d;
        }
        /// <summary>/proc/PID/stat 여러 줄 → pid 마다 (utime+stime, rss 쪽수)</summary>
        public static Dictionary<int, (ulong ticks, long rssPages, string comm)> PidStat(string s)
        {
            var d = new Dictionary<int, (ulong, long, string)>();
            foreach (var l in LinesOf(s))
            {
                int a = l.IndexOf('('), b = l.LastIndexOf(')'); if (a <= 0 || b < a) continue;
                if (!int.TryParse(l.Substring(0, a).Trim(), out int pid)) continue;
                var p = l.Substring(b + 1).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries); if (p.Length < 22) continue;
                d[pid] = ((ulong)L(p[11]) + (ulong)L(p[12]), L(p[21]), l.Substring(a + 1, b - a - 1));
            }
            return d;
        }
        /// <summary>ps -A -o PID,PPID,USER,S,RSS,NAME</summary>
        public static List<Proc> Ps(string s)
        {
            var r = new List<Proc>();
            foreach (var l in LinesOf(s))
            {
                var p = l.Trim().Split(new[] { ' ' }, 6, StringSplitOptions.RemoveEmptyEntries); if (p.Length < 6 || !int.TryParse(p[0], out int pid)) continue;
                r.Add(new Proc { Pid = pid, Ppid = (int)L(p[1]), User = p[2], State = p[3], Rss = L(p[4]) * 1024, Name = p[5].Trim() });
            }
            return r;
        }
        /// <summary>/proc/net/dev → lo · 가상 장치를 뺀 받은 · 보낸 바이트</summary>
        public static (long rx, long tx) NetDev(string s)
        {
            long rx = 0, tx = 0;
            foreach (Match m in Regex.Matches(s ?? "", @"^\s*([\w.\-]+):\s*(.+)$", RegexOptions.Multiline))
            {
                var n = m.Groups[1].Value; if (n == "lo" || n.StartsWith("dummy") || n.StartsWith("tun") || n.StartsWith("ip_vti") || n.StartsWith("sit") || n.StartsWith("ip6") || n.StartsWith("ifb")) continue;
                var p = m.Groups[2].Value.Split(new[] { ' ', '\r' }, StringSplitOptions.RemoveEmptyEntries); if (p.Length < 9) continue; rx += L(p[0]); tx += L(p[8]);
            }
            return (rx, tx);
        }
        /// <summary>dumpsys thermalservice 의 현재 온도 (이름, 값)</summary>
        public static List<(string name, double c)> Thermal(string s)
        {
            var r = new List<(string, double)>(); int cur = (s ?? "").IndexOf("Current temperatures from HAL", StringComparison.Ordinal); var body = cur >= 0 ? s.Substring(cur) : s ?? "";
            int end = body.IndexOf("Current cooling devices", StringComparison.Ordinal); if (end > 0) body = body.Substring(0, end);
            foreach (Match m in Regex.Matches(body, @"Temperature\{mValue=([-\d.]+), mType=(-?\d+), mName=([^,}]+)")) { var v = D(m.Groups[1].Value); if (v > 0 && v < 200 && !r.Any(x => x.Item1 == m.Groups[3].Value)) r.Add((m.Groups[3].Value.Trim(), v)); }
            return r;
        }
        /// <summary>logcat -v threadtime (연도가 붙은 것 · uid 가 붙은 것도)</summary>
        static readonly Regex LogRe = new Regex(@"^(?:\d{4}-)?(\d\d-\d\d) (\d\d:\d\d:\d\d\.\d+)\s+(?:\w+\s+)??(\d+)\s+(\d+) ([VDIWEFAS]) (.*?)\s*:(?: (.*))?$", RegexOptions.Compiled);
        public static LogLine Log(string l)
        {
            var m = LogRe.Match(l); if (!m.Success) return null;
            char lv = m.Groups[5].Value[0]; if (lv == 'A') lv = 'F';
            return new LogLine { Raw = l, Date = m.Groups[1].Value, Time = m.Groups[2].Value, Pid = (int)L(m.Groups[3].Value), Tid = (int)L(m.Groups[4].Value), Level = lv, Tag = m.Groups[6].Value.Trim(), Text = m.Groups[7].Value };
        }
        /// <summary>uiautomator dump 결과 (XML) → 나무</summary>
        public static UiNode Ui(string xml)
        {
            int i = (xml ?? "").IndexOf("<?xml", StringComparison.Ordinal); if (i < 0) i = (xml ?? "").IndexOf("<hierarchy", StringComparison.Ordinal); if (i < 0) return null;
            int e = xml.LastIndexOf("</hierarchy>", StringComparison.Ordinal); if (e < 0) return null;
            var doc = new System.Xml.XmlDocument { XmlResolver = null };
            var body = Regex.Replace(xml.Substring(i, e + 12 - i), @"&#(\d+);", m => { long c = L(m.Groups[1].Value); return c == 9 || c == 10 || c == 13 || (c >= 32 && c < 0xD800) || (c >= 0xE000 && c < 0xFFFE) || c > 0xFFFF ? m.Value : " "; });   // XML 이 허용하지 않는 글자
            doc.LoadXml(new string(body.Where(c => c >= 32 || c == '\n' || c == '\r' || c == '\t').ToArray()));
            UiNode Make(System.Xml.XmlNode x, UiNode p, int depth)
            {
                var n = new UiNode { Parent = p, Depth = depth };
                if (x.Attributes != null) foreach (System.Xml.XmlAttribute a in x.Attributes) n.A[a.Name] = a.Value;
                var b = Regex.Match(n["bounds"], @"\[(-?\d+),(-?\d+)\]\[(-?\d+),(-?\d+)\]"); if (b.Success) { n.X = (int)L(b.Groups[1].Value); n.Y = (int)L(b.Groups[2].Value); n.W = (int)L(b.Groups[3].Value) - n.X; n.H = (int)L(b.Groups[4].Value) - n.Y; }
                foreach (System.Xml.XmlNode c in x.ChildNodes) if (c.Name == "node") n.Kids.Add(Make(c, n, depth + 1));
                return n;
            }
            return Make(doc.DocumentElement, null, 0);
        }
        /// <summary>df -k 의 한 줄 (전체 · 사용 바이트)</summary>
        public static (long total, long used) Df(string s, string mount)
        {
            foreach (var l in LinesOf(s).Reverse()) { var p = l.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries); if (p.Length >= 6 && (p[p.Length - 1] == mount || mount == null) && L(p[1]) > 0) return (L(p[1]) * 1024, L(p[2]) * 1024); }
            return (0, 0);
        }
        /// <summary>wm size · wm density</summary>
        public static (int w, int h) WmSize(string s) { var m = Regex.Match(s ?? "", @"Override size: (\d+)x(\d+)"); if (!m.Success) m = Regex.Match(s ?? "", @"Physical size: (\d+)x(\d+)"); return m.Success ? ((int)L(m.Groups[1].Value), (int)L(m.Groups[2].Value)) : (0, 0); }
        /// <summary>ip -f inet addr / ip route 에서 Wi-Fi 주소 (wlan 우선)</summary>
        public static string WifiIp(string s)
        {
            string first = null, cur = "";
            foreach (var l in LinesOf(s))
            {
                var h = Regex.Match(l, @"^\d+: ([\w.\-]+)"); if (h.Success) cur = h.Groups[1].Value;
                var m = Regex.Match(l, @"inet (\d+\.\d+\.\d+\.\d+)"); if (!m.Success) { m = Regex.Match(l, @"dev (\S+).*\bsrc (\d+\.\d+\.\d+\.\d+)"); if (m.Success) { if (m.Groups[1].Value.StartsWith("wlan")) return m.Groups[2].Value; if (first == null && !m.Groups[1].Value.StartsWith("rmnet")) first = m.Groups[2].Value; } continue; }
                var ip = m.Groups[1].Value; if (ip.StartsWith("127.")) continue;
                if (cur.StartsWith("wlan") || cur.StartsWith("swlan") || cur.StartsWith("ap")) return ip;
                if (first == null && !cur.StartsWith("rmnet") && !cur.StartsWith("ccmni") && !cur.StartsWith("tun")) first = ip;
            }
            return first;
        }
        /// <summary>settings list: 이름=값 (값이 여러 줄이면 앞 항목에 붙임)</summary>
        public static List<(string k, string v)> KeyValues(string s)
        {
            var r = new List<(string k, string v)>();
            foreach (var l in LinesOf(s)) { var m = Regex.Match(l, @"^([\w.\-:/+ ]+?)=(.*)$"); if (m.Success) r.Add((m.Groups[1].Value, m.Groups[2].Value)); else if (r.Count > 0 && l.Length > 0) r[r.Count - 1] = (r[r.Count - 1].k, r[r.Count - 1].v + "\n" + l); }
            return r;
        }
        /// <summary>dumpsys package 에서 권한: (이름, 허용, 실행 중에 바꿀 수 있는지)</summary>
        public static List<(string name, bool granted, bool runtime)> Permissions(string s)
        {
            var r = new List<(string, bool, bool)>(); int mode = 0; bool user0 = false;
            foreach (var l in LinesOf(s))
            {
                var t = l.Trim();
                if (Regex.IsMatch(t, @"^User \d+:")) { user0 = t.StartsWith("User 0:"); mode = 0; }
                if (t == "install permissions:") { mode = 1; continue; }
                if (t == "runtime permissions:") { mode = 2; continue; }
                var m = Regex.Match(t, @"^([\w.\-]+): granted=(true|false)"); if (!m.Success) { if (mode != 0 && t.EndsWith(":") && !t.Contains("granted=")) mode = 0; continue; }
                if (mode == 1 || (mode == 2 && user0)) if (!r.Any(x => x.Item1 == m.Groups[1].Value)) r.Add((m.Groups[1].Value, m.Groups[2].Value == "true", mode == 2));
            }
            return r;
        }
        /// <summary>dumpsys package 의 액티비티 이름들 (패키지/클래스)</summary>
        public static List<string> Components(string s, string pkg) => Regex.Matches(s ?? "", @"\b" + Regex.Escape(pkg) + @"/[\w.$]+").Cast<Match>().Select(m => m.Value).Distinct().ToList();
        /// <summary>dumpsys activity activities 의 맨 앞 앱</summary>
        public static string TopActivity(string s)
        {
            var m = Regex.Match(s ?? "", @"(?:topResumedActivity|mResumedActivity|ResumedActivity|mCurrentFocus|mFocusedApp)\S*[=:].*?\s([\w.]+/[\w.$]+)"); return m.Success ? m.Groups[1].Value : "";
        }
        /// <summary>dumpsys SurfaceFlinger --latency: 최근 화면에 나온 시각들 (ns)</summary>
        public static List<long> Latency(string s)
        {
            var r = new List<long>(); foreach (var l in LinesOf(s).Skip(1)) { var p = l.Split('\t', ' ').Where(x => x.Length > 0).ToArray(); if (p.Length >= 3) { long t = L(p[1]); if (t > 0 && t < long.MaxValue / 2) r.Add(t); } } return r;
        }
        /// <summary>@webview_devtools_remote_123 · @chrome_devtools_remote (/proc/net/unix)</summary>
        public static List<string> DevSockets(string s) => Regex.Matches(s ?? "", @"@([\w.\-]*devtools_remote[\w.\-]*)").Cast<Match>().Select(m => m.Groups[1].Value).Distinct().ToList();
        /// <summary>'1.2.3.4', '1.2.3.4:5555', '[::1]:5555', 'host' → 주소:포트 (틀리면 null)</summary>
        public static string Address(string s, int defPort = 5555)
        {
            s = (s ?? "").Trim(); if (s.StartsWith("adb connect ")) s = s.Substring(12).Trim(); if (s.Length == 0 || s.Any(char.IsWhiteSpace)) return null;
            if (s.StartsWith("[")) { int e = s.IndexOf(']'); if (e < 0) return null; if (e == s.Length - 1) return s + ":" + defPort; return s[e + 1] == ':' && PortOk(s.Substring(e + 2)) ? s : null; }
            int c = s.IndexOf(':'); if (c < 0) return Regex.IsMatch(s, @"^[\w.\-]+$") ? s + ":" + defPort : null;
            if (s.IndexOf(':', c + 1) > 0) return "[" + s + "]:" + defPort;
            return Regex.IsMatch(s.Substring(0, c), @"^[\w.\-]+$") && PortOk(s.Substring(c + 1)) ? s : null;
        }
        public static bool PortOk(string s) => int.TryParse(s, out var p) && p > 0 && p < 65536;
        /// <summary>'1920x1080', '1920x1080/240', '/240', '' 만 허용</summary>
        public static bool DisplaySpec(string s) => Regex.IsMatch(s ?? "", @"^(\d{2,5}x\d{2,5})?(/\d{2,4})?$");
    }
}
