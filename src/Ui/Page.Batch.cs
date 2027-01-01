// 여러 기기에 한꺼번에 · 매크로
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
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
        static readonly HashSet<string> _checked = new HashSet<string>(); TextBox _out; CancellationTokenSource _job;
        Control BuildBatch()
        {
            var t = T.Cur; var root = new Panel { BackColor = t.Window, Padding = new Padding(T.Dpi(28), T.Dpi(16), T.Dpi(20), T.Dpi(14)) }; var devs = Devices.All.Where(d => d.Ready).ToList(); if (_checked.Count == 0) foreach (var d in devs) _checked.Add(d.Serial);
            var list = new TList { Dock = DockStyle.Fill, Checkable = true }; list.Col("기기", 260).Col("연결 방법", 90).Col("Android", 90).Col("배터리", 80, 1).Col("일련번호", 200); list.SetRowHeight(30); list.SetRows(devs.Select(d => new TRow(d, d.Name, I18n.T(d.Link), d.Android, d.Battery.Level + "%", d.Serial) { Checked = _checked.Contains(d.Serial) })); list.CheckedChanged += () => { _checked.Clear(); foreach (var r in list.CheckedRows) _checked.Add(((Device)r.Tag).Serial); };
            List<Device> Pick() { var l = list.CheckedRows.Select(r => (Device)r.Tag).Where(d => d.Ready).ToList(); if (l.Count == 0) Say("기기를 하나 이상 고르세요.", true); return l; }
            var act = new FlowLayoutPanel { Dock = DockStyle.Top, Height = T.Fh(42), WrapContents = false, BackColor = Color.Transparent }; act.Controls.AddRange(new Control[] {
                Btn("앱 설치…", BtnKind.Primary, "\uE710", () => { var l = Pick(); if (l.Count == 0) return; using (var d = new OpenFileDialog { Multiselect = true, Filter = I18n.T("Android 앱") + "|*.apk;*.xapk;*.apkm;*.apks" }) if (d.ShowDialog(this) == DialogResult.OK) InstallFiles(d.FileNames, l); }),
                Btn("파일 보내기…", BtnKind.Normal, "\uE898", () => { var l = Pick(); if (l.Count == 0) return; using (var d = new OpenFileDialog { Multiselect = true }) if (d.ShowDialog(this) == DialogResult.OK) { var f = d.FileNames; Many(l, x => { var r = Transfer.Push(x.Serial, f, "/sdcard/Download", null, _job.Token); return r.Errors.Count > 0 ? string.Join("\n", r.Errors) : I18n.F("Download 폴더에 {0}개를 넣었습니다.", r.Files); }); } }),
                Btn("화면 보기", BtnKind.Normal, "\uE7F4", () => { foreach (var d in Pick()) StartMirror(null, d); }), Btn("캡처", BtnKind.Normal, "\uE722", () => { var l = Pick(); if (l.Count > 0) Many(l, d => SaveShot(d)); }), Btn("다시 시작…", BtnKind.Normal, "\uE777", () => { var l = Pick(); if (l.Count > 0 && Dialogs.Confirm(this, I18n.F("기기 {0}대를 다시 시작할까요?", l.Count) + "\n\n" + string.Join("\n", l.Select(d => "•  " + d.Name)), "다시 시작", "취소", true)) Many(l, d => { Adb.Reboot(d.Serial); return I18n.T("다시 시작하라고 보냈습니다."); }); }) });
            var bottom = new Panel { Dock = DockStyle.Bottom, Height = T.Dpi(310), BackColor = t.Window }; var line = new Panel { Dock = DockStyle.Top, Height = T.Fh(44), BackColor = Color.Transparent, Padding = new Padding(0, T.Dpi(8), 0, 0) }; var cmd = new TInput(400) { Dock = DockStyle.Fill }; Cue(cmd, "모든 기기에서 실행할 셸 명령 (예: getprop ro.product.model)"); void Run() { var c = cmd.Text.Trim(); var l = c.Length == 0 ? new List<Device>() : Pick(); if (l.Count > 0) Many(l, d => { var r = Adb.Shell(d.Serial, c, 600000, null, _job.Token); return r.All + (r.Ok ? "" : "\n(" + I18n.F("끝난 값 {0}", r.Code) + ")"); }); }
            cmd.Box.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Run(); } }; var rb = L.Row(Btn("실행", BtnKind.Normal, "\uE768", Run), Btn("멈추기", BtnKind.Ghost, null, () => _job?.Cancel())); rb.Dock = DockStyle.Right; rb.Padding = new Padding(T.Dpi(8), 0, 0, 0); line.Controls.Add(cmd); line.Controls.Add(rb);
            _out = Mono(); _out.ReadOnly = true; _out.WordWrap = true; _out.ScrollBars = ScrollBars.Vertical; bottom.Controls.Add(Boxed(_out, DockStyle.Fill)); bottom.Controls.Add(line); var body = new Panel { Dock = DockStyle.Fill, BackColor = t.Surface, Padding = new Padding(1) }; body.Controls.Add(list);
            root.Controls.Add(body); root.Controls.Add(bottom); root.Controls.Add(act); if (devs.Count == 0) _out.Text = I18n.T("연결된 기기가 없습니다."); if (_demo) _out.Text = DemoBatch(); return root;
        }
        void Print(string s) { if (_out == null || _out.IsDisposed) return; _out.AppendText(s.Replace("\r\n", "\n").Replace("\n", "\r\n") + "\r\n"); }
        /// <summary>기기마다 동시에 돌리고 끝나는 대로 결과를 적음</summary>
        void Many(List<Device> l, Func<Device, string> work)
        {
            if (_demo) return; if (_job != null && !_job.IsCancellationRequested) { Say("앞에 시킨 일이 아직 끝나지 않았습니다. '멈추기' 로 멈출 수 있습니다.", true); return; } _job = new CancellationTokenSource(); var job = _job; _out?.Clear(); int left = l.Count;
            foreach (var d in l) { var x = d; Task.Run(() => work(x)).ContinueWith(k => Ui(() => { var ex = k.Exception?.GetBaseException(); Print("■ " + x.Name + "  (" + x.Serial + ")\n" + (k.IsFaulted ? (ex is OperationCanceledException ? I18n.T("멈췄습니다.") : "✕ " + Msg(ex)) : k.IsCanceled ? I18n.T("멈췄습니다.") : k.Result) + "\n"); if (--left == 0) { job.Cancel(); Say("모두 끝났습니다."); } })); }
        }

        // ═══════════ 매크로 ═══════════
        static string _macroText = "", _macroName = "";
        Control BuildMacro()
        {
            _bar.Visible = true; var t = T.Cur; var root = new Panel { BackColor = t.Window, Padding = new Padding(T.Dpi(28), T.Dpi(6), T.Dpi(20), T.Dpi(14)) }; var names = _demo ? new List<string> { I18n.T("출근 준비"), I18n.T("시험 화면 돌기") } : Script.Names(); if (_macroText.Length == 0) { if (_demo) _macroText = DemoMacro(); else if (names.Count > 0) { _macroName = names[0]; _macroText = Script.Load(names[0]) ?? ""; } else _macroText = "# " + I18n.T("휴대폰에서 할 일을 한 줄에 하나씩 적으세요") + "\r\nkey HOME\r\nsleep 1\r\nswipe 540 1600 540 600 300\r\n"; }
            var top = new Panel { Dock = DockStyle.Top, Height = T.Fh(44), BackColor = Color.Transparent }; var ed = Mono(); ed.AcceptsReturn = ed.AcceptsTab = true; ed.Text = _macroText.Replace("\r\n", "\n").Replace("\n", "\r\n"); ed.TextChanged += (s, e) => _macroText = ed.Text;
            var pick = new TCombo(230, names.Count == 0 ? new object[] { I18n.T("저장한 매크로 없음") } : names.Cast<object>().ToArray()); int at = names.IndexOf(_macroName); if (at >= 0) pick.SelectedIndex = at; pick.SelectedIndexChanged += (s, e) => { if (names.Count == 0) return; _macroName = names[pick.SelectedIndex]; ed.Text = (Script.Load(_macroName) ?? "").Replace("\r\n", "\n").Replace("\n", "\r\n"); };
            void Save() { var n = Dialogs.Input(this, "매크로 이름", _macroName, I18n.T("저장")); if (string.IsNullOrWhiteSpace(n) || _demo) return; Script.Save(n.Trim(), ed.Text); _macroName = Apps.SafeName(n.Trim()); RefreshPage(); Say("저장했습니다."); }
            var l = L.Row(pick, Btn("새로", BtnKind.Ghost, "\uE710", () => { _macroName = ""; ed.Text = ""; ed.Focus(); }), Btn("저장…", BtnKind.Normal, "\uE74E", Save), Btn("지우기", BtnKind.Ghost, null, () => { if (at < 0 || _demo || !Dialogs.Confirm(this, I18n.F("매크로 '{0}' 을(를) 지울까요?", _macroName), "지우기", "취소", true)) return; Script.Delete(_macroName); _macroName = ""; _macroText = ""; RefreshPage(); }), Btn("화면을 눌러 기록", BtnKind.Ghost, "\uE7C8", () => { _shotMode = 2; _rec = true; _recLines.Clear(); ShowPage("shot"); })); l.Dock = DockStyle.Left;
            _out = Mono(); _out.ReadOnly = true; _out.WordWrap = true; _out.ScrollBars = ScrollBars.Vertical; var side = new Panel { Dock = DockStyle.Right, Width = T.Dpi(400), BackColor = t.Window, Padding = new Padding(T.Dpi(14), 0, 0, 0) }; var help = Mono(); help.ReadOnly = true; help.Height = T.Dpi(290); help.ScrollBars = ScrollBars.Vertical; help.Text = string.Join("\r\n", Script.Help.Select(h => I18n.T(h.use) + "\r\n    " + I18n.T(h.what)));
            var gap = new Panel { Dock = DockStyle.Top, Height = T.Dpi(10), BackColor = t.Window }; side.Controls.Add(Boxed(_out, DockStyle.Fill)); side.Controls.Add(gap); side.Controls.Add(Boxed(help, DockStyle.Top)); if (_demo) _out.Text = DemoMacroOut();
            void Run(bool all) { List<Script.Step> st; try { st = Script.Parse_(ed.Text); } catch (FormatException ex) { Dialogs.Error(this, ex.Message); return; } if (st.Count == 0) { Say("실행할 명령이 없습니다."); return; } var to = all ? Devices.All.Where(d => d.Ready).ToList() : Dev == null ? new List<Device>() : new List<Device> { Dev }; if (to.Count == 0) { Say("먼저 기기를 연결하세요.", true); return; } var multi = to.Count > 1; Many(to, d => { var tk = _job.Token; Script.Run(d, st, (n, x) => Ui(() => Print((multi ? d.Name + "  " : "") + n + ":  " + x)), tk); return "✓ " + I18n.T("끝까지 실행했습니다."); }); }
            var r = L.Row(Btn("실행", BtnKind.Primary, "\uE768", () => Run(false)), Btn("모든 기기에서", BtnKind.Normal, null, () => Run(true)), Btn("멈추기", BtnKind.Ghost, null, () => _job?.Cancel())); r.Dock = DockStyle.Right; top.Controls.Add(r); top.Controls.Add(l); root.Controls.Add(Boxed(ed, DockStyle.Fill)); root.Controls.Add(side); root.Controls.Add(top); return root;
        }
    }
}
