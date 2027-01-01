// 화면 미러링: scrcpy 옵션 묶음(프리셋) → 명령줄, 실행 중인 창 관리
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using NowKit;

namespace PhoneOnPc
{
    /// <summary>미러링 설정. 빈칸 · 0 = scrcpy 기본값</summary>
    public sealed class MirrorOptions
    {
        // 영상
        public string Source = "display"; public int MaxSize, MaxFps; public double VideoMbps; public string VideoCodec = "", Crop = "", CaptureOrientation = "", DisplayId = "", Angle = ""; public int VideoBuffer; public bool NoVideo;
        // 새 화면
        public string NewDisplay = ""; public bool Flex, VdDesktop, NoVdDecorations, KeepContent; public string StartApp = "";
        // 카메라
        public string CameraFacing = "", CameraSize = "", CameraId = "", CameraAr = ""; public int CameraFps; public bool Torch; public string CameraZoom = "";
        // 소리
        public bool Audio = true, AudioDup; public string AudioSource = "", AudioCodec = ""; public int AudioKbps, AudioBuffer;
        // 조작
        public bool Control = true, ClipboardSync = true, Hover = true, RawKeys; public string Keyboard = "", Mouse = "", Gamepad = ""; public bool Otg;
        // 기기
        public bool ScreenOff, StayAwake, KeepActive, ShowTouches, PowerOffOnClose, NoPowerOn; public int ScreenOffTimeout;
        // 창
        public bool OnTop, Fullscreen, Borderless, NoScreensaver, NoAspectLock; public string RenderFit = "", Title = "", Orientation = "";
        // 녹화
        public bool Record, NoWindow; public string RecordFormat = "mp4"; public int TimeLimit; public string RecordFile = "";
        public string Extra = "";

        static readonly System.Reflection.FieldInfo[] F = typeof(MirrorOptions).GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
        public Dictionary<string, object> ToJson() { var d = new Dictionary<string, object>(); var def = new MirrorOptions(); foreach (var f in F) { var v = f.GetValue(this); if (!Equals(v, f.GetValue(def))) d[f.Name] = v is int i ? (double)i : v; } return d; }
        public static MirrorOptions FromJson(object o)
        {
            var r = new MirrorOptions(); if (!(o is Dictionary<string, object> d)) return r;
            foreach (var f in F) if (d.TryGetValue(f.Name, out var v) && v != null) try { f.SetValue(r, f.FieldType == typeof(int) ? (object)(int)Convert.ToDouble(v, CultureInfo.InvariantCulture) : Convert.ChangeType(v, f.FieldType, CultureInfo.InvariantCulture)); } catch { }
            return r;
        }
        public MirrorOptions Clone() => FromJson(ToJson());

        /// <summary>scrcpy 에 줄 인자</summary>
        public List<string> Args(string serial)
        {
            var a = new List<string>(); void Add(string s) => a.Add(s); string Num(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);
            Add("--serial=" + serial);
            if (Otg) { Add("--otg"); if (Keyboard == "disabled") Add("--keyboard=disabled"); if (Mouse == "disabled") Add("--mouse=disabled"); if (Gamepad.Length > 0 && Gamepad != "disabled") Add("--gamepad=aoa"); Window(a); a.AddRange(Split(Extra)); return a; }
            bool cam = Source == "camera";
            if (NoVideo) Add("--no-video");
            else
            {
                if (cam)
                {
                    Add("--video-source=camera"); if (CameraId.Length > 0) Add("--camera-id=" + CameraId); else if (CameraFacing.Length > 0) Add("--camera-facing=" + CameraFacing);
                    if (CameraSize.Length > 0) Add("--camera-size=" + CameraSize); else if (CameraAr.Length > 0) Add("--camera-ar=" + CameraAr);
                    if (CameraFps > 0) Add("--camera-fps=" + CameraFps); if (Torch) Add("--camera-torch"); if (CameraZoom.Length > 0) Add("--camera-zoom=" + CameraZoom);
                }
                else if (Source == "new")
                {
                    Add(NewDisplay.Length > 0 ? "--new-display=" + NewDisplay : "--new-display"); if (Flex) Add("--flex-display"); if (VdDesktop) Add("--vd-desktop-mode"); else if (NoVdDecorations) Add("--no-vd-system-decorations"); if (KeepContent) Add("--no-vd-destroy-content");
                }
                else if (DisplayId.Length > 0) Add("--display-id=" + DisplayId);
                if (MaxSize > 0 && !(cam && CameraSize.Length > 0)) Add("--max-size=" + MaxSize); if (MaxFps > 0 && !cam) Add("--max-fps=" + MaxFps); if (VideoMbps > 0) Add("--video-bit-rate=" + (VideoMbps < 1 ? Num(VideoMbps * 1000) + "K" : Math.Round(VideoMbps * 1000) % 1000 == 0 ? Num(VideoMbps) + "M" : Num(Math.Round(VideoMbps * 1000)) + "K"));
                if (VideoCodec.Length > 0) Add("--video-codec=" + VideoCodec); if (VideoBuffer > 0) Add("--video-buffer=" + VideoBuffer);
                if (Crop.Length > 0) Add("--crop=" + Crop); if (CaptureOrientation.Length > 0) Add("--capture-orientation=" + CaptureOrientation); if (Angle.Length > 0) Add("--angle=" + Angle); if (Orientation.Length > 0) Add("--orientation=" + Orientation);
            }
            if (StartApp.Length > 0 && Control && !cam) Add("--start-app=" + StartApp);
            if (!Audio) Add("--no-audio");
            else { if (AudioSource.Length > 0) Add("--audio-source=" + AudioSource); if (AudioDup && AudioSource == "playback") Add("--audio-dup"); if (AudioCodec.Length > 0) Add("--audio-codec=" + AudioCodec); if (AudioKbps > 0) Add("--audio-bit-rate=" + AudioKbps + "K"); if (AudioBuffer > 0) Add("--audio-buffer=" + AudioBuffer); }
            if (!Control) Add("--no-control");
            else if (!cam)
            {
                if (Keyboard.Length > 0) Add("--keyboard=" + Keyboard); if (Mouse.Length > 0) Add("--mouse=" + Mouse); if (Gamepad.Length > 0 && Gamepad != "disabled") Add("--gamepad=" + Gamepad);
                if (!ClipboardSync) Add("--no-clipboard-autosync"); if (!Hover) Add("--no-mouse-hover"); if (RawKeys && (Keyboard == "" || Keyboard == "sdk")) Add("--raw-key-events");
                if (ScreenOff) Add("--turn-screen-off"); if (StayAwake) Add("--stay-awake"); if (ShowTouches) Add("--show-touches"); if (PowerOffOnClose) Add("--power-off-on-close");
                if (ScreenOffTimeout > 0) Add("--screen-off-timeout=" + ScreenOffTimeout);
            }
            if (KeepActive) Add("--keep-active"); if (NoPowerOn) Add("--no-power-on");
            if (Record && RecordFile.Length > 0) { Add("--record=" + RecordFile); if (Path.GetExtension(RecordFile).TrimStart('.').ToLowerInvariant() != RecordFormat) Add("--record-format=" + RecordFormat); }
            if (NoWindow) Add("--no-window"); if (TimeLimit > 0) Add("--time-limit=" + TimeLimit);
            Window(a); a.AddRange(Split(Extra));
            return a;
        }
        void Window(List<string> a)
        {
            if (NoWindow) return;
            if (OnTop) a.Add("--always-on-top"); if (Fullscreen) a.Add("--fullscreen"); if (Borderless) a.Add("--window-borderless"); if (NoScreensaver) a.Add("--disable-screensaver"); if (NoAspectLock) a.Add("--no-window-aspect-ratio-lock");
            if (RenderFit.Length > 0) a.Add("--render-fit=" + RenderFit); if (Title.Length > 0) a.Add("--window-title=" + Title);
        }
        /// <summary>글 → 인자들 (따옴표 존중)</summary>
        public static List<string> Split(string s) => Regex.Matches(s ?? "", @"(?:[^\s""]+|""[^""]*"")+").Cast<Match>().Select(m => m.Value.Replace("\"", "")).ToList();
        /// <summary>함께 쓸 수 없는 것 · 기기가 못 하는 것 (없으면 null)</summary>
        public string Problem(Device d)
        {
            int sdk = d?.Sdk ?? 0;
            if (Otg) return d != null && d.Wireless ? "OTG 는 USB 케이블로 연결한 기기에서만 됩니다." : null;
            if (NoVideo && !Audio) return "영상과 소리를 모두 껐습니다. 하나는 켜세요.";
            if (Source == "camera" && sdk > 0 && sdk < 31) return "카메라 미러링은 Android 12 이상에서 됩니다.";
            if (Source == "new" && sdk > 0 && sdk < 29) return "새 화면은 Android 10 이상에서 됩니다.";
            if (Source == "new" && !Parse.DisplaySpec(NewDisplay)) return "새 화면 크기는 1920x1080 또는 1920x1080/240 처럼 넣으세요.";
            if (Crop.Length > 0 && !Regex.IsMatch(Crop, @"^\d+:\d+:\d+:\d+$")) return "잘라 내기는 너비:높이:X:Y 처럼 넣으세요.";
            if (AudioSource == "playback" && sdk > 0 && sdk < 33 && AudioDup) return "기기에서도 소리 내기는 Android 13 이상에서 됩니다.";
            if (NoWindow && !Record) return "창 없이 하려면 녹화를 켜세요.";
            return null;
        }
    }

    public sealed class Preset { public string Name, Desc; public MirrorOptions O; public bool Own; }

    public static class Presets
    {
        public static readonly Preset[] BuiltIn =
        {
            new Preset { Name = "기본", Desc = "원래 화질 그대로, 소리와 조작까지", O = new MirrorOptions() },
            new Preset { Name = "게임", Desc = "높은 주사율 · 낮은 지연, 게임패드", O = new MirrorOptions { MaxFps = 120, MaxSize = 1600, VideoMbps = 16, AudioBuffer = 30, Gamepad = "uhid", Hover = false, StayAwake = true } },
            new Preset { Name = "느린 Wi-Fi", Desc = "작은 화면과 적은 데이터로 끊김 줄이기", O = new MirrorOptions { MaxSize = 1024, MaxFps = 30, VideoMbps = 2, AudioKbps = 64, AudioBuffer = 120, VideoBuffer = 50 } },
            new Preset { Name = "선명하게", Desc = "H.265 고화질 (최근 기기)", O = new MirrorOptions { VideoCodec = "h265", VideoMbps = 24, AudioKbps = 256 } },
            new Preset { Name = "발표", Desc = "터치 표시, 화면 안 꺼짐, 항상 위", O = new MirrorOptions { ShowTouches = true, StayAwake = true, OnTop = true, NoScreensaver = true } },
            new Preset { Name = "기기 화면 끄고", Desc = "휴대폰 화면은 끄고 PC 에서만 보기", O = new MirrorOptions { ScreenOff = true, StayAwake = true } },
            new Preset { Name = "PC 처럼 (새 화면)", Desc = "휴대폰 화면과 따로 큰 화면을 하나 더", O = new MirrorOptions { Source = "new", NewDisplay = "1920x1080/160", Flex = true, Keyboard = "uhid" } },
            new Preset { Name = "카메라", Desc = "휴대폰 카메라를 PC 화면에 (Android 12+)", O = new MirrorOptions { Source = "camera", CameraFacing = "back", CameraAr = "16:9", MaxSize = 1920, Audio = false } },
            new Preset { Name = "소리만", Desc = "영상 없이 소리만 PC 로 (Android 11+)", O = new MirrorOptions { NoVideo = true, Control = false } },
            new Preset { Name = "보기만", Desc = "조작 없이 보기", O = new MirrorOptions { Control = false } },
            new Preset { Name = "OTG", Desc = "디버깅 없이 PC 키보드 · 마우스를 휴대폰에 (USB)", O = new MirrorOptions { Otg = true } },
        };
        public static List<Preset> Own() { var r = new List<Preset>(); if (Kit.GetRaw("mirror.presets") is List<object> l) foreach (var x in l) { var n = MiniJson.Str(x, "name"); if (n != null) r.Add(new Preset { Name = n, Desc = "내가 저장한 설정", O = MirrorOptions.FromJson(MiniJson.Get(x, "o")), Own = true }); } return r; }
        public static void SaveOwn(string name, MirrorOptions o) { var l = Own().Where(p => p.Name != name).ToList(); l.Add(new Preset { Name = name, O = o }); Store(l); }
        public static void DeleteOwn(string name) => Store(Own().Where(p => p.Name != name).ToList());
        static void Store(List<Preset> l) => Kit.Set("mirror.presets", l.Select(p => (object)MiniJson.O("name", p.Name, "o", p.O.ToJson())).ToList());
        public static Preset Find(string n) => BuiltIn.Concat(Own()).FirstOrDefault(p => string.Equals(p.Name, n, StringComparison.OrdinalIgnoreCase) || string.Equals(I18n.T(p.Name), n, StringComparison.OrdinalIgnoreCase));
        public static MirrorOptions Last { get => MirrorOptions.FromJson(Kit.GetRaw("mirror.last")); set => Kit.Set("mirror.last", value.ToJson()); }
    }

    /// <summary>켜져 있는 scrcpy 하나</summary>
    public sealed class MirrorSession
    {
        public Process P; public Device D; public MirrorOptions O; public string Title, Name, File; /// <summary>우리 창에 끼워 넣은 scrcpy 창 (맨 위 창이 아니라 따로 기억)</summary>
        public IntPtr Hwnd; public DateTime Start = DateTime.Now;
        readonly StringBuilder _log = new StringBuilder(); public string LogText { get { lock (_log) return _log.ToString(); } }
        public bool Running { get { try { return !P.HasExited; } catch { return false; } } }
        public event Action<string> Line;
        static readonly List<MirrorSession> _all = new List<MirrorSession>();
        public static List<MirrorSession> All { get { lock (_all) return _all.ToList(); } }
        public static event Action Changed;
        public static event Action<MirrorSession> Ended;

        /// <summary>옛 이름으로 저장하던 폴더가 있으면 계속 그곳에 (찍은 것이 둘로 나뉘지 않게)</summary>
        static string Home(Environment.SpecialFolder f) { string b = Environment.GetFolderPath(f), old = Path.Combine(b, "AdbNow"); return Directory.Exists(old) ? old : Path.Combine(b, "PhoneOnPc"); }
        public static string RecordDir { get { var d = Kit.Get("record.dir", ""); return d.Length > 0 ? d : Home(Environment.SpecialFolder.MyVideos); } }
        public static string ShotDir { get { var d = Kit.Get("shot.dir", ""); return d.Length > 0 ? d : Home(Environment.SpecialFolder.MyPictures); } }

        public static ProcessStartInfo Info(IEnumerable<string> args)
        {
            var psi = new ProcessStartInfo(Tools.Scrcpy, Kit.JoinArgs(args)) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8, WorkingDirectory = Tools.Dir };
            psi.EnvironmentVariables["ADB"] = Path.Combine(Tools.Dir, "adb.exe"); psi.EnvironmentVariables["SCRCPY_SERVER_PATH"] = Tools.Server; psi.EnvironmentVariables["ANDROID_ADB_SERVER_PORT"] = Adb.Port.ToString();
            return psi;
        }
        public static MirrorSession Run(Device d, MirrorOptions o, string title = null)
        {
            Adb.Guard(d.Serial);
            if (!Tools.Ready) throw new AdbException(I18n.T("같이 들어 있어야 할 scrcpy 파일이 없습니다. 앱을 다시 설치하세요."), "");
            if (Devices.Mismatch && !o.Otg) throw new AdbException(I18n.T("다른 버전의 ADB 서버가 켜져 있어 미러링을 시작하면 그 서버가 꺼집니다. 설정 › ADB 에서 먼저 바꿔 주세요."), "");
            var p = o.Problem(d); if (p != null) throw new AdbException(I18n.T(p), "");
            o = o.Clone(); var s = new MirrorSession { D = d, O = o, Name = d.Name }; if (title != null) o.Title = title; else if (o.Title.Length == 0) o.Title = d.Name; s.Title = o.Title;
            if (o.Record && o.RecordFile.Length == 0) { Directory.CreateDirectory(RecordDir); o.RecordFile = Path.Combine(RecordDir, Transfer.Free(RecordDir, Apps.SafeName(d.Name) + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "." + o.RecordFormat)); }
            s.File = o.Record ? o.RecordFile : null;
            s.P = new Process { StartInfo = Info(o.Args(d.Serial)), EnableRaisingEvents = true };
            DataReceivedEventHandler h = (x, e) => { if (e.Data == null) return; lock (s._log) { if (s._log.Length > 60000) s._log.Remove(0, 30000); s._log.AppendLine(e.Data); } s.Line?.Invoke(e.Data); };
            s.P.OutputDataReceived += h; s.P.ErrorDataReceived += h;
            s.P.Exited += (x, e) => { lock (_all) _all.Remove(s); Changed?.Invoke(); Ended?.Invoke(s); };
            lock (_all) _all.Add(s);
            try { s.P.Start(); } catch { lock (_all) _all.Remove(s); throw; }
            Job.Add(s.P); s.P.BeginOutputReadLine(); s.P.BeginErrorReadLine(); Changed?.Invoke(); return s;
        }
        /// <summary>실패한 이유 (scrcpy 가 남긴 ERROR 줄)</summary>
        public string Why()
        {
            var l = Parse.LinesOf(LogText).Where(x => x.Contains("ERROR:") || x.Contains("Exception")).Select(x => Regex.Replace(x, @"^.*?ERROR:\s*", "").Trim()).Where(x => x.Length > 0 && !x.StartsWith("Exception on thread")).Distinct().Take(3).ToList();
            var all = LogText;
            if (all.Contains("does not support audio") || all.Contains("Audio capture is not supported")) return I18n.T("이 기기에서는 소리를 가져올 수 없습니다 (Android 11 이상 필요). 소리를 끄고 다시 해 보세요.");
            if (all.Contains("INJECT_EVENTS")) return Explain.Error("INJECT_EVENTS");
            return l.Count > 0 ? string.Join("\n", l) : I18n.T("미러링이 바로 끝났습니다. 기기 화면이 켜져 있는지 확인하세요.");
        }
        /// <summary>끝내기: 녹화 중이면 파일이 온전하게 마무리되도록 창 닫기 신호를 보냄</summary>
        public void Stop()
        {
            if (!Running) return;
            try
            {
                P.Refresh(); bool sent = Hwnd != IntPtr.Zero && Win.IsWindow(Hwnd); if (sent) Win.Close(Hwnd); else sent = Win.CloseWindows(P.Id);
                if (!sent) Win.CtrlC(P);
                if (!P.WaitForExit(O.Record ? 8000 : 2500)) P.Kill();
            }
            catch { }
        }
        public static void StopAll() { foreach (var s in All) s.Stop(); }
        /// <summary>목록만 물어보는 실행 (--list-…)</summary>
        public static string Ask(Device d, params string[] what)
        {
            Adb.Guard(d.Serial); var sb = new StringBuilder();
            using (var p = Process.Start(Info(new[] { "--serial=" + d.Serial }.Concat(what)))) { p.OutputDataReceived += (s, e) => { if (e.Data != null) lock (sb) sb.AppendLine(e.Data); }; p.ErrorDataReceived += (s, e) => { if (e.Data != null) lock (sb) sb.AppendLine(e.Data); }; p.BeginOutputReadLine(); p.BeginErrorReadLine(); if (!p.WaitForExit(20000)) { p.Kill(); return ""; } p.WaitForExit(); }
            return sb.ToString();
        }
    }
}
