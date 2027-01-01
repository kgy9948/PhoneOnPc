// 도구: 화면 보기 · 화면 찍기 · 셸 · 로그 · 성능 · 리모컨 · 기기 정보 · 다시 시작
package com.namulabs.phoneonpc

import android.graphics.BitmapFactory
import androidx.activity.compose.BackHandler
import androidx.compose.foundation.*
import androidx.compose.foundation.layout.*
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.outlined.*
import androidx.compose.material.icons.outlined.*
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.namulabs.adb.shell
import com.namulabs.adb.shellQuote
import com.namulabs.phoneonpc.core.Ops
import com.namulabs.phoneonpc.core.Parse
import com.namulabs.theme.*

private class Tool(val id: String, val icon: ImageVector, val name: String, val desc: String)

@Composable fun ToolsScreen() = NeedDev { d -> Tools(d) }
@Composable
private fun Tools(d: Dev) {
    val ctx = LocalContext.current; val l = LocalLook.current; var boot by remember { mutableStateOf(false) }
    val tools = listOfNotNull(
        Tool("mirror", Icons.AutoMirrored.Outlined.ScreenShare, t("화면 보기 · 조작", "View and control"), t("상대 화면을 보면서 손가락으로 다룹니다", "See the other screen and use it with your fingers")).takeIf { !d.self },
        Tool("shot", Icons.Outlined.Screenshot, t("화면 찍기", "Screenshot"), t("지금 화면을 이 휴대폰에 저장합니다", "Saves the current screen to this phone")),
        Tool("shell", Icons.Outlined.Terminal, t("셸", "Shell"), t("명령을 직접 실행합니다", "Run commands yourself")),
        Tool("log", Icons.AutoMirrored.Outlined.Article, t("로그", "Log"), t("logcat 을 거르고 저장합니다", "Filter and save logcat")),
        Tool("perf", Icons.Outlined.Speed, t("성능", "Performance"), t("CPU · 메모리 · 온도 · 앱 화면 속도", "CPU, memory, temperature and app frame rate")),
        Tool("remote", Icons.Outlined.SettingsRemote, t("리모컨", "Remote"), t("화면 없이 버튼과 글자만 보냅니다. TV 에 알맞습니다", "Buttons and text only. Handy for TVs")),
        Tool("info", Icons.Outlined.Info, t("기기 정보", "Device info"), t("사양 · 저장 공간 · 모든 속성", "Specs, storage and all properties")),
        Tool("reboot", Icons.Outlined.RestartAlt, t("다시 시작", "Restart"), t("일반 · 복구 모드 · 부트로더", "Normal, recovery or bootloader")),
    )
    fun go(x: Tool) { when (x.id) { "mirror" -> MirrorActivity.start(ctx, d); "reboot" -> boot = true; else -> Ui.tool = x.id } }
    NowListDetail(Ui.tool.isNotEmpty(), { Ui.tool = "" }, 340.dp, t("왼쪽에서 도구를 고르세요.", "Pick a tool on the left."), list = {
        NowPage(t("도구", "Tools"), null, actions = { DevPick() }) {
            Column(Modifier.padding(bottom = 8.dp), Arrangement.spacedBy(8.dp)) { tools.forEach { x -> val on = Ui.tool == x.id
                Row(Modifier.fillMaxWidth().clip(l.card).background(l.surface).marked(on).border(1.dp, if (l.dark && l.simple) l.surface else l.line, l.card).clickable { go(x) }.heightIn(min = 64.dp).padding(horizontal = 16.dp, vertical = 10.dp), Arrangement.spacedBy(16.dp), Alignment.CenterVertically) { Icon(x.icon, null, tint = l.accent); Column(Modifier.weight(1f)) { Body(x.name, bold = true); Sub(x.desc) } }
            } }
        }
    }) { val back: (() -> Unit)? = if (wide() == Wide.EXPANDED) null else { { Ui.tool = "" } }
        when (Ui.tool) { "shot" -> ShotTool(d, back); "shell" -> ShellTool(d, back); "log" -> LogTool(d, back); "perf" -> PerfTool(d, back); "remote" -> RemoteTool(d, back); "info" -> InfoTool(d, back) } }
    if (boot) RebootDialog(d) { boot = false }
}

@Composable
private fun RebootDialog(d: Dev, close: () -> Unit) {
    var how by remember { mutableStateOf("") }
    AlertDialog(close, { NowBtn(t("다시 시작", "Restart"), kind = Kind.DANGER) { close(); Hub.work { Ops.reboot(d.live(), how); Hub.ui { Hub.disconnect(d); d.wanted = true } } } }, dismissButton = { NowBtn(t("취소", "Cancel"), kind = Kind.QUIET, onClick = close) }, title = { Text(t("${d.title} 을(를) 다시 시작할까요?", "Restart ${d.title}?"), fontSize = 20.sp) }, containerColor = LocalLook.current.surface, text = {
        Column(Modifier.verticalScroll(rememberScrollState()), Arrangement.spacedBy(12.dp)) {
            NowChips(listOf("" to t("일반", "Normal"), "recovery" to t("복구 모드", "Recovery"), "bootloader" to t("부트로더", "Bootloader")), how) { how = it }
            Text(when (how) { "" -> t("저장하지 않은 작업이 사라집니다. 무선 디버깅은 다시 켤 때 꺼지므로 기기에서 다시 켜야 합니다.", "Unsaved work is lost. Wireless debugging turns off at restart, so turn it on again on the device."); "recovery" -> t("복구 모드에서는 기기의 버튼으로만 나올 수 있습니다. 메뉴를 잘못 고르면 데이터가 지워질 수 있습니다.", "You can leave recovery only with the device's buttons. A wrong menu choice there can erase its data."); else -> t("부트로더에서는 기기의 버튼으로만 나올 수 있습니다. 하려는 일을 정확히 알 때만 쓰세요.", "You can leave the bootloader only with the device's buttons. Use it only if you know exactly what you are doing.") }, lineHeight = 21.sp)
            if (d.self) Text(t("지금 쓰는 이 휴대폰이 꺼졌다 켜집니다.", "This is the phone you are holding."), color = LocalLook.current.danger)
        }
    })
}

@Composable
private fun ShotTool(d: Dev, back: (() -> Unit)?) {
    val ctx = LocalContext.current; val app = ctx.applicationContext; var png by remember { mutableStateOf<ByteArray?>(null) }; val img = remember(png) { png?.let { BitmapFactory.decodeByteArray(it, 0, it.size)?.asImageBitmap() } }; var busy by remember { mutableStateOf(false) }; var saved by remember { mutableStateOf<String?>(null) }
    fun take() { busy = true; saved = null; Hub.work { val r = runCatching { Ops.shot(d.live()) }; Hub.ui { busy = false; r.onSuccess { png = it }.onFailure { Ui.fail(it) } } } }
    LaunchedEffect(d) { if (!d.self) take() }
    val name = { "${APP}_" + java.text.SimpleDateFormat("yyyyMMdd_HHmmss", java.util.Locale.US).format(java.util.Date()) + ".png" }
    NowPage(t("화면 찍기", "Screenshot"), saved?.let { t("저장했습니다: ", "Saved: ") + it } ?: img?.let { "${it.width} × ${it.height}" }, back, dock = { NowDock {
        val p = png; NowBtn(t("공유", "Share"), enabled = p != null && !busy) { val f = Save.temp(app, name()); f.writeBytes(p!!); Save.share(app, f, "image/png") }
        NowBtn(t("저장", "Save"), enabled = p != null && !busy) { Hub.work { val w = Save.put(app, name(), true) { it.write(p!!) }; Hub.ui { saved = w } } }
        NowBtn(t("찍기", "Capture"), kind = Kind.FILL, enabled = !busy) { take() } } }) {
        if (busy) Box(Modifier.fillMaxWidth().padding(40.dp), Alignment.Center) { NowDots() } else if (img != null) Box(Modifier.fillMaxWidth(), Alignment.Center) { Image(img, t("찍은 화면", "Captured screen"), Modifier.heightIn(max = 620.dp).clip(LocalLook.current.card).border(1.dp, LocalLook.current.line, LocalLook.current.card), contentScale = ContentScale.Fit) }
        else NowEmpty(t("'찍기' 를 누르면 지금 화면을 가져옵니다.", "Press 'Capture' to fetch the current screen."))
    }
}

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun RemoteTool(d: Dev, back: (() -> Unit)?) {
    val l = LocalLook.current; var text by remember { mutableStateOf("") }
    fun key(k: Int) = Hub.work { Ops.key(d.live(), k) }
    @Composable fun K(i: ImageVector, n: String, k: Int, big: Boolean = false) = Box(Modifier.size(if (big) 72.dp else 60.dp).clip(l.card).background(if (big) l.accent else l.surface).border(1.dp, l.line, l.card).clickable(onClickLabel = n) { key(k) }, Alignment.Center) { Icon(i, n, tint = if (big) l.onAccent else l.text) }
    NowPage(t("리모컨", "Remote"), t("${d.title} 에 버튼과 글자를 보냅니다.", "Sends buttons and text to ${d.title}."), back) {
        NowSection(null) { Column(Modifier.fillMaxWidth(), Arrangement.spacedBy(10.dp), Alignment.CenterHorizontally) {
            K(Icons.Outlined.KeyboardArrowUp, t("위", "Up"), 19); Row(horizontalArrangement = Arrangement.spacedBy(10.dp), verticalAlignment = Alignment.CenterVertically) { K(Icons.AutoMirrored.Outlined.KeyboardArrowLeft, t("왼쪽", "Left"), 21); K(Icons.Outlined.RadioButtonChecked, t("확인", "OK"), 23, true); K(Icons.AutoMirrored.Outlined.KeyboardArrowRight, t("오른쪽", "Right"), 22) }; K(Icons.Outlined.KeyboardArrowDown, t("아래", "Down"), 20)
            Spacer(Modifier.height(6.dp)); FlowRow(horizontalArrangement = Arrangement.spacedBy(10.dp, Alignment.CenterHorizontally), verticalArrangement = Arrangement.spacedBy(10.dp)) { K(Icons.AutoMirrored.Outlined.ArrowBack, t("뒤로", "Back"), 4); K(Icons.Outlined.Home, t("홈", "Home"), 3); K(Icons.Outlined.ViewCarousel, t("최근 앱", "Recent apps"), 187); K(Icons.Outlined.Menu, t("메뉴", "Menu"), 82); K(Icons.Outlined.PowerSettingsNew, t("전원", "Power"), 26)
                K(Icons.AutoMirrored.Outlined.VolumeDown, t("소리 작게", "Volume down"), 25); K(Icons.AutoMirrored.Outlined.VolumeUp, t("소리 크게", "Volume up"), 24); K(Icons.AutoMirrored.Outlined.VolumeOff, t("음소거", "Mute"), 164); K(Icons.Outlined.PlayArrow, t("재생 · 멈춤", "Play / pause"), 85); K(Icons.Outlined.SkipNext, t("다음", "Next"), 87) }
        } }
        NowSection(t("글자 보내기", "Send text"), t("기기에서 입력 칸을 고른 뒤 보내세요. 영문 · 숫자 · 기호만 됩니다. 한글은 '화면 보기' 의 글자판으로 보내세요.", "Pick a text field on the device first. Latin letters, digits and symbols only; use the keyboard in 'View and control' for other scripts.")) {
            val ok = text.isNotEmpty() && text.all { it in ' '..'~' }
            Row(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalAlignment = Alignment.CenterVertically) { NowField(text, { text = it }, Modifier.weight(1f), singleLine = true, isError = text.isNotEmpty() && !ok); NowBtn(t("보내기", "Send"), kind = Kind.FILL, enabled = ok) { val s = text; text = ""; Hub.work { d.live().let { c -> val r = c.shell("input text " + shellQuote(s.replace("%", "\\%").replace(" ", "%s"))); if (!r.ok) throw java.io.IOException(r.all) } } } }
            NowBtn(t("Enter 누르기", "Press Enter")) { key(66) }
        }
    }
}

@Composable
private fun InfoTool(d: Dev, back: (() -> Unit)?) {
    var q by remember { mutableStateOf("") }; val load = rememberLoad(d) { d.io { c -> val o = c.shell("wm size; echo @@@; df -k /data; echo @@@; cat /proc/meminfo | head -n 3; echo @@@; cat /proc/uptime; echo @@@; wm density").out.split("@@@\n"); val p = Parse.getProp(c.shell("getprop").out); p to o } }
    NowPage(t("기기 정보", "Device info"), d.title, back, actions = { IconBtn(Icons.Outlined.Refresh, t("새로 고침", "Refresh")) { load.again() } }) { Loaded(load) { (p, o) ->
        fun g(i: Int): String { return o.getOrElse(i) { "" } }; fun v(k: String): String { return p[k] ?: "" }; val (w, h) = Parse.wmSize(g(0)); val (tot, used) = Parse.df(g(1)); val mem = Parse.memInfo(g(2))["MemTotal"] ?: 0
        Column {
            NowSection(t("요약", "Summary")) {
                Info(t("모델", "Model"), d.model); Info("Android", v("ro.build.version.release") + " (SDK " + v("ro.build.version.sdk") + ")"); Info(t("보안 패치", "Security patch"), v("ro.build.version.security_patch")); Info("CPU", listOf(v("ro.soc.manufacturer"), v("ro.soc.model").ifEmpty { v("ro.board.platform") }, v("ro.product.cpu.abi")).filter { it.isNotEmpty() }.joinToString(" · "))
                if (mem > 0) Info(t("메모리", "Memory"), Parse.size(mem)); if (tot > 0) Info(t("저장 공간", "Storage"), t("${Parse.size(tot)} 중 ${Parse.size(used)} 씀", "${Parse.size(used)} of ${Parse.size(tot)} used")); if (w > 0) Info(t("화면", "Screen"), "$w × $h · " + (Regex("\\d+").findAll(g(4)).lastOrNull()?.value ?: "") + " dpi")
                val b = d.battery; if (b.level >= 0) Info(t("배터리", "Battery"), "${b.level}% · ${b.temp}°C" + (if (b.volt > 0) " · %.2f V".format(java.util.Locale.US, b.volt) else "") + (if (b.charging) t(" · 충전 중", " · charging") else "")); (g(3).trim().substringBefore('.').toLongOrNull())?.let { s -> val dd = s / 86400; val hh = s / 3600 % 24; val mm = s / 60 % 60; Info(t("켜진 지", "Uptime"), (if (dd > 0) t("${dd}일 ", "${dd}d ") else "") + (if (dd + hh > 0) t("${hh}시간 ", "${hh}h ") else "") + t("${mm}분", "${mm}min")) }; Info(t("빌드", "Build"), v("ro.build.display.id"))
            }
            Spacer(Modifier.height(12.dp))
            NowSection(t("모든 속성", "All properties"), t("${p.size}개", "${p.size} entries")) { NowField(q, { q = it }, Modifier.fillMaxWidth(), singleLine = true, placeholder = { Text(t("찾기", "Search")) })
                val hit = p.entries.filter { q.isNotBlank() && (it.key.contains(q.trim(), true) || it.value.contains(q.trim(), true)) }; hit.take(80).forEach { Info(it.key, it.value) }; if (q.isNotBlank() && hit.isEmpty()) Sub(t("맞는 항목이 없습니다.", "Nothing matches.")); if (hit.size > 80) Sub(t("더 있습니다. 찾는 말을 더 넣어 주세요.", "There are more. Type more to narrow it down.")) }
        }
    } }
}
