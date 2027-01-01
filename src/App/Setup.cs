// 처음 설정: 모양 → 디버깅 켜기 → 연결 방법 → 저장 위치 → 끝. 모두 건너뛸 수 있음
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using NowKit;
using NowKit.UI;

namespace PhoneOnPc
{
    public static class Setup
    {
        public static bool Demo;
        public static List<FirstRun.Step> Steps() => new List<FirstRun.Step> { FirstRun.LookStep(), Debug(), How(), Keep(), FirstRun.EndStep(End) };
        static void Note(string s) => FirstRun.Changes.Add(I18n.T(s));

        static FirstRun.Step Debug() => new FirstRun.Step
        {
            Title = "휴대폰에서 디버깅 켜기", Desc = "휴대폰이 PC 의 명령을 받으려면 한 번 켜 두어야 합니다.",
            Build = (w, f) =>
            {
                var c = w.Card(f, "켜는 방법"); int at = Math.Max(0, Array.FindIndex(Explain.Makers, x => x.Key == Kit.Get("help.maker", "samsung"))); var pick = new TCombo(300, Explain.Makers.Select(x => (object)I18n.T(x.Name)).ToArray()) { SelectedIndex = at }; var steps = L.Text("", false, 640); var note = L.Text("", true, 640);
                void Show() { var x = Explain.Makers[pick.SelectedIndex]; steps.Text = string.Join("\n", x.Steps.Select((t, i) => (i + 1) + ".  " + I18n.T(t))); note.Text = x.Note != null ? I18n.T(x.Note) : ""; } pick.SelectedIndexChanged += (s, e) => Show(); Show();
                KitForm.Row(c, "제조사", pick); KitForm.Full(c, steps); KitForm.Full(c, note); FirstRun.Para(f, "디버깅은 휴대폰을 자유롭게 다룰 수 있는 권한입니다. 모르는 PC 를 허용하지 말고, 쓰지 않을 때는 꺼 두는 것이 안전합니다.", true);
                return () => { if (!Demo) Kit.Set("help.maker", Explain.Makers[pick.SelectedIndex].Key); return true; };
            }
        };
        static FirstRun.Step How() => new FirstRun.Step
        {
            Title = "연결 방법", Desc = "케이블과 무선 가운데 편한 것을 쓰면 됩니다. 나중에 바꿔도 됩니다.",
            Build = (w, f) =>
            {
                var c = w.Card(f, "케이블"); KitForm.Full(c, L.Text("USB 케이블로 연결하고 휴대폰 화면의 'USB 디버깅을 허용할까요?' 에서 허용을 누르세요. 가장 빠르고 안정적입니다.", false, 640));
                c = w.Card(f, "무선 (Android 11 이상)"); KitForm.Full(c, L.Text("같은 Wi-Fi 에서 '무선 연결' 메뉴의 QR 코드를 휴대폰으로 비추면 됩니다. 케이블이 필요 없습니다.", false, 640));
                var auto = new TCheck("기억한 기기가 보이면 저절로 다시 연결") { Checked = Demo || Wireless.Auto }; KitForm.Full(c, auto); return () => { if (!Demo && auto.Checked != Wireless.Auto) { Wireless.Auto = auto.Checked; Note(auto.Checked ? "저절로 다시 연결: 켜짐" : "저절로 다시 연결: 꺼짐"); } return true; };
            }
        };
        static FirstRun.Step Keep() => new FirstRun.Step
        {
            Title = "화면 보기", Desc = "휴대폰 화면을 어디에 띄울지 정합니다.",
            Build = (w, f) =>
            {
                var c = w.Card(f, "보는 곳"); var v = new[] { "window", "here", "plain" }; var n = new[] { "도구 막대가 있는 창 (추천)", "PhoneOnPc 창 안에", "scrcpy 창 그대로" }; string cur = Kit.Get("mirror.where", "window"); var rs = n.Select((x, i) => new TCheck(x, true, "where") { Checked = v[i] == cur }).ToList(); foreach (var r in rs) KitForm.Full(c, r);
                var clip = new TCheck("캡처하면 클립보드에도 넣기") { Checked = Kit.GetBool("shot.clip", true) }; c = w.Card(f, "캡처"); KitForm.Full(c, clip); KitForm.Full(c, KitForm.Sub("캡처는 '사진\\PhoneOnPc', 녹화는 '동영상\\PhoneOnPc' 폴더에 저장됩니다. 설정에서 바꿀 수 있습니다."));
                return () => { if (Demo) return true; int i = rs.FindIndex(r => r.Checked); if (i >= 0 && v[i] != cur) { Kit.Set("mirror.where", v[i]); Note(n[i]); } Kit.Set("shot.clip", clip.Checked); return true; };
            }
        };
        static void End(FirstRun w, FlowLayoutPanel f) { var c = w.Card(f, "이제"); KitForm.Full(c, L.Text("휴대폰을 연결하면 '기기' 에 나타납니다. '화면 보기' 를 눌러 보세요.\nAPK 파일은 창에 끌어다 놓으면 설치됩니다.", false, 640)); }
    }
}
