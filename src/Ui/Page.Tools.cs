// 도구: 기기 정보 · 글자와 단추 · 열기 · 화면 설정 · 포트 · 웹 검사 · 다시 시작 · 백업 · 버그 리포트  +  설정값 보기
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using NowKit;
using NowKit.UI;

namespace PhoneOnPc
{
    public sealed partial class MainForm
    {
        static string _fold = "";
        void BuildTools(FlowLayoutPanel f)
        {
            if (!NeedDevice(f, "도구", "자주 쓰는 일을 모았습니다.")) return; var d = Dev; var s = d.Serial;

            // ── 기기 정보 ──
            var c = new TCard("기기 정보"); var facts = Facts(d); foreach (var (k, v) in facts) Row(c, k, Txt(v));
            Full(c, L.Row(Btn("모두 복사", BtnKind.Normal, "\uE8C8", () => { Copy(string.Join("\r\n", facts.Select(x => I18n.T(x.k) + ": " + x.v))); Say("복사했습니다."); }), Btn("새로 읽기", BtnKind.Ghost, "\uE72C", () => { if (!_demo) Bg(() => Devices.Load(d), RefreshPage); }))); f.Controls.Add(c);

            // ── 글자 · 단추 ──
            c = new TCard("글자와 단추 보내기", "휴대폰에서 글자를 넣을 칸을 먼저 누른 뒤 보내세요"); var tx = new TInput(420); Cue(tx, "보낼 글자 (한글도 됩니다)"); void Send(bool enter) { var x = tx.Text; if (x.Length == 0 && !enter || _demo) return; Bg(() => { Act.Text(s, x); if (enter) Act.Key(s, 66); }, () => { tx.Text = ""; Say("보냈습니다."); }, Error); } tx.Box.KeyDown += (o, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Send(true); } };
            Full(c, L.Row(tx, Btn("보내기", BtnKind.Primary, "\uE724", () => Send(false)), Hint("Enter 를 누르면 보낸 뒤 확인까지")));
            var grid = new FlowLayoutPanel { AutoSize = true, MaximumSize = new Size(T.Dpi(860), 0), BackColor = Color.Transparent }; foreach (var k in Act.Keys.Take(22)) { var kk = k; var b = Btn(k.label, BtnKind.Normal, null, () => Key(kk.code)); b.Margin = new Padding(0, 0, T.Dpi(6), T.Dpi(6)); grid.Controls.Add(b); } Full(c, grid);
            Full(c, L.Row(Btn("PC 클립보드 → 기기", BtnKind.Ghost, null, () => { string x = ""; try { x = Clipboard.GetText(); } catch { } if (x.Length == 0) { Say("PC 클립보드에 글자가 없습니다."); return; } Bg(() => Act.SetClip(s, x), () => Say("기기 클립보드에 넣었습니다."), Error); }), Btn("기기 클립보드 → PC", BtnKind.Ghost, null, () => Bg(() => Act.GetClip(s), x => { if (x.Length == 0) Say("기기 클립보드가 비어 있습니다."); else { Copy(x); Say("PC 클립보드로 가져왔습니다."); } }, Error)))); f.Controls.Add(c);

            // ── 열기 ──
            c = new TCard("열기 · 인텐트"); var url = new TInput(420); Cue(url, "https://… · geo:… · 앱 링크"); void Open() { var x = url.Text.Trim(); if (x.Length > 0 && !_demo) Bg(() => Act.Url(s, x), () => Say("기기에서 열었습니다."), Error); } url.Box.KeyDown += (o, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Open(); } }; Row(c, "주소", L.Row(url, Btn("기기에서 열기", BtnKind.Primary, null, Open)));
            Full(c, L.Row(Btn("앱의 화면(액티비티) 골라 열기…", BtnKind.Normal, null, () => PickApp(PickActivity)), Btn("인텐트 직접 만들기…", BtnKind.Normal, null, IntentWindow))); Full(c, L.Row(new[] { ("Wi-Fi 설정", "android.settings.WIFI_SETTINGS"), ("개발자 옵션", "android.settings.APPLICATION_DEVELOPMENT_SETTINGS"), ("디스플레이", "android.settings.DISPLAY_SETTINGS"), ("앱 목록", "android.settings.MANAGE_APPLICATIONS_SETTINGS"), ("언어", "android.settings.LOCALE_SETTINGS") }.Select(x => (Control)Btn(x.Item1, BtnKind.Ghost, null, () => Sh1("am start -a " + x.Item2, "기기에서 열었습니다."))).ToArray())); f.Controls.Add(c);

            // ── 화면 설정 ──
            c = new TCard("화면 바꾸기", "시험이 끝나면 '모두 원래대로' 를 누르세요"); var sz = new TInput(150); Cue(sz, d.Screen.w + "x" + d.Screen.h); var de = new TInput(100); Cue(de, d.P("ro.sf.lcd_density"));
            Row(c, "해상도 · 밀도", L.Row(sz, de, Btn("적용", BtnKind.Normal, null, () => { var a = sz.Text.Trim(); var b = de.Text.Trim(); if (a.Length > 0 && !Regex.IsMatch(a, @"^\d{3,5}x\d{3,5}$") || b.Length > 0 && !(int.TryParse(b, out var n) && n >= 72 && n <= 1000)) { Say("해상도는 1080x2400, 밀도는 72~1000 으로 넣으세요.", true); return; } if (a.Length + b.Length == 0 || !Dialogs.Confirm(this, "화면이 이상해지면 이 창의 '모두 원래대로' 로 되돌릴 수 있습니다. 바꿀까요?", "바꾸기", "취소")) return; Sh1((a.Length > 0 ? "wm size " + a + "; " : "") + (b.Length > 0 ? "wm density " + b : "true"), "바꿨습니다."); })));
            Row(c, "테마 · 글자", L.Row(Btn("어둡게", BtnKind.Normal, null, () => Sh1("cmd uimode night yes", "바꿨습니다.")), Btn("밝게", BtnKind.Normal, null, () => Sh1("cmd uimode night no", "바꿨습니다.")), Btn("글자 130%", BtnKind.Normal, null, () => Sh1("settings put system font_scale 1.3", "바꿨습니다.")), Btn("글자 100%", BtnKind.Normal, null, () => Sh1("settings put system font_scale 1.0", "바꿨습니다."))));
            Row(c, "애니메이션", L.Row(Btn("끄기", BtnKind.Normal, null, () => Sh1(string.Join("; ", Anim.Select(a => "settings put global " + a + " 0")), "바꿨습니다.")), Btn("켜기", BtnKind.Normal, null, () => Sh1(string.Join("; ", Anim.Select(a => "settings put global " + a + " 1")), "바꿨습니다."))));
            Row(c, "표시", L.Row(Btn("손가락 위치", BtnKind.Normal, null, () => Sh1("v=$(settings get system show_touches); if [ \"$v\" = 1 ]; then settings put system show_touches 0; else settings put system show_touches 1; fi", "켜고 껐습니다.")), Btn("레이아웃 테두리", BtnKind.Normal, null, () => Sh1("if [ \"$(getprop debug.layout)\" = true ]; then setprop debug.layout false; else setprop debug.layout true; fi; service call activity 1599295570 >/dev/null", "켜고 껐습니다.")), Btn("충전 중 화면 켜 두기", BtnKind.Normal, null, () => Sh1("if [ \"$(settings get global stay_on_while_plugged_in)\" = 0 ]; then svc power stayon true; else svc power stayon false; fi", "켜고 껐습니다."))));
            Full(c, Btn("모두 원래대로", BtnKind.Normal, "\uE7A7", () => Sh1("wm size reset; wm density reset; settings put system font_scale 1.0; settings put system show_touches 0; setprop debug.layout false; service call activity 1599295570 >/dev/null; " + string.Join("; ", Anim.Select(a => "settings put global " + a + " 1")), "원래대로 돌렸습니다."))); f.Controls.Add(c);

            // ── 웹 검사 · 포트 ──
            c = new TCard("웹 페이지 검사", "휴대폰의 Chrome 이나 앱 속 웹 페이지를 PC 의 개발자 도구로 봅니다 (Chrome · Edge 필요)"); var web = L.Stack(Sub("'찾기' 를 누르면 지금 열려 있는 페이지가 나옵니다.")); Full(c, Btn("찾기", BtnKind.Normal, "\uE721", () => { if (_demo) return; Bg(() => WebInspect.List(s), l => FillWeb(web, l), Error); })); Full(c, web); if (Kit.GetBool("lab.web", false)) f.Controls.Add(c);
            c = new TCard("포트 넘기기", "PC 와 기기의 포트를 잇습니다"); var ports = L.Stack(Sub("불러오는 중…")); var pl = new TInput(90); var pr = new TInput(90); Cue(pl, "8080"); Cue(pr, "8080");
            void Ports() { if (_demo) { FillPorts(ports, new List<(bool, string, string)> { (false, "tcp:8080", "tcp:8080"), (true, "tcp:3000", "tcp:3000") }, null); return; } Bg(() => Adb.Forwards().Where(x => x.serial == s).Select(x => (rev: false, a: x.local, b: x.remote)).Concat(Adb.Reverses(s).Select(x => (rev: true, a: x.local, b: x.remote))).ToList(), l => FillPorts(ports, l, x => Bg(() => { if (x.rev) Adb.Unreverse(s, x.a); else Adb.Unforward(s, x.a); }, Ports, Error)), _ => { }); }
            string Pt(string v) { v = v.Trim(); return Parse.PortOk(v) ? "tcp:" + v : Regex.IsMatch(v, @"^(tcp|localabstract|localreserved|localfilesystem|jdwp|dev):\S+$") ? v : null; } void AddPort(bool rev) { var a = Pt(pl.Text); var b = Pt(pr.Text.Length > 0 ? pr.Text : pl.Text); if (a == null || b == null) { Say("포트는 1~65535 숫자로 넣으세요.", true); return; } if (_demo) return; Bg(() => { if (rev) Adb.Reverse(s, b, a); else Adb.Forward(s, a, b); }, () => { Ports(); Say("이었습니다."); }, Error); }
            Row(c, "PC 포트 · 기기 포트", L.Row(pl, pr, Btn("PC → 기기", BtnKind.Normal, null, () => AddPort(false)), Btn("기기 → PC", BtnKind.Normal, null, () => AddPort(true)))); Full(c, Sub("PC → 기기: PC 의 localhost 로 기기 안의 서버에 접속 · 기기 → PC: 기기의 localhost 로 PC 의 서버에 접속")); Full(c, ports); f.Controls.Add(c); Ports();

            // ── 백업 ──
            c = new TCard("백업", "직접 설치한 앱(APK)과 사진 · 문서 같은 공용 폴더를 PC 에 저장합니다"); Full(c, Sub("앱 안의 로그인 정보 · 대화 내용은 Android 가 막고 있어 저장할 수 없습니다. 중요한 앱은 그 앱의 백업 기능을 쓰세요.")); Full(c, L.Row(Btn("백업하기…", BtnKind.Normal, "\uE74E", BackupWindow), Btn("되돌리기…", BtnKind.Normal, "\uE777", RestoreWindow))); f.Controls.Add(c);

            // ── 다시 시작 · 리포트 ──
            c = new TCard("다시 시작 · 문제 기록"); Full(c, L.Row(Btn("다시 시작…", BtnKind.Normal, "\uE777", () => RebootMenu(d, "")), Btn("복구 모드…", BtnKind.Ghost, null, () => RebootMenu(d, "recovery")), Btn("부트로더…", BtnKind.Ghost, null, () => RebootMenu(d, "bootloader")), Btn("FastbootD…", BtnKind.Ghost, null, () => RebootMenu(d, "fastboot")), Btn("끄기…", BtnKind.Ghost, null, () => PowerOff(d))));
            Full(c, L.Row(Btn("버그 리포트 저장…", BtnKind.Normal, "\uEBE8", BugReportWindow), Hint("몇 분 걸립니다. 파일에는 계정 · 앱 목록 같은 개인 정보가 들어 있으니 믿는 사람에게만 보내세요."))); f.Controls.Add(c);
        }
        static readonly string[] Anim = { "window_animation_scale", "transition_animation_scale", "animator_duration_scale" };
        internal static List<(string k, string v)> FactsOf(Device d) => Facts(d);
        static List<(string k, string v)> Facts(Device d)
        {
            var l = new List<(string, string)> { ("모델", d.ModelName + (d.P("ro.product.model").Length > 0 && d.P("ro.product.model") != d.ModelName ? "  (" + d.P("ro.product.model") + ")" : "")), ("제조사", d.Maker), ("Android", d.Android + "  (API " + d.Sdk + ")"), ("빌드", d.P("ro.build.display.id")), ("보안 패치", d.P("ro.build.version.security_patch")), ("CPU", string.Join("  ·  ", new[] { d.P("ro.soc.manufacturer") + " " + d.P("ro.soc.model"), d.P("ro.product.cpu.abi") }.Where(x => x.Trim().Length > 0))), ("RAM", d.Ram > 0 ? Kit.Size(d.Ram) : ""), ("저장 공간", d.Storage.total > 0 ? Kit.Size(d.Storage.used) + " / " + Kit.Size(d.Storage.total) : ""), ("화면", d.Screen.w > 0 ? d.Screen.w + "×" + d.Screen.h + "  ·  " + d.P("ro.sf.lcd_density") + " dpi" : ""), ("배터리", d.Battery.Level >= 0 ? d.Battery.Level + "%  ·  " + d.Battery.Temp.ToString("0.#") + "°C  ·  " + d.Battery.Volt.ToString("0.00") + " V" + (d.Battery.Health.Length > 0 ? "  ·  " + I18n.T(d.Battery.Health) : "") : ""), ("Wi-Fi 주소", d.Ip ?? ""), ("일련번호", d.Id) };
            return l.Where(x => x.Item2.Trim().Length > 0).ToList();
        }
        void PickActivity(string pkg)
        {
            var s = S; Bg(() => Parse.Components(Adb.Shell(s, "dumpsys package " + Adb.Q(pkg) + " | sed -n '/Activity Resolver Table/,/Receiver Resolver Table/p'").Out, pkg), l =>
            { if (l.Count == 0) { Say("밖에서 열 수 있는 화면이 없는 앱입니다."); return; } TList v = null; int r = Dialogs.Custom(this, "열 화면 고르기", pkg, new[] { "열기", "취소" }, b => { v = new TList { Size = new Size(T.Dpi(560), T.Dpi(320)), MultiSelect = false }; v.Col("화면", 540); v.SetRowHeight(26); v.SetRows(l.Select(x => new TRow(x, x.Substring(x.IndexOf('/') + 1)))); b.Body.Controls.Add(v); }, 620); var p = v.SelectedRows.FirstOrDefault(); if (r == 0 && p != null) Sh1("am start -n " + Adb.Q((string)p.Tag), "기기에서 열었습니다."); }, Error);
        }
        void IntentWindow()
        {
            TCombo kind = null; TInput act = null, data = null, comp = null, mime = null, extra = null; int r = Dialogs.Custom(this, "인텐트 만들기", "앱을 만들거나 시험할 때 씁니다. 필요한 칸만 채우세요.", new[] { "보내기", "취소" }, b =>
            {
                var c = new TCard(null); kind = new TCombo(220, "화면 열기 (start)", "방송 (broadcast)", "서비스 (startservice)"); Row(c, "종류", kind); act = new TInput(380) { Text = "android.intent.action.VIEW" }; Row(c, "동작 (action)", act); data = new TInput(380); Row(c, "데이터 (URI)", data); mime = new TInput(220); Row(c, "형식 (MIME)", mime); comp = new TInput(380); Row(c, "받을 곳", comp); extra = new TInput(380); Row(c, "더할 값", extra); Full(c, Sub("더할 값은 am 의 옵션 그대로: --es 이름 값  --ei 이름 숫자  --ez 이름 true")); c.SetWidth(T.Dpi(620)); b.Body.Controls.Add(c);
            }, 680);
            if (r != 0) return; if (Regex.IsMatch(extra.Text, @"[;&|`$<>\n]")) { Say("더할 값에는 ; & | ` $ < > 를 쓸 수 없습니다.", true); return; } var cmd = "am " + new[] { "start", "broadcast", "startservice" }[kind.SelectedIndex]; if (act.Text.Trim().Length > 0) cmd += " -a " + Adb.Q(act.Text.Trim()); if (data.Text.Trim().Length > 0) cmd += " -d " + Adb.Q(data.Text.Trim()); if (mime.Text.Trim().Length > 0) cmd += " -t " + Adb.Q(mime.Text.Trim()); if (comp.Text.Trim().Length > 0) cmd += " -n " + Adb.Q(comp.Text.Trim()); cmd += " " + extra.Text.Trim(); var s = S;
            Bg(() => Adb.Shell(s, cmd), x => TextWindow("결과", x.All), Error);
        }
        void Clear(Control p) { foreach (Control x in p.Controls.Cast<Control>().ToList()) x.Dispose(); p.Controls.Clear(); }
        void FillWeb(FlowLayoutPanel web, List<WebInspect.Page> l)
        {
            Clear(web); if (l.Count == 0) web.Controls.Add(Sub("열려 있는 페이지가 없습니다. 앱 속 페이지는 앱이 검사를 허용한 경우에만 보입니다."));
            foreach (var p in l.Take(20)) { var pg = p; web.Controls.Add(L.Row(Btn("검사", BtnKind.Normal, "\uE9F5", () => { try { Kit.Open(WebInspect.DevTools(pg)); } catch (AdbException ex) { Error(ex); } }), Btn("주소 복사", BtnKind.Ghost, null, () => { Copy(pg.Url); Say("복사했습니다."); }), Txt((pg.Title.Length > 0 ? pg.Title : pg.Url) + "  ·  " + pg.App))); }
        }
        void FillPorts(FlowLayoutPanel ports, List<(bool rev, string a, string b)> l, Action<(bool rev, string a, string b)> del) { Clear(ports); if (l.Count == 0) ports.Controls.Add(Sub("이은 포트가 없습니다.")); foreach (var x in l) { var y = x; ports.Controls.Add(L.Row(Btn("끊기", BtnKind.Normal, null, () => del?.Invoke(y)), Txt(x.rev ? I18n.T("기기") + " " + x.a + "  →  PC " + x.b : "PC " + x.a + "  →  " + I18n.T("기기") + " " + x.b))); } }

        void BugReportWindow() { var d = Dev; using (var f = new SaveFileDialog { Filter = "ZIP|*.zip", FileName = "bugreport-" + Apps.SafeName(d.Name) + "-" + DateTime.Now.ToString("yyyyMMdd-HHmm") + ".zip" }) { if (f.ShowDialog(this) != DialogResult.OK || _demo) return; if (Dialogs.Progress(this, "버그 리포트 만드는 중", (p, ct) => Task.Run(() => Act.BugReport(d.Serial, f.FileName, x => p(x, I18n.T("기기가 기록을 모으는 중")), ct)))) { Say("저장했습니다."); Kit.Reveal(f.FileName); } } }
        void BackupWindow()
        {
            var d = Dev; TCheck ap = null; var fs = new List<(TCheck c, string p)>(); int r = Dialogs.Custom(this, "백업", "저장할 것을 고르세요.", new[] { "폴더 고르고 시작", "취소" }, b => { ap = new TCheck("직접 설치한 앱 (APK)") { Checked = true }; b.Body.Controls.Add(ap); foreach (var x in Backup.Folders) { var c = new TCheck(x.name) { Checked = !x.name.StartsWith("영상") }; fs.Add((c, x.path)); b.Body.Controls.Add(c); } }); if (r != 0 || _demo) return;
            var dir = AskFolder(this, "백업을 저장할 폴더", PullDir); if (dir == null) return; dir = Path.Combine(dir, Transfer.Free(dir, "PhoneOnPc-" + Apps.SafeName(d.Name) + "-" + DateTime.Now.ToString("yyyyMMdd-HHmm"))); (int apps, int files, List<string> errors) o = default; var pick = fs.Where(x => x.c.Checked).Select(x => x.p).ToList(); bool a = ap.Checked;
            if (Work(I18n.T("백업하는 중"), (rep, ct) => o = Backup.Make(d, dir, a, pick, rep, ct))) { Dialogs.Info(this, I18n.F("앱 {0}개와 파일 {1}개를 저장했습니다.", o.apps, o.files) + (o.errors.Count > 0 ? "\n\n" + I18n.F("저장하지 못한 것 {0}개", o.errors.Count) + "\n" + string.Join("\n", o.errors.Take(6)) : "")); Kit.Open(dir); }
        }
        void RestoreWindow()
        {
            var d = Dev; var dir = AskFolder(this, "PhoneOnPc 백업 폴더 (backup.json 이 있는 곳)", PullDir); if (dir == null || _demo) return; if (!File.Exists(Path.Combine(dir, "backup.json"))) { Say("이 폴더는 PhoneOnPc 백업이 아닙니다.", true); return; } object m = null; try { m = MiniJson.Parse(File.ReadAllText(Path.Combine(dir, "backup.json"))); } catch { }
            TCheck ap = null, fi = null; int r = Dialogs.Custom(this, "되돌리기", I18n.F("{0} 에서 {1} 에 만든 백업입니다. {2} 에 넣을 것을 고르세요. 이름이 같은 파일은 백업의 것으로 바뀝니다.", MiniJson.Str(m, "model") ?? "?", (MiniJson.Str(m, "made") ?? "?").Replace('T', ' '), d.Name), new[] { "되돌리기", "취소" }, b => { ap = new TCheck(I18n.F("앱 {0}개", MiniJson.Num(m, 0, "apps"))) { Checked = true }; fi = new TCheck(I18n.F("파일 {0}개", MiniJson.Num(m, 0, "files"))) { Checked = true }; b.Body.Controls.Add(ap); b.Body.Controls.Add(fi); }); if (r != 0) return; bool a = ap.Checked, f = fi.Checked; (int apps, int files, List<string> errors) o = default;
            if (Work(I18n.T("되돌리는 중"), (rep, ct) => o = Backup.Restore(d, dir, a, f, rep, ct))) Dialogs.Info(this, I18n.F("앱 {0}개와 파일 {1}개를 넣었습니다.", o.apps, o.files) + (o.errors.Count > 0 ? "\n\n" + I18n.F("넣지 못한 것 {0}개", o.errors.Count) + "\n" + string.Join("\n", o.errors.Take(6)) : ""));
        }

        // ═══════════ 설정값 ═══════════
        static int _valTab; static string _valFind = "";
        Control BuildValues()
        {
            var d = Dev; if (d == null) return EmptyFill("설정값"); _bar.Visible = true; _shownDev = d.Serial + "/" + d.Loaded; var t = T.Cur; var s = d.Serial; var root = new Panel { BackColor = t.Window, Padding = new Padding(T.Dpi(28), T.Dpi(6), T.Dpi(20), T.Dpi(14)) };
            var all = new List<(string k, string v)>(); string[] ns = { null, "system", "secure", "global" }; var sum = new Label { Dock = DockStyle.Bottom, Height = T.Fh(24), ForeColor = t.SubText, BackColor = Color.Transparent, TextAlign = ContentAlignment.BottomLeft }; var list = new TList { Dock = DockStyle.Fill }; list.Col("이름", 420).Col("값", 400); list.SetRowHeight(24);
            var top = new Panel { Dock = DockStyle.Top, Height = T.Fh(44), BackColor = Color.Transparent }; var tab = new TSegment("속성 (getprop)", "시스템", "보안", "전역") { SelectedIndex = _valTab }; var find = new TInput(240) { Text = _valFind }; Cue(find, "이름 · 값으로 찾기"); var l = L.Row(tab); l.Dock = DockStyle.Left; var r = L.Row(find, Btn("고치기…", BtnKind.Normal, "\uE70F", () => EditVal()), Btn("더하기…", BtnKind.Ghost, "\uE710", () => EditVal(true))); r.Dock = DockStyle.Right; top.Controls.Add(r); top.Controls.Add(l);
            var body = new Panel { Dock = DockStyle.Fill, BackColor = t.Surface, Padding = new Padding(1) }; body.Controls.Add(list); root.Controls.Add(body); root.Controls.Add(sum); root.Controls.Add(top);
            void Fill() { var q = _valFind.Trim(); var v = all.Where(x => q.Length == 0 || x.k.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 || x.v.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0).ToList(); list.SetRows(v.Select(x => new TRow(x.k, x.k, x.v.Replace("\n", " ")))); sum.Text = I18n.F("{0}개", v.Count) + "     " + I18n.T("값을 잘못 바꾸면 기기가 이상하게 움직일 수 있습니다. 바꾸기 전 값을 적어 두세요."); }
            void Load() { if (_demo) { all = DemoProps(); Fill(); return; } sum.Text = I18n.T("불러오는 중…"); int k = _valTab; Bg(() => k == 0 ? Parse.GetProp(Adb.Shell(s, "getprop").Out).Select(x => (x.Key, x.Value)).ToList() : Parse.KeyValues(Adb.Shell(s, "settings list " + ns[k]).Out), v => { if (k != _valTab) return; all = v.OrderBy(x => x.Item1).ToList(); Fill(); }, ex => sum.Text = Msg(ex)); }
            void EditVal(bool add = false)
            {
                var cur = add ? null : list.SelectedRows.FirstOrDefault()?.Tag as string; if (!add && cur == null) { Say("고칠 값을 고르세요."); return; } if (_valTab == 0 && cur != null && cur.StartsWith("ro.")) { Say("ro. 로 시작하는 속성은 바꿀 수 없습니다.", true); return; }
                if (add) { cur = Dialogs.Input(this, "새로 넣을 이름", "", I18n.T("더하기")); if (string.IsNullOrWhiteSpace(cur)) return; cur = cur.Trim(); if (!Regex.IsMatch(cur, @"^[\w.\-:/]+$")) { Say("이름에는 영문 · 숫자 · . _ - 만 쓸 수 있습니다.", true); return; } } var old = all.FirstOrDefault(x => x.k == cur).v ?? ""; var v = Dialogs.Input(this, cur, old, I18n.T("값 바꾸기")); if (v == null || v == old && !add) return;
                if (!Dialogs.Confirm(this, cur + "\n\n" + I18n.F("지금: {0}", old.Length > 0 ? old : I18n.T("(없음)")) + "\n" + I18n.F("바꿀 값: {0}", v), "바꾸기", "취소", true) || _demo) return; Bg(() => { var x = Adb.Shell(s, _valTab == 0 ? "setprop " + Adb.Q(cur) + " " + Adb.Q(v) : "settings put " + ns[_valTab] + " " + Adb.Q(cur) + " " + Adb.Q(v)); if (!x.Ok || x.All.Contains("Exception") || x.All.Contains("failed")) throw new AdbException(I18n.T("기기가 이 값을 바꾸지 못하게 막고 있습니다."), x.All); }, () => { Say("바꿨습니다."); Load(); }, Error);
            }
            list.RowActivated += x => EditVal(); list.RowMenu = x => MakeMenu(("고치기…", () => EditVal()), ("값 복사", () => Copy(all.FirstOrDefault(y => y.k == (string)x.Tag).v)), ("이름 복사", () => Copy((string)x.Tag)), ("지우기…", _valTab == 0 ? (Action)null : () => { if (Dialogs.Confirm(this, I18n.F("{0} 을(를) 지울까요? 기기가 기본값을 다시 씁니다.", (string)x.Tag), "지우기", "취소", true)) Bg(() => Adb.Sh(s, "settings delete " + ns[_valTab] + " " + Adb.Q((string)x.Tag)), _ => Load(), Error); }));
            tab.SelectedIndexChanged += (o, e) => { _valTab = tab.SelectedIndex; Load(); }; find.Box.TextChanged += (o, e) => { _valFind = find.Text; Fill(); }; Load(); return root;
        }
    }
}
