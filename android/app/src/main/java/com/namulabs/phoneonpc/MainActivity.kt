package com.namulabs.phoneonpc

import android.os.Bundle
import androidx.compose.ui.graphics.toArgb
import androidx.activity.ComponentActivity
import androidx.activity.compose.BackHandler
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.compose.foundation.layout.*
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.outlined.*
import androidx.compose.material3.Surface
import androidx.compose.runtime.*
import androidx.compose.ui.Modifier
import com.namulabs.theme.*
import kotlinx.coroutines.delay

/** 켤 때 나오는 'Android 개발자 확인' 안내의 색 (설정 '안내 다시 보기'도 같이 씀) */
internal fun warnLook(c: android.content.Context) = NowThemes.look(NowBoot.systemDark(c)).let { FreeDroidWarn.Look(it.surface.toArgb(), it.text.toArgb(), it.sub.toArgb(), it.line.toArgb(), it.accent.toArgb(), it.cardRadius.value) }

class MainActivity : ComponentActivity() {
    override fun onCreate(b: Bundle?) {
        super.onCreate(b); AfterUpdate.korean = { Lang.ko }; AfterUpdate.seen(this); enableEdgeToEdge()
        setContent { NowLook { Surface(Modifier.fillMaxSize(), color = LocalLook.current.window) { if (Prefs.firstRun) FirstRun() else Root() }; Asks() } }
        NowBoot.play(this, b, NowThemes.isDark(this))
        FreeDroidWarn.korean = { Lang.ko }; FreeDroidWarn.attach(this, b, { warnLook(this) }, ready = { !Prefs.firstRun && !NowBoot.showing })
    }
    override fun onNewIntent(i: android.content.Intent) { super.onNewIntent(i); FreeDroidWarn.newIntent(this, i) }
    override fun onStart() { super.onStart(); Hub.start() }
    override fun onStop() { super.onStop(); if (!isChangingConfigurations) Hub.stop() }
    override fun onResume() { super.onResume(); if (BuildConfig.PUBLIC) Updater.resumed(this) }
}

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun Root() {
    BackHandler(Ui.tab != Ui.DEVICES) { Ui.tab = Ui.DEVICES }
    val items = listOf(NavItem(Ui.DEVICES, Icons.Outlined.Devices, t("기기", "Devices")), NavItem(Ui.APPS, Icons.Outlined.Apps, t("앱", "Apps")), NavItem(Ui.FILES, Icons.Outlined.Folder, t("파일", "Files")), NavItem(Ui.TOOLS, Icons.Outlined.Build, t("도구", "Tools")), NavItem(Ui.SETTINGS, Icons.Outlined.Settings, t("설정", "Settings"), if (Updater.state is Updater.State.Found || Updater.state is Updater.State.Ready) "1" else null))
    val ime = WindowInsets.isImeVisible
    NowScaffold(items, Ui.tab, { if (it == Ui.tab && it == Ui.TOOLS) Ui.tool = ""; Ui.tab = it }, Modifier.imePadding(), hide = ime && wide() == Wide.COMPACT) {
        Column(Modifier.fillMaxSize()) { Box(Modifier.weight(1f)) { when (Ui.tab) { Ui.DEVICES -> DevicesScreen(); Ui.APPS -> AppsScreen(); Ui.FILES -> FilesScreen(); Ui.TOOLS -> ToolsScreen(); else -> SettingsScreen() } }; JobStrip() }
    }
    if (BuildConfig.PUBLIC) { UpdateDialog(); LaunchedEffect(Unit) { delay(1500); Updater.quiet() } }   // 하루 한 번 (끌 수 있음)
    // 주고받는 동안 화면이 꺼져 끊기지 않게
    val v = androidx.compose.ui.platform.LocalView.current; val busy = Jobs.busy; DisposableEffect(busy) { v.keepScreenOn = busy; onDispose { v.keepScreenOn = false } }
}
