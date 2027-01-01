// 로그 (logcat): 등급 · 앱 · 글자로 거르기, 멈춰 두기, 저장
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using NowKit;
using NowKit.UI;

namespace PhoneOnPc
{
    public sealed partial class MainForm
    {
        static string _logPkg = "", _logFind = ""; static int _logLevel; static readonly char[] Levels = { 'V', 'D', 'I', 'W', 'E' };
        /// <summary>거르기 조건. 앱은 패키지 이름(pid 로 바꿔 비교) 또는 pid:숫자. 글자는 /정규식/ 도 됨</summary>
        sealed class LogFilter
        {
            public int Level; public string Text = ""; public HashSet<int> Pids; Regex _re; string _had;
            public bool Ok(LogLine l)
            {
                if ("VDIWEF".IndexOf(l.Level) < Level) return false; if (Pids != null && !Pids.Contains(l.Pid)) return false; if (Text.Length == 0) return true;
                if (_had != Text) { _had = Text; _re = null; if (Text.Length > 2 && Text[0] == '/' && Text.EndsWith("/")) try { _re = new Regex(Text.Substring(1, Text.Length - 2), RegexOptions.IgnoreCase); } catch (ArgumentException) { } }
                if (_re != null) return _re.IsMatch(l.Tag) || _re.IsMatch(l.Text); if (Text[0] == '-' && Text.Length > 1) { var no = Text.Substring(1); return l.Tag.IndexOf(no, StringComparison.OrdinalIgnoreCase) < 0 && l.Text.IndexOf(no, StringComparison.OrdinalIgnoreCase) < 0; }
                return l.Tag.IndexOf(Text, StringComparison.OrdinalIgnoreCase) >= 0 || l.Text.IndexOf(Text, StringComparison.OrdinalIgnoreCase) >= 0;
            }
        }
        Control BuildLog()
        {
            var d = Dev; if (d == null) return EmptyFill("로그"); _bar.Visible = true; _shownDev = d.Serial + "/" + d.Loaded; var t = T.Cur; var ser = d.Serial;
            var root = new Panel { BackColor = t.Window, Padding = new Padding(T.Dpi(28), T.Dpi(6), T.Dpi(20), T.Dpi(14)) }; var all = new List<LogLine>(); var queue = new List<LogLine>(); var f = new LogFilter { Level = _logLevel, Text = _logFind }; bool follow = true; var sum = new Label { Dock = DockStyle.Bottom, Height = T.Fh(24), ForeColor = t.SubText, BackColor = Color.Transparent, TextAlign = ContentAlignment.BottomLeft };
            var top = new Panel { Dock = DockStyle.Top, Height = T.Fh(42), BackColor = Color.Transparent }; var top2 = new Panel { Dock = DockStyle.Top, Height = T.Fh(42), BackColor = Color.Transparent }; var lv = new TSegment("모두", "디버그", "정보", "경고", "오류") { SelectedIndex = _logLevel }; var find = new TInput(340) { Text = _logFind }; Cue(find, "글자 · /정규식/ · -빼기"); var app = new TInput(260) { Text = _logPkg }; Cue(app, "앱 패키지 이름"); var pick = Btn("앱…", BtnKind.Ghost, null, () => PickApp(p => app.Text = p));
            var left = L.Row(lv); left.Dock = DockStyle.Left; var left2 = L.Row(find, app, pick); left2.Dock = DockStyle.Left; top2.Controls.Add(left2); var pause = new TCheck("멈춰 두기") { Margin = new Padding(T.Dpi(6), T.Dpi(6), T.Dpi(4), 0) }; TButton more = null; var list = new TList { Dock = DockStyle.Fill, Sortable = false }; var vis = new List<TRow>();
            more = Btn("더보기", BtnKind.Ghost, "\uE712", () => Menu(more, ("저장…", () => SaveLog(vis.Select(r => (LogLine)r.Tag).ToList())), ("보이는 것 모두 복사", () => { Copy(string.Join("\r\n", vis.Skip(Math.Max(0, vis.Count - 20000)).Select(r => ((LogLine)r.Tag).Raw))); Say("복사했습니다."); }), ("화면 비우기", () => { all.Clear(); Refill(); }), ("기기의 로그도 지우기", () => { if (Dialogs.Confirm(this, "기기에 쌓인 로그를 지울까요? 되돌릴 수 없습니다.", "지우기", "취소", true)) Bg(() => Adb.Shell(ser, "logcat -b all -c"), _ => { all.Clear(); Refill(); }); }), ("앱이 멈춘 기록 (crash)", () => Bg(() => Adb.Shell(ser, "logcat -b crash -d -t 400 -v threadtime").Out, o => TextWindow("앱이 멈춘 기록", o.Trim().Length > 0 ? o : I18n.T("기록이 없습니다."))))));
            var right = L.Row(pause, more); right.Dock = DockStyle.Right; top.Controls.Add(right); top.Controls.Add(left);
            list.Col("시각", 105).Col("등급", 56, 2).Col("PID", 60, 1).Col("태그", 190).Col("내용", 500); list.SetRowHeight(22);
            var body = new Panel { Dock = DockStyle.Fill, BackColor = t.Surface, Padding = new Padding(1) }; body.Controls.Add(list); root.Controls.Add(body); root.Controls.Add(sum); root.Controls.Add(top2); root.Controls.Add(top);
            Color? Col(char c) => c == 'E' || c == 'F' ? t.Danger : c == 'W' ? Kit.Mix(t.Danger, Color.FromArgb(0xE0, 0xA0, 0x20), 0.75) : (Color?)null;
            TRow Row_(LogLine l) => new TRow(l, l.Time, l.Level.ToString(), l.Pid.ToString(), l.Tag, l.Text) { Fore = Col(l.Level) };
            void Put(bool grow) { if (list.IsDisposed) return; if (vis.Count > 60000) { vis.RemoveRange(0, vis.Count - 40000); } list.SetRows(vis); sum.Text = I18n.F("{0}줄 보임 · {1}줄 받음", vis.Count.ToString("N0"), all.Count.ToString("N0")) + (follow ? "" : "     " + I18n.T("맨 아래로 내리면 다시 따라갑니다")); if (grow && follow && vis.Count > 0) list.EnsureVisible(vis.Count - 1); }
            void Refill() { vis = all.Where(f.Ok).Select(Row_).ToList(); follow = true; Put(true); }
            var pidWait = new System.Windows.Forms.Timer { Interval = 350 };
            void Pids() { _logPkg = app.Text.Trim(); if (_logPkg.Length == 0) { if (f.Pids != null) { f.Pids = null; Refill(); } return; } if (_logPkg.StartsWith("pid:")) { f.Pids = new HashSet<int> { (int)Parse.L(_logPkg.Substring(4)) }; Refill(); return; } var p = _logPkg; Bg(() => Adb.Shell(ser, "ps -A -o PID,NAME").Out, o => { var n = new HashSet<int>(Parse.LinesOf(o).Select(x => x.Trim().Split(new[] { ' ' }, 2)).Where(x => x.Length == 2 && (x[1].Trim() == p || x[1].Trim().StartsWith(p + ":"))).Select(x => (int)Parse.L(x[0]))); if (f.Pids == null || !n.SetEquals(f.Pids)) { if (f.Pids != null && n.Count > 0) n.UnionWith(f.Pids); f.Pids = n; Refill(); } }, _ => { }); }
            pidWait.Tick += (s, e) => { pidWait.Stop(); Pids(); }; app.Box.TextChanged += (s, e) => { pidWait.Stop(); pidWait.Start(); };
            lv.SelectedIndexChanged += (s, e) => { f.Level = _logLevel = lv.SelectedIndex; Refill(); }; find.Box.TextChanged += (s, e) => { f.Text = _logFind = find.Text; Refill(); };
            list.RowActivated += r => { var l = (LogLine)r.Tag; TextWindow(l.Tag, string.Join("\n", all.Where(x => x.Pid == l.Pid && x.Tid == l.Tid && x.Time == l.Time && x.Tag == l.Tag).Select(x => x.Text))); }; list.MouseWheel += (s, e) => BeginInvoke(new Action(() => follow = AtEnd(list))); list.MouseUp += (s, e) => follow = AtEnd(list); list.KeyUp += (s, e) => { follow = AtEnd(list); if (e.Control && e.KeyCode == Keys.C) Copy(string.Join("\r\n", list.SelectedRows.Select(r => ((LogLine)r.Tag).Raw))); };
            list.RowMenu = r => { var l = (LogLine)r.Tag; return MakeMenu(("줄 복사", () => Copy(string.Join("\r\n", list.SelectedRows.Select(x => ((LogLine)x.Tag).Raw)))), ("이 태그만 보기", () => find.Text = "/^" + Regex.Escape(l.Tag) + "$/"), ("이 태그 빼기", () => find.Text = "-" + l.Tag), ("이 프로세스만 보기", () => app.Text = "pid:" + l.Pid)); };
            if (_demo) { all.AddRange(DemoLog()); Refill(); return root; }
            var cts = new CancellationTokenSource(); int gen = _gen; _onLeave = () => { cts.Cancel(); pidWait.Dispose(); };
            Task.Run(() => { while (!cts.IsCancellationRequested) { try { Adb.Lines(ser, "logcat -v threadtime -T 800", s => { var l = Parse.Log(s); if (l != null) lock (queue) queue.Add(l); }, cts.Token); } catch (Exception ex) { Ui(() => { if (gen == _gen) sum.Text = Msg(ex); }); } if (cts.Token.WaitHandle.WaitOne(2000)) break; } });
            _onTick = () => { if (_logPkg.Length > 0 && _ticks % 10 == 0) Pids(); if (pause.Checked) return; List<LogLine> q; lock (queue) { if (queue.Count == 0) return; q = queue.ToList(); queue.Clear(); } all.AddRange(q); if (all.Count > 120000) all.RemoveRange(0, all.Count - 90000); vis.AddRange(q.Where(f.Ok).Select(Row_)); Put(true); };
            if (_logPkg.Length > 0) Pids(); return root;
        }
        static bool AtEnd(TList l) { try { return l.Rows.Count == 0 || l.TopItem == null || l.TopItem.Index + l.ClientSize.Height / Math.Max(1, l.TopItem.Bounds.Height) >= l.Rows.Count - 2; } catch { return true; } }
        void SaveLog(List<LogLine> l) { using (var d = new SaveFileDialog { Filter = I18n.T("글 파일") + "|*.txt;*.log", FileName = "logcat-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".txt" }) { if (d.ShowDialog(this) != DialogResult.OK) return; File.WriteAllLines(d.FileName, l.Select(x => x.Raw ?? ""), new UTF8Encoding(false)); Say(I18n.F("{0}줄을 저장했습니다.", l.Count)); } }
    }
}
