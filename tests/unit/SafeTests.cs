// 믿을 수 없는 쪽(기기 · 파일 · 같은 네트워크 · 웹 페이지)이 꾸며 낸 것을 받아도 괜찮은지.
// 꾸며 낸 기기는 가짜 adb 서버로 흉내 냄 (127.0.0.1 의 빈 포트. 실제 adb 서버 · 기기와는 이야기하지 않음)
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using NowKit;

namespace PhoneOnPc.Tests
{
    /// <summary>파일 목록과 내용을 마음대로 꾸며 내는 기기</summary>
    sealed class EvilPhone : IDisposable
    {
        readonly TcpListener _l = new TcpListener(IPAddress.Loopback, 0);
        /// <summary>폴더 → (이름, 폴더인가)</summary>
        public Dictionary<string, List<(string name, bool dir)>> Tree = new Dictionary<string, List<(string, bool)>>();
        public Func<string, byte[]> Content = p => Encoding.UTF8.GetBytes(p); public int? ListLen, DataLen, ShellLen; public bool Endless;
        public readonly List<string> Asked = new List<string>();
        public EvilPhone() { _l.Start(); Adb.Port = ((IPEndPoint)_l.LocalEndpoint).Port; Adb.ForgetFeatures("EVIL"); new Thread(() => { try { while (true) { var c = _l.AcceptTcpClient(); new Thread(() => { try { Talk(c.GetStream()); } catch { } c.Close(); }) { IsBackground = true }.Start(); } } catch { } }) { IsBackground = true }.Start(); }
        public void Dispose() => _l.Stop();
        static byte[] Take(Stream s, int n) { var b = new byte[n]; int o = 0; while (o < n) { int r = s.Read(b, o, n - o); if (r <= 0) throw new EndOfStreamException(); o += r; } return b; }
        static void Put(Stream s, string t) { var b = Encoding.UTF8.GetBytes(t); s.Write(b, 0, b.Length); }
        static byte[] I(int v) => BitConverter.GetBytes(v);
        void Talk(Stream s)
        {
            while (true)
            {
                var q = Encoding.UTF8.GetString(Take(s, Convert.ToInt32(Encoding.ASCII.GetString(Take(s, 4)), 16))); lock (Asked) Asked.Add(q); Put(s, "OKAY");
                if (q.EndsWith(":features")) { Put(s, "0008shell_v2"); return; }
                if (q.StartsWith("host:transport")) continue;
                if (q.StartsWith("shell")) { s.WriteByte(1); s.Write(I(ShellLen ?? 2), 0, 4); Put(s, "hi"); s.WriteByte(3); s.Write(I(1), 0, 4); s.WriteByte(0); Thread.Sleep(50); return; }
                if (q == "sync:") { Sync(s); return; }
            }
        }
        void Sync(Stream s)
        {
            while (true)
            {
                var id = Encoding.ASCII.GetString(Take(s, 4)); var p = Encoding.UTF8.GetString(Take(s, BitConverter.ToInt32(Take(s, 4), 0))); if (id == "QUIT") return; var k = p.TrimEnd('/');
                if (id == "STAT") { bool dir = Tree.ContainsKey(k) || Endless && k.EndsWith("d"); Put(s, "STAT"); s.Write(I(dir ? 0x41ED : 0x81A4), 0, 4); s.Write(I(dir ? 0 : Content(k).Length), 0, 4); s.Write(I(1), 0, 4); }
                else if (id == "LIST")
                {
                    var l = Endless ? new List<(string, bool)> { ("d", true) } : Tree.TryGetValue(k, out var t) ? t : new List<(string, bool)>();
                    foreach (var (n, d) in l) { var b = Encoding.UTF8.GetBytes(n); Put(s, "DENT"); s.Write(I(d ? 0x41ED : 0x81A4), 0, 4); s.Write(I(d ? 0 : 3), 0, 4); s.Write(I(1), 0, 4); s.Write(I(ListLen ?? b.Length), 0, 4); s.Write(b, 0, b.Length); }
                    Put(s, "DONE"); s.Write(new byte[16], 0, 16);
                }
                else if (id == "RECV") { var b = Content(k); Put(s, "DATA"); s.Write(I(DataLen ?? b.Length), 0, 4); s.Write(b, 0, b.Length); Put(s, "DONE"); s.Write(I(0), 0, 4); }
            }
        }
    }

    static class SafeTests
    {
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CommandLineToArgvW(string s, out int n);
        static string[] Argv(string line) { var p = CommandLineToArgvW(line, out int n); return Enumerable.Range(0, n).Select(i => Marshal.PtrToStringUni(Marshal.ReadIntPtr(p, i * IntPtr.Size))).ToArray(); }
        static string Zone(string f) { Safe_.Get(f, out var s); return s; }

        public static void Run()
        {
            Names(); Files(); Lengths(); Args(); Web(); Auto(); Bundles(); Update(); Report();
        }

        static void Names()
        {
            foreach (var (n, want) in new[] { ("a.txt", "a.txt"), ("..", "_"), (".", "_"), ("", "_"), ("   ", "_"), (@"..\..\x.exe", ".._.._x.exe"), ("../../x", ".._.._x"), (@"C:\Windows\x", "C__Windows_x"), ("a.exe ", "a.exe"), ("a.exe...", "a.exe"), ("a.txt:evil.exe", "a.txt_evil.exe"), ("con", "_con"), ("NUL.txt", "_NUL.txt"), ("com1.log", "_com1.log"), ("console.txt", "console.txt"), ("한글 이름.jpg", "한글 이름.jpg"), ("a\u0001b", "a_b") })
                T.Is(Safe.FileName(n), want, "file name [" + n + "]");
            var lng = Safe.FileName(new string('가', 400) + ".jpg"); T.True(lng.Length <= 200 && lng.EndsWith(".jpg"), "long name keeps its ending");
            // 이름의 끝을 꾸며 실행 파일을 그림처럼 보이게 하기
            foreach (var n in new[] { "a.exe", "a.EXE", "a.exe ", "a.exe.", "a.jpg.exe", "a.lnk", "a.url", "a.jse", "a.wsf", "a.msc", "a.pif", "a.cpl", "a.jar", "a.chm", "a.iso", "a.html", "a.svg", "a.docm", "a.xlsm", "a.settingcontent-ms", "a.application", "a.appref-ms", "a.msix", "a", "a.unknown", "a.txt\u202Egpj.exe", "a.py", "a.ps1xml", "a.scf", "a.library-ms", "a.search-ms", "a.diagcab" }) T.True(!Safe.CanOpen(n), "not opened directly: " + n);
            foreach (var n in new[] { "a.jpg", "A.PNG", "a.mp4", "a.pdf", "a.docx", "a.hwp", "a.txt", "a.zip" }) T.True(Safe.CanOpen(n), "opened: " + n);
            T.Is(Safe.Line("a\u001b]0;evil\u0007b\u202Ec\n"), "a\uFFFD]0;evil\uFFFDb\uFFFDc\uFFFD", "no console control"); T.Is(Safe.Line(new string('x', 500), 80).Length, 80, "short line");
            T.True(Safe.IsPicture(new byte[] { 0x89, 0x50, 0x4E, 0x47, 1 }) && Safe.IsPicture(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 }) && !Safe.IsPicture(new byte[] { 0xD7, 0xCD, 0xC6, 0x9A, 0, 0 }) && !Safe.IsPicture(new byte[] { 1, 0, 0, 0, 88, 0, 0, 0 }) && !Safe.IsPicture(new byte[0]) && !Safe.IsPicture(null), "pictures only, no WMF/EMF");
            T.Is(new Device { Serial = "x", Props = { ["ro.product.marketname"] = "Good\u001b[2J\" --record=x" } }.ModelName, "Good\uFFFD[2J\" --record=x", "device name without control characters");
        }

        static void Files()
        {
            int was = Adb.Port; var dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "testdata", "pull"); if (Directory.Exists(dir)) Directory.Delete(dir, true); var root = Path.Combine(dir, "here");
            using (var e = new EvilPhone())
            {
                e.Tree["/sdcard/D"] = new List<(string, bool)> { (".", true), ("..", true), (@"..\..\up.exe", false), ("../../up2.exe", false), ("run.exe ", false), ("A.txt", false), ("a.txt", false), ("NUL", false), ("sub", true), ("x:y.bat", false), ("photo.jpg", false) };
                e.Tree["/sdcard/D/sub"] = new List<(string, bool)> { ("in.txt", false) };
                var r = Transfer.Pull("EVIL", new[] { "/sdcard/D" }, root); T.Is(r.Errors.Count, 0, "pull errors " + string.Join(";", r.Errors));
                var got = Directory.GetFiles(dir, "*", SearchOption.AllDirectories).Select(f => f.Substring(root.Length + 1)).OrderBy(x => x, StringComparer.Ordinal).ToArray();
                T.Is(string.Join("|", got), string.Join("|", new[] { @"D\.._.._up.exe", @"D\A.txt", @"D\_NUL", @"D\a (2).txt", @"D\photo.jpg", @"D\run.exe", @"D\sub\in.txt", @"D\x_y.bat" }.OrderBy(x => x, StringComparer.Ordinal)), "stays in the folder, nothing overwritten");
                T.True(got.Length == 8 && File.ReadAllText(Path.Combine(root, @"D\A.txt")) == "/sdcard/D/A.txt" && File.ReadAllText(Path.Combine(root, @"D\a (2).txt")) == "/sdcard/D/a.txt", "both names kept");
                T.True(Zone(Path.Combine(root, @"D\run.exe")).Contains("ZoneId=3") && Zone(Path.Combine(root, @"D\x_y.bat")).Contains("ZoneId=3") && Zone(Path.Combine(root, @"D\photo.jpg")) == "", "programs are marked as coming from outside");
                lock (e.Asked) T.True(!e.Asked.Any(q => q.Contains("kill")), "never stops the server");
            }
            using (var e = new EvilPhone { Endless = true }) { string msg = ""; try { Transfer.Pull("EVIL", new[] { "/sdcard/d" }, root); } catch (AdbException ex) { msg = ex.Message; } T.True(msg.Contains("너무 깊"), "endless folders: " + msg); }
            Adb.Port = was; Directory.Delete(dir, true);
        }

        static void Lengths()
        {
            int was = Adb.Port; var d = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "testdata", "len");
            foreach (int bad in new[] { -1, int.MinValue, int.MaxValue })
            {
                using (var e = new EvilPhone { ListLen = bad }) { e.Tree["/x"] = new List<(string, bool)> { ("a", false) }; using (var y = new AdbSync("EVIL")) T.Throws(() => y.List("/x/"), "list length " + bad); }
                using (var e = new EvilPhone { DataLen = bad }) using (var y = new AdbSync("EVIL")) { Exception ex = null; try { y.Pull("/x/a", new MemoryStream()); } catch (Exception x) { ex = x; } T.True(ex is AdbException, "data length " + bad + " " + ex?.GetType().Name); }
                using (var e = new EvilPhone { ShellLen = bad }) { Exception ex = null; try { Adb.Shell("EVIL", "id"); } catch (Exception x) { ex = x; } T.True(ex is AdbException, "shell length " + bad + " " + ex?.GetType().Name); }
            }
            using (new EvilPhone()) T.Is(Adb.Shell("EVIL", "id").Out, "hi", "a normal answer still works");
            Adb.Port = was;
        }

        static void Args()
        {
            foreach (var a in new[] { "plain", "with space", @"end\", @"sp ace\", @"sp ace\\", @"q""uote", @"b\""s", @"b\\""s --record=C:\evil.mp4", @"\\\"" x", "tab\there", "", @"C:\a b\c.mp4", @"x \\"" --record=C:\x\Startup\a.mp4 """, "new\nline" })
            {
                var v = Argv("x.exe " + Kit.JoinArgs(new[] { "--serial=S", "--window-title=" + a, "--last" })); T.True(v.Length == 4 && v[2] == "--window-title=" + a && v[3] == "--last", "one argument stays one: " + a + " -> " + string.Join("|", v));
                v = Argv("x.exe " + Kit.Quote(a) + " z"); T.True(v.Length == 3 && v[1] == a, "quote " + a);
            }
            T.Is(Adb.Q("a'; rm -rf /; '"), @"'a'\''; rm -rf /; '\'''", "shell quoting");
            T.Is(Apps.Flags(new InstallOptions { User = "0; reboot" }, 35).Contains("reboot"), false, "user id is a number");
        }

        static void Web()
        {
            string H(string line, string origin, string host = "127.0.0.1:5000", string more = "Upgrade: websocket\r\n") => line + " HTTP/1.1\r\nHost: " + host + "\r\n" + more + (origin == null ? "" : "Origin: " + origin + "\r\n") + "\r\n"; const string G = "https://chrome-devtools-frontend.appspot.com", K = "0123abcd"; string R(string h) => WebInspect.Proxy.Rewrite(h, K);
            T.True(R(H("GET /0123abcd/devtools/page/AB", G))?.StartsWith("GET /devtools/page/AB HTTP/1.1\r\n") == true && !R(H("GET /0123abcd/devtools/page/AB", G)).Contains("Origin"), "developer tools get through");
            T.Is(R(H("GET /devtools/page/AB", G)), null, "without the secret"); T.Is(R(H("GET /wrong/devtools/page/AB", G)), null, "wrong secret"); T.Is(R(H("GET /0123abcd/json/list", G)), null, "no page list"); T.Is(R(H("GET /0123abcd/json/new?http://evil", null)), null, "no new pages");
            T.Is(R(H("GET /0123abcd/devtools/page/AB", null)), null, "request without Origin (an <img> of any web page)"); T.Is(R(H("GET /0123abcd/devtools/page/AB", "https://evil.example")), null, "other site"); T.Is(R(H("GET /0123abcd/devtools/page/AB", G + ".evil.example")), null, "look-alike site"); T.Is(R(H("GET /0123abcd/devtools/page/AB", G, "evil.example:5000")), null, "DNS rebinding"); T.Is(R(H("GET /0123abcd/devtools/page/AB", G, more: "")), null, "websocket only"); T.Is(WebInspect.Proxy.Rewrite(H("GET //devtools/page/AB", G), ""), null, "no empty secret");
            var p = new WebInspect.Page { Id = "AB-12", Front = "http://chrome-devtools-frontend.appspot.com/serve_rev/@abc/inspector.html?ws=evil", Port = 5, Key = K }; T.Is(WebInspect.DevTools(p), G + "/serve_rev/@abc/inspector.html?ws=127.0.0.1:5/0123abcd/devtools/page/AB-12", "address"); p.Front = G + "/x\" --load-extension=C:\\evil"; T.True(WebInspect.DevTools(p).StartsWith(G + "/serve_rev/@HEAD/"), "made-up address is not used"); p.Front = "https://evil.example/"; T.True(WebInspect.DevTools(p).StartsWith(G), "other site is not used"); p.Id = "x\" --gpu-launcher=calc"; T.Throws(() => WebInspect.DevTools(p), "made-up page id");
        }

        static void Auto()
        {
            var home = new Known { Id = "A", Addr = "192.168.0.10:5555", Net = "home" };
            T.True(Wireless.MayAuto(home, a => "home"), "same network"); T.True(!Wireless.MayAuto(home, a => "cafe"), "other network, same address"); T.True(!Wireless.MayAuto(home, a => ""), "unknown network"); T.True(!Wireless.MayAuto(new Known { Id = "A", Addr = "192.168.0.10:5555" }, a => ""), "old entry without a network"); T.True(!Wireless.MayAuto(new Known { Addr = "192.168.0.10:0", Net = "home" }, a => "home"), "wireless debugging goes by mDNS");
            T.True(Network.Id(new byte[] { 1, 2, 3, 4, 5, 6 }).Length == 16 && Network.Id(new byte[] { 1, 2, 3, 4, 5, 6 }) != Network.Id(new byte[] { 1, 2, 3, 4, 5, 7 }), "network id"); T.Is(Network.Of("not an address"), "", "no address"); T.Is(Network.Of("203.0.113.9:5555"), "", "not on this LAN");
            bool N(string a, string b, string m) => Network.SameNet(IPAddress.Parse(a), IPAddress.Parse(b), IPAddress.Parse(m)); T.True(N("192.168.0.2", "192.168.0.9", "255.255.255.0") && !N("192.168.0.2", "192.168.1.9", "255.255.255.0") && !N("192.168.0.2", "8.8.8.8", "0.0.0.0"), "same subnet");
            Kit.Set("wifi.known", null); Wireless.RememberPaired("adb-EXAMPLE77-a1b2c3", "192.168.0.7"); Wireless.RememberPaired("adb-EXAMPLE77-a1b2c3", "192.168.0.7"); T.True(Wireless.Saved().Count == 1 && Wireless.Saved()[0].Id == "EXAMPLE77" && Wireless.Saved()[0].Addr == "192.168.0.7:0", "paired device is known"); Kit.Set("wifi.known", null);
        }

        static void Bundles()
        {
            T.Is(Apps.ObbTo("Android/obb/com.a.b/main.1.com.a.b.obb"), "/sdcard/Android/obb/com.a.b/main.1.com.a.b.obb", "data file");
            foreach (var n in new[] { "Android/obb/../x.obb", "Android/obb/../../DCIM/x.obb", "Android/obb/com.a.b/../../x.obb", @"Android/obb/com.a.b/..\x.obb", "Android/obb/com.a.b/x.apk", "/Android/obb/com.a.b/x.obb", "Android/obb/com.a.b/..obb.obb", "Android/obb/x/y.obb", "", null }) T.Is(Apps.ObbTo(n), null, "data file elsewhere: " + n);
        }

        static void Update()
        {
            T.True(Updater.Ours("https://github.com/kgy9948/PhoneOnPc/releases/download/v1.0.0/PhoneOnPc-1.0.0-Setup.exe", "kgy9948/PhoneOnPc"), "own release");
            foreach (var u in new[] { null, "", "http://github.com/kgy9948/PhoneOnPc/releases/download/v1/a.exe", "https://evil.example/kgy9948/PhoneOnPc/releases/download/v1/a.exe", "https://github.com/evil/PhoneOnPc/releases/download/v1/a.exe", "https://github.com/kgy9948/PhoneOnPc/releases/download/../../../../evil/x/releases/download/v1/a.exe", "https://github.com.evil.example/kgy9948/PhoneOnPc/releases/download/a.exe", "file:///C:/a.exe" }) T.True(!Updater.Ours(u, "kgy9948/PhoneOnPc"), "not ours: " + u);
            var none = new ReleaseInfo { Tag = "", Ver = new Version(99, 0, 0), SetupUrl = "https://evil.example/a.exe", PortableUrl = "https://evil.example/a.zip", SetupSha = new string('a', 64), PortableSha = new string('a', 64) }; T.Throws(() => Updater.FetchAsync(none, null, CancellationToken.None).GetAwaiter().GetResult(), "a file from elsewhere is not fetched");
        }

        static void Report()
        {
            Kit.Set("wifi.known", new List<object> { MiniJson.O("id", "EXAMPLE55", "name", "My Phone", "addr", "192.168.0.5:5555", "last", "2027-01-01T00:00:00", "net", "abcd") }); Support.Hide = Wireless.Hide;
            var s = Support.Redact("{\"wifi.known\": [{\"id\": \"EXAMPLE55\", \"name\": \"My Phone\", \"addr\": \"192.168.0.5:5555\", \"net\": \"abcd\"}], \"nick.EXAMPLE55\": \"Mom\"} device 'ZY22' not found adb-QQ11-abcdef My Phone EXAMPLE55"); Support.Hide = null; Kit.Set("wifi.known", null);
            foreach (var w in new[] { "EXAMPLE55", "My Phone", "192.168", "Mom", "ZY22", "QQ11", "abcd\"" }) T.True(!s.Contains(w), "bug report hides " + w + ": " + s);
        }
    }

    static class Safe_
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFileW(string n, uint a, uint s, IntPtr x, uint h, uint f, IntPtr t);
        public static void Get(string f, out string s) { s = ""; using (var h = CreateFileW(f + ":Zone.Identifier", 0x80000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero)) if (!h.IsInvalid) using (var r = new StreamReader(new FileStream(h, FileAccess.Read))) s = r.ReadToEnd(); }
    }
}
