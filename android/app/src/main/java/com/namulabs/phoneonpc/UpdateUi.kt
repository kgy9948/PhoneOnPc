// 업데이트 창 (확인 → 달라진 점 → 받기 → 시스템 설치 창)
package com.namulabs.phoneonpc

import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.namulabs.phoneonpc.Updater.State
import com.namulabs.phoneonpc.core.Parse
import com.namulabs.theme.*

@Composable
fun UpdateRows() {
    val s = Updater.state; val has = s is State.Found || s is State.Getting || s is State.Ready
    Sub(when (s) { is State.Found -> t("새 버전 ${s.r.version} 이 있습니다.", "Version ${s.r.version} is out."); is State.Getting -> t("새 버전을 받고 있습니다.", "Downloading the new version."); is State.Ready -> t("${s.r.version} 을 받아 두었습니다. 설치만 하면 됩니다.", "${s.r.version} is downloaded and ready to install."); else -> t("지금 버전은 ${BuildConfig.VERSION_NAME} 입니다.", "This is version ${BuildConfig.VERSION_NAME}.") })
    NowToggle(t("새 버전이 나오면 알려 주기", "Tell me about new versions"), t("앱을 열 때 하루 한 번만 확인합니다", "Checked once a day when you open the app"), Updater.auto) { Updater.saveAuto(it) }
    run { val cx = androidx.compose.ui.platform.LocalContext.current; val re = androidx.compose.runtime.remember { androidx.compose.runtime.mutableStateOf(AfterUpdate.on(cx)) }; NowToggle(t("업데이트한 뒤 다시 켜기", "Reopen after updating"), t("Android 가 바로 여는 것을 막으면 알림으로 알려 줍니다", "If Android blocks it, you get a notification instead"), re.value) { re.value = it; AfterUpdate.setOn(cx, it) } }
    NowBtn(if (has) t("새 버전 보기", "Show the new version") else t("지금 확인", "Check now")) { if (has) Updater.open = true else Updater.check() }
}

@Composable
fun UpdateDialog() {
    if (!Updater.open) return; val s = Updater.state; val ctx = LocalContext.current; val l = LocalLook.current; val close = { Updater.open = false }
    @Composable fun Notes(r: Release) { Text("${BuildConfig.VERSION_NAME} → ${r.version}" + (if (r.size > 0) " · " + Parse.size(r.size) else ""), color = l.accent, fontSize = 15.sp); Body(UpdateCore.notes(r.notes, Lang.ko).ifEmpty { t("달라진 점을 불러오지 못했습니다.", "Couldn't load what's new.") }) }
    AlertDialog(close, {
        when (s) {
            is State.Found -> NowBtn(t("받기", "Download"), kind = Kind.FILL) { AfterUpdate.ask(ctx); Updater.download(s.r) }; is State.Getting -> NowBtn(t("멈추기", "Stop")) { Updater.cancel() }
            is State.Ready -> if (Updater.needPermission) NowBtn(t("허용하러 가기", "Go to the setting"), kind = Kind.FILL) { Updater.askPermission(ctx) } else NowBtn(t("설치", "Install"), kind = Kind.FILL, enabled = !Jobs.busy) { Updater.install(ctx) }
            is State.Failed -> NowBtn(t("다시 하기", "Try again"), kind = Kind.FILL) { s.again?.let { Updater.download(it) } ?: Updater.check() }; else -> NowBtn(t("닫기", "Close"), kind = Kind.QUIET, onClick = close) }
    }, dismissButton = { when (s) { is State.Found -> Row { NowBtn(t("이 버전은 넘기기", "Skip it"), kind = Kind.QUIET) { Updater.skip(s.r) }; NowBtn(t("나중에", "Later"), kind = Kind.QUIET, onClick = close) }; is State.Getting, is State.Ready, is State.Failed -> NowBtn(t("닫기", "Close"), kind = Kind.QUIET, onClick = close); else -> {} } },
        title = { Text(if (Updater.needPermission) t("설치를 허용해 주세요", "Allow installing") else if (s is State.Latest) t("새 버전 없음", "Up to date") else t("$APP 새 버전", "New $APP version"), fontSize = 20.sp) }, containerColor = l.surface, text = {
            Column(Modifier.heightIn(max = 420.dp).verticalScroll(rememberScrollState()), Arrangement.spacedBy(10.dp)) { when (s) {
                State.Idle, State.Checking -> { Body(t("새 버전을 찾아보는 중입니다…", "Looking for a newer version…")); NowProgress(null) }
                State.Latest -> Body(t("${BuildConfig.VERSION_NAME} 이 가장 새 버전입니다.", "${BuildConfig.VERSION_NAME} is the newest version."))
                is State.Failed -> Body(s.text); is State.Found -> Notes(s.r)
                is State.Getting -> { NowProgress(if (s.total > 0) s.done.toFloat() / s.total else null); Sub(Parse.size(s.done) + if (s.total > 0) " / " + Parse.size(s.total) else ""); Sub(t("창을 닫아도 앱이 켜져 있으면 계속 받습니다.", "It keeps downloading while the app is open, even if you close this window.")) }
                is State.Ready -> if (Updater.needPermission) Body(t("다음 화면에서 $APP 의 '이 출처 허용' 을 켜고 돌아오면 설치가 이어집니다. 이 권한은 $APP 를 업데이트할 때만 씁니다.", "Turn on 'Allow from this source' for $APP on the next screen and come back; the install continues. This is only used to update $APP."))
                    else { Body(t("파일이 진짜인지 확인했습니다. 설치하는 동안 앱이 잠깐 닫히고, 짝지은 기기와 설정은 그대로 남습니다.", "The file is verified. The app closes for a moment while installing; paired devices and settings stay.")); if (Jobs.busy) Text(t("파일을 주고받거나 설치하는 일이 끝나면 할 수 있습니다.", "Available after the current transfers and installs finish."), color = l.warn); Notes(s.r) }
            } }
        })
}
