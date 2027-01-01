// Windows 쪽 도움: 자식 프로세스 묶음(앱이 끝나면 같이 끝남) · scrcpy 창 찾기 · 끼워 넣기 · 닫기
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace PhoneOnPc
{
    static class Job
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateJobObject(IntPtr a, string n);
        [DllImport("kernel32.dll")] static extern bool AssignProcessToJobObject(IntPtr j, IntPtr p);
        [DllImport("kernel32.dll")] static extern bool SetInformationJobObject(IntPtr j, int c, IntPtr p, int n);
        static readonly IntPtr H = Make();
        static IntPtr Make()
        {
            var h = CreateJobObject(IntPtr.Zero, null); int n = IntPtr.Size == 8 ? 144 : 112; var p = Marshal.AllocHGlobal(n);
            for (int i = 0; i < n; i++) Marshal.WriteByte(p, i, 0); Marshal.WriteInt32(p, 16, 0x2000 | 0x1000);   // KILL_ON_JOB_CLOSE | SILENT_BREAKAWAY_OK (scrcpy 가 켠 adb 서버는 남게)
            SetInformationJobObject(h, 9, p, n); Marshal.FreeHGlobal(p); return h;
        }
        public static void Add(Process p) { try { AssignProcessToJobObject(H, p.Handle); } catch { } }
    }

    public static class Win
    {
        delegate bool EnumProc(IntPtr h, IntPtr l);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc p, IntPtr l);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out int pid);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder b, int n);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, int m, IntPtr w, IntPtr l);
        [DllImport("user32.dll", SetLastError = true)] public static extern IntPtr SetParent(IntPtr c, IntPtr p);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] static extern IntPtr GetLong(IntPtr h, int i);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] static extern IntPtr SetLong(IntPtr h, int i, IntPtr v);
        [DllImport("user32.dll")] public static extern bool MoveWindow(IntPtr h, int x, int y, int w, int hh, bool r);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr a, int x, int y, int w, int hh, uint f);
        [DllImport("user32.dll")] public static extern IntPtr SetFocus(IntPtr h);
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int c);
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern bool AttachThreadInput(uint a, uint b, bool on);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool AttachConsole(int pid);
        [DllImport("kernel32.dll")] static extern bool FreeConsole();
        [DllImport("kernel32.dll")] static extern bool GenerateConsoleCtrlEvent(uint e, uint g);
        [DllImport("kernel32.dll")] static extern bool SetConsoleCtrlHandler(IntPtr h, bool add);
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }

        public static List<IntPtr> Windows(int pid)
        {
            var r = new List<IntPtr>(); EnumWindows((h, l) => { GetWindowThreadProcessId(h, out int p); if (p == pid && IsWindowVisible(h)) { var b = new StringBuilder(64); GetClassName(h, b, 64); if (!b.ToString().Contains("Console")) r.Add(h); } return true; }, IntPtr.Zero); return r;
        }
        public static bool CloseWindows(int pid) { var w = Windows(pid); foreach (var h in w) PostMessage(h, 0x10, IntPtr.Zero, IntPtr.Zero); return w.Count > 0; }
        public static void Close(IntPtr h) => PostMessage(h, 0x10, IntPtr.Zero, IntPtr.Zero);
        /// <summary>창이 없는 녹화: 콘솔 Ctrl+C 로 끝내야 파일이 마무리됨</summary>
        public static bool CtrlC(Process p)
        {
            lock (typeof(Win))
            {
                bool own = false; if (!AttachConsole(p.Id)) { FreeConsole(); own = true; if (!AttachConsole(p.Id)) return false; }
                SetConsoleCtrlHandler(IntPtr.Zero, true); GenerateConsoleCtrlEvent(0, 0); System.Threading.Thread.Sleep(200); FreeConsole(); if (own) AttachConsole(-1);
                SetConsoleCtrlHandler(IntPtr.Zero, false); return true;
            }
        }
        const int Style = -16, Ex = -20;
        /// <summary>다른 프로그램의 창을 우리 패널 안에 넣음</summary>
        public static void Embed(IntPtr child, IntPtr parent, int w, int h)
        {
            long st = GetLong(child, Style).ToInt64(); st &= ~(0x00C00000L | 0x00040000L | 0x00080000L | 0x00020000L | 0x00010000L | 0x80000000L); st |= 0x40000000L;   // 제목 · 테두리 없이, WS_CHILD
            SetLong(child, Style, new IntPtr(st)); long ex = GetLong(child, Ex).ToInt64(); SetLong(child, Ex, new IntPtr(ex & ~0x00040300L));
            SetParent(child, parent); SetWindowPos(child, IntPtr.Zero, 0, 0, w, h, 0x0020 | 0x0040 | 0x0010 | 0x0004);
        }
        public static (int w, int h) Client(IntPtr h) { GetClientRect(h, out var r); return (r.R - r.L, r.B - r.T); }
        /// <summary>끼워 넣은 창에 키보드를 넘김</summary>
        public static void Focus(IntPtr child) { uint t = GetWindowThreadProcessId(child, out _), me = GetCurrentThreadId(); AttachThreadInput(me, t, true); SetFocus(child); AttachThreadInput(me, t, false); }
    }
}
