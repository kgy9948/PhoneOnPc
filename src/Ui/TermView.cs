// 터미널 그리기 · 키보드 · 고르기 · 기기 셸(pty) 연결
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using NowKit;
using NowKit.UI;

namespace PhoneOnPc
{
    /// <summary>기기의 셸 하나 (탭)</summary>
    public sealed class TermTab : IDisposable
    {
        public readonly TermScreen Scr = new TermScreen(100, 30); public readonly string Serial, Name; AdbConn _c; bool _v2; readonly object _w = new object(); public bool Closed; public event Action Changed;
        public TermTab(Device d, string name) { Serial = d?.Serial ?? ""; Name = name; Scr.Reply = Send; }
        public void Start()
        {
            new Thread(() =>
            {
                try
                {
                    _v2 = Adb.Has(Serial, "shell_v2"); _c = Adb.Open(Serial, _v2 ? "shell,v2,pty,TERM=xterm-256color:" : "shell:"); _c.Timeout = 0; Size(Scr.Cols, Scr.Rows); var b = new byte[1 << 16];
                    while (true)
                    {
                        if (!_v2) { int n = _c.S.Read(b, 0, b.Length); if (n <= 0) break; Feed(b, n); continue; }
                        var h = _c.Read(5); int len = BitConverter.ToInt32(h, 1); var p = _c.Read(len); if (h[0] == 1 || h[0] == 2) Feed(p, len); else if (h[0] == 3) break;
                    }
                }
                catch (Exception ex) { if (!Closed && ex is AdbException) lock (Scr) Scr.Write("\r\n" + ex.Message); }
                if (!Closed) { Closed = true; lock (Scr) Scr.Write("\r\n\x1b[2m" + I18n.T("[끝났습니다. Enter 를 누르면 다시 엽니다]") + "\x1b[0m"); Changed?.Invoke(); }
            }) { IsBackground = true }.Start();
        }
        void Feed(byte[] b, int n) { lock (Scr) Scr.Write(b, n); Changed?.Invoke(); }
        void Packet(byte id, byte[] d) { if (_c == null) return; try { lock (_w) { if (!_v2) { if (id == 0) _c.Write(d); return; } var h = new byte[5 + d.Length]; h[0] = id; BitConverter.GetBytes(d.Length).CopyTo(h, 1); d.CopyTo(h, 5); _c.Write(h); } } catch { } }
        public void Send(string s) => Packet(0, Encoding.UTF8.GetBytes(s));
        public void Size(int cols, int rows) { lock (Scr) Scr.Resize(cols, rows); Packet(5, Encoding.ASCII.GetBytes(rows + "x" + cols + ",0x0\0")); }
        public void Dispose() { Closed = true; _c?.Dispose(); }
    }

    public sealed class TermView : Control
    {
        public TermTab Tab { get; private set; } Font _f, _fb; int _cw, _ch, _scroll; readonly VScrollBar _bar = new VScrollBar { Dock = DockStyle.Right }; readonly System.Windows.Forms.Timer _t = new System.Windows.Forms.Timer { Interval = 33 }; volatile bool _dirty; bool _blink = true; int _n; Point? _a, _b; bool _sel;
        public TermView()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true); TabStop = true; BackColor = T.Cur.Surface; Cursor = Cursors.IBeam; MakeFont(); DarkScroll.ApplyBox(_bar); Controls.Add(_bar); ImeMode = ImeMode.On; AccessibleName = I18n.T("터미널");
            _t.Tick += (s, e) => { if (++_n % 16 == 0 && Focused) { _blink = !_blink; _dirty = true; } if (!_dirty) return; _dirty = false; Bar(); Invalidate(); }; _t.Start(); _bar.Scroll += (s, e) => { _scroll = Math.Max(0, Hist - e.NewValue); Invalidate(); };
            var m = new ContextMenuStrip { Renderer = new TMenuRenderer(), ShowImageMargin = false }; m.Items.Add(I18n.T("복사"), null, (s, e) => CopySel()); m.Items.Add(I18n.T("붙여 넣기"), null, (s, e) => Paste()); m.Items.Add(I18n.T("모두 복사"), null, (s, e) => { if (Tab != null) Clip(AllText()); }); ContextMenuStrip = m;
        }
        void MakeFont() { _f?.Dispose(); _fb?.Dispose(); float sz = T.Pt((float)Kit.GetNum("term.size", 10.5)); var n = new[] { "Cascadia Mono", "D2Coding", "Consolas" }.First(x => { using (var f = new Font(x, 10)) return f.Name == x || x == "Consolas"; }); _f = new Font(n, sz); _fb = new Font(n, sz, FontStyle.Bold); var s = TextRenderer.MeasureText("0000000000", _f, Size.Empty, TextFormatFlags.NoPadding); _cw = Math.Max(4, s.Width / 10); _ch = s.Height + T.Dpi(1); }
        int Hist => Tab == null || Tab.Scr.Alt ? 0 : Tab.Scr.History.Count;
        void Bar() { if (Tab == null) return; int h, r; lock (Tab.Scr) { h = Hist; r = Tab.Scr.Rows; } _bar.Maximum = h + r - 1; _bar.LargeChange = Math.Max(1, r); _scroll = Math.Min(_scroll, h); _bar.Value = Math.Max(0, Math.Min(h, h - _scroll)); _bar.Enabled = h > 0; }
        void On() => _dirty = true;
        public void Show(TermTab t) { if (Tab != null) Tab.Changed -= On; Tab = t; _scroll = 0; _a = _b = null; if (t != null) { t.Changed += On; Fit(); } _dirty = true; }
        int Pad => T.Dpi(8);
        void Fit() { if (Tab == null || Width < 60 || Height < 40) return; int c = Math.Max(20, (Width - _bar.Width - Pad * 2) / _cw), r = Math.Max(4, (Height - Pad * 2) / _ch); if (c != Tab.Scr.Cols || r != Tab.Scr.Rows) Tab.Size(c, r); }
        protected override void OnResize(EventArgs e) { base.OnResize(e); Fit(); _dirty = true; }
        static readonly int[] Base = { 0x1E1E1E, 0xCD3131, 0x0F8A3C, 0xA67F00, 0x2472C8, 0xA83BA8, 0x0E8CA8, 0xBFBFBF, 0x6E6E6E, 0xE04B4B, 0x1FAF55, 0xC9A300, 0x3B8EEA, 0xC75AC7, 0x22A9C6, 0xF0F0F0 };
        Color Col(int c, Color def, bool fg)
        {
            if (c < 0) return def; int v; if (c >= 0x1000000) v = c & 0xFFFFFF; else if (c < 16) v = Base[c]; else if (c < 232) { c -= 16; int L(int x) => x == 0 ? 0 : 55 + 40 * x; v = L(c / 36) << 16 | L(c / 6 % 6) << 8 | L(c % 6); } else { int g = 8 + (c - 232) * 10; v = g << 16 | g << 8 | g; }
            var k = Color.FromArgb(255, v >> 16 & 255, v >> 8 & 255, v & 255); if (fg && Math.Abs(Kit.Luma(k) - Kit.Luma(BackColor)) < 0.28) k = Kit.Mix(k, T.Cur.Dark ? Color.White : Color.Black, 0.45); return k;   // 바탕과 비슷한 색은 읽히게
        }
        Cell[] Line(int y) { int i = Hist - _scroll + y; return i < Hist ? Tab.Scr.History[i] : i - Hist < Tab.Scr.Rows ? Tab.Scr.Row(i - Hist) : null; }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; var t = T.Cur; g.Clear(BackColor); if (Tab == null) return; const TextFormatFlags F = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.PreserveGraphicsClipping;
            lock (Tab.Scr)
            {
                var s = Tab.Scr; var (sa, sb) = Range();
                for (int y = 0; y < s.Rows; y++)
                {
                    var r = Line(y); if (r == null) continue; int abs = Hist - _scroll + y, py = Pad + y * _ch, x = 0;
                    while (x < Math.Min(s.Cols, r.Length))
                    {
                        var c = r[x]; bool Sl(int i) { if (sa == null) return false; long p = (long)abs * 10000 + i; return p >= sa && p < sb; } bool sl = Sl(x); var str = new StringBuilder(); int x0 = x;
                        // 같은 모양이 이어지는 만큼 한 번에. 폭이 2칸인 글자는 하나씩 (글꼴마다 폭이 달라 밀리지 않게)
                        do { if (!r[x].Skip) str.Append(char.ConvertFromUtf32(r[x].Ch)); x++; } while (x < Math.Min(s.Cols, r.Length) && (r[x].Skip || !c.Wide && !r[x].Wide && r[x].Ch < 0x2500 && c.Ch < 0x2500 && r[x].Fg == c.Fg && r[x].Bg == c.Bg && r[x].At == c.At && Sl(x) == sl));
                        var fg = Col(c.Fg, t.Text, true); var bg = Col(c.Bg, BackColor, false); if ((c.At & 4) != 0) { var q = fg; fg = c.Bg < 0 ? BackColor : bg; bg = q; } if ((c.At & 8) != 0) fg = Kit.Mix(fg, BackColor, 0.4); if (sl) bg = Kit.Mix(bg, t.Accent, 0.4);
                        var rc = new Rectangle(Pad + x0 * _cw, py, (x - x0) * _cw, _ch); if (bg != BackColor) using (var b = new SolidBrush(bg)) g.FillRectangle(b, rc); if (str.ToString().Trim().Length > 0) TextRenderer.DrawText(g, str.ToString(), (c.At & 1) != 0 ? _fb : _f, rc.Location, fg, F); if ((c.At & 2) != 0) using (var p = new Pen(fg)) g.DrawLine(p, rc.X, rc.Bottom - 2, rc.Right, rc.Bottom - 2);
                    }
                }
                if (s.CursorOn && _scroll == 0 && !Tab.Closed) { var rc = new Rectangle(Pad + s.Cx * _cw, Pad + s.Cy * _ch, _cw, _ch); if (!Focused) using (var p = new Pen(t.Accent)) g.DrawRectangle(p, rc.X, rc.Y, rc.Width - 1, rc.Height - 1); else if (_blink) using (var b = new SolidBrush(Color.FromArgb(150, t.Accent))) g.FillRectangle(b, rc); }
            }
        }
        // ── 고르기 ──
        Point At(Point p) => new Point(Math.Max(0, Math.Min(Tab.Scr.Cols, (p.X - Pad + _cw / 2) / _cw)), Hist - _scroll + Math.Max(0, Math.Min(Tab.Scr.Rows - 1, (p.Y - Pad) / _ch)));
        (long?, long?) Range() { if (_a == null || _b == null || _a == _b) return (null, null); long x = (long)_a.Value.Y * 10000 + _a.Value.X, y = (long)_b.Value.Y * 10000 + _b.Value.X; return (Math.Min(x, y), Math.Max(x, y)); }
        protected override void OnMouseDown(MouseEventArgs e) { Focus(); if (e.Button == MouseButtons.Left && Tab != null) { _a = _b = At(e.Location); _sel = true; Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseMove(MouseEventArgs e) { if (_sel && Tab != null) { _b = At(e.Location); Invalidate(); } base.OnMouseMove(e); }
        protected override void OnMouseUp(MouseEventArgs e) { _sel = false; base.OnMouseUp(e); }
        protected override void OnMouseWheel(MouseEventArgs e) { if (Tab == null) return; if ((ModifierKeys & Keys.Control) != 0) { Kit.Set("term.size", Math.Max(7, Math.Min(26, Kit.GetNum("term.size", 10.5) + (e.Delta > 0 ? 1 : -1)))); MakeFont(); Fit(); Invalidate(); return; } if (Tab.Scr.Alt) { Tab.Send(string.Concat(Enumerable.Repeat(e.Delta > 0 ? "\x1bOA" : "\x1bOB", 3))); return; } _scroll = Math.Max(0, Math.Min(Hist, _scroll + (e.Delta > 0 ? 3 : -3))); Bar(); Invalidate(); }
        static string Str(IEnumerable<Cell> r) => string.Concat(r.Where(c => !c.Skip).Select(c => char.ConvertFromUtf32(c.Ch))).TrimEnd();
        string SelText() { var (a, b) = Range(); if (a == null) return ""; var l = new List<string>(); lock (Tab.Scr) for (long y = a.Value / 10000; y <= b.Value / 10000; y++) { var r = y < Hist ? Tab.Scr.History[(int)y] : y - Hist < Tab.Scr.Rows ? Tab.Scr.Row((int)(y - Hist)) : null; if (r == null) break; int x0 = y == a / 10000 ? (int)(a.Value % 10000) : 0, x1 = y == b / 10000 ? (int)(b.Value % 10000) : r.Length; l.Add(Str(r.Skip(x0).Take(x1 - x0))); } return string.Join("\r\n", l); }
        public string AllText() { lock (Tab.Scr) return string.Join("\r\n", Tab.Scr.History.Select(r => Str(r)).Concat(Enumerable.Range(0, Tab.Scr.Rows).Select(Tab.Scr.Text))).TrimEnd(); }
        static void Clip(string s) { try { if (s.Length > 0) Clipboard.SetText(s); } catch (System.Runtime.InteropServices.ExternalException) { } }
        bool CopySel() { if (Tab == null) return false; var s = SelText(); if (s.Length == 0) return false; Clip(s); _a = _b = null; Invalidate(); return true; }
        void Paste() { if (Tab == null) return; string s; try { s = Clipboard.GetText(); } catch { return; } if (s.Length == 0) return; s = s.Replace("\r\n", "\r").Replace('\n', '\r'); if (s.TrimEnd('\r').Contains("\r") && !Tab.Scr.Bracketed && !Dialogs.Confirm(FindForm(), I18n.F("여러 줄({0}줄)을 붙여 넣으면 줄마다 바로 실행됩니다. 붙여 넣을까요?", s.Split('\r').Length), "붙여 넣기", "취소")) return; Tab.Send(Tab.Scr.Bracketed ? "\x1b[200~" + s.Replace("\x1b", "") + "\x1b[201~" : s); }
        // ── 키보드 ──
        protected override bool IsInputKey(Keys k) => true;
        protected override void OnGotFocus(EventArgs e) { _blink = true; Invalidate(); base.OnGotFocus(e); } protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        public event Action<TermTab> Restart;
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e); if (Tab == null) return; if (Tab.Closed) { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Restart?.Invoke(Tab); } return; }
            if (e.Control && e.KeyCode == Keys.C && CopySel() || e.Control && e.KeyCode == Keys.Insert && CopySel()) { e.SuppressKeyPress = true; return; } if (e.Control && e.KeyCode == Keys.V || e.Shift && e.KeyCode == Keys.Insert) { Paste(); e.SuppressKeyPress = true; return; }
            if (e.Shift && (e.KeyCode == Keys.PageUp || e.KeyCode == Keys.PageDown)) { _scroll = Math.Max(0, Math.Min(Hist, _scroll + (e.KeyCode == Keys.PageUp ? 1 : -1) * (Tab.Scr.Rows - 1))); Bar(); Invalidate(); e.Handled = true; return; }
            string m = e.Control || e.Shift || e.Alt ? ";" + (1 + (e.Shift ? 1 : 0) + (e.Alt ? 2 : 0) + (e.Control ? 4 : 0)) : "", O = Tab.Scr.AppCursor && m == "" ? "\x1bO" : m == "" ? "\x1b[" : "\x1b[1" + m, s = null;
            switch (e.KeyCode)
            {
                case Keys.Up: s = O + "A"; break; case Keys.Down: s = O + "B"; break; case Keys.Right: s = O + "C"; break; case Keys.Left: s = O + "D"; break; case Keys.Home: s = O + "H"; break; case Keys.End: s = O + "F"; break; case Keys.PageUp: s = "\x1b[5" + m + "~"; break; case Keys.PageDown: s = "\x1b[6" + m + "~"; break; case Keys.Insert: s = "\x1b[2~"; break; case Keys.Delete: s = "\x1b[3" + m + "~"; break;
                case Keys.F1: s = "\x1bOP"; break; case Keys.F2: s = "\x1bOQ"; break; case Keys.F3: s = "\x1bOR"; break; case Keys.F4: s = "\x1bOS"; break; case Keys.F5: s = "\x1b[15~"; break; case Keys.F6: s = "\x1b[17~"; break; case Keys.F7: s = "\x1b[18~"; break; case Keys.F8: s = "\x1b[19~"; break; case Keys.F9: s = "\x1b[20~"; break; case Keys.F10: s = "\x1b[21~"; break; case Keys.F11: s = "\x1b[23~"; break; case Keys.F12: s = "\x1b[24~"; break; case Keys.Tab: s = e.Shift ? "\x1b[Z" : "\t"; break; case Keys.Back: s = "\x7f"; break;
            }
            if (s != null) { Type(s); e.SuppressKeyPress = true; }
        }
        protected override void OnKeyPress(KeyPressEventArgs e) { base.OnKeyPress(e); if (Tab == null || Tab.Closed) return; Type(e.KeyChar.ToString()); e.Handled = true; }
        void Type(string s) { _scroll = 0; _a = _b = null; _blink = true; Tab.Send(s); }
        protected override void Dispose(bool d) { if (d) { _t.Dispose(); if (Tab != null) Tab.Changed -= On; _f.Dispose(); _fb.Dispose(); } base.Dispose(d); }
    }

    public sealed partial class MainForm
    {
        static readonly List<TermTab> _terms = new List<TermTab>(); static int _termSel;
        static List<(string name, string cmd)> SavedCmds() { var r = new List<(string, string)>(); if (Kit.GetRaw("term.saved") is List<object> l) foreach (var x in l) r.Add((MiniJson.Str(x, "n") ?? "", MiniJson.Str(x, "c") ?? "")); else r.AddRange(new[] { ("맨 앞에 떠 있는 화면", "dumpsys activity activities | grep -m1 ResumedActivity"), ("배터리 자세히", "dumpsys battery"), ("저장 공간", "df -h /data /sdcard"), ("메모리를 많이 쓰는 앱", "dumpsys meminfo -c | grep '^proc' | sort -t, -k5 -nr | head -20"), ("Wi-Fi 정보", "cmd wifi status"), ("켜진 지 얼마나", "uptime") }.Select(x => (I18n.T(x.Item1), x.Item2))); return r; }
        static void StoreCmds(List<(string name, string cmd)> l) => Kit.Set("term.saved", l.Select(x => (object)MiniJson.O("n", x.name, "c", x.cmd)).ToList());
        Control BuildTerm()
        {
            var d = Dev; if (d == null) return EmptyFill("터미널"); _bar.Visible = true; _shownDev = d.Serial + "/" + d.Loaded; var t = T.Cur; var root = new Panel { BackColor = t.Window, Padding = new Padding(T.Dpi(28), T.Dpi(6), T.Dpi(20), T.Dpi(14)) };
            var top = new Panel { Dock = DockStyle.Top, Height = T.Fh(42), BackColor = Color.Transparent }; var tabs = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, BackColor = Color.Transparent }; var view = new TermView { Dock = DockStyle.Fill };
            void Tabs() { tabs.SuspendLayout(); foreach (Control c in tabs.Controls.Cast<Control>().ToList()) c.Dispose(); tabs.Controls.Clear(); for (int i = 0; i < _terms.Count; i++) { int k = i; var b = Btn(_terms[i].Name, k == _termSel ? BtnKind.Normal : BtnKind.Ghost, "\uE756", () => { _termSel = k; Tabs(); }); b.ContextMenuStrip = MakeMenu(("탭 닫기", () => CloseTab(k))); tabs.Controls.Add(b); } tabs.Controls.Add(Ico("\uE710", "새 탭", () => { Add(); Tabs(); })); if (_terms.Count > 0) tabs.Controls.Add(Ico("\uE711", "이 탭 닫기", () => CloseTab(_termSel))); tabs.ResumeLayout(true); view.Show(_termSel >= 0 && _termSel < _terms.Count ? _terms[_termSel] : null); if (ContainsFocus) view.Focus(); }
            void Add() { var x = Dev; if (x == null) return; var tt = new TermTab(x, x.Name + (_terms.Count(y => y.Serial == x.Serial) is int n && n > 0 ? " " + (n + 1) : "")); _terms.Add(tt); _termSel = _terms.Count - 1; if (!_demo) tt.Start(); else tt.Scr.Write(DemoTerm()); }
            void CloseTab(int i) { if (i < 0 || i >= _terms.Count) return; _terms[i].Dispose(); _terms.RemoveAt(i); _termSel = Math.Min(_termSel, _terms.Count - 1); if (_terms.Count == 0) Add(); Tabs(); }
            view.Restart += x => { int i = _terms.IndexOf(x); if (i < 0) return; var n = new TermTab(Devices.Find(x.Serial) ?? Dev, x.Name); _terms[i] = n; n.Start(); view.Show(n); };
            TButton sv = null; sv = Btn("저장한 명령", BtnKind.Ghost, "\uE734", () => { var l = SavedCmds(); var items = l.Select(c => (c.name, (Action)(() => { if (view.Tab == null || view.Tab.Closed) return; view.Tab.Send(c.cmd + "\r"); view.Focus(); }))).ToList(); items.Add((null, null)); items.Add(("명령 고치기…", EditCmds)); Menu(sv, items.ToArray()); }); var r = L.Row(sv); r.Dock = DockStyle.Right;
            top.Controls.Add(tabs); top.Controls.Add(r); var body = new Panel { Dock = DockStyle.Fill, BackColor = t.Border, Padding = new Padding(1) }; body.Controls.Add(view); root.Controls.Add(body); root.Controls.Add(top);
            if (!_terms.Any(x => x.Serial == d.Serial)) Add(); else if (_termSel >= _terms.Count || _termSel < 0 || _terms[_termSel].Serial != d.Serial) _termSel = _terms.FindIndex(x => x.Serial == d.Serial); Tabs(); BeginInvoke(new Action(() => { if (ContainsFocus && !view.IsDisposed) view.Focus(); })); return root;
        }
        void EditCmds()
        {
            TextBox b = null; int r = Dialogs.Custom(this, "저장한 명령", "한 줄에 하나씩, '이름 = 명령' 으로 쓰세요.", new[] { "저장", "취소" }, x => { b = Mono(); b.Size = new Size(T.Dpi(660), T.Dpi(300)); b.AcceptsReturn = true; b.Text = string.Join("\r\n", SavedCmds().Select(c => c.name + " = " + c.cmd)); x.Body.Controls.Add(Boxed(b)); }, 740);
            if (r == 0) StoreCmds(b.Lines.Select(l => { int i = l.IndexOf('='); return i > 0 ? (l.Substring(0, i).Trim(), l.Substring(i + 1).Trim()) : (l.Trim(), l.Trim()); }).Where(c => c.Item2.Length > 0).ToList());
        }
    }
}
