// 파일: 기기 폴더 보기 · 올리기 · 받기 · 끌어다 놓기(양쪽) · 미리 보기 · 이름 바꾸기 · 지우기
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
    public sealed partial class MainForm
    {
        static string _dir = "/sdcard"; static readonly Stack<string> _back = new Stack<string>(); static bool _hidden, _preview = true;
        static List<string> _clip; static bool _cut; static string _clipDev;
        TList _fl; Label _fsum; List<RFile> _files = new List<RFile>(); TInput _path; Action<RFile> _showPreview;
        static readonly (string name, string path)[] Places = { ("내부 저장소", "/sdcard"), ("다운로드", "/sdcard/Download"), ("사진 · 영상", "/sdcard/DCIM"), ("캡처", "/sdcard/Pictures/Screenshots"), ("문서", "/sdcard/Documents"), ("음악", "/sdcard/Music"), ("앱 데이터", "/sdcard/Android/data"), ("SD 카드 · USB", "/storage"), ("임시 폴더", "/data/local/tmp"), ("맨 위 (/)", "/") };

        Control BuildFiles()
        {
            var d = Dev; if (d == null) return EmptyFill("파일"); _bar.Visible = true; _shownDev = d.Serial + "/" + d.Loaded; var t = T.Cur;
            var root = new Panel { BackColor = t.Window, Padding = new Padding(T.Dpi(28), T.Dpi(6), T.Dpi(20), T.Dpi(14)) };

            var top = new Panel { Dock = DockStyle.Top, Height = T.Fh(40), BackColor = Color.Transparent };
            var nav = L.Row(Ico("\uE72B", "뒤로", () => { if (_back.Count > 0) Go(_back.Pop(), false); }), Ico("\uE74A", "위 폴더로", () => Go(Up(_dir))), Ico("\uE72C", "새로 고침 (F5)", () => Go(_dir, false))); nav.Dock = DockStyle.Left;
            TButton place = null; place = Btn("바로 가기", BtnKind.Ghost, "\uE838", () => Menu(place, Places.Select(p => (p.name, (Action)(() => Go(p.path)))).ToArray())); var pl = L.Row(place); pl.Dock = DockStyle.Right; pl.Padding = new Padding(T.Dpi(6), 0, 0, 0);
            _path = new TInput(300) { Dock = DockStyle.Fill, Text = _dir }; _path.Box.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Go(_path.Text.Trim().Length == 0 ? "/" : _path.Text.Trim()); } };
            var pp = new Panel { Dock = DockStyle.Fill, Padding = new Padding(T.Dpi(4), 0, 0, 0), BackColor = Color.Transparent }; pp.Controls.Add(_path); top.Controls.Add(pp); top.Controls.Add(pl); top.Controls.Add(nav);

            var act = L.Row(Btn("올리기", BtnKind.Primary, "\uE898", PickPush), Btn("받기", BtnKind.Normal, "\uE896", () => PullSel(null)), Btn("새 폴더", BtnKind.Normal, "\uE8F4", NewFolder), Btn("이름 바꾸기", BtnKind.Normal, "\uE8AC", RenameFile), Btn("지우기", BtnKind.Normal, "\uE74D", DeleteSel)); act.Dock = DockStyle.Left;
            var ck = new TCheck("숨은 파일") { Checked = _hidden }; ck.CheckedChanged += (s, e) => { _hidden = ck.Checked; FillFiles(); }; var pv = new TCheck("미리 보기") { Checked = _preview }; pv.CheckedChanged += (s, e) => { _preview = pv.Checked; RefreshPage(); }; var opt = L.Row(ck, pv); foreach (Control x in opt.Controls) x.Margin = new Padding(0, T.Dpi(6), T.Dpi(10), 0); opt.Dock = DockStyle.Right;
            var tools = new Panel { Dock = DockStyle.Top, Height = T.Fh(42), BackColor = Color.Transparent }; tools.Controls.Add(opt); tools.Controls.Add(act);
            _fsum = new Label { Dock = DockStyle.Bottom, Height = T.Fh(24), ForeColor = t.SubText, BackColor = Color.Transparent, TextAlign = ContentAlignment.BottomLeft, AutoEllipsis = true };

            _fl = new TList { Dock = DockStyle.Fill, AllowDrop = true }; _fl.Col("이름", 240).Col("크기", 80, 1).Col("바꾼 날", 128).Col("종류", 64).Col("권한", 110); _fl.SetRowHeight(28);
            _fl.IconPainter = (g, r, row) => { var x = (RFile)row.Tag; using (var ft = new Font("Segoe MDL2 Assets", T.Pt(11f))) TextRenderer.DrawText(g, x.IsDir || x.LinkDir ? "\uE8D5" : Kind(x.Name).icon, ft, r, x.IsDir || x.LinkDir ? t.Accent : t.SubText, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding); };
            _fl.RowActivated += r => { var x = (RFile)r.Tag; if (x.IsDir || x.LinkDir || x.IsLink) Go(x.Path); else OpenFile(x); };
            _fl.RowMenu = r => FileMenu((RFile)r.Tag); _fl.SelectedIndexChanged += (s, e) => { var l = Sel(); Summary(); _showPreview?.Invoke(l.Count == 1 ? l[0] : null); };
            _fl.KeyDown += (s, e) => { if (e.KeyCode == Keys.Delete) DeleteSel(); else if (e.KeyCode == Keys.F2) RenameFile(); else if (e.KeyCode == Keys.Back) Go(Up(_dir)); else if (e.Control && e.KeyCode == Keys.C) ClipFiles(false); else if (e.Control && e.KeyCode == Keys.X) ClipFiles(true); else if (e.Control && e.KeyCode == Keys.V) PasteFiles(); };
            _fl.DragEnter += (s, e) => e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) && !_dragOut ? DragDropEffects.Copy : DragDropEffects.None; _fl.DragDrop += (s, e) => { if (e.Data.GetData(DataFormats.FileDrop) is string[] f) BeginInvoke(new Action(() => PushHere(f))); };
            _fl.ItemDrag += (s, e) => DragOut();
            var body = new Panel { Dock = DockStyle.Fill, BackColor = t.Surface, Padding = new Padding(1) }; body.Controls.Add(_fl);

            root.Controls.Add(body); if (_preview) root.Controls.Add(PreviewPane()); else _showPreview = null; root.Controls.Add(_fsum); root.Controls.Add(tools); root.Controls.Add(top);
            if (_demo) { _files = DemoFiles(); FillFiles(); } else Go(_dir, false); return root;
        }
        IconBtn Ico(string icon, string tip, Action a) { var b = new IconBtn(icon) { Margin = new Padding(0, 0, T.Dpi(2), 0), Size = new Size(T.Dpi(34), T.Fh(32)), AccessibleName = I18n.T(tip) }; b.Click += (s, e) => a(); new ToolTip().SetToolTip(b, I18n.T(tip)); return b; }
        static string Up(string p) { p = p.TrimEnd('/'); int i = p.LastIndexOf('/'); return i <= 0 ? "/" : p.Substring(0, i); }
        static (string icon, string name, char kind) Kind(string n)
        {
            switch (Path.GetExtension(n).ToLowerInvariant())
            {
                case ".jpg": case ".jpeg": case ".png": case ".gif": case ".webp": case ".bmp": case ".heic": case ".dng": case ".avif": return ("\uE8B9", "그림", 'i');
                case ".mp4": case ".mkv": case ".webm": case ".mov": case ".avi": case ".3gp": case ".ts": return ("\uE8B2", "영상", 'v');
                case ".mp3": case ".m4a": case ".flac": case ".ogg": case ".opus": case ".wav": case ".aac": case ".amr": return ("\uE8D6", "소리", 'a');
                case ".apk": case ".xapk": case ".apkm": case ".apks": return ("\uE71D", "앱", 'p');
                case ".zip": case ".7z": case ".rar": case ".tar": case ".gz": case ".xz": case ".zst": return ("\uE7B8", "압축", 'z');
                case ".txt": case ".log": case ".json": case ".xml": case ".csv": case ".md": case ".ini": case ".conf": case ".prop": case ".sh": case ".html": case ".js": case ".css": case ".kt": case ".java": case ".py": case ".yml": case ".yaml": case ".cfg": case ".srt": return ("\uE8A5", "글", 't');
                case ".pdf": case ".doc": case ".docx": case ".hwp": case ".hwpx": case ".xls": case ".xlsx": case ".ppt": case ".pptx": return ("\uE8A5", "문서", 'd');
                default: return ("\uE7C3", "파일", 'f');
            }
        }
        List<RFile> Sel() => _fl == null ? new List<RFile>() : _fl.SelectedRows.Select(r => (RFile)r.Tag).ToList();

        void Go(string dir, bool push = true)
        {
            if (_demo) return; var s = S; if (s == null) return; if (dir != "/") dir = dir.TrimEnd('/');
            Bg(() =>
            {
                using (var y = new AdbSync(s))
                {
                    var st = y.Stat(dir); if (!st.Exists && dir != "/") { var r = Adb.Shell(s, "ls -d " + Adb.Q(dir)); throw new AdbException(r.Ok ? "Permission denied" : r.All); }
                    if (!st.IsDir && dir != "/") throw new AdbException(I18n.T("폴더가 아닙니다."), "");
                    var l = y.List(dir + (dir == "/" ? "" : "/")); foreach (var x in l) { x.Path = AdbSync.Join(dir, x.Name); if (x.IsLink) { var to = y.Stat(x.Path); x.LinkDir = to.IsDir; if (!to.IsDir) x.Size = to.Size; } }
                    if (l.Count == 0) { var r = Adb.Shell(s, "ls -A " + Adb.Q(dir)); if (!r.Ok && r.Err.Contains("Permission denied")) throw new AdbException("Permission denied"); foreach (var n in r.Out.Split('\n').Where(n => n.Length > 0)) l.Add(new RFile { Name = n, Path = AdbSync.Join(dir, n), Mode = 0x4000, LinkDir = true }); }
                    return l;
                }
            }, l => { if (push && _dir != dir) _back.Push(_dir); _dir = dir; _path.Text = dir; _files = l; FillFiles(); });
        }
        void FillFiles()
        {
            if (_fl == null || _fl.IsDisposed) return; var l = _files.Where(x => _hidden || !x.Name.StartsWith(".")).OrderBy(x => x.IsDir || x.LinkDir ? 0 : 1).ThenBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            _fl.SetRows(l.Select(x => { bool dr = x.IsDir || x.LinkDir; return new TRow(x, x.Name, dr ? "" : Kit.Size(x.Size), x.Time.Year < 1975 ? "" : x.Time.ToString("yyyy-MM-dd HH:mm"), I18n.T(dr ? "폴더" : Kind(x.Name).name) + (x.IsLink ? " →" : ""), x.Perm).K((dr ? "0" : "1") + x.Name.ToLowerInvariant(), dr ? -1L : x.Size, x.Time, (dr ? "0" : "1") + Kind(x.Name).name, x.Perm); })); Summary();
        }
        void Summary() { var s = Sel(); int hid = _files.Count(x => x.Name.StartsWith(".")); _fsum.Text = s.Count > 0 ? I18n.F("{0}개 고름", s.Count) + "  ·  " + Kit.Size(s.Where(x => !x.IsDir).Sum(x => x.Size)) : I18n.F("{0}개", _files.Count - (_hidden ? 0 : hid)) + (hid > 0 && !_hidden ? "  ·  " + I18n.F("숨은 파일 {0}개", hid) : "") + "     " + I18n.T("탐색기에서 끌어다 놓으면 올라가고, 여기서 탐색기로 끌면 받아집니다"); }

        ContextMenuStrip FileMenu(RFile x)
        {
            var i = new List<(string, Action)>(); if (x.IsDir || x.LinkDir) i.Add(("열기", () => Go(x.Path))); else { i.Add(("PC 에서 열기", () => OpenFile(x))); i.Add(("기기에서 열기", () => OpenOnDevice(x))); if (Kind(x.Name).kind == 'p' && x.Name.EndsWith(".apk")) i.Add(("이 기기에 설치", () => InstallRemote(x))); }
            i.Add(("받기…", () => PullSel(null))); i.Add((null, null)); i.Add(("잘라 내기", () => ClipFiles(true))); i.Add(("복사", () => ClipFiles(false))); i.Add(("붙여 넣기", _clip != null && _clipDev == S ? (Action)PasteFiles : null)); i.Add((null, null)); i.Add(("이름 바꾸기", RenameFile)); i.Add(("경로 복사", () => { Copy(string.Join("\r\n", Sel().Select(f => f.Path))); Say("복사했습니다."); })); i.Add(("크기 재기", () => Measure())); i.Add(("지우기…", DeleteSel)); return MakeMenu(i.ToArray());
        }
        void Do(string cmd, string ok) { var s = S; Bg(() => Adb.Sh(s, cmd, 120000), _ => { if (ok != null) Say(ok); Go(_dir, false); }, ex => { Error(ex); Go(_dir, false); }); }
        void NewFolder() { var n = Dialogs.Input(this, "새 폴더 이름", "", I18n.T("새 폴더")); if (string.IsNullOrWhiteSpace(n)) return; if (n.Contains("/")) { Say("이름에 / 는 쓸 수 없습니다.", true); return; } Do("mkdir " + Adb.Q(AdbSync.Join(_dir, n.Trim())), "폴더를 만들었습니다."); }
        void RenameFile()
        {
            var l = Sel(); if (l.Count != 1) { Say("이름을 바꿀 파일 하나를 고르세요."); return; } var n = Dialogs.Input(this, "새 이름", l[0].Name, I18n.T("이름 바꾸기")); if (string.IsNullOrWhiteSpace(n) || n == l[0].Name) return; if (n.Contains("/")) { Say("이름에 / 는 쓸 수 없습니다.", true); return; }
            var to = AdbSync.Join(_dir, n); if (_files.Any(f => f.Name == n)) { Say("같은 이름이 이미 있습니다.", true); return; } Do("mv -n " + Adb.Q(l[0].Path) + " " + Adb.Q(to), "이름을 바꿨습니다.");
        }
        void DeleteSel()
        {
            var l = Sel(); if (l.Count == 0) { Say("지울 파일을 고르세요."); return; } var names = string.Join("\n", l.Take(8).Select(x => "•  " + x.Name + (x.IsDir ? "/" : ""))) + (l.Count > 8 ? "\n…" : "");
            if (!Dialogs.Confirm(this, I18n.F("{0} 에서 {1}개를 지울까요?", Dev.Name, l.Count) + "\n\n" + names + "\n\n" + I18n.T("휴지통이 없어 되돌릴 수 없습니다."), "지우기", "취소", true)) return;
            Do("rm -rf " + string.Join(" ", l.Select(x => Adb.Q(x.Path))), I18n.F("{0}개를 지웠습니다.", l.Count));
        }
        void ClipFiles(bool cut) { var l = Sel(); if (l.Count == 0) return; _clip = l.Select(x => x.Path).ToList(); _cut = cut; _clipDev = S; Say(I18n.F(cut ? "{0}개를 잘라 냈습니다. 옮길 폴더에서 붙여 넣으세요." : "{0}개를 복사했습니다. 넣을 폴더에서 붙여 넣으세요.", l.Count)); }
        void PasteFiles() { if (_clip == null || _clipDev != S) return; var src = string.Join(" ", _clip.Select(Adb.Q)); Do((_cut ? "mv -n " : "cp -r ") + src + " " + Adb.Q(_dir + "/"), _cut ? "옮겼습니다." : "복사했습니다."); if (_cut) _clip = null; }
        void Measure() { var l = Sel(); if (l.Count == 0) return; var s = S; Say("재는 중…"); Bg(() => Adb.Shell(s, "du -sk " + string.Join(" ", l.Select(x => Adb.Q(x.Path))), 120000).Out, o => Say(I18n.F("모두 {0}", Kit.Size(Parse.LinesOf(o).Sum(x => Parse.L(x.Split('\t')[0])) * 1024)))); }

        // ── 올리기 · 받기 ──
        void PickPush() { using (var d = new OpenFileDialog { Multiselect = true, Title = I18n.T("기기에 올릴 파일") }) if (d.ShowDialog(this) == DialogResult.OK) PushHere(d.FileNames); }
        void PushHere(string[] f) => PushTo(f, _dir);
        void PushTo(string[] files, string dir)
        {
            var d = Dev; if (d == null) return; var names = files.Select(Path.GetFileName).ToList();
            if (Page == "files" && dir == _dir) { var same = _files.Where(x => names.Contains(x.Name)).Select(x => x.Name).ToList(); if (same.Count > 0 && !Dialogs.Confirm(this, I18n.F("같은 이름이 {0}개 있습니다. 덮어쓸까요?", same.Count) + "\n\n" + string.Join("\n", same.Take(6).Select(x => "•  " + x)), "덮어쓰기", "취소")) return; }
            Transfer.Sum sum = null; bool ok = Work(I18n.F("{0} 에 올리는 중", d.Name), (r, ct) => sum = Transfer.Push(d.Serial, files, dir, r, ct));
            if (Page == "files") Go(_dir, false); if (sum == null) return; if (sum.Errors.Count > 0) Dialogs.Error(this, I18n.F("{0}개를 올렸고 {1}개는 실패했습니다.", sum.Files, sum.Errors.Count) + "\n\n" + string.Join("\n", sum.Errors.Take(8))); else if (ok) Say(I18n.F("{0}개를 올렸습니다 ({1})", sum.Files, Kit.Size(sum.Bytes)));
        }
        static string PullDir => Kit.Get("pull.dir", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"));
        void PullSel(string dir)
        {
            var l = Sel(); if (l.Count == 0) { Say("받을 파일을 고르세요."); return; } dir = dir ?? AskFolder(this, "받을 폴더", PullDir); if (dir == null) return; Kit.Set("pull.dir", dir); var d = Dev; Transfer.Sum sum = null;
            bool ok = Work(I18n.F("{0} 에서 받는 중", d.Name), (r, ct) => sum = Transfer.Pull(d.Serial, l.Select(x => x.Path), dir, r, ct, true)); if (sum == null) return;
            if (sum.Errors.Count > 0) Dialogs.Error(this, I18n.F("{0}개를 받았고 {1}개는 실패했습니다.", sum.Files, sum.Errors.Count) + "\n\n" + string.Join("\n", sum.Errors.Take(8))); else if (ok) Say(I18n.F("{0}개를 받았습니다: {1}", sum.Files, dir));
        }
        /// <summary>잠깐 받을 새 폴더 (이름을 짐작할 수 없게). 켤 때와 끝낼 때 지움</summary>
        static string TempDir { get { var p = Path.Combine(Safe.TempDir, Guid.NewGuid().ToString("N")); Directory.CreateDirectory(p); return p; } }
        void OpenFile(RFile x)
        {
            if (!Safe.CanOpen(x.Name)) { Say("PC 에서 프로그램을 실행할 수도 있는 종류라 바로 열지 않습니다. '받기' 로 저장한 뒤 확인하세요.", true); return; }
            var s = S; string to = null; if (Work(I18n.T("파일을 여는 중"), (r, ct) => { var dir = TempDir; var sum = Transfer.Pull(s, new[] { x.Path }, dir, r, ct); if (sum.Errors.Count > 0) throw new AdbException(sum.Errors[0], ""); to = Directory.GetFiles(dir).First(); if (!Safe.IsMedia(to)) Safe.Mark(to); }) && to != null && Safe.CanOpen(to)) Kit.Open(to);
        }
        void OpenOnDevice(RFile x) { var s = S; Bg(() => { var id = Adb.Shell(s, "content query --uri content://media/external/file --projection _id --where \"_data='" + x.Path.Replace("/sdcard/", "/storage/emulated/0/").Replace("'", "''").Replace("\"", "") + "'\"").Out; var m = System.Text.RegularExpressions.Regex.Match(id, @"_id=(\d+)"); if (!m.Success) throw new AdbException(I18n.T("기기가 이 파일을 여는 방법을 모릅니다."), ""); return Adb.Sh(s, "am start -a android.intent.action.VIEW --grant-read-uri-permission -d content://media/external/file/" + m.Groups[1].Value); }, _ => Say("기기에서 열었습니다.")); }
        void InstallRemote(RFile x) { var d = Dev; if (!Dialogs.Confirm(this, I18n.F("{0} 을(를) {1} 에 설치할까요?", x.Name, d.Name), "설치", "취소")) return; Say("설치하는 중…"); Bg(() => { var tmp = "/data/local/tmp/phoneonpc-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".apk"; try { Adb.Sh(d.Serial, "cp " + Adb.Q(x.Path) + " " + tmp, 120000); var r = Adb.Shell(d.Serial, "pm install" + Apps.Flags(Opt(), d.Sdk) + " " + tmp, 300000); if (!r.All.Contains("Success")) throw new AdbException(r.All); } finally { Adb.Shell(d.Serial, "rm -f " + tmp); } }, () => Say(I18n.F("{0} 을(를) 설치했습니다.", x.Name)), Error, true); }

        bool _dragOut;
        /// <summary>탐색기로 끌기: 놓은 뒤에 탐색기가 읽어 가는 만큼 기기에서 바로 받음 (미리 받아 두지 않음)</summary>
        void DragOut()
        {
            var l = Sel(); if (l.Count == 0 || _demo) return; var s = S;
            Cursor = Cursors.WaitCursor; List<(RFile f, string rel)> all = null;
            try { all = System.Threading.Tasks.Task.Run(() => VirtualFiles.Expand(s, l)).Result; } catch (Exception ex) { Say(Msg(ex.GetBaseException()), true); } finally { Cursor = Cursors.Default; }
            if (all == null) return; _dragOut = true; try { DoDragDrop(new VirtualFiles(s, all), DragDropEffects.Copy); } catch (Exception ex) { Kit.Log("끌어 놓기: " + ex.Message); } finally { _dragOut = false; }
        }

        // ── 미리 보기 ──
        Control PreviewPane()
        {
            var t = T.Cur; var p = new Panel { Dock = DockStyle.Right, Width = T.Dpi(300), BackColor = t.Window, Padding = new Padding(T.Dpi(14), 0, 0, 0) };
            var inner = new Panel { Dock = DockStyle.Fill, BackColor = t.Surface, Padding = new Padding(T.Dpi(12)) }; var info = new Label { Dock = DockStyle.Bottom, Height = T.Fh(96), ForeColor = t.SubText, BackColor = t.Surface, AutoEllipsis = true };
            var pic = new PictureBox { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, BackColor = t.Surface, Visible = false }; var txt = Mono(); txt.Dock = DockStyle.Fill; txt.ReadOnly = true; txt.BorderStyle = BorderStyle.None; txt.Visible = false; var none = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, ForeColor = t.SubText, BackColor = t.Surface, Text = I18n.T("파일을 고르면 여기에 보입니다") };
            inner.Controls.Add(pic); inner.Controls.Add(txt); inner.Controls.Add(none); inner.Controls.Add(info); p.Controls.Add(inner); int n = 0;
            void Show(Control c) { foreach (var x in new Control[] { pic, txt, none }) x.Visible = x == c; }
            _showPreview = x =>
            {
                int g = ++n; var old = pic.Image; pic.Image = null; old?.Dispose(); Show(none); if (x == null) { info.Text = ""; none.Text = I18n.T("파일을 고르면 여기에 보입니다"); return; }
                info.Text = x.Name + "\n" + (x.IsDir || x.LinkDir ? I18n.T("폴더") : Kit.Size(x.Size)) + "\n" + (x.Time.Year < 1975 ? "" : x.Time.ToString("yyyy-MM-dd HH:mm:ss")) + "\n" + x.Perm; var k = Kind(x.Name).kind; none.Text = I18n.T(x.IsDir || x.LinkDir ? "폴더" : "미리 보기가 없는 파일입니다"); if (_demo) return;
                var s = S; if (k == 'i' && x.Size < 40 << 20 || (k == 't' || x.Size < 4096 && k == 'f') && x.Size > 0)
                {
                    none.Text = I18n.T("불러오는 중…");
                    Bg(() => { Thread.Sleep(180); if (g != n) return null; if (k == 'i') using (var y = new AdbSync(s)) { var m = new MemoryStream(); y.Pull(x.Path, m, got => { if (got > 48 << 20) throw new AdbException("protocol fault: bad length"); }); if (!Safe.IsPicture(m.ToArray())) return ""; return (object)Image.FromStream(new MemoryStream(m.ToArray())); } return Encoding.UTF8.GetString(Adb.Exec(s, "head -c 65536 " + Adb.Q(x.Path))); },
                        o => { if (g != n || o == null) { (o as Image)?.Dispose(); return; } if (o is Image im) { pic.Image = im; Show(pic); info.Text = info.Text.Replace("\n" + x.Perm, "\n" + im.Width + "×" + im.Height); } else { var str = (string)o; if (str.Length == 0 || str.IndexOf('\0') >= 0) { none.Text = I18n.T("미리 보기가 없는 파일입니다"); return; } txt.Text = str.Replace("\r\n", "\n").Replace("\n", "\r\n"); Show(txt); } }, ex => { if (g == n) none.Text = I18n.T("미리 볼 수 없는 파일입니다"); });
                }
            };
            return p;
        }
    }
}
