// adb 와 Android 가 하는 말 → 쉬운 설명. 제조사별 디버깅 켜는 방법 (PC 판 src/Core/Explain.cs 와 같은 내용)
package com.namulabs.phoneonpc

import com.namulabs.adb.AdbException
import com.namulabs.adb.AdbException.Kind

object Explain {
    private val TEXTS: List<Triple<String, String, String>> = listOf(
        Triple("no open pairing window", "열려 있는 짝짓기 창을 찾지 못했습니다. '페어링 코드로 기기 페어링' 창을 띄운 채로 코드를 넣으세요.", "No open pairing window was found. Keep 'Pair device with pairing code' open while you enter the code."),
        Triple("not encrypted any more", "전에는 암호화된 무선 디버깅으로 연결하던 기기인데, 지금은 암호화 없이 답합니다. 남이 흉내 내는 것일 수 있어 멈췄습니다. 내 기기에서 'adb tcpip' 를 쓴 것이 맞다면 '주소로 연결' 로 다시 연결하세요.", "This device used encrypted wireless debugging before, but now answers without encryption. Someone could be imitating it, so the connection was stopped. If you ran 'adb tcpip' on your own device, connect again with 'By address'."),
        Triple("connect port was not found", "짝짓기는 됐지만 연결할 포트를 찾지 못했습니다. 상대 폰의 무선 디버깅 화면에 보이는 'IP 주소 및 포트' 로 연결하세요.", "Paired, but the connection port wasn't found. Connect with the 'IP address & port' shown on the other phone's Wireless debugging page."),
        Triple("Permission denied", "권한이 없습니다. 이 위치는 루트가 아니면 볼 수 없습니다.", "Permission denied. This place needs root."),
        Triple("No such file or directory", "파일이나 폴더가 없습니다.", "The file or folder doesn't exist."),
        Triple("No space left on device", "기기의 저장 공간이 모자랍니다.", "The device is out of storage."),
        Triple("Read-only file system", "읽기 전용 위치라 바꿀 수 없습니다.", "This place is read-only."),
        Triple("INSTALL_FAILED_VERSION_DOWNGRADE", "기기에 더 새 버전이 있습니다. '낮은 버전도 설치' 를 켜거나 먼저 제거하세요.", "The device has a newer version. Turn on 'Allow older version' or uninstall it first."),
        Triple("INSTALL_FAILED_UPDATE_INCOMPATIBLE", "이미 설치된 앱과 서명이 다릅니다. 기존 앱을 제거해야 설치할 수 있습니다 (앱 데이터도 지워집니다).", "The installed app has a different signature. Uninstall it first (its data is deleted too)."),
        Triple("INSTALL_FAILED_NO_MATCHING_ABIS", "이 기기의 CPU 에 맞지 않는 앱입니다.", "This app doesn't support the device's CPU."),
        Triple("INSTALL_FAILED_OLDER_SDK", "이 앱은 더 새로운 Android 가 필요합니다.", "This app needs a newer Android version."),
        Triple("INSTALL_FAILED_DEPRECATED_SDK_VERSION", "너무 오래된 Android 용으로 만든 앱이라 기기가 막았습니다.", "The device blocked this app because it was made for a very old Android version."),
        Triple("INSTALL_FAILED_MISSING_SPLIT", "나뉜 APK 중 일부가 빠졌습니다. 같은 앱의 APK 를 모두 함께 고르세요.", "Some split APKs are missing. Pick all APKs of the app together."),
        Triple("INSTALL_FAILED_INSUFFICIENT_STORAGE", "기기의 저장 공간이 모자랍니다.", "The device is out of storage."),
        Triple("INSTALL_FAILED_USER_RESTRICTED", "기기가 설치를 막았습니다. Xiaomi · Redmi 는 개발자 옵션에서 'USB를 통해 설치' 를 켜야 합니다.", "The device blocked the install. On Xiaomi and Redmi turn on 'Install via USB' in Developer options."),
        Triple("INSTALL_FAILED_VERIFICATION_FAILURE", "Play 프로텍트가 설치를 막았습니다. 기기 화면을 확인하세요.", "Play Protect blocked the install. Check the device's screen."),
        Triple("INSTALL_FAILED_ABORTED", "설치가 취소되었습니다.", "The install was cancelled."),
        Triple("INSTALL_PARSE_FAILED_NO_CERTIFICATES", "서명이 없는 APK 라 설치할 수 없습니다.", "The APK isn't signed, so it can't be installed."),
        Triple("INSTALL_PARSE_FAILED", "APK 파일이 망가졌거나 이 Android 에서 읽을 수 없습니다.", "The APK is damaged or can't be read by this Android version."),
        Triple("DELETE_FAILED_DEVICE_POLICY_MANAGER", "기기 관리자 앱이라 제거할 수 없습니다. 먼저 기기 설정에서 기기 관리자를 해제하세요.", "This is a device admin app. Turn off its admin right in the device's settings first."),
        Triple("DELETE_FAILED_INTERNAL_ERROR", "기기가 제거를 거절했습니다. 시스템 앱은 '사용 안 함' 으로 바꿀 수 있습니다.", "The device refused. System apps can be disabled instead."),
        Triple("INJECT_EVENTS", "기기가 입력을 막았습니다. Xiaomi · Redmi 는 개발자 옵션에서 'USB 디버깅(보안 설정)' 을 켜야 합니다.", "The device blocked the input. On Xiaomi and Redmi turn on 'USB debugging (Security settings)' in Developer options."),
        Triple("other user", "듀얼 앱이나 보안 폴더의 저장 공간입니다. 이 앱은 기본 사용자의 파일만 다룹니다.", "This belongs to a dual app or the Secure Folder. This app only handles the main user's files."),
        Triple("no apk", "이 파일에는 설치할 APK 가 들어 있지 않습니다.", "There is no APK to install in this file."),
        Triple("screencap", "화면을 찍지 못했습니다. 보호된 화면(은행 앱 등)은 찍을 수 없습니다.", "Couldn't take the screenshot. Protected screens such as banking apps can't be captured."),
        Triple("no activity", "열 수 있는 화면이 없는 앱입니다.", "This app has no screen to open."),
    )
    fun error(e: Throwable): String {
        val raw = (e.message ?: "").trim()
        TEXTS.firstOrNull { raw.contains(it.first, true) }?.let { return t(it.second, it.third) }
        return when ((e as? AdbException)?.kind) {
            Kind.UNREACHABLE -> t("기기에 닿지 못했습니다. 같은 Wi-Fi 인지, 무선 디버깅이 켜져 있는지 확인하세요. 무선 디버깅은 켤 때마다 포트가 바뀝니다.", "Couldn't reach the device. Check that both are on the same Wi-Fi and wireless debugging is on. Its port changes every time it is turned on.")
            Kind.NOT_AUTHORIZED -> t("기기가 이 휴대폰을 아직 모릅니다. 먼저 짝짓거나, 기기 화면에 뜬 '디버깅을 허용하시겠습니까?' 에서 허용을 누르세요.", "The device doesn't know this phone yet. Pair first, or press Allow on the device's 'Allow debugging?' window.")
            Kind.WRONG_CODE -> t("짝짓기 코드가 맞지 않습니다. 기기에 지금 보이는 6자리 코드를 넣으세요.", "Wrong pairing code. Enter the 6 digits shown on the device right now.")
            Kind.TIMEOUT -> t("시간이 지나도 대답이 없습니다. 기기 화면을 켜고 다시 해 보세요.", "No answer in time. Wake the device and try again.")
            Kind.CLOSED -> t("기기와 연결이 끊겼습니다.", "The connection to the device was lost.")
            Kind.UNSUPPORTED -> t("이 휴대폰의 Android 에서는 할 수 없는 일입니다.", "This phone's Android version can't do that.")
            Kind.PROTOCOL -> t("기기와 말이 통하지 않습니다. 짝짓기 포트와 연결 포트를 바꿔 넣지 않았는지 확인하세요.", "The device answered in an unexpected way. Check that you didn't swap the pairing port and the connection port.")
            else -> raw.ifEmpty { e.javaClass.simpleName }.take(600)
        }
    }

    class Maker(val key: String, val name: String, val steps: List<String>, val note: String? = null)
    fun makers(): List<Maker> {
        val usb = t("'USB 디버깅' 과 '무선 디버깅' 켜기", "Turn on 'USB debugging' and 'Wireless debugging'")
        return listOf(
            Maker("samsung", t("삼성 갤럭시", "Samsung Galaxy"), listOf(t("설정 › 휴대전화 정보 › 소프트웨어 정보", "Settings › About phone › Software information"), t("'빌드번호' 를 7번 누르고 잠금 비밀번호 입력", "Tap 'Build number' 7 times and enter your screen lock"), t("설정 맨 아래 '개발자 옵션' 열기", "Open 'Developer options' at the bottom of Settings"), usb), t("켤 수 없으면 '보안 위험 자동 차단' 을 끄세요.", "If it can't be turned on, switch off 'Auto Blocker'.")),
            Maker("xiaomi", "Xiaomi · Redmi · POCO", listOf(t("설정 › 휴대폰 정보", "Settings › About phone"), t("'OS 버전'(MIUI 버전) 을 7번 누르기", "Tap 'OS version' (MIUI version) 7 times"), t("설정 › 추가 설정 › 개발자 옵션", "Settings › Additional settings › Developer options"), usb, t("'USB를 통해 설치' 와 'USB 디버깅(보안 설정)' 도 켜기", "Also turn on 'Install via USB' and 'USB debugging (Security settings)'")), t("마지막 두 항목을 켜야 앱 설치와 화면 조작이 됩니다.", "The last two are needed for installing apps and controlling the screen.")),
            Maker("google", "Google Pixel", listOf(t("설정 › 휴대전화 정보", "Settings › About phone"), t("맨 아래 '빌드 번호' 를 7번 누르기", "Tap 'Build number' at the bottom 7 times"), t("설정 › 시스템 › 개발자 옵션", "Settings › System › Developer options"), usb)),
            Maker("lenovo", "Lenovo", listOf(t("설정 › 태블릿 정보 (또는 휴대전화 정보)", "Settings › About tablet (or phone)"), t("'빌드 번호' 또는 'ZUI 버전' 을 7번 누르기", "Tap 'Build number' or 'ZUI version' 7 times"), t("설정 › 시스템 (일반 설정) › 개발자 옵션", "Settings › System (General settings) › Developer options"), usb)),
            Maker("oneplus", "OnePlus · OPPO · realme", listOf(t("설정 › 기기 정보 › 버전", "Settings › About device › Version"), t("'빌드 번호' 를 7번 누르기", "Tap 'Build number' 7 times"), t("설정 › 추가 설정 (시스템 설정) › 개발자 옵션", "Settings › Additional (System) settings › Developer options"), usb), t("설치나 조작이 막히면 개발자 옵션의 '권한 모니터링 사용 안 함' 을 켜세요.", "If installs or control are blocked, turn on 'Disable permission monitoring' in Developer options.")),
            Maker("tv", "Android TV · Google TV", listOf(t("설정 › 시스템 › 정보", "Settings › System › About"), t("'Android TV OS 빌드' 를 7번 누르기", "Tap 'Android TV OS build' 7 times"), t("설정 › 시스템 › 개발자 옵션 › 'USB 디버깅' (또는 '네트워크 디버깅') 켜기", "Settings › System › Developer options › turn on 'USB debugging' (or 'Network debugging')")), t("TV 는 보통 '주소로 연결' 에 IP 주소만 넣으면 됩니다 (포트 5555).", "For a TV, 'Connect by address' with just its IP address usually works (port 5555).")),
            Maker("other", t("그 밖의 기기", "Other devices"), listOf(t("설정에서 '빌드 번호' 를 찾아 7번 누르기 (설정 검색에 '빌드' 입력)", "Find 'Build number' in Settings and tap it 7 times (search for 'build')"), t("설정에서 '개발자 옵션' 을 찾아 열기", "Find and open 'Developer options'"), usb)),
        )
    }
}
