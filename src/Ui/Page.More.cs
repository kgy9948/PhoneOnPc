// 설정 페이지의 PhoneOnPc 카드들
using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using NowKit;
using NowKit.UI;

namespace PhoneOnPc
{
    public sealed partial class MainForm
    {
        void BuildMore(FlowLayoutPanel f)
        {
            var c = new TCard("처음 설정", "화면 모양 · 연결 방법을 한 단계씩 다시 봅니다"); Full(c, L.Row(Btn("처음 설정 다시…", BtnKind.Normal, null, () => { if (!_demo) OpenSetup(); }), Btn("디버깅 켜는 방법", BtnKind.Ghost, "\uE897", () => HelpDebug(null)))); f.Controls.Add(c);

            c = new TCard("기기 연결"); var auto = new TCheck("기억한 기기가 보이면 저절로 다시 연결") { Checked = Wireless.Auto }; auto.CheckedChanged += (s, e) => Wireless.Auto = auto.Checked; Full(c, auto);
            var rem = new TCheck("무선으로 연결한 기기의 주소 기억하기") { Checked = Kit.GetBool("wifi.remember", true) }; rem.CheckedChanged += (s, e) => Kit.Set("wifi.remember", rem.Checked); Full(c, rem); f.Controls.Add(c);

            c = new TCard("저장 위치"); void Dir(string label, string key, string cur) => Row(c, label, L.Row(Btn("바꾸기…", BtnKind.Normal, null, () => { var p = AskFolder(this, label, cur); if (p != null && !_demo) { Kit.Set(key, p); RefreshPage(); } }), Btn("열기", BtnKind.Ghost, null, () => { Directory.CreateDirectory(cur); Kit.Open(cur); }), Hint(_demo ? "…\\PhoneOnPc" : cur)));
            Dir("캡처", "shot.dir", MirrorSession.ShotDir); Dir("녹화", "record.dir", MirrorSession.RecordDir); var clip = new TCheck("캡처하면 클립보드에도 넣기") { Checked = Kit.GetBool("shot.clip", true) }; clip.CheckedChanged += (s, e) => Kit.Set("shot.clip", clip.Checked); Full(c, clip); f.Controls.Add(c);

            c = new TCard("ADB", "컴퓨터와 기기를 잇는 프로그램입니다. 보통은 그대로 두면 됩니다"); int v = Devices.Version;
            Full(c, L.Text(v < 0 ? I18n.T("ADB 서버가 꺼져 있습니다.") : I18n.F("ADB 서버가 켜져 있습니다 (버전 {0}, 포트 {1}).", v, Adb.Port) + (Adb.StartedHere ? "" : " " + I18n.T("다른 프로그램이 켠 서버를 함께 쓰고 있습니다.")), false, 860));
            Full(c, L.Row(Btn("서버 다시 켜기…", BtnKind.Normal, "\uE72C", () => { if (!_demo) SwapServer(); }), Btn("무선 찾기 점검", BtnKind.Ghost, null, () => Bg(Adb.MdnsCheck, x => Dialogs.Info(this, x.StartsWith("mdns daemon version") ? I18n.T("무선 기기 찾기가 켜져 있습니다.") : I18n.T("ADB 의 무선 찾기가 꺼져 있어 PhoneOnPc 가 직접 찾습니다.") + "\n\n" + x)))));
            var kill = new TCheck("PhoneOnPc 를 끝낼 때 PhoneOnPc 가 켠 서버도 끄기") { Checked = Kit.GetBool("adb.killonexit", false) }; kill.CheckedChanged += (s, e) => Kit.Set("adb.killonexit", kill.Checked); Full(c, kill);
            var own = Kit.Get("adb.exe", ""); Row(c, "쓸 ADB", L.Row(Btn("다른 adb.exe 고르기…", BtnKind.Normal, null, () => { using (var d = new OpenFileDialog { Filter = "adb.exe|adb.exe" }) if (d.ShowDialog(this) == DialogResult.OK && !_demo) { Kit.Set("adb.exe", d.FileName); RefreshPage(); } }), Btn("같이 든 것 쓰기", BtnKind.Ghost, null, () => { Kit.Set("adb.exe", null); RefreshPage(); }), Hint(own.Length > 0 ? own : I18n.T("같이 든 것 (Platform-Tools 37.0.4)"))));
            Full(c, L.Row(Btn("PC 의 열쇠 지문 보기", BtnKind.Ghost, "\uE8D7", KeyInfo), Hint("기기의 허용 창에 나오는 지문과 비교할 수 있습니다"))); f.Controls.Add(c);

            c = new TCard("실험실", "아직 실제 기기에서 충분히 써 보지 못한 기능입니다. 기기에 따라 안 될 수 있습니다");
            var lw = new TCheck("웹 페이지 검사 ('도구' 에 나타남)") { Checked = Kit.GetBool("lab.web", false) }; lw.CheckedChanged += (s, e) => Kit.Set("lab.web", lw.Checked); Full(c, lw);
            var lo = new TCheck("OTG: 화면 없이 키보드 · 마우스만 ('화면 보기' 에 나타남)") { Checked = Kit.GetBool("lab.otg", false) }; lo.CheckedChanged += (s, e) => Kit.Set("lab.otg", lo.Checked); Full(c, lo); f.Controls.Add(c);
            c = new TCard("명령줄 (CLI)", "터미널에서 PhoneOnPc 를 쓸 수 있습니다"); Full(c, L.Text("PhoneOnPc devices  ·  PhoneOnPc connect 192.168.0.10  ·  PhoneOnPc mirror  ·  PhoneOnPc install app.apk  ·  PhoneOnPc shell …  ·  PhoneOnPc help", true, 860)); f.Controls.Add(c);
            c = new TCard("함께 들어 있는 프로그램"); Full(c, L.Text("화면 미러링은 Genymobile 의 scrcpy 5.2 (Apache 2.0), 기기 연결은 Google 의 Android SDK Platform-Tools 를 그대로 씁니다. PhoneOnPc 는 두 곳과 관계없는 독립 프로그램입니다.", false, 860)); Full(c, Btn("라이선스 보기", BtnKind.Ghost, null, () => Kit.Open(Path.Combine(Tools.Dir, "NOTICE.txt")))); f.Controls.Add(c);
        }
        void KeyInfo()
        {
            try { var p = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".android", "adbkey.pub"); if (!File.Exists(p)) { Dialogs.Info(this, "아직 만든 열쇠가 없습니다. 기기를 처음 연결하면 만들어집니다."); return; } var b = Convert.FromBase64String(File.ReadAllText(p).Split(' ')[0]); using (var m = System.Security.Cryptography.MD5.Create()) Dialogs.Info(this, I18n.T("이 PC 의 ADB 열쇠 지문 (MD5)") + "\n\n" + string.Join(":", m.ComputeHash(b).Select(x => x.ToString("X2")))); } catch (Exception ex) { Error(ex); }
        }
    }
}
