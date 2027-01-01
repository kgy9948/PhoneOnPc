// 화면: 미러링 설정(프리셋 · 자세히) 과 끼워 넣은 화면
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using NowKit;
using NowKit.UI;

namespace PhoneOnPc
{
    public sealed partial class MainForm
    {
        static MirrorOptions _mo; static string _preset = "기본"; static int _moTab;
        /// <summary>보는 곳: window = 도구 막대가 있는 따로 창, here = 이 창 안, plain = scrcpy 창 그대로</summary>
        static string Where { get => Kit.Get("mirror.where", "window"); set => Kit.Set("mirror.where", value); }
        static readonly string[] Wheres = { "window", "here", "plain" };

        Control BuildMirror()
        {
            _bar.Visible = true; _shownDev = Dev?.Serial + "/" + (Dev?.Loaded ?? false);
            var here = MirrorSession.All.FirstOrDefault(m => m.D.Serial == S && MirrorHost.Holds(m));
            if (here != null)
            {
                var p = new Panel { Dock = DockStyle.Fill, BackColor = T.Cur.Window, Padding = new Padding(T.Dpi(20), T.Dpi(8), T.Dpi(20), T.Dpi(16)) };
                var h = new MirrorHost(here, true) { Dock = DockStyle.Fill }; p.Controls.Add(h); _onLeave = h.Detach; return p;
            }
            return CardHost(BuildMirrorOptions);
        }

        void BuildMirrorOptions(FlowLayoutPanel f)
        {
            if (_mo == null) _mo = Presets.Last;
            Header(f, "화면", "기기 화면과 소리를 PC 로 가져와 마우스 · 키보드로 조작합니다.");
            if (Dev == null) { f.Controls.Add(NoDevice()); return; }

            // ── 시작 ──
            var c = new TCard("시작", I18n.F("{0} 의 화면을 엽니다", Dev.Name)); var all = Presets.BuiltIn.Where(p => !p.O.Otg || Kit.GetBool("lab.otg", false)).Concat(Presets.Own()).ToList();
            var pick = new TCombo(300, all.Select(p => (object)(p.Own ? p.Name : I18n.T(p.Name))).ToArray()) { SelectedIndex = Math.Max(0, all.FindIndex(p => p.Name == _preset)) }; var desc = Hint(I18n.T(all[Math.Max(0, pick.SelectedIndex)].Desc));
            pick.SelectedIndexChanged += (s, e) => { var p = all[pick.SelectedIndex]; _preset = p.Name; _mo = p.O.Clone(); Presets.Last = _mo; RefreshPage(); };
            var del = Btn("설정 지우기", BtnKind.Ghost, null, () => { if (Dialogs.Confirm(this, I18n.F("저장한 설정 '{0}' 을(를) 지울까요?", _preset), "지우기", "취소", true)) { Presets.DeleteOwn(_preset); _preset = "기본"; RefreshPage(); } }); del.Visible = all[Math.Max(0, pick.SelectedIndex)].Own;
            Row(c, "미리 정한 설정", L.Row(pick, del, desc));
            var wh = new TSegment("도구 막대가 있는 창", "이 창 안에", "scrcpy 창 그대로") { SelectedIndex = Math.Max(0, Array.IndexOf(Wheres, Where)) }; wh.SelectedIndexChanged += (s, e) => Where = Wheres[wh.SelectedIndex]; Row(c, "보는 곳", wh);
            var warn = L.Text("", false, 760); warn.ForeColor = T.Cur.Danger; var cmd = Sub("");
            void Sync() { var p = _mo.Problem(Dev); warn.Text = p == null ? "" : I18n.T(p); warn.Visible = p != null; cmd.Text = "scrcpy " + Kit.JoinArgs(_mo.Args(Dev?.Serial ?? "?")); Presets.Last = _mo; }
            Full(c, L.Row(Btn("화면 보기", BtnKind.Primary, "\uE7F4", () => StartMirror(_mo)), Btn("녹화 시작", BtnKind.Normal, "\uE7C8", () => { var o = _mo.Clone(); o.Record = true; StartMirror(o); }), Btn("지금 설정 저장…", BtnKind.Ghost, "\uE74E", SavePreset), Btn("명령 복사", BtnKind.Ghost, "\uE8C8", () => { Copy(cmd.Text); Say("복사했습니다."); })));
            Full(c, warn); Full(c, cmd); f.Controls.Add(c);

            var run = MirrorSession.All; if (run.Count > 0)
            {
                var r = new TCard("켜져 있는 화면"); foreach (var m in run) { var s = m; Full(r, L.Row(Btn("끝내기", BtnKind.Normal, "\uE711", () => Bg(s.Stop, null, null, true)), Txt(s.Name + "  ·  " + (s.O.Source == "camera" ? I18n.T("카메라") : s.O.Source == "new" ? I18n.T("새 화면") : s.O.Otg ? "OTG" : s.O.NoVideo ? I18n.T("소리") : I18n.T("화면")) + (s.O.Record ? "  ·  ● " + I18n.T("녹화 중") : "")))); }
                if (run.Count > 1) Full(r, Btn("모두 끝내기", BtnKind.Ghost, null, () => Bg(MirrorSession.StopAll, null, null, true))); f.Controls.Add(r);
            }

            // ── 설정 ──
            var tab = new TSegment("기본", "영상", "소리", "조작", "창 · 기기", "보여 줄 것", "녹화") { SelectedIndex = _moTab }; tab.SelectedIndexChanged += (s, e) => { _moTab = tab.SelectedIndex; RefreshPage(); }; tab.Margin = new Padding(0, T.Dpi(4), 0, T.Dpi(12)); f.Controls.Add(tab);
            var k = new TCard(null); var o_ = typeof(MirrorOptions);
            void Set(string n, object v) { o_.GetField(n).SetValue(_mo, v); Sync(); } object Get(string n) => o_.GetField(n).GetValue(_mo);
            void Ck(string text, string n, bool invert = false, string hint = null, Func<bool> show = null) { var x = new TCheck(text) { Checked = (bool)Get(n) != invert }; x.CheckedChanged += (s, e) => Set(n, x.Checked != invert); Full(k, x); if (hint != null) { var h = Sub(hint); h.Margin = new Padding(T.Dpi(48), 0, 0, T.Dpi(4)); Full(k, h); h.Margin = new Padding(T.Dpi(48), 0, 0, T.Dpi(4)); } }
            void Cb(string label, string n, params (string v, string text)[] items)
            {
                var ty = o_.GetField(n).FieldType; string cur = Convert.ToString(Get(n), System.Globalization.CultureInfo.InvariantCulture); var l = items.ToList(); if (!l.Any(i => i.v == cur)) l.Add((cur, cur));
                var x = new TCombo(300, l.Select(i => (object)I18n.T(i.text)).ToArray()) { SelectedIndex = l.FindIndex(i => i.v == cur) }; x.SelectedIndexChanged += (s, e) => Set(n, Convert.ChangeType(l[x.SelectedIndex].v, ty, System.Globalization.CultureInfo.InvariantCulture)); Row(k, label, x);
            }
            void Tx(string label, string n, string hint, int w = 220) { var x = new TInput(w) { Text = (string)Get(n) }; x.Box.TextChanged += (s, e) => Set(n, x.Text.Trim()); Row(k, label, L.Row(x, Hint(hint))); }
            void Nm(string label, string n, int max, string hint) { var x = new TNumber(0, max, 110) { Value = (int)Get(n) }; x.ValueChanged += (s, e) => Set(n, (int)x.Value); Row(k, label, L.Row(x, Hint(hint))); }
            void Size_() => Cb("화면 크기", "MaxSize", ("0", "원래 크기"), ("2560", "2560"), ("1920", "1920"), ("1600", "1600"), ("1280", "1280"), ("1024", "1024"), ("800", "800"), ("640", "640"));
            void Fps_() => Cb("초당 화면 수", "MaxFps", ("0", "제한 없음"), ("144", "144"), ("120", "120"), ("90", "90"), ("60", "60"), ("30", "30"), ("15", "15"));
            void Rate_() => Cb("화질 (비트레이트)", "VideoMbps", ("0", "기본 (8 Mbps)"), ("1", "1 Mbps"), ("2", "2 Mbps"), ("4", "4 Mbps"), ("12", "12 Mbps"), ("16", "16 Mbps"), ("24", "24 Mbps"), ("40", "40 Mbps"), ("60", "60 Mbps"));
            switch (_moTab)
            {
                case 0:
                    Size_(); Fps_(); Rate_(); Ck("소리 가져오기", "Audio", false, "Android 11 이상. 켜면 기기에서는 소리가 나지 않습니다."); Ck("PC 에서 조작하기", "Control"); Ck("기기 화면은 끄기", "ScreenOff", false, "PC 에서 보는 동안 휴대폰 화면만 꺼집니다. 전원 단추를 누르면 다시 켜집니다."); Ck("보는 동안 잠들지 않게", "StayAwake"); Ck("항상 위에", "OnTop"); break;
                case 1:
                    Size_(); Fps_(); Rate_(); Cb("영상 형식", "VideoCodec", ("", "자동 (H.264)"), ("h264", "H.264"), ("h265", "H.265 (HEVC)"), ("av1", "AV1"), ("vp9", "VP9"), ("vp8", "VP8")); Nm("영상 모아 두기", "VideoBuffer", 2000, "ms — 늘리면 덜 끊기고 더 늦게 보임");
                    Tx("잘라 내기", "Crop", "너비:높이:X:Y  예: 1080:1080:0:600"); Cb("가져오는 방향", "CaptureOrientation", ("", "기기 그대로"), ("@", "지금 방향으로 고정"), ("0", "0°"), ("90", "90°"), ("180", "180°"), ("270", "270°"), ("flip0", "좌우 뒤집기")); Cb("보여 주는 방향", "Orientation", ("", "그대로"), ("90", "90°"), ("180", "180°"), ("270", "270°"), ("flip0", "좌우 뒤집기"));
                    Tx("기울이기", "Angle", "도 (시계 방향)", 110); Tx("다른 화면", "DisplayId", "화면 번호 (빈칸 = 기본 화면)", 110); Ck("영상 끄기 (소리만)", "NoVideo"); Lists(k, ("화면 번호 보기", "--list-displays"), ("영상 변환기 보기", "--list-encoders")); break;
                case 2:
                    Ck("소리 가져오기", "Audio", false, "Android 11 이상. 11 은 기기 화면이 켜져 있어야 합니다."); Cb("무엇을", "AudioSource", ("", "기기에서 나는 소리"), ("playback", "앱 소리 (Android 13+)"), ("mic", "마이크"), ("mic-unprocessed", "마이크 (가공 없이)"), ("mic-camcorder", "마이크 (영상 촬영용)"), ("mic-voice-recognition", "마이크 (음성 인식용)"), ("voice-call", "통화 소리 (막힌 기기가 많음)"));
                    Ck("기기에서도 소리 내기 (앱 소리일 때, Android 13+)", "AudioDup"); Cb("소리 형식", "AudioCodec", ("", "자동 (Opus)"), ("opus", "Opus"), ("aac", "AAC"), ("flac", "FLAC (무손실)"), ("raw", "RAW (무압축)")); Cb("음질", "AudioKbps", ("0", "기본 (128 kbps)"), ("64", "64 kbps"), ("192", "192 kbps"), ("256", "256 kbps"), ("320", "320 kbps")); Nm("소리 모아 두기", "AudioBuffer", 2000, "ms (0 = 기본 50) — 끊기면 늘리세요"); break;
                case 3:
                    Ck("PC 에서 조작하기", "Control"); Cb("키보드", "Keyboard", ("", "자동"), ("sdk", "글자 보내기 (기본)"), ("uhid", "실제 키보드처럼 (UHID, 한글 입력 추천)"), ("aoa", "실제 키보드처럼 (AOA, USB)"), ("disabled", "끄기")); Cb("마우스", "Mouse", ("", "자동 (터치)"), ("sdk", "터치"), ("uhid", "실제 마우스처럼 (UHID)"), ("aoa", "실제 마우스처럼 (AOA, USB)"), ("disabled", "끄기")); Cb("게임패드", "Gamepad", ("", "끄기"), ("uhid", "켜기 (UHID)"), ("aoa", "켜기 (AOA, USB)"));
                    Full(k, Sub("실제 마우스처럼 쓰면 커서가 창에 갇힙니다. 왼쪽 Alt 를 누르면 풀립니다.")); Ck("클립보드 함께 쓰기", "ClipboardSync"); Ck("마우스 올려놓기도 보내기", "Hover"); Ck("키를 그대로 보내기 (게임용)", "RawKeys"); if (_mo.Otg || Kit.GetBool("lab.otg", false)) Ck("OTG: 화면 없이 키보드 · 마우스만 (USB, 디버깅 필요 없음)", "Otg"); break;
                case 4:
                    Ck("항상 위에", "OnTop"); Ck("전체 화면으로", "Fullscreen"); Ck("창 테두리 없이", "Borderless"); Ck("창 비율을 자유롭게", "NoAspectLock"); Cb("화면 맞추기", "RenderFit", ("", "자동"), ("letterbox", "비율 지키기"), ("stretched", "창에 꽉 채우기"), ("unscaled", "원래 크기")); Ck("PC 화면 보호기 막기", "NoScreensaver");
                    Ck("기기 화면은 끄기", "ScreenOff"); Ck("보는 동안 잠들지 않게 (충전 중)", "StayAwake"); Ck("사용 중으로 알리기", "KeepActive", false, "충전 중이 아니어도 화면이 저절로 꺼지지 않습니다."); Ck("손가락 위치 보이기", "ShowTouches"); Ck("끝낼 때 기기 화면 끄기", "PowerOffOnClose"); Ck("시작할 때 기기 화면 켜기", "NoPowerOn", true); Nm("화면 꺼짐 시간", "ScreenOffTimeout", 3600, "초 (0 = 기기 설정 그대로)"); break;
                case 5:
                    Cb("보여 줄 것", "Source", ("display", "기기 화면"), ("new", "새 화면 (가상 화면)"), ("camera", "카메라 (Android 12+)")); Tx("새 화면 크기", "NewDisplay", "예: 1920x1080/160 (빈칸 = 기기와 같게)"); Ck("창 크기를 바꾸면 새 화면도 같이", "Flex"); Ck("데스크톱 모드 (Android 17, 일부 기기)", "VdDesktop"); Ck("새 화면에 홈 · 작업 표시줄 넣기", "NoVdDecorations", true); Ck("끝내도 앱은 기기 화면으로 옮겨 계속", "KeepContent");
                    var app = new TInput(300) { Text = _mo.StartApp }; app.Box.TextChanged += (s, e) => Set("StartApp", app.Text.Trim()); Row(k, "바로 열 앱", L.Row(app, Btn("고르기…", BtnKind.Normal, null, () => PickApp(p => { app.Text = p; })), Hint("패키지 이름")));
                    Cb("카메라", "CameraFacing", ("", "자동"), ("back", "뒤"), ("front", "앞"), ("external", "외장")); Tx("카메라 번호", "CameraId", "빈칸 = 위에서 고른 쪽", 110); Tx("카메라 크기", "CameraSize", "예: 1920x1080 (빈칸 = 비율로)"); Cb("카메라 비율", "CameraAr", ("", "자동"), ("16:9", "16:9"), ("4:3", "4:3"), ("1:1", "1:1"), ("sensor", "센서 그대로")); Nm("카메라 초당 화면 수", "CameraFps", 240, "0 = 자동"); Tx("확대", "CameraZoom", "예: 2 (빈칸 = 1배)", 110); Ck("플래시 켜기", "Torch"); Lists(k, ("카메라 목록", "--list-cameras"), ("카메라 크기 목록", "--list-camera-sizes")); break;
                case 6:
                    Ck("화면을 볼 때 함께 녹화", "Record"); Cb("파일 형식", "RecordFormat", ("mp4", "MP4"), ("mkv", "MKV (갑자기 끊겨도 안전)"), ("m4a", "M4A (소리만)"), ("opus", "Opus (소리만)"), ("flac", "FLAC (소리만)"), ("wav", "WAV (소리만)")); Nm("저절로 끝내기", "TimeLimit", 86400, "초 (0 = 직접 끝낼 때까지)"); Ck("창 없이 녹화만", "NoWindow");
                    var dir = Hint(MirrorSession.RecordDir); Row(k, "저장 위치", L.Row(Btn("바꾸기…", BtnKind.Normal, null, () => { var p = AskFolder(this, "녹화를 저장할 폴더", MirrorSession.RecordDir); if (p != null) { Kit.Set("record.dir", p); RefreshPage(); } }), Btn("열기", BtnKind.Ghost, null, () => { Directory.CreateDirectory(MirrorSession.RecordDir); Kit.Open(MirrorSession.RecordDir); }), dir)); break;
            }
            Tx("scrcpy 옵션 더하기", "Extra", "아는 옵션을 그대로 (예: --print-fps)", 380); f.Controls.Add(k); Sync();
        }
        void Lists(TCard k, params (string text, string opt)[] items) => Full(k, L.Row(items.Select(i => (Control)Btn(i.text, BtnKind.Ghost, null, () => { var d = Dev; Bg(() => MirrorSession.Ask(d, i.opt), t => TextWindow(i.text, string.Join("\n", Parse.LinesOf(t).SkipWhile(l => !l.Contains("List of") && !l.StartsWith("    "))).Trim())); })).ToArray()));
        void SavePreset() { var n = Dialogs.Input(this, "이 설정을 부를 이름", Presets.BuiltIn.Any(p => p.Name == _preset) ? "" : _preset, I18n.T("설정 저장")); if (string.IsNullOrWhiteSpace(n)) return; if (Presets.BuiltIn.Any(p => p.Name == n.Trim())) { Say("이미 있는 이름입니다. 다른 이름을 쓰세요.", true); return; } Presets.SaveOwn(n.Trim(), _mo); _preset = n.Trim(); RefreshPage(); Say("저장했습니다."); }
        void TextWindow(string title, string text)
        {
            Dialogs.Custom(this, title, "", new[] { "닫기", "복사" }, b => { var x = Mono(); x.Text = text.Replace("\n", "\r\n"); x.ReadOnly = true; x.Size = new Size(T.Dpi(740), T.Dpi(420)); b.Body.Controls.Add(Boxed(x)); b.CanClose = i => { if (i == 1) Copy(text); return true; }; }, 820);
        }
        /// <summary>글 상자에 얇은 테두리와 안쪽 여백</summary>
        static Panel Boxed(Control c, DockStyle dock = DockStyle.None) { var t = T.Cur; var o = new Panel { BackColor = t.Border, Padding = new Padding(1), Dock = dock, Size = new Size(c.Width + T.Dpi(18), c.Height + T.Dpi(14)) }; var i = new Panel { Dock = DockStyle.Fill, BackColor = c.BackColor, Padding = new Padding(T.Dpi(8), T.Dpi(6), 0, T.Dpi(6)) }; c.Dock = DockStyle.Fill; i.Controls.Add(c); o.Controls.Add(i); return o; }
        /// <summary>여러 줄 고정폭 글 상자</summary>
        static TextBox Mono() { var t = T.Cur; var b = new TextBox { Multiline = true, ScrollBars = ScrollBars.Both, WordWrap = false, BorderStyle = BorderStyle.None, BackColor = t.Input, ForeColor = t.InputText, Font = new Font("Consolas", T.Pt(9.75f)), MaxLength = 0 }; DarkScroll.ApplyBox(b); return b; }

        // ═══════════ 시작 · 끝 ═══════════
        void StartMirror(MirrorOptions o, Device dev = null)
        {
            var d = dev ?? Dev; if (d == null || _demo) return; o = (o ?? Presets.Last).Clone(); string where = o.NoWindow || o.NoVideo || o.Otg || o.Fullscreen ? "plain" : Where;
            try
            {
                if (where == "plain") { MirrorSession.Run(d, o); Say(o.NoWindow ? "녹화를 시작했습니다. '화면' 에서 끝낼 수 있습니다." : "화면을 여는 중입니다."); return; }
                o.Borderless = true; bool top = o.OnTop; o.OnTop = false; var extra = o.Extra; o.Extra = (extra + " --window-x=-32000 --window-y=-32000 --background-color=" + ColorTranslator.ToHtml(T.Cur.Window)).Trim();
                var s = MirrorSession.Run(d, o); MirrorHost.Hold(s);
                if (where == "here") { _serial = d.Serial; FillBar(); ShowPage("mirror"); } else new MirrorWin(s, top).Show();
            }
            catch (Exception ex) { Error(ex); }
        }
        void OnMirrors() => Ui(() => { if (Page == "mirror") RefreshSoon(); });
        void OnMirrorEnd(MirrorSession s) => Ui(() =>
        {
            MirrorHost.Drop(s); int code = 0; try { code = s.P.ExitCode; } catch { }
            if (code != 0 && (DateTime.Now - s.Start).TotalSeconds < 25 && !MirrorHost.ClosedByUser(s)) Dialogs.Error(this, s.Why(), I18n.T("화면을 열지 못했습니다"));
            else if (s.File != null && File.Exists(s.File)) { var f = s.File; Banner(I18n.F("녹화를 저장했습니다: {0}", Path.GetFileName(f)), ("보기", () => { Banner(null); Kit.Open(f); }, true), ("폴더 열기", () => { Banner(null); Kit.Reveal(f); }, false), ("닫기", () => Banner(null), false)); }
        });
        void Key(int code) { var d = Dev; if (d == null || _demo) return; Bg(() => Adb.Sh(d.Serial, "input keyevent " + code), null, null, true); }
        void QuickShot()
        {
            var d = Dev; if (d == null || _demo) return;
            Bg(() => SaveShot(d), f => { bool clip = Kit.GetBool("shot.clip", true); if (clip) try { using (var i = Image.FromFile(f)) Clipboard.SetImage(i); } catch { } Say(I18n.F("캡처를 저장했습니다: {0}", Path.GetFileName(f))); }, Error, true);
        }
        public static string SaveShot(Device d, string file = null) { var png = Adb.Screenshot(d.Serial); if (file == null) { Directory.CreateDirectory(MirrorSession.ShotDir); file = Path.Combine(MirrorSession.ShotDir, Transfer.Free(MirrorSession.ShotDir, Apps.SafeName(d.Name) + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".png")); } File.WriteAllBytes(file, png); return file; }
    }

    /// <summary>scrcpy 창을 품는 칸 + 옆 도구 막대</summary>
    public sealed class MirrorHost : Panel
    {
        // 품고 있는 화면들. 페이지를 떠나면 보이지 않는 창에 잠시 맡겨 두고, 돌아오면 다시 끼움
        static readonly Dictionary<MirrorSession, IntPtr> _held = new Dictionary<MirrorSession, IntPtr>(); static readonly HashSet<MirrorSession> _closing = new HashSet<MirrorSession>(); static Form _park;
        public static void Hold(MirrorSession s) { _held[s] = IntPtr.Zero; }
        public static bool Holds(MirrorSession s) => _held.ContainsKey(s) && s.Running && !MirrorWin.Has(s);
        public static void Drop(MirrorSession s) => _held.Remove(s);
        public static bool ClosedByUser(MirrorSession s) => _closing.Contains(s);
        public static void Closing(MirrorSession s) => _closing.Add(s);
        static IntPtr Park { get { if (_park == null || _park.IsDisposed) { _park = new Form { FormBorderStyle = FormBorderStyle.None, ShowInTaskbar = false, Size = new Size(10, 10) }; } return _park.Handle; } }

        readonly MirrorSession _s; readonly Panel _view; readonly Label _msg; readonly Timer _t = new Timer { Interval = 120 }; IntPtr _h; readonly bool _page;
        public event Action Gone;
        public MirrorHost(MirrorSession s, bool page)
        {
            _s = s; _page = page; var t = T.Cur; BackColor = t.Window;
            _view = new Panel { Dock = DockStyle.Fill, BackColor = t.Window }; _msg = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, ForeColor = t.SubText, BackColor = t.Window, Text = I18n.T("화면을 여는 중…") }; _view.Controls.Add(_msg);
            var bar = new FlowLayoutPanel { Dock = DockStyle.Right, Width = T.Dpi(50), FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = false, BackColor = t.Surface, Padding = new Padding(T.Dpi(5), T.Dpi(6), T.Dpi(5), T.Dpi(6)) };
            var tip = new ToolTip(); void B(string icon, string text, Action a) { var b = new IconBtn(icon) { Margin = new Padding(0, 0, 0, T.Dpi(3)) }; b.Click += (x, e) => a(); b.AccessibleName = I18n.T(text); tip.SetToolTip(b, I18n.T(text)); bar.Controls.Add(b); }
            void K(int code) { System.Threading.Tasks.Task.Run(() => { try { Adb.Shell(s.D.Serial, "input keyevent " + code); } catch { } }); } void C(string cmd) { System.Threading.Tasks.Task.Run(() => { try { Adb.Shell(s.D.Serial, cmd); } catch { } }); }
            if (s.O.Source == "display" && s.O.Control) { B("\uE72B", "뒤로", () => K(4)); B("\uE80F", "홈", () => K(3)); B("\uE7C4", "최근 앱", () => K(187)); B("\uE995", "소리 크게", () => K(24)); B("\uE993", "소리 작게", () => K(25)); B("\uE7E8", "전원", () => K(26)); B("\uEA8F", "알림창", () => C("cmd statusbar expand-notifications")); B("\uE7AD", "돌리기", () => C("r=$(settings get system user_rotation); settings put system accelerometer_rotation 0; settings put system user_rotation $(( (${r:-0} + 1) % 4 ))")); }
            if (s.O.Source != "camera") B("\uE722", "캡처", () => System.Threading.Tasks.Task.Run(() => { try { MainForm.SaveShot(s.D); BeginInvoke(new Action(() => Flash("캡처를 저장했습니다"))); } catch (Exception ex) { try { BeginInvoke(new Action(() => Flash(ex.Message))); } catch { } } }));
            B("\uE711", "끝내기", () => { _closing.Add(s); System.Threading.Tasks.Task.Run(() => s.Stop()); });
            Controls.Add(_view); Controls.Add(bar); _flash = new Label { AutoSize = true, Visible = false, BackColor = t.Surface2, ForeColor = t.Text, Padding = new Padding(T.Dpi(10), T.Dpi(6), T.Dpi(10), T.Dpi(6)) }; Controls.Add(_flash);
            _view.Resize += (x, e) => Fit(); _held.TryGetValue(s, out _h);
            _t.Tick += (x, e) => Tick(); _t.Start(); if (_h != IntPtr.Zero) { HandleCreated += (x, e) => BeginInvoke(new Action(Put)); }
        }
        readonly Label _flash; void Flash(string s) { _flash.Text = I18n.T(s); _flash.Location = new Point(T.Dpi(14), T.Dpi(14)); _flash.Visible = true; _flash.BringToFront(); var t = new Timer { Interval = 1800 }; t.Tick += (x, e) => { t.Dispose(); if (!_flash.IsDisposed) _flash.Visible = false; }; t.Start(); }
        public IntPtr Child => _h;
        void Tick()
        {
            if (!_s.Running) { _t.Stop(); _msg.Text = I18n.T("끝났습니다"); _msg.Visible = true; Gone?.Invoke(); return; }
            if (_h == IntPtr.Zero) { var w = Win.Windows(_s.P.Id); if (w.Count > 0) { _h = w[0]; _held[_s] = _s.Hwnd = _h; Put(); } }
        }
        void Put() { if (_h == IntPtr.Zero || !Win.IsWindow(_h) || IsDisposed) return; _msg.Visible = false; Win.Embed(_h, _view.Handle, _view.ClientSize.Width, _view.ClientSize.Height); Win.ShowWindow(_h, 4); if (FindForm() is Form f && f.ContainsFocus) Win.Focus(_h); }
        void Fit() { if (_h != IntPtr.Zero && Win.IsWindow(_h)) Win.MoveWindow(_h, 0, 0, _view.ClientSize.Width, _view.ClientSize.Height, true); }
        /// <summary>품은 창을 떼어 맡겨 둠. 우리 칸이 없어질 때 그 안의 창도 함께 없어지므로 그 전에 불러야 함</summary>
        public void Detach() { if (_h == IntPtr.Zero) return; if (Win.IsWindow(_h) && _s.Running) Win.SetParent(_h, Park); _h = IntPtr.Zero; _t.Stop(); }
        protected override void WndProc(ref Message m) { if (m.Msg == 0x2) Detach(); base.WndProc(ref m); if (m.Msg == 0x210 && _h != IntPtr.Zero && ((int)(m.WParam.ToInt64() & 0xFFFF)) is int w && (w == 0x201 || w == 0x204)) Win.Focus(_h); }   // 끼운 창을 누르면 키보드도 그쪽으로
        protected override void Dispose(bool d) { if (d) { Detach(); _t.Dispose(); } base.Dispose(d); }
    }

    /// <summary>글리프만 있는 네모 단추</summary>
    public sealed class IconBtn : Control
    {
        bool _over, _down; public IconBtn(string icon) { SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true); Text = icon; Size = new Size(T.Dpi(40), T.Dpi(38)); Cursor = Cursors.Hand; BackColor = Color.Transparent; }
        protected override void OnMouseEnter(EventArgs e) { _over = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _over = _down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { _down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var t = T.Cur; Theme.HQ(e.Graphics); if (_over || _down) using (var p = Theme.RoundRect(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), t.Radius)) using (var b = new SolidBrush(_down ? t.Pressed : t.Hover)) e.Graphics.FillPath(b, p);
            using (var f = new Font("Segoe MDL2 Assets", T.Pt(11.5f))) TextRenderer.DrawText(e.Graphics, Text, f, ClientRectangle, Enabled ? t.Text : t.SubText, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
    }

    /// <summary>도구 막대가 있는 따로 창</summary>
    public sealed class MirrorWin : ThemedForm
    {
        static readonly List<MirrorWin> _all = new List<MirrorWin>(); public static bool Has(MirrorSession s) => _all.Any(w => w._s == s);
        readonly MirrorSession _s; readonly MirrorHost _host;
        public MirrorWin(MirrorSession s, bool top)
        {
            _s = s; T.DpiScale = T.FormScale(this); Text = s.D.Name; TopMost = top; try { Icon = Icon.ExtractAssociatedIcon(Kit.ExePath); } catch { }
            var wa = Screen.FromPoint(Cursor.Position).WorkingArea; var (w, h) = s.D.Screen; if (s.O.Source == "new") { var m = System.Text.RegularExpressions.Regex.Match(s.O.NewDisplay, @"^(\d+)x(\d+)"); if (m.Success) { w = int.Parse(m.Groups[1].Value); h = int.Parse(m.Groups[2].Value); } } else if (s.O.Source == "camera") { w = 1600; h = 900; }
            if (w <= 0) { w = 1080; h = 2400; }
            double k = Math.Min((wa.Height * 0.86 - T.Dpi(40)) / h, (wa.Width * 0.7) / w); ClientSize = new Size((int)(w * k) + T.Dpi(50), (int)(h * k) + T.Dpi(T.Cur.TitleHeight)); StartPosition = FormStartPosition.CenterScreen; MinimumSize = new Size(T.Dpi(260), T.Dpi(420));
            _host = new MirrorHost(s, false) { Dock = DockStyle.Fill }; Controls.Add(_host); _all.Add(this);
            _host.Gone += () => { if (!IsDisposed) Close(); };
            FormClosing += (x, e) => { MirrorHost.Closing(_s); if (_s.Running) System.Threading.Tasks.Task.Run(() => _s.Stop()); }; FormClosed += (x, e) => _all.Remove(this);
        }
    }
}
