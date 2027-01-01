// 무선: 기억한 기기 · 자동으로 다시 연결 · 주변 찾기(mDNS) · QR 짝짓기 · USB → 무선
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using NowKit;

namespace PhoneOnPc
{
    public sealed class Known { public string Id = "", Name = "", Addr = ""; public DateTime Last; public bool Fixed => Addr.EndsWith(":5555");
        /// <summary>마지막으로 연결한 네트워크 (공유기의 주소를 섞어 만든 값. 모르면 빈칸)</summary>
        public string Net = ""; }

    public static class Wireless
    {
        // ── 기억한 주소 ──
        static readonly object L = new object();
        public static List<Known> Saved()
        {
            var r = new List<Known>(); if (Kit.GetRaw("wifi.known") is List<object> l) foreach (var x in l) r.Add(new Known { Id = MiniJson.Str(x, "id") ?? "", Name = MiniJson.Str(x, "name") ?? "", Addr = MiniJson.Str(x, "addr") ?? "", Net = MiniJson.Str(x, "net") ?? "", Last = DateTime.TryParse(MiniJson.Str(x, "last"), out var t) ? t : default });
            return r.Where(k => k.Addr.Length > 0).OrderByDescending(k => k.Last).ToList();
        }
        static void Store(IEnumerable<Known> l) => Kit.Set("wifi.known", l.Take(40).Select(k => (object)MiniJson.O("id", k.Id, "name", k.Name, "addr", k.Addr, "last", k.Last.ToString("s"), "net", k.Net)).ToList());
        /// <summary>무선으로 연결된 기기를 기억 (주소가 바뀌면 새 주소로)</summary>
        public static void Remember(Device d)
        {
            if (!d.Wireless || !Kit.GetBool("wifi.remember", true)) return;
            var addr = System.Text.RegularExpressions.Regex.IsMatch(d.Serial, @":\d+$") ? d.Serial : d.Ip != null ? d.Ip + ":0" : ""; if (addr.Length == 0) return;
            lock (L) { var l = Saved(); l.RemoveAll(k => k.Id == d.Id || k.Addr == addr); l.Insert(0, new Known { Id = d.Id, Name = d.Name, Addr = addr, Last = DateTime.Now, Net = Network.Of(addr) }); Store(l); }
            lock (_dismissed) _dismissed.Remove(addr);
        }
        /// <summary>명령줄로 짝지은 기기: 아직 연결한 적이 없어도 'connect' 가 알아보게 일련번호만 기억</summary>
        public static void RememberPaired(string guid, string ip)
        {
            var id = new MdnsService { Name = guid ?? "" }.Serial; if (id.Length == 0 || !Kit.GetBool("wifi.remember", true)) return;
            lock (L) { var l = Saved(); if (l.Any(k => k.Id == id)) return; l.Insert(0, new Known { Id = id, Name = id, Addr = ip + ":0", Last = DateTime.Now }); Store(l); }
        }
        /// <summary>버그 신고에 넣을 글에서 기기의 일련번호 · 이름을 가림</summary>
        public static string Hide(string s)
        {
            if (string.IsNullOrEmpty(s)) return s;
            s = Regex.Replace(s, @"(""(?:nick\.[^""]*|id|name|addr|net)""\s*:\s*"")[^""]*", "$1<device>"); s = Regex.Replace(s, @"""nick\.[^""]*""", "\"nick.<device>\""); s = Regex.Replace(s, @"(?<=device ')[^']+(?=')", "<device>"); s = Regex.Replace(s, @"\badb-[\w.\-]+", "<device>");
            foreach (var w in Saved().SelectMany(k => new[] { k.Id, k.Name }).Concat(Devices.All.SelectMany(d => new[] { d.Id, d.Serial, d.Name })).Where(w => w != null && w.Length >= 3).Distinct().OrderByDescending(w => w.Length)) s = s.Replace(w, "<device>");
            return s;
        }
        public static void Forget(Known k) { lock (L) Store(Saved().Where(x => x.Id != k.Id || x.Addr != k.Addr)); }
        static readonly HashSet<string> _dismissed = new HashSet<string>();
        /// <summary>사용자가 끊은 기기는 이번에 켜 있는 동안 저절로 다시 연결하지 않음</summary>
        public static void Disconnect(Device d) { lock (_dismissed) { _dismissed.Add(d.Serial); _dismissed.Add(d.Id); } Adb.Disconnect(d.Serial); }

        // ── 저절로 다시 연결 ──
        public static bool Auto { get => Kit.GetBool("wifi.auto", true); set => Kit.Set("wifi.auto", value); }
        static Timer _t; static int _busy;
        public static void Start() { if (_t == null && Adb.Only.Length == 0) _t = new Timer(_ => Try(), null, 2500, 20000); }
        public static void Stop() { _t?.Dispose(); _t = null; }
        static void Try()
        {
            if (!Auto || Devices.Version < 0 || Interlocked.Exchange(ref _busy, 1) == 1) return;
            try
            {
                var on = Devices.All; var near = Adb.Mdns();
                foreach (var k in Saved())
                {
                    if (_dismissed.Contains(k.Id) || _dismissed.Contains(k.Addr) || on.Any(d => d.Id == k.Id || d.Serial == k.Addr)) continue;
                    var m = near.FirstOrDefault(s => s.Tls && s.Serial == k.Id); var to = m != null ? m.Addr : MayAuto(k, Network.Of) && Reachable(k.Addr, 600) ? k.Addr : null; if (to == null) continue;
                    try { Adb.Connect(to); if (m == null && !Same(to, k.Id)) { Adb.Disconnect(to); lock (_dismissed) _dismissed.Add(k.Addr); Kit.Log("기억한 주소에 다른 기기가 있어 연결을 끊음"); continue; } Kit.Log("다시 연결함"); } catch (AdbException) { }
                }
            }
            catch { }
            finally { _busy = 0; }
        }
        /// <summary>5555 포트(옛 방식)는 암호화가 없고 상대가 누구인지도 확인되지 않음 → 지난번과 같은 네트워크에서만 저절로 연결.
        /// 카페 · 학교 Wi-Fi 에서 같은 IP 를 쓰는 남의 기계에 붙지 않게 함</summary>
        public static bool MayAuto(Known k, Func<string, string> net) => k.Fixed && k.Net.Length > 0 && net(k.Addr) == k.Net;
        static bool Same(string addr, string id) { for (int i = 0; i < 5; i++) { try { return Adb.Shell(addr, "getprop ro.serialno", 5000).Out.Trim() == id; } catch (Exception ex) when (ex is AdbException || ex is System.IO.IOException) { Thread.Sleep(600); } } return false; }
        public static bool Reachable(string addr, int ms)
        {
            try { int c = addr.LastIndexOf(':'); using (var t = new TcpClient()) { var a = t.BeginConnect(addr.Substring(0, c).Trim('[', ']'), int.Parse(addr.Substring(c + 1)), null, null); if (!a.AsyncWaitHandle.WaitOne(ms)) return false; t.EndConnect(a); return true; } } catch { return false; }
        }

        /// <summary>USB 로 꽂힌 기기를 무선(TCP 5555)으로: 주소를 읽고 → tcpip → 연결. 연결한 주소를 돌려줌</summary>
        public static string FromUsb(Device d, int port = 5555, Action<string> step = null)
        {
            var ip = Parse.WifiIp(Adb.Shell(d.Serial, "ip -f inet addr show 2>/dev/null || ip route").Out) ?? throw new AdbException(I18n.T("기기가 Wi-Fi 에 연결되어 있지 않습니다. 먼저 PC 와 같은 Wi-Fi 에 연결하세요."), "");
            step?.Invoke("기기를 무선 모드로 바꾸는 중"); Adb.TcpIp(d.Serial, port); var addr = ip + ":" + port;
            for (int i = 0; i < 12; i++) { Thread.Sleep(700); step?.Invoke("연결하는 중"); if (!Reachable(addr, 900)) continue; try { Adb.Connect(addr); return addr; } catch (AdbException) { if (i > 8) throw; } }
            throw new AdbException(I18n.F("{0} 에 연결하지 못했습니다. PC 와 기기가 같은 Wi-Fi 에 있는지 확인하세요.", addr), "");
        }

        /// <summary>'무선으로 바꾸기' 를 되돌림: 기기가 5555 포트를 닫고 USB 로만 받음</summary>
        public static void CloseTcp(Device d)
        {
            lock (_dismissed) { _dismissed.Add(d.Serial); _dismissed.Add(d.Id); } lock (L) Store(Saved().Where(k => k.Addr != d.Serial));
            try { Adb.Usb(d.Serial); } catch (Exception ex) when (ex is System.IO.IOException) { }   // 기기가 답하기 전에 ADB 를 다시 켜면서 끊기기도 함
            if (d.Wireless) try { Adb.Disconnect(d.Serial); } catch (AdbException) { }
        }

        // ── 주변 찾기 ──
        /// <summary>adb 서버가 찾은 것 + (서버가 못 하면) 직접 찾기</summary>
        public static List<MdnsService> Near()
        {
            var r = Adb.Mdns(); if (r.Count > 0 || Adb.MdnsCheck().StartsWith("mdns daemon version")) return r;
            return Mdns.Query(1500);
        }

        // ── QR 짝짓기 ──
        public sealed class Qr
        {
            public readonly string Name = "phoneonpc-" + Rand(8), Password = Rand(12);
            public string Text => "WIFI:T:ADB;S:" + Name + ";P:" + Password + ";;";
        }
        const string Abc = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnpqrstuvwxyz23456789";
        static string Rand(int n) { var b = new byte[n]; using (var g = RandomNumberGenerator.Create()) g.GetBytes(b); return new string(b.Select(x => Abc[x % Abc.Length]).ToArray()); }
        /// <summary>기기가 QR 을 읽을 때까지 기다렸다가 짝짓고 연결. step 으로 진행을 알림</summary>
        public static string RunQr(Qr q, Action<string> step, CancellationToken ct)
        {
            step("기기에서 QR 코드를 읽기를 기다리는 중");
            MdnsService m = null; while ((m = Near().FirstOrDefault(s => s.Pairing && s.Name == q.Name)) == null) if (ct.WaitHandle.WaitOne(900)) throw new OperationCanceledException(ct);
            step("짝짓는 중"); Adb.Pair(m.Addr, q.Password); step("짝지었습니다. 연결하는 중");
            return AfterPair(m.Ip, ct);
        }
        /// <summary>짝지은 뒤: 같은 IP 의 연결 서비스가 나타나면 연결 (서버가 저절로 연결했으면 그대로)</summary>
        public static string AfterPair(string ip, CancellationToken ct = default)
        {
            for (int i = 0; i < 14; i++)
            {
                ct.ThrowIfCancellationRequested();
                var d = Devices.All.FirstOrDefault(x => x.Ready && x.Wireless && (x.Serial.StartsWith(ip + ":") || x.Ip == ip)); if (d != null) return d.Serial;
                var c = Near().FirstOrDefault(s => s.Tls && s.Ip == ip); if (c != null) try { Adb.Connect(c.Addr); return c.Addr; } catch (AdbException) { }
                ct.WaitHandle.WaitOne(800);
            }
            throw new AdbException(I18n.T("짝짓기는 됐지만 연결 주소를 찾지 못했습니다. 기기의 무선 디버깅 화면에 보이는 'IP 주소 및 포트' 를 '주소로 연결' 에 넣으세요."), "");
        }
    }

    /// <summary>지금 어느 네트워크에 있는지 (공유기의 MAC 주소로. 값 자체는 저장하지 않고 섞은 값만)</summary>
    public static class Network
    {
        [System.Runtime.InteropServices.DllImport("iphlpapi.dll")] static extern int SendARP(uint dst, uint src, byte[] mac, ref int len);
        /// <summary>그 주소의 기기와 같은 랜에 있을 때 그 랜의 값. 알 수 없으면 빈칸</summary>
        public static string Of(string addr)
        {
            try
            {
                int c = addr.LastIndexOf(':'); if (!IPAddress.TryParse(c > 0 ? addr.Substring(0, c) : addr, out var ip) || ip.AddressFamily != AddressFamily.InterNetwork) return "";
                foreach (var n in NetworkInterface.GetAllNetworkInterfaces().Where(x => x.OperationalStatus == OperationalStatus.Up && x.NetworkInterfaceType != NetworkInterfaceType.Loopback))
                {
                    var p = n.GetIPProperties(); if (!p.UnicastAddresses.Any(u => u.Address.AddressFamily == AddressFamily.InterNetwork && SameNet(u.Address, ip, u.IPv4Mask))) continue;
                    foreach (var g in p.GatewayAddresses.Select(x => x.Address).Where(x => x.AddressFamily == AddressFamily.InterNetwork && !x.Equals(IPAddress.Any)))
                    { var mac = new byte[6]; int len = 6; if (SendARP(BitConverter.ToUInt32(g.GetAddressBytes(), 0), 0, mac, ref len) == 0 && len == 6 && mac.Any(b => b != 0)) return Id(mac); }
                }
            }
            catch { }
            return "";
        }
        public static bool SameNet(IPAddress a, IPAddress b, IPAddress mask) { byte[] x = a.GetAddressBytes(), y = b.GetAddressBytes(), m = mask.GetAddressBytes(); return m.Any(v => v != 0) && Enumerable.Range(0, 4).All(i => (x[i] & m[i]) == (y[i] & m[i])); }
        public static string Id(byte[] mac) { using (var h = SHA256.Create()) return BitConverter.ToString(h.ComputeHash(Encoding.ASCII.GetBytes("PhoneOnPc network ").Concat(mac).ToArray())).Replace("-", "").Substring(0, 16).ToLowerInvariant(); }
    }

    /// <summary>아주 작은 mDNS 찾기 (adb 서버의 찾기가 꺼져 있을 때)</summary>
    public static class Mdns
    {
        static readonly string[] Types = { "_adb-tls-pairing._tcp.local", "_adb-tls-connect._tcp.local", "_adb._tcp.local" };
        public static byte[] Ask()
        {
            var b = new List<byte> { 0, 0, 0, 0, 0, (byte)Types.Length, 0, 0, 0, 0, 0, 0 };
            foreach (var t in Types) { foreach (var p in t.Split('.')) { b.Add((byte)p.Length); b.AddRange(Encoding.ASCII.GetBytes(p)); } b.Add(0); b.AddRange(new byte[] { 0, 12, 0x80, 1 }); }   // PTR, 나에게만 답하라는 표시
            return b.ToArray();
        }
        static string Name(byte[] d, ref int i)
        {
            var s = new StringBuilder(); int jump = -1, guard = 0;
            while (i < d.Length && guard++ < 128) { int n = d[i++]; if (n == 0) break; if ((n & 0xC0) == 0xC0) { if (i >= d.Length) break; int to = (n & 0x3F) << 8 | d[i++]; if (jump < 0) jump = i; i = to; continue; } if (i + n > d.Length) break; if (s.Length > 0) s.Append('.'); s.Append(Encoding.UTF8.GetString(d, i, n)); i += n; }
            if (jump >= 0) i = jump; return s.ToString();
        }
        /// <summary>답 하나를 읽어 서비스 목록에 더함</summary>
        public static List<MdnsService> Read(byte[] d, string from)
        {
            var srv = new List<(string name, string host, int port)>(); var a = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); if (d.Length < 12) return new List<MdnsService>();
            int U(int p) => d[p] << 8 | d[p + 1]; int i = 12;
            for (int q = U(4); q > 0; q--) { Name(d, ref i); i += 4; }
            for (int r = U(6) + U(8) + U(10); r > 0 && i + 10 < d.Length; r--)
            {
                var n = Name(d, ref i); if (i + 10 > d.Length) break; int type = U(i), len = U(i + 8); i += 10; if (i + len > d.Length) break;
                if (type == 33 && len > 6) { int k = i + 6; srv.Add((n, Name(d, ref k), U(i + 4))); } else if (type == 1 && len == 4) a[n] = d[i] + "." + d[i + 1] + "." + d[i + 2] + "." + d[i + 3];
                i += len;
            }
            var l = new List<MdnsService>();
            foreach (var (name, host, port) in srv) { int c = name.IndexOf("._adb", StringComparison.Ordinal); if (c > 0) l.Add(new MdnsService { Name = name.Substring(0, c), Type = name.Substring(c + 1).Replace(".local", ""), Addr = (a.TryGetValue(host, out var ip) ? ip : from) + ":" + port }); }
            return l;
        }
        public static List<MdnsService> Query(int ms)
        {
            var r = new List<MdnsService>(); var socks = new List<UdpClient>(); var q = Ask(); var to = new IPEndPoint(IPAddress.Parse("224.0.0.251"), 5353);
            try
            {
                foreach (var n in NetworkInterface.GetAllNetworkInterfaces().Where(x => x.OperationalStatus == OperationalStatus.Up && x.SupportsMulticast && x.NetworkInterfaceType != NetworkInterfaceType.Loopback))
                    foreach (var u in n.GetIPProperties().UnicastAddresses.Where(x => x.Address.AddressFamily == AddressFamily.InterNetwork)) try { var c = new UdpClient(new IPEndPoint(u.Address, 0)); c.Send(q, q.Length, to); socks.Add(c); } catch (SocketException) { }
                var end = DateTime.Now.AddMilliseconds(ms);
                while (DateTime.Now < end) { bool any = false; foreach (var c in socks) while (c.Available > 0) { any = true; var ep = new IPEndPoint(IPAddress.Any, 0); byte[] d; try { d = c.Receive(ref ep); } catch (SocketException) { break; } try { foreach (var s in Read(d, ep.Address.ToString())) if (!r.Any(x => x.Name == s.Name && x.Type == s.Type)) r.Add(s); } catch (IndexOutOfRangeException) { } } if (!any) Thread.Sleep(30); }
            }
            finally { foreach (var c in socks) c.Close(); }
            return r;
        }
    }
}
