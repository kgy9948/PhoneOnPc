using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using NowKit;

namespace PhoneOnPc.Tests
{
    static class T
    {
        static int _ok, _bad;
        public static void Is(object got, object want, string what) { if (Equals(got, want) || Convert.ToString(got) == Convert.ToString(want)) _ok++; else { _bad++; Console.WriteLine("FAIL " + what + "\n  got  " + got + "\n  want " + want); } }
        public static void True(bool b, string what) { if (b) _ok++; else { _bad++; Console.WriteLine("FAIL " + what); } }
        public static void Throws(Action a, string what) { try { a(); } catch { _ok++; return; } _bad++; Console.WriteLine("FAIL (no error) " + what); }

        [STAThread]
        static int Main(string[] a)
        {
            Console.OutputEncoding = Encoding.UTF8;
            Kit.Meta = new AppMeta { Name = "PhoneOnPc", OldNames = new[] { "AdbNow" }, Repo = "kgy9948/PhoneOnPc" };
            typeof(Kit).GetField("_data", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).SetValue(null, Directory.CreateDirectory(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "testdata")).FullName);   // 사용자 설정을 건드리지 않음
            I18n.Init("ko");
            if (a.Length >= 2 && a[0] == "live") Live.Run(a[1], a.Length > 2 ? a[2] : Path.Combine(Path.GetTempPath(), "phoneonpc-live"));
            else { ParseTests.Run(); SafeTests.Run(); }
            Console.WriteLine((_bad == 0 ? "OK " : "FAILED ") + _ok + " passed, " + _bad + " failed"); return _bad == 0 ? 0 : 1;
        }
    }

    static class ParseTests
    {
        public static void Run()
        {
            var dv = Parse.Devices("emulator-5554          device product:sdk_gphone64_x86_64 model:sdk_gphone64 device:emu64xa transport_id:1\nEXAMPLEX\tunauthorized usb:1-3 transport_id:4\n192.168.0.7:41237\toffline\nadb-EXAMPLE90-a1b2c3._adb-tls-connect._tcp device product:q model:SM_F000N device:q transport_id:9\nXYZ no permissions (user in plugdev group); see [http://developer.android.com/tools/device.html] usb:1-2\n\n");
            T.Is(dv.Count, 5, "devices count"); T.Is(dv[0].state, "device", "state"); T.Is(dv[0].info["model"], "sdk_gphone64", "model"); T.Is(dv[1].state, "unauthorized", "unauth"); T.Is(dv[1].info["usb"], "1-3", "usb"); T.Is(dv[4].state, "no permissions", "noperm");
            var d = new Device { Serial = dv[3].serial, State = "device" }; T.True(d.Wireless, "tls wireless"); T.Is(d.Id, "EXAMPLE90", "id from mdns name"); T.True(new Device { Serial = "192.168.0.7:5555" }.Wireless, "ip wireless"); T.True(!new Device { Serial = "EXAMPLEX" }.Wireless, "usb"); T.True(!new Device { Serial = "emulator-5554" }.Wireless, "emu");
            var ms = Parse.Mdns("adb-EXAMPLE90-a1b2c3\t_adb-tls-connect._tcp\t192.168.0.5:37123\nstudio-abc\t_adb-tls-pairing._tcp.\t192.168.0.5:40001\nadb-X\t_adb._tcp\t10.0.0.2:5555\n");
            T.Is(ms.Count, 3, "mdns"); T.Is(ms[0].Serial, "EXAMPLE90", "mdns serial"); T.True(ms[1].Pairing, "pairing"); T.Is(ms[1].Ip, "192.168.0.5", "ip"); T.True(ms[0].Tls && !ms[2].Tls, "tls");
            var gp = Parse.GetProp("[ro.product.model]: [SM-F000N]\n[a.multi]: [one\ntwo]\n[empty]: []\n[x]: [has ] bracket]\n"); T.Is(gp["ro.product.model"], "SM-F000N", "prop"); T.Is(gp["a.multi"], "one\ntwo", "multi"); T.Is(gp["empty"], "", "empty"); T.Is(gp["x"], "has ] bracket", "bracket");
            var b = Parse.Battery("Current Battery Service state:\n  AC powered: false\n  USB powered: true\n  status: 2\n  health: 2\n  level: 87\n  scale: 100\n  voltage: 4312\n  temperature: 315\n"); T.Is(b.Level, 87, "level"); T.True(b.Charging, "charging"); T.Is(b.Temp, 31.5, "temp"); T.Is(b.Volt, 4.312, "volt"); T.Is(b.Plug, "USB", "plug"); T.Is(Parse.Battery("nothing").Level, -1, "no battery");
            var c1 = Parse.CpuStat("cpu  100 0 100 700 100 0 0 0 0 0\ncpu0 50 0 50 350 50 0 0 0 0 0\nintr 1\n"); T.Is(c1["cpu"].Total, 1000, "cpu total"); T.Is(c1["cpu"].Busy, 200, "cpu busy"); T.Is(c1.Count, 2, "cores");
            var ps = Parse.PidStat("1234 (com.app (x) y) S 1 1 0 0 -1 4 0 0 0 0 300 200 0 0 20 0 10 0 555 1000000 2500 18446744073709551615 1 1\nbad\n"); T.Is(ps[1234].ticks, 500, "pid ticks"); T.Is(ps[1234].rssPages, 2500, "rss"); T.Is(ps[1234].comm, "com.app (x) y", "comm");
            var pl = Parse.Ps("  PID  PPID USER         S   RSS NAME\n    1     0 root         S 12345 init\n 2222   900 u0_a12       S 99999 com.my app\n"); T.Is(pl.Count, 2, "ps"); T.Is(pl[1].Name, "com.my app", "ps name"); T.Is(pl[1].Rss, 99999L * 1024, "ps rss");
            T.Is(Parse.NetDev("Inter-|\n face |\n    lo: 5 1 0 0 0 0 0 0 5 1 0 0\n wlan0: 1000 1 0 0 0 0 0 0 200 1 0 0\nrmnet0: 10 0 0 0 0 0 0 0 20 0 0 0\n"), (1010L, 220L), "netdev");
            T.Is(Parse.MemInfo("MemTotal:        8000 kB\nActive(anon): 5 kB\n")["MemTotal"], 8000L * 1024, "meminfo");
            var th = Parse.Thermal("Cached temperatures:\n Temperature{mValue=99.0, mType=0, mName=OLD, mStatus=0}\nCurrent temperatures from HAL:\n\tTemperature{mValue=41.5, mType=0, mName=CPU0, mStatus=0}\n\tTemperature{mValue=-1, mType=3, mName=skin, mStatus=0}\nCurrent cooling devices from HAL:\n"); T.Is(th.Count, 1, "thermal"); T.Is(th[0].c, 41.5, "thermal value");
            var lt = Parse.Log("12-24 01:02:03.456  1234  5678 I vendor.foo@1.0::IBar: up: ok"); T.Is(lt.Tag, "vendor.foo@1.0::IBar", "log tag with colons"); T.Is(lt.Text, "up: ok", "log text after it"); T.Is(Parse.Log("12-24 01:02:03.456  1234  5678 I Tag     :").Text, "", "empty log text");
            var lg = Parse.Log("12-24 01:02:03.456  1234  5678 E ActivityManager: ANR in com.x: reason"); T.Is(lg.Tag, "ActivityManager", "log tag"); T.Is(lg.Text, "ANR in com.x: reason", "log text"); T.Is(lg.Level, 'E', "log level"); T.Is(Parse.Log("12-24 01:02:03.456  1234  5678 W Tag with space : hi").Tag, "Tag with space", "tag space"); T.Is(Parse.Log("12-24 01:02:03.456  1234  5678 I : hi")?.Text, "hi", "empty tag"); T.True(Parse.Log("--------- beginning of main") == null, "divider"); T.Is(Parse.Log("2026-12-24 01:02:03.456  root  1234  5678 D T: x").Pid, 1234, "year+uid");
            var ui = Parse.Ui("UI hierchary dumped to: /dev/tty\n<?xml version='1.0' encoding='UTF-8' standalone='yes' ?><hierarchy rotation=\"0\"><node index=\"0\" text=\"\" resource-id=\"\" class=\"android.widget.FrameLayout\" bounds=\"[0,0][1080,2400]\"><node index=\"0\" text=\"확인 &amp; &#10;끝&#1;\" resource-id=\"com.x:id/ok\" class=\"android.widget.Button\" clickable=\"true\" bounds=\"[100,200][300,260]\" /><node class=\"android.widget.Button\" bounds=\"[100,300][300,360]\" /></node></hierarchy>");
            T.Is(ui.All().Count(), 4, "ui nodes"); var hit = ui.Hit(150, 220); T.Is(hit.Id, "com.x:id/ok", "hit"); T.Is(hit.Short, "Button", "short"); T.Is(hit.W, 200, "w"); T.Is(ui.Hit(150, 320).XPath, "/hierarchy/android.widget.FrameLayout[1]/android.widget.Button[2]", "xpath"); T.True(Parse.Ui("ERROR: could not get idle state.") == null, "ui error");
            T.Is(Parse.Df("Filesystem 1K-blocks Used Available Use% Mounted on\n/dev/block/dm-5 1000 400 600 40% /data\n", "/data"), (1024000L, 409600L), "df"); T.Is(Parse.WmSize("Physical size: 1080x2400\nOverride size: 720x1600\n"), (720, 1600), "wm size");
            T.Is(Parse.WifiIp("1: lo: <LOOPBACK>\n    inet 127.0.0.1/8 scope host lo\n5: rmnet1: <UP>\n    inet 10.20.30.40/30 scope\n30: wlan0: <UP>\n    inet 192.168.0.23/24 brd 192.168.0.255 scope global wlan0\n"), "192.168.0.23", "wifi ip"); T.Is(Parse.WifiIp("192.168.1.0/24 dev wlan0 proto kernel scope link src 192.168.1.9\n"), "192.168.1.9", "ip route"); T.True(Parse.WifiIp("5: rmnet1: <UP>\n    inet 10.20.30.40/30\n") == null, "mobile only");
            var kv = Parse.KeyValues("a=1\nlong=x\nmore\nempty=\n"); T.Is(kv.Count, 3, "kv"); T.Is(kv[1].v, "x\nmore", "kv multi");
            var pm = Parse.Permissions("    install permissions:\n      android.permission.INTERNET: granted=true\n    User 0: ceDataInode=1 installed=true\n      gids=[3003]\n      runtime permissions:\n        android.permission.CAMERA: granted=false, flags=[ USER_SET ]\n        android.permission.READ_CONTACTS: granted=true\n    User 95: x\n      runtime permissions:\n        android.permission.RECORD_AUDIO: granted=true\n"); T.Is(pm.Count, 3, "perms"); T.True(pm[0].granted && !pm[0].runtime && !pm[1].granted && pm[1].runtime && pm[2].granted, "perm values");
            T.Is(Parse.TopActivity("  topResumedActivity=ActivityRecord{abc u0 com.android.settings/.Settings t12}\n"), "com.android.settings/.Settings", "top"); T.Is(Parse.TopActivity("  mCurrentFocus=Window{3a u0 com.a.b/com.a.b.Main}"), "com.a.b/com.a.b.Main", "focus");
            T.Is(Parse.Latency("16666666\n0\t0\t0\n100\t200\t300\n400\t9223372036854775807\t500\n").Count, 1, "latency");
            T.Is(string.Join(",", Parse.DevSockets("0: 2 @chrome_devtools_remote\n0: 3 @webview_devtools_remote_123\n0: 3 @webview_devtools_remote_123\n0: @x\n")), "chrome_devtools_remote,webview_devtools_remote_123", "sockets");
            foreach (var (i, o) in new[] { ("192.168.0.7", "192.168.0.7:5555"), ("192.168.0.7:37000", "192.168.0.7:37000"), (" tv.local ", "tv.local:5555"), ("[fe80::1]:5555", "[fe80::1]:5555"), ("fe80::1", "[fe80::1]:5555"), ("a:b", null), ("1.2.3.4:99999", null), ("a b", null), ("", null), ("adb connect 1.2.3.4:5", "1.2.3.4:5"), ("x;reboot", null) }) T.Is(Parse.Address(i), o, "address " + i);
            T.True(Parse.DisplaySpec("1920x1080/240") && Parse.DisplaySpec("/240") && Parse.DisplaySpec("") && !Parse.DisplaySpec("1920") && !Parse.DisplaySpec("1x1 --x"), "display spec");
            T.Is(RFile.PermText(0x41ED), "drwxr-xr-x", "perm dir"); T.Is(RFile.PermText(0x81A4), "-rw-r--r--", "perm file"); T.Is(Adb.Q("it's"), "'it'\\''s'", "quote");

            // 앱 목록 · 나뉜 APK 고르기
            var hl = Apps.ParseHelper("junk\n{\"p\":\"com.a\",\"l\":\"가나 \\\"다\\\"\",\"v\":\"1.2\",\"c\":12,\"u\":10123,\"t\":35,\"m\":26,\"s\":false,\"e\":true,\"d\":false,\"f\":1700000000000,\"w\":1700000000000,\"z\":2048,\"n\":2,\"src\":\"/data/app/x/base.apk\",\"i\":\"com.android.vending\",\"a\":true}\n"); T.Is(hl.Count, 1, "helper"); T.Is(hl[0].Name, "가나 \"다\"", "label"); T.Is(hl[0].Splits, 2, "splits");
            var pmL = Apps.ParsePm("package:/data/app/~~x==/com.a-1==/base.apk=com.a versionCode:7 uid:10100\npackage:/system/app/B.apk=b.c\n", "package:com.a\n", "package:b.c\n"); T.Is(pmL.Count, 2, "pm"); T.True(!pmL[0].System && pmL[1].System && !pmL[1].Enabled, "pm flags"); T.Is(pmL[0].Source, "/data/app/~~x==/com.a-1==/base.apk", "pm path"); T.Is(pmL[0].Code, 7, "pm code");
            var sp = Apps.PickSplits(new List<string> { "base.apk", "split_config.arm64_v8a.apk", "split_config.armeabi_v7a.apk", "split_config.xhdpi.apk", "split_config.xxhdpi.apk", "split_config.ko.apk", "split_config.en.apk", "split_config.fr.apk", "split_feature.apk" }, new[] { "arm64-v8a", "armeabi-v7a" }, 420, new[] { "ko-KR" }); T.Is(string.Join(" ", sp), "base.apk split_config.arm64_v8a.apk split_config.xxhdpi.apk split_config.ko.apk split_config.en.apk split_feature.apk", "splits pick");
            T.Is(string.Join(" ", Apps.PickSplits(new List<string> { "com.x.apk", "config.arm64_v8a.apk", "base-master.apk", "base-xhdpi.apk" }, new[] { "x86_64" }, 160, new[] { "en" })), "com.x.apk base-master.apk base-xhdpi.apk", "splits none for abi");
            T.Is(Apps.Flags(new InstallOptions { Grant = true, LowTarget = true, Downgrade = true }, 35), " -r -d -g -t --bypass-low-target-sdk-block --user 0", "flags"); T.Is(Apps.Flags(new InstallOptions { LowTarget = true, TestOnly = false }, 30), " -r --user 0", "flags old");

            // 미러링 명령줄
            T.Is(string.Join(" ", new MirrorOptions().Args("S1")), "--serial=S1", "default args");
            T.Is(string.Join(" ", Presets.Find("느린 Wi-Fi").O.Args("S")), "--serial=S --max-size=1024 --max-fps=30 --video-bit-rate=2M --video-buffer=50 --audio-bit-rate=64K --audio-buffer=120", "slow preset");
            T.Is(string.Join(" ", Presets.Find("PC 처럼 (새 화면)").O.Args("S")), "--serial=S --new-display=1920x1080/160 --flex-display --keyboard=uhid", "vd preset");
            T.Is(string.Join(" ", Presets.Find("카메라").O.Args("S")), "--serial=S --video-source=camera --camera-facing=back --camera-ar=16:9 --max-size=1920 --no-audio", "camera preset");
            T.Is(string.Join(" ", Presets.Find("OTG").O.Args("S")), "--serial=S --otg", "otg");
            T.Is(string.Join("|", new MirrorOptions { Record = true, RecordFile = @"C:\a b\x.mp4", NoWindow = true, TimeLimit = 5, OnTop = true, Extra = "--print-fps \"--window-title=a b\"", VideoMbps = 0.5 }.Args("S")), "--serial=S|--video-bit-rate=500K|--record=C:\\a b\\x.mp4|--no-window|--time-limit=5|--print-fps|--window-title=a b", "record args");
            var o1 = new MirrorOptions { MaxSize = 800, Audio = false, VideoMbps = 2.5, Title = "x" }; var o2 = MirrorOptions.FromJson(MiniJson.Parse(MiniJson.Write(o1.ToJson()))); T.Is(string.Join(" ", o2.Args("S")), string.Join(" ", o1.Args("S")), "options json"); T.Is(o1.ToJson().Count, 4, "only changed");
            T.True(new MirrorOptions { Source = "camera" }.Problem(new Device { Serial = "a", Props = { ["ro.build.version.sdk"] = "30" } }) != null, "camera needs 31"); T.True(new MirrorOptions { Otg = true }.Problem(new Device { Serial = "1.2.3.4:5555" }) != null, "otg needs usb"); T.True(new MirrorOptions { NoVideo = true, Audio = false }.Problem(null) != null, "nothing"); T.True(new MirrorOptions().Problem(null) == null, "fine");
            foreach (var p in Presets.BuiltIn) T.True(p.O.Problem(null) == null, "preset ok " + p.Name);
            T.True(Explain.Error("failed to connect to '1.1.1.1:5555': Operation timed out (10060)").StartsWith("기기가 대답하지"), "explain 10060"); T.True(Explain.Error("Failure [INSTALL_FAILED_VERSION_DOWNGRADE: x]").Contains("낮은 버전"), "explain downgrade"); T.Is(Explain.Error("weird thing"), "weird thing", "unknown stays"); T.Is(Explain.MakerOf("Redmi").Key, "xiaomi", "maker"); T.Is(Explain.MakerOf("LENOVO").Key, "lenovo", "maker case");
        }
    }
}
