// 계속 흐르는 도구: 셸 · 로그 · 성능
package com.namulabs.phoneonpc

import androidx.compose.foundation.*
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.lazy.rememberLazyListState
import androidx.compose.foundation.text.KeyboardActions
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.text.selection.SelectionContainer
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.outlined.Send
import androidx.compose.material.icons.outlined.*
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.Path
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.input.ImeAction
import androidx.compose.ui.text.input.KeyboardCapitalization
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.namulabs.adb.*
import com.namulabs.phoneonpc.core.*
import com.namulabs.theme.*
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.delay
import kotlinx.coroutines.isActive
import kotlinx.coroutines.withContext

/* ───────── 셸 ───────── */

/** 기기마다 하나. 명령마다 새 셸을 열고 폴더만 이어 감 (문법이 틀려도 전체가 죽지 않게). 실행 중에는 보낸 글이 그 명령의 입력이 됨 */
class Shell(private val d: Dev) {
    class Line(val text: String, val kind: Int)   // 0 출력 · 1 명령 · 2 오류 · 3 알림
    val lines = mutableStateListOf<Line>(); var cwd by mutableStateOf("/sdcard"); var running by mutableStateOf(false); val history = ArrayList<String>()
    @Volatile private var s: ShellSession? = null
    private fun put(t: String, k: Int) { if (t.isEmpty()) return; val add = t.split('\n').map { Line(it, k) }; lines += add; if (lines.size > 4000) lines.removeRange(0, lines.size - 3000) }
    fun send(cmd: String) {
        if (running) { val x = s; put(cmd, 1); Hub.work { x?.stdin?.write((cmd + "\n").toByteArray()) }; return }
        if (cmd.isBlank()) return; if (cmd.trim() == "clear") { lines.clear(); return }
        history.remove(cmd); history += cmd; put("$cwd $ $cmd", 1); running = true; val mark = "\u0001" + java.lang.Long.toHexString(System.nanoTime())
        Hub.work {
            var code = 0; val buf = StringBuilder(); var tail = ""
            fun flush(end: Boolean) { val t: String; synchronized(buf) { val k = if (end) buf.length else buf.lastIndexOf("\n"); if (k <= 0 && !end) return; t = buf.substring(0, k); buf.delete(0, minOf(buf.length, k + 1)) }; var o = Parse.plain(t); val k = o.indexOf(mark); if (k >= 0) { tail = o.substring(k + mark.length); o = o.substring(0, k).removeSuffix("\n") }; if (o.isNotEmpty()) Hub.ui { put(o, 0) } }
            val err = runCatching {
                val x = d.live().shellSession("cd ${shellQuote(cwd)} 2>/dev/null; $cmd\n__c=$?; printf '\\n$mark%s' \"\$PWD\"; exit \$__c", pty = false); s = x; x.timeoutMs = 3_600_000
                var last = System.currentTimeMillis(); val dec = Utf8(); val dec2 = Utf8()
                code = x.use { it.collect({ b, n -> synchronized(buf) { buf.append(dec.add(b, n)) }; val now = System.currentTimeMillis(); if (now - last > 80) { last = now; flush(false) } }, { b, n -> val e = Parse.plain(dec2.add(b, n)).trimEnd('\n'); if (e.isNotEmpty()) Hub.ui { put(e, 2) } }) }
            }.exceptionOrNull()
            val stopped = s == null; s = null; flush(true)
            Hub.ui { running = false; if (tail.startsWith("/")) cwd = tail.trim(); if (stopped) put(t("멈췄습니다", "Stopped"), 3) else if (err != null) put(Explain.error(err), 2) else if (code != 0) put(t("종료 코드 $code", "Exit code $code"), 3) }
        }
    }
    fun stop() { val x = s; s = null; Hub.work { x?.close() } }
    companion object { private val all = HashMap<String, Shell>(); fun of(d: Dev) = all.getOrPut(d.id) { Shell(d) } }
}
/** 조각난 UTF-8 잇기 */
class Utf8 { private var rest = ByteArray(0)
    fun add(b: ByteArray, n: Int): String { val a = rest + b.copyOf(n); var e = a.size; var i = a.size - 1; var back = 0; while (i >= 0 && back < 4) { val c = a[i].toInt() and 0xff; if (c < 0x80) break; if (c >= 0xC0) { val need = if (c >= 0xF0) 4 else if (c >= 0xE0) 3 else 2; if (a.size - i < need) e = i; break }; i--; back++ }; rest = a.copyOfRange(e, a.size); return String(a, 0, e) } }

@Composable
fun ShellTool(d: Dev, back: (() -> Unit)?) {
    val l = LocalLook.current; val sh = remember(d) { Shell.of(d) }; var cmd by remember { mutableStateOf("") }; var at by remember { mutableIntStateOf(-1) }; val list = rememberLazyListState(); val ctx = LocalContext.current
    LaunchedEffect(sh.lines.size) { if (sh.lines.isNotEmpty()) list.scrollToItem(sh.lines.size - 1) }
    fun run() { sh.send(cmd); cmd = ""; at = -1 }
    NowPage(t("셸", "Shell"), sh.cwd, back, actions = {
        IconBtn(Icons.Outlined.StarBorder, t("자주 쓰는 명령에 넣기", "Save this command"), cmd.isNotBlank()) { if (cmd !in Prefs.saved) Prefs.saveCmds(Prefs.saved + cmd.trim()) }
        IconBtn(Icons.Outlined.Share, t("내용 공유", "Share output"), sh.lines.isNotEmpty()) { val f = Save.temp(ctx, "shell.txt"); f.writeText(sh.lines.joinToString("\n") { it.text }); Save.share(ctx, f, "text/plain") }
        IconBtn(Icons.Outlined.DeleteSweep, t("화면 비우기", "Clear"), sh.lines.isNotEmpty()) { sh.lines.clear() } }, full = true) {
        Column(Modifier.nowColumn(1100.dp).weight(1f).padding(horizontal = 12.dp), Arrangement.spacedBy(8.dp)) {
            Row(Modifier.horizontalScroll(rememberScrollState()), Arrangement.spacedBy(8.dp)) { Prefs.saved.forEach { s -> Saved(s, { cmd = s }) { Prefs.saveCmds(Prefs.saved - s) } } }
            Box(Modifier.weight(1f).fillMaxWidth().background(l.surface, l.card).border(1.dp, l.line, l.card)) {
                if (sh.lines.isEmpty()) Sub(t("명령을 넣고 보내세요. 위의 단추는 자주 쓰는 명령이며, 길게 누르면 지웁니다.", "Type a command and send it. The buttons above are saved commands; press and hold to remove one."), Modifier.padding(16.dp))
                else SelectionContainer { LazyColumn(Modifier.fillMaxSize(), list, PaddingValues(12.dp)) { items(sh.lines.size) { i -> val x = sh.lines[i]; Mono(x.text, color = when (x.kind) { 1 -> l.accent; 2 -> l.danger; 3 -> l.sub; else -> l.text }) } } }
            }
            Row(Modifier.padding(bottom = 10.dp), Arrangement.spacedBy(4.dp), Alignment.CenterVertically) {
                IconBtn(Icons.Outlined.History, t("이전 명령", "Previous command"), sh.history.isNotEmpty()) { at = if (at <= 0) sh.history.size - 1 else at - 1; cmd = sh.history[at] }
                NowField(cmd, { cmd = it }, Modifier.weight(1f), singleLine = true, textStyle = LocalTextStyle.current.copy(fontFamily = FontFamily.Monospace, fontSize = 15.sp), placeholder = { Text(if (sh.running) t("실행 중인 명령에 입력", "Input for the running command") else t("명령", "Command")) }, keyboardOptions = KeyboardOptions(KeyboardCapitalization.None, false, KeyboardType.Ascii, ImeAction.Send), keyboardActions = KeyboardActions(onSend = { run() }))
                if (sh.running) IconBtn(Icons.Outlined.StopCircle, t("멈추기", "Stop"), tint = l.danger) { sh.stop() }
                IconBtn(Icons.AutoMirrored.Outlined.Send, t("보내기", "Send"), cmd.isNotBlank() || sh.running, l.accent) { run() }
            }
        }
    }
}
@OptIn(ExperimentalFoundationApi::class)
@Composable private fun Saved(s: String, use: () -> Unit, remove: () -> Unit) { val l = LocalLook.current; Box(Modifier.border(1.dp, l.ctl.copy(alpha = .55f), l.btn).combinedClickable(onLongClickLabel = t("지우기", "Remove"), onLongClick = { Ui.ask = Ask(t("이 명령을 지울까요?", "Remove this command?"), s, t("지우기", "Remove"), false, remove) }, onClick = use).heightIn(min = 44.dp).padding(horizontal = 12.dp), Alignment.Center) { Mono(if (s.length > 34) s.take(33) + "…" else s, max = 1) } }

/* ───────── 로그 ───────── */

private class LogHold { val all = ArrayDeque<LogLine>(); var shown by mutableStateOf<List<LogLine>>(emptyList()); var paused by mutableStateOf(false); var error by mutableStateOf<String?>(null) }
@Composable
fun LogTool(d: Dev, back: (() -> Unit)?) {
    val l = LocalLook.current; val ctx = LocalContext.current; val h = remember(d) { LogHold() }; var level by remember { mutableStateOf("V") }; var q by remember { mutableStateOf("") }; var turn by remember { mutableIntStateOf(0) }; val list = rememberLazyListState(); val order = "VDIWEF"
    fun fits(x: LogLine) = order.indexOf(x.level) >= order.indexOf(level[0]) && (q.isBlank() || x.tag.contains(q.trim(), true) || x.text.contains(q.trim(), true) || x.pid.toString() == q.trim())
    LaunchedEffect(d, turn) { h.error = null; withContext(Dispatchers.IO) { val e = runCatching { d.live().shellSession("logcat -v threadtime -T 500", pty = false).use { s -> s.timeoutMs = 3_600_000
        val watch = Thread { try { while (isActive) Thread.sleep(300); s.close() } catch (_: InterruptedException) { } }.apply { isDaemon = true; start() }   // 화면을 떠나면 닫음
        try { s.stdout.bufferedReader().forEachLine { x -> Parse.log(x)?.let { y -> synchronized(h.all) { h.all += y; if (h.all.size > 20_000) h.all.removeFirst() } } } } finally { watch.interrupt() } } }.exceptionOrNull(); if (isActive) h.error = if (e != null) Explain.error(e) else t("로그가 끝났습니다.", "The log ended.") } }
    LaunchedEffect(h, level, q, h.paused) { while (!h.paused) { val s = withContext(Dispatchers.Default) { synchronized(h.all) { h.all.toList() }.asReversed().asSequence().filter(::fits).take(2000).toList().asReversed() }; val end = !list.canScrollForward; if (s.size != h.shown.size || s.lastOrNull() !== h.shown.lastOrNull()) { h.shown = s; if (end && s.isNotEmpty()) { withFrameNanos { }; list.scrollToItem(s.size - 1) } }; delay(400) } }
    NowPage(t("로그", "Log"), if (h.paused) t("멈춰 두었습니다. 기록은 계속 쌓입니다.", "Paused. New lines are still collected.") else t("${h.shown.size}줄", "${h.shown.size} lines"), back, actions = {
        IconBtn(if (h.paused) Icons.Outlined.PlayArrow else Icons.Outlined.Pause, if (h.paused) t("이어 보기", "Resume") else t("멈춰 보기", "Pause")) { h.paused = !h.paused }
        IconBtn(Icons.Outlined.DeleteSweep, t("화면 비우기", "Clear")) { synchronized(h.all) { h.all.clear() }; h.shown = emptyList() }
        IconBtn(Icons.Outlined.Save, t("저장", "Save"), h.shown.isNotEmpty()) { val s = synchronized(h.all) { h.all.filter(::fits) }; val app = ctx.applicationContext; Hub.work { val w = Save.put(app, "logcat_" + java.text.SimpleDateFormat("yyyyMMdd_HHmmss", java.util.Locale.US).format(java.util.Date()) + ".txt") { o -> s.forEach { o.write((it.raw + "\n").toByteArray()) } }; Hub.ui { Ui.say = t("저장했습니다: ", "Saved: ") + w + "\n\n" + t("로그에는 앱 이름과 개인 정보가 들어 있을 수 있습니다. 보내기 전에 살펴보세요.", "Logs can contain app names and personal details. Look through them before sharing.") } } } }, full = true) {
        Column(Modifier.nowColumn(1300.dp).weight(1f).padding(horizontal = 12.dp), Arrangement.spacedBy(8.dp)) {
            NowField(q, { q = it }, Modifier.fillMaxWidth(), singleLine = true, placeholder = { Text(t("태그 · 내용 · PID 로 거르기", "Filter by tag, text or PID")) }, leadingIcon = { Icon(Icons.Outlined.FilterList, null) })
            Row(Modifier.horizontalScroll(rememberScrollState())) { NowChips(listOf("V" to t("모두", "All"), "D" to t("디버그", "Debug"), "I" to t("정보", "Info"), "W" to t("경고", "Warning"), "E" to t("오류", "Error")), level) { level = it } }
            h.error?.let { Row(verticalAlignment = Alignment.CenterVertically) { Text(it, Modifier.weight(1f), color = l.danger); NowBtn(t("다시 하기", "Try again")) { turn++ } } }
            SelectionContainer(Modifier.weight(1f)) { LazyColumn(Modifier.fillMaxSize().background(l.surface, l.card).border(1.dp, l.line, l.card), list, PaddingValues(10.dp)) { items(h.shown.size) { i -> val x = h.shown[i]; val c = when (x.level) { 'E', 'F' -> l.danger; 'W' -> l.warn; 'I' -> l.good; else -> l.sub }
                if (wide() == Wide.COMPACT) Column(Modifier.padding(vertical = 3.dp)) { Mono("${x.time} ${x.level} ${x.tag}", color = c, max = 1); Mono(x.text) } else Row(Modifier.padding(vertical = 1.dp), Arrangement.spacedBy(10.dp)) { Mono(x.time, color = l.sub); Mono("${x.level} ${x.tag}", Modifier.width(190.dp), c, 1); Mono(x.text, Modifier.weight(1f)) } } } }
            Spacer(Modifier.height(4.dp))
        }
    }
}

/* ───────── 성능 ───────── */

@OptIn(ExperimentalLayoutApi::class)
@Composable
fun PerfTool(d: Dev, back: (() -> Unit)?) {
    val l = LocalLook.current; val past = remember(d) { mutableStateListOf<Ops.Sample>() }; var err by remember { mutableStateOf<String?>(null) }; var turn by remember { mutableIntStateOf(0) }; var byMem by remember { mutableStateOf(false) }
    LaunchedEffect(d, turn) { err = null; try { val m = withContext(Dispatchers.IO) { Ops.Monitor(d.live()) }; d.io { m.next() }; while (true) { delay(1200); past += d.io { m.next() }; if (past.size > 60) past.removeAt(0) } } catch (e: kotlinx.coroutines.CancellationException) { throw e } catch (e: Throwable) { err = Explain.error(e) } }
    val s = past.lastOrNull()
    NowPage(t("성능", "Performance"), s?.top?.substringBefore('/')?.takeIf { it.isNotEmpty() }?.let { t("맨 앞 앱: ", "In front: ") + it }, back) {
        if (err != null) NowEmpty(err!!, t("다시 하기", "Try again")) { turn++ } else if (s == null) Box(Modifier.fillMaxWidth().padding(48.dp), Alignment.Center) { NowDots() }
        else {
            FlowRow(Modifier.fillMaxWidth(), Arrangement.spacedBy(10.dp), Arrangement.spacedBy(10.dp), maxItemsInEachRow = if (wide() == Wide.COMPACT) 2 else 3) {
                val m = Modifier.weight(1f); fun rate(v: Double) = Parse.size(v.toLong()) + "/s"
                Graph(m, "CPU", "%.0f%%".format(s.cpu), past.map { it.cpu }, 100.0); Graph(m, t("메모리", "Memory"), Parse.size(s.memUsed), past.map { it.memUsed.toDouble() }, s.memTotal.toDouble(), t("전체 ", "of ") + Parse.size(s.memTotal))
                Graph(m, t("화면 속도", "Frame rate"), if (s.fps < 0) "–" else "%.0f FPS".format(s.fps), past.map { maxOf(0.0, it.fps) }, 60.0); Graph(m, t("온도", "Temperature"), if (s.hot > 0) "%.1f°C".format(s.hot) else "–", past.map { it.hot }, 60.0, t("배터리 ", "Battery ") + "${s.batt.level}% · ${s.batt.temp}°C")
                Graph(m, t("받기", "Download"), rate(s.rx), past.map { it.rx }, 100_000.0); Graph(m, t("보내기", "Upload"), rate(s.tx), past.map { it.tx }, 100_000.0)
            }
            NowSection(t("프로세스", "Processes")) {
                NowSegments(listOf(t("CPU 많이 쓰는 순", "By CPU"), t("메모리 많이 쓰는 순", "By memory")), if (byMem) 1 else 0) { byMem = it == 1 }
                s.procs.sortedByDescending { if (byMem) it.rss.toDouble() else it.cpu }.take(25).forEach { p -> val app = p.user.startsWith("u0_a") && '.' in p.name
                    Row(Modifier.fillMaxWidth().heightIn(min = 44.dp), Arrangement.spacedBy(10.dp), Alignment.CenterVertically) { Column(Modifier.weight(1f)) { Body(p.name, max = 1); Sub("PID ${p.pid} · ${p.user}", max = 1) }; Sub(if (byMem) Parse.size(p.rss) else "%.1f%%".format(p.cpu)); if (app && !(d.self && p.name.startsWith("com.namulabs.phoneonpc"))) IconBtn(Icons.Outlined.StopCircle, t("${p.name} 멈추기", "Stop ${p.name}"), tint = l.sub) { val pkg = p.name.substringBefore(':'); Ui.ask = Ask(t("이 앱을 멈출까요?", "Stop this app?"), pkg + "\n\n" + t("저장하지 않은 내용이 사라질 수 있습니다.", "Unsaved work may be lost."), t("멈추기", "Stop"), true) { Hub.work { Ops.stop(d.live(), pkg) } } } }
                }
            }
        }
    }
}
@Composable
private fun Graph(m: Modifier, name: String, now: String, v: List<Double>, floor: Double, sub: String? = null) {
    val l = LocalLook.current; val top = maxOf(floor, v.maxOrNull() ?: 0.0)
    NowBox(m.semantics(true) { contentDescription = "$name $now" }, pad = 12.dp) {
        Sub(name, max = 1); Text(now, color = l.text, fontSize = 19.sp, maxLines = 1); if (sub != null) Sub(sub, max = 1)
        Canvas(Modifier.fillMaxWidth().height(54.dp)) { drawLine(l.line, Offset(0f, size.height), Offset(size.width, size.height), 1.dp.toPx()); if (v.size > 1) { val w = size.width / 59; val x0 = size.width - w * (v.size - 1); fun y(d: Double): Float { return (size.height * (1 - d / top)).toFloat().coerceIn(1f, size.height) }; val p = Path().apply { v.forEachIndexed { i, d -> if (i == 0) moveTo(x0, y(d)) else lineTo(x0 + i * w, y(d)) } }
            val f = Path().apply { addPath(p); lineTo(size.width, size.height); lineTo(x0, size.height); close() }; drawPath(f, l.accent.copy(alpha = .14f)); drawPath(p, l.accent, style = Stroke(2.dp.toPx())) } }
    }
}
