// 앱: 목록(이름 · 아이콘은 도우미로) · 설치(APK · 나뉜 APK · XAPK · APKM · APKS) · 제거 · 권한 · APK 꺼내기
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using NowKit;

namespace PhoneOnPc
{
    public sealed class AppItem
    {
        public string Package = "", Label = "", Version = "", Installer = "", Source = ""; public long Code, Size; public int Uid, Target, Min, Splits;
        public bool System, Enabled = true, Debuggable, Launchable; public DateTime First, Updated;
        public string Name => Label.Length > 0 ? Label : Package;
        public object Json() => MiniJson.O("package", Package, "name", Name, "version", Version, "code", Code, "system", System, "enabled", Enabled, "size", Size, "target", Target, "min", Min, "installer", Installer, "updated", Updated.ToString("s"));
    }
    public sealed class InstallOptions { public bool Replace = true, Downgrade, Grant, TestOnly = true, LowTarget; public string User = "0", Installer = ""; }

    public static class Apps
    {
        // ── 도우미 (app_process 로 잠깐 도는 작은 dex) ──
        static byte[] _dex;
        static byte[] Dex { get { if (_dex != null) return _dex; using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("helper.dex")) { _dex = new byte[s.Length]; int o = 0, n; while (o < _dex.Length && (n = s.Read(_dex, o, _dex.Length - o)) > 0) o += n; } return _dex; } }
        const string Remote = "/data/local/tmp/phoneonpc-helper.dex";
        static readonly HashSet<string> _pushed = new HashSet<string>();
        public static string Helper(string serial, string args)
        {
            bool have; lock (_pushed) have = _pushed.Contains(serial);
            if (!have)
            {
                using (var s = new AdbSync(serial)) if (s.Stat(Remote).Size != Dex.Length || !SameHash(serial)) s.Push(new MemoryStream(Dex), Remote, 0x1A4);
                lock (_pushed) _pushed.Add(serial);
            }
            return "CLASSPATH=" + Remote + " app_process / com.namulabs.phoneonpc.helper.Main " + args;
        }
        static bool SameHash(string serial) { using (var h = global::System.Security.Cryptography.MD5.Create()) return Adb.Shell(serial, "md5sum " + Remote).Out.StartsWith(BitConverter.ToString(h.ComputeHash(Dex)).Replace("-", "").ToLowerInvariant()); }
        public static void ForgetHelper(string serial) { lock (_pushed) _pushed.Remove(serial); }

        static readonly DateTime Epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        public static List<AppItem> ParseHelper(string s)
        {
            var r = new List<AppItem>();
            foreach (var l in Parse.LinesOf(s))
            {
                if (!l.StartsWith("{")) continue; object o; try { o = MiniJson.Parse(l); } catch { continue; }
                string S(string k) => MiniJson.Str(o, k) ?? ""; double N(string k) => MiniJson.Num(o, 0, k); bool B(string k) => MiniJson.Bool(o, false, k);
                r.Add(new AppItem { Package = S("p"), Label = S("l"), Version = S("v"), Code = (long)N("c"), Uid = (int)N("u"), Target = (int)N("t"), Min = (int)N("m"), System = B("s"), Enabled = B("e"), Debuggable = B("d"), Launchable = B("a"), Size = (long)N("z"), Splits = (int)N("n"), Source = S("src"), Installer = S("i"), First = Epoch.AddMilliseconds(N("f")).ToLocalTime(), Updated = Epoch.AddMilliseconds(N("w")).ToLocalTime() });
            }
            return r;
        }
        /// <summary>도우미를 못 쓰는 기기: pm list 로 패키지 이름만</summary>
        public static List<AppItem> ParsePm(string all, string third, string disabled)
        {
            var user = new HashSet<string>(Pk(third)); var off = new HashSet<string>(Pk(disabled)); var r = new List<AppItem>();
            foreach (Match m in Regex.Matches(all ?? "", @"^package:(.+)=([\w.]+)(?:\s+versionCode:(\d+))?(?:\s+uid:(\d+))?", RegexOptions.Multiline)) r.Add(new AppItem { Package = m.Groups[2].Value, Source = m.Groups[1].Value, Code = Parse.L(m.Groups[3].Value), Uid = (int)Parse.L(m.Groups[4].Value), System = !user.Contains(m.Groups[2].Value), Enabled = !off.Contains(m.Groups[2].Value), Launchable = true });
            return r;
        }
        static IEnumerable<string> Pk(string s) => Regex.Matches(s ?? "", @"^package:(\S+)", RegexOptions.Multiline).Cast<Match>().Select(m => m.Groups[1].Value);
        public static List<AppItem> List(string serial)
        {
            try { var r = Adb.Shell(serial, Helper(serial, "apps"), 60000); var l = ParseHelper(r.Out); if (l.Count > 0) return l; Kit.Log("앱 목록 도우미 실패: " + Support.Redact(r.All.Length > 300 ? r.All.Substring(0, 300) : r.All)); }
            catch (AdbException ex) { Kit.Log("앱 목록 도우미 실패: " + ex.Message); }
            return ParsePm(Adb.Shell(serial, "pm list packages -f --show-versioncode -U || pm list packages -f").Out, Adb.Shell(serial, "pm list packages -3").Out, Adb.Shell(serial, "pm list packages -d").Out);
        }
        /// <summary>아이콘을 조금씩 읽어 줌 (받는 대로 부름)</summary>
        public static void Icons(string serial, IEnumerable<string> pkgs, int size, Action<string, byte[]> got, CancellationToken ct)
        {
            var l = pkgs.ToList();
            for (int i = 0; i < l.Count && !ct.IsCancellationRequested; i += 60)
                Adb.Lines(serial, Helper(serial, "icons " + size + " " + string.Join(",", l.Skip(i).Take(60))) + " 2>/dev/null", x => { int t = x.IndexOf('\t'); if (t <= 0 || t == x.Length - 1) return; byte[] b; try { b = Convert.FromBase64String(x.Substring(t + 1)); } catch { return; } if (Safe.IsPicture(b)) got(x.Substring(0, t), b); }, ct, 30000);
        }

        // ── 설치 ──
        public static bool IsPackage(string f) => new[] { ".apk", ".xapk", ".apkm", ".apks" }.Contains(Path.GetExtension(f).ToLowerInvariant());
        /// <summary>나뉜 APK 가운데 이 기기에 필요한 것 고르기 (CPU · 언어 · 화면). 모르는 이름은 모두 넣음</summary>
        public static List<string> PickSplits(List<string> names, string[] abis, int density, string[] langs)
        {
            string Key(string n) { n = Path.GetFileNameWithoutExtension(n).ToLowerInvariant(); var m = Regex.Match(n, @"(?:^|[.\-_])config[.\-_](.+)$"); return m.Success ? m.Groups[1].Value : null; }
            var abiAll = new[] { "arm64_v8a", "armeabi_v7a", "armeabi", "x86_64", "x86", "mips", "mips64", "riscv64" }; var my = abis.Select(a => a.Replace('-', '_').ToLowerInvariant()).ToArray();
            var dens = new Dictionary<string, int> { { "ldpi", 120 }, { "mdpi", 160 }, { "tvdpi", 213 }, { "hdpi", 240 }, { "xhdpi", 320 }, { "xxhdpi", 480 }, { "xxxhdpi", 640 } };
            var keys = names.ToDictionary(n => n, n => Key(n)?.Replace('-', '_'));
            string bestAbi = my.FirstOrDefault(a => keys.Values.Contains(a));
            var haveD = keys.Values.Where(k => k != null && dens.ContainsKey(k)).Distinct().OrderBy(k => dens[k]).ToList(); string bestD = haveD.FirstOrDefault(k => dens[k] >= density) ?? haveD.LastOrDefault();
            var r = new List<string>();
            foreach (var n in names)
            {
                var k = keys[n];
                if (k != null && abiAll.Contains(k)) { if (k == bestAbi) r.Add(n); }
                else if (k != null && dens.ContainsKey(k)) { if (k == bestD) r.Add(n); }
                else if (k != null && Regex.IsMatch(k, @"^[a-z]{2,3}(_r?[a-z]{2})?$")) { if (langs.Any(g => g.StartsWith(k.Substring(0, k.Contains("_") ? k.IndexOf('_') : k.Length), StringComparison.OrdinalIgnoreCase)) || k == "en") r.Add(n); }
                else r.Add(n);
            }
            return r;
        }

        /// <summary>한 앱 설치. files: APK 하나, 또는 같은 앱의 나뉜 APK 여러 개, 또는 묶음 파일(xapk · apkm · apks) 하나</summary>
        public static void Install(Device d, IList<string> files, InstallOptions o, Action<string, long, long> report = null, CancellationToken ct = default)
        {
            string tmp = null;
            try
            {
                var apks = files.ToList(); var obb = new List<(string file, string to)>();
                if (files.Count == 1 && Path.GetExtension(files[0]).ToLowerInvariant() != ".apk")
                {
                    tmp = Path.Combine(Path.GetTempPath(), "PhoneOnPc-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(tmp); apks.Clear();
                    using (var z = ZipFile.OpenRead(files[0]))
                    {
                        // apks(bundletool) 는 standalones/ · splits/ 로 나뉨. 나뉜 것이 있으면 그것만
                        var ent = z.Entries.Where(e => e.Name.EndsWith(".apk", StringComparison.OrdinalIgnoreCase)).ToList();
                        if (ent.Any(e => e.FullName.StartsWith("splits/"))) ent = ent.Where(e => e.FullName.StartsWith("splits/")).ToList();
                        if (ent.Count == 0) throw new AdbException(I18n.T("이 파일에는 설치할 APK 가 들어 있지 않습니다."), "");
                        var pick = new HashSet<string>(PickSplits(ent.Select(e => e.Name).Distinct().ToList(), d.P("ro.product.cpu.abilist").Split(','), Density(d), Langs(d)));
                        int n = 0;
                        foreach (var e in ent.Where(e => pick.Contains(e.Name)).GroupBy(e => e.Name).Select(g => g.First())) { ct.ThrowIfCancellationRequested(); report?.Invoke(I18n.T("묶음 푸는 중"), 0, 0); var f = Path.Combine(tmp, (n++) + "-" + Regex.Replace(e.Name, @"[^A-Za-z0-9.\-]", "_")); if (f.Length > 240) f = Path.Combine(tmp, (n - 1) + ".apk"); Room(tmp, e.Length); e.ExtractToFile(f); apks.Add(f); }
                        foreach (var e in z.Entries.Where(e => ObbTo(e.FullName) != null)) { var f = Path.Combine(tmp, (n++) + ".obb"); Room(tmp, e.Length); e.ExtractToFile(f); obb.Add((f, ObbTo(e.FullName))); }
                    }
                }
                InstallApks(d, apks, o, report, ct);
                foreach (var (f, to) in obb) { Adb.Sh(d.Serial, "mkdir -p " + Adb.Q(to.Substring(0, to.LastIndexOf('/')))); using (var s = new AdbSync(d.Serial)) using (var i = File.OpenRead(f)) s.Push(i, to, 0x1B4, null, n => report?.Invoke(Path.GetFileName(f), n, i.Length), ct); }
            }
            finally { if (tmp != null) try { Directory.Delete(tmp, true); } catch { } }
        }
        /// <summary>묶음 안의 데이터 파일이 갈 곳. 앱 데이터 폴더를 벗어나는 이름이면 null</summary>
        public static string ObbTo(string name) { var m = Regex.Match(name ?? "", @"^Android/obb/([A-Za-z]\w*(?:\.\w+)+)/([^/\\]+\.obb)$"); return m.Success && !m.Groups[2].Value.StartsWith("..") ? "/sdcard/Android/obb/" + m.Groups[1].Value + "/" + m.Groups[2].Value : null; }
        /// <summary>풀면 디스크가 가득 차는 묶음은 풀지 않음</summary>
        static void Room(string dir, long need) { long free; try { free = new DriveInfo(Path.GetPathRoot(dir)).AvailableFreeSpace; } catch { return; } if (need < 0 || need > free - (200L << 20)) throw new AdbException(I18n.T("PC 의 저장 공간이 모자라 묶음을 풀지 못했습니다."), ""); }
        static int Density(Device d) { var v = (int)Parse.L(d.P("ro.sf.lcd_density")); return v > 0 ? v : 420; }
        static string[] Langs(Device d) { var v = d.P("persist.sys.locale"); if (v.Length == 0) v = d.P("ro.product.locale"); return (v.Length > 0 ? new[] { v } : new[] { "en" }).Concat(new[] { "ko" }).ToArray(); }

        public static string Flags(InstallOptions o, int sdk)
        {
            var f = ""; if (o.Replace) f += " -r"; if (o.Downgrade) f += " -d"; if (o.Grant) f += " -g"; if (o.TestOnly) f += " -t";
            if (o.LowTarget && sdk >= 34) f += " --bypass-low-target-sdk-block";
            if (Regex.IsMatch(o.User, @"^\d+$") && sdk >= 24) f += " --user " + o.User; if (o.Installer.Length > 0) f += " -i " + Adb.Q(o.Installer); return f;
        }
        static void InstallApks(Device d, List<string> apks, InstallOptions o, Action<string, long, long> report, CancellationToken ct)
        {
            var s = d.Serial; long total = apks.Sum(f => new FileInfo(f).Length), done = 0; bool cmd = Adb.Has(s, "cmd");
            string pm = cmd ? "cmd package" : "pm", flags = Flags(o, d.Sdk);
            if (apks.Count == 0) throw new AdbException(I18n.T("이 기기에 맞는 APK 가 없습니다."), "");
            if (apks.Count == 1) { Stream1(s, (cmd ? "exec:" : "shell:") + pm + " install" + flags + " -S " + total, apks[0], n => report?.Invoke(Path.GetFileName(apks[0]), n, total), ct); return; }
            var cr = Adb.Shell(s, pm + " install-create" + flags + " -S " + total); var id = Regex.Match(cr.Out, @"\[(\d+)\]"); if (!id.Success) throw new AdbException(cr.All);
            try
            {
                for (int i = 0; i < apks.Count; i++)
                {
                    long len = new FileInfo(apks[i]).Length, at = done; var nm = Path.GetFileName(apks[i]);
                    Stream1(s, (cmd ? "exec:" : "shell:") + pm + " install-write -S " + len + " " + id.Groups[1].Value + " " + i + "_" + Regex.Replace(nm, @"[^\w.\-]", "_") + " -", apks[i], n => report?.Invoke(nm, at + n, total), ct); done += len;
                }
                report?.Invoke(I18n.T("마무리하는 중"), total, total);
                var c = Adb.Shell(s, pm + " install-commit " + id.Groups[1].Value, 180000); if (!c.All.Contains("Success")) throw new AdbException(c.All);
            }
            catch { try { Adb.Shell(s, pm + " install-abandon " + id.Groups[1].Value); } catch { } throw; }
        }
        static void Stream1(string serial, string service, string file, Action<long> progress, CancellationToken ct)
        {
            using (var c = Adb.Open(serial, service, 300000)) using (ct.Register(c.Dispose))
                try
                {
                    var b = new byte[1 << 16]; long done = 0; int n;
                    try { using (var i = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 18)) while ((n = i.Read(b, 0, b.Length)) > 0) { c.Write(b, 0, n); done += n; progress?.Invoke(done); } } catch (IOException ex) when (ex.InnerException is global::System.Net.Sockets.SocketException) { }
                    var o = global::System.Text.Encoding.UTF8.GetString(c.ReadAll()).Trim(); if (!o.Contains("Success")) throw new AdbException(o.Length > 0 ? o : "INSTALL_FAILED_ABORTED");
                }
                catch (Exception) when (ct.IsCancellationRequested) { throw new OperationCanceledException(ct); }
        }

        // ── 다루기 ──
        static void Ok(ShellResult r) { if (r.Code != 0 || r.All.Contains("Failure") || r.Out.StartsWith("Error") || r.Err.Contains("Exception")) throw new AdbException(r.All); }
        public static void Uninstall(string s, string pkg, bool keepData = false) => Ok(Adb.Shell(s, "pm uninstall" + (keepData ? " -k" : "") + " --user 0 " + Adb.Q(pkg), 60000));
        /// <summary>제거한 시스템 앱을 이 사용자에게 다시</summary>
        public static void Restore(string s, string pkg) => Ok(Adb.Shell(s, "cmd package install-existing --user 0 " + Adb.Q(pkg), 60000));
        public static void Enable(string s, string pkg, bool on) => Ok(Adb.Shell(s, (on ? "pm enable --user 0 " : "pm disable-user --user 0 ") + Adb.Q(pkg)));
        public static void Clear(string s, string pkg) => Ok(Adb.Shell(s, "pm clear --user 0 " + Adb.Q(pkg), 60000));
        public static void Stop(string s, string pkg) => Ok(Adb.Shell(s, "am force-stop " + Adb.Q(pkg)));
        public static void Launch(string s, string pkg, string display = null)
        {
            var a = Adb.Shell(s, "cmd package resolve-activity --brief -c android.intent.category.LAUNCHER " + Adb.Q(pkg)).Out.Trim().Split('\n').Last().Trim();
            if (a.Contains("/")) { var r = Adb.Shell(s, "am start" + (display != null ? " --display " + display : "") + " -n " + Adb.Q(a)); Ok(r); return; }
            var m = Adb.Shell(s, "monkey -p " + Adb.Q(pkg) + " -c android.intent.category.LAUNCHER 1"); if (m.All.Contains("No activities found")) throw new AdbException(I18n.T("열 수 있는 화면이 없는 앱입니다."), m.All);
        }
        public static void Grant(string s, string pkg, string perm, bool on) => Ok(Adb.Shell(s, "pm " + (on ? "grant" : "revoke") + " --user 0 " + Adb.Q(pkg) + " " + Adb.Q(perm)));
        public static List<string> Paths(string s, string pkg) => Pk(Adb.Shell(s, "pm path --user 0 " + Adb.Q(pkg)).Out).ToList();
        public static string Dump(string s, string pkg) => Adb.Shell(s, "dumpsys package " + Adb.Q(pkg), 30000).Out;
        public static string SafeName(string n) => Safe.FileName((n ?? "").Trim());
        /// <summary>APK 꺼내기: 하나면 .apk, 나뉜 앱이면 .apks (묶음) 로</summary>
        public static string Extract(string s, AppItem a, string dir, Action<string, long, long> report = null, CancellationToken ct = default)
        {
            var p = Paths(s, a.Package); if (p.Count == 0) throw new AdbException("No such file or directory"); Directory.CreateDirectory(dir);
            var name = SafeName(a.Name + "-" + (a.Version.Length > 0 ? a.Version : a.Code.ToString())); long done = 0;
            using (var y = new AdbSync(s)) using (ct.Register(y.Abort))
            {
                var st = p.Select(x => y.Stat(x)).ToList(); long total = st.Sum(x => x.Size); var to = Path.Combine(dir, Transfer.Free(dir, name + (p.Count == 1 ? ".apk" : ".apks")));
                try
                {
                    if (p.Count == 1) { using (var o = File.Create(to)) y.Pull(p[0], o, n => report?.Invoke(a.Name, n, total), ct); return to; }
                    using (var z = new ZipArchive(File.Create(to), ZipArchiveMode.Create)) foreach (var x in st) { long at = done; using (var o = z.CreateEntry(Safe.FileName(x.Name), CompressionLevel.NoCompression).Open()) y.Pull(x.Path, o, n => report?.Invoke(a.Name, at + n, total), ct); done += x.Size; }
                    return to;
                }
                catch { try { File.Delete(to); } catch { } if (ct.IsCancellationRequested) throw new OperationCanceledException(ct); throw; }
            }
        }
    }
}
