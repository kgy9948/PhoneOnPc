# PhoneOnPc 변경 내역

## 0.11.0 (2027-01-01) — 첫 공개판 · First public version
기능은 그대로 두고, 모르는 기기 · 파일 · 네트워크를 만나도 안전하도록 다듬었습니다.
- **다른 Wi-Fi 에서 남의 기기에 붙지 않음**: 5555 포트로 여는 옛 방식은 암호화가 없습니다. PC 는 지난번과 같은 네트워크에서만 저절로 다시 연결하고, 폰은 누를 때만 연결합니다. **이미 기억한 기기는 한 번만 직접 연결해 주세요.** QR 이나 코드로 짝지은 기기는 전처럼 저절로 연결됩니다
- **무선 받기 끄기** (PC): '무선으로 바꾸기' 로 연 포트를 '더보기' 나 `PhoneOnPc usb` 로 닫습니다
- **폰의 파일 바로 열기** (PC): 사진 · 영상 · 문서처럼 아는 종류만 바로 엽니다. 프로그램일 수 있는 파일은 받은 뒤에도 Windows 가 실행하기 전에 묻습니다. 잠깐 연 파일은 앱을 끝낼 때 지웁니다
- **폴더 받기** (PC): 대소문자만 다른 두 파일이 하나로 합쳐지던 문제를 고쳤습니다
- 꾸며 낸 기기 이름 · 파일 이름 · 웹 페이지 정보가 PC 의 명령이나 다른 폴더에 끼어들지 못합니다
- 암호화해 연결하던 기기가 갑자기 암호화 없이 답하면 연결하지 않고 알려 줍니다 (Android)
- 새 버전은 앱 안에서 확인하고 설치합니다. PC 는 릴리스의 SHA-256 이 맞을 때만, 폰은 서명이 같을 때만 설치합니다
- 버그 신고 파일에서 기기 이름과 일련번호도 가립니다. 영어 화면에서 사라지던 `&` 글자를 고쳤습니다

---
Same features, made safe against unknown devices, files and networks.
- **No more connecting to a stranger's device on another Wi-Fi**: the old way over port 5555 is not encrypted. The PC now reconnects by itself only on the network where it last worked, and the phone only when you tap. **Connect devices you already had once by hand.** Devices paired by QR or code still reconnect by themselves
- **Stop accepting wireless** (PC): close the port opened by 'Switch to wireless' from 'More' or with `PhoneOnPc usb`
- **Opening files from the phone** (PC): only known kinds such as photos, videos and documents open directly. For files that could be programs, Windows asks before running them, also after downloading. Files opened this way are deleted when the app closes
- **Downloading folders** (PC): two files whose names differ only in upper and lower case no longer become one
- Made-up device names, file names and web page data can't slip into commands or other folders on the PC
- If a device that used encryption suddenly answers without it, the app stops and tells you (Android)
- New versions are found and installed inside the app. The PC installs only if the release's SHA-256 matches, the phone only if the signature is the same
- Bug reports now hide device names and serial numbers too. The missing `&` in the English screens is back

## 0.9.0 ~ 0.10.1 (2026-12)
공개하기 전의 시험판 · Test versions before the first public release
