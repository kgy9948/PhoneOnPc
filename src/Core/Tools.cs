// 같이 든 공식 scrcpy 묶음 (scrcpy.exe · scrcpy-server · adb.exe) 의 위치
using System;
using System.IO;
using System.Linq;
using NowKit;

namespace PhoneOnPc
{
    public static class Tools
    {
        public const string ScrcpyVersion = "5.2";
        /// <summary>앱 옆의 tools 폴더 (NOTICE · 라이선스와 함께)</summary>
        public static string Dir => Path.Combine(Kit.ExeDir, "tools");
        public static string Scrcpy => Path.Combine(Dir, "scrcpy.exe");
        public static string Server => Path.Combine(Dir, "scrcpy-server");
        public static bool Ready => File.Exists(Scrcpy) && File.Exists(Server) && File.Exists(Path.Combine(Dir, "adb.exe"));

        static readonly string[] AdbFiles = { "adb.exe", "AdbWinApi.dll", "AdbWinUsbApi.dll" };
        /// <summary>서버로 켤 adb: 사용자가 고른 것 → 설정 폴더에 둔 사본 (서버가 켜져 있어도 앱 폴더를 바꾸거나 지울 수 있게)</summary>
        public static string ServerAdb()
        {
            var own = Kit.Get("adb.exe", ""); if (own.Length > 0 && File.Exists(own)) return own;
            try
            {
                var dir = Path.Combine(Kit.DataDir, "adb-" + ScrcpyVersion);
                foreach (var f in AdbFiles)
                {
                    var from = Path.Combine(Dir, f); var to = Path.Combine(dir, f);
                    if (!File.Exists(from)) return File.Exists(Path.Combine(dir, "adb.exe")) ? Path.Combine(dir, "adb.exe") : null;
                    var want = File.ReadAllBytes(from); if (File.Exists(to) && want.SequenceEqual(File.ReadAllBytes(to))) continue;   // 크기가 아니라 내용으로 (덜 쓰였거나 바뀐 사본을 켜지 않게)
                    Directory.CreateDirectory(dir); File.WriteAllBytes(to, want);   // 복사 대신 새로 씀: 인터넷에서 받은 표시가 따라오지 않게
                }
                return Path.Combine(dir, "adb.exe");
            }
            catch (Exception ex) { Kit.Log("adb 사본을 만들지 못함: " + ex.Message); var a = Path.Combine(Dir, "adb.exe"); return File.Exists(a) ? a : null; }
        }
        /// <summary>옛 버전의 adb 사본 지우기 (쓰는 중이면 다음에)</summary>
        public static void CleanOld() { try { foreach (var d in Directory.GetDirectories(Kit.DataDir, "adb-*").Where(d => !d.EndsWith("adb-" + ScrcpyVersion))) try { Directory.Delete(d, true); } catch { } } catch { } }
    }
}
