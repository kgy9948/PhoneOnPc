// 첫 실행 설정 (4단계, 모두 건너뛸 수 있음): 모양 → 무엇을 할지 → 화면 보기 → 끝(첫 기기 연결)
package com.namulabs.phoneonpc

import androidx.activity.compose.BackHandler
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Text
import androidx.compose.runtime.*
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.unit.dp
import com.namulabs.theme.*

@Composable
fun FirstRun() {
    var at by rememberSaveable { mutableIntStateOf(0) }; val last = 3; LaunchedEffect(Unit) { Prefs.seen() }
    val end = { Prefs.firstRun = false }; BackHandler { if (at > 0) at-- else end() }
    val title = listOf(t("$APP 를 시작합니다", "Welcome to $APP"), t("상대 기기 준비", "Prepare the other device"), t("화면 보기", "Viewing the screen"), t("첫 기기 연결", "Connect your first device"))[at]
    Box(Modifier.fillMaxSize().safeDrawingPadding()) {
        NowPage(title, t("${last + 1}단계 중 ${at + 1}단계", "Step ${at + 1} of ${last + 1}"), dock = { NowDock {
            if (at > 0) NowBtn(t("이전", "Back"), kind = Kind.QUIET) { at-- }
            if (at < last) { NowBtn(t("건너뛰기", "Skip"), kind = Kind.QUIET, onClick = end); NowBtn(t("다음", "Next"), kind = Kind.FILL) { at++ } } else NowBtn(t("끝내기", "Finish"), kind = Kind.FILL, onClick = end)
        } }) { key(at) { when (at) {
            0 -> { NowSection(null) { Body(t("다른 폰 · 태블릿 · TV 를 이 휴대폰에서 다룹니다. 화면을 보며 조작하고, 앱과 파일을 정리하고, 로그를 볼 수 있습니다. 이 휴대폰 자신도 PC 없이 다룰 수 있습니다.", "Control another phone, tablet or TV from this phone: use its screen, manage its apps and files, read its logs. It also works on this very phone, without a PC.")) }
                NowSection(t("언어", "Language")) { LangChips() }; NowSection(t("모양", "Look")) { ThemeSettings() } }
            1 -> { var k by remember { mutableStateOf("samsung") }; val all = Explain.makers(); val m = all.first { it.key == k }
                NowSection(t("디버깅 켜기", "Turn on debugging"), t("조작할 기기에서 한 번만 하면 됩니다.", "Only once, on the device you want to control.")) { NowChips(all.map { it.key to it.name }, k) { k = it }; m.steps.forEachIndexed { i, s -> Body("${i + 1}. $s") }; m.note?.let { Sub(it) } }
                NowSection(t("안전하게 쓰기", "Stay safe")) { Body(t("내 기기에만 연결하세요. 짝지은 기기는 이 휴대폰에서 모두 다룰 수 있게 됩니다. 다 쓴 뒤에는 그 기기의 디버깅을 꺼 두는 편이 안전합니다.", "Connect only to your own devices. A paired device can be fully controlled from this phone. Turn its debugging off when you are done.")) } }
            2 -> NowSection(null) { MirrorOptions() }
            else -> { NowSection(t("다른 기기", "Another device"), t("같은 Wi-Fi 에 있는 Android 11 이상의 기기는 코드나 QR 로 짝짓습니다.", "Devices with Android 11 or newer on the same Wi-Fi are paired with a code or QR.")) { NowBtn(t("짝짓기 시작", "Start pairing"), kind = Kind.FILL) { end(); openPair() } }
                NowSection(t("이 휴대폰", "This phone"), t("PC 없이 이 휴대폰의 앱을 정리하고 셸과 로그를 씁니다.", "Manage this phone's apps and use its shell and logs without a PC.")) { NowBtn(t("이 휴대폰 연결", "Connect to this phone")) { end(); openSelfPair() } } }
        } } }
    }
}
