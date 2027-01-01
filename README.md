# PhoneOnPc

**Android 기기를 PC 에서, 또는 다른 폰에서 다루는 앱. 화면 · 파일 · 앱 · 로그를 명령어 없이.**
**Control your Android devices from a PC or another phone: screen, files, apps and logs, without typing commands.**

**[웹사이트 · Website](https://kgy9948.github.io/PhoneOnPc/)** · [다운로드 · Download](../../releases/latest) · Windows 10 · 11 (x64), Android 8+ · [변경 내역 · Changelog](CHANGELOG.md)

ADB(Android 의 공식 디버깅 통로)와 scrcpy 를 씁니다. 다룰 기기에 앱을 설치하지 않아도 되고, 루트도 필요 없습니다.

## 먼저 읽어 주세요
- **디버깅을 켜고 PC 나 폰을 허용하면, 그 PC 나 폰은 기기의 화면 · 파일 · 앱을 모두 다룰 수 있습니다.** 내 기기에만, 내가 쓰는 PC 에서만 허용하세요
- 모르는 "디버깅을 허용할까요?" 창은 거절하세요. 공용 PC 에서는 '항상 허용' 을 누르지 마세요
- 무선은 **QR 이나 6자리 코드로 짝짓는 방식**(Android 11 이상)을 쓰세요. 암호화됩니다. 5555 포트로 여는 옛 방식은 암호화되지 않으니 집처럼 믿을 수 있는 Wi-Fi 에서만 쓰세요
- 다 쓴 뒤에는 꺼 두세요: 개발자 옵션 › '무선 디버깅' 과 'USB 디버깅' 끄기. 허용했던 PC 를 모두 지우려면 'USB 디버깅 권한 승인 취소'
- 다른 사람의 기기에는 주인의 허락 없이 쓰지 마세요

## 시작하기
1. 다룰 기기: 설정 › 휴대전화 정보 › 소프트웨어 정보에서 **'빌드번호' 를 7번** 누르면 '개발자 옵션' 이 생깁니다 (제조사마다 조금 다르며, 앱의 '디버깅 켜는 방법' 에 나와 있습니다)
2. 개발자 옵션에서 **'USB 디버깅'**(케이블) 또는 **'무선 디버깅'**(Android 11 이상)을 켭니다
3. 케이블을 꽂고 기기 화면에서 '허용' 을 누르거나, PhoneOnPc 의 '무선 연결' 에 나오는 QR 코드를 '무선 디버깅 › QR 코드로 기기 페어링' 으로 비춥니다

## Windows
- **화면**: 보고 조작하고 녹화합니다. 소리, 카메라, 앱을 따로 띄우는 새 화면도 됩니다
- **파일**: 탐색기처럼 보고 끌어다 놓습니다 · **앱**: 설치(apk · apks · xapk · apkm) · 제거 · 끄기 · 권한 · APK 꺼내기
- **살펴보기**: 성능 그래프 · 로그 · 터미널 · 화면 구조 · **한꺼번에**: 여러 기기에 설치와 명령, 매크로, 백업
- **명령줄**: `PhoneOnPc help` (`--json`). 다른 프로그램이 켜 둔 ADB 서버는 함께 쓰고, 묻지 않고 끄지 않습니다

## Android (Android 8 이상)
- 같은 Wi-Fi 의 폰 · 태블릿 · TV 를 코드나 QR 로 짝짓고, 화면을 보며 손가락으로 조작합니다
- 자기 자신도 다룹니다: 무선 디버깅으로 PC 없이 앱 정리 · 셸 · 로그
- 앱 · 파일 · 셸 · logcat · 성능 · 화면 찍기 · 리모컨 · 다시 시작
- 기본 사용자만 다룹니다. 듀얼 앱 · 보안 폴더는 건드리지 않습니다
- Google 의 'Android 개발자 확인' 제도를 알리는 안내([FreeDroidWarn](https://github.com/woheller69/FreeDroidWarn))가 켤 때 나옵니다. 이번만 · 다음 업데이트까지 · 평생 가운데 골라 닫을 수 있습니다

## 안전과 개인정보
- 스스로 접속하는 곳은 내 기기와, 하루 한 번 새 버전을 확인하는 kgy9948.github.io · GitHub 뿐입니다 (설정에서 끔). 사용 기록을 보내지 않습니다
- 연결 열쇠는 Windows 에서는 `.android` 폴더, Android 에서는 앱 안에만 있고 백업에 들어가지 않습니다. 열쇠를 남에게 주지 마세요
- **알아 둘 한계**: ADB 는 기기가 PC 를 확인하지만, PC 가 기기를 확인하지는 않습니다 (공식 adb 와 같습니다). 나쁜 사람이 있는 Wi-Fi 에서는 내 기기인 척하는 기계에 붙을 수 있으니, 그런 곳에서는 케이블을 쓰세요
- ADB 서버는 이 PC 안(127.0.0.1)에서만 받지만, 같은 PC 에서 도는 다른 프로그램도 쓸 수 있습니다. ADB 의 원래 구조입니다
- 보안 문제는 공개 글 대신 kgy9948@naver.com 으로 알려 주세요

## 빌드
- Windows: `tools/fetch.ps1` (scrcpy 5.2 를 공식 릴리스에서 받아 SHA-256 확인) → `dotnet build PhoneOnPc.csproj -c Release` · 시험: `tests/unit`
- Android: `android/` 에서 `./gradlew :app:assembleRelease`. ADB 부분은 화면이 없는 모듈 [`android/adb`](android/adb/README.md)

[MIT License](LICENSE) · 함께 든 것: [NOTICE.md](NOTICE.md) · Genymobile · Google 과 관계없는 독립 프로그램입니다 · kgy9948@naver.com · [X @daenamu_Labs](https://x.com/daenamu_Labs)

---

## English
PhoneOnPc uses ADB, Android's own debugging channel, and scrcpy. Nothing has to be installed on the device you control, and no root is needed.

### Please read first
- **Once you turn on debugging and allow a PC or phone, it can control the device's screen, files and apps.** Allow it only on your own devices and only from computers you use yourself
- Refuse any "Allow debugging?" window you didn't expect. Don't tick "Always allow" on a shared computer
- For wireless, **pair with the QR code or the 6-digit code** (Android 11 or newer): it is encrypted. The old way over port 5555 is not, so use it only on a Wi-Fi you trust, such as at home
- Turn it off when you are done: Developer options › switch off 'Wireless debugging' and 'USB debugging'. 'Revoke USB debugging authorizations' forgets every computer you allowed
- Never use it on someone else's device without the owner's permission

### Getting started
1. On the device: Settings › About phone, tap **'Build number' seven times**. 'Developer options' appears (names differ a little by maker; see 'How to turn on debugging' in the app)
2. In Developer options turn on **'USB debugging'** (cable) or **'Wireless debugging'** (Android 11 or newer)
3. Plug in the cable and press 'Allow' on the device, or scan the QR code on PhoneOnPc's 'Wireless' page with 'Wireless debugging › Pair device with QR code'

### What it does
- **Windows**: view, control and record the screen with sound, camera and separate app displays; browse files by drag and drop; install (apk, apks, xapk, apkm), remove, disable and extract apps; performance graphs, logs, terminal, layout inspector; several devices at once, macros, backup; command line with `--json`
- **Android 8+**: pair phones, tablets and TVs on the same Wi-Fi and control them by touch; manage the phone it runs on without a PC; apps, files, shell, logcat, performance, screenshots, remote control. Main user only: dual apps and the Secure Folder are never touched. At start it shows the [FreeDroidWarn](https://github.com/woheller69/FreeDroidWarn) notice about Google's developer verification, which you can close once, until the next update or for good

### Security and privacy
- The app contacts only your devices and, once a day, kgy9948.github.io and GitHub to look for a new version (can be turned off). No usage data is sent
- Connection keys stay in the `.android` folder on Windows and inside the app on Android, outside backups. Never give them away
- **Known limit**: with ADB the device checks the PC, but the PC does not check the device (the official adb works the same way). On a Wi-Fi with attackers, a machine could pose as your device, so use a cable there
- The ADB server listens only inside this PC (127.0.0.1), but other programs on the same PC can use it too. That is how ADB is built
- Please report security problems to kgy9948@naver.com instead of in public

[MIT License](LICENSE). Bundled software: [NOTICE.md](NOTICE.md). Independent project, not affiliated with Genymobile or Google.
