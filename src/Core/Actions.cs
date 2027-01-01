// 기기에 시키는 일: 글자 · 키 · 누르기 · 클립보드 · 화면 정보 · 매크로(한 줄에 하나씩 적은 명령)
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using NowKit;

namespace PhoneOnPc
{
    public static class Act
    {
        public static readonly (string name, string label, int code)[] Keys =
        {
            ("HOME", "홈", 3), ("BACK", "뒤로", 4), ("RECENTS", "최근 앱", 187), ("MENU", "메뉴", 82), ("POWER", "전원", 26), ("WAKE", "화면 켜기", 224), ("SLEEP", "화면 끄기", 223), ("VOLUME_UP", "소리 크게", 24), ("VOLUME_DOWN", "소리 작게", 25), ("MUTE", "소리 끄기", 164),
            ("PLAY_PAUSE", "재생 · 멈춤", 85), ("NEXT", "다음 곡", 87), ("PREVIOUS", "이전 곡", 88), ("ENTER", "Enter", 66), ("DEL", "지우기", 67), ("TAB", "Tab", 61), ("ESCAPE", "Esc", 111), ("UP", "위", 19), ("DOWN", "아래", 20), ("LEFT", "왼쪽", 21), ("RIGHT", "오른쪽", 22), ("OK", "확인 (방향 단추)", 23), ("CAMERA", "카메라", 27), ("SEARCH", "검색", 84), ("BRIGHTNESS_UP", "밝게", 221), ("BRIGHTNESS_DOWN", "어둡게", 220),
        };
        public static int KeyCode(string s) { s = (s ?? "").Trim(); if (int.TryParse(s, out var n)) return n; s = s.ToUpperInvariant().Replace("KEYCODE_", "").Replace('-', '_').Replace("APP_SWITCH", "RECENTS"); var k = Keys.FirstOrDefault(x => x.name == s || I18n.T(x.label).ToUpperInvariant() == s || x.label == s); return k.name != null ? k.code : -1; }
        static void In(string s, string a) { var r = Adb.Shell(s, "input " + a, 20000); if (!r.Ok || r.All.Contains("Exception")) throw new AdbException(r.All); }
        public static void Key(string s, int code) => In(s, "keyevent " + code);
        public static void Tap(string s, int x, int y) => In(s, "tap " + x + " " + y);
        public static void Swipe(string s, int x1, int y1, int x2, int y2, int ms) => In(s, "swipe " + x1 + " " + y1 + " " + x2 + " " + y2 + " " + ms);
        /// <summary>글자 넣기: 영문 · 숫자는 바로, 한글 등은 기기 클립보드에 넣고 붙여 넣기</summary>
        public static void Text(string s, string text)
        {
            if (text.Length == 0) return;
            if (text.All(c => c >= 32 && c < 127) && !text.Contains("%")) { In(s, "text " + Adb.Q(text.Replace(" ", "%s"))); return; }
            SetClip(s, text); In(s, "keyevent 279");
        }
        public static void SetClip(string s, string text) { var r = Adb.Shell(s, Apps.Helper(s, "clip set " + Convert.ToBase64String(Encoding.UTF8.GetBytes(text)))); if (!r.Ok) throw new AdbException(I18n.T("기기의 클립보드에 넣지 못했습니다."), r.All); }
        public static string GetClip(string s) { var r = Adb.Shell(s, Apps.Helper(s, "clip get")); if (!r.Ok) throw new AdbException(I18n.T("기기의 클립보드를 읽지 못했습니다."), r.All); return r.Out; }
        public static void Url(string s, string url) { if (!Regex.IsMatch(url, @"^[a-zA-Z][\w+.\-]*:")) url = "https://" + url; var r = Adb.Shell(s, "am start -a android.intent.action.VIEW -d " + Adb.Q(url)); if (!r.Ok || r.All.Contains("Error:")) throw new AdbException(r.All); }
        /// <summary>화면의 레이아웃 읽기</summary>
        public static UiNode Ui(string s)
        {
            string why = ""; for (int i = 0; i < 3; i++) { var t = Encoding.UTF8.GetString(Adb.Exec(s, "uiautomator dump /dev/tty 2>&1", 40000)); var n = Parse.Ui(t); if (n != null) return n; why = t.Trim(); Thread.Sleep(500); }
            throw new AdbException(why.Contains("idle") ? I18n.T("화면이 계속 움직여 레이아웃을 읽지 못했습니다. 영상이나 애니메이션을 멈추고 다시 해 보세요.") : I18n.T("이 화면의 레이아웃은 읽을 수 없습니다."), why);
        }
        /// <summary>버그 리포트 (zip)</summary>
        public static void BugReport(string s, string file, Action<double> progress, CancellationToken ct)
        {
            string at = null; Adb.Lines(s, "bugreportz -p", l => { var m = Regex.Match(l, @"PROGRESS:(\d+)/(\d+)"); if (m.Success) progress(Parse.D(m.Groups[1].Value) / Math.Max(1, Parse.D(m.Groups[2].Value))); if (l.StartsWith("OK:")) at = l.Substring(3).Trim(); if (l.StartsWith("FAIL:")) throw new AdbException(l.Substring(5).Trim()); }, ct, 600000);
            ct.ThrowIfCancellationRequested(); if (at == null) throw new AdbException(I18n.T("이 기기는 버그 리포트를 만들지 못했습니다."), ""); using (var y = new AdbSync(s, 600000)) using (var o = File.Create(file)) y.Pull(at, o, null, ct);
        }
    }

    /// <summary>매크로: 한 줄에 명령 하나. 여러 기기에서 똑같이 돌릴 수 있음</summary>
    public static class Script
    {
        public sealed class Step { public int Line; public string Cmd, Arg; public List<Step> Body; public int Times = 1; }
        public static readonly (string use, string what)[] Help =
        {
            ("tap X Y", "화면 누르기"), ("long X Y [밀리초]", "길게 누르기"), ("swipe X1 Y1 X2 Y2 [밀리초]", "밀기"), ("text 글자", "글자 넣기 (한글도 됨)"), ("key 이름 또는 번호", "단추 누르기 (HOME, BACK, POWER, ENTER …)"), ("sleep 1.5", "초만큼 기다리기"), ("tap-text 글자", "화면에서 그 글자를 찾아 누르기"), ("wait-text 글자 [초]", "그 글자가 나올 때까지 기다리기"),
            ("launch 패키지", "앱 열기"), ("stop 패키지", "앱 멈추기"), ("open 주소", "주소 · 링크 열기"), ("shell 명령", "셸 명령 실행"), ("install 파일", "APK 설치"), ("push PC파일 기기폴더", "파일 올리기"), ("pull 기기파일 PC폴더", "파일 받기"), ("screenshot [파일]", "화면 저장"), ("repeat 횟수 … end", "그 사이를 되풀이"), ("# …", "설명 (실행하지 않음)"),
        };
        static readonly string[] Cmds = { "tap", "long", "swipe", "text", "key", "sleep", "tap-text", "wait-text", "launch", "stop", "open", "shell", "install", "push", "pull", "screenshot" };
        public static List<Step> Parse_(string text)
        {
            var root = new List<Step>(); var stack = new Stack<List<Step>>(); stack.Push(root); int n = 0;
            foreach (var raw in Parse.LinesOf(text))
            {
                n++; var l = raw.Trim(); if (l.Length == 0 || l[0] == '#') continue; int i = l.IndexOfAny(new[] { ' ', '\t' }); var c = (i < 0 ? l : l.Substring(0, i)).ToLowerInvariant(); var a = i < 0 ? "" : l.Substring(i + 1).Trim(); Exception Bad(string why) => new FormatException(I18n.F("{0}번째 줄: {1}", n, I18n.T(why)));
                if (c == "repeat") { if (!int.TryParse(a, out var t) || t < 1 || t > 100000) throw Bad("되풀이할 횟수를 1~100000 으로 쓰세요."); var s = new Step { Line = n, Cmd = c, Times = t, Body = new List<Step>() }; stack.Peek().Add(s); stack.Push(s.Body); continue; }
                if (c == "end") { if (stack.Count == 1) throw Bad("repeat 없이 end 가 있습니다."); stack.Pop(); continue; }
                if (!Cmds.Contains(c)) throw Bad("모르는 명령입니다."); var w = Words(a);
                if (c == "tap" && !Nums(w, 2, 2) || c == "long" && !Nums(w, 2, 3) || c == "swipe" && !Nums(w, 4, 5)) throw Bad("좌표를 숫자로 쓰세요."); if (c == "key" && Act.KeyCode(a) < 0) throw Bad("모르는 단추 이름입니다."); if (c == "sleep" && Secs(a) < 0) throw Bad("기다릴 시간을 초로 쓰세요.");
                if ((c == "push" || c == "pull") && w.Count != 2) throw Bad("파일과 폴더를 둘 다 쓰세요. 빈칸이 있으면 따옴표로 묶으세요."); if (a.Length == 0 && c != "screenshot") throw Bad("뒤에 쓸 내용이 빠졌습니다."); stack.Peek().Add(new Step { Line = n, Cmd = c, Arg = a });
            }
            if (stack.Count > 1) throw new FormatException(I18n.T("repeat 를 닫는 end 가 없습니다.")); return root;
        }
        static bool Nums(List<string> w, int a, int b) => w.Count >= a && w.Count <= b && w.All(x => int.TryParse(x, out _));
        public static double Secs(string a) { a = a.Trim().ToLowerInvariant(); double k = 1; if (a.EndsWith("ms")) { a = a.Substring(0, a.Length - 2); k = 0.001; } else if (a.EndsWith("s")) a = a.Substring(0, a.Length - 1); return double.TryParse(a, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) && v >= 0 && v <= 86400 ? v * k : -1; }
        public static List<string> Words(string a) => Regex.Matches(a, @"""([^""]*)""|(\S+)").Cast<Match>().Select(m => m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value).ToList();
        public static int Count(List<Step> l) => l.Sum(s => s.Body != null ? s.Times * Count(s.Body) : 1);

        /// <summary>한 기기에서 실행. say(줄, 글)</summary>
        public static void Run(Device d, List<Step> steps, Action<int, string> say, CancellationToken ct)
        {
            var s = d.Serial; void Wait(double sec) { if (ct.WaitHandle.WaitOne((int)(sec * 1000))) throw new OperationCanceledException(ct); }
            foreach (var x in steps)
            {
                ct.ThrowIfCancellationRequested(); if (x.Body != null) { for (int i = 0; i < x.Times; i++) { say(x.Line, I18n.F("되풀이 {0}/{1}", i + 1, x.Times)); Run(d, x.Body, say, ct); } continue; }
                say(x.Line, x.Cmd + (x.Arg.Length > 0 ? " " + x.Arg : "")); var w = Words(x.Arg); int N(int i, int def) => i < w.Count ? int.Parse(w[i]) : def; string T(string q) => q.Length > 1 && q[0] == '"' && q.EndsWith("\"") ? q.Substring(1, q.Length - 2) : q;
                switch (x.Cmd)
                {
                    case "tap": Act.Tap(s, N(0, 0), N(1, 0)); break; case "long": Act.Swipe(s, N(0, 0), N(1, 0), N(0, 0), N(1, 0), N(2, 800)); break; case "swipe": Act.Swipe(s, N(0, 0), N(1, 0), N(2, 0), N(3, 0), N(4, 300)); break;
                    case "text": Act.Text(s, T(x.Arg)); break; case "key": Act.Key(s, Act.KeyCode(x.Arg)); break; case "sleep": Wait(Secs(x.Arg)); break;
                    case "launch": Apps.Launch(s, x.Arg); break; case "stop": Apps.Stop(s, x.Arg); break; case "open": Act.Url(s, x.Arg); break;
                    case "shell": { var r = Adb.Shell(s, x.Arg, 600000, null, ct); if (r.All.Length > 0) say(x.Line, r.All); if (!r.Ok) throw new AdbException(I18n.F("명령이 {0} 으로 끝났습니다.", r.Code), r.All); break; }
                    case "install": Apps.Install(d, new[] { T(x.Arg) }, new InstallOptions(), null, ct); break;
                    case "push": { var r = Transfer.Push(s, new[] { w[0] }, w[1], null, ct); if (r.Errors.Count > 0) throw new AdbException(r.Errors[0], ""); break; } case "pull": { var r = Transfer.Pull(s, new[] { w[0] }, w[1], null, ct); if (r.Errors.Count > 0) throw new AdbException(r.Errors[0], ""); break; }
                    case "screenshot": { var f = T(x.Arg); if (f.Length == 0) f = Path.Combine(MirrorSession.ShotDir, Apps.SafeName(d.Name) + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + ".png"); Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(f))); File.WriteAllBytes(f, Adb.Screenshot(s)); say(x.Line, f); break; }
                    case "tap-text": case "wait-text":
                    {
                        var q = x.Arg; double sec = 10; if (x.Cmd == "wait-text" && w.Count > 1 && Secs(w[w.Count - 1]) > 0) { sec = Secs(w[w.Count - 1]); q = x.Arg.Substring(0, x.Arg.Length - w[w.Count - 1].Length).Trim(); } q = T(q); var end = DateTime.Now.AddSeconds(sec); UiNode hit;
                        while ((hit = Find(s, q)) == null) { if (DateTime.Now > end) throw new AdbException(I18n.F("화면에서 '{0}' 을(를) 찾지 못했습니다.", q), ""); Wait(0.5); } if (x.Cmd == "tap-text") Act.Tap(s, hit.X + hit.W / 2, hit.Y + hit.H / 2); break;
                    }
                }
            }
        }
        static UiNode Find(string s, string q) { try { var a = Act.Ui(s).All().Where(n => n.W > 0).ToList(); return a.FirstOrDefault(n => n["text"] == q || n["content-desc"] == q) ?? a.FirstOrDefault(n => n["text"].IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0 || n["content-desc"].IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0); } catch (AdbException) { return null; } }

        // ── 저장한 매크로 (설정 폴더\macros\*.txt) ──
        public static string Dir { get { var p = Path.Combine(Kit.DataDir, "macros"); Directory.CreateDirectory(p); return p; } }
        public static List<string> Names() => Directory.GetFiles(Dir, "*.txt").Select(Path.GetFileNameWithoutExtension).OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase).ToList();
        public static string Load(string n) { var f = Path.Combine(Dir, Apps.SafeName(n) + ".txt"); return File.Exists(f) ? File.ReadAllText(f, Encoding.UTF8) : null; }
        public static void Save(string n, string text) => File.WriteAllText(Path.Combine(Dir, Apps.SafeName(n) + ".txt"), text, new UTF8Encoding(false));
        public static void Delete(string n) { try { File.Delete(Path.Combine(Dir, Apps.SafeName(n) + ".txt")); } catch (IOException) { } }
    }

    /// <summary>웹 페이지 검사: 기기의 Chrome · WebView 페이지를 PC 의 개발자 도구로</summary>
    public static class WebInspect
    {
        public sealed class Page { public string Title = "", Url = "", Id = "", Front = "", App = "", Key = ""; public int Port; }
        static readonly Dictionary<string, Proxy> _px = new Dictionary<string, Proxy>();
        public static List<Page> List(string s)
        {
            var r = new List<Page>(); var socks = Parse.DevSockets(Adb.Shell(s, "cat /proc/net/unix").Out); var ps = Parse.Ps(Adb.Shell(s, "ps -A -o PID,PPID,USER,S,RSS,NAME").Out);
            foreach (var k in socks)
            {
                Proxy p; lock (_px) { var id = s + "/" + k; if (!_px.TryGetValue(id, out p)) _px[id] = p = new Proxy(s, k); } string js; try { js = p.Get("/json/list"); } catch (Exception) { continue; }
                var m = Regex.Match(k, @"_(\d+)$"); var app = m.Success ? ps.FirstOrDefault(x => x.Pid == (int)Parse.L(m.Groups[1].Value))?.Name ?? k : k.StartsWith("chrome") ? "Chrome" : k; object o; try { o = MiniJson.Parse(js); } catch { continue; } if (!(o is List<object> l)) continue;
                foreach (var x in l) { var t = MiniJson.Str(x, "type"); if (t != "page" && t != "webview") continue; r.Add(new Page { Title = MiniJson.Str(x, "title") ?? "", Url = MiniJson.Str(x, "url") ?? "", Id = MiniJson.Str(x, "id") ?? "", Front = MiniJson.Str(x, "devtoolsFrontendUrl") ?? "", App = app, Port = p.Port, Key = p.Key }); }
            }
            return r;
        }
        /// <summary>브라우저에서 열 개발자 도구 주소</summary>
        public static string DevTools(Page p)
        {
            // 주소의 모든 부분은 기기가 준 글이므로 정해진 글자만 허락 (브라우저의 명령줄에 다른 것이 끼어들지 않게)
            if (!Regex.IsMatch(p.Id, @"^[A-Za-z0-9\-]{1,64}$")) throw new AdbException(I18n.T("기기가 알려 준 페이지 정보가 올바르지 않습니다."), "");
            var ws = "127.0.0.1:" + p.Port + "/" + p.Key + "/devtools/page/" + p.Id; var f = Regex.Replace(p.Front, @"\?.*$", ""); if (!Regex.IsMatch(f, @"^https?://chrome-devtools-frontend\.appspot\.com/[A-Za-z0-9_@./\-]+$")) f = "https://chrome-devtools-frontend.appspot.com/serve_rev/@HEAD/inspector.html"; return f.Replace("http://", "https://") + "?ws=" + ws;
        }
        public static void StopAll() { lock (_px) { foreach (var p in _px.Values) p.Dispose(); _px.Clear(); } }

        /// <summary>PC 안에서만 받는 작은 중계: 개발자 도구 페이지에서 온 WebSocket 만 기기로 넘기고 Origin 은 뺌 (기기 쪽이 모르는 Origin 을 거절하므로).
        /// 주소에 짐작할 수 없는 값(Key)이 들어 있어, 다른 웹 페이지나 이 PC 의 다른 프로그램은 포트를 찾아내도 쓸 수 없음</summary>
        public sealed class Proxy : IDisposable
        {
            readonly System.Net.Sockets.TcpListener _l; readonly string _s, _k; public int Port { get; } public readonly string Key = Guid.NewGuid().ToString("N");
            public Proxy(string serial, string socket) { _s = serial; _k = socket; _l = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0); _l.Start(); Port = ((System.Net.IPEndPoint)_l.LocalEndpoint).Port; new Thread(Loop) { IsBackground = true }.Start(); }
            void Loop() { try { while (true) { var c = _l.AcceptTcpClient(); new Thread(() => { try { One(c); } catch { } finally { c.Close(); } }) { IsBackground = true }.Start(); } } catch { } }
            public static string Rewrite(string head, string key)
            {
                var want = "GET /" + key + "/devtools/page/"; if (key.Length == 0 || !head.StartsWith(want, StringComparison.Ordinal) || !Regex.IsMatch(head, @"^Upgrade:\s*websocket\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase)) return null; head = "GET /devtools/page/" + head.Substring(want.Length);
                var o = Regex.Match(head, @"^Origin:\s*(.+?)\r?$", RegexOptions.Multiline | RegexOptions.IgnoreCase); if (!o.Success || !Regex.IsMatch(o.Groups[1].Value, @"^(https://chrome-devtools-frontend\.appspot\.com|devtools://devtools)$")) return null; var h = Regex.Match(head, @"^Host:\s*(.+?)\r?$", RegexOptions.Multiline | RegexOptions.IgnoreCase); if (!h.Success || !Regex.IsMatch(h.Groups[1].Value, @"^(127\.0\.0\.1|localhost)(:\d+)?$")) return null;
                return Regex.Replace(head, @"^Origin:.*\r?\n", "", RegexOptions.Multiline | RegexOptions.IgnoreCase);
            }
            static string Head(Stream s) { var b = new MemoryStream(); int c, n = 0; while (n < 4 && b.Length < 65536 && (c = s.ReadByte()) >= 0) { b.WriteByte((byte)c); n = c == (n % 2 == 0 ? 13 : 10) ? n + 1 : c == 13 ? 1 : 0; } return Encoding.ASCII.GetString(b.ToArray()); }
            void One(System.Net.Sockets.TcpClient c)
            {
                var a = c.GetStream(); c.ReceiveTimeout = 10000; var h = Rewrite(Head(a), Key); c.ReceiveTimeout = 0; if (h == null) { var no = Encoding.ASCII.GetBytes("HTTP/1.1 403 Forbidden\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"); a.Write(no, 0, no.Length); return; }
                using (var d = Adb.Open(_s, "localabstract:" + _k)) { d.Timeout = 0; d.Write(Encoding.ASCII.GetBytes(h)); var t = new Thread(() => { try { a.CopyTo(d.S); } catch { } d.Dispose(); }) { IsBackground = true }; t.Start(); d.S.CopyTo(a); }
            }
            public string Get(string path) { using (var d = Adb.Open(_s, "localabstract:" + _k, 5000)) { d.Write(Encoding.ASCII.GetBytes("GET " + path + " HTTP/1.1\r\nHost: localhost\r\nConnection: close\r\n\r\n")); var h = Head(d.S); var m = Regex.Match(h, @"Content-Length:\s*(\d+)", RegexOptions.IgnoreCase); return Encoding.UTF8.GetString(m.Success ? d.Read(AdbConn.Size((int)Math.Min(int.MaxValue, Parse.L(m.Groups[1].Value)), 8 << 20)) : d.ReadAll(8 << 20)); } }
            public void Dispose() { try { _l.Stop(); } catch { } }
        }
    }

    /// <summary>백업: 앱(APK) + 공용 저장소의 폴더. 되돌리기도</summary>
    public static class Backup
    {
        public static readonly (string name, string path)[] Folders = { ("사진 · 영상 (DCIM)", "/sdcard/DCIM"), ("그림 (Pictures)", "/sdcard/Pictures"), ("다운로드", "/sdcard/Download"), ("문서", "/sdcard/Documents"), ("음악", "/sdcard/Music"), ("녹음 (Recordings)", "/sdcard/Recordings"), ("영상 (Movies)", "/sdcard/Movies") };
        public static (int apps, int files, List<string> errors) Make(Device d, string dir, bool apps, IEnumerable<string> folders, Action<string, long, long> report, CancellationToken ct)
        {
            var err = new List<string>(); int na = 0, nf = 0; Directory.CreateDirectory(dir); var meta = MiniJson.O("made", DateTime.Now.ToString("s"), "model", d.ModelName, "android", d.Android, "by", "PhoneOnPc " + Kit.Version);
            if (apps) { var l = Apps.List(d.Serial).Where(a => !a.System).ToList(); var to = Path.Combine(dir, "apps"); int i = 0; foreach (var a in l) { i++; ct.ThrowIfCancellationRequested(); int k = i; try { Apps.Extract(d.Serial, a, to, (n, x, y) => report("(" + k + "/" + l.Count + ") " + n, x, y), ct); na++; } catch (AdbException ex) { err.Add(a.Name + ": " + ex.Message); } } }
            foreach (var f in folders) { using (var y = new AdbSync(d.Serial)) if (!y.Stat(f).Exists) continue; var r = Transfer.Pull(d.Serial, new[] { f }, Path.Combine(dir, "files"), report, ct); nf += r.Files; err.AddRange(r.Errors); }
            meta["apps"] = na; meta["files"] = nf; File.WriteAllText(Path.Combine(dir, "backup.json"), MiniJson.Write(meta), new UTF8Encoding(false)); return (na, nf, err);
        }
        public static (int apps, int files, List<string> errors) Restore(Device d, string dir, bool apps, bool files, Action<string, long, long> report, CancellationToken ct)
        {
            var err = new List<string>(); int na = 0, nf = 0; var ad = Path.Combine(dir, "apps"); var fd = Path.Combine(dir, "files");
            if (apps && Directory.Exists(ad)) foreach (var f in Directory.GetFiles(ad).Where(Apps.IsPackage)) { ct.ThrowIfCancellationRequested(); try { Apps.Install(d, new[] { f }, new InstallOptions(), report, ct); na++; } catch (AdbException ex) { err.Add(Path.GetFileName(f) + ": " + ex.Message); } }
            if (files && Directory.Exists(fd)) { var r = Transfer.Push(d.Serial, Directory.GetFileSystemEntries(fd), "/sdcard", report, ct); nf = r.Files; err.AddRange(r.Errors); } return (na, nf, err);
        }
    }
}
