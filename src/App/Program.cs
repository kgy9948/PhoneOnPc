// PhoneOnPc: ADB 로 Android 기기 다루기 (창 + 명령줄)
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using NowKit;

namespace PhoneOnPc
{
    internal static partial class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            Kit.Meta = new AppMeta
            {
                Name = "PhoneOnPc", OldNames = new[] { "AdbNow" }, Repo = "kgy9948/PhoneOnPc", Brand = Color.FromArgb(0x8A, 0x35, 0xBF), BrandDark = Color.FromArgb(0xB8, 0x7F, 0xDB),
                DescKo = "Android 기기를 케이블이나 Wi-Fi 로 PC 에서 다루기", DescEn = "Control Android devices from your PC, over cable or Wi-Fi",
                UpdateKo = "설치하는 동안 열어 둔 휴대폰 화면 · 터미널이 닫힙니다. 녹화 중이면 녹화를 끝낸 뒤에 설치합니다. 짝짓기한 기기 · 저장한 명령 · 매크로는 그대로입니다.",
                UpdateEn = "Open phone screens and terminals close while this installs. If you are recording, it waits until the recording ends. Paired devices, saved commands and macros are kept.",
                NeedsAdmin = false, ExtraThemes = true, Cli = true,
            };
            Adb.Log = Kit.Log;
            if (int.TryParse(Kit.Get("adb.port", ""), out var port) && port > 0 && Environment.GetEnvironmentVariable("ANDROID_ADB_SERVER_PORT") == null) Adb.Port = port;
            if (Updater.HandleApplyUpdate(args)) return 0;
            string a0 = args.Length > 0 ? args[0] : "";
            if (args.Length >= 2 && a0 == "--shot-firstrun") { Setup.Demo = true; FirstRun.Shot(args[1], args.Contains("--en"), Setup.Steps); return 0; }
            if (a0 == "--demo") { MainForm.Demo(); Instance.First(""); Kit.RunGui(() => new MainForm()); return 0; }   // 예시 화면 (기기를 건드리지 않음)
            if (a0 == "--unregister") { Cleanup(); return 0; }
            if (a0 == "--help" || a0 == "-h" || a0 == "/?") return CliMain(new[] { "help" });
            bool file = a0.Length > 0 && Apps.IsPackage(a0) && File.Exists(a0);
            if (a0.Length > 0 && !a0.StartsWith("--") && !file) return CliMain(args);

            int pi = Array.IndexOf(args, "--page"); string req = file ? "install:" + Path.GetFullPath(a0) : pi >= 0 && pi + 1 < args.Length ? "page:" + args[pi + 1] : "";
            if (args.Contains("--first-run")) Kit.Set(FirstRun.DoneKey, false);
            if (!Instance.First(req)) return 0;
            Tools.CleanOld(); Safe.CleanTemp(); Support.Hide = Wireless.Hide; Devices.Start(); Wireless.Start();
            MainForm.StartRequest = req;
            Kit.RunGui(() => new MainForm());
            Wireless.Stop(); Devices.Stop(); MirrorSession.StopAll(); Safe.CleanTemp();
            if (Kit.GetBool("adb.killonexit", false) && Adb.StartedHere) Adb.KillServer();
            return 0;
        }

        /// <summary>제거할 때: 우리 사본으로 켠 adb 서버만 끔 (다른 도구의 서버는 그대로)</summary>
        static void Cleanup()
        {
            try
            {
                var dir = Path.GetFullPath(Kit.DataDir);
                foreach (var p in System.Diagnostics.Process.GetProcessesByName("adb"))
                    try { if (p.MainModule.FileName.StartsWith(dir, StringComparison.OrdinalIgnoreCase)) { p.Kill(); p.WaitForExit(3000); } } catch { }
                foreach (var d in Directory.GetDirectories(dir, "adb-*")) try { Directory.Delete(d, true); } catch { }
            }
            catch { }
        }
    }
}
