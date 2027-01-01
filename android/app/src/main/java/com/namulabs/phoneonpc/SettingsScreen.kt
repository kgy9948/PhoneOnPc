// 설정: 모양 · 연결 · 화면 보기 · 업데이트 · 실험실 · 정보
package com.namulabs.phoneonpc

import android.content.ClipData
import android.content.Intent
import android.net.Uri
import android.os.Build
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.core.content.FileProvider
import com.namulabs.theme.*
import java.util.zip.ZipEntry
import java.util.zip.ZipOutputStream

@Composable
fun ThemeSettings() = NowChips(listOf("auto" to t("자동", "Auto"), "light" to t("밝게", "Light"), "dark" to t("어둡게", "Dark")), NowThemes.id) { NowThemes.choose(it) }
@Composable
fun LangChips() = NowChips(listOf("auto" to t("기기 언어", "Device language"), "ko" to "한국어", "en" to "English"), Prefs.lang) { Prefs.saveLang(it) }

@OptIn(ExperimentalLayoutApi::class)
@Composable
fun SettingsScreen() {
    val ctx = LocalContext.current; var lic by remember { mutableStateOf(false) }
    val panes = listOfNotNull(
        Pane(t("모양", "Look")) { Body(t("테마", "Theme")); ThemeSettings(); Spacer(Modifier.height(4.dp)); Body(t("언어", "Language")); LangChips(); var boot by remember { mutableStateOf(NowBoot.wanted(ctx)) }; NowToggle(t("앱을 켤 때 부팅 애니메이션 보기", "Play the startup animation"), t("화면을 누르면 건너뜁니다", "Tap to skip it"), boot) { boot = it; NowBoot.setWanted(ctx, it) } },
        Pane(t("연결", "Connection")) {
            NowToggle(t("아는 기기에 알아서 연결", "Connect to known devices by itself"), t("같은 Wi-Fi 에 나타나면 연결합니다. '연결 끊기' 를 누른 기기는 빼고요", "When they appear on the same Wi-Fi, except those you disconnected yourself"), Prefs.auto) { Prefs.saveAuto(it) }
            Info(t("이 휴대폰의 열쇠 지문", "This phone's key fingerprint"), Hub.keys.fingerprint); Sub(t("상대 기기가 '디버깅을 허용하시겠습니까?' 를 물을 때 같은 지문이 보이면 이 휴대폰입니다. 열쇠는 이 앱 안에만 있습니다.", "When a device asks 'Allow debugging?', the same fingerprint means it is this phone. The key never leaves this app."))
            NowBtn(t("디버깅 켜는 방법", "How to turn on debugging")) { help = true }
        },
        Pane(t("화면 보기", "Viewing the screen"), t("scrcpy 로 화면을 받아 옵니다. 다음에 볼 때부터 적용됩니다.", "Uses scrcpy. Applies the next time you view a screen.")) { MirrorOptions() },
        if (BuildConfig.PUBLIC) Pane(t("업데이트", "Updates")) { UpdateRows() } else null,
        Pane(t("실험실", "Labs"), t("아직 다듬는 중인 기능입니다. 기기에 따라 안 될 수 있습니다.", "Still rough. May not work on every device.")) {
            NowToggle(t("USB 케이블로 연결", "Connect with a USB cable"), t("OTG 케이블로 꽂은 폰을 기기 화면에서 연결합니다", "Connect a phone plugged in with an OTG cable, from the Devices page"), Prefs.labUsb) { Prefs.saveUsb(it) }
            NowToggle(t("앱을 별도 화면에서 열기", "Open an app in its own display"), t("상대 화면은 그대로 두고 앱 하나만 이쪽에서 봅니다 (Android 10 이상)", "Use one app here while the other screen stays as it is (Android 10 or newer)"), Prefs.labDisplay) { Prefs.saveDisplay(it) }
            var can by remember { mutableStateOf(Hub.me.canEnable) }
            if (Build.VERSION.SDK_INT >= 30) NowToggle(t("이 휴대폰의 무선 디버깅을 앱이 켜기", "Let the app turn on this phone's wireless debugging"), t("다시 시작한 뒤에도 '연결' 만 누르면 됩니다. 이 휴대폰과 연결된 상태에서 켤 수 있습니다", "After a restart, 'Connect' is enough. Turn this on while connected to this phone"), can, can || Hub.self.on) { on -> Hub.work { val e = runCatching { if (on) Hub.me.allowRestart() else Hub.self.live().let { c -> with(com.namulabs.phoneonpc.core.Ops) { grant(c, ctx.packageName, android.Manifest.permission.WRITE_SECURE_SETTINGS, false) } } }.exceptionOrNull(); Hub.ui { can = Hub.me.canEnable; if (e != null) Ui.fail(e) } } }
        },
        Pane(t("정보", "About")) {
            Body("$APP ${BuildConfig.VERSION_NAME}", bold = true); Sub("NAMU.LABS · MIT License"); if (BuildConfig.PUBLIC) Sub(t("연결한 기기와 새 버전 확인 말고는 어디에도 접속하지 않습니다.", "Connects only to your devices and, to check for new versions, to our site.")) else Sub(t("연결한 기기 말고는 어디에도 접속하지 않습니다. 새 버전은 NowDock 이 알려 줍니다.", "Connects only to your devices. NowDock tells you about new versions."))
            FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
                NowBtn(t("버그 신고", "Report a bug")) { Ui.ask = Ask(t("버그 신고", "Report a bug"), t("앱의 기록을 ZIP 으로 묶어 메일 앱을 엽니다. IP 주소 · 일련번호 · 메일 주소는 가렸고, 보내기 전에 직접 살펴볼 수 있습니다.", "Packs the app's log into a ZIP and opens your mail app. IP addresses, serial numbers and mail addresses are masked, and you can review everything before sending."), t("메일 쓰기", "Write mail")) { report(ctx) } }
                NowBtn(t("메일", "E-mail")) { open(ctx, "mailto:kgy9948@naver.com?subject=" + Uri.encode("[$APP Android ${BuildConfig.VERSION_NAME}]")) }; NowBtn("X") { open(ctx, "https://x.com/daenamu_Labs") }; if (BuildConfig.PUBLIC) NowBtn(t("사이트", "Website")) { open(ctx, SITE) }; NowBtn(t("후원", "Support us")) { open(ctx, DONATE) }; NowBtn(t("처음 설정 다시", "First-time setup again")) { Prefs.firstRun = true }; NowBtn(t("오픈소스 고지", "Open-source notices")) { lic = true }; NowBtn(FreeDroidWarn.againText()) { FreeDroidWarn.again(ctx) { warnLook(ctx) } }
            }
        })
    NowPage(t("설정", "Settings"), t("바꾸면 바로 저장됩니다.", "Changes are saved right away."), full = true) { Column(Modifier.fillMaxSize().verticalScroll(rememberScrollState()).padding(horizontal = 16.dp, vertical = 8.dp)) { NowPanes(panes); Spacer(Modifier.height(24.dp)) } }
    if (help) HelpDialog { help = false }
    if (lic) { val txt = remember { listOf("scrcpy-LICENSE.txt", "conscrypt-NOTICE.txt").joinToString("\n\n") { f -> ctx.assets.open(f).use { String(it.readBytes()) } } }
        AlertDialog({ lic = false }, { NowBtn(t("닫기", "Close"), kind = Kind.QUIET) { lic = false } }, title = { Text(t("오픈소스 고지", "Open-source notices"), fontSize = 20.sp) }, containerColor = LocalLook.current.surface, text = { Column(Modifier.verticalScroll(rememberScrollState()), Arrangement.spacedBy(10.dp)) { Body("scrcpy-server 5.2 — Genymobile, Romain Vimont\nConscrypt — Google\nAndroidX · Jetpack Compose · Kotlin — Google, JetBrains\nFreeDroidWarn — woheller69"); Sub(t("모두 Apache License 2.0 이며, Conscrypt 안의 BoringSSL 은 OpenSSL · ISC 라이선스입니다.", "All under the Apache License 2.0. BoringSSL inside Conscrypt is under the OpenSSL and ISC licences.")); Mono(txt) } }) }
}
private var help by mutableStateOf(false)

private fun report(c: android.content.Context) {
    val f = Save.temp(c, "$APP-report.zip"); ZipOutputStream(f.outputStream()).use { z ->
        z.putNextEntry(ZipEntry("info.txt")); z.write(("$APP Android ${BuildConfig.VERSION_NAME}\n${Build.MANUFACTURER} ${Build.MODEL} · Android ${Build.VERSION.RELEASE} (SDK ${Build.VERSION.SDK_INT}) · ${Build.SUPPORTED_ABIS.joinToString()}\n" + Hub.devices.joinToString("\n") { "device: self=${it.self} ${it.model} SDK ${it.sdk} ${it.state}" }).toByteArray()); z.closeEntry()
        z.putNextEntry(ZipEntry("log.txt")); z.write(Log.read().toByteArray()); z.closeEntry() }
    val u = FileProvider.getUriForFile(c, c.packageName + ".files", f)
    val i = Intent(Intent.ACTION_SEND).setType("application/zip").putExtra(Intent.EXTRA_EMAIL, arrayOf("kgy9948@naver.com")).putExtra(Intent.EXTRA_SUBJECT, "[$APP Android ${BuildConfig.VERSION_NAME}] ").putExtra(Intent.EXTRA_TEXT, t("무엇을 하다가 어떤 일이 있었는지 적어 주세요:\n\n", "What were you doing and what happened?\n\n")).putExtra(Intent.EXTRA_STREAM, u).addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION).apply { clipData = ClipData.newRawUri("", u); selector = Intent(Intent.ACTION_SENDTO, Uri.parse("mailto:")) }
    runCatching { c.startActivity(i) }.recoverCatching { i.selector = null; c.startActivity(Intent.createChooser(i, null)) }.onFailure { Ui.say = t("메일 앱이 없습니다. kgy9948@naver.com 으로 알려 주세요.", "No mail app found. Please write to kgy9948@naver.com.") }
}
