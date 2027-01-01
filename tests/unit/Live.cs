// 정한 에뮬레이터에만 실제로 해 봄 (PHONEONPC_ONLY 가 같은 일련번호여야 시작)
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using NowKit;

namespace PhoneOnPc.Tests
{
    static class Live
    {
        static string Sha(string f) { using (var h = SHA256.Create()) using (var i = File.OpenRead(f)) return BitConverter.ToString(h.ComputeHash(i)); }
        static readonly Stopwatch W = Stopwatch.StartNew();
        static void Say(string s) => Console.WriteLine("[" + W.Elapsed.TotalSeconds.ToString("0.0") + "] " + s);
        public static void Run(string s, string dir)
        {
            if (Adb.Only.Length != 1 || Adb.Only[0] != s || !s.StartsWith("emulator-")) { T.True(false, "set PHONEONPC_ONLY=" + s + " (emulators only)"); return; }
            Directory.CreateDirectory(dir);
            Say("server " + Adb.EnsureServer()); var all = Devices.Once(); T.Is(all.Count, 1, "only the emulator"); var d = all[0]; Say(d.Brief + " sdk " + d.Sdk + " " + d.Screen + " ip " + d.Ip + " ram " + Kit.Size(d.Ram) + " storage " + d.Storage);
            T.True(d.Ready && d.Sdk > 0 && d.Screen.w > 0 && d.Battery.Level >= 0 && d.Storage.total > 0, "device info"); T.Throws(() => Adb.Shell("EXAMPLEOTHER", "id"), "other devices are refused");
            var r = Adb.Shell(s, "echo out; echo err >&2; exit 7"); T.Is(r.Out, "out\n", "stdout"); T.Is(r.Err, "err\n", "stderr"); T.Is(r.Code, 7, "exit"); T.Is(Adb.Shell(s, "cat", 5000, Encoding.UTF8.GetBytes("한글 입력")).Out, "한글 입력", "stdin");
            T.Throws(() => Adb.Shell(s, "sleep 9", 1000), "timeout");
            // 파일
            Adb.Sh(s, "rm -rf /sdcard/PhoneOnPcTest"); var src = Path.Combine(dir, "보낼 것"); if (Directory.Exists(src)) Directory.Delete(src, true); Directory.CreateDirectory(Path.Combine(src, "안쪽 폴더")); Directory.CreateDirectory(Path.Combine(src, "빈 폴더"));
            var big = new byte[30 * 1024 * 1024 + 123]; new Random(5).NextBytes(big); File.WriteAllBytes(Path.Combine(src, "큰 파일.bin"), big); File.WriteAllText(Path.Combine(src, "안쪽 폴더", "it's $HOME 글.txt"), "안녕"); File.WriteAllBytes(Path.Combine(src, "zero"), new byte[0]);
            var sw = Stopwatch.StartNew(); var up = Transfer.Push(s, new[] { src }, "/sdcard/PhoneOnPcTest"); T.Is(up.Files, 3, "pushed"); T.Is(up.Errors.Count, 0, "push errors " + string.Join(";", up.Errors)); Say("push " + Kit.Size(up.Bytes) + " " + sw.ElapsedMilliseconds + "ms");
            using (var y = new AdbSync(s)) { var l = y.List("/sdcard/PhoneOnPcTest/보낼 것"); T.Is(l.Count, 4, "list"); var f = l.First(x => x.Name == "큰 파일.bin"); T.Is(f.Size, big.Length, "size"); T.True(Math.Abs((f.Time - File.GetLastWriteTime(Path.Combine(src, "큰 파일.bin"))).TotalSeconds) < 3, "mtime"); T.True(l.Any(x => x.IsDir && x.Name == "빈 폴더"), "empty dir"); T.True(!y.Stat("/sdcard/none").Exists, "stat none"); }
            var back = Path.Combine(dir, "받은 것"); if (Directory.Exists(back)) Directory.Delete(back, true); sw.Restart(); var dn = Transfer.Pull(s, new[] { "/sdcard/PhoneOnPcTest/보낼 것" }, back); T.Is(dn.Files, 3, "pulled"); Say("pull " + sw.ElapsedMilliseconds + "ms"); T.Is(Sha(Path.Combine(back, "보낼 것", "큰 파일.bin")), Sha(Path.Combine(src, "큰 파일.bin")), "same bytes"); T.Is(File.ReadAllText(Path.Combine(back, "보낼 것", "안쪽 폴더", "it's $HOME 글.txt")), "안녕", "odd name");
            T.Throws(() => { using (var y = new AdbSync(s)) y.Push(new MemoryStream(new byte[10]), "/system/x"); }, "push to /system refused"); var pe = Transfer.Push(s, new[] { Path.Combine(src, "zero"), Path.Combine(src, "큰 파일.bin") }, "/system"); T.Is(pe.Errors.Count, 2, "errors are collected"); Say("  " + pe.Errors[1]);
            using (var cts = new CancellationTokenSource()) { bool cancelled = false; try { Transfer.Push(s, new[] { Path.Combine(src, "큰 파일.bin") }, "/sdcard/PhoneOnPcTest", (n, a, b) => { if (a > 1 << 20) cts.Cancel(); }, cts.Token); } catch (OperationCanceledException) { cancelled = true; } T.True(cancelled, "cancel push"); }
            // 앱
            sw.Restart(); var apps = Apps.List(s); Say("apps " + apps.Count + " " + sw.ElapsedMilliseconds + "ms: " + string.Join(", ", apps.Where(x => x.Launchable).Take(6).Select(x => x.Name))); T.True(apps.Count > 50 && apps.Any(x => x.Package == "com.android.settings" && x.Label.Length > 0 && x.Label != x.Package && x.System && x.Launchable && x.Size > 0), "app list");
            int icons = 0; sw.Restart(); Apps.Icons(s, apps.Where(x => x.Launchable).Take(20).Select(x => x.Package), 72, (p, b) => { icons++; using (var i = System.Drawing.Image.FromStream(new MemoryStream(b))) T.Is(i.Width, 72, "icon size"); }, CancellationToken.None); T.True(icons >= 10, "icons " + icons); Say("icons " + icons + " " + sw.ElapsedMilliseconds + "ms");
            var set = apps.First(x => x.Package == "com.android.settings"); T.True(Parse.Permissions(Apps.Dump(s, set.Package)).Count > 5, "permissions");
            // 화면
            var png = Adb.Screenshot(s); File.WriteAllBytes(Path.Combine(dir, "shot.png"), png); using (var i = System.Drawing.Image.FromStream(new MemoryStream(png))) T.True(i.Width == d.Screen.w || i.Width == d.Screen.h, "screenshot");
            Apps.Launch(s, "com.android.settings"); Thread.Sleep(2500); var ui = Parse.Ui(Encoding.UTF8.GetString(Adb.Exec(s, "uiautomator dump /dev/tty", 30000))); T.True(ui != null && ui.All().Count() > 10, "ui dump " + ui?.All().Count());
            // 성능
            var m = new Monitor(s); m.Next(); Thread.Sleep(1000); sw.Restart(); var sm = m.Next(); Say("sample " + sw.ElapsedMilliseconds + "ms cpu " + sm.Cpu.ToString("0.0") + " cores " + sm.Cores.Length + " mem " + Kit.Size(sm.MemUsed) + " top " + sm.Top + " fps " + sm.Fps + " hot " + sm.Hot + " procs " + sm.Procs.Count); T.True(sm.MemTotal > 0 && sm.Procs.Count > 50 && sm.Cores.Length > 0 && sm.Cpu > 0 && sm.Top.Contains("settings"), "monitor"); T.True(sm.Procs.Any(p => p.Cpu > 0), "process cpu");
            for (int i = 0; i < 3; i++) { Adb.Shell(s, "input swipe 500 1500 500 500 150; input swipe 500 500 500 1500 150"); Say("fps " + m.Next().Fps); }
            // 로그
            int lines = 0; using (var cts = new CancellationTokenSource(2500)) Adb.Lines(s, "logcat -v threadtime -T 200", l => { if (Parse.Log(l) != null) lines++; }, cts.Token); T.True(lines > 50, "logcat " + lines);
            // 포트
            var lp = Adb.Forward(s, "tcp:0", "tcp:9"); T.True(Parse.PortOk(lp.Substring(4)), "forward " + lp); T.True(Adb.Forwards().Any(f => f.local == lp), "forward list"); Adb.Unforward(s, lp); T.True(!Adb.Forwards().Any(f => f.local == lp), "forward gone");
            Adb.Reverse(s, "tcp:19999", "tcp:9"); T.True(Adb.Reverses(s).Any(f => f.local == "tcp:19999"), "reverse"); Adb.Unreverse(s, "tcp:19999"); T.Is(Adb.Reverses(s).Count(f => f.local == "tcp:19999"), 0, "reverse gone");
            Say("mdns " + Adb.MdnsCheck()); Adb.Sh(s, "rm -rf /sdcard/PhoneOnPcTest; am force-stop com.android.settings");
        }
    }
}
