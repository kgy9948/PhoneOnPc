// adb 가 하는 말 → 쉬운 설명. 제조사별 디버깅 켜는 방법
using System;
using System.Collections.Generic;
using System.Linq;
using NowKit;

namespace PhoneOnPc
{
    public static class Explain
    {
        static readonly (string find, string say)[] Errors =
        {
            ("unauthorized", "기기가 아직 이 PC 를 허용하지 않았습니다. 기기 화면을 켜고 'USB 디버깅을 허용할까요?' 에서 허용을 누르세요."),
            ("device offline", "기기가 응답하지 않습니다(오프라인). 케이블을 다시 꽂거나 무선 디버깅을 껐다 켜세요."),
            ("still authorizing", "기기에서 허용을 기다리는 중입니다. 기기 화면을 확인하세요."),
            ("no devices/emulators found", "연결된 기기가 없습니다."),
            ("not found", null),
            ("cannot connect to daemon", "ADB 서버에 연결하지 못했습니다. 설정 › ADB 에서 서버를 확인하세요."),
            ("adb.exe missing", "같이 들어 있어야 할 ADB 파일이 없습니다. 앱을 다시 설치하세요."),
            ("adb.exe could not start", "ADB 를 켜지 못했습니다. 백신이 막고 있는지 확인하세요."),
            ("actively refused", "기기가 연결을 받지 않습니다. 주소와 포트를 확인하세요. 무선 디버깅은 켤 때마다 포트가 바뀝니다."),
            ("Connection refused", "기기가 연결을 받지 않습니다. 주소와 포트를 확인하세요. 무선 디버깅은 켤 때마다 포트가 바뀝니다."),
            ("(10061)", "기기가 연결을 받지 않습니다. 주소와 포트를 확인하세요. 무선 디버깅은 켤 때마다 포트가 바뀝니다."),
            ("(10060)", "기기가 대답하지 않습니다. PC 와 기기가 같은 Wi-Fi 에 있는지, 주소가 맞는지 확인하세요."),
            ("(10065)", "기기까지 가는 길이 없습니다. PC 와 기기가 같은 Wi-Fi 에 있는지 확인하세요."),
            ("timed out", "시간이 지나도 대답이 없습니다."),
            ("failed to connect", "연결하지 못했습니다. 같은 Wi-Fi 인지, 주소와 포트가 맞는지 확인하세요. Android 11 부터는 먼저 짝짓기가 필요할 수 있습니다."),
            ("failed to authenticate", "기기가 이 PC 를 모릅니다. 기기 화면에서 허용을 누르거나, 무선 디버깅이면 먼저 짝짓기하세요."),
            ("Wrong password", "짝짓기 코드가 맞지 않습니다. 기기에 지금 보이는 6자리 코드를 넣으세요."),
            ("Unable to start pairing client", "짝짓기 창에 연결하지 못했습니다. 기기의 짝짓기 창을 열어 둔 채로, 그 창에 보이는 주소와 포트를 넣으세요."),
            ("protocol fault", "ADB 와 말이 통하지 않습니다. 짝짓기 창을 닫지 않았는지 확인하고 다시 해 보세요."),
            ("command timed out", "명령이 정해진 시간 안에 끝나지 않았습니다."),
            ("Permission denied", "권한이 없습니다. 이 위치는 루트가 아니면 볼 수 없습니다."),
            ("No such file or directory", "파일이나 폴더가 없습니다."),
            ("No space left on device", "기기의 저장 공간이 모자랍니다."),
            ("Read-only file system", "읽기 전용 위치라 바꿀 수 없습니다."),
            ("INSTALL_FAILED_VERSION_DOWNGRADE", "기기에 더 새 버전이 있습니다. '낮은 버전도 설치' 를 켜거나 먼저 제거하세요."),
            ("INSTALL_FAILED_UPDATE_INCOMPATIBLE", "이미 설치된 앱과 서명이 다릅니다. 기존 앱을 제거해야 설치할 수 있습니다 (앱 데이터도 지워집니다)."),
            ("INSTALL_FAILED_ALREADY_EXISTS", "이미 설치되어 있습니다. '이미 있으면 덮어쓰기' 를 켜세요."),
            ("INSTALL_FAILED_NO_MATCHING_ABIS", "이 기기의 CPU 에 맞지 않는 앱입니다."),
            ("INSTALL_FAILED_OLDER_SDK", "이 앱은 더 새로운 Android 가 필요합니다."),
            ("INSTALL_FAILED_DEPRECATED_SDK_VERSION", "너무 오래된 Android 용으로 만든 앱이라 막혔습니다. '오래된 앱도 설치' 를 켜면 될 수 있습니다."),
            ("INSTALL_FAILED_MISSING_SPLIT", "나뉜 APK 중 일부가 빠졌습니다. 같은 앱의 APK 를 모두 함께 고르세요."),
            ("INSTALL_FAILED_INSUFFICIENT_STORAGE", "기기의 저장 공간이 모자랍니다."),
            ("INSTALL_FAILED_USER_RESTRICTED", "기기가 USB 설치를 막았습니다. Xiaomi · Redmi 는 개발자 옵션에서 'USB를 통해 설치' 를 켜야 합니다."),
            ("INSTALL_FAILED_VERIFICATION_FAILURE", "Play 프로텍트가 설치를 막았습니다. 기기 화면을 확인하세요."),
            ("INSTALL_FAILED_TEST_ONLY", "시험용으로 만든 앱입니다. '시험용 앱도 설치' 를 켜세요."),
            ("INSTALL_FAILED_ABORTED", "설치가 취소되었습니다."),
            ("INSTALL_PARSE_FAILED_NO_CERTIFICATES", "서명이 없는 APK 라 설치할 수 없습니다."),
            ("INSTALL_PARSE_FAILED", "APK 파일이 망가졌거나 이 Android 에서 읽을 수 없습니다."),
            ("DELETE_FAILED_DEVICE_POLICY_MANAGER", "기기 관리자 앱이라 제거할 수 없습니다. 먼저 기기 설정에서 기기 관리자를 해제하세요."),
            ("DELETE_FAILED_INTERNAL_ERROR", "기기가 제거를 거절했습니다. 시스템 앱은 '사용 안 함' 으로 바꿀 수 있습니다."),
            ("screencap failed", "화면을 찍지 못했습니다. 보호된 화면(은행 앱 등)은 찍을 수 없습니다."),
            ("INJECT_EVENTS", "기기가 입력을 막았습니다. Xiaomi · Redmi 는 개발자 옵션에서 'USB 디버깅(보안 설정)' 을 켜야 합니다."),
        };
        /// <summary>쉬운 말 + 원래 글(짧으면). 모르는 글은 그대로</summary>
        public static string Error(string raw)
        {
            raw = (raw ?? "").Trim(); if (raw.Length == 0) return I18n.T("알 수 없는 오류");
            foreach (var (find, say) in Errors)
            {
                if (raw.IndexOf(find, StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (say == null) { if (raw.StartsWith("device '") || raw.StartsWith("transport ")) return I18n.T("기기 연결이 끊겼습니다."); break; }
                return I18n.T(say);
            }
            return raw.Length > 600 ? raw.Substring(0, 600) + "…" : raw;
        }
        /// <summary>기기 상태 → (짧은 이름, 해야 할 일)</summary>
        public static (string label, string help) State(string s)
        {
            switch (s)
            {
                case "device": return ("연결됨", "");
                case "unauthorized": return ("허용 대기", "기기 화면을 켜고 'USB 디버깅을 허용할까요?' 에서 '이 컴퓨터에서 항상 허용' 을 체크하고 허용을 누르세요. 창이 안 보이면 케이블을 뽑았다 다시 꽂으세요. 그래도 안 나오면 개발자 옵션의 'USB 디버깅 권한 승인 취소' 를 누른 뒤 다시 꽂으세요.");
                case "authorizing": return ("확인 중", "기기와 열쇠를 주고받는 중입니다. 잠시 기다리세요.");
                case "connecting": return ("연결 중", "기기와 연결하는 중입니다.");
                case "offline": return ("응답 없음", "기기가 잠들었거나 연결이 끊겼습니다. 화면을 켜고 '다시 연결' 을 누르세요. 케이블이면 다시 꽂고, 무선이면 무선 디버깅을 껐다 켜세요.");
                case "bootloader": return ("부트로더", "부트로더(Fastboot) 상태입니다. '다시 시작' 으로 일반 화면으로 돌아갈 수 있습니다.");
                case "recovery": return ("복구 모드", "복구 모드입니다. 파일과 셸 일부만 쓸 수 있습니다.");
                case "sideload": return ("사이드로드", "복구 모드에서 업데이트 파일을 기다리는 중입니다.");
                case "no permissions": return ("권한 없음", "이 PC 에서 USB 기기를 열 권한이 없습니다.");
                default: return (s, "");
            }
        }

        public sealed class Maker { public string Key, Name; public string[] Steps; public string Note; }
        /// <summary>디버깅 켜는 방법 (제조사마다 메뉴 이름이 다름)</summary>
        public static readonly Maker[] Makers =
        {
            new Maker { Key = "samsung", Name = "삼성 갤럭시", Steps = new[] { "설정 › 휴대전화 정보 › 소프트웨어 정보", "'빌드번호' 를 7번 누르고 잠금 비밀번호 입력", "설정 맨 아래 '개발자 옵션' › 'USB 디버깅' 켜기", "무선은 같은 화면의 '무선 디버깅' 켜기" }, Note = "켤 수 없으면 설정 › 보안 및 개인정보 보호 › '보안 위험 자동 차단' 을 끄세요 (One UI 6.1 이상에서 켜져 있으면 USB 명령을 막습니다)." },
            new Maker { Key = "xiaomi", Name = "Xiaomi · Redmi · POCO", Steps = new[] { "설정 › 휴대폰 정보", "'OS 버전'(MIUI 버전) 을 7번 누르기", "설정 › 추가 설정 › 개발자 옵션 › 'USB 디버깅' 켜기", "'USB를 통해 설치' 와 'USB 디버깅(보안 설정)' 도 켜기" }, Note = "마지막 두 항목을 켜야 앱 설치와 화면 조작이 됩니다. Mi 계정 로그인과 SIM 이 필요할 수 있습니다." },
            new Maker { Key = "google", Name = "Google Pixel", Steps = new[] { "설정 › 휴대전화 정보", "맨 아래 '빌드 번호' 를 7번 누르기", "설정 › 시스템 › 개발자 옵션 › 'USB 디버깅' 켜기", "무선은 같은 화면의 '무선 디버깅' 켜기" } },
            new Maker { Key = "lenovo", Name = "Lenovo · 레노버 탭", Steps = new[] { "설정 › 태블릿 정보 (또는 휴대전화 정보)", "'빌드 번호' 또는 'ZUI 버전' 을 7번 누르기", "설정 › 시스템 (일반 설정) › 개발자 옵션 › 'USB 디버깅' 켜기" }, Note = "ZUI 는 화면을 끄면 무선 연결이 끊길 수 있습니다. 개발자 옵션의 '충전 중 화면 켜 두기' 를 켜 두세요." },
            new Maker { Key = "motorola", Name = "Motorola", Steps = new[] { "설정 › 휴대전화 정보", "'빌드 번호' 를 7번 누르기", "설정 › 시스템 › 개발자 옵션 › 'USB 디버깅' 켜기" } },
            new Maker { Key = "oneplus", Name = "OnePlus · OPPO · realme", Steps = new[] { "설정 › 기기 정보 › 버전", "'빌드 번호' 를 7번 누르기", "설정 › 추가 설정 (시스템 설정) › 개발자 옵션 › 'USB 디버깅' 켜기" }, Note = "설치나 조작이 막히면 개발자 옵션의 '권한 모니터링 사용 안 함' 을 켜세요." },
            new Maker { Key = "vivo", Name = "vivo · iQOO", Steps = new[] { "설정 › 시스템 관리 › 기기 정보 › 버전 정보", "'소프트웨어 버전' 을 7번 누르기", "설정 › 시스템 관리 › 개발자 옵션 › 'USB 디버깅' 켜기" } },
            new Maker { Key = "huawei", Name = "Huawei · Honor", Steps = new[] { "설정 › 휴대전화 정보", "'빌드 번호' 를 7번 누르기", "설정 › 시스템 및 업데이트 › 개발자 옵션 › 'USB 디버깅' 켜기" }, Note = "'충전 전용 모드에서 ADB 디버깅 허용' 도 켜면 끊기지 않습니다." },
            new Maker { Key = "sony", Name = "Sony Xperia", Steps = new[] { "설정 › 기기 정보", "'빌드 번호' 를 7번 누르기", "설정 › 시스템 › 개발자 옵션 › 'USB 디버깅' 켜기" } },
            new Maker { Key = "tv", Name = "Android TV · Google TV", Steps = new[] { "설정 › 시스템 › 정보", "'Android TV OS 빌드' 를 7번 누르기", "설정 › 시스템 › 개발자 옵션 › 'USB 디버깅' (또는 '네트워크 디버깅') 켜기" }, Note = "TV 는 보통 '주소로 연결' 에 IP:5555 를 넣어 연결합니다." },
            new Maker { Key = "other", Name = "그 밖의 기기", Steps = new[] { "설정에서 '빌드 번호' 를 찾아 7번 누르기 (설정 검색에 '빌드' 입력)", "설정에서 '개발자 옵션' 을 찾아 'USB 디버깅' 켜기", "케이블로 연결하고 기기 화면에서 '허용' 누르기" } },
        };
        public static Maker MakerOf(string manufacturer)
        {
            var m = (manufacturer ?? "").ToLowerInvariant();
            if (m == "redmi" || m == "poco") m = "xiaomi"; if (m == "oppo" || m == "realme") m = "oneplus"; if (m == "honor") m = "huawei"; if (m == "iqoo") m = "vivo";
            return Makers.FirstOrDefault(x => x.Key == m) ?? Makers.Last();
        }
    }
}
