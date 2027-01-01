// 명령줄: PhoneOnPc <명령> … [-s 기기] [--json]
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using NowKit;

namespace PhoneOnPc
{
    internal static partial class Program
    {
        static string _want; static readonly CancellationTokenSource Stop_ = new CancellationTokenSource();
        static int CliMain(string[] argv)
        {
            Cli.Begin(); I18n.Init(Kit.Get("lang", "auto"));
            // shell · logcat 뒤의 글은 기기로 그대로 가야 하므로 우리 옵션은 그 앞에서만 읽음
            int cut = Array.FindIndex(argv, x => x == "shell" || x == "logcat"); var head = Cli.Parse(cut >= 0 ? argv.Take(cut + 1).ToArray() : argv); var a = head.Concat(cut >= 0 ? argv.Skip(cut + 1) : new string[0]).ToList();
            if (cut >= 0 && cut + 1 < argv.Length && argv.Skip(cut + 1).Contains("--json")) { a.Remove("--json"); Cli.Json = true; }
            _want = Cli.Opt(a, "-s") ?? Cli.Opt(a, "--serial") ?? Environment.GetEnvironmentVariable("ANDROID_SERIAL"); string cmd = a.Count > 0 ? a[0].ToLowerInvariant() : "help"; if (a.Count > 0) a.RemoveAt(0);
            Console.CancelKeyPress += (s, e) => { e.Cancel = true; Stop_.Cancel(); };
            try
            {
                switch (cmd)
                {
                    case "devices": case "ls-devices": return DevicesCmd();
                    case "connect": return ConnectCmd(a); case "disconnect": return DisconnectCmd(a); case "pair": return PairCmd(a); case "wireless": case "tcpip": return WirelessCmd(a); case "discover": case "mdns": return DiscoverCmd(); case "usb": { var d = One(false); Wireless.CloseTcp(d); return Done(); }
                    case "mirror": case "view": return MirrorCmd(a, false); case "record": return MirrorCmd(a, true);
                    case "ls": return Ls(a); case "push": return Push(a); case "pull": return Pull(a); case "rm": return Rm(a); case "mkdir": return Say(Adb.Sh(One().Serial, "mkdir -p " + string.Join(" ", Need(a, 1, "mkdir <폴더>").Select(Adb.Q))));
                    case "install": return InstallCmd(a); case "uninstall": return UninstallCmd(a); case "apps": case "packages": return AppsCmd(a); case "extract": return ExtractCmd(a);
                    case "launch": Apps.Launch(One().Serial, Need(a, 1, "launch <패키지>")[0]); return Done(); case "stop": Apps.Stop(One().Serial, Need(a, 1, "stop <패키지>")[0]); return Done(); case "clear": { var p = Need(a, 1, "clear <패키지>")[0]; if (!Cli.Confirm(I18n.F("{0} 의 데이터를 모두 지울까요?", p))) return 1; Apps.Clear(One().Serial, p); return Done(); }
                    case "enable": case "disable": Apps.Enable(One().Serial, Need(a, 1, cmd + " <패키지>")[0], cmd == "enable"); return Done();
                    case "shell": return ShellCmd(a); case "logcat": case "log": return LogCmd(a); case "screenshot": case "shot": return ShotCmd(a); case "ui": return UiCmd(a);
                    case "tap": { var w = Need(a, 2, "tap <X> <Y>"); Act.Tap(One().Serial, Num(w[0]), Num(w[1])); return Done(); } case "swipe": { var w = Need(a, 4, "swipe <X1> <Y1> <X2> <Y2> [ms]"); Act.Swipe(One().Serial, Num(w[0]), Num(w[1]), Num(w[2]), Num(w[3]), w.Count > 4 ? Num(w[4]) : 300); return Done(); }
                    case "text": Act.Text(One().Serial, string.Join(" ", Need(a, 1, "text <글자>"))); return Done(); case "key": { int k = Act.KeyCode(Need(a, 1, "key <이름>")[0]); if (k < 0) { Cli.Err(I18n.T("모르는 단추 이름입니다.") + " " + string.Join(", ", Act.Keys.Select(x => x.name))); return 2; } Act.Key(One().Serial, k); return Done(); }
                    case "open": Act.Url(One().Serial, Need(a, 1, "open <주소>")[0]); return Done(); case "clip": { var s = One().Serial; if (a.Count > 0) { Act.SetClip(s, string.Join(" ", a)); return Done(); } var t = Act.GetClip(s); if (Cli.Json) Cli.JsonOut(MiniJson.O("text", t)); else Console.WriteLine(t); return 0; }
                    case "info": return InfoCmd(); case "props": return PropsCmd(a); case "monitor": case "top": return MonitorCmd(a);
                    case "forward": case "reverse": return PortCmd(cmd, a); case "reboot": return RebootCmd(a); case "bugreport": return BugCmd(a); case "backup": return BackupCmd(a); case "restore": return RestoreCmd(a);
                    case "run": return RunCmd(a); case "macros": { var l = Script.Names(); if (Cli.Json) Cli.JsonOut(l); else foreach (var n in l) Console.WriteLine(n); return 0; }
                    case "server": return ServerCmd(a); case "version": if (Cli.Json) Cli.JsonOut(MiniJson.O("version", Kit.Version, "scrcpy", Tools.ScrcpyVersion, "adbServer", Adb.ServerVersion())); else Cli.Out("PhoneOnPc " + Kit.Version + "  (scrcpy " + Tools.ScrcpyVersion + ")"); return 0; case "help": Help(); return 0;
                    default: Cli.Err(I18n.F("알 수 없는 명령: {0}", cmd)); Help(); return 2;
                }
            }
            catch (UsageException ex) { Cli.Err(I18n.T("쓰는 법") + ": PhoneOnPc " + I18n.T(ex.Message)); return 2; }
            catch (OperationCanceledException) { Cli.ProgressEnd(); Cli.Err(I18n.T("멈췄습니다.")); return 130; }
            catch (Exception ex) { Cli.ProgressEnd(); var e = ex.GetBaseException(); var msg = e is AdbException ? e.Message : e is EndOfStreamException || e is IOException && e.InnerException is System.Net.Sockets.SocketException ? I18n.T("기기 연결이 끊겼습니다.") : e.Message; if (Cli.Json) Cli.JsonOut(MiniJson.O("ok", false, "error", msg, "raw", (e as AdbException)?.Raw ?? "")); else Cli.Err(msg); return 1; }
        }
        sealed class UsageException : Exception { public UsageException(string s) : base(s) { } }
        static List<string> Need(List<string> a, int n, string use) { if (a.Count < n) throw new UsageException(use); return a; }
        static int Num(string s) => int.TryParse(s, out var v) ? v : throw new UsageException(I18n.F("숫자가 아닙니다: {0}", s));
        static int Done() { if (Cli.Json) Cli.JsonOut(MiniJson.O("ok", true)); return 0; } static int Say(string s) { if (Cli.Json) return Done(); if (s.Length > 0) Cli.Out(s.TrimEnd()); return 0; }

        /// <summary>쓸 기기: -s 로 고른 것(일련번호 · 이름 · 주소 앞부분) 또는 하나뿐인 것. 여러 대면 고르라고 알림</summary>
        static Device One(bool load = true)
        {
            var l = Devices.Once(false); var ready = l.Where(d => d.Ready).ToList(); Device d;
            if (_want != null) { d = l.FirstOrDefault(x => x.Serial == _want); if (d == null) { foreach (var x in ready) if (!x.Loaded) try { Devices.Load(x); } catch { } var m = ready.Where(x => x.Id == _want || string.Equals(x.Name, _want, StringComparison.OrdinalIgnoreCase) || x.Serial.StartsWith(_want)).ToList(); if (m.Count > 1) throw new AdbException(I18n.F("'{0}' 에 맞는 기기가 여러 대입니다. 일련번호를 끝까지 쓰세요.", _want), ""); d = m.FirstOrDefault() ?? throw new AdbException(I18n.F("기기를 찾지 못했습니다: {0}", _want), ""); } }
            else { if (ready.Count == 0) throw new AdbException(l.Count > 0 ? I18n.T(Explain.State(l[0].State).help) : I18n.T("연결된 기기가 없습니다."), ""); if (ready.Count > 1) throw new AdbException(I18n.T("기기가 여러 대입니다. -s 로 고르세요:") + " " + string.Join(", ", ready.Select(x => x.Serial)), ""); d = ready[0]; }
            if (!d.Ready) throw new AdbException(I18n.T(Explain.State(d.State).help), d.State); if (load && !d.Loaded) Devices.Load(d); return d;
        }
        static Action<string, long, long> Bar() { int last = 0; return (n, x, t) => { int now = Environment.TickCount; if (now - last < 120 && x < t) return; last = now; if (!Cli.Json) Cli.Progress((t > 0 ? (100 * x / t) + "%  " : "") + n + (t > 0 ? "  " + Kit.Size(x) + " / " + Kit.Size(t) : "")); }; }

        static int DevicesCmd()
        {
            var l = Devices.Once(); if (Cli.Json) { Cli.JsonOut(l.Select(d => d.Json()).ToList()); return 0; } if (l.Count == 0) { Cli.Out("연결된 기기가 없습니다."); return 0; }
            Cli.Table(new[] { "이름", "상태", "연결 방법", "Android", "배터리", "일련번호" }, l.Select(d => (IList<string>)new[] { d.Name, I18n.T(Explain.State(d.State).label), I18n.T(d.Link), d.Android, d.Battery.Level >= 0 ? d.Battery.Level + "%" : "", d.Serial })); foreach (var d in l.Where(d => !d.Ready)) { var h = Explain.State(d.State).help; if (h.Length > 0) Cli.Err(d.Serial + ": " + I18n.T(h)); } return 0;
        }
        static int ConnectCmd(List<string> a)
        {
            Adb.EnsureServer(); if (a.Count == 0) { int n = 0; var mine = new HashSet<string>(Wireless.Saved().Select(k => k.Id)); foreach (var m in Wireless.Near().Where(x => x.Tls)) if (!mine.Contains(m.Serial)) Cli.Err(I18n.F("모르는 기기라 건너뜀: {0}", Safe.Line(m.Serial + "  " + m.Addr))); else try { Adb.Connect(m.Addr); n++; Cli.Out(I18n.F("{0} 연결됨", m.Serial)); } catch (AdbException ex) { Cli.Err(m.Serial + ": " + ex.Message); } foreach (var k in Wireless.Saved().Where(k => k.Fixed && (k.Net.Length == 0 || Wireless.MayAuto(k, Network.Of)) && Wireless.Reachable(k.Addr, 700))) try { Adb.Connect(k.Addr); n++; Cli.Out(I18n.F("{0} 연결됨", k.Name)); } catch (AdbException ex) { Cli.Err(k.Name + ": " + ex.Message); } if (n == 0) { Cli.Err(I18n.T("연결할 기기를 찾지 못했습니다. PhoneOnPc connect <주소> 로 직접 연결하세요.")); return 1; } return Done(); }
            var ad = Parse.Address(a[0]) ?? throw new UsageException("connect <IP[:포트]>"); Adb.Connect(ad); if (Cli.Json) Cli.JsonOut(MiniJson.O("ok", true, "serial", ad)); else Cli.Out(I18n.F("{0} 연결됨", ad)); return 0;
        }
        static int DisconnectCmd(List<string> a) { var ad = Need(a, 1, "disconnect <IP[:포트]>")[0]; Adb.Disconnect(Parse.Address(ad) ?? ad); return Done(); }
        static int PairCmd(List<string> a)
        {
            Adb.EnsureServer(); if (a.Count == 0 || a[0] == "qr" || a[0] == "--qr")
            {
                var q = new Wireless.Qr(); using (var g = new QRCoder.QRCodeGenerator()) using (var d = g.CreateQrCode(q.Text, QRCoder.QRCodeGenerator.ECCLevel.L)) { var m = d.ModuleMatrix; var b = new StringBuilder(); for (int y = 0; y < m.Count; y += 2) { for (int x = 0; x < m.Count; x++) { bool t = m[y][x], u = y + 1 < m.Count && m[y + 1][x]; b.Append(t && u ? ' ' : t ? '▄' : u ? '▀' : '█'); } b.Append('\n'); } Console.Write(b); }
                Cli.Out("휴대폰 › 개발자 옵션 › 무선 디버깅 › 'QR 코드로 기기 페어링' 으로 비추세요. (Ctrl+C 로 그만두기)"); var sr = Wireless.RunQr(q, s => Cli.Out(s), Stop_.Token); Cli.Out(I18n.F("{0} 연결됨", sr)); return 0;
            }
            var ad = Parse.Address(a[0], 0); var code = a.Count > 1 ? a[1] : null; if (ad == null || ad.EndsWith(":0")) throw new UsageException("pair <IP:포트> <6자리 코드>  |  pair qr"); if (code == null) { Console.Write(I18n.T("페어링 코드") + ": "); code = Console.In.ReadLine()?.Trim() ?? ""; } if (code.Length != 6 || !code.All(char.IsDigit)) throw new UsageException("pair <IP:포트> <6자리 코드>  |  pair qr");
            var id = Adb.Pair(ad, code); Wireless.RememberPaired(id, ad.Substring(0, ad.LastIndexOf(':'))); if (Cli.Json) Cli.JsonOut(MiniJson.O("ok", true, "guid", id)); else Cli.Out(I18n.T("짝지었습니다. 이제 PhoneOnPc connect 로 연결하세요.")); return 0;
        }
        static int WirelessCmd(List<string> a) { var d = One(); if (d.Wireless) { Cli.Out("이미 무선으로 연결되어 있습니다."); return 0; } var ad = Wireless.FromUsb(d, a.Count > 0 ? Num(a[0]) : 5555, s => Cli.Out(s)); if (Cli.Json) Cli.JsonOut(MiniJson.O("ok", true, "serial", ad)); else Cli.Out(I18n.F("{0} 로 연결했습니다. 이제 케이블을 뽑아도 됩니다.", ad)); return 0; }
        static int DiscoverCmd() { Adb.EnsureServer(); var l = Wireless.Near(); if (Cli.Json) Cli.JsonOut(l.Select(m => (object)MiniJson.O("name", m.Name, "type", m.Type, "address", m.Addr, "serial", m.Serial)).ToList()); else if (l.Count == 0) Cli.Out("무선 디버깅을 켠 기기가 보이지 않습니다."); else Cli.Table(new[] { "일련번호", "주소", "상태" }, l.Select(m => (IList<string>)new[] { m.Serial, m.Addr, I18n.T(m.Pairing ? "짝짓기를 기다리는 기기" : "연결할 수 있음") })); return 0; }

        static int MirrorCmd(List<string> a, bool rec)
        {
            var name = Cli.Opt(a, "--preset"); if (a.Count > 0 && a[0] == "presets") { foreach (var p in Presets.BuiltIn.Concat(Presets.Own())) Console.WriteLine(p.Own ? p.Name : I18n.T(p.Name) + "  —  " + I18n.T(p.Desc)); return 0; }
            var o = name != null ? (Presets.Find(name) ?? throw new AdbException(I18n.F("없는 설정: {0}", name), "")).O.Clone() : Presets.Last; if (rec) { o.Record = true; if (a.Count > 0 && !a[0].StartsWith("-")) { o.RecordFile = Path.GetFullPath(a[0]); var x = Path.GetExtension(o.RecordFile).TrimStart('.').ToLowerInvariant(); if (x.Length > 0) o.RecordFormat = x; a.RemoveAt(0); } if (Cli.Flag(a, "--no-window")) o.NoWindow = true; } var tl = Cli.Opt(a, "--time"); if (tl != null) o.TimeLimit = Num(tl); if (a.Count > 0) o.Extra = (o.Extra + " " + Kit.JoinArgs(a)).Trim();
            var d = One(); var s = MirrorSession.Run(d, o); if (!Cli.Json) s.Line += l => Console.WriteLine(l); using (Stop_.Token.Register(s.Stop)) s.P.WaitForExit(); bool ok = s.P.ExitCode == 0; if (Cli.Json) Cli.JsonOut(MiniJson.O("ok", ok, "file", s.File ?? "", "error", ok ? "" : s.Why())); else if (!ok) Cli.Err(s.Why()); else if (s.File != null) Cli.Out(I18n.F("녹화를 저장했습니다: {0}", s.File)); return ok ? 0 : 1;
        }
        static int Ls(List<string> a) { var dir = a.Count > 0 ? a[0] : "/sdcard"; var d = One(false); using (var y = new AdbSync(d.Serial)) { var st = y.Stat(dir); if (!st.Exists) throw new AdbException("No such file or directory"); var l = st.IsDir ? y.List(dir.TrimEnd('/') + "/") : new List<RFile> { st }; l = l.OrderBy(x => x.IsDir ? 0 : 1).ThenBy(x => x.Name).ToList(); if (Cli.Json) Cli.JsonOut(l.Select(f => (object)MiniJson.O("name", f.Name, "dir", f.IsDir, "link", f.IsLink, "size", f.Size, "time", f.Time.ToString("s"), "mode", f.Perm)).ToList()); else foreach (var f in l) Console.WriteLine(f.Perm + "  " + (f.IsDir ? "" : Kit.Size(f.Size)).PadLeft(9) + "  " + f.Time.ToString("yyyy-MM-dd HH:mm") + "  " + Safe.Line(f.Name) + (f.IsDir ? "/" : "")); } return 0; }
        static int Sum(Transfer.Sum s) { Cli.ProgressEnd(); if (Cli.Json) Cli.JsonOut(MiniJson.O("ok", s.Errors.Count == 0, "files", s.Files, "bytes", s.Bytes, "errors", s.Errors)); else { Cli.Out(I18n.F("{0}개, {1}", s.Files, Kit.Size(s.Bytes))); foreach (var e in s.Errors) Cli.Err(e); } return s.Errors.Count == 0 ? 0 : 1; }
        static int Push(List<string> a) { Need(a, 1, "push <PC 파일…> [기기 폴더]"); var to = a.Count > 1 ? a[a.Count - 1] : "/sdcard/Download"; if (a.Count > 1) a.RemoveAt(a.Count - 1); return Sum(Transfer.Push(One(false).Serial, a, to, Bar(), Stop_.Token)); }
        static int Pull(List<string> a) { Need(a, 1, "pull <기기 파일…> [PC 폴더]"); var to = a.Count > 1 ? a[a.Count - 1] : "."; if (a.Count > 1) a.RemoveAt(a.Count - 1); return Sum(Transfer.Pull(One(false).Serial, a, Path.GetFullPath(to), Bar(), Stop_.Token)); }
        static int Rm(List<string> a) { Need(a, 1, "rm <기기 파일…>"); var d = One(); if (!Cli.Confirm(I18n.F("{0} 에서 {1}개를 지울까요?", d.Name, a.Count) + " " + I18n.T("휴지통이 없어 되돌릴 수 없습니다."))) return 1; Adb.Sh(d.Serial, "rm -r " + string.Join(" ", a.Select(Adb.Q)), 120000); return Done(); }
        static int InstallCmd(List<string> a)
        {
            var o = new InstallOptions { Downgrade = Cli.Flag(a, "--downgrade") | Cli.Flag(a, "-d"), Grant = Cli.Flag(a, "--grant") | Cli.Flag(a, "-g"), LowTarget = Cli.Flag(a, "--low-target") }; bool split = Cli.Flag(a, "--split"); Need(a, 1, "install <apk · xapk · apkm · apks…> [--split] [--downgrade] [--grant] [--low-target]"); var d = One(); foreach (var f in a) if (!File.Exists(f)) throw new AdbException(I18n.F("파일이 없습니다: {0}", f), "");
            var bad = new List<string>(); int ok = 0; foreach (var set in split ? new List<List<string>> { a } : a.Select(x => new List<string> { x }).ToList()) try { Apps.Install(d, set, o, Bar(), Stop_.Token); ok++; } catch (AdbException ex) { bad.Add(Path.GetFileName(set[0]) + ": " + ex.Message); }
            Cli.ProgressEnd(); if (Cli.Json) Cli.JsonOut(MiniJson.O("ok", bad.Count == 0, "installed", ok, "errors", bad)); else { if (ok > 0) Cli.Out(I18n.F("앱 {0}개를 설치했습니다.", ok)); foreach (var b in bad) Cli.Err(b); } return bad.Count == 0 ? 0 : 1;
        }
        static int UninstallCmd(List<string> a) { bool keep = Cli.Flag(a, "--keep") | Cli.Flag(a, "-k"); Need(a, 1, "uninstall <패키지> [--keep]"); var d = One(); if (!Cli.Confirm(I18n.F("{0} 에서 {1} 을(를) 제거할까요?", d.Name, a[0]))) return 1; Apps.Uninstall(d.Serial, a[0], keep); return Done(); }
        static int AppsCmd(List<string> a) { bool sys = Cli.Flag(a, "--system"), all = Cli.Flag(a, "--all"), off = Cli.Flag(a, "--disabled"); var l = Apps.List(One(false).Serial).Where(x => off ? !x.Enabled : all || x.System == sys).Where(x => a.Count == 0 || x.Name.IndexOf(a[0], StringComparison.OrdinalIgnoreCase) >= 0 || x.Package.IndexOf(a[0], StringComparison.OrdinalIgnoreCase) >= 0).OrderBy(x => x.Name).ToList(); if (Cli.Json) Cli.JsonOut(l.Select(x => x.Json()).ToList()); else Cli.Table(new[] { "앱", "패키지", "버전", "크기" }, l.Select(x => (IList<string>)new[] { Safe.Line(x.Name, 80) + (x.Enabled ? "" : " (" + I18n.T("꺼짐") + ")"), x.Package, Safe.Line(x.Version, 40), Kit.Size(x.Size) })); return 0; }
        static int ExtractCmd(List<string> a) { Need(a, 1, "extract <패키지> [폴더]"); var s = One(false).Serial; var app = Apps.List(s).FirstOrDefault(x => x.Package == a[0]) ?? throw new AdbException(I18n.F("설치되지 않은 앱: {0}", a[0]), ""); var f = Apps.Extract(s, app, Path.GetFullPath(a.Count > 1 ? a[1] : "."), Bar(), Stop_.Token); Cli.ProgressEnd(); if (Cli.Json) Cli.JsonOut(MiniJson.O("ok", true, "file", f)); else Cli.Out(f); return 0; }
        static int ShellCmd(List<string> a)
        {
            var d = One(false); if (a.Count == 0) { return Interactive(d); } var r = Adb.Shell(d.Serial, string.Join(" ", a), 0, null, Stop_.Token); if (Cli.Json) { Cli.JsonOut(MiniJson.O("code", r.Code, "stdout", r.Out, "stderr", r.Err)); return r.Code; } Console.Out.Write(r.Out); Console.Error.Write(r.Err); return r.Code;
        }
        /// <summary>대화형 셸: 줄 단위로 주고받음 (화면 전체를 쓰는 프로그램은 창의 터미널에서)</summary>
        static int Interactive(Device d)
        {
            using (var c = Adb.Open(d.Serial, Adb.Has(d.Serial, "shell_v2") ? "shell,v2,raw:sh -i 2>&1" : "shell:")) using (Stop_.Token.Register(c.Dispose))
            {
                bool v2 = Adb.Has(d.Serial, "shell_v2"); c.Timeout = 0; var t = new Thread(() => { try { string l; while ((l = Console.In.ReadLine()) != null) { var b = Encoding.UTF8.GetBytes(l + "\n"); if (v2) { var h = new byte[5 + b.Length]; BitConverter.GetBytes(b.Length).CopyTo(h, 1); b.CopyTo(h, 5); c.Write(h); } else c.Write(b); } if (v2) c.Write(new byte[] { 4, 0, 0, 0, 0 }); } catch { } }) { IsBackground = true }; t.Start(); var dec = Encoding.UTF8.GetDecoder(); var ch = new char[1 << 16];
                try { while (true) { byte[] p; if (v2) { var h = c.Read(5); p = c.Read(BitConverter.ToInt32(h, 1)); if (h[0] == 3) return p.Length > 0 ? p[0] : 0; } else { var b = new byte[4096]; int n = c.S.Read(b, 0, b.Length); if (n <= 0) return 0; p = b.Take(n).ToArray(); } if (ch.Length < p.Length) ch = new char[p.Length]; Console.Write(ch, 0, dec.GetChars(p, 0, p.Length, ch, 0)); } } catch (EndOfStreamException) { return 0; } catch (Exception) when (Stop_.IsCancellationRequested) { return 130; }
            }
        }
        static int LogCmd(List<string> a)
        {
            var pkg = Cli.Opt(a, "--app"); var lv = Cli.Opt(a, "--level", "V").ToUpperInvariant(); var find = Cli.Opt(a, "--find"); int n = Num(Cli.Opt(a, "-n", "0")); bool dump = Cli.Flag(a, "-d") || Cli.Flag(a, "--dump"); var s = One(false).Serial; HashSet<int> pids = null; if (pkg != null) { pids = new HashSet<int>(Parse.LinesOf(Adb.Shell(s, "ps -A -o PID,NAME").Out).Select(x => x.Trim().Split(new[] { ' ' }, 2)).Where(x => x.Length == 2 && (x[1].Trim() == pkg || x[1].Trim().StartsWith(pkg + ":"))).Select(x => (int)Parse.L(x[0]))); if (pids.Count == 0) throw new AdbException(I18n.F("지금 돌고 있지 않은 앱입니다: {0}", pkg), ""); } int min = Math.Max(0, "VDIWEF".IndexOf(lv[0])), got = 0;
            using (var ct = CancellationTokenSource.CreateLinkedTokenSource(Stop_.Token)) Adb.Lines(s, "logcat -v threadtime" + (dump ? " -d" : n > 0 ? "" : " -T 200") + (a.Count > 0 ? " " + string.Join(" ", a.Select(Adb.Q)) : ""), x => { var l = Parse.Log(x); if (l == null) return; if ("VDIWEF".IndexOf(l.Level) < min || pids != null && !pids.Contains(l.Pid) || find != null && x.IndexOf(find, StringComparison.OrdinalIgnoreCase) < 0) return; if (Cli.Json) Cli.JsonOut(MiniJson.O("time", l.Date + " " + l.Time, "pid", l.Pid, "tid", l.Tid, "level", l.Level.ToString(), "tag", l.Tag, "text", l.Text)); else Console.WriteLine(Safe.Line(x, 8000)); if (n > 0 && ++got >= n) ct.Cancel(); }, ct.Token); return 0;
        }
        static int ShotCmd(List<string> a) { var d = One(); var f = MainForm.SaveShot(d, a.Count > 0 ? Path.GetFullPath(a[0]) : null); if (Cli.Json) Cli.JsonOut(MiniJson.O("ok", true, "file", f)); else Cli.Out(f); return 0; }
        static int UiCmd(List<string> a) { var r = Act.Ui(One(false).Serial); if (Cli.Json) Cli.JsonOut(r.All().Skip(1).Select(n => (object)MiniJson.O("class", n.Class, "id", n.Id, "text", n["text"], "desc", n["content-desc"], "x", n.X, "y", n.Y, "w", n.W, "h", n.H, "xpath", n.XPath)).ToList()); else foreach (var n in r.All().Skip(1)) Console.WriteLine(new string(' ', n.Depth * 2 - 2) + n.Short + "  [" + n.X + "," + n.Y + " " + n.W + "x" + n.H + "]" + (n.Id.Length > 0 ? "  #" + n.Id.Substring(n.Id.IndexOf('/') + 1) : "") + (n["text"].Length > 0 ? "  \"" + Safe.Line(n["text"].Replace('\n', ' ')) + "\"" : "") + (n["content-desc"].Length > 0 ? "  (" + Safe.Line(n["content-desc"].Replace('\n', ' ')) + ")" : "")); return 0; }
        static int InfoCmd() { var d = One(); if (Cli.Json) { var o = (Dictionary<string, object>)d.Json(); o["screen"] = d.Screen.w + "x" + d.Screen.h; o["ram"] = d.Ram; o["storageTotal"] = d.Storage.total; o["storageUsed"] = d.Storage.used; o["patch"] = d.P("ro.build.version.security_patch"); o["temperature"] = d.Battery.Temp; Cli.JsonOut(o); } else foreach (var (k, v) in MainForm.FactsOf(d)) Cli.Out(I18n.T(k) + ": " + v); return 0; }
        static int PropsCmd(List<string> a) { var ns = a.Count > 0 && new[] { "system", "secure", "global" }.Contains(a[0]) ? a[0] : null; if (ns != null) a.RemoveAt(0); var s = One(false).Serial; var l = ns == null ? Parse.GetProp(Adb.Sh(s, "getprop")).Select(x => (k: x.Key, v: x.Value)).ToList() : Parse.KeyValues(Adb.Sh(s, "settings list " + ns)); if (a.Count > 0) l = l.Where(x => x.k.IndexOf(a[0], StringComparison.OrdinalIgnoreCase) >= 0 || x.v.IndexOf(a[0], StringComparison.OrdinalIgnoreCase) >= 0).ToList(); if (Cli.Json) { var o = new Dictionary<string, object>(); foreach (var (k, v) in l) o[k] = v; Cli.JsonOut(o); } else foreach (var (k, v) in l.OrderBy(x => x.k)) Console.WriteLine(Safe.Line(k + " = " + v, 4000)); return 0; }
        static int MonitorCmd(List<string> a) { int n = Num(Cli.Opt(a, "-n", Cli.Json ? "1" : "0")); var app = Cli.Opt(a, "--app"); var m = new Monitor(One(false).Serial) { FpsApp = app ?? "" }; m.Next(); for (int i = 0; n == 0 || i < n; i++) { if (Stop_.Token.WaitHandle.WaitOne(1000)) break; var s = m.Next(); if (Cli.Json) Cli.JsonOut(s.Json()); else Console.WriteLine(s.At.ToString("HH:mm:ss") + "  CPU " + s.Cpu.ToString("0").PadLeft(3) + "%  RAM " + Kit.Size(s.MemUsed) + "  ↓" + Kit.Size(s.Rx) + "/s ↑" + Kit.Size(s.Tx) + "/s  " + s.Hot.ToString("0.0") + "°C  " + s.Batt.Level + "%  " + (s.Fps >= 0 ? s.Fps.ToString("0") + " fps  " : "") + s.Top); } return 0; }
        static int PortCmd(string c, List<string> a)
        {
            var s = One(false).Serial; string P(string v) => Parse.PortOk(v) ? "tcp:" + v : v; if (a.Count == 0 || a[0] == "list") { var l = c == "forward" ? Adb.Forwards().Where(x => x.serial == s).ToList() : Adb.Reverses(s); if (Cli.Json) Cli.JsonOut(l.Select(x => (object)MiniJson.O("from", x.local, "to", x.remote)).ToList()); else foreach (var x in l) Console.WriteLine(x.local + " -> " + x.remote); return 0; }
            if (a[0] == "remove") { var k = P(Need(a, 2, c + " remove <포트>")[1]); if (c == "forward") Adb.Unforward(s, k); else Adb.Unreverse(s, k); return Done(); } Need(a, 2, c == "forward" ? "forward <PC 포트> <기기 포트>" : "reverse <기기 포트> <PC 포트>"); if (c == "forward") { var p = Adb.Forward(s, P(a[0]), P(a[1])); if (Cli.Json) Cli.JsonOut(MiniJson.O("ok", true, "local", p)); else Cli.Out(p); } else { Adb.Reverse(s, P(a[0]), P(a[1])); return Done(); } return 0;
        }
        static int RebootCmd(List<string> a) { var m = a.Count > 0 ? a[0].ToLowerInvariant() : ""; if (!new[] { "", "recovery", "bootloader", "sideload", "fastboot" }.Contains(m)) throw new UsageException("reboot [recovery | bootloader | fastboot | sideload]"); var d = One(); if (!Cli.Confirm(I18n.F("{0} 을(를) 다시 시작할까요?", d.Name) + (m.Length > 0 ? " (" + m + ")" : ""))) return 1; Adb.Reboot(d.Serial, m); return Done(); }
        static int BugCmd(List<string> a) { var d = One(); var f = Path.GetFullPath(a.Count > 0 ? a[0] : "bugreport-" + DateTime.Now.ToString("yyyyMMdd-HHmm") + ".zip"); Act.BugReport(d.Serial, f, p => { if (!Cli.Json) Cli.Progress((int)(p * 100) + "%  " + I18n.T("기기가 기록을 모으는 중")); }, Stop_.Token); Cli.ProgressEnd(); if (Cli.Json) Cli.JsonOut(MiniJson.O("ok", true, "file", f)); else Cli.Out(f); return 0; }
        static int BackupCmd(List<string> a) { bool noApps = Cli.Flag(a, "--no-apps"), noFiles = Cli.Flag(a, "--no-files"); Need(a, 1, "backup <PC 폴더> [--no-apps] [--no-files]"); var r = Backup.Make(One(), Path.GetFullPath(a[0]), !noApps, noFiles ? new string[0] : Backup.Folders.Select(x => x.path), Bar(), Stop_.Token); return Backed(r); }
        static int RestoreCmd(List<string> a) { bool noApps = Cli.Flag(a, "--no-apps"), noFiles = Cli.Flag(a, "--no-files"); var dir = Path.GetFullPath(Need(a, 1, "restore <백업 폴더> [--no-apps] [--no-files]")[0]); if (!File.Exists(Path.Combine(dir, "backup.json"))) throw new AdbException(I18n.T("이 폴더는 PhoneOnPc 백업이 아닙니다."), ""); var d = One(); if (!Cli.Confirm(I18n.F("{0} 에 백업을 넣을까요? 이름이 같은 파일은 백업의 것으로 바뀝니다.", d.Name))) return 1; return Backed(Backup.Restore(d, dir, !noApps, !noFiles, Bar(), Stop_.Token)); }
        static int Backed((int apps, int files, List<string> errors) r) { Cli.ProgressEnd(); if (Cli.Json) Cli.JsonOut(MiniJson.O("ok", r.errors.Count == 0, "apps", r.apps, "files", r.files, "errors", r.errors)); else { Cli.Out(I18n.F("앱 {0}개, 파일 {1}개", r.apps, r.files)); foreach (var e in r.errors) Cli.Err(e); } return r.errors.Count == 0 ? 0 : 1; }
        static int RunCmd(List<string> a) { bool all = Cli.Flag(a, "--all"); var n = Need(a, 1, "run <매크로 이름 · 파일> [--all]")[0]; var t = File.Exists(n) ? File.ReadAllText(n, Encoding.UTF8) : Script.Load(n) ?? throw new AdbException(I18n.F("없는 매크로: {0}", n), ""); var st = Script.Parse_(t); var to = all ? Devices.Once().Where(d => d.Ready).ToList() : new List<Device> { One() }; int bad = 0; var res = new List<object>(); System.Threading.Tasks.Parallel.ForEach(to, d => { string err = null; try { Script.Run(d, st, (l, x) => { if (!Cli.Json) lock (st) Console.WriteLine((to.Count > 1 ? d.Name + "  " : "") + l + ": " + x); }, Stop_.Token); } catch (AdbException ex) { err = ex.Message; } lock (res) { if (err != null) { bad++; if (!Cli.Json) Cli.Err(d.Name + ": " + err); } res.Add(MiniJson.O("serial", d.Serial, "ok", err == null, "error", err ?? "")); } }); if (Cli.Json) Cli.JsonOut(res); return bad == 0 ? 0 : 1; }
        static int ServerCmd(List<string> a) { var c = a.Count > 0 ? a[0].ToLowerInvariant() : "status"; if (c == "start") Adb.EnsureServer(); else if (c == "stop" || c == "restart") { if (Adb.ServerVersion() >= 0 && !Cli.Confirm("ADB 를 쓰는 다른 프로그램의 기기 연결도 끊깁니다. 계속할까요?")) return 1; Adb.KillServer(); if (c == "restart") Adb.EnsureServer(); } else if (c != "status") throw new UsageException("server status | start | stop | restart"); int v = Adb.ServerVersion(); if (Cli.Json) Cli.JsonOut(MiniJson.O("running", v >= 0, "version", v, "port", Adb.Port, "compatible", v < 0 || v == Adb.Compatible)); else Cli.Out(v < 0 ? I18n.T("ADB 서버가 꺼져 있습니다.") : I18n.F("ADB 서버가 켜져 있습니다 (버전 {0}, 포트 {1}).", v, Adb.Port)); return 0; }

        static void Help()
        {
            void H(string c, string d) => Cli.Out("  " + c.PadRight(50) + (c.Length >= 50 && d.Length > 0 ? "\n" + new string(' ', 52) : "") + I18n.T(d)); void T_(string s) { Cli.Out(""); Cli.Out(I18n.T(s)); }
            Cli.Out("PhoneOnPc " + Kit.Version + " — " + (I18n.En ? Kit.Meta.DescEn : Kit.Meta.DescKo)); T_("연결"); H("devices", "연결된 기기"); H("connect [IP[:PORT]]", "무선으로 연결 (주소를 빼면 기억한 기기 · 주변 기기)"); H("pair <IP:PORT> <CODE> | pair qr", "무선 디버깅 짝짓기 (Android 11+)"); H("wireless [PORT]", "USB 로 꽂힌 기기를 무선으로"); H("usb", "기기의 5555 포트를 닫고 USB 로만"); H("disconnect <IP[:PORT]> | discover", "끊기 · 주변에서 찾기");
            T_("화면"); H("mirror [--preset NAME] [scrcpy options]", "화면 보기 · 조작"); H("mirror presets", "미리 정한 설정 목록"); H("record [FILE] [--time SEC] [--no-window]", "화면 녹화"); H("screenshot [FILE] | ui", "캡처 · 화면 요소 목록"); H("tap X Y | swipe X1 Y1 X2 Y2 [MS] | text … | key NAME", "누르기 · 밀기 · 글자 · 단추"); H("open URL | clip [TEXT]", "주소 열기 · 클립보드 읽기 / 쓰기");
            T_("파일"); H("ls [DIR] | push FILE… [DIR] | pull FILE… [DIR]", "목록 · 올리기 · 받기 (폴더는 통째로)"); H("rm FILE… | mkdir DIR", "지우기 · 폴더 만들기"); T_("앱"); H("apps [NAME] [--system | --all | --disabled]", "앱 목록"); H("install FILE… [--split] [--downgrade] [--grant]", "설치 (apk · xapk · apkm · apks)"); H("uninstall PKG [--keep] | extract PKG [DIR]", "제거 · APK 꺼내기"); H("launch | stop | clear | enable | disable PKG", "열기 · 멈추기 · 데이터 지우기 · 켜기 · 끄기");
            T_("기기"); H("info | props [system|secure|global] [FIND]", "기기 정보 · 설정값"); H("shell [COMMAND]", "셸 (명령이 없으면 대화형)"); H("logcat [--app PKG] [--level V|D|I|W|E] [--find TEXT] [-n N] [-d]", "로그"); H("monitor [-n N] [--app PKG]", "CPU · 메모리 · 네트워크 · 온도 · FPS"); H("forward | reverse [list | A B | remove A]", "포트 넘기기"); H("reboot [recovery | bootloader | fastboot]", "다시 시작"); H("backup DIR | restore DIR | bugreport [FILE]", "백업 · 되돌리기 · 버그 리포트"); H("run NAME|FILE [--all] | macros", "매크로"); H("server [status | start | stop | restart]", "ADB 서버");
            Cli.Out(""); Cli.Out(I18n.T("공통 옵션") + ": -s " + I18n.T("일련번호 · 이름") + "   --json   -q   -y (" + I18n.T("묻지 않고 진행") + ")");
        }
    }
}
