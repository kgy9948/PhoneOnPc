// 기기가 준 이름 · 파일을 PC 에서 안전하게 다루기 (기기 쪽은 믿지 않음)
using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace PhoneOnPc
{
    public static class Safe
    {
        /// <summary>PC 에 쓸 수 있는 파일 이름: 경로 글자 · 끝의 점과 빈칸 · 장치 이름(CON, NUL …)을 없앰. 폴더를 벗어나는 이름이 될 수 없음</summary>
        public static string FileName(string n)
        {
            n = n ?? ""; foreach (var c in Path.GetInvalidFileNameChars()) n = n.Replace(c, '_'); n = n.TrimEnd(' ', '.'); if (n.Length == 0) return "_";
            if (Regex.IsMatch(n, @"^(CON|PRN|AUX|NUL|CONIN\$|CONOUT\$|COM[0-9¹²³]|LPT[0-9¹²³])\s*(\.|$)", RegexOptions.IgnoreCase)) n = "_" + n;
            if (n.Length <= 200) return n; var x = Path.GetExtension(n); if (x.Length > 20) x = ""; return n.Substring(0, 200 - x.Length).TrimEnd(' ', '.') + x;
        }
        /// <summary>화면 · 콘솔에 보일 글: 제어 글자(콘솔을 조종하는 ESC 등)와 글 방향을 뒤집는 글자를 없앰</summary>
        public static string Line(string s, int max = 400)
        {
            if (string.IsNullOrEmpty(s)) return ""; var b = new StringBuilder();
            foreach (var c in s) { if (b.Length >= max) break; b.Append(char.IsControl(c) || c >= '\u202A' && c <= '\u202E' || c >= '\u2066' && c <= '\u2069' || c == '\u200E' || c == '\u200F' ? '\uFFFD' : c); }
            return b.ToString();
        }

        static readonly string[] Media = { ".jpg", ".jpeg", ".png", ".gif", ".webp", ".bmp", ".heic", ".heif", ".avif", ".tif", ".tiff", ".mp4", ".m4v", ".mkv", ".webm", ".mov", ".avi", ".3gp", ".mp3", ".m4a", ".aac", ".ogg", ".opus", ".flac", ".wav", ".amr", ".pdf", ".txt", ".log", ".csv", ".md", ".srt" };
        static readonly string[] Docs = { ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx", ".hwp", ".hwpx", ".zip", ".7z", ".rar" };
        /// <summary>두 번 눌러 바로 열어도 되는 종류인가. 아는 것만 허락 (실행되는 종류를 모두 꼽을 수는 없으므로). 이름은 PC 에 저장될 모습으로 봄</summary>
        public static bool CanOpen(string name) { var x = Path.GetExtension(FileName(name)).ToLowerInvariant(); return Media.Contains(x) || Docs.Contains(x); }
        public static bool IsMedia(string name) => Media.Contains(Path.GetExtension(FileName(name)).ToLowerInvariant());

        /// <summary>PNG · JPEG · GIF · BMP · WebP · TIFF 로 시작하는가. 그 밖의 것(WMF · EMF 등)은 Windows 의 그림 해석기에 넘기지 않음</summary>
        public static bool IsPicture(byte[] b)
        {
            bool At(int i, params int[] v) => b != null && b.Length >= i + v.Length && !v.Where((x, k) => b[i + k] != x).Any();
            return At(0, 0x89, 'P', 'N', 'G') || At(0, 0xFF, 0xD8, 0xFF) || At(0, 'G', 'I', 'F', '8') || At(0, 'B', 'M') || At(0, 'R', 'I', 'F', 'F') && At(8, 'W', 'E', 'B', 'P') || At(0, 'I', 'I', 42, 0) || At(0, 'M', 'M', 0, 42);
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFileW(string n, uint access, uint share, IntPtr sec, uint how, uint flags, IntPtr t);
        /// <summary>'밖에서 온 파일' 표시: Windows 가 실행하기 전에 묻고, Office 가 제한된 보기로 엶 (NTFS 가 아니면 조용히 넘어감)</summary>
        public static bool Mark(string file)
        {
            try
            {
                using (var h = CreateFileW(@"\\?\" + Path.GetFullPath(file) + ":Zone.Identifier", 0x40000000, 0, IntPtr.Zero, 2, 0x80, IntPtr.Zero))
                { if (h.IsInvalid) return false; using (var s = new FileStream(h, FileAccess.Write)) { var b = Encoding.ASCII.GetBytes("[ZoneTransfer]\r\nZoneId=3\r\n"); s.Write(b, 0, b.Length); } return true; }
            }
            catch { return false; }
        }

        /// <summary>'PC 에서 열기' 로 잠깐 받은 파일들. 남이 보지 않게 켤 때와 끝낼 때 지움 (열려 있는 것은 다음에)</summary>
        public static string TempDir => Path.Combine(Path.GetTempPath(), "PhoneOnPc");
        public static void CleanTemp() { try { if (Directory.Exists(TempDir)) foreach (var d in Directory.GetDirectories(TempDir)) try { Directory.Delete(d, true); } catch { } } catch { } }
    }
}
