// 창 하나: 왼쪽 메뉴 · 위쪽 기기 고르는 줄 · 페이지. 페이지마다 src\Ui\*.cs
//   '기기 다루기' 페이지들은 위에서 고른 기기를 다룸. 기기가 없으면 연결 방법을 안내
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using NowKit;
using NowKit.UI;

namespace PhoneOnPc
{
    public sealed partial class MainForm : KitForm
    {
        public static string StartRequest;
        static bool _demo, _exit;
        static string _serial;
        readonly Panel _bar; readonly TCombo _pick; readonly Label _say; readonly FlowLayoutPanel _barBtns;
        readonly Timer _tick = new Timer { Interval = 500 }; int _ticks; Action _onTick, _onLeave;
        int _gen;   // 페이지를 바꿀 때마다 +1: 늦게 끝난 작업이 다른 페이지를 건드리지 않게
        static readonly string[] DevicePages = { "mirror", "files", "apps", "monitor", "log", "term", "shot", "tools", "values" };

        public MainForm() : base(1240, 820)
        {
            var wa = Screen.FromPoint(Cursor.Position).WorkingArea;
            MinimumSize = new Size(Math.Min(T.Dpi(1080), wa.Width - 40), Math.Min(T.Dpi(600), wa.Height - 40));
            Content.ControlAdded += (s, e) => DarkScroll.Apply(e.Control);
            AddPage("devices", "기기", "\uE8EA", BuildDevices);
            AddPage("connect", "무선 연결", "\uE701", BuildConnect);
            Head("고른 기기 다루기");
            AddFillPage("mirror", "화면", "\uE7F4", BuildMirror);
            AddFillPage("files", "파일", "\uE8B7", BuildFiles);
            AddFillPage("apps", "앱", "\uE71D", BuildApps);
            AddFillPage("monitor", "성능", "\uE9D9", BuildMonitor);
            AddFillPage("log", "로그", "\uE7C3", BuildLog);
            AddFillPage("term", "터미널", "\uE756", BuildTerm);
            AddFillPage("shot", "캡처 · 레이아웃", "\uE722", BuildShot);
            AddPage("tools", "도구", "\uE90F", BuildTools);
            AddFillPage("values", "설정값", "\uE8FD", BuildValues);
            Head("한꺼번에");
            AddFillPage("batch", "여러 기기", "\uE8B3", BuildBatch);
            AddFillPage("macro", "매크로", "\uE768", BuildMacro);
            ExtraSettings = BuildMore;
            AddSettingsPage();

            // 위쪽 줄: 기기 고르기 + 자주 쓰는 단추 + 한 줄 알림
            _bar = new Panel { Dock = DockStyle.Top, Height = T.Fh(50), BackColor = T.Cur.Window, Padding = new Padding(T.Dpi(28), T.Dpi(9), T.Dpi(20), T.Dpi(6)) };
            _pick = new TCombo(360) { Dock = DockStyle.Left };
            _pick.SelectedIndexChanged += (s, e) => { if (_filling) return; var l = DevList(); if (_pick.SelectedIndex >= 0 && _pick.SelectedIndex < l.Count) Select(l[_pick.SelectedIndex].Serial); };
            _barBtns = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, WrapContents = false, BackColor = Color.Transparent };
            _say = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true, ForeColor = T.Cur.SubText, BackColor = Color.Transparent, Padding = new Padding(T.Dpi(12), 0, T.Dpi(8), 0) };
            var home = Btn("휴대폰 홈", BtnKind.Ghost, "\uE80F", () => Key(3)); var shot = Btn("캡처", BtnKind.Ghost, "\uE722", () => QuickShot()); var view = Btn("화면 보기", BtnKind.Normal, "\uE7F4", () => StartMirror(null));
            _barBtns.Controls.AddRange(new Control[] { home, shot, view });
            _bar.Controls.Add(_say); _bar.Controls.Add(_barBtns); _bar.Controls.Add(_pick);
            Content.Parent.Controls.Add(_bar);
            FillBar();

            _tick.Tick += (s, e) => { _ticks++; if (!Visible || WindowState == FormWindowState.Minimized) return; _onTick?.Invoke(); if (_ticks == _sayTill) _say.Text = ""; if (_ticks % 60 == 0 && !_demo && (Page == "devices" || _bar.Visible)) Task.Run(() => { Devices.RefreshBattery(); Ui(FillBar); }); };
            _tick.Start();
            Devices.Changed += OnDevices; Devices.Arrived += OnArrived; MirrorSession.Changed += OnMirrors; MirrorSession.Ended += OnMirrorEnd;
            FormClosed += (s, e) => { Devices.Changed -= OnDevices; Devices.Arrived -= OnArrived; MirrorSession.Changed -= OnMirrors; MirrorSession.Ended -= OnMirrorEnd; _tick.Dispose(); };
            Instance.Listen(r => Ui(() => OpenRequest(r)));
            AllowDrop = true;
            DragEnter += (s, e) => { if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy; };
            DragDrop += (s, e) => { if (e.Data.GetData(DataFormats.FileDrop) is string[] f) BeginInvoke(new Action(() => Dropped(f))); };
            KeyDown += OnKeys;
            Shown += (s, e) =>
            {
                var r = StartRequest; StartRequest = null;
                if (!string.IsNullOrEmpty(r)) OpenRequest(r);
                else if (!_demo && !FirstRun.Done) BeginInvoke(new Action(OpenSetup));
            };
        }
        void Head(string text) => Nav.Items.Add(new TNav.Item { Separator = true, Text = text });

        // ═══════════ 함께 쓰는 것 ═══════════
        static MainForm Cur => Application.OpenForms.OfType<MainForm>().LastOrDefault(f => !f.IsDisposed);
        void Ui(Action a) { if (IsDisposed || !IsHandleCreated) return; try { if (InvokeRequired) BeginInvoke(a); else a(); } catch (ObjectDisposedException) { } catch (InvalidOperationException) { } }
        static TButton Btn(string text, BtnKind kind, string icon, Action a) { var b = new TButton(text, kind, icon); b.Click += (s, e) => { if (b.Enabled) a(); }; return b; }
        /// <summary>뒤에서 일하고 화면에서 마무리. 같은 페이지에 있을 때만 (any = 어디서든)</summary>
        void Bg<R>(Func<R> work, Action<R> done, Action<Exception> fail = null, bool any = false)
        {
            int g = _gen;
            Task.Run(work).ContinueWith(t => Ui(() =>
            {
                if (IsDisposed || (!any && g != _gen)) return;
                if (t.IsFaulted) { var ex = t.Exception.GetBaseException(); if (ex is OperationCanceledException) return; if (!(ex is AdbException)) Kit.Log("작업 실패: " + ex); if (fail != null) fail(ex); else Say(Msg(ex), true); }
                else if (!t.IsCanceled) done?.Invoke(t.Result);
            }));
        }
        void Bg(Action work, Action done = null, Action<Exception> fail = null, bool any = false) => Bg(() => { work(); return 0; }, _ => done?.Invoke(), fail, any);
        static string Msg(Exception ex) => ex is AdbException ? ex.Message : ex is IOException && ex.InnerException is System.Net.Sockets.SocketException || ex is EndOfStreamException ? I18n.T("기기 연결이 끊겼습니다.") : ex.Message;
        int _sayTill;
        /// <summary>위쪽 줄에 잠깐 보이는 알림. 기기 페이지가 아니면 띠로</summary>
        void Say(string text, bool bad = false)
        {
            text = I18n.T(text);
            if (!_bar.Visible) { Banner(text, ("닫기", () => Banner(null), false)); return; }
            _say.ForeColor = bad ? T.Cur.Danger : T.Cur.SubText; _say.Text = text.Replace("\n", " "); _sayTill = _ticks + (bad ? 30 : 14);
            if (bad && TextRenderer.MeasureText(text, _say.Font).Width > _say.Width - T.Dpi(20)) Dialogs.Error(this, text);
        }
        void Error(Exception ex) => Dialogs.Error(this, Msg(ex));
        /// <summary>진행 창과 함께 (취소 가능)</summary>
        bool Work(string title, Action<Action<string, long, long>, System.Threading.CancellationToken> work)
        {
            return Dialogs.Progress(this, title, (p, ct) => Task.Run(() =>
            {
                int last = 0;
                work((name, done, total) => { int now = Environment.TickCount; if (now - last < 80 && done < total) return; last = now; p(total > 0 ? (double)done / total : -1, (name.Length > 46 ? name.Substring(0, 45) + "…" : name) + (total > 0 ? "\n" + Kit.Size(done) + " / " + Kit.Size(total) : "")); }, ct);
            }));
        }
        static string AskFolder(IWin32Window o, string text, string start) { using (var d = new FolderBrowserDialog { Description = I18n.T(text), SelectedPath = start ?? "" }) return d.ShowDialog(o) == DialogResult.OK ? d.SelectedPath : null; }
        static void Copy(string s) { try { if (!string.IsNullOrEmpty(s)) Clipboard.SetText(s); } catch (System.Runtime.InteropServices.ExternalException) { } }

        // ═══════════ 기기 고르기 ═══════════
        static List<Device> DevList() => Devices.All.OrderBy(d => d.Ready ? 0 : 1).ToList();
        /// <summary>지금 다루는 기기 (없으면 null)</summary>
        static Device Dev => Devices.All.FirstOrDefault(d => d.Serial == _serial && d.Ready) ?? Devices.All.FirstOrDefault(d => d.Ready);
        static string S => Dev?.Serial;
        void Select(string serial) { if (_serial == serial) return; _serial = serial; FillBar(); if (DevicePages.Contains(Page)) RefreshPage(); }
        bool _filling; string _shownDev;
        void FillBar()
        {
            _filling = true; var l = DevList(); var cur = Dev;
            _pick.SetItems(l.Count == 0 ? new object[] { I18n.T("연결된 기기 없음") } : l.Select(d => (object)d.Brief).ToArray(), Math.Max(0, l.FindIndex(d => d.Serial == cur?.Serial)));
            _pick.Enabled = l.Count > 0; foreach (Control c in _barBtns.Controls) c.Enabled = cur != null;
            _filling = false;
        }
        void OnDevices() => Ui(() =>
        {
            FillBar(); var id = Dev?.Serial + "/" + (Dev?.Loaded ?? false);
            if (Page == "devices" || Page == "batch") RefreshSoon();
            else if (id != _shownDev && DevicePages.Contains(Page) && (Dev?.Loaded ?? true) && Dev?.Serial != _shownDev?.Split('/')[0]) RefreshPage();
            _shownDev = id;
        });
        void OnArrived(Device d) => Ui(() => { if (_demo) return; if (!d.Emulator) Wireless.Remember(d); if (Page != "devices") Say(I18n.F("{0} 연결됨", d.Name)); });

        protected override void OnLeavePage(string key) { _gen++; _onTick = null; var l = _onLeave; _onLeave = null; try { l?.Invoke(); } catch (Exception ex) { Kit.Log("페이지 닫기: " + ex.Message); } if (_bar != null) _bar.Visible = false; }
        /// <summary>기기 페이지 첫머리: 기기가 없으면 안내를 넣고 false</summary>
        bool NeedDevice(FlowLayoutPanel f, string title, string desc)
        {
            _bar.Visible = true; _shownDev = Dev?.Serial + "/" + (Dev?.Loaded ?? false);
            Header(f, title, desc); if (Dev != null) return true;
            f.Controls.Add(NoDevice()); return false;
        }
        TCard NoDevice()
        {
            var w = Devices.All.FirstOrDefault(d => !d.Ready); var c = new TCard(w != null ? I18n.T("기기가 아직 준비되지 않았습니다") : I18n.T("연결된 기기가 없습니다"));
            Full(c, L.Text(w != null ? Explain.State(w.State).help : Devices.Error ?? "휴대폰의 USB 디버깅을 켜고 케이블을 꽂거나, 같은 Wi-Fi 에서 무선으로 연결하세요.", false, 760));
            Full(c, L.Row(Btn("무선으로 연결", BtnKind.Primary, "\uE701", () => ShowPage("connect")), Btn("디버깅 켜는 방법", BtnKind.Normal, "\uE897", () => HelpDebug(null))));
            return c;
        }
        /// <summary>채움 페이지에서 기기가 없을 때</summary>
        Control EmptyFill(string title) { _bar.Visible = true; return CardHost(f => { Header(f, title); f.Controls.Add(NoDevice()); }); }

        // ═══════════ 실행 요청 · 끌어다 놓기 · 단축키 ═══════════
        /// <summary>"page:이름" · "install:파일" · "exit"(예시 화면)</summary>
        void OpenRequest(string r)
        {
            if (r == "exit" && _demo) { _exit = true; Close(); return; }
            if (!_demo) { Show(); if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal; Activate(); }
            if (r.StartsWith("page:")) ShowPage(r.Substring(5)); else if (r.StartsWith("install:")) Dropped(new[] { r.Substring(8) });
            else if (r.StartsWith("do:") && _demo) DemoDo(r.Substring(3));
        }
        void Dropped(string[] files)
        {
            if (Dev == null) { Say("먼저 기기를 연결하세요.", true); return; }
            if (files.All(Apps.IsPackage)) { InstallFiles(files); return; }
            if (Page == "files" && _dir != null) { PushHere(files); return; }
            int r = Dialogs.Choose(this, I18n.F("파일 {0}개를 {1} 의 Download 폴더에 넣을까요?", files.Length, Dev.Name), "넣기", "취소"); if (r != 0) return;
            PushTo(files, "/sdcard/Download");
        }
        void OnKeys(object s, KeyEventArgs e)
        {
            if (ActiveControl is TermView) return;
            var keys = new[] { "devices", "connect", "mirror", "files", "apps", "monitor", "log", "term", "shot" };
            if (e.Control && e.KeyCode >= Keys.D1 && e.KeyCode <= Keys.D9) { ShowPage(keys[e.KeyCode - Keys.D1]); e.Handled = true; }
            else if (e.KeyCode == Keys.F5) { RefreshPage(); e.Handled = true; }
        }
        void OpenSetup() { FirstRun.Run(this, Setup.Steps); if (!IsDisposed) RefreshPage(); }

        // ═══════════ 닫기 · 업데이트 ═══════════
        public override string UpdateBlock => !_demo && MirrorSession.All.Any(m => m.O.Record) ? "화면을 녹화하는 중입니다. 녹화를 끝내면 업데이트할 수 있습니다." : null;
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!Rebuilding && !_demo && !_exit && e.CloseReason == CloseReason.UserClosing && MirrorSession.All.Any(m => m.O.Record) && !Dialogs.Confirm(this, "녹화를 끝내고 닫을까요? 지금까지 찍은 것은 저장됩니다.", "끝내고 닫기", "계속 녹화")) { e.Cancel = true; return; }
            if (!Rebuilding) { foreach (var t in _terms) t.Dispose(); _terms.Clear(); MirrorSession.StopAll(); }
            base.OnFormClosing(e);
        }
    }
}
