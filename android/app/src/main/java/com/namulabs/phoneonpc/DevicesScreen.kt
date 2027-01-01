// 기기: 이 휴대폰 · 아는 기기 · 근처에서 찾은 기기 · 짝짓기(코드 · QR) · 주소로 연결 · 디버깅 켜는 방법
package com.namulabs.phoneonpc

import android.Manifest
import android.os.Build
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.*
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.outlined.*
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.namulabs.adb.AdbDiscovery
import com.namulabs.adb.AdbPairing
import com.namulabs.phoneonpc.core.Parse
import com.namulabs.theme.*
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext

/** 열려 있는 창: "" · pair · addr · self · help */
private var sheet by mutableStateOf("")
fun openSelfPair() { Ui.tab = Ui.DEVICES; sheet = "self" }
fun openPair() { Ui.tab = Ui.DEVICES; sheet = "pair" }

@OptIn(ExperimentalLayoutApi::class)
@Composable
fun DevicesScreen() {
    val on = Hub.devices.count { it.on }; val others = Hub.devices.filter { !it.self }; val ctx = LocalContext.current
    NowPage(t("기기", "Devices"), if (on == 0) t("아직 연결된 기기가 없습니다.", "No device is connected yet.") else t("기기 ${on}대와 연결되어 있습니다.", if (on == 1) "Connected to 1 device." else "Connected to $on devices."),
        actions = { IconBtn(Icons.Outlined.HelpOutline, t("디버깅 켜는 방법", "How to turn on debugging")) { sheet = "help" } },
        dock = { NowDock { NowBtn(t("주소로 연결", "By address")) { sheet = "addr" }; NowBtn(t("다른 기기 짝짓기", "Pair a device"), kind = Kind.FILL) { sheet = "pair" } } }) {
        val fresh = Hub.nearby.filter { it.type != AdbDiscovery.Type.PAIRING && Hub.known(it) == null }.distinctBy { it.host }
        NowSection(t("내 기기", "My devices"), if (others.isEmpty()) t("같은 Wi-Fi 에 있는 폰 · 태블릿 · TV 를 짝지으면 여기에 남고, 다음부터는 알아서 연결합니다.", "Pair a phone, tablet or TV on the same Wi-Fi. It stays here and connects by itself next time.") else null) { others.forEach { DevCard(it) } }
        if (fresh.isNotEmpty()) NowSection(t("근처에서 찾음", "Found nearby"), t("디버깅이 켜진 기기입니다. 연결하기 전에 내 기기가 맞는지 확인하세요.", "These have debugging turned on. Check that it is your own device before connecting.")) {
            fresh.forEach { s -> NowBox(pad = 12.dp) { Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(10.dp)) { Column(Modifier.weight(1f)) { Body(s.serial, bold = true, max = 1); Sub("${s.host}:${s.port}") }; NowBtn(t("연결", "Connect")) { askConnect(s.host, s.port, s.serial, if (s.type == AdbDiscovery.Type.CONNECT) true else null) } } } }
        }
        NowSection(t("이 휴대폰", "This phone"), t("이 폰의 앱 정리 · 셸 · 로그 보기를 PC 없이 합니다. 화면 보기만 다른 기기에서 쓰세요.", "Manage this phone's apps, shell and logs without a PC.")) {
            val d = Hub.self
            if (Build.VERSION.SDK_INT < 30) Sub(t("Android 11 부터는 이 폰의 무선 디버깅으로 스스로 연결할 수 있습니다. 이 폰(Android ${Build.VERSION.RELEASE})에서는 PC 에서 'adb tcpip 5555' 를 한 번 실행한 뒤에만 됩니다.", "From Android 11 a phone can connect to itself through wireless debugging. On this phone (Android ${Build.VERSION.RELEASE}) it only works after running 'adb tcpip 5555' once from a PC."))
            DevCard(d) { if (Hub.me.paired || Build.VERSION.SDK_INT < 30) Hub.connect(d) { e -> if (e != null) Ui.fail(e) } else sheet = "self" }
        }
        if (Prefs.labUsb) NowSection(t("USB 케이블 (실험실)", "USB cable (Labs)")) {
            var l by remember { mutableStateOf(Hub.usbDevices()) }; LaunchedEffect(Unit) { while (true) { l = Hub.usbDevices(); kotlinx.coroutines.delay(2000) } }
            if (l.isEmpty()) Sub(t("USB 디버깅이 켜진 폰을 OTG 케이블로 꽂으면 나타납니다.", "Plug in a phone that has USB debugging on with an OTG cable."))
            l.filter { u -> Hub.devices.none { it.usb?.deviceName == u.deviceName } }.forEach { u -> Row(verticalAlignment = Alignment.CenterVertically) { Body(u.productName ?: "USB", Modifier.weight(1f)); NowBtn(t("연결", "Connect")) { Hub.connectUsb(u) } } }
        }
    }
    when (sheet) { "pair" -> PairDialog { sheet = "" }; "addr" -> AddressDialog { sheet = "" }; "self" -> SelfDialog { sheet = "" }; "help" -> HelpDialog { sheet = "" } }
}
private fun askConnect(host: String, port: Int, name: String, tls: Boolean?) { Ui.ask = Ask(t("이 기기에 연결할까요?", "Connect to this device?"), "$name\n$host:$port\n\n" + t("연결하면 이 휴대폰에서 그 기기의 화면 · 파일 · 앱을 다룰 수 있습니다. 내 기기에만 연결하세요.", "This phone will be able to control its screen, files and apps. Connect only to your own devices.") + (if (tls == true) "" else "\n\n" + t("이 기기는 암호화되지 않는 옛 방식(adb tcpip)입니다. 집처럼 믿을 수 있는 Wi-Fi 에서만 쓰세요.", "This device uses the old way (adb tcpip) without encryption. Use it only on a Wi-Fi you trust, such as at home.")), t("연결", "Connect")) { join(host, port, name, tls) } }
private fun join(host: String, port: Int, tag: String = "", tls: Boolean? = null) { val d = Hub.add(host, port, tag, tag, tls); d.wanted = true; Hub.connect(d) { e -> if (e != null) { if ((e as? com.namulabs.adb.AdbException)?.kind == com.namulabs.adb.AdbException.Kind.NOT_AUTHORIZED && e.message?.contains("pair first") == true) sheet = "pair"; Ui.fail(e) } } }

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun DevCard(d: Dev, connect: () -> Unit = { Hub.connect(d) { e -> if (e != null) Ui.fail(e) } }) {
    val l = LocalLook.current; val ctx = LocalContext.current; var menu by remember { mutableStateOf(false) }; var rename by remember { mutableStateOf(false) }; var forget by remember { mutableStateOf(false) }
    NowBox(Modifier.then(if (Hub.cur === d && d.on && Hub.devices.count { it.on } > 1) Modifier.border(1.5.dp, l.accent, l.card) else Modifier), if (d.on) { { Hub.pick(d) } } else null, 14.dp) {
        Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(12.dp)) {
            Icon(if (d.self) Icons.Outlined.Smartphone else if (d.usb != null) Icons.Outlined.Usb else Icons.Outlined.PhoneAndroid, null, tint = if (d.on) l.accent else l.sub)
            Column(Modifier.weight(1f), Arrangement.spacedBy(1.dp)) {
                Body(d.title, bold = true, max = 2)
                Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(6.dp)) { Dot(stateColor(d)); Sub(stateText(d) + (if (d.on && d.battery.level >= 0) " · " + t("배터리 ", "Battery ") + d.battery.level + "%" + (if (d.battery.charging) " ⚡" else "") else ""), max = 2) }
                val more = listOfNotNull(d.model.takeIf { it.isNotEmpty() && it != d.title }, d.release.takeIf { it.isNotEmpty() }?.let { "Android $it" }, d.address.takeIf { it.isNotEmpty() && it != d.title }).joinToString(" · "); if (more.isNotEmpty()) Sub(more, max = 2)
            }
            Box {
                IconBtn(Icons.Outlined.MoreVert, t("더 보기", "More")) { menu = true }
                DropdownMenu(menu, { menu = false }, containerColor = l.surface) {
                    @Composable fun it(s: String, f: () -> Unit) = DropdownMenuItem({ Text(s) }, { menu = false; f() })
                    if (d.usb == null) it(t("이름 바꾸기", "Rename")) { rename = true }
                    if (d.on) it(t("연결 끊기", "Disconnect")) { Hub.disconnect(d) }
                    if (d.self && Build.VERSION.SDK_INT >= 30) it(t("다시 짝짓기", "Pair again")) { sheet = "self" }
                    if (!d.self && d.usb == null) it(t("목록에서 지우기", "Remove from the list")) { forget = true }
                }
            }
        }
        if (d.error != null && d.state == St.OFF) Text(d.error!!, color = l.danger, fontSize = 13.sp, lineHeight = 18.sp)
        FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(6.dp)) {
            if (d.on) {
                if (!d.self) NowBtn(t("화면 보기 · 조작", "View and control"), icon = Icons.Outlined.ScreenShare) { Hub.pick(d); MirrorActivity.start(ctx, d) }
                NowBtn(t("앱", "Apps")) { Hub.pick(d); Ui.tab = Ui.APPS }; NowBtn(t("파일", "Files")) { Hub.pick(d); Ui.tab = Ui.FILES }; NowBtn(t("도구", "Tools")) { Hub.pick(d); Ui.tool = ""; Ui.tab = Ui.TOOLS }
            } else if (d.state == St.OFF) { NowBtn(if (d.self && !Hub.me.paired && Build.VERSION.SDK_INT >= 30) t("연결 준비", "Set up") else t("연결", "Connect"), onClick = connect) } else NowDots(Modifier.padding(vertical = 12.dp))
        }
    }
    if (rename) InputDialog(t("기기 이름", "Device name"), d.title, t("저장", "Save"), close = { rename = false }) { Hub.rename(d, it) }
    if (forget) AlertDialog({ forget = false }, { NowBtn(t("지우기", "Remove"), kind = Kind.DANGER) { forget = false; Hub.forget(d) } }, dismissButton = { NowBtn(t("취소", "Cancel"), kind = Kind.QUIET) { forget = false } }, text = { Text(t("${d.title} 을(를) 목록에서 지웁니다. 짝짓기까지 없애려면 그 기기의 무선 디버깅 화면에서 이 휴대폰을 지우세요.", "Removes ${d.title} from the list. To undo the pairing as well, forget this phone on that device's Wireless debugging page.")) }, containerColor = l.surface)
}

@Composable
private fun PairDialog(close: () -> Unit) {
    val l = LocalLook.current; var mode by remember { mutableIntStateOf(0) }; var addr by remember { mutableStateOf("") }; var touched by remember { mutableStateOf(false) }; var code by remember { mutableStateOf("") }; var busy by remember { mutableStateOf(false) }; var bad by remember { mutableStateOf<String?>(null) }
    val wins = Hub.nearby.filter { it.type == AdbDiscovery.Type.PAIRING && !it.name.startsWith("phoneonpc-") }
    LaunchedEffect(wins) { if (!touched) addr = wins.firstOrNull()?.let { "${it.host}:${it.port}" } ?: "" }
    fun go(f: () -> Unit) { busy = true; bad = null; Hub.work { val e = runCatching(f).exceptionOrNull(); Hub.ui { busy = false; if (e == null) close() else { Log.add("pair: ${e.message}"); bad = Explain.error(e) } } } }
    val where = Parse.address(addr, 0)?.takeIf { it.second > 0 }; val ready = !busy && code.length == 6 && where != null && AdbPairing.supported; val pair = { val (h, p) = where!!; go { Hub.pairAndConnect(h, p, code) } }
    AlertDialog({ if (!busy) close() }, {
        if (mode == 0) NowBtn(t("짝짓고 연결", "Pair and connect"), kind = Kind.FILL, enabled = ready, onClick = pair)
    }, dismissButton = { NowBtn(t("닫기", "Close"), kind = Kind.QUIET, onClick = close) }, title = { Text(t("다른 기기 짝짓기", "Pair a device"), fontSize = 20.sp) }, containerColor = l.surface, text = {
        Column(Modifier.verticalScroll(rememberScrollState()), Arrangement.spacedBy(12.dp)) {
            NowSegments(listOf(t("6자리 코드", "6-digit code"), t("QR 코드", "QR code")), mode) { if (!busy) { mode = it; bad = null } }
            if (!AdbPairing.supported) Text(t("이 휴대폰에서는 짝짓기를 할 수 없습니다. '주소로 연결' 을 쓰세요.", "This phone can't pair. Use 'By address' instead."), color = l.danger)
            if (mode == 0) {
                Sub(t("상대 기기에서 개발자 옵션 › 무선 디버깅 › '페어링 코드로 기기 페어링' 을 열어 두세요.", "On the other device open Developer options › Wireless debugging › 'Pair device with pairing code' and keep it open."))
                if (wins.size > 1) NowChips(wins.map { "${it.host}:${it.port}" to it.serial }, addr) { addr = it; touched = true }
                else if (wins.size == 1) Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(8.dp)) { Icon(Icons.Outlined.CheckCircle, null, tint = l.good); Body(t("짝짓기 창을 찾았습니다: ", "Found the pairing window: ") + wins[0].serial) }
                else Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(10.dp)) { NowDots(); Sub(t("짝짓기 창을 찾는 중… 안 나오면 아래에 주소를 직접 넣으세요.", "Looking for the pairing window… If it doesn't appear, type its address below.")) }
                NowField(code, { v -> code = v.filter(Char::isDigit).take(6) }, Modifier.fillMaxWidth(), label = { Text(t("6자리 코드", "6-digit code")) }, singleLine = true, keyboardOptions = DONE.copy(keyboardType = KeyboardType.Number), keyboardActions = doneKey(ready, pair), enabled = !busy)
                NowField(addr, { addr = it.trim(); touched = true }, Modifier.fillMaxWidth(), label = { Text(t("짝짓기 창의 IP 주소:포트", "IP address:port of that window")) }, singleLine = true, isError = addr.isNotEmpty() && where == null, keyboardOptions = DONE, keyboardActions = doneKey(ready, pair), enabled = !busy)
            } else QrPair(l, { busy = it }) { e -> if (e == null) close() else { Log.add("qr: ${e.message}"); bad = Explain.error(e) } }
            if (busy) Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(10.dp)) { NowDots(); Sub(t("짝짓고 연결하는 중입니다…", "Pairing and connecting…")) }
            bad?.let { Text(it, color = l.danger, fontSize = 14.sp, lineHeight = 20.sp) }
        }
    })
}
/** QR: 상대 폰이 읽으면 우리가 정한 이름으로 짝짓기 창을 알리므로, 그 이름을 기다렸다가 QR 안의 비밀번호로 짝지음 */
@Composable
private fun QrPair(l: Look, busy: (Boolean) -> Unit, done: (Throwable?) -> Unit) {
    val rnd = remember { val r = java.security.SecureRandom(); val abc = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnpqrstuvwxyz23456789"; fun s(n: Int): String { return String(CharArray(n) { abc[r.nextInt(abc.length)] }) }; ("phoneonpc-" + s(8)) to s(12) }
    val m = remember { NowQr.make("WIFI:T:ADB;S:${rnd.first};P:${rnd.second};;") }; val alt = t("짝짓기 QR 코드", "Pairing QR code")
    Sub(t("상대 기기에서 개발자 옵션 › 무선 디버깅 › 'QR 코드로 기기 페어링' 을 눌러 이 QR 을 비추세요.", "On the other device open Developer options › Wireless debugging › 'Pair device with QR code' and point it at this code."))
    if (m != null) Box(Modifier.fillMaxWidth(), Alignment.Center) { Canvas(Modifier.size(232.dp).semantics { contentDescription = alt }) { drawRect(Color.White); val n = m.size + 8; val k = size.width / n; for (y in m.indices) for (x in m.indices) if (m[y][x]) drawRect(Color.Black, Offset((x + 4) * k, (y + 4) * k), Size(k + .5f, k + .5f)) } }
    val hit = Hub.nearby.find { it.type == AdbDiscovery.Type.PAIRING && it.name == rnd.first }; var tried by remember { mutableStateOf(false) }
    if (hit == null) Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(10.dp)) { NowDots(); Sub(t("기기가 읽기를 기다리는 중…", "Waiting for the device to scan…")) }
    LaunchedEffect(hit) { if (hit != null && !tried) { tried = true; busy(true); val e = withContext(Dispatchers.IO) { runCatching { Hub.pairAndConnect(hit.host, hit.port, rnd.second) }.exceptionOrNull() }; busy(false); done(e) } }
}

@Composable
private fun AddressDialog(close: () -> Unit) {
    var v by remember { mutableStateOf("") }; val a = Parse.address(v); val go = { close(); join(a!!.first, a.second) }
    AlertDialog(close, { NowBtn(t("연결", "Connect"), kind = Kind.FILL, enabled = a != null, onClick = go) }, dismissButton = { NowBtn(t("취소", "Cancel"), kind = Kind.QUIET, onClick = close) }, title = { Text(t("주소로 연결", "Connect by address"), fontSize = 20.sp) }, containerColor = LocalLook.current.surface, text = {
        Column(Modifier.verticalScroll(rememberScrollState()), Arrangement.spacedBy(10.dp)) {
            Sub(t("무선 디버깅 화면의 'IP 주소 및 포트' 를 넣으세요. 'adb tcpip' 로 열어 둔 기기나 TV 는 IP 만 넣으면 됩니다 (포트 5555).", "Enter the 'IP address & port' shown on the Wireless debugging page. For TVs and devices opened with 'adb tcpip' the IP alone is enough (port 5555)."))
            NowField(v, { v = it }, Modifier.fillMaxWidth(), label = { Text(t("IP 주소:포트", "IP address:port")) }, placeholder = { Text("192.168.0.10:37123") }, singleLine = true, isError = v.isNotBlank() && a == null, keyboardOptions = DONE.copy(keyboardType = KeyboardType.Uri), keyboardActions = doneKey(a != null, go))
            if (a != null) Body(t("연결할 곳: ", "Will connect to: ") + (if (':' in a.first) "[${a.first}]" else a.first) + ":" + a.second)
        }
    })
}

@Composable
fun SelfDialog(close: () -> Unit) {
    val ctx = LocalContext.current; var code by remember { mutableStateOf("") }; var busy by remember { mutableStateOf(false) }; var bad by remember { mutableStateOf<String?>(null) }
    val go = { SelfPair.ask(ctx); if (!SelfPair.open(ctx)) Ui.say = t("설정을 열지 못했습니다. 설정 › 개발자 옵션 › 무선 디버깅으로 직접 가 주세요.", "Couldn't open Settings. Go to Settings › Developer options › Wireless debugging yourself.") }
    val perm = rememberLauncherForActivityResult(ActivityResultContracts.RequestPermission()) { ok -> if (ok) go() else bad = t("알림이 꺼져 있으면 코드를 넣을 수 없습니다. 화면을 나눠 이 창과 설정을 함께 띄우고 아래에 코드를 넣어도 됩니다.", "Without notifications there's no place to enter the code. You can also use split screen: keep Settings open next to this window and type the code below.") }
    LaunchedEffect(Hub.self.state) { if (Hub.self.on) close() }
    AlertDialog(close, { NowBtn(t("설정 열기", "Open Settings"), kind = Kind.FILL) { if (Build.VERSION.SDK_INT >= 33 && !SelfPair.canNotify(ctx)) perm.launch(Manifest.permission.POST_NOTIFICATIONS) else go() } }, dismissButton = { NowBtn(t("닫기", "Close"), kind = Kind.QUIET, onClick = close) }, title = { Text(t("이 휴대폰과 연결", "Connect to this phone"), fontSize = 20.sp) }, containerColor = LocalLook.current.surface, text = {
        Column(Modifier.verticalScroll(rememberScrollState()), Arrangement.spacedBy(8.dp)) {
            val dev = Hub.me.developerOptions
            if (!dev) Body(t("먼저 개발자 옵션을 켜세요: 설정 › 휴대전화 정보에서 '빌드 번호' 를 7번 누르기.", "First turn on Developer options: Settings › About phone, tap 'Build number' 7 times."), bold = true)
            listOf(t("'설정 열기' 를 누르고 '무선 디버깅' 을 켭니다 (Wi-Fi 필요).", "Press 'Open Settings' and turn on 'Wireless debugging' (needs Wi-Fi)."), t("그 안의 '페어링 코드로 기기 페어링' 을 엽니다.", "Inside it, open 'Pair device with pairing code'."), t("화면 위에서 알림을 내려 $APP 알림의 '코드 넣기' 에 6자리를 넣습니다.", "Pull down the notifications and type the 6 digits into 'Enter code' on $APP's notification.")).forEachIndexed { i, s -> Body("${i + 1}. $s") }
            Sub(t("한 번만 하면 됩니다. 화면을 나눠 쓰고 있으면 아래에 바로 넣어도 됩니다.", "You only do this once. In split screen you can type the code right here."))
            Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                NowField(code, { v -> code = v.filter(Char::isDigit).take(6) }, Modifier.weight(1f), label = { Text(t("6자리 코드", "6-digit code")) }, singleLine = true, keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Number), enabled = !busy)
                if (busy) NowDots() else NowBtn(t("짝짓기", "Pair"), enabled = code.length == 6) { busy = true; bad = null; Hub.work { val e = runCatching { Hub.pairSelf(code) }.exceptionOrNull(); Hub.ui { busy = false; if (e == null) { SelfPair.clear(ctx); close() } else { Log.add("self: ${e.message}"); bad = Explain.error(e) } } } }
            }
            bad?.let { Text(it, color = LocalLook.current.danger, fontSize = 14.sp, lineHeight = 20.sp) }
        }
    })
}

@Composable
fun HelpDialog(close: () -> Unit) {
    val all = remember { Explain.makers() }; var k by remember { mutableStateOf(all.find { Build.MANUFACTURER.contains(it.key, true) }?.key ?: "samsung") }; val m = all.first { it.key == k }
    AlertDialog(close, { NowBtn(t("닫기", "Close"), kind = Kind.QUIET, onClick = close) }, title = { Text(t("디버깅 켜는 방법", "How to turn on debugging"), fontSize = 20.sp) }, containerColor = LocalLook.current.surface, text = {
        Column(Modifier.verticalScroll(rememberScrollState()), Arrangement.spacedBy(12.dp)) {
            Sub(t("조작할 기기에서 한 번만 합니다. 어느 회사 기기인가요?", "Do this once on the device you want to control. Who made it?")); NowChips(all.map { it.key to it.name }, k) { k = it }
            m.steps.forEachIndexed { i, s -> Body("${i + 1}. $s") }; m.note?.let { Sub(it) }
            Sub(t("무선 디버깅은 Android 11 부터 있습니다. 다 쓴 뒤에는 디버깅을 꺼 두는 편이 안전합니다.", "Wireless debugging exists from Android 11. It is safer to turn debugging off when you are done."))
        }
    })
}
