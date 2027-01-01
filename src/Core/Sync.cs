// 파일 주고받기 (adb sync 프로토콜): 목록 · 정보 · 받기 · 올리기
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using NowKit;

namespace PhoneOnPc
{
    public sealed class RFile
    {
        public string Name = "", Path = ""; public int Mode; public long Size; public DateTime Time; public int Error;
        public bool IsDir => (Mode & 0xF000) == 0x4000;
        public bool IsLink => (Mode & 0xF000) == 0xA000;
        public bool IsFile => (Mode & 0xF000) == 0x8000;
        public bool Exists => Mode != 0;
        /// <summary>링크가 폴더를 가리키는지 (목록을 읽은 뒤 확인해 채움)</summary>
        public bool LinkDir;
        public string Perm => PermText(Mode);
        public static string PermText(int m)
        {
            char t = (m & 0xF000) == 0x4000 ? 'd' : (m & 0xF000) == 0xA000 ? 'l' : (m & 0xF000) == 0x2000 ? 'c' : (m & 0xF000) == 0x6000 ? 'b' : (m & 0xF000) == 0xC000 ? 's' : (m & 0xF000) == 0x1000 ? 'p' : '-';
            var s = new StringBuilder().Append(t); const string rwx = "rwxrwxrwx";
            for (int i = 0; i < 9; i++) s.Append((m & (256 >> i)) != 0 ? rwx[i] : '-');
            return s.ToString();
        }
    }

    public sealed class AdbSync : IDisposable
    {
        const int Chunk = 64 * 1024;
        static readonly DateTime Epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        readonly AdbConn _c; readonly bool _ls2, _st2;
        public AdbSync(string serial, int timeout = 60000) { _ls2 = Adb.Has(serial, "ls_v2"); _st2 = Adb.Has(serial, "stat_v2"); _c = Adb.Open(serial, "sync:", timeout); }
        public void Dispose() { try { Req("QUIT", new byte[0]); } catch { } _c.Dispose(); }
        /// <summary>중간에 멈춤 (연결을 바로 끊음)</summary>
        public void Abort() => _c.Dispose();

        void Req(string id, byte[] d) { var b = new byte[8 + d.Length]; Encoding.ASCII.GetBytes(id).CopyTo(b, 0); BitConverter.GetBytes(d.Length).CopyTo(b, 4); d.CopyTo(b, 8); _c.Write(b); }
        void Req(string id, string p) => Req(id, Encoding.UTF8.GetBytes(p));
        static DateTime Time(long s) { try { return Epoch.AddSeconds(s).ToLocalTime(); } catch { return Epoch; } }
        public static string Join(string dir, string name) => dir.EndsWith("/") ? dir + name : dir + "/" + name;
        static readonly char[] Bad = { '/', '\0' };
        string Fail() => Encoding.UTF8.GetString(_c.Read(AdbConn.Size(BitConverter.ToInt32(_c.Read(4), 0), 65536)));

        public List<RFile> List(string dir)
        {
            var r = new List<RFile>(); Req(_ls2 ? "LIS2" : "LIST", dir);
            while (true)
            {
                var id = _c.Ascii(4);
                if (id == "FAIL") throw new AdbException(Fail());
                RFile f = new RFile(); int n;
                if (_ls2)
                {
                    var h = _c.Read(72); f.Error = BitConverter.ToInt32(h, 0); f.Mode = BitConverter.ToInt32(h, 20); f.Size = BitConverter.ToInt64(h, 36); f.Time = Time(BitConverter.ToInt64(h, 52)); n = BitConverter.ToInt32(h, 68);
                }
                else { var h = _c.Read(16); f.Mode = BitConverter.ToInt32(h, 0); f.Size = BitConverter.ToUInt32(h, 4); f.Time = Time(BitConverter.ToUInt32(h, 8)); n = BitConverter.ToInt32(h, 12); }
                if (id == "DONE") return r;
                f.Name = Encoding.UTF8.GetString(_c.Read(AdbConn.Size(n, 65536))); f.Path = Join(dir, f.Name);
                if (f.Name != "." && f.Name != ".." && f.Name.IndexOfAny(Bad) < 0) r.Add(f);   // 이름에 / 가 든 항목은 정상 기기에는 없음 (다른 폴더를 가리키게 꾸민 것)
            }
        }
        /// <summary>없으면 Exists = false</summary>
        public RFile Stat(string path, bool follow = true)
        {
            var f = new RFile { Path = path, Name = path.TrimEnd('/').Split('/').Last() };
            if (_st2)
            {
                Req(follow ? "STA2" : "LST2", path); _c.Read(4); var h = _c.Read(68);
                f.Error = BitConverter.ToInt32(h, 0); if (f.Error != 0) return f;
                f.Mode = BitConverter.ToInt32(h, 20); f.Size = BitConverter.ToInt64(h, 36); f.Time = Time(BitConverter.ToInt64(h, 52)); return f;
            }
            Req("STAT", path); _c.Read(4); var o = _c.Read(12); f.Mode = BitConverter.ToInt32(o, 0); f.Size = BitConverter.ToUInt32(o, 4); f.Time = Time(BitConverter.ToUInt32(o, 8)); return f;
        }

        public void Pull(string path, Stream to, Action<long> progress = null, CancellationToken ct = default)
        {
            Req("RECV", path); long done = 0; byte[] buf = new byte[Chunk];
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                var id = _c.Ascii(4);
                if (id == "DATA")
                {
                    int n = AdbConn.Size(BitConverter.ToInt32(_c.Read(4), 0), 1 << 20); if (n > buf.Length) buf = new byte[n];
                    _c.Read(buf, 0, n); to.Write(buf, 0, n); done += n; progress?.Invoke(done);
                }
                else if (id == "DONE") { _c.Read(4); return; }
                else if (id == "FAIL") throw new AdbException(Fail());
                else throw new AdbException("protocol fault: " + id);
            }
        }
        public void Push(Stream from, string path, int mode = 0x1B4 /* 0664 */, DateTime? time = null, Action<long> progress = null, CancellationToken ct = default)
        {
            Req("SEND", path + "," + (mode & 0xFFF | 0x8000)); long done = 0; var b = new byte[Chunk + 8]; Encoding.ASCII.GetBytes("DATA").CopyTo(b, 0);
            try
            {
                while (true)
                {
                    ct.ThrowIfCancellationRequested();
                    int n = from.Read(b, 8, Chunk); if (n <= 0) break;
                    BitConverter.GetBytes(n).CopyTo(b, 4); _c.Write(b, 0, n + 8); done += n; progress?.Invoke(done);
                }
                var e = new byte[8]; Encoding.ASCII.GetBytes("DONE").CopyTo(e, 0); BitConverter.GetBytes((int)(uint)Math.Max(0, ((time ?? DateTime.Now).ToUniversalTime() - Epoch).TotalSeconds)).CopyTo(e, 4); _c.Write(e);
            }
            catch (IOException) when (!ct.IsCancellationRequested) { /* 기기가 먼저 거절함 → 아래에서 이유를 읽음 */ }
            var id = _c.Ascii(4); if (id == "OKAY") { _c.Read(4); return; }
            if (id == "FAIL") throw new AdbException(Fail());
            throw new AdbException("protocol fault: " + id);
        }
    }

    /// <summary>폴더째 옮기기 (진행 · 취소). 한 일마다 Report(지금 파일, 옮긴 바이트, 전체 바이트)</summary>
    public static class Transfer
    {
        public sealed class Sum { public int Files, Dirs; public long Bytes; public readonly List<string> Errors = new List<string>(); }
        const int MaxDepth = 100, MaxFiles = 1000000;

        static void Walk(AdbSync s, RFile f, string rel, List<(RFile f, string rel)> all, CancellationToken ct, int depth = 0)
        {
            ct.ThrowIfCancellationRequested();
            if (depth > MaxDepth || all.Count >= MaxFiles) throw new AdbException(I18n.T("폴더가 너무 깊거나 파일이 너무 많아 멈췄습니다."), "");
            all.Add((f, rel)); if (!f.IsDir) return;
            // 대소문자만 다른 이름은 Windows 에서 같은 파일이므로, 뒤의 것이 앞의 것을 덮어쓰지 않게 번호를 붙임
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var k in s.List(f.Path)) Walk(s, k, Path.Combine(rel, Unique(Safe.FileName(k.Name), used)), all, ct, depth + 1);
        }
        public static string Unique(string n, HashSet<string> used)
        {
            var x = Path.GetExtension(n); var b = n.Substring(0, n.Length - x.Length); for (int i = 2; !used.Add(n); i++) n = b + " (" + i + ")" + x; return n;
        }
        /// <summary>기기 → PC. 여러 파일 · 폴더를 dir 안으로</summary>
        public static Sum Pull(string serial, IEnumerable<string> paths, string dir, Action<string, long, long> report = null, CancellationToken ct = default, bool rename = false)
        {
            var sum = new Sum(); Directory.CreateDirectory(dir);
            using (var s = new AdbSync(serial)) using (ct.Register(s.Abort))
                try
                {
                    var all = new List<(RFile f, string rel)>(); var top = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var p in paths)
                    {
                        var st = s.Stat(p); if (!st.Exists) { sum.Errors.Add(p + ": " + Explain.Error("No such file or directory")); continue; }
                        var name = Safe.FileName(st.Name.Length > 0 ? st.Name : "root"); if (rename) name = Free(dir, name); name = Unique(name, top);
                        Walk(s, st, name, all, ct);
                    }
                    long total = all.Where(x => !x.f.IsDir).Sum(x => x.f.Size), done = 0;
                    foreach (var (f, rel) in all)
                    {
                        var to = Path.Combine(dir, rel); ct.ThrowIfCancellationRequested();
                        if (f.IsDir) { Directory.CreateDirectory(to); sum.Dirs++; continue; }
                        if (!f.IsFile && !f.IsLink) continue;
                        var tmp = to + ".part"; long at = done;
                        try
                        {
                            Directory.CreateDirectory(Path.GetDirectoryName(to));
                            using (var o = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 18)) s.Pull(f.Path, o, n => report?.Invoke(f.Name, at + n, total), ct);
                            if (File.Exists(to)) File.Delete(to); File.Move(tmp, to); try { File.SetLastWriteTime(to, f.Time); } catch { }
                            if (!Safe.CanOpen(to)) Safe.Mark(to);   // 프로그램일 수 있는 파일은 Windows 가 실행하기 전에 묻게
                            sum.Files++; sum.Bytes += new FileInfo(to).Length;
                        }
                        catch (AdbException ex) { sum.Errors.Add(f.Path + ": " + ex.Message); Del(tmp); }
                        catch { Del(tmp); throw; }
                        done = at + f.Size; report?.Invoke(f.Name, done, total);
                    }
                }
                catch (Exception) when (ct.IsCancellationRequested) { throw new OperationCanceledException(ct); }
            return sum;
        }
        /// <summary>PC → 기기. dir 안으로 (폴더는 통째로)</summary>
        public static Sum Push(string serial, IEnumerable<string> paths, string dir, Action<string, long, long> report = null, CancellationToken ct = default)
        {
            var sum = new Sum(); var all = new List<(string from, string to)>(); var dirs = new List<string>();
            void Add(string p, string to) { if (Directory.Exists(p)) { dirs.Add(to); foreach (var k in Directory.GetFileSystemEntries(p)) Add(k, AdbSync.Join(to, Path.GetFileName(k))); } else if (File.Exists(p)) all.Add((p, to)); else sum.Errors.Add(p + ": " + Explain.Error("No such file or directory")); }
            foreach (var p in paths) Add(p, AdbSync.Join(dir, Path.GetFileName(p.TrimEnd('\\', '/'))));
            for (int i = 0; i < dirs.Count; i += 50) { var r = Adb.Shell(serial, "mkdir -p " + string.Join(" ", dirs.Skip(i).Take(50).Select(Adb.Q))); if (!r.Ok) throw new AdbException(r.All); }
            sum.Dirs = dirs.Count;
            long total = all.Sum(x => new FileInfo(x.from).Length), done = 0;
            AdbSync s = null; CancellationTokenRegistration reg = default;
            try
            {
                foreach (var (from, to) in all)
                {
                    ct.ThrowIfCancellationRequested(); long len = new FileInfo(from).Length, at = done;
                    if (s == null) { s = new AdbSync(serial); reg = ct.Register(s.Abort); }
                    try { using (var i = new FileStream(from, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 18)) s.Push(i, to, 0x1B4, File.GetLastWriteTime(from), n => report?.Invoke(Path.GetFileName(from), at + n, total), ct); sum.Files++; sum.Bytes += len; }
                    catch (AdbException ex) { sum.Errors.Add(Path.GetFileName(from) + ": " + ex.Message); reg.Dispose(); s.Abort(); s = null; }   // 거절 뒤에는 연결 상태를 믿을 수 없어 새로 엶
                    catch (IOException ex) when (!ct.IsCancellationRequested && !(ex.InnerException is System.Net.Sockets.SocketException) && !(ex is EndOfStreamException)) { sum.Errors.Add(Path.GetFileName(from) + ": " + ex.Message); }
                    done = at + len; report?.Invoke(Path.GetFileName(from), done, total);
                }
            }
            catch (Exception) when (ct.IsCancellationRequested) { throw new OperationCanceledException(ct); }
            finally { reg.Dispose(); s?.Dispose(); }
            if (sum.Files > 0) Scan(serial, all.Select(x => x.to));
            return sum;
        }
        /// <summary>갤러리 · 음악 앱에 바로 보이게 (공용 저장소에 넣은 것만)</summary>
        static void Scan(string serial, IEnumerable<string> paths)
        {
            var l = paths.Where(p => p.StartsWith("/sdcard/") || p.StartsWith("/storage/")).Take(200).ToList(); if (l.Count == 0) return;
            try { Adb.Shell(serial, string.Join("; ", l.Select(p => "content call --uri content://media --method scan_file --arg " + Adb.Q(p) + " >/dev/null 2>&1")), 20000); } catch { }
        }
        static void Del(string f) { try { File.Delete(f); } catch { } }
        public static string Free(string dir, string name)
        {
            var b = Path.GetFileNameWithoutExtension(name); var x = Path.GetExtension(name); var n = name;
            for (int i = 2; File.Exists(Path.Combine(dir, n)) || Directory.Exists(Path.Combine(dir, n)); i++) n = b + " (" + i + ")" + x;
            return n;
        }
    }
}
