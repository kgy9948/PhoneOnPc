// 탐색기로 끌어 놓을 때 넘기는 '아직 받지 않은 파일들' (FileGroupDescriptorW + FileContents). 탐색기가 읽을 때 기기에서 바로 흘려 보냄
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using IDataObject = System.Runtime.InteropServices.ComTypes.IDataObject;
using STATSTG = System.Runtime.InteropServices.ComTypes.STATSTG;

namespace PhoneOnPc
{
    public sealed class VirtualFiles : IDataObject, VirtualFiles.IAsync
    {
        [ComImport, Guid("3D8B0590-F691-11d2-8EA9-006097DF5BD4"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IAsync { void SetAsyncMode([MarshalAs(UnmanagedType.Bool)] bool b); void GetAsyncMode([MarshalAs(UnmanagedType.Bool)] out bool b); void StartOperation(IBindCtx c); void InOperation([MarshalAs(UnmanagedType.Bool)] out bool b); void EndOperation(int hr, IBindCtx c, uint e); }
        bool _async = true, _in; void IAsync.SetAsyncMode(bool b) => _async = b; void IAsync.GetAsyncMode(out bool b) => b = _async; void IAsync.StartOperation(IBindCtx c) => _in = true; void IAsync.InOperation(out bool b) => b = _in; void IAsync.EndOperation(int hr, IBindCtx c, uint e) => _in = false;

        readonly string _s; readonly List<(RFile f, string rel)> _l;
        static readonly short Desc = (short)DataFormats.GetFormat("FileGroupDescriptorW").Id, Cont = (short)DataFormats.GetFormat("FileContents").Id;
        public VirtualFiles(string serial, List<(RFile f, string rel)> l) { _s = serial; _l = l; }
        /// <summary>폴더 안까지 펼침 (최대 5만 개)</summary>
        public static List<(RFile f, string rel)> Expand(string serial, List<RFile> top)
        {
            var r = new List<(RFile, string)>(); using (var y = new AdbSync(serial)) { void Add(RFile f, string rel) { if (r.Count > 50000 || rel.Length > 250) return; if (f.IsDir) { r.Add((f, rel)); foreach (var k in y.List(f.Path)) Add(k, rel + "\\" + Clean(k.Name)); } else if (f.IsFile || f.IsLink) r.Add((f, rel)); } foreach (var f in top) Add(f, Clean(f.Name)); } return r;
        }
        static string Clean(string n) => Safe.FileName(n);

        byte[] Descriptor()
        {
            var m = new MemoryStream(); var w = new BinaryWriter(m); w.Write(_l.Count);
            foreach (var (f, rel) in _l)
            {
                bool dir = f.IsDir; w.Write(0x4 | 0x20 | (dir ? 0 : 0x40) | 0x4000); w.Write(new byte[16 + 8 + 8]);   // 특성 · 바꾼 날 · 크기 · 진행 창
                w.Write(dir ? 0x10 : 0x80); w.Write(0L); w.Write(0L); long t; try { t = f.Time.ToFileTimeUtc(); } catch { t = 0; } w.Write(t); w.Write((int)(f.Size >> 32)); w.Write((int)(f.Size & 0xFFFFFFFF));
                var n = new byte[520]; var b = Encoding.Unicode.GetBytes(rel); Array.Copy(b, n, Math.Min(b.Length, 518)); w.Write(n);
            }
            return m.ToArray();
        }
        [DllImport("kernel32.dll")] static extern IntPtr GlobalAlloc(uint f, UIntPtr n); [DllImport("kernel32.dll")] static extern IntPtr GlobalLock(IntPtr h); [DllImport("kernel32.dll")] static extern bool GlobalUnlock(IntPtr h);

        public void GetData(ref FORMATETC f, out STGMEDIUM m)
        {
            m = new STGMEDIUM();
            if (f.cfFormat == Desc && (f.tymed & TYMED.TYMED_HGLOBAL) != 0) { var b = Descriptor(); var h = GlobalAlloc(0x42, (UIntPtr)b.Length); Marshal.Copy(b, 0, GlobalLock(h), b.Length); GlobalUnlock(h); m.tymed = TYMED.TYMED_HGLOBAL; m.unionmember = h; return; }
            if (f.cfFormat == Cont && (f.tymed & TYMED.TYMED_ISTREAM) != 0 && f.lindex >= 0 && f.lindex < _l.Count) { m.tymed = TYMED.TYMED_ISTREAM; m.unionmember = Marshal.GetComInterfaceForObject(new PullStream(_s, _l[f.lindex].f), typeof(IStream)); return; }
            Marshal.ThrowExceptionForHR(unchecked((int)0x80040064));
        }
        public int QueryGetData(ref FORMATETC f) => f.cfFormat == Desc && (f.tymed & TYMED.TYMED_HGLOBAL) != 0 || f.cfFormat == Cont && (f.tymed & TYMED.TYMED_ISTREAM) != 0 ? 0 : unchecked((int)0x80040064);
        public IEnumFORMATETC EnumFormatEtc(DATADIR d) { if (d != DATADIR.DATADIR_GET) throw new NotImplementedException(); return new En(new[] { Fe(Desc, TYMED.TYMED_HGLOBAL), Fe(Cont, TYMED.TYMED_ISTREAM) }); }
        static FORMATETC Fe(short c, TYMED t) => new FORMATETC { cfFormat = c, tymed = t, lindex = -1, dwAspect = DVASPECT.DVASPECT_CONTENT };
        public void GetDataHere(ref FORMATETC f, ref STGMEDIUM m) => throw new NotImplementedException();
        public int GetCanonicalFormatEtc(ref FORMATETC i, out FORMATETC o) { o = i; return 0x00040130; }
        public void SetData(ref FORMATETC f, ref STGMEDIUM m, bool r) { }   // 탐색기가 놓은 결과를 알려 줌 (쓰지 않음)
        public int DAdvise(ref FORMATETC f, ADVF a, IAdviseSink s, out int c) { c = 0; return unchecked((int)0x80040003); }
        public void DUnadvise(int c) => throw new NotImplementedException(); public int EnumDAdvise(out IEnumSTATDATA e) { e = null; return unchecked((int)0x80040003); }

        sealed class En : IEnumFORMATETC
        {
            readonly FORMATETC[] _f; int _i; public En(FORMATETC[] f) => _f = f;
            public int Next(int n, FORMATETC[] r, int[] got) { int k = 0; while (k < n && _i < _f.Length) r[k++] = _f[_i++]; if (got != null && got.Length > 0) got[0] = k; return k == n ? 0 : 1; }
            public int Skip(int n) { _i += n; return _i <= _f.Length ? 0 : 1; } public int Reset() { _i = 0; return 0; } public void Clone(out IEnumFORMATETC e) => e = new En(_f) { _i = _i };
        }

        /// <summary>읽는 만큼 기기에서 받아 오는 스트림. 받는 쪽은 따로 스레드 (작은 파이프로 이어 메모리를 쓰지 않음)</summary>
        public sealed class PullStream : IStream
        {
            readonly string _s; readonly RFile _f; long _pos; System.IO.Pipes.AnonymousPipeServerStream _r; Stream _w; Thread _t; Exception _err;
            public PullStream(string s, RFile f) { _s = s; _f = f; }
            void Start() { if (_t != null) return; var sv = new System.IO.Pipes.AnonymousPipeServerStream(System.IO.Pipes.PipeDirection.In, HandleInheritability.None, 1 << 20); _w = new System.IO.Pipes.AnonymousPipeClientStream(System.IO.Pipes.PipeDirection.Out, sv.ClientSafePipeHandle); _r = sv; _t = new Thread(() => { try { using (var y = new AdbSync(_s)) y.Pull(_f.Path, _w); } catch (Exception ex) { _err = ex; } finally { try { _w.Dispose(); } catch { } } }) { IsBackground = true }; _t.Start(); }
            public void Read(byte[] pv, int cb, IntPtr got) { Start(); int n = 0; while (n < cb) { int k = _r.Read(pv, n, cb - n); if (k <= 0) break; n += k; } if (_err != null && n == 0) throw new IOException(_err.Message); _pos += n; if (got != IntPtr.Zero) Marshal.WriteInt32(got, n); }
            public void Seek(long m, int o, IntPtr p) { long to = o == 0 ? m : o == 1 ? _pos + m : _f.Size + m; if (to != _pos) { if (_t != null || to != 0) throw new COMException("seek", unchecked((int)0x80030001)); _pos = to; } if (p != IntPtr.Zero) Marshal.WriteInt64(p, _pos); }
            public void Stat(out STATSTG s, int f) { s = new STATSTG { type = 2, cbSize = _f.Size, pwcsName = (f & 1) == 0 ? _f.Name : null }; }
            ~PullStream() { try { _r?.Dispose(); } catch { } }
            public void Write(byte[] b, int c, IntPtr w) => throw new COMException("ro", unchecked((int)0x80030005)); public void SetSize(long n) { } public void Commit(int f) { } public void Revert() { } public void LockRegion(long a, long b, int c) { } public void UnlockRegion(long a, long b, int c) { } public void Clone(out IStream s) { s = new PullStream(_s, _f); }
            public void CopyTo(IStream to, long cb, IntPtr r, IntPtr w) { Start(); var b = new byte[1 << 16]; long n = 0; int k; while (n < cb && (k = _r.Read(b, 0, (int)Math.Min(b.Length, cb - n))) > 0) { to.Write(b, k, IntPtr.Zero); n += k; } _pos += n; if (r != IntPtr.Zero) Marshal.WriteInt64(r, n); if (w != IntPtr.Zero) Marshal.WriteInt64(w, n); }
        }
    }
}
