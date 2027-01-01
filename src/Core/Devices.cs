// 연결된 기기 목록: 서버의 track-devices 를 들으며 늘 최신으로. 이름 · 배터리 · 버전은 연결되면 한 번에 읽음
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NowKit;

namespace PhoneOnPc
{
    public sealed class Device
    {
        public string Serial = "", State = "", Model = "", Product = "", UsbPath = "";
        public Dictionary<string, string> Props = new Dictionary<string, string>();
        public Battery Battery = new Battery();
        public string Ip; public (int w, int h) Screen; public (long total, long used) Storage; public long Ram;
        public bool Loaded; public DateTime BattAt;

        public bool Online => State == "device" || State == "recovery" || State == "sideload" || State == "rescue";
        public bool Ready => State == "device";
        public bool Emulator => Serial.StartsWith("emulator-");
        public bool Wireless => !Emulator && (Regex.IsMatch(Serial, @":\d+$") || Serial.Contains("_adb-tls-connect"));
        public string P(string k) => Props.TryGetValue(k, out var v) ? v : "";
        /// <summary>같은 기기를 알아보는 값 (USB 와 Wi-Fi 로 둘 다 붙어 있어도 같음)</summary>
        public string Id => P("ro.serialno").Length > 0 && !Emulator ? P("ro.serialno") : Regex.Match(Serial, @"^adb-(.+?)-\w{6}\._adb") is var m && m.Success ? m.Groups[1].Value : Serial;
        public int Sdk => (int)Parse.L(P("ro.build.version.sdk"));
        public string Android => P("ro.build.version.release");
        public string Maker => P("ro.product.manufacturer");
        public string ModelName
        {
            get
            {
                foreach (var k in new[] { "ro.product.marketname", "ro.config.marketing_name", "ro.product.vendor.marketname", "ro.vendor.oplus.market.name", "ro.vivo.market.name" }) if (P(k).Length > 0) return Safe.Line(P(k), 80);
                var md = P("ro.product.model"); return Safe.Line(md.Length > 0 ? md : Model.Length > 0 ? Model.Replace('_', ' ') : Serial, 80);
            }
        }
        public string Nick => Kit.Get("nick." + Id, "");
        public string Name => Nick.Length > 0 ? Nick : ModelName;
        public string Link => Emulator ? "에뮬레이터" : Wireless ? "Wi-Fi" : "USB";
        /// <summary>한 줄 요약: 이름 · 연결 · 배터리</summary>
        public string Brief => Name + "  ·  " + I18n.T(Link) + (Ready && Battery.Level >= 0 ? "  ·  " + Battery.Level + "%" : "") + (Ready ? "" : "  ·  " + I18n.T(Explain.State(State).label));
        public object Json() => MiniJson.O("serial", Serial, "state", State, "name", Name, "model", ModelName, "maker", Maker, "android", Android, "sdk", Sdk, "link", Emulator ? "emulator" : Wireless ? "wifi" : "usb", "battery", Battery.Level, "charging", Battery.Charging, "ip", Ip ?? "", "id", Id);
    }

    public static class Devices
    {
        static readonly object L = new object();
        static List<Device> _all = new List<Device>();
        static Thread _th; static volatile bool _stop;
        public static event Action Changed;
        /// <summary>새로 연결되어 쓸 수 있게 된 기기</summary>
        public static event Action<Device> Arrived;
        public static event Action<Device> Left;
        public static string Error; public static int Version = -1;
        public static List<Device> All { get { lock (L) return _all.ToList(); } }
        public static Device Find(string serial) { lock (L) return _all.FirstOrDefault(d => d.Serial == serial); }
        public static bool Mismatch => Version >= 0 && Version != Adb.Compatible;

        public static void Start()
        {
            if (_th != null) return; _stop = false;
            _th = new Thread(Loop) { IsBackground = true, Name = "track" }; _th.Start();
        }
        public static void Stop() { _stop = true; _conn?.Dispose(); _th = null; }
        static AdbConn _conn;
        static void Loop()
        {
            while (!_stop)
            {
                try
                {
                    Version = Adb.EnsureServer(); Error = null; Changed?.Invoke();
                    using (_conn = new AdbConn(10000))
                    {
                        _conn.Ask("host:track-devices-l"); _conn.Timeout = 0;
                        while (!_stop) Apply(_conn.Block());
                    }
                }
                catch (Exception ex) { if (_stop) return; Error = ex is AdbException ? ex.Message : I18n.T("ADB 서버와 연결이 끊겨 다시 연결합니다."); Version = -1; Apply(""); }
                for (int i = 0; i < 20 && !_stop; i++) Thread.Sleep(100);
            }
        }
        static void Apply(string text)
        {
            var now = new List<Device>(); var came = new List<Device>(); List<Device> gone;
            lock (L)
            {
                foreach (var (serial, state, info) in Parse.Devices(text))
                {
                    if (!Adb.Allowed(serial)) continue;
                    var d = _all.FirstOrDefault(x => x.Serial == serial); bool was = d != null && d.Ready;
                    if (d == null) d = new Device { Serial = serial };
                    d.State = state; if (info.TryGetValue("model", out var m)) d.Model = m; if (info.TryGetValue("product", out var p)) d.Product = p; if (info.TryGetValue("usb", out var u)) d.UsbPath = u;
                    if (d.Ready && !was) { d.Loaded = false; Adb.ForgetFeatures(serial); came.Add(d); }
                    now.Add(d);
                }
                gone = _all.Where(x => x.Ready && !now.Any(n => n.Serial == x.Serial && n.Ready)).ToList();
                _all = now;
            }
            Changed?.Invoke();
            foreach (var d in gone) Left?.Invoke(d);
            foreach (var d in came) { var x = d; Task.Run(() => { try { Load(x); } catch (Exception ex) { Kit.Log("기기 정보 읽기 실패: " + ex.Message); } Changed?.Invoke(); Arrived?.Invoke(x); }); }
        }
        /// <summary>명령줄용: 한 번만 읽음</summary>
        public static List<Device> Once(bool load = true)
        {
            Version = Adb.EnsureServer();
            Apply2(Adb.HostText("host:devices-l")); var all = All;
            if (load) Parallel.ForEach(all.Where(d => d.Ready), d => { try { Load(d); } catch { } });
            return all;
        }
        static void Apply2(string text) { var l = new List<Device>(); foreach (var (serial, state, info) in Parse.Devices(text)) if (Adb.Allowed(serial)) l.Add(new Device { Serial = serial, State = state, Model = info.TryGetValue("model", out var m) ? m : "" }); lock (L) _all = l; }

        const string Mark = "@@@";
        public static void Load(Device d)
        {
            var o = Adb.Shell(d.Serial, "getprop; echo " + Mark + "; dumpsys battery; echo " + Mark + "; wm size; echo " + Mark + "; df -k /data /sdcard 2>/dev/null | tail -n 1; echo " + Mark + "; ip -f inet addr show 2>/dev/null; echo " + Mark + "; cat /proc/meminfo", 20000).Out.Split(new[] { Mark + "\n" }, StringSplitOptions.None);
            string S(int i) => i < o.Length ? o[i] : "";
            d.Props = Parse.GetProp(S(0)); d.Battery = Parse.Battery(S(1)); d.BattAt = DateTime.Now; d.Screen = Parse.WmSize(S(2)); d.Storage = Parse.Df(S(3), null); d.Ip = Parse.WifiIp(S(4)); Parse.MemInfo(S(5)).TryGetValue("MemTotal", out d.Ram);
            d.Loaded = true;
        }
        /// <summary>배터리만 다시 (목록 화면이 열려 있을 때)</summary>
        public static void RefreshBattery()
        {
            foreach (var d in All.Where(x => x.Ready && x.Loaded && (DateTime.Now - x.BattAt).TotalSeconds > 25)) { d.BattAt = DateTime.Now; try { d.Battery = Parse.Battery(Adb.Shell(d.Serial, "dumpsys battery", 8000).Out); } catch { } }
        }
        public static void Notify() => Changed?.Invoke();
        /// <summary>화면 예시 (시험 · 소개 사진용)</summary>
        public static void Fake(List<Device> l) { lock (L) _all = l; Version = Adb.Compatible; Changed?.Invoke(); }
    }
}
