// 터미널 화면 (xterm 의 자주 쓰는 부분): 글자 칸 · 색 · 커서 · 스크롤 영역 · 대체 화면. 그리기는 Ui\TermView.cs
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace PhoneOnPc
{
    public struct Cell { public int Ch; public int Fg, Bg; public byte At; public bool Wide, Skip; }   // 색: -1 기본, 0~255 표, 0x1000000|RGB. At: 1 굵게 2 밑줄 4 뒤집기 8 흐리게 16 기울임

    public sealed class TermScreen
    {
        public int Cols, Rows, Cx, Cy; public bool CursorOn = true, AppCursor, Bracketed, Alt; public string Title = "";
        Cell[][] _g, _main; int _mx, _my; public readonly List<Cell[]> History = new List<Cell[]>(); public int MaxHistory = 8000;
        int _top, _bot; Cell _pen; int _sx, _sy; Cell _spen; bool _wrap, _auto = true, _insert; readonly Decoder _dec = Encoding.UTF8.GetDecoder(); bool _line;   // DEC 선 글자
        /// <summary>프로그램이 물어본 것에 대한 답 (커서 위치 등)</summary>
        public Action<string> Reply = s => { };
        public TermScreen(int cols, int rows) { Cols = cols; Rows = rows; _pen = Blank(); _g = Make(cols, rows); _bot = rows - 1; }
        static Cell Blank() => new Cell { Ch = ' ', Fg = -1, Bg = -1 };
        static Cell[] Line(int n, Cell c) { var l = new Cell[n]; for (int i = 0; i < n; i++) l[i] = c; return l; }
        static Cell[][] Make(int c, int r) => Enumerable.Range(0, r).Select(_ => Line(c, Blank())).ToArray();
        Cell Empty => new Cell { Ch = ' ', Fg = -1, Bg = _pen.Bg };
        public Cell[] Row(int y) => _g[y];
        public string Text(int y) { var b = new StringBuilder(); foreach (var c in _g[y]) if (!c.Skip) b.Append(char.ConvertFromUtf32(c.Ch)); return b.ToString().TrimEnd(); }
        public string All() => string.Join("\n", Enumerable.Range(0, Rows).Select(Text)).TrimEnd();

        public void Resize(int cols, int rows)
        {
            if (cols == Cols && rows == Rows || cols < 2 || rows < 1) return;
            Cell[][] Fit(Cell[][] g, bool hist, ref int cy)
            {
                var l = g.ToList(); int cut = Math.Max(0, Math.Min(cy - rows + 1, l.Count - rows)); if (cut > 0) { if (hist) History.AddRange(l.Take(cut)); l.RemoveRange(0, cut); cy -= cut; }
                if (l.Count > rows) l.RemoveRange(rows, l.Count - rows); while (l.Count < rows) l.Add(Line(cols, Blank()));
                return l.Select(r => { if (r.Length == cols) return r; var n = Line(cols, Blank()); Array.Copy(r, n, Math.Min(cols, r.Length)); return n; }).ToArray();
            }
            _g = Fit(_g, !Alt, ref Cy); if (Alt) _main = Fit(_main, true, ref _my); Cols = cols; Rows = rows; Cx = Math.Min(Cx, cols - 1); Cy = Math.Max(0, Math.Min(Cy, rows - 1)); _top = 0; _bot = rows - 1; _wrap = false;
        }

        // ── 읽기 ──
        int _st; readonly StringBuilder _ps = new StringBuilder(); char _pre;   // 0 글자 1 ESC 2 CSI 3 OSC 4 OSC 안의 ESC 5 글자표 6 건너뛸 문자열
        public void Write(byte[] b, int n) { var c = new char[Encoding.UTF8.GetMaxCharCount(n)]; int k = _dec.GetChars(b, 0, n, c, 0); for (int i = 0; i < k; i++) { int ch = c[i]; if (char.IsHighSurrogate(c[i]) && i + 1 < k && char.IsLowSurrogate(c[i + 1])) ch = char.ConvertToUtf32(c[i], c[++i]); else if (char.IsSurrogate(c[i])) ch = 0xFFFD; Put(ch); } }
        public void Write(string s) { var b = Encoding.UTF8.GetBytes(s); Write(b, b.Length); }
        void Put(int c)
        {
            switch (_st)
            {
                case 0: if (c == 27) _st = 1; else if (c < 32 || c == 127) Ctl(c); else Print(c); return;
                case 1:
                    _st = 0; switch (c) { case '[': _st = 2; _ps.Clear(); _pre = '\0'; break; case ']': _st = 3; _ps.Clear(); break; case 'P': case '_': case '^': case 'X': _st = 6; break; case '(': case ')': case '*': case '+': _pre = (char)c; _st = 5; break; case '7': Save(); break; case '8': Load(); break; case 'D': Lf(); break; case 'E': Cx = 0; Lf(); break; case 'M': if (Cy == _top) Down(1); else if (Cy > 0) Cy--; break; case 'c': Reset(); break; }
                    return;
                case 2: if (c >= '0' && c <= '9' || c == ';' || c == ':') _ps.Append((char)c); else if (c == '?' || c == '>' || c == '<' || c == '=') _pre = (char)c; else if (c >= 0x40 && c <= 0x7E) { _st = 0; Csi((char)c); } else if (c == 27) _st = 1; else if (c < 32) Ctl(c); else _pre = (char)c; return;
                case 3: if (c == 7) { Osc(); _st = 0; } else if (c == 27) _st = 4; else if (_ps.Length < 4000) _ps.Append(char.ConvertFromUtf32(c)); return;
                case 4: if (c == '\\') Osc(); _st = 0; return;
                case 5: if (_pre == '(') _line = c == '0'; _st = 0; return;
                case 6: if (c == 7) _st = 0; else if (c == 27) _st = 4; return;
            }
        }
        void Osc() { var s = _ps.ToString(); _ps.Clear(); if (s.StartsWith("0;") || s.StartsWith("2;")) Title = s.Substring(2); }
        void Ctl(int c) { switch (c) { case 8: if (Cx > 0) Cx--; _wrap = false; break; case 9: Cx = Math.Min(Cols - 1, (Cx / 8 + 1) * 8); break; case 10: case 11: case 12: Lf(); break; case 13: Cx = 0; _wrap = false; break; } }
        const string Dec = "◆▒␉␌␍␊°±␤␋┘┐┌└┼⎺⎻─⎼⎽├┤┴┬│≤≥π≠£·";
        public static bool IsWide(int c) => c >= 0x1100 && (c <= 0x115F || c >= 0x2E80 && c <= 0xA4CF && c != 0x303F || c >= 0xAC00 && c <= 0xD7A3 || c >= 0xF900 && c <= 0xFAFF || c >= 0xFE30 && c <= 0xFE6F || c >= 0xFF00 && c <= 0xFF60 || c >= 0xFFE0 && c <= 0xFFE6 || c >= 0x1F300 && c <= 0x1FAFF || c >= 0x20000 && c <= 0x3FFFD);
        static bool Zero(int c) => c >= 0x300 && c <= 0x36F || c == 0x200B || c == 0x200D || c >= 0xFE00 && c <= 0xFE0F;
        void Print(int c)
        {
            if (Zero(c)) return; if (_line && c >= 0x60 && c < 0x60 + Dec.Length) c = Dec[c - 0x60]; bool w = IsWide(c); int n = w ? 2 : 1;
            if (_wrap || Cx + n > Cols) { if (_auto) { Cx = 0; Lf(); } else Cx = Cols - n; _wrap = false; }
            var r = _g[Cy]; if (_insert) { Array.Copy(r, Cx, r, Math.Min(Cols, Cx + n), Math.Max(0, Cols - Cx - n)); } Break(r, Cx); if (w) Break(r, Cx + 1); if (Cx + n < Cols && r[Cx + n].Skip) r[Cx + n] = Empty;
            var p = _pen; p.Ch = c; p.Wide = w; p.Skip = false; r[Cx] = p; if (w) { p.Ch = ' '; p.Wide = false; p.Skip = true; r[Cx + 1] = p; }
            Cx += n; if (Cx >= Cols) { Cx = Cols - 1; _wrap = true; }
        }
        void Break(Cell[] r, int x) { if (r[x].Skip && x > 0) { var c = r[x - 1]; c.Ch = ' '; c.Wide = false; r[x - 1] = c; } }
        void Lf() { _wrap = false; if (Cy == _bot) UpBy(1); else if (Cy < Rows - 1) Cy++; }
        void UpBy(int n) { for (; n > 0; n--) { var l = _g[_top]; if (_top == 0 && !Alt) { History.Add(l); if (History.Count > MaxHistory) History.RemoveRange(0, MaxHistory / 8); } Array.Copy(_g, _top + 1, _g, _top, _bot - _top); _g[_bot] = Line(Cols, Empty); } }
        void Down(int n) { for (; n > 0; n--) { Array.Copy(_g, _top, _g, _top + 1, _bot - _top); _g[_top] = Line(Cols, Empty); } }
        void Save() { _sx = Cx; _sy = Cy; _spen = _pen; } void Load() { Cx = Math.Min(_sx, Cols - 1); Cy = Math.Min(_sy, Rows - 1); _pen = _spen.Ch == 0 ? Blank() : _spen; _wrap = false; }
        void Reset() { _pen = Blank(); _g = Make(Cols, Rows); Cx = Cy = 0; _top = 0; _bot = Rows - 1; Alt = AppCursor = Bracketed = _line = _insert = _wrap = false; CursorOn = _auto = true; }
        void Fill(int y, int a, int b) { var r = _g[y]; for (int i = Math.Max(0, a); i < Math.Min(Cols, b); i++) r[i] = Empty; }
        void Csi(char f)
        {
            var p = _ps.ToString().Split(';').Select(s => { int c = s.IndexOf(':'); return int.TryParse(c >= 0 ? s.Substring(0, c) : s, out var v) ? v : -1; }).ToArray(); int A(int i, int d) => i < p.Length && p[i] > 0 ? p[i] : d; int n = A(0, 1);
            if (_pre == '?') { if (f == 'h' || f == 'l') foreach (int m in p) Mode(m, f == 'h'); return; }
            if (_pre == '>') { if (f == 'c') Reply("\x1b[>0;10;0c"); return; }
            if (_pre != '\0') return; if (f != 'm') _wrap = false;
            switch (f)
            {
                case 'A': Cy = Math.Max(Cy >= _top ? _top : 0, Cy - n); break; case 'B': case 'e': Cy = Math.Min(Cy <= _bot ? _bot : Rows - 1, Cy + n); break; case 'C': case 'a': Cx = Math.Min(Cols - 1, Cx + n); break; case 'D': Cx = Math.Max(0, Cx - n); break; case 'E': Cx = 0; Cy = Math.Min(_bot, Cy + n); break; case 'F': Cx = 0; Cy = Math.Max(_top, Cy - n); break;
                case 'G': case '`': Cx = Math.Min(Cols, n) - 1; break; case 'd': Cy = Math.Min(Rows, n) - 1; break; case 'H': case 'f': Cy = Math.Min(Rows, n) - 1; Cx = Math.Min(Cols, A(1, 1)) - 1; break;
                case 'J': { int m = Math.Max(0, p[0]); if (m == 0) { Fill(Cy, Cx, Cols); for (int y = Cy + 1; y < Rows; y++) Fill(y, 0, Cols); } else if (m == 1) { for (int y = 0; y < Cy; y++) Fill(y, 0, Cols); Fill(Cy, 0, Cx + 1); } else { for (int y = 0; y < Rows; y++) Fill(y, 0, Cols); if (m == 3) History.Clear(); } break; }
                case 'K': { int m = Math.Max(0, p[0]); Fill(Cy, m == 0 ? Cx : 0, m == 1 ? Cx + 1 : Cols); break; }
                case 'L': if (Cy >= _top && Cy <= _bot) { int t = _top; _top = Cy; Down(Math.Min(n, _bot - Cy + 1)); _top = t; } break; case 'M': if (Cy >= _top && Cy <= _bot) { int t = _top; _top = Cy; bool a = Alt; Alt = true; UpBy(Math.Min(n, _bot - Cy + 1)); Alt = a; _top = t; } break;
                case 'P': { var r = _g[Cy]; n = Math.Min(n, Cols - Cx); Array.Copy(r, Cx + n, r, Cx, Cols - Cx - n); Fill(Cy, Cols - n, Cols); break; } case '@': { var r = _g[Cy]; n = Math.Min(n, Cols - Cx); Array.Copy(r, Cx, r, Cx + n, Cols - Cx - n); Fill(Cy, Cx, Cx + n); break; } case 'X': Fill(Cy, Cx, Cx + n); break;
                case 'S': UpBy(Math.Min(n, Rows)); break; case 'T': Down(Math.Min(n, Rows)); break; case 'r': _top = A(0, 1) - 1; _bot = Math.Min(Rows, A(1, Rows)) - 1; if (_top >= _bot) { _top = 0; _bot = Rows - 1; } Cx = Cy = 0; break;
                case 's': Save(); break; case 'u': Load(); break; case 'h': if (p[0] == 4) _insert = true; break; case 'l': if (p[0] == 4) _insert = false; break; case 'n': if (p[0] == 6) Reply("\x1b[" + (Cy + 1) + ";" + (Cx + 1) + "R"); else if (p[0] == 5) Reply("\x1b[0n"); break; case 'c': Reply("\x1b[?1;2c"); break; case 'm': Sgr(p); break;
            }
        }
        void Mode(int m, bool on)
        {
            switch (m)
            {
                case 1: AppCursor = on; break; case 7: _auto = on; break; case 25: CursorOn = on; break; case 2004: Bracketed = on; break; case 1048: if (on) Save(); else Load(); break;
                case 47: case 1047: case 1049: if (on == Alt) break; if (on) { _mx = Cx; _my = Cy; _main = _g; _g = Make(Cols, Rows); Alt = true; Cx = Cy = 0; } else { _g = _main; _main = null; Alt = false; Cx = Math.Min(_mx, Cols - 1); Cy = Math.Min(_my, Rows - 1); } _top = 0; _bot = Rows - 1; break;
            }
        }
        void Sgr(int[] p)
        {
            for (int i = 0; i < p.Length; i++)
            {
                int v = Math.Max(0, p[i]); int Color() { if (i + 2 < p.Length && p[i + 1] == 5) { i += 2; return Math.Max(0, Math.Min(255, p[i])); } if (i + 4 < p.Length && p[i + 1] == 2) { i += 4; return 0x1000000 | (p[i - 2] & 255) << 16 | (p[i - 1] & 255) << 8 | p[i] & 255; } return -1; }
                if (v == 0) _pen = Blank(); else if (v == 1) _pen.At |= 1; else if (v == 2) _pen.At |= 8; else if (v == 3) _pen.At |= 16; else if (v == 4) _pen.At |= 2; else if (v == 7) _pen.At |= 4; else if (v == 22) _pen.At &= 0xF6; else if (v == 23) _pen.At &= 0xEF; else if (v == 24) _pen.At &= 0xFD; else if (v == 27) _pen.At &= 0xFB;
                else if (v >= 30 && v <= 37) _pen.Fg = v - 30; else if (v == 38) _pen.Fg = Color(); else if (v == 39) _pen.Fg = -1; else if (v >= 40 && v <= 47) _pen.Bg = v - 40; else if (v == 48) _pen.Bg = Color(); else if (v == 49) _pen.Bg = -1; else if (v >= 90 && v <= 97) _pen.Fg = v - 82; else if (v >= 100 && v <= 107) _pen.Bg = v - 92;
            }
        }
    }
}
