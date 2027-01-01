// 성능: 그래프 + 프로세스 목록
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using NowKit;
using NowKit.UI;

namespace PhoneOnPc
{
    /// <summary>흐르는 선 그래프 (최근 N개)</summary>
    public sealed class Graph : Control
    {
        readonly List<double[]> _v = new List<double[]>(); public string Title = "", Value = "", Note = ""; public double Max; public int Keep = 90; public Color[] Colors;
        public Graph(string title, double max) { SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true); Title = title; Max = max; Colors = new[] { T.Cur.Accent, T.Cur.SubText }; AccessibleName = I18n.T(title); }
        public void Add(string value, string note, params double[] v) { _v.Add(v); if (_v.Count > Keep) _v.RemoveAt(0); Value = value; Note = note; AccessibleDescription = value; Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var t = T.Cur; var g = e.Graphics; Theme.HQ(g); using (var b = new SolidBrush(T.BackOf(Parent))) g.FillRectangle(b, ClientRectangle);
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f); using (var p = Theme.RoundRect(r, t.CardRadius)) { using (var b = new SolidBrush(t.Surface)) g.FillPath(b, p); using (var pen = new Pen(t.Border)) g.DrawPath(pen, p); }
            int pad = T.Dpi(12), head = T.Fh(44); TextRenderer.DrawText(g, I18n.T(Title), t.Small, new Point(pad, T.Dpi(8)), t.SubText, TextFormatFlags.NoPadding); TextRenderer.DrawText(g, Value, t.CardTitle, new Point(pad, T.Fh(23)), t.Text, TextFormatFlags.NoPadding); TextRenderer.DrawText(g, Note, t.Small, new Rectangle(pad, T.Dpi(8), Width - 2 * pad, T.Fh(18)), t.SubText, TextFormatFlags.Right | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
            var a = new RectangleF(pad, head + T.Dpi(6), Width - 2 * pad, Height - head - T.Dpi(16)); if (a.Height < 8) return;
            using (var pen = new Pen(Color.FromArgb(90, t.Border))) for (int i = 0; i <= 2; i++) g.DrawLine(pen, a.X, a.Y + a.Height * i / 2, a.Right, a.Y + a.Height * i / 2);
            if (_v.Count < 2) return; double max = Max > 0 ? Max : Math.Max(1, _v.Max(x => x.Max()) * 1.15); int n = _v.Max(x => x.Length);
            for (int k = n - 1; k >= 0; k--)
            {
                var pts = _v.Select((x, i) => new PointF(a.Right - (_v.Count - 1 - i) * a.Width / (Keep - 1), a.Bottom - (float)(Math.Max(0, Math.Min(1, (k < x.Length ? x[k] : 0) / max)) * a.Height))).ToArray(); var c = Colors[k % Colors.Length];
                if (k == 0) using (var path = new System.Drawing.Drawing2D.GraphicsPath()) { path.AddLines(pts); path.AddLine(pts[pts.Length - 1], new PointF(pts[pts.Length - 1].X, a.Bottom)); path.AddLine(new PointF(pts[pts.Length - 1].X, a.Bottom), new PointF(pts[0].X, a.Bottom)); using (var b = new SolidBrush(Color.FromArgb(34, c))) g.FillPath(b, path); }
                using (var pen = new Pen(c, T.Dpi(2)) { LineJoin = System.Drawing.Drawing2D.LineJoin.Round }) g.DrawLines(pen, pts);
            }
        }
    }

    public sealed partial class MainForm
    {
        static bool _procApps = true; static string _procFind = "";
        Control BuildMonitor()
        {
            var d = Dev; if (d == null) return EmptyFill("성능"); _bar.Visible = true; _shownDev = d.Serial + "/" + d.Loaded; var t = T.Cur; var root = new Panel { BackColor = t.Window, Padding = new Padding(T.Dpi(28), T.Dpi(6), T.Dpi(20), T.Dpi(14)) };
            var grid = new TableLayoutPanel { Dock = DockStyle.Top, Height = T.Fh(286), ColumnCount = 3, RowCount = 2, BackColor = t.Window }; for (int i = 0; i < 3; i++) grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33f)); grid.RowStyles.Add(new RowStyle(SizeType.Percent, 50)); grid.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
            var cpu = new Graph("CPU", 100); var mem = new Graph("메모리", 100); var net = new Graph("네트워크", 0); var fps = new Graph("초당 화면 수 (맨 앞 앱)", 0); var hot = new Graph("온도", 90); var bat = new Graph("배터리", 100); foreach (var g in new[] { cpu, mem, net, fps, hot, bat }) { g.Dock = DockStyle.Fill; g.Margin = new Padding(0, 0, T.Dpi(8), T.Dpi(8)); grid.Controls.Add(g); }
            var top = new Panel { Dock = DockStyle.Top, Height = T.Fh(44), BackColor = Color.Transparent, Padding = new Padding(0, T.Dpi(4), 0, 0) }; var find = new TInput(200) { Text = _procFind }; Cue(find, "프로세스 찾기"); var only = new TCheck("앱만") { Checked = _procApps }; var pause = new TCheck("멈춰 두기"); var row = L.Row(find, only, pause); only.Margin = pause.Margin = new Padding(T.Dpi(8), T.Dpi(6), 0, 0); row.Dock = DockStyle.Left;
            var csv = new List<Sample>(); var rr = L.Row(Btn("앱 멈추기", BtnKind.Normal, "\uE71A", () => KillProc()), Btn("기록 저장…", BtnKind.Ghost, "\uE74E", () => SaveSamples(csv))); rr.Dock = DockStyle.Right; top.Controls.Add(rr); top.Controls.Add(row);
            var list = _procs = new TList { Dock = DockStyle.Fill }; list.Col("프로세스", 330).Col("CPU", 80, 1).Col("메모리", 100, 1).Col("PID", 80, 1).Col("사용자", 110); list.SetRowHeight(26); list.BarColumn = 1; list.RowMenu = r => MakeMenu(("앱 멈추기", () => KillProc()), ("이름 복사", () => Copy(((Proc)r.Tag).Name)), ("로그에서 이 프로세스만 보기", () => { _logPkg = "pid:" + ((Proc)r.Tag).Pid; ShowPage("log"); }));
            var body = new Panel { Dock = DockStyle.Fill, BackColor = t.Surface, Padding = new Padding(1) }; body.Controls.Add(list); root.Controls.Add(body); root.Controls.Add(top); root.Controls.Add(grid); Sample last = null;
            void Procs() { if (last == null || list.IsDisposed) return; var q = _procFind.Trim(); list.SetRows(last.Procs.Where(p => (!_procApps || System.Text.RegularExpressions.Regex.IsMatch(p.User, @"^u\d+_[ai]")) && (q.Length == 0 || p.Name.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 || p.Pid.ToString() == q)).OrderByDescending(p => p.Cpu).ThenByDescending(p => p.Rss).Select(p => new TRow(p, p.Name, p.Cpu.ToString("0.0") + "%", Kit.Size(p.Rss), p.Pid.ToString(), p.User) { Bar = p.Cpu / 100 }.K(p.Name, p.Cpu, p.Rss, p.Pid, p.User))); }
            find.Box.TextChanged += (s, e) => { _procFind = find.Text; Procs(); }; only.CheckedChanged += (s, e) => { _procApps = only.Checked; Procs(); };
            void Show(Sample s)
            {
                last = s; csv.Add(s); if (csv.Count > 5000) csv.RemoveAt(0); cpu.Add(s.Cpu.ToString("0") + "%", I18n.F("코어 {0}개", s.Cores.Length), s.Cpu); double mp = s.MemTotal > 0 ? 100.0 * s.MemUsed / s.MemTotal : 0; mem.Add(mp.ToString("0") + "%", Kit.Size(s.MemUsed) + " / " + Kit.Size(s.MemTotal), mp);
                net.Add("↓ " + Kit.Size(s.Rx) + "/s", "↑ " + Kit.Size(s.Tx) + "/s", s.Rx, s.Tx); fps.Add(s.Fps < 0 ? "—" : s.Fps.ToString("0"), s.Top.Split('/')[0], Math.Max(0, s.Fps)); hot.Add(s.Hot > 0 ? s.Hot.ToString("0.0") + "°C" : "—", s.Temps.Count > 0 ? I18n.T("칩 최고") : I18n.T("배터리"), s.Hot); bat.Add(s.Batt.Level + "%", (s.Batt.Charging ? I18n.T("충전 중") + " · " : "") + s.Batt.Temp.ToString("0.0") + "°C", s.Batt.Level); if (!pause.Checked) Procs();
            }
            if (_demo) { foreach (var s in DemoSamples()) Show(s); return root; }
            var cts = new CancellationTokenSource(); _onLeave = () => cts.Cancel(); var ser = d.Serial; int gen = _gen;
            Task.Run(() => { var m = new Monitor(ser); try { m.Next(); } catch { } while (!cts.IsCancellationRequested) { if (cts.Token.WaitHandle.WaitOne(1200)) break; if (pause.Checked) continue; try { var s = m.Next(); Ui(() => { if (gen == _gen) Show(s); }); } catch (Exception ex) { Ui(() => { if (gen == _gen) Say(Msg(ex), true); }); if (cts.Token.WaitHandle.WaitOne(3000)) break; } } });
            return root;
        }
        TList _procs;
        void KillProc()
        {
            var l = _procs.SelectedRows.Select(r => (Proc)r.Tag).ToList(); if (l.Count == 0) { Say("멈출 프로세스를 고르세요."); return; } var s = S; if (_demo || !Dialogs.Confirm(this, I18n.F("{0} 을(를) 멈출까요?", string.Join(", ", l.Take(4).Select(p => p.Name))) + "\n\n" + I18n.T("저장하지 않은 내용은 사라질 수 있습니다."), "멈추기", "취소", true)) return;
            Bg(() => { foreach (var p in l) { var pkg = p.Name.Split(':')[0]; var r = pkg.Contains(".") ? Adb.Shell(s, "am force-stop " + Adb.Q(pkg)) : Adb.Shell(s, "kill " + p.Pid); if (!r.Ok) throw new AdbException(r.All.Contains("not permitted") ? I18n.T("시스템 프로세스는 루트 권한이 없으면 멈출 수 없습니다.") : r.All, r.All); } }, () => Say("멈췄습니다."), Error);
        }
        void SaveSamples(List<Sample> l)
        {
            if (l.Count == 0) return; using (var d = new SaveFileDialog { Filter = "CSV|*.csv", FileName = "PhoneOnPc-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".csv" }) { if (d.ShowDialog(this) != DialogResult.OK) return; var b = new StringBuilder("time,cpu_percent,mem_used_bytes,mem_total_bytes,rx_bytes_per_s,tx_bytes_per_s,fps,temp_c,battery_percent,app\r\n"); foreach (var s in l) b.AppendLine(string.Join(",", s.At.ToString("s"), s.Cpu.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture), s.MemUsed, s.MemTotal, (long)s.Rx, (long)s.Tx, s.Fps.ToString("0", System.Globalization.CultureInfo.InvariantCulture), s.Hot.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture), s.Batt.Level, s.Top.Split('/')[0])); File.WriteAllText(d.FileName, b.ToString(), new UTF8Encoding(true)); Say("저장했습니다."); }
        }
    }
}
