// 앱: 목록(찾기 · 거르기) + 자세히(열기 · 멈추기 · 끄기 · 제거 · 데이터 지우기 · APK 꺼내기 · 권한) + 설치
package com.namulabs.phoneonpc

import android.graphics.BitmapFactory
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.Image
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.lazy.rememberLazyListState
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.outlined.*
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.namulabs.adb.InstallOptions
import com.namulabs.adb.install
import com.namulabs.adb.push
import com.namulabs.adb.sh
import com.namulabs.adb.shellQuote
import com.namulabs.adb.uninstall
import com.namulabs.phoneonpc.core.*
import com.namulabs.theme.*
import java.io.File
import java.text.DateFormat
import java.util.Date

@Composable fun AppsScreen() = NeedDev { d -> Apps(d) }

@Composable
private fun Apps(d: Dev) {
    val ctx = LocalContext.current; val load = rememberLoad(d) { d.io { Ops.apps(it).sortedBy { a -> a.name.lowercase() } } }
    val icons = remember(d) { mutableStateMapOf<String, ImageBitmap>() }; var q by remember { mutableStateOf("") }; var kind by remember { mutableStateOf("user") }; var sel by remember { mutableStateOf<String?>(null) }; var pick by remember { mutableStateOf<List<Ops.Src>?>(null) }
    val all = load.value ?: emptyList(); val shown = remember(all, q, kind) { all.filter { a -> when (kind) { "user" -> !a.system; "system" -> a.system; "off" -> !a.enabled; else -> true } && (q.isBlank() || a.name.contains(q.trim(), true) || a.pkg.contains(q.trim(), true)) } }
    LaunchedEffect(all) { if (all.isNotEmpty()) runCatching { d.io { c -> Ops.icons(c, all.sortedBy { it.system }.map { it.pkg }.filter { it !in icons }, 96, { Ui.tab != Ui.APPS }) { p, b -> BitmapFactory.decodeByteArray(b, 0, b.size)?.asImageBitmap()?.let { Hub.ui { icons[p] = it } } } } } }
    val picker = rememberLauncherForActivityResult(ActivityResultContracts.OpenMultipleDocuments()) { l -> if (l.isNotEmpty()) Hub.work { val s = l.map { Save.src(ctx, it) }; Hub.ui { if (s.any { Regex(""".*\.(apk|xapk|apkm|apks)$""", RegexOption.IGNORE_CASE).matches(it.name) }) pick = s else Ui.say = t("APK · XAPK · APKM · APKS 파일을 골라 주세요.", "Pick APK, XAPK, APKM or APKS files.") } } }
    val app = all.find { it.pkg == sel }
    NowListDetail(app != null, { sel = null }, 400.dp, t("앱을 고르면 여기에서 다룰 수 있습니다.", "Pick an app to manage it here."), list = {
        NowPage(t("앱", "Apps"), if (load.value == null) null else t("${shown.size}개", if (shown.size == 1) "1 app" else "${shown.size} apps"), actions = { IconBtn(Icons.Outlined.Refresh, t("새로 고침", "Refresh"), !load.busy) { load.again() }; DevPick() }, full = true, dock = { NowDock { NowBtn(t("앱 설치", "Install an app"), kind = Kind.FILL, icon = Icons.Outlined.InstallMobile) { picker.launch(arrayOf("*/*")) } } }) {
            Column(Modifier.nowColumn().padding(horizontal = 16.dp), Arrangement.spacedBy(8.dp)) {
                NowField(q, { q = it }, Modifier.fillMaxWidth(), placeholder = { Text(t("이름 · 패키지로 찾기", "Search by name or package")) }, singleLine = true, leadingIcon = { Icon(Icons.Outlined.Search, null) }, trailingIcon = if (q.isEmpty()) null else { { IconBtn(Icons.Outlined.Close, t("지우기", "Clear")) { q = "" } } })
                NowChips(listOf("user" to t("설치한 앱", "Installed"), "system" to t("시스템", "System"), "off" to t("꺼 둔 앱", "Disabled"), "all" to t("모두", "All")), kind) { kind = it }
            }
            Loaded(load) { if (shown.isEmpty()) Column(Modifier.nowColumn()) { NowEmpty(t("맞는 앱이 없습니다.", "No matching apps.")) } else LazyColumn(Modifier.fillMaxSize().nowColumn(), rememberLazyListState(), PaddingValues(vertical = 8.dp)) { items(shown, { it.pkg }) { a -> AppRow(a, icons[a.pkg], a.pkg == sel) { sel = a.pkg } } } }
        }
    }) { app?.let { a -> key(a.pkg) { AppDetail(d, a, icons[a.pkg], { sel = null }) { load.again() } } } }
    pick?.let { s -> InstallDialog(d, s, { pick = null }) { load.again() } }
}
@Composable
private fun AppRow(a: AppItem, icon: ImageBitmap?, on: Boolean, f: () -> Unit) {
    Row(Modifier.fillMaxWidth().marked(on).clickable(onClick = f).heightIn(min = 60.dp).padding(horizontal = 16.dp, vertical = 8.dp), Arrangement.spacedBy(14.dp), Alignment.CenterVertically) {
        AppIcon(icon, 40); Column(Modifier.weight(1f)) { Body(a.name, max = 1); Sub(a.pkg, max = 1) }
        if (!a.enabled) Sub(t("꺼 둠", "Disabled")) else if (a.size > 0) Sub(Parse.size(a.size))
    }
}
@Composable private fun AppIcon(i: ImageBitmap?, dp: Int) = if (i != null) Image(i, null, Modifier.size(dp.dp)) else Icon(Icons.Outlined.Android, null, Modifier.size(dp.dp).padding((dp / 8).dp), tint = LocalLook.current.sub)

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun AppDetail(d: Dev, a: AppItem, icon: ImageBitmap?, back: () -> Unit, changed: () -> Unit) {
    val ctx = LocalContext.current; val l = LocalLook.current; var busy by remember { mutableStateOf(false) }; var said by remember { mutableStateOf<String?>(null) }; val perms = rememberLoad(d, a.pkg) { d.io { Ops.permissions(it, a.pkg) } }; var showPerms by remember { mutableStateOf(false) }
    fun act(ok: String, refresh: Boolean = false, f: (com.namulabs.adb.AdbClient) -> Unit) { busy = true; said = null; Hub.work { val e = runCatching { f(d.live()) }.exceptionOrNull(); Hub.ui { busy = false; if (e != null) Ui.fail(e) else { said = ok; if (refresh) changed() } } } }
    NowPage(a.name, a.pkg, onBack = if (wide() == Wide.EXPANDED) null else back) {
        NowSection(null) {
            Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(16.dp)) { AppIcon(icon, 56); Column(Modifier.weight(1f)) { Body(t("버전 ", "Version ") + a.version.ifEmpty { a.code.toString() }, bold = true); Sub(listOfNotNull(if (a.system) t("시스템 앱", "System app") else null, if (!a.enabled) t("꺼 둠", "Disabled") else null, if (a.debuggable) t("디버그 빌드", "Debuggable") else null, if (a.size > 0) Parse.size(a.size) else null).joinToString(" · ")) } }
            FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
                if (a.launchable && a.enabled) NowBtn(t("열기", "Open"), kind = Kind.FILL, enabled = !busy) { act(t("기기에서 열었습니다.", "Opened on the device.")) { Ops.launch(it, a.pkg) } }
                if (a.launchable && a.enabled && !d.self && Prefs.labDisplay && d.sdk >= 29) NowBtn(t("별도 화면에서 열기", "Open in its own display")) { MirrorActivity.start(ctx, d, a.pkg) }
                NowBtn(t("강제로 멈추기", "Force stop"), enabled = !busy) { act(t("멈췄습니다.", "Stopped.")) { Ops.stop(it, a.pkg) } }
                NowBtn(t("APK 꺼내기", "Extract APK"), enabled = !busy) { val c = ctx.applicationContext
                    Jobs.add(t("${a.name} 꺼내기", "Extracting ${a.name}")) { j -> val x = d.live(); val p = Ops.paths(x, a.pkg); t("저장했습니다: ", "Saved: ") + Save.put(c, a.name + "-" + a.version.ifEmpty { a.code.toString() } + if (p.size == 1) ".apk" else ".apks") { o -> Ops.extract(x, p, o, j::progress) } } }
            }
            if (busy) NowDots(); said?.let { Sub(it) }
        }
        NowSection(t("정리", "Clean up")) {
            FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
                if (a.pkg != ctx.packageName || !d.self) {
                    NowBtn(if (a.enabled) t("사용 안 함", "Disable") else t("다시 켜기", "Enable"), enabled = !busy) { val go = { act(if (a.enabled) t("껐습니다. 언제든 다시 켤 수 있습니다.", "Disabled. You can turn it back on anytime.") else t("다시 켰습니다.", "Enabled again."), true) { Ops.enable(it, a.pkg, !a.enabled) } }
                        if (a.enabled && a.system) Ui.ask = Ask(t("${a.name} 을(를) 끌까요?", "Disable ${a.name}?"), t("시스템 앱을 끄면 그 앱에 기대는 기능이 멈출 수 있습니다. 문제가 생기면 여기에서 다시 켜세요.", "Features that rely on this system app may stop working. If something breaks, enable it again here."), t("끄기", "Disable"), true) { go() } else go() }
                    NowBtn(t("데이터 지우기", "Clear data"), enabled = !busy) { Ui.ask = Ask(t("${a.name} 의 데이터를 지울까요?", "Clear the data of ${a.name}?"), d.title + "\n\n" + t("로그인 · 설정 · 저장한 내용이 모두 지워지며 되돌릴 수 없습니다.", "Sign-ins, settings and saved content are deleted for good."), t("지우기", "Clear"), true) { act(t("데이터를 지웠습니다.", "Data cleared.")) { Ops.clear(it, a.pkg) } } }
                    NowBtn(t("제거", "Uninstall"), kind = Kind.DANGER, enabled = !busy) { Ui.ask = Ask(t("${a.name} 을(를) 제거할까요?", "Uninstall ${a.name}?"), d.title + "\n" + a.pkg + "\n\n" + (if (a.system) t("시스템 앱입니다. 이 사용자에게서만 제거되며, 공장 초기화하면 돌아옵니다. 다른 기능이 멈출 수 있습니다.", "This is a system app. It is removed for this user only and returns after a factory reset. Other features may stop working.") else t("앱과 데이터가 지워지며 되돌릴 수 없습니다.", "The app and its data are deleted for good.")), t("제거", "Uninstall"), true) { act(t("제거했습니다.", "Uninstalled."), true) { it.uninstall(a.pkg) } } }
                } else Sub(t("지금 쓰는 $APP 자신입니다.", "This is $APP itself."))
            }
        }
        NowSection(t("권한", "Permissions")) { Loaded(perms) { ps ->
            val run = ps.filter { it.runtime }; if (run.isEmpty()) Sub(t("켜고 끌 수 있는 권한이 없습니다.", "No permissions that can be switched."))
            run.forEach { p -> NowToggle(p.name.substringAfterLast('.'), null, p.granted, !busy) { on -> act(if (on) t("허용했습니다.", "Allowed.") else t("거뒀습니다.", "Revoked.")) { Ops.grant(it, a.pkg, p.name, on); Hub.ui { perms.again() } } } }
            val rest = ps.filter { !it.runtime }; if (rest.isNotEmpty()) { NowBtn(if (showPerms) t("설치 때 정해진 권한 접기", "Hide install-time permissions") else t("설치 때 정해진 권한 ${rest.size}개", "${rest.size} install-time permissions"), kind = Kind.QUIET) { showPerms = !showPerms }; if (showPerms) rest.forEach { Sub(it.name) } }
        } }
        NowSection(t("자세히", "Details")) {
            val f = DateFormat.getDateTimeInstance(DateFormat.MEDIUM, DateFormat.SHORT)
            Info(t("버전 코드", "Version code"), a.code.toString()); if (a.target > 0) Info(t("대상 · 최소 SDK", "Target / min SDK"), "${a.target} · ${a.min}"); if (a.updated > 0) Info(t("업데이트", "Updated"), f.format(Date(a.updated))); if (a.first > 0) Info(t("처음 설치", "First installed"), f.format(Date(a.first))); if (a.installer.isNotEmpty()) Info(t("설치한 곳", "Installed by"), a.installer); if (a.splits > 0) Info(t("나뉜 APK", "Split APKs"), a.splits.toString())
        }
    }
}
/** 이름 · 값 한 줄. SelectionContainer 는 weight 를 넘겨주지 않아서 Box 로 감쌈 (아니면 긴 값이 이름을 한 글자 폭으로 밀어냄) */
@Composable fun Info(k: String, v: String) = Row(Modifier.fillMaxWidth().padding(vertical = 3.dp), Arrangement.spacedBy(12.dp)) { Sub(k, Modifier.weight(.38f)); Box(Modifier.weight(.62f)) { androidx.compose.foundation.text.selection.SelectionContainer { Text(v, color = LocalLook.current.text, fontSize = 14.sp, lineHeight = 19.sp) } } }

@Composable
private fun InstallDialog(d: Dev, src: List<Ops.Src>, close: () -> Unit, done: () -> Unit) {
    val ctx = LocalContext.current.applicationContext; var grant by remember { mutableStateOf(false) }; var down by remember { mutableStateOf(false) }; var old by remember { mutableStateOf(false) }
    val apks = src.filter { it.name.endsWith(".apk", true) }; val packs = src - apks.toSet(); var together by remember { mutableStateOf(apks.size > 1) }
    AlertDialog(close, { NowBtn(t("설치", "Install"), kind = Kind.FILL) { close(); val o = InstallOptions(grantPermissions = grant, downgrade = down, bypassLowTargetSdk = old)
        val groups = packs.map { listOf(it) } + if (together && apks.size > 1) listOf(apks) else apks.map { listOf(it) }
        groups.forEach { g -> Jobs.add(t("${g[0].name} 설치", "Installing ${g[0].name}"), done) { j -> val tmp = File(ctx.cacheDir, "bundle-" + System.nanoTime()); try {
            val c = d.live(); val p = d.props; val b = Ops.bundle(g, tmp, d.abis, p["ro.sf.lcd_density"]?.toIntOrNull() ?: 420, listOf(p["persist.sys.locale"]?.ifEmpty { null } ?: p["ro.product.locale"] ?: "en", "ko")) { if (j.cancelled) throw Job.Stopped() }
            c.install(b.apks, o, { j.cancelled }) { s, n -> j.progress(s, n) }; b.obb.forEach { (f, to) -> c.obb(f, to, j) }; t("${d.title} 에 설치했습니다.", "Installed on ${d.title}.") } finally { tmp.deleteRecursively() } } } } },
        dismissButton = { NowBtn(t("취소", "Cancel"), kind = Kind.QUIET, onClick = close) }, title = { Text(t("${d.title} 에 설치", "Install on ${d.title}"), fontSize = 20.sp) }, containerColor = LocalLook.current.surface, text = {
            Column(Modifier.verticalScroll(rememberScrollState()), Arrangement.spacedBy(6.dp)) {
                src.forEach { Body(it.name + if (it.size > 0) "  ·  " + Parse.size(it.size) else "") }
                if (apks.size > 1) NowToggle(t("한 앱의 나뉜 APK 로 함께 설치", "Install together as one split app"), t("끄면 하나씩 따로 설치합니다", "Off installs them one by one"), together) { together = it }
                NowToggle(t("모든 권한 바로 허용", "Grant all permissions"), t("앱이 묻지 않고 카메라 · 위치 등을 쓸 수 있습니다", "The app can use camera, location and so on without asking"), grant) { grant = it }
                NowToggle(t("낮은 버전도 설치", "Allow older version"), t("되는 기기와 앱이 정해져 있습니다", "Only works for some devices and apps"), down) { down = it }
                if (d.sdk >= 34) NowToggle(t("오래된 앱도 설치", "Allow very old apps"), null, old) { old = it }
            }
        })
}
private fun com.namulabs.adb.AdbClient.obb(f: File, to: String, j: Job) { sh("mkdir -p " + shellQuote(to.substringBeforeLast('/'))); val n = f.length(); f.inputStream().use { push(it, to) { s -> j.progress(s, n) } } }
