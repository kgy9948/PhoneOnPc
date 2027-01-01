// 기기 목록 · 무선 연결 · 디버깅 켜는 방법
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using NowKit;
using NowKit.UI;

namespace PhoneOnPc
{
    public sealed partial class MainForm
    {
        // ═══════════ 기기 ═══════════
        void BuildDevices(FlowLayoutPanel f)
        {
            var all = Devices.All.OrderBy(d => d.Ready ? 0 : 1).ThenBy(d => d.Name).ToList(); int ready = all.Count(d => d.Ready);
            Header(f, "기기", Devices.Error ?? (all.Count == 0 ? "연결된 기기가 없습니다." : ready == all.Count ? I18n.F("기기 {0}대를 쓸 수 있습니다.", ready) : I18n.F("기기 {0}대 가운데 {1}대를 쓸 수 있습니다.", all.Count, ready)));
            if (Devices.Mismatch) f.Controls.Add(MismatchCard());
            foreach (var d in all) f.Controls.Add(DeviceCard(d, all));
            if (all.Count == 0)
            {
                var c = new TCard("시작하기", "둘 중 편한 방법으로 연결하세요");
                Full(c, L.Text("케이블: 휴대폰에서 USB 디버깅을 켜고 케이블로 연결한 뒤, 휴대폰 화면에 뜨는 창에서 '허용' 을 누르세요.", false, 860));
                Full(c, L.Text("무선: Android 11 이상이면 케이블 없이 QR 코드로 연결할 수 있습니다. PC 와 휴대폰이 같은 Wi-Fi 에 있어야 합니다.", false, 860));
                Full(c, L.Row(Btn("무선으로 연결", BtnKind.Primary, "\uE701", () => ShowPage("connect")), Btn("디버깅 켜는 방법", BtnKind.Normal, "\uE897", () => HelpDebug(null))));
                f.Controls.Add(c);
            }
            else f.Controls.Add(L.Row(Btn("다른 기기 연결", BtnKind.Normal, "\uE710", () => ShowPage("connect")), Btn("디버깅 켜는 방법", BtnKind.Ghost, "\uE897", () => HelpDebug(null)), Btn("응답 없는 기기 다시 연결", BtnKind.Ghost, "\uE72C", () => Bg(() => Adb.HostText("host:reconnect-offline"), _ => Say("다시 연결하고 있습니다.")))));
        }

        TCard MismatchCard()
        {
            var c = new TCard("다른 버전의 ADB 가 켜져 있습니다");
            Full(c, L.Text(I18n.F("다른 프로그램이 켠 ADB 서버(버전 {0})가 돌고 있습니다. 기기 관리는 그대로 할 수 있지만, 화면 보기를 쓰려면 PhoneOnPc 의 서버({1})로 바꿔야 합니다. 바꾸는 순간 그 프로그램의 기기 연결이 한 번 끊깁니다.", Devices.Version, Adb.Compatible), false, 860));
            Full(c, L.Row(Btn("PhoneOnPc 의 서버로 바꾸기", BtnKind.Primary, null, SwapServer))); return c;
        }
        void SwapServer()
        {
            if (!Dialogs.Confirm(this, "ADB 서버를 껐다가 새로 켤까요?\n\n지금 ADB 를 쓰고 있는 다른 프로그램(Android Studio 등)의 기기 연결이 한 번 끊깁니다.", "다시 켜기", "취소")) return;
            Bg(() => { Adb.KillServer(); Adb.EnsureServer(); }, () => Say("ADB 서버를 다시 켰습니다."), Error, true);
        }

        TCard DeviceCard(Device d, List<Device> all)
        {
            var (label, help) = Explain.State(d.State);
            var sub = string.Join("  ·  ", new[] { d.Maker.Length > 0 && !d.ModelName.StartsWith(d.Maker, StringComparison.OrdinalIgnoreCase) ? char.ToUpper(d.Maker[0]) + d.Maker.Substring(1) : "", d.Nick.Length > 0 ? d.ModelName : "", d.Android.Length > 0 ? "Android " + d.Android : "", I18n.T(d.Link) + (d.Wireless && d.Ip != null ? " " + d.Ip : ""), d.Ready ? "" : I18n.T(label) }.Where(x => x.Length > 0));
            var c = new TCard(I18n.En ? d.Name : d.Name, sub); var self = d;
            if (!d.Ready)
            {
                Full(c, L.Text(I18n.T(help.Length > 0 ? help : label), false, 900));
                var b = new List<Control> { Btn("다시 연결", BtnKind.Primary, "\uE72C", () => Bg(() => Adb.Reconnect(self.Serial), () => Say("다시 연결하고 있습니다."))) };
                if (d.Wireless) b.Add(Btn("연결 끊기", BtnKind.Normal, null, () => Bg(() => Wireless.Disconnect(self)))); if (d.State == "bootloader") b.Add(Btn("일반 화면으로 다시 시작", BtnKind.Normal, null, () => Bg(() => Adb.Reboot(self.Serial))));
                b.Add(Btn("디버깅 켜는 방법", BtnKind.Ghost, "\uE897", () => HelpDebug(self))); Full(c, L.Row(b.ToArray())); return c;
            }
            if (!d.Loaded) { Full(c, Sub("기기 정보를 읽는 중…")); return c; }
            var tw = all.FirstOrDefault(x => x != d && x.Ready && x.Id == d.Id);
            var facts = new List<string>();
            if (d.Battery.Level >= 0) facts.Add(I18n.T("배터리") + " " + d.Battery.Level + "%" + (d.Battery.Charging ? " (" + I18n.T("충전 중") + ")" : "") + (d.Battery.Temp > 0 ? " " + d.Battery.Temp.ToString("0.#") + "°C" : ""));
            if (d.Storage.total > 0) facts.Add(I18n.F("저장 공간 {0} 남음", Kit.Size(d.Storage.total - d.Storage.used))); if (d.Ram > 0) facts.Add("RAM " + Kit.Size(d.Ram)); if (d.Screen.w > 0) facts.Add(d.Screen.w + "×" + d.Screen.h);
            Full(c, L.Text(string.Join("   ·   ", facts), false, 900));
            if (tw != null) Full(c, Sub(I18n.F("같은 기기가 {0} 로도 연결되어 있습니다.", I18n.T(tw.Link))));
            void Go(string page) { _serial = self.Serial; FillBar(); ShowPage(page); }
            var row = new List<Control> { Btn("화면 보기", BtnKind.Primary, "\uE7F4", () => { _serial = self.Serial; FillBar(); StartMirror(null); }), Btn("파일", BtnKind.Normal, "\uE8B7", () => Go("files")), Btn("앱", BtnKind.Normal, "\uE71D", () => Go("apps")) };
            if (!d.Wireless && !d.Emulator && tw == null) row.Add(Btn("무선으로 바꾸기", BtnKind.Normal, "\uE701", () => ToWireless(self)));
            if (d.Wireless) row.Add(Btn("연결 끊기", BtnKind.Normal, "\uE711", () => Bg(() => Wireless.Disconnect(self))));
            var items = new List<(string, Action)> { ("이름 바꾸기…", () => Rename(self)), ("기기 정보", () => { _serial = self.Serial; FillBar(); ShowPage("tools"); }), ("일련번호 복사", () => { Copy(self.Serial); Say("복사했습니다."); }) };
            if (d.Serial.EndsWith(":5555")) items.Add(("무선 받기 끄기 (USB 로만)…", () => CloseTcp(self))); items.Add((null, null)); items.Add(("다시 시작…", () => RebootMenu(self, ""))); items.Add(("끄기…", () => PowerOff(self)));
            TButton more = null; more = Btn("더보기", BtnKind.Ghost, "\uE712", () => Menu(more, items.ToArray())); row.Add(more);
            Full(c, L.Row(row.ToArray())); return c;
        }
        /// <summary>단추 아래에 메뉴 열기 (글이 null 이면 구분선)</summary>
        static void Menu(Control at, params (string text, Action act)[] items) => Menu(at, new Point(0, at.Height), items);
        static void Menu(Control at, Point p, params (string text, Action act)[] items)
        {
            var m = MakeMenu(items); m.Show(at, p);
        }
        static ContextMenuStrip MakeMenu(params (string text, Action act)[] items)
        {
            var m = new ContextMenuStrip { Renderer = new TMenuRenderer(), Font = T.Cur.Font, ShowImageMargin = false };
            foreach (var (text, act) in items) if (text == null) m.Items.Add(new ToolStripSeparator()); else { var a = act; var it = new ToolStripMenuItem(I18n.T(text)) { Enabled = a != null, Padding = new Padding(T.Dpi(4), T.Dpi(3), T.Dpi(4), T.Dpi(3)) }; if (a != null) it.Click += (s, e) => a(); m.Items.Add(it); }
            m.Closed += (s, e) => { var t = new System.Windows.Forms.Timer { Interval = 500 }; t.Tick += (x, y) => { t.Dispose(); m.Dispose(); }; t.Start(); }; return m;
        }
        void Rename(Device d) { var n = Dialogs.Input(this, "이 기기를 부를 이름 (비우면 모델 이름)", d.Nick, I18n.T("이름 바꾸기")); if (n == null) return; Kit.Set("nick." + d.Id, n.Trim().Length > 0 ? n.Trim() : null); FillBar(); RefreshPage(); }

        void ToWireless(Device d)
        {
            if (!Dialogs.Confirm(this, I18n.F("{0} 을(를) 무선으로 바꿀까요?", d.Name) + "\n\n" + I18n.T("기기의 ADB 가 다시 켜지면서 5555 번 포트로 무선 연결을 받습니다. 연결되면 케이블을 뽑아도 됩니다. 기기를 다시 시작하면 원래대로(USB 만) 돌아갑니다.\n\n같은 Wi-Fi 의 다른 사람이 연결을 시도하면 기기 화면에 허용 창이 뜹니다. 모르는 요청은 거절하세요. 이 방식은 암호화되지 않으니 집처럼 믿을 수 있는 Wi-Fi 에서만 쓰고, 다 쓰면 '더보기 › 무선 받기 끄기' 로 닫으세요. Android 11 이상이면 '무선 연결' 의 QR 방식이 더 안전합니다."), "바꾸기", "취소")) return;
            string addr = null; if (Dialogs.Progress(this, "무선으로 바꾸기", (p, ct) => Task.Run(() => { addr = Wireless.FromUsb(d, 5555, s => p(-1, s)); }), false) && addr != null) Dialogs.Info(this, I18n.F("{0} 로 연결했습니다. 이제 케이블을 뽑아도 됩니다.", addr));
        }

        void CloseTcp(Device d)
        {
            if (!Dialogs.Confirm(this, I18n.F("{0} 의 무선 받기를 끌까요?", d.Name) + "\n\n" + I18n.T("기기가 5555 번 포트를 닫고, 다음부터는 USB 케이블로만 연결합니다. 지금 연결은 끊깁니다."), "끄기", "취소")) return;
            Bg(() => Wireless.CloseTcp(d), () => Say("무선 받기를 껐습니다."), Error, true);
        }

        // ═══════════ 다시 시작 ═══════════
        void RebootMenu(Device d, string mode)
        {
            string what = mode == "" ? "다시 시작" : mode == "recovery" ? "복구 모드로 다시 시작" : mode == "bootloader" ? "부트로더로 다시 시작" : mode == "sideload" ? "사이드로드로 다시 시작" : "FastbootD 로 다시 시작";
            string note = mode == "" ? "열려 있는 앱이 닫히고 저장하지 않은 내용은 사라집니다." : "일반 화면이 아니라 관리용 화면으로 켜집니다. 돌아오려면 기기에서 '다시 시작(Reboot)' 을 고르세요. 여기서 메뉴를 잘못 고르면 데이터가 지워질 수 있습니다.";
            if (!Dialogs.Confirm(this, I18n.F("{0}: {1}", d.Name, I18n.T(what)) + "\n\n" + I18n.T(note), what, "취소", mode != "")) return;
            Bg(() => Adb.Reboot(d.Serial, mode), () => Say("다시 시작하라고 보냈습니다."), Error, true);
        }
        void PowerOff(Device d) { if (!Dialogs.Confirm(this, I18n.F("{0} 을(를) 끌까요?", d.Name) + "\n\n" + I18n.T("끄면 PC 에서 다시 켤 수 없습니다. 기기의 전원 단추를 눌러야 합니다."), "끄기", "취소", true)) return; Bg(() => Adb.Shell(d.Serial, "reboot -p"), _ => Say("끄라고 보냈습니다."), Error, true); }

        // ═══════════ 무선 연결 ═══════════
        void BuildConnect(FlowLayoutPanel f)
        {
            Header(f, "무선 연결", "PC 와 기기가 같은 Wi-Fi 에 있어야 합니다. 처음 한 번만 짝지으면 다음부터는 저절로 연결됩니다.");
            var cts = new CancellationTokenSource(); _onLeave = () => { cts.Cancel(); };

            // ① QR
            var q = new TCard("QR 코드로 연결", "Android 11 이상 · 가장 쉬운 방법"); var qr = new Wireless.Qr();
            var pic = new QrBox(_demo ? "WIFI:T:ADB;S:phoneonpc-example;P:example;;" : qr.Text) { Size = new Size(T.Dpi(190), T.Dpi(190)) };
            var st = L.Text(_demo ? "기기에서 QR 코드를 읽기를 기다리는 중" : "준비 중…", false, 560); st.Font = T.Cur.Bold;
            var steps = L.Text("1.  휴대폰 설정 › 개발자 옵션 › '무선 디버깅' 을 켜고, 그 글자를 눌러 들어가기\n2.  'QR 코드로 기기 페어링' 누르기\n3.  왼쪽 QR 코드를 비추기", false, 560);
            Full(q, L.Row(pic, new Panel { Width = T.Dpi(18), Height = 1, BackColor = Color.Transparent }, L.Stack(steps, st, Btn("개발자 옵션이 안 보여요", BtnKind.Ghost, "\uE897", () => HelpDebug(null))))); f.Controls.Add(q);
            if (!_demo) RunQr(qr, pic, st, cts.Token);

            // ② 코드
            var c = new TCard("6자리 코드로 연결", "카메라가 없거나 QR 이 안 될 때 (Android 11 이상)");
            Full(c, L.Text("휴대폰의 '무선 디버깅' 화면에서 '페어링 코드로 기기 페어링' 을 누르면 나오는 주소와 코드를 넣으세요. 그 창을 닫지 마세요.", true, 860));
            var pa = new TInput(250); var pc = new TInput(120); pc.Box.MaxLength = 6; var pb = Btn("짝짓기", BtnKind.Primary, "\uE8D7", null_);
            Row(c, "IP 주소 및 포트", L.Row(pa, Hint("192.168.0.10:37123"))); Row(c, "페어링 코드", L.Row(pc, pb));
            void Pair()
            {
                var addr = Parse.Address(pa.Text, 0); var code = pc.Text.Replace(" ", ""); if (addr == null || addr.EndsWith(":0")) { Say("휴대폰에 보이는 'IP 주소 및 포트' 를 그대로 넣으세요. 예: 192.168.0.10:37123", true); return; }
                if (code.Length != 6 || !code.All(char.IsDigit)) { Say("페어링 코드는 숫자 6자리입니다.", true); return; }
                pb.Enabled = false; Bg(() => { Adb.Pair(addr, code); return Wireless.AfterPair(addr.Substring(0, addr.LastIndexOf(':')), cts.Token); }, s => { pb.Enabled = true; Say("연결했습니다."); ShowPage("devices"); }, ex => { pb.Enabled = true; Error(ex); });
            }
            pb.Click += (s, e) => Pair(); pc.Box.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Pair(); } }; f.Controls.Add(c);

            // ③ 주소
            var a = new TCard("주소로 연결", "이미 무선으로 바꾼 기기 · Android TV · 짝지은 기기");
            var ai = new TInput(250); var ab = Btn("연결", BtnKind.Primary, "\uE8AB", null_);
            void Go(string addr) { ab.Enabled = false; Bg(() => Adb.Connect(addr), _ => { ab.Enabled = true; Say("연결했습니다."); ShowPage("devices"); }, ex => { ab.Enabled = true; Error(ex); }); }
            void Try() { var x = Parse.Address(ai.Text); if (x == null) { Say("주소를 확인하세요. 예: 192.168.0.10 또는 192.168.0.10:5555", true); return; } Go(x); }
            ab.Click += (s, e) => Try(); ai.Box.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Try(); } };
            Row(a, "주소", L.Row(ai, ab, Hint("포트를 빼면 5555")));
            foreach (var k in _demo ? DemoKnown() : Wireless.Saved().Take(8).ToList())
            {
                var kk = k; bool on = Devices.All.Any(d => d.Id == k.Id && d.Ready); var addr = k.Addr.EndsWith(":0") ? k.Addr.Substring(0, k.Addr.Length - 2) : k.Addr;
                var go = Btn(on ? "연결됨" : "연결", BtnKind.Normal, null, () => { if (kk.Addr.EndsWith(":0")) Bg(() => { var m = Wireless.Near().FirstOrDefault(x => x.Tls && x.Serial == kk.Id) ?? throw new AdbException(I18n.T("기기가 보이지 않습니다. 기기의 무선 디버깅이 켜져 있는지 확인하세요."), ""); return Adb.Connect(m.Addr); }, _ => { Say("연결했습니다."); ShowPage("devices"); }, Error); else Go(kk.Addr); }); go.Enabled = !on;
                Row(a, k.Name, L.Row(go, Btn("잊기", BtnKind.Ghost, null, () => { Wireless.Forget(kk); RefreshPage(); }), Hint(addr)));
            }
            var auto = new TCheck("기억한 기기가 보이면 저절로 다시 연결") { Checked = Wireless.Auto }; auto.CheckedChanged += (s, e) => Wireless.Auto = auto.Checked; Full(a, auto); f.Controls.Add(a);

            // ④ USB → 무선 · ⑤ 주변
            var near = new TCard("주변에서 찾은 기기"); var list = L.Stack(Sub("찾는 중…")); Full(near, list); f.Controls.Add(near);
            string sig = null; bool busy = false;
            void Fill(List<MdnsService> m)
            {
                var usb = Devices.All.Where(d => d.Ready && !d.Wireless && !d.Emulator).ToList(); var n = string.Join("|", m.Select(x => x.Name + x.Type + x.Addr)) + "#" + string.Join("|", usb.Select(u => u.Serial)) + string.Join("|", Devices.All.Select(d => d.Serial + d.State)); if (n == sig) return; sig = n;
                list.SuspendLayout(); foreach (Control x in list.Controls.Cast<Control>().ToList()) x.Dispose(); list.Controls.Clear();
                foreach (var u in usb) { var d = u; list.Controls.Add(L.Row(Btn("무선으로 바꾸기", BtnKind.Normal, "\uE701", () => ToWireless(d)), Txt(d.Name + "  ·  USB"))); }
                foreach (var x in m)
                {
                    var s = x; var known = Devices.All.FirstOrDefault(d => d.Id == s.Serial || d.Serial == s.Addr); if (s.Pairing) { list.Controls.Add(L.Row(Btn("코드 넣기", BtnKind.Normal, null, () => { pa.Text = s.Addr; pc.Box.Focus(); }), Txt(s.Addr + "  ·  " + I18n.T("짝짓기를 기다리는 기기")))); continue; }
                    var b = Btn(known != null && known.Ready ? "연결됨" : "연결", BtnKind.Normal, null, () => Bg(() => Adb.Connect(s.Addr), _ => { Say("연결했습니다."); ShowPage("devices"); }, Error)); b.Enabled = known == null || !known.Ready; list.Controls.Add(L.Row(b, Txt((known?.Name ?? s.Serial) + "  ·  " + s.Addr)));
                }
                if (list.Controls.Count == 0) list.Controls.Add(Sub("무선 디버깅을 켠 기기가 보이지 않습니다. 기기가 같은 Wi-Fi 에 있는지, VPN 이 켜져 있지 않은지 확인하세요.")); list.ResumeLayout(true);
            }
            if (_demo) Fill(DemoNear());
            else _onTick = () => { if (busy || _ticks % 4 != 0) return; busy = true; Bg(Wireless.Near, m => { busy = false; Fill(m); }, _ => busy = false); };
        }
        static void null_() { }
        static Label Hint(string s) { var l = Sub(s); l.ForeColor = T.Cur.SubText; return l; }
        static Label Txt(string s) => L.Text(s, false, 700);
        void RunQr(Wireless.Qr qr, QrBox pic, Label st, CancellationToken ct)
        {
            Task.Run(() => Wireless.RunQr(qr, s => Ui(() => { if (!st.IsDisposed) st.Text = I18n.T(s); }), ct)).ContinueWith(t => Ui(() =>
            {
                if (ct.IsCancellationRequested || st.IsDisposed) return;
                if (t.IsFaulted) { var ex = t.Exception.GetBaseException(); if (ex is OperationCanceledException) return; st.ForeColor = T.Cur.Danger; st.Text = Msg(ex); var n = new Wireless.Qr(); pic.Set(n.Text); var w = new System.Windows.Forms.Timer { Interval = 6000 }; w.Tick += (s, e) => { w.Dispose(); if (ct.IsCancellationRequested || st.IsDisposed) return; st.ForeColor = T.Cur.Text; RunQr(n, pic, st, ct); }; w.Start(); return; }
                Say("연결했습니다."); ShowPage("devices");
            }));
        }

        // ═══════════ 디버깅 켜는 방법 ═══════════
        void HelpDebug(Device d)
        {
            var m = Explain.MakerOf(d?.Maker); if (d == null) m = Explain.Makers.FirstOrDefault(x => x.Key == Kit.Get("help.maker", "samsung")) ?? Explain.Makers[0];
            TCombo pick = null; Label steps = null, note = null;
            Dialogs.Custom(this, "디버깅 켜는 방법", "제조사마다 메뉴 이름이 조금씩 다릅니다.", new[] { "닫기" }, b =>
            {
                pick = new TCombo(300, Explain.Makers.Select(x => (object)I18n.T(x.Name)).ToArray()) { SelectedIndex = Array.IndexOf(Explain.Makers, m), Margin = new Padding(0, 0, 0, T.Dpi(10)) };
                steps = L.Text("", false, 560); steps.Margin = new Padding(0, 0, 0, T.Dpi(10)); note = L.Text("", true, 560);
                void Show() { var x = Explain.Makers[pick.SelectedIndex]; steps.Text = string.Join("\n", x.Steps.Select((t, i) => (i + 1) + ".  " + I18n.T(t))) + "\n" + (x.Steps.Length + 1) + ".  " + I18n.T("케이블을 꽂고 화면의 'USB 디버깅을 허용할까요?' 에서 허용 누르기"); note.Text = x.Note != null ? I18n.T(x.Note) : ""; }
                pick.SelectedIndexChanged += (s, e) => { Kit.Set("help.maker", Explain.Makers[pick.SelectedIndex].Key); Show(); b.FitHeight(); }; Show();
                b.Body.Controls.Add(pick); b.Body.Controls.Add(steps); b.Body.Controls.Add(note);
                b.Body.Controls.Add(L.Text("케이블을 꽂아도 PC 가 못 알아보면: 충전 전용 케이블이 아닌지 보고, 다른 USB 포트에 꽂고, 휴대폰의 USB 설정을 '파일 전송' 으로 바꿔 보세요. 그래도 안 되면 제조사의 USB 드라이버를 설치하세요.", true, 560));
            }, 640);
        }
    }

    /// <summary>QR 코드 그림 (늘 흰 바탕: 어두운 테마에서도 읽히게)</summary>
    sealed class QrBox : Control
    {
        bool[,] _m; public QrBox(string text) { SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true); Set(text); }
        public void Set(string text)
        {
            using (var g = new QRCoder.QRCodeGenerator()) using (var d = g.CreateQrCode(text, QRCoder.QRCodeGenerator.ECCLevel.M)) { int n = d.ModuleMatrix.Count; _m = new bool[n, n]; for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) _m[x, y] = d.ModuleMatrix[y][x]; }
            Invalidate();
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(T.BackOf(Parent)); Theme.HQ(g); using (var p = Theme.RoundRect(new RectangleF(0, 0, Width - 1, Height - 1), T.Dpi(8))) g.FillPath(Brushes.White, p);
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.None; int n = _m.GetLength(0), s = Math.Max(1, (Math.Min(Width, Height) - T.Dpi(8)) / n), o = (Width - s * n) / 2;   // 여백 4칸은 표에 들어 있음
            for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) if (_m[x, y]) g.FillRectangle(Brushes.Black, o + x * s, o + y * s, s, s);
        }
    }
}
