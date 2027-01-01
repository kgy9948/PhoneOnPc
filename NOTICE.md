# NOTICE

PhoneOnPc — Copyright (c) 2026 kgy9948 (NAMU.LABS), MIT License ([LICENSE](LICENSE)).

## Windows 판에 함께 든 것 · Bundled with the Windows version
공식 scrcpy 5.2 Windows 묶음의 파일을 고치지 않고 그대로 넣습니다. 저장소에는 없고 `tools/fetch.ps1` 이 받아 SHA-256 을 확인합니다. 라이선스 전문은 [`tools/licenses`](tools/licenses) 와 설치 폴더의 `tools\licenses` 에 있습니다.
Unmodified files of the official scrcpy 5.2 release for Windows. They are not in this repository; `tools/fetch.ps1` downloads them and checks the SHA-256. Full licence texts: [`tools/licenses`](tools/licenses), also installed in `tools\licenses`.

| 구성 요소 · Component | 버전 · Version | 라이선스 · License | 소스 · Source |
|---|---|---|---|
| scrcpy, scrcpy-server (Genymobile, Romain Vimont) | 5.2 | Apache-2.0 | https://github.com/Genymobile/scrcpy/tree/v5.2 |
| adb.exe, AdbWinApi.dll, AdbWinUsbApi.dll (Android SDK Platform-Tools, The Android Open Source Project) | 37.0.4 | Apache-2.0 외 · and others, see platform-tools-NOTICE.txt | https://android.googlesource.com/platform/packages/modules/adb · https://android.googlesource.com/platform/development (host/windows/usb) |
| FFmpeg (avcodec, avformat, avutil, swresample) | 9.1 | LGPL-2.1-or-later | https://ffmpeg.org/releases/ffmpeg-9.1.tar.xz |
| dav1d (avcodec 안에 · inside avcodec) | 1.5.5 | BSD-2-Clause | https://code.videolan.org/videolan/dav1d/-/tree/1.5.5 |
| libusb | 1.0.30 | LGPL-2.1-or-later | https://github.com/libusb/libusb/releases/tag/v1.0.30 |
| SDL3 | 3.4.22 | zlib | https://github.com/libsdl-org/SDL/releases/tag/release-3.4.22 |
| QRCoder | 1.6.0 | MIT | https://github.com/codebude/QRCoder |

FFmpeg 와 libusb 는 따로 든 DLL 이라 직접 만든 것으로 바꿀 수 있습니다. 만든 방법: https://github.com/Genymobile/scrcpy/tree/v5.2/app/deps . 두 소스는 각 릴리스의 `PhoneOnPc-<버전>-LGPL-sources.zip` 에도 있습니다.
FFmpeg and libusb are separate DLL files that you can replace with your own builds. Build scripts: https://github.com/Genymobile/scrcpy/tree/v5.2/app/deps . Both sources are also in `PhoneOnPc-<version>-LGPL-sources.zip` of each release.

## Android 판에 함께 든 것 · Bundled with the Android version
| 구성 요소 · Component | 라이선스 · License |
|---|---|
| scrcpy-server 5.2 (Genymobile, Romain Vimont) | Apache-2.0 |
| Conscrypt 2.5.2 (Google, BoringSSL 포함 · incl. BoringSSL) | Apache-2.0, OpenSSL/ISC |
| AndroidX, Jetpack Compose, Kotlin, kotlinx.coroutines | Apache-2.0 |
| [FreeDroidWarn](https://github.com/woheller69/FreeDroidWarn) (woheller69), 안내의 문장과 링크 · text and links of the startup notice | Apache-2.0 |
| Gradle Wrapper (만들 때만 · build only) | Apache-2.0 |

`helper.dex` 는 이 저장소의 [`helper/`](helper) 에서, [`android/adb`](android/adb) 는 공개된 프로토콜을 보고 직접 만든 것입니다 (MIT).
`helper.dex` is built from [`helper/`](helper); [`android/adb`](android/adb) is our own implementation of the public protocol (MIT).

PhoneOnPc 는 Genymobile · Google 과 관계없는 독립 프로그램입니다. Android 는 Google LLC 의 상표입니다.
PhoneOnPc is an independent project, not affiliated with Genymobile or Google. Android is a trademark of Google LLC.
