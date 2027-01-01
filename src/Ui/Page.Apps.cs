// 앱: 목록 · 거르기 · 설치 · 제거 · 권한 · APK 꺼내기
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using NowKit;
using NowKit.UI;

namespace PhoneOnPc
{
    public sealed partial class MainForm
    {
        static readonly Dictionary<string, List<AppItem>> _apps = new Dictionary<string, List<AppItem>>(); static readonly Dictionary<string, Image> _icons = new Dictionary<string, Image>();
        static int _appTab; static string _appFind = ""; TList _al; Label _asum; Action _appSel;

        Control BuildApps()
        {
            var d = Dev; if (d == null) return EmptyFill("앱"); _bar.Visible = true; _shownDev = d.Serial + "/" + d.Loaded; var t = T.Cur;
            var root = new Panel { BackColor = t.Window, Padding = new Padding(T.Dpi(28), T.Dpi(6), T.Dpi(20), T.Dpi(14)) };
            var top = new Panel { Dock = DockStyle.Top, Height = T.Fh(44), BackColor = Color.Transparent };
            var tab = new TSegment("설치한 앱", "시스템", "꺼 둔 앱", "모두") { SelectedIndex = _appTab }; tab.SelectedIndexChanged += (s, e) => { _appTab = tab.SelectedIndex; FillApps(); }; var tabs = L.Row(tab); tabs.Dock = DockStyle.Left;
            var find = new TInput(200) { Text = _appFind }; Cue(find, "이름 · 패키지로 찾기"); find.Box.TextChanged += (s, e) => { _appFind = find.Text; FillApps(); };
            var r = L.Row(find, Btn("설치…", BtnKind.Primary, "\uE710", PickInstall), Ico("\uE72C", "목록 다시 읽기", () => { _apps.Remove(S); LoadApps(); })); r.Dock = DockStyle.Right; top.Controls.Add(r); top.Controls.Add(tabs);
            _asum = new Label { Dock = DockStyle.Bottom, Height = T.Fh(24), ForeColor = t.SubText, BackColor = Color.Transparent, TextAlign = ContentAlignment.BottomLeft, AutoEllipsis = true, Text = I18n.T("앱 목록을 읽는 중…") };
            _al = new TList { Dock = DockStyle.Fill }; _al.Col("앱", 190).Col("패키지", 190).Col("버전", 80).Col("크기", 76, 1).Col("업데이트", 100); _al.SetRowHeight(34);
            _al.IconPainter = (g, rc, row) => { if (_icons.TryGetValue(((AppItem)row.Tag).Package, out var im)) { g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic; g.DrawImage(im, rc); } else using (var p = Theme.RoundRect(rc, T.Dpi(4))) using (var b = new SolidBrush(t.Surface2)) g.FillPath(b, p); };
            _al.RowMenu = row => AppMenu(); _al.RowActivated += row => LaunchApp(); _al.SelectedIndexChanged += (s, e) => { _appSel?.Invoke(); AppSummary(); }; _al.KeyDown += (s, e) => { if (e.KeyCode == Keys.Delete) UninstallSel(false); };
            var body = new Panel { Dock = DockStyle.Fill, BackColor = t.Surface, Padding = new Padding(1) }; body.Controls.Add(_al);
            root.Controls.Add(body); root.Controls.Add(AppPane()); root.Controls.Add(_asum); root.Controls.Add(top);
            var cts = new CancellationTokenSource(); _onLeave = () => cts.Cancel(); _iconCt = cts.Token; if (_demo) { _apps[d.Serial] = DemoApps(); FillApps(); } else if (_apps.ContainsKey(d.Serial)) { FillApps(); LoadIcons(); } else LoadApps(); return root;
        }
        CancellationToken _iconCt;
        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, string l);
        /// <summary>빈 칸에 흐린 안내 글</summary>
        static void Cue(TInput i, string s) { void On() => SendMessage(i.Box.Handle, 0x1501, new IntPtr(1), I18n.T(s)); if (i.Box.IsHandleCreated) On(); i.Box.HandleCreated += (x, e) => On(); }
        void LoadApps() { var s = S; if (s == null || _demo) return; _asum.Text = I18n.T("앱 목록을 읽는 중…"); Bg(() => Apps.List(s), l => { _apps[s] = l; FillApps(); LoadIcons(); }, ex => { _asum.Text = Msg(ex); }); }
        void LoadIcons()
        {
            var s = S; if (!_apps.TryGetValue(s, out var l)) return; var need = l.Where(a => !_icons.ContainsKey(a.Package)).OrderBy(a => a.System ? 1 : 0).ThenBy(a => a.Launchable ? 0 : 1).Select(a => a.Package).ToList(); if (need.Count == 0) return; var ct = _iconCt; int n = 0;
            Bg(() => Apps.Icons(s, need, 72, (p, b) => { Image im; try { using (var x = Image.FromStream(new MemoryStream(b))) im = new Bitmap(x); } catch { return; } Ui(() => { _icons[p] = im; if (++n % 12 == 0) _al?.Invalidate(); }); }, ct), () => _al.Invalidate(), _ => { });
        }
        void FillApps()
        {
            if (_al == null || _al.IsDisposed || !_apps.TryGetValue(Dev?.Serial ?? "", out var l)) return; var q = _appFind.Trim();
            var v = l.Where(a => (_appTab == 0 ? !a.System : _appTab == 1 ? a.System : _appTab == 2 ? !a.Enabled : true) && (q.Length == 0 || a.Name.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0 || a.Package.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0)).OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            _al.SetRows(v.Select(a => new TRow(a, a.Name + (a.Enabled ? "" : "  (" + I18n.T("꺼짐") + ")"), a.Package, a.Version, a.Size > 0 ? Kit.Size(a.Size) : "", a.Updated.Year > 2009 ? a.Updated.ToString("yyyy-MM-dd") : "") { Fore = a.Enabled ? (Color?)null : T.Cur.SubText }.K(a.Name.ToLower(), a.Package, a.Version, a.Size, a.Updated))); AppSummary(); _appSel?.Invoke();
        }
        List<AppItem> SelApps() => _al?.SelectedRows.Select(r => (AppItem)r.Tag).ToList() ?? new List<AppItem>();
        void AppSummary() { var s = SelApps(); _asum.Text = s.Count > 1 ? I18n.F("{0}개 고름", s.Count) + "  ·  " + Kit.Size(s.Sum(a => a.Size)) : I18n.F("앱 {0}개", _al.Rows.Count) + "     " + I18n.T("APK 파일을 이 창에 끌어다 놓으면 설치됩니다"); }

        Control AppPane()
        {
            var t = T.Cur; var p = new Panel { Dock = DockStyle.Right, Width = T.Dpi(290), BackColor = t.Window, Padding = new Padding(T.Dpi(14), 0, 0, 0) }; var inner = new FlowLayoutPanel { Dock = DockStyle.Fill, BackColor = t.Surface, Padding = new Padding(T.Dpi(14)), FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true }; DarkScroll.Apply(inner); p.Controls.Add(inner);
            _appSel = () =>
            {
                var l = SelApps(); inner.SuspendLayout(); foreach (Control c in inner.Controls.Cast<Control>().ToList()) c.Dispose(); inner.Controls.Clear(); int w = p.Width - T.Dpi(14 + 28 + 18);
                if (l.Count == 0) inner.Controls.Add(L.Text("앱을 고르면 할 수 있는 일이 여기에 나옵니다.", true, 240));
                else
                {
                    var a = l[0]; var name = L.Text(l.Count > 1 ? I18n.F("앱 {0}개", l.Count) : a.Name, false, 240); name.Font = t.CardTitle; inner.Controls.Add(name);
                    if (l.Count == 1) { inner.Controls.Add(L.Text(a.Package, true, 240)); inner.Controls.Add(L.Text(a.Version + " (" + a.Code + ")\n" + (a.Size > 0 ? Kit.Size(a.Size) + (a.Splits > 0 ? "  ·  " + I18n.F("나뉜 APK {0}개", a.Splits + 1) : "") + "\n" : "") + (a.Target > 0 ? I18n.F("대상 Android API {0} · 최소 {1}", a.Target, a.Min) + "\n" : "") + (a.Installer.Length > 0 ? I18n.T("설치한 곳") + ": " + (a.Installer == "com.android.vending" ? "Google Play" : a.Installer) : ""), true, 240)); }
                    void B(string text, string icon, Action act, BtnKind k = BtnKind.Normal) { var b = Btn(text, k, icon, act); b.AutoWidth = false; b.Width = w; b.Margin = new Padding(0, T.Dpi(3), 0, T.Dpi(3)); inner.Controls.Add(b); }
                    if (l.Count == 1 && a.Launchable && a.Enabled) { B("기기에서 열기", "\uE768", LaunchApp, BtnKind.Primary); B("새 화면에서 열기", "\uE8A7", AppOwnDisplay); }
                    B("멈추기", "\uE71A", () => EachApp("멈추기", null, (s, x) => Apps.Stop(s, x.Package), "멈췄습니다.")); B("APK 꺼내기…", "\uE896", ExtractSel); if (l.Count == 1) B("권한…", "\uE8D7", () => PermWindow(a));
                    if (l.Any(x => x.Enabled)) B("사용 안 함", "\uE733", () => EnableSel(false)); if (l.Any(x => !x.Enabled)) B("다시 사용", "\uE73E", () => EnableSel(true));
                    B("데이터 지우기…", "\uE894", ClearSel); B("제거…", "\uE74D", () => UninstallSel(false), BtnKind.Danger);
                }
                inner.ResumeLayout(true);
            };
            _appSel(); return p;
        }
        ContextMenuStrip AppMenu() { var one = SelApps().Count == 1; var a = SelApps().FirstOrDefault(); if (a == null) return null; return MakeMenu(("기기에서 열기", one ? (Action)LaunchApp : null), ("새 화면에서 열기", one ? (Action)AppOwnDisplay : null), ("앱 정보 화면 열기", one ? () => Sh1("am start -a android.settings.APPLICATION_DETAILS_SETTINGS -d package:" + a.Package, "기기에서 열었습니다.") : (Action)null), (null, null), ("APK 꺼내기…", ExtractSel), ("권한…", one ? () => PermWindow(a) : (Action)null), ("자세한 정보", one ? () => { var s = S; Bg(() => Apps.Dump(s, a.Package), o => TextWindow(a.Name, o)); } : (Action)null), ("로그에서 이 앱만 보기", one ? () => { _logPkg = a.Package; ShowPage("log"); } : (Action)null), ("패키지 이름 복사", () => { Copy(string.Join("\r\n", SelApps().Select(x => x.Package))); Say("복사했습니다."); }), (null, null), ("데이터 지우기…", ClearSel), ("제거 (데이터는 남기기)…", () => UninstallSel(true)), ("제거…", () => UninstallSel(false))); }
        void Sh1(string cmd, string ok) { var s = S; if (s == null || _demo) return; Bg(() => { var r = Adb.Shell(s, cmd); if (!r.Ok || r.All.Contains("Error:")) throw new AdbException(r.All); }, () => Say(ok), Error); }
        void LaunchApp() { var a = SelApps().FirstOrDefault(); if (a == null || _demo) return; var s = S; Bg(() => Apps.Launch(s, a.Package), () => Say(I18n.F("{0} 을(를) 열었습니다.", a.Name)), Error); }
        void AppOwnDisplay() { var a = SelApps().FirstOrDefault(); if (a == null) return; var o = Presets.Last; o.Source = "new"; if (o.NewDisplay.Length == 0) o.NewDisplay = "1280x800/200"; o.Flex = true; o.StartApp = a.Package; o.Record = false; o.Title = a.Name; o.ScreenOff = false; StartMirror(o); }
        /// <summary>고른 앱마다 차례로 (실패한 것은 모아서 알림)</summary>
        void EachApp(string title, string confirm, Action<string, AppItem> act, string ok, bool danger = false, bool reload = false)
        {
            var l = SelApps(); if (l.Count == 0 || _demo) return; if (confirm != null && !Dialogs.Confirm(this, I18n.F("{0} — 앱 {1}개", Dev.Name, l.Count) + "\n\n" + string.Join("\n", l.Take(8).Select(a => "•  " + a.Name)) + (l.Count > 8 ? "\n…" : "") + "\n\n" + I18n.T(confirm), title, "취소", danger)) return; var s = S;
            Bg(() => { var bad = new List<string>(); foreach (var a in l) try { act(s, a); } catch (AdbException ex) { bad.Add(a.Name + ": " + ex.Message); } return bad; }, bad => { if (bad.Count > 0) Dialogs.Error(this, string.Join("\n", bad.Take(8))); else Say(ok); if (reload) LoadApps(); }, Error);
        }
        void EnableSel(bool on) => EachApp(on ? "다시 사용" : "사용 안 함", on ? null : SelApps().Any(a => a.System) ? "시스템 앱을 끄면 기기의 일부 기능이 멈출 수 있습니다. 여기서 언제든 다시 켤 수 있습니다." : "앱이 숨겨지고 돌지 않습니다. 데이터는 그대로이고 언제든 다시 켤 수 있습니다.", (s, a) => Apps.Enable(s, a.Package, on), on ? "다시 켰습니다." : "껐습니다.", false, true);
        void ClearSel() => EachApp("데이터 지우기", "앱의 로그인 정보 · 설정 · 저장한 내용이 모두 지워집니다. 되돌릴 수 없습니다.", (s, a) => Apps.Clear(s, a.Package), "데이터를 지웠습니다.", true);
        void UninstallSel(bool keep) { var l = SelApps(); EachApp("제거", l.Any(a => a.System) ? "시스템 앱은 이 사용자에게서만 제거됩니다. 필요한 앱을 지우면 기기가 제대로 켜지지 않을 수도 있습니다. 확실하지 않으면 '사용 안 함' 을 쓰세요." : keep ? "앱을 제거하고 데이터는 남깁니다. 같은 서명의 앱을 다시 설치하면 이어서 쓸 수 있습니다." : "앱과 앱의 데이터가 함께 지워집니다. 되돌릴 수 없습니다.", (s, a) => Apps.Uninstall(s, a.Package, keep), "제거했습니다.", true, true); }
        void ExtractSel()
        {
            var l = SelApps(); if (l.Count == 0 || _demo) return; var dir = AskFolder(this, "APK 를 저장할 폴더", PullDir); if (dir == null) return; var s = S; string last = null; int n = 0;
            if (Work(I18n.T("APK 꺼내는 중"), (r, ct) => { foreach (var a in l) { last = Apps.Extract(s, a, dir, r, ct); n++; } })) { Say(I18n.F("APK {0}개를 저장했습니다.", n)); if (last != null) Kit.Reveal(last); }
        }

        // ── 권한 ──
        void PermWindow(AppItem a)
        {
            var s = S; if (_demo) return; Bg(() => Parse.Permissions(Apps.Dump(s, a.Package)), l =>
            {
                var rt = l.Where(p => p.runtime).OrderBy(p => p.name).ToList(); var checks = new List<(TCheck c, string name, bool was)>();
                int r = Dialogs.Custom(this, a.Name, rt.Count == 0 ? "켜고 끌 수 있는 권한이 없는 앱입니다." : "켜고 끌 권한을 고르고 '적용' 을 누르세요.", rt.Count == 0 ? new[] { "닫기" } : new[] { "적용", "닫기" }, b =>
                {
                    foreach (var p in rt) { var c = new TCheck(PermName(p.name)) { Checked = p.granted }; new ToolTip().SetToolTip(c, p.name); checks.Add((c, p.name, p.granted)); b.Body.Controls.Add(c); }
                    var fix = l.Where(p => !p.runtime && p.granted).Select(p => p.name.Substring(p.name.LastIndexOf('.') + 1)).ToList(); if (fix.Count > 0) b.Body.Controls.Add(L.Text(I18n.T("설치할 때 정해지는 권한") + ": " + string.Join(", ", fix.Take(30)) + (fix.Count > 30 ? " …" : ""), true, 520));
                });
                var ch = checks.Where(c => c.c.Checked != c.was).Select(c => (c.name, on: c.c.Checked)).ToList(); if (r != 0 || ch.Count == 0) return;
                Bg(() => { var bad = new List<string>(); foreach (var (n, on) in ch) try { Apps.Grant(s, a.Package, n, on); } catch (AdbException ex) { bad.Add(PermName(n) + ": " + ex.Message); } return bad; }, bad => { if (bad.Count > 0) Dialogs.Error(this, string.Join("\n", bad)); else Say("권한을 바꿨습니다."); }, Error);
            }, Error);
        }
        static readonly Dictionary<string, string> PermKo = new Dictionary<string, string> { { "CAMERA", "카메라" }, { "RECORD_AUDIO", "마이크" }, { "ACCESS_FINE_LOCATION", "정확한 위치" }, { "ACCESS_COARSE_LOCATION", "대략적인 위치" }, { "ACCESS_BACKGROUND_LOCATION", "뒤에서도 위치" }, { "READ_CONTACTS", "연락처 읽기" }, { "WRITE_CONTACTS", "연락처 쓰기" }, { "GET_ACCOUNTS", "계정 보기" }, { "READ_CALENDAR", "캘린더 읽기" }, { "WRITE_CALENDAR", "캘린더 쓰기" }, { "READ_SMS", "문자 읽기" }, { "SEND_SMS", "문자 보내기" }, { "RECEIVE_SMS", "문자 받기" }, { "READ_CALL_LOG", "통화 기록 읽기" }, { "CALL_PHONE", "전화 걸기" }, { "READ_PHONE_STATE", "휴대전화 상태" }, { "READ_PHONE_NUMBERS", "전화번호 읽기" }, { "POST_NOTIFICATIONS", "알림" }, { "READ_EXTERNAL_STORAGE", "저장소 읽기" }, { "WRITE_EXTERNAL_STORAGE", "저장소 쓰기" }, { "READ_MEDIA_IMAGES", "사진" }, { "READ_MEDIA_VIDEO", "영상" }, { "READ_MEDIA_AUDIO", "음악 · 소리" }, { "READ_MEDIA_VISUAL_USER_SELECTED", "고른 사진만" }, { "ACCESS_MEDIA_LOCATION", "사진 속 위치" }, { "BLUETOOTH_CONNECT", "블루투스 연결" }, { "BLUETOOTH_SCAN", "블루투스 찾기" }, { "BLUETOOTH_ADVERTISE", "블루투스 알리기" }, { "NEARBY_WIFI_DEVICES", "주변 Wi-Fi 기기" }, { "ACTIVITY_RECOGNITION", "신체 활동" }, { "BODY_SENSORS", "신체 센서" } };
        static string PermName(string p) { var k = p.Substring(p.LastIndexOf('.') + 1); return PermKo.TryGetValue(k, out var n) && p.StartsWith("android.permission.") ? I18n.T(n) + "  (" + k + ")" : k; }

        // ── 설치 ──
        static InstallOptions Opt() => new InstallOptions { Downgrade = Kit.GetBool("inst.down", false), Grant = Kit.GetBool("inst.grant", false), TestOnly = Kit.GetBool("inst.test", true), LowTarget = Kit.GetBool("inst.low", false) };
        void PickInstall() { using (var d = new OpenFileDialog { Multiselect = true, Title = I18n.T("설치할 앱"), Filter = I18n.T("Android 앱") + "|*.apk;*.xapk;*.apkm;*.apks" }) if (d.ShowDialog(this) == DialogResult.OK) InstallFiles(d.FileNames); }
        void InstallFiles(string[] files, List<Device> to = null)
        {
            if (_demo) return; to = to ?? (Dev == null ? new List<Device>() : new List<Device> { Dev }); if (to.Count == 0) { Say("먼저 기기를 연결하세요.", true); return; }
            TCheck one = null, dn = null, gr = null, ts = null, lo = null; bool many = files.Length > 1 && files.All(f => f.EndsWith(".apk", StringComparison.OrdinalIgnoreCase)); bool looksSplit = many && files.Any(f => Path.GetFileName(f).IndexOf("split", StringComparison.OrdinalIgnoreCase) >= 0 || Path.GetFileName(f).IndexOf("config.", StringComparison.OrdinalIgnoreCase) >= 0 || Path.GetFileName(f).StartsWith("base", StringComparison.OrdinalIgnoreCase));
            int r = Dialogs.Custom(this, "앱 설치", string.Join(", ", to.Select(x => x.Name)) + I18n.T(" 에 설치합니다.") + "\n\n" + string.Join("\n", files.Take(8).Select(f => "•  " + Path.GetFileName(f) + "  (" + Kit.Size(new FileInfo(f).Length) + ")")) + (files.Length > 8 ? "\n…" : "") + "\n\n" + I18n.T("믿을 수 있는 곳에서 받은 파일만 설치하세요."), new[] { "설치", "취소" }, b =>
            {
                if (many) { one = new TCheck("모두 한 앱의 조각(나뉜 APK)입니다") { Checked = looksSplit }; b.Body.Controls.Add(one); }
                dn = new TCheck("낮은 버전도 설치") { Checked = Opt().Downgrade }; gr = new TCheck("권한을 모두 허용한 채로 설치") { Checked = Opt().Grant }; ts = new TCheck("시험용 앱도 설치") { Checked = Opt().TestOnly }; lo = new TCheck("오래된 앱도 설치 (Android 14+)") { Checked = Opt().LowTarget };
                foreach (var c in new[] { dn, gr, ts, lo }) b.Body.Controls.Add(c);
            }, 600);
            if (r != 0) return; Kit.Set("inst.down", dn.Checked); Kit.Set("inst.grant", gr.Checked); Kit.Set("inst.test", ts.Checked); Kit.Set("inst.low", lo.Checked); var o = Opt();
            var sets = one != null && one.Checked ? new List<string[]> { files } : files.Select(f => new[] { f }).ToList(); var bad = new List<string>(); int ok = 0;
            bool fin = Work(I18n.T("앱 설치 중"), (rep, ct) => { foreach (var d in to) foreach (var x in sets) { var n = Path.GetFileName(x[0]); rep((to.Count > 1 ? d.Name + " — " : "") + n, 0, 0); try { Apps.Install(d, x, o, (a, b, c) => rep((to.Count > 1 ? d.Name + " — " : "") + (b >= c && c > 0 ? I18n.T("기기가 설치하는 중") : a), b, c), ct); ok++; } catch (AdbException ex) { bad.Add((to.Count > 1 ? d.Name + " · " : "") + n + "\n" + ex.Message); } catch (InvalidDataException) { bad.Add(n + "\n" + I18n.T("파일이 망가졌습니다.")); } } });
            foreach (var d in to) _apps.Remove(d.Serial); if (Page == "apps") LoadApps(); if (bad.Count > 0) Dialogs.Error(this, (ok > 0 ? I18n.F("{0}개는 설치했습니다.", ok) + "\n\n" : "") + string.Join("\n\n", bad.Take(6)), I18n.T("설치하지 못한 앱")); else if (fin) Say(I18n.F("앱 {0}개를 설치했습니다.", ok));
        }
        /// <summary>앱 고르기 창 → 패키지 이름</summary>
        void PickApp(Action<string> got)
        {
            var s = S; if (s == null) return; void Open(List<AppItem> l)
            {
                TList v = null; l = l.Where(a => a.Launchable && a.Enabled).OrderBy(a => a.System ? 1 : 0).ThenBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
                int r = Dialogs.Custom(this, "앱 고르기", "", new[] { "고르기", "취소" }, b =>
                {
                    var q = new TInput(500) { Margin = new Padding(0, 0, 0, T.Dpi(8)) }; Cue(q, "이름 · 패키지로 찾기"); v = new TList { Size = new Size(T.Dpi(500), T.Dpi(340)), MultiSelect = false }; v.Col("앱", 220).Col("패키지", 260); v.SetRowHeight(28);
                    void Fill() => v.SetRows(l.Where(a => q.Text.Length == 0 || a.Name.IndexOf(q.Text, StringComparison.CurrentCultureIgnoreCase) >= 0 || a.Package.Contains(q.Text)).Select(a => new TRow(a, a.Name, a.Package))); q.Box.TextChanged += (x, e) => Fill(); Fill(); v.RowActivated += x => { b.Result = 0; b.Close(); }; b.Body.Controls.Add(q); b.Body.Controls.Add(v);
                }, 560);
                var sel = v.SelectedRows.FirstOrDefault(); if (r == 0 && sel != null) got(((AppItem)sel.Tag).Package);
            }
            if (_apps.TryGetValue(s, out var have)) Open(have); else Bg(() => Apps.List(s), l => { _apps[s] = l; Open(l); }, Error);
        }
    }
}
