// ADB 서버(127.0.0.1:5037)와 직접 이야기하는 클라이언트. adb.exe 를 부르지 않으므로 빠르고, 이미 켜져 있는 다른 도구의 서버를 끄지 않음.
//   서버가 없을 때만 같이 든 adb 를 켬 (앱 폴더가 아니라 설정 폴더의 사본에서 → 앱 업데이트 · 제거를 막지 않게)
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using NowKit;

namespace PhoneOnPc
{
    public class AdbException : Exception
    {
        /// <summary>adb 서버가 준 글 그대로</summary>
        public readonly string Raw;
        public AdbException(string raw) : base(Explain.Error(raw)) { Raw = raw; }
        public AdbException(string msg, string raw) : base(msg) { Raw = raw; }
    }

    public sealed class ShellResult
    {
        public string Out = "", Err = ""; public int Code;
        public bool Ok => Code == 0;
        /// <summary>출력과 오류를 합쳐 다듬은 글</summary>
        public string All => (Out + (Err.Length > 0 ? (Out.Length > 0 && !Out.EndsWith("\n") ? "\n" : "") + Err : "")).Trim();
    }

    /// <summary>adb 서버와의 연결 하나</summary>
    public sealed class AdbConn : IDisposable
    {
        readonly TcpClient _tcp; public readonly NetworkStream S;
        public AdbConn(int timeoutMs = 15000)
        {
            _tcp = new TcpClient { NoDelay = true, ReceiveBufferSize = 1 << 18, SendBufferSize = 1 << 18 };
            var ar = _tcp.BeginConnect(Adb.Host, Adb.Port, null, null);
            if (!ar.AsyncWaitHandle.WaitOne(3000)) { _tcp.Close(); throw new AdbException("cannot connect to daemon"); }
            try { _tcp.EndConnect(ar); } catch (SocketException) { _tcp.Close(); throw new AdbException("cannot connect to daemon"); }
            S = _tcp.GetStream(); Timeout = timeoutMs;
        }
        public int Timeout { set { S.ReadTimeout = S.WriteTimeout = value <= 0 ? System.Threading.Timeout.Infinite : value; } }
        public void Write(byte[] b, int off, int n) => S.Write(b, off, n);
        public void Write(byte[] b) => S.Write(b, 0, b.Length);
        public void Read(byte[] b, int off, int n)
        {
            while (n > 0) { int r = S.Read(b, off, n); if (r <= 0) throw new EndOfStreamException("closed"); off += r; n -= r; }
        }
        /// <summary>기기가 말한 길이를 그대로 믿지 않음 (망가졌거나 꾸며 낸 기기가 메모리를 모두 쓰게 할 수 있음)</summary>
        public const int MaxBlock = 64 << 20;
        public static int Size(int n, int max = MaxBlock) => n >= 0 && n <= max ? n : throw new AdbException("protocol fault: bad length " + n);
        public byte[] Read(int n) { var b = new byte[Size(n)]; Read(b, 0, n); return b; }
        public string Ascii(int n) => Encoding.ASCII.GetString(Read(n));
        public string Block() => Text(Ascii(4));
        string Text(string len) => Encoding.UTF8.GetString(Read(int.Parse(len, NumberStyles.HexNumber)));
        /// <summary>답 한 덩이. 오래 걸리는 요청(pair 등)은 받았다는 OKAY 뒤에 결과(OKAY · FAIL)를 한 번 더 보냄</summary>
        public string Answer() { var h = Ascii(4); if (h == "FAIL") throw new AdbException(Block()); return h == "OKAY" ? Block() : Text(h); }
        /// <summary>요청을 보내고 OKAY 를 기다림 (FAIL 이면 이유와 함께 예외)</summary>
        public AdbConn Ask(string service)
        {
            var b = Encoding.UTF8.GetBytes(service);
            var h = Encoding.ASCII.GetBytes(b.Length.ToString("x4"));
            var all = new byte[b.Length + 4]; h.CopyTo(all, 0); b.CopyTo(all, 4);
            Write(all); Okay(); return this;
        }
        public void Okay()
        {
            var st = Ascii(4);
            if (st == "OKAY") return;
            if (st != "FAIL") throw new AdbException("protocol fault: " + st);
            throw new AdbException(Block());
        }
        public byte[] ReadAll(long max = 1L << 31)
        {
            var ms = new MemoryStream(); var b = new byte[1 << 16]; int r;
            while ((r = S.Read(b, 0, b.Length)) > 0) { ms.Write(b, 0, r); if (ms.Length > max) break; }
            return ms.ToArray();
        }
        public void ShutdownSend() { try { _tcp.Client.Shutdown(SocketShutdown.Send); } catch { } }
        public void Dispose() { try { _tcp.Client?.Close(); } catch { } try { _tcp.Close(); } catch { } }
    }

    public static class Adb
    {
        public const string Host = "127.0.0.1";
        public const int Compatible = 41;   // 2018년 이후 platform-tools 의 서버 버전 (1.0.41)
        public static int Port = int.TryParse(Environment.GetEnvironmentVariable("ANDROID_ADB_SERVER_PORT"), out var p) && p > 0 ? p : 5037;
        /// <summary>시험용: 이 일련번호(쉼표로 여러 개)만 보이고 다룸</summary>
        public static readonly string[] Only = (Environment.GetEnvironmentVariable("PHONEONPC_ONLY") ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
        public static bool Allowed(string serial) => Only.Length == 0 || Only.Contains(serial);
        public static void Guard(string serial) { if (string.IsNullOrEmpty(serial)) throw new AdbException("no devices/emulators found"); if (!Allowed(serial)) throw new AdbException("device '" + serial + "' not found"); }
        public static Action<string> Log = s => { };

        // ── 서버 ──
        /// <summary>켜져 있는 서버의 버전 (꺼져 있으면 -1)</summary>
        public static int ServerVersion()
        {
            try { using (var c = new AdbConn(4000)) { c.Ask("host:version"); return int.Parse(c.Block(), NumberStyles.HexNumber); } }
            catch (AdbException) { return -1; } catch (IOException) { return -1; } catch (FormatException) { return 0; }
        }
        static readonly object StartLock = new object();
        /// <summary>우리가 켠 서버인가 (제거할 때 끄려고 기억)</summary>
        public static bool StartedHere;
        /// <summary>서버가 없으면 켬. 다른 버전이 켜져 있어도 끄지 않음 → 버전을 돌려줌</summary>
        public static int EnsureServer()
        {
            int v = ServerVersion(); if (v >= 0) return v;
            lock (StartLock)
            {
                v = ServerVersion(); if (v >= 0) return v;
                var exe = Tools.ServerAdb();
                if (exe == null) throw new AdbException("adb.exe missing");
                Log("adb 서버를 켭니다: " + exe);
                if (!Detached.Start(exe, "-P " + Port + " start-server", Path.GetDirectoryName(exe))) throw new AdbException("adb.exe could not start");
                for (int i = 0; i < 100; i++) { Thread.Sleep(120); v = ServerVersion(); if (v >= 0) { StartedHere = true; return v; } }
                throw new AdbException("cannot connect to daemon");
            }
        }
        /// <summary>서버 끄기 (사용자가 확인했을 때만)</summary>
        public static void KillServer() { try { using (var c = new AdbConn(4000)) c.Ask("host:kill"); } catch { } for (int i = 0; i < 30 && ServerVersion() >= 0; i++) Thread.Sleep(100); }

        /// <summary>서버에 묻고 글 한 덩이를 받음 (host:devices-l 등)</summary>
        public static string HostText(string service, int timeout = 15000) { using (var c = new AdbConn(timeout)) { c.Ask(service); return c.Answer(); } }
        public static string HostSerial(string serial, string service, int timeout = 15000) { Guard(serial); return HostText("host-serial:" + serial + ":" + service, timeout); }

        /// <summary>기기로 가는 연결을 열고 서비스를 시작</summary>
        public static AdbConn Open(string serial, string service, int timeout = 15000)
        {
            Guard(serial);
            var c = new AdbConn(timeout);
            try { c.Ask("host:transport:" + serial); c.Ask(service); return c; }
            catch { c.Dispose(); throw; }
        }

        static readonly Dictionary<string, HashSet<string>> _feat = new Dictionary<string, HashSet<string>>();
        public static HashSet<string> Features(string serial)
        {
            lock (_feat) if (_feat.TryGetValue(serial, out var f)) return f;
            var n = new HashSet<string>(HostSerial(serial, "features").Split(','));
            lock (_feat) _feat[serial] = n; return n;
        }
        public static void ForgetFeatures(string serial) { lock (_feat) _feat.Remove(serial); }
        public static bool Has(string serial, string feature) => Features(serial).Contains(feature);

        // ── 셸 ──
        const long MaxText = 256L << 20;
        /// <summary>명령을 실행하고 출력 · 오류 · 끝난 값을 받음</summary>
        public static ShellResult Shell(string serial, string cmd, int timeoutMs = 30000, byte[] stdin = null, CancellationToken ct = default)
        {
            bool v2 = Has(serial, "shell_v2");
            using (var c = Open(serial, (v2 ? "shell,v2,raw:" : "shell:") + cmd, timeoutMs))
            using (ct.Register(c.Dispose))
            {
                try
                {
                    var r = new ShellResult();
                    if (!v2) { r.Out = Encoding.UTF8.GetString(c.ReadAll()).Replace("\r\n", "\n"); return r; }
                    if (stdin != null) { for (int i = 0; i < stdin.Length; i += 32768) { int n = Math.Min(32768, stdin.Length - i); var h = new byte[5]; h[0] = 0; BitConverter.GetBytes(n).CopyTo(h, 1); c.Write(h); c.Write(stdin, i, n); } }
                    c.Write(new byte[] { 4, 0, 0, 0, 0 });   // 입력 끝
                    var o = new MemoryStream(); var e = new MemoryStream(); bool done = false;
                    while (!done)
                    {
                        byte[] h; try { h = c.Read(5); } catch (EndOfStreamException) { break; }
                        var d = c.Read(BitConverter.ToInt32(h, 1));
                        if (o.Length + e.Length > MaxText) throw new AdbException(I18n.T("기기가 너무 많은 글을 보내 멈췄습니다."), ""); if (h[0] == 1) o.Write(d, 0, d.Length); else if (h[0] == 2) e.Write(d, 0, d.Length); else if (h[0] == 3) { r.Code = d.Length > 0 ? d[0] : 0; done = true; }
                    }
                    r.Out = Encoding.UTF8.GetString(o.ToArray()).Replace("\r\n", "\n"); r.Err = Encoding.UTF8.GetString(e.ToArray()).Replace("\r\n", "\n");
                    return r;
                }
                catch (Exception) when (ct.IsCancellationRequested) { throw new OperationCanceledException(ct); }
                catch (IOException ex) when (ex.InnerException is SocketException se && se.SocketErrorCode == SocketError.TimedOut) { throw new AdbException("command timed out"); }
            }
        }
        /// <summary>출력만 (실패하면 예외)</summary>
        public static string Sh(string serial, string cmd, int timeoutMs = 30000)
        {
            var r = Shell(serial, cmd, timeoutMs);
            if (r.Code != 0) throw new AdbException(r.All.Length > 0 ? r.All : "exit code " + r.Code);
            return r.Out;
        }
        /// <summary>끝까지 줄 단위로 받는 명령 (logcat 등). 멈추려면 ct 취소</summary>
        public static void Lines(string serial, string cmd, Action<string> line, CancellationToken ct, int timeoutMs = 0)
        {
            using (var c = Open(serial, (Has(serial, "shell_v2") ? "exec:" : "shell:") + cmd))
            using (ct.Register(c.Dispose))
            {
                c.Timeout = timeoutMs;
                try { using (var r = new StreamReader(c.S, new UTF8Encoding(false), false, 1 << 16)) { string l; while ((l = r.ReadLine()) != null) { if (ct.IsCancellationRequested) return; line(l.TrimEnd('\r')); } } }
                catch (Exception) when (ct.IsCancellationRequested) { }
            }
        }
        /// <summary>날것 그대로의 출력 (화면 캡처 등)</summary>
        public static byte[] Exec(string serial, string cmd, int timeoutMs = 30000) { using (var c = Open(serial, "exec:" + cmd, timeoutMs)) return c.ReadAll(); }

        public static string Q(string s) => "'" + (s ?? "").Replace("'", "'\\''") + "'";

        // ── 연결 · 짝짓기 ──
        public static string Connect(string addr)
        {
            var r = HostText("host:connect:" + addr, 20000).Trim();
            if (r.StartsWith("connected") || r.StartsWith("already connected")) return r;
            throw new AdbException(r);
        }
        public static string Disconnect(string addr) => HostText("host:disconnect:" + addr).Trim();
        /// <summary>무선 디버깅 짝짓기 (Android 11+). 성공하면 기기 guid</summary>
        public static string Pair(string addr, string code)
        {
            var r = HostText("host:pair:" + code + ":" + addr, 25000).Trim();
            if (!r.StartsWith("Successfully paired")) throw new AdbException(r);
            int g = r.IndexOf("guid="); return g < 0 ? "" : r.Substring(g + 5).TrimEnd(']', ' ', '\n');
        }
        public static List<MdnsService> Mdns() { try { return Parse.Mdns(HostText("host:mdns:services", 6000)); } catch (AdbException) { return new List<MdnsService>(); } }
        public static string MdnsCheck() { try { return HostText("host:mdns:check", 6000).Trim(); } catch (Exception ex) { return ex.Message; } }

        static string OneShot(string serial, string service, int timeout = 15000) { using (var c = Open(serial, service, timeout)) return Encoding.UTF8.GetString(c.ReadAll()).Trim(); }
        public static string TcpIp(string serial, int port) { var r = OneShot(serial, "tcpip:" + port); if (!r.StartsWith("restarting")) throw new AdbException(r); return r; }
        public static string Usb(string serial) => OneShot(serial, "usb:");
        public static void Reboot(string serial, string mode = "") => OneShot(serial, "reboot:" + mode);
        public static void Reconnect(string serial) { try { HostSerial(serial, "reconnect"); } catch (AdbException) { } }

        // ── 포트 ──
        public static List<(string serial, string local, string remote)> Forwards() => Parse.Forwards(HostText("host:list-forward")).Where(f => Allowed(f.serial)).ToList();
        static void Two(AdbConn c, string service) { c.Ask(service); c.Okay(); }
        /// <summary>포트 넘기기 추가. local 이 tcp:0 이면 고른 포트를 돌려줌</summary>
        public static string Forward(string serial, string local, string remote, bool noRebind = false)
        {
            Guard(serial);
            using (var c = new AdbConn()) { Two(c, "host-serial:" + serial + ":forward:" + (noRebind ? "norebind:" : "") + local + ";" + remote); if (local != "tcp:0") return local; return "tcp:" + c.Block(); }
        }
        public static void Unforward(string serial, string local) { Guard(serial); using (var c = new AdbConn()) Two(c, "host-serial:" + serial + ":killforward:" + local); }
        public static List<(string serial, string local, string remote)> Reverses(string serial) { using (var c = Open(serial, "reverse:list-forward")) return Parse.Forwards(c.Block()); }
        public static void Reverse(string serial, string remote, string local) { using (var c = Open(serial, "reverse:forward:" + remote + ";" + local)) c.Okay(); }
        public static void Unreverse(string serial, string remote) { using (var c = Open(serial, "reverse:killforward:" + remote)) c.Okay(); }

        // ── 화면 ──
        public static byte[] Screenshot(string serial, string display = null)
        {
            var b = Exec(serial, "screencap -p" + (display != null ? " -d " + display : ""), 30000);
            int i = IndexOfPng(b); if (i < 0) throw new AdbException(b.Length == 0 ? "screencap failed" : Encoding.UTF8.GetString(b, 0, Math.Min(b.Length, 300)));
            if (i == 0) return b;
            var r = new byte[b.Length - i]; Array.Copy(b, i, r, 0, r.Length); return r;   // 앞에 경고 글이 붙는 기기
        }
        static int IndexOfPng(byte[] b) { for (int i = 0; i + 8 < b.Length && i < 4096; i++) if (b[i] == 0x89 && b[i + 1] == 'P' && b[i + 2] == 'N' && b[i + 3] == 'G') return i; return -1; }
    }

    /// <summary>핸들을 물려주지 않고 창 없이 켬 (adb 서버는 계속 남으므로 부모의 파이프를 붙잡지 않게)</summary>
    static class Detached
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SI { public int cb; public string r, desk, title; public int x, y, w, h, cx, cy, fill, flags; public short show, c2; public IntPtr r2, i, o, e; }
        [StructLayout(LayoutKind.Sequential)] struct PI { public IntPtr p, t; public int pid, tid; }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CreateProcessW(string app, StringBuilder cmd, IntPtr pa, IntPtr ta, bool inherit, uint flags, IntPtr env, string dir, ref SI si, out PI pi);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        public static bool Start(string exe, string args, string dir)
        {
            var si = new SI(); si.cb = Marshal.SizeOf(typeof(SI));
            if (!CreateProcessW(null, new StringBuilder("\"" + exe + "\" " + args), IntPtr.Zero, IntPtr.Zero, false, 0x08000000, IntPtr.Zero, dir, ref si, out var pi)) return false;
            CloseHandle(pi.p); CloseHandle(pi.t); return true;
        }
    }
}
