// 캡처 · 레이아웃: 화면을 찍어 보고, 요소를 살피고, 그림 위를 눌러 조작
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
    /// <summary>기기 화면 그림 + 요소 테두리. 누른 곳을 기기 좌표로 알려 줌</summary>
    public sealed class ShotView : Control
    {
        Image _im; public UiNode Root, Over, Picked; public bool Inspect, Drive; public event Action<UiNode> Pick; public event Action<Point, Point, int> Gesture; Point _d; DateTime _t; bool _down; public string Empty = "";
        public ShotView() { SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true); }
        public Image Image { get => _im; set { var o = _im; _im = value; Invalidate(); if (o != value) o?.Dispose(); } }
        RectangleF Rc { get { if (_im == null) return RectangleF.Empty; float k = Math.Min((Width - 2f) / _im.Width, (Height - 2f) / _im.Height); return new RectangleF((Width - _im.Width * k) / 2, (Height - _im.Height * k) / 2, _im.Width * k, _im.Height * k); } }
        Point ToDev(Point p) { var r = Rc; if (r.Width <= 0) return new Point(-1, -1); return new Point((int)((p.X - r.X) * _im.Width / r.Width), (int)((p.Y - r.Y) * _im.Height / r.Height)); }
        bool In(Point d) => _im != null && d.X >= 0 && d.Y >= 0 && d.X < _im.Width && d.Y < _im.Height;
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (Inspect && Root != null) { var d = ToDev(e.Location); var h = In(d) ? Root.Hit(d.X, d.Y) : null; if (h != Over) { Over = h; Invalidate(); } } }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); Over = null; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button != MouseButtons.Left) return; _d = ToDev(e.Location); _t = DateTime.Now; _down = In(_d); }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); if (!_down) return; _down = false; var u = ToDev(e.Location); if (Drive) Gesture?.Invoke(_d, u, (int)(DateTime.Now - _t).TotalMilliseconds); else if (Inspect && Root != null) { Picked = Root.Hit(u.X, u.Y); Invalidate(); Pick?.Invoke(Picked); } }
        protected override void OnPaint(PaintEventArgs e)
        {
            var t = T.Cur; var g = e.Graphics; g.Clear(T.BackOf(Parent)); if (_im == null) { TextRenderer.DrawText(g, I18n.T(Empty), t.Font, ClientRectangle, t.SubText, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak); return; }
            var r = Rc; g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality; g.DrawImage(_im, r); using (var p = new Pen(t.Border)) g.DrawRectangle(p, r.X - 1, r.Y - 1, r.Width + 1, r.Height + 1);
            if (!Inspect || Root == null) return; float k = r.Width / _im.Width; void Box(UiNode n, int a, float w) { if (n == null || n.W <= 0) return; var b = new RectangleF(r.X + n.X * k, r.Y + n.Y * k, n.W * k, n.H * k); using (var f = new SolidBrush(Color.FromArgb(a, t.Accent))) g.FillRectangle(f, b); using (var p = new Pen(t.Accent, w)) g.DrawRectangle(p, b.X, b.Y, b.Width, b.Height); }
            Box(Picked, 50, T.Dpi(2)); if (Over != Picked) Box(Over, 24, 1);
        }
        protected override void Dispose(bool d) { if (d) _im?.Dispose(); base.Dispose(d); }
    }

    public sealed partial class MainForm
    {
        static int _shotMode; static byte[] _shotPng; static UiNode _shotUi; static string _shotDev; static bool _rec; static readonly List<string> _recLines = new List<string>(); static DateTime _recAt;
        Control BuildShot()
        {
            var d = Dev; if (d == null) return EmptyFill("캡처 · 레이아웃"); _bar.Visible = true; _shownDev = d.Serial + "/" + d.Loaded; var t = T.Cur; var ser = d.Serial; if (_shotDev != ser) { _shotPng = null; _shotUi = null; _shotDev = ser; }
            var root = new Panel { BackColor = t.Window, Padding = new Padding(T.Dpi(28), T.Dpi(6), T.Dpi(20), T.Dpi(14)) }; var v = new ShotView { Dock = DockStyle.Fill, Empty = "'다시 찍기' 를 누르면 기기의 지금 화면이 여기에 보입니다" };
            var top = new Panel { Dock = DockStyle.Top, Height = T.Fh(44), BackColor = Color.Transparent }; var mode = new TSegment("보기", "요소 살피기", "눌러서 조작") { SelectedIndex = _shotMode }; bool busy = false;
            var list = new TList { Dock = DockStyle.Fill, Sortable = false, MultiSelect = false }; list.Col("요소", 230).Col("글자 · ID", 200); list.SetRowHeight(22); var info = Mono(); info.ReadOnly = true; info.Height = T.Dpi(180); info.WordWrap = true; info.ScrollBars = ScrollBars.Vertical; var infoBox = Boxed(info, DockStyle.Bottom);
            var side = new Panel { Dock = DockStyle.Right, Width = T.Dpi(400), BackColor = t.Window, Padding = new Padding(T.Dpi(14), 0, 0, 0) }; var si = new Panel { Dock = DockStyle.Fill, BackColor = t.Surface, Padding = new Padding(1) }; var guide = L.Text("", true, 360); guide.Dock = DockStyle.Fill; guide.AutoSize = false; guide.Padding = new Padding(T.Dpi(14));
            si.Controls.Add(list); si.Controls.Add(infoBox); si.Controls.Add(guide); side.Controls.Add(si); var hist = new Label { Dock = DockStyle.Bottom, Height = T.Fh(24), ForeColor = t.SubText, BackColor = Color.Transparent, TextAlign = ContentAlignment.BottomLeft };
            void Info(UiNode n) { if (n == null) { info.Text = ""; return; } info.Text = n.Class + "\r\n" + "[" + n.X + "," + n.Y + "]  " + n.W + "×" + n.H + "\r\n" + string.Join("\r\n", n.A.Where(a => a.Value.Length > 0 && a.Value != "false" && a.Key != "class" && a.Key != "bounds" && a.Key != "index").Select(a => a.Key + ": " + a.Value)) + "\r\n\r\n" + n.XPath; }
            void Tree() { v.Root = _shotUi; if (_shotUi == null) { list.SetRows(new TRow[0]); return; } list.SetRows(_shotUi.All().Skip(1).Select(n => new TRow(n, new string(' ', Math.Min(n.Depth, 24) * 2) + n.Short, n["text"].Length > 0 ? "\"" + n["text"].Replace('\n', ' ') + "\"" : n["content-desc"].Length > 0 ? n["content-desc"].Replace('\n', ' ') : n.Id.Substring(n.Id.IndexOf('/') + 1)))); }
            void Mode() { v.Inspect = _shotMode == 1; v.Drive = _shotMode == 2; list.Visible = infoBox.Visible = _shotMode == 1; guide.Visible = _shotMode != 1; v.Cursor = _shotMode == 0 ? Cursors.Default : Cursors.Hand; guide.Text = I18n.T(_shotMode == 0 ? "보호된 화면(은행 앱 · 일부 영상 앱)은 검게 나옵니다. Android 가 막는 것이라 바꿀 수 없습니다.\n\n찍은 화면은 '저장' 을 눌러야 파일로 남습니다." : "그림을 누르면 기기에서 그 자리를 누르고, 끌면 밉니다. 0.6초 이상 누르고 있으면 길게 누르기입니다.\n\n움직이는 화면을 바로 보며 조작하려면 '화면' 을 쓰세요.\n\n'매크로로 기록' 을 켜면 누른 순서가 매크로에 적힙니다."); if (_shotMode == 1 && _shotUi == null && _shotPng != null && !_demo) ReadUi(); v.Invalidate(); }
            void SetPng(byte[] b) { _shotPng = b; v.Image = Image.FromStream(new MemoryStream(b)); hist.Text = v.Image.Width + "×" + v.Image.Height + "  ·  " + Kit.Size(b.Length) + (_rec ? "  ·  ● " + I18n.F("기록 중 ({0}줄)", _recLines.Count) : ""); }
            void Snap(bool ui) { if (busy || _demo) return; busy = true; hist.Text = I18n.T("찍는 중…"); Bg(() => Adb.Screenshot(ser), b => { busy = false; _shotUi = null; v.Picked = v.Over = null; Tree(); SetPng(b); if (ui && _shotMode == 1) ReadUi(); }, ex => { busy = false; hist.Text = Msg(ex); }); }
            void ReadUi() { if (busy) return; busy = true; hist.Text = I18n.T("레이아웃을 읽는 중… (몇 초 걸립니다)"); Bg(() => { var n = Act.Ui(ser); return (n, png: Adb.Screenshot(ser)); }, r => { busy = false; _shotUi = r.n; SetPng(r.png); Tree(); hist.Text += "  ·  " + I18n.F("요소 {0}개", r.n.All().Count() - 1); }, ex => { busy = false; hist.Text = Msg(ex); }); }
            mode.SelectedIndexChanged += (s, e) => { _shotMode = mode.SelectedIndex; Mode(); }; v.Pick += n => { Info(n); var i = list.Rows.ToList().FindIndex(r => r.Tag == n); if (i >= 0) { list.SelectedIndices.Clear(); list.SelectedIndices.Add(i); list.EnsureVisible(i); } }; list.SelectedIndexChanged += (s, e) => { var n = list.SelectedRows.FirstOrDefault()?.Tag as UiNode; if (n != null) { v.Picked = n; v.Invalidate(); Info(n); } };
            list.RowMenu = r => { var n = (UiNode)r.Tag; return MakeMenu(("기기에서 누르기", () => { Bg(() => Act.Tap(ser, n.X + n.W / 2, n.Y + n.H / 2), () => Later(700, () => Snap(true))); }), ("XPath 복사", () => Copy(n.XPath)), ("ID 복사", () => Copy(n.Id)), ("글자 복사", () => Copy(n["text"]))); };
            v.Gesture += (a, b, ms) =>
            {
                if (_demo) return; bool move = Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y) > 24; string line = move ? "swipe " + a.X + " " + a.Y + " " + b.X + " " + b.Y + " " + Math.Max(80, Math.Min(3000, ms)) : ms > 600 ? "long " + a.X + " " + a.Y + " " + ms : "tap " + a.X + " " + a.Y;
                if (_rec) { if (_recLines.Count > 0) _recLines.Add("sleep " + Math.Min(10, Math.Round((DateTime.Now - _recAt).TotalSeconds, 1)).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)); _recLines.Add(line); _recAt = DateTime.Now; }
                Bg(() => { if (move) Act.Swipe(ser, a.X, a.Y, b.X, b.Y, Math.Max(80, Math.Min(3000, ms))); else if (ms > 600) Act.Swipe(ser, a.X, a.Y, a.X, a.Y, ms); else Act.Tap(ser, a.X, a.Y); }, () => Later(450, () => Snap(false)));
            };
            void Later(int ms, Action a) { int g = _gen; var w = new Timer { Interval = ms }; w.Tick += (s, e) => { w.Dispose(); if (g == _gen) a(); }; w.Start(); }
            var rec = new TCheck("매크로로 기록") { Checked = _rec, Margin = new Padding(T.Dpi(8), T.Dpi(6), 0, 0) }; rec.CheckedChanged += (s, e) => { if (rec.Checked) { _rec = true; _recLines.Clear(); if (_shotMode != 2) mode.SelectedIndex = 2; } else { _rec = false; if (_recLines.Count > 0) { _macroText = "# " + DateTime.Now.ToString("yyyy-MM-dd HH:mm") + "\r\n" + string.Join("\r\n", _recLines); _macroName = ""; ShowPage("macro"); } } };
            TButton more = null; more = Btn("더보기", BtnKind.Ghost, "\uE712", () => Menu(more, ("그림 복사", () => { if (v.Image != null) try { Clipboard.SetImage(v.Image); Say("복사했습니다."); } catch { } }), ("3초 뒤에 찍기", () => { Say("3초 뒤에 찍습니다."); Later(3000, () => Snap(true)); }), ("레이아웃 저장 (XML)…", () => { if (_shotMode != 1) mode.SelectedIndex = 1; Bg(() => System.Text.Encoding.UTF8.GetString(Adb.Exec(ser, "uiautomator dump /dev/tty")), x => { int i = x.IndexOf("<?xml"), j = x.LastIndexOf('>'); if (i < 0) { Say("이 화면의 레이아웃은 읽을 수 없습니다.", true); return; } using (var f = new SaveFileDialog { Filter = "XML|*.xml", FileName = "layout.xml" }) if (f.ShowDialog(this) == DialogResult.OK) { File.WriteAllText(f.FileName, x.Substring(i, j - i + 1)); Say("저장했습니다."); } }); }), ("저장 폴더 열기", () => { Directory.CreateDirectory(MirrorSession.ShotDir); Kit.Open(MirrorSession.ShotDir); }), ("저장 폴더 바꾸기…", () => { var p = AskFolder(this, "캡처를 저장할 폴더", MirrorSession.ShotDir); if (p != null) Kit.Set("shot.dir", p); })));
            var l = L.Row(mode); l.Dock = DockStyle.Left; var rr = L.Row(rec, Btn("다시 찍기", BtnKind.Primary, "\uE72C", () => Snap(true)), Btn("저장", BtnKind.Normal, "\uE74E", () => { if (_shotPng == null) return; Directory.CreateDirectory(MirrorSession.ShotDir); var f = Path.Combine(MirrorSession.ShotDir, Transfer.Free(MirrorSession.ShotDir, Apps.SafeName(d.Name) + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".png")); File.WriteAllBytes(f, _shotPng); Say(I18n.F("캡처를 저장했습니다: {0}", Path.GetFileName(f))); }), more); rr.Dock = DockStyle.Right; top.Controls.Add(rr); top.Controls.Add(l);
            root.Controls.Add(v); root.Controls.Add(side); root.Controls.Add(hist); root.Controls.Add(top); if (_demo) { _shotPng = DemoShot(out _shotUi); } if (_shotPng != null) { SetPng(_shotPng); Tree(); } Mode(); if (_shotPng == null && !_demo) Snap(true); return root;
        }
    }
}
