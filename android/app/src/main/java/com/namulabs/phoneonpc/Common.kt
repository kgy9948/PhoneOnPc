// 여러 화면이 함께 쓰는 조각: 기기 고르기 · 읽는 중/오류 · 작은 글 · 진행 줄 · 확인 창
package com.namulabs.phoneonpc

import android.content.Context
import android.content.Intent
import android.net.Uri
import androidx.compose.foundation.*
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.outlined.*
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.namulabs.theme.*

@Composable fun Sub(s: String, m: Modifier = Modifier, max: Int = Int.MAX_VALUE) = Text(s, m, color = LocalLook.current.sub, fontSize = 13.sp, lineHeight = 18.sp, maxLines = max, overflow = TextOverflow.Ellipsis)
@Composable fun Body(s: String, m: Modifier = Modifier, bold: Boolean = false, max: Int = Int.MAX_VALUE) = Text(s, m, color = LocalLook.current.text, fontSize = 15.sp, lineHeight = 21.sp, fontWeight = if (bold) FontWeight.SemiBold else null, maxLines = max, overflow = TextOverflow.Ellipsis)
@Composable fun Mono(s: String, m: Modifier = Modifier, color: Color = LocalLook.current.text, max: Int = Int.MAX_VALUE) = Text(s, m, color = color, fontSize = 13.sp, lineHeight = 18.sp, fontFamily = FontFamily.Monospace, maxLines = max, overflow = TextOverflow.Ellipsis)
@Composable fun Dot(c: Color) = Box(Modifier.size(9.dp).background(c, CircleShape))
fun open(c: Context, url: String) { runCatching { c.startActivity(Intent(if (url.startsWith("mailto:")) Intent.ACTION_SENDTO else Intent.ACTION_VIEW, Uri.parse(url)).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)) }.onFailure { Ui.say = t("이 주소를 열 앱이 없습니다.", "No app can open this link.") + "\n" + url } }

@Composable fun stateColor(d: Dev) = LocalLook.current.let { when (d.state) { St.ON -> it.good; St.OFF -> if (d.error != null) it.danger else it.ctl; else -> it.warn } }
fun stateText(d: Dev) = when (d.state) { St.ON -> t("연결됨", "Connected"); St.CONNECTING -> t("연결 중", "Connecting"); St.ASKING -> t("기기에서 허용을 눌러 주세요", "Press Allow on the device"); St.OFF -> t("연결 안 됨", "Not connected") }

/** 지금 다루는 기기. 누르면 바꾸기 */
@Composable
fun DevPick() {
    val l = LocalLook.current; val d = Hub.cur; var open by remember { mutableStateOf(false) }
    Box {
        Row(Modifier.widthIn(max = 190.dp).clip(l.btn).border(1.dp, l.ctl.copy(alpha = .55f), l.btn).clickable { open = true }.heightIn(min = 44.dp).padding(horizontal = 12.dp), Arrangement.spacedBy(8.dp), Alignment.CenterVertically) {
            Dot(if (d == null) l.ctl else stateColor(d)); Text(d?.title ?: t("기기 고르기", "Pick a device"), Modifier.weight(1f, false), fontSize = 14.sp, color = l.text, maxLines = 1, overflow = TextOverflow.Ellipsis); Icon(Icons.Outlined.ExpandMore, t("기기 바꾸기", "Change device"), Modifier.size(18.dp), tint = l.sub)
        }
        DropdownMenu(open, { open = false }, containerColor = l.surface) {
            Hub.devices.filter { it.on }.forEach { x -> DropdownMenuItem({ Text(x.title) }, { Hub.pick(x); open = false }, leadingIcon = { Dot(stateColor(x)) }) }
            DropdownMenuItem({ Text(t("다른 기기 연결…", "Connect another device…")) }, { open = false; Ui.tab = Ui.DEVICES })
        }
    }
}
/** 연결된 기기가 있을 때만 내용을 보여 줌 */
@Composable
fun NeedDev(f: @Composable (Dev) -> Unit) {
    val d = Hub.cur
    if (d == null || (!d.on && d.client == null)) Column(Modifier.nowColumn()) { NowEmpty(if (d != null) t("${d.title} 과(와) 연결이 끊겼습니다.", "${d.title} is not connected.") else t("연결된 기기가 없습니다.", "No device is connected."), if (d != null) t("다시 연결", "Reconnect") else t("기기 연결하기", "Connect a device")) { if (d != null) Hub.connect(d) { e -> if (e != null) Ui.fail(e) } else Ui.tab = Ui.DEVICES } }
    else key(d.id) { f(d) }
}

/** 기기에서 한 번 읽어 오는 값. 다시 읽기 · 오류 */
class Load<T>(first: T? = null) { var value by mutableStateOf(first); var error by mutableStateOf<String?>(null); var busy by mutableStateOf(false); var turn by mutableIntStateOf(0); fun again() { turn++ } }
@Composable
fun <T> rememberLoad(vararg keys: Any?, f: suspend () -> T): Load<T> {
    val s = remember(*keys) { Load<T>() }
    LaunchedEffect(s, s.turn) { s.busy = true; s.error = null; try { s.value = f() } catch (e: kotlinx.coroutines.CancellationException) { throw e } catch (e: Throwable) { Log.add("load: ${e.message}"); s.error = Explain.error(e) }; s.busy = false }
    return s
}
@Composable
fun <T> Loaded(s: Load<T>, f: @Composable (T) -> Unit) {
    val v = s.value
    if (s.error != null && v == null) Column(Modifier.nowColumn()) { NowEmpty(s.error!!, t("다시 하기", "Try again")) { s.again() } }
    else if (v == null) Box(Modifier.fillMaxWidth().padding(48.dp), Alignment.Center) { NowDots() } else f(v)
}

/** 아이콘 하나짜리 단추 (이름은 화면 읽기로) */
@Composable fun IconBtn(i: ImageVector, name: String, on: Boolean = true, tint: Color = LocalLook.current.text, f: () -> Unit) = IconButton(f, enabled = on) { Icon(i, name, tint = if (on) tint else LocalLook.current.sub.copy(alpha = .5f)) }

/** 하는 일들: 화면 아래 한 칸 */
@Composable
fun JobStrip() {
    val l = LocalLook.current; if (Jobs.list.isEmpty()) return
    Column(Modifier.fillMaxWidth().background(l.surface)) {
        HorizontalDivider(color = l.line)
        Jobs.list.toList().takeLast(3).forEach { j ->
            Row(Modifier.nowColumn().padding(start = 16.dp, end = 4.dp, top = 4.dp, bottom = 4.dp), Arrangement.spacedBy(8.dp), Alignment.CenterVertically) {
                Column(Modifier.weight(1f), Arrangement.spacedBy(3.dp)) {
                    Text(j.title, color = l.text, fontSize = 14.sp, maxLines = 1, overflow = TextOverflow.Ellipsis)
                    if (!j.over) { NowProgress(j.part); if (j.note.isNotEmpty()) Sub(j.note) } else if (j.bad != null) Text(j.bad!!, color = l.danger, fontSize = 13.sp, lineHeight = 18.sp) else Sub(j.result ?: "")
                }
                IconBtn(Icons.Outlined.Close, if (j.over) t("닫기", "Close") else t("멈추기", "Stop")) { if (j.over) Jobs.list.remove(j) else j.cancelled = true }
            }
        }
    }
}

@Composable
fun Asks() {
    val l = LocalLook.current
    Ui.ask?.let { a -> AlertDialog({ Ui.ask = null }, { NowBtn(a.ok, kind = if (a.danger) Kind.DANGER else Kind.FILL) { Ui.ask = null; a.run() } }, dismissButton = { NowBtn(t("취소", "Cancel"), kind = Kind.QUIET) { Ui.ask = null } }, title = { Text(a.title, fontSize = 20.sp) }, text = { Text(a.text, Modifier.verticalScroll(rememberScrollState()), lineHeight = 21.sp) }, containerColor = l.surface) }
    Ui.say?.let { s -> AlertDialog({ Ui.say = null }, { NowBtn(t("확인", "OK"), kind = Kind.QUIET) { Ui.say = null } }, text = { Text(s, Modifier.verticalScroll(rememberScrollState()), lineHeight = 21.sp) }, containerColor = l.surface) }
}
/** 한 줄 입력 창 */
val DONE = androidx.compose.foundation.text.KeyboardOptions(imeAction = androidx.compose.ui.text.input.ImeAction.Done)
/** 글자판의 완료(✓) = 창의 주 단추. 가로 화면에서는 글자판이 단추를 가리므로 필요함 */
fun doneKey(ok: Boolean, f: () -> Unit) = androidx.compose.foundation.text.KeyboardActions { if (ok) f() else defaultKeyboardAction(androidx.compose.ui.text.input.ImeAction.Done) }
@Composable
fun InputDialog(title: String, first: String, ok: String, hint: String = "", close: () -> Unit, done: (String) -> Unit) {
    var v by remember { mutableStateOf(first) }
    val go = { close(); done(v.trim()) }
    AlertDialog(close, { NowBtn(ok, kind = Kind.FILL, enabled = v.isNotBlank(), onClick = go) }, dismissButton = { NowBtn(t("취소", "Cancel"), kind = Kind.QUIET, onClick = close) }, title = { Text(title, fontSize = 20.sp) }, text = { NowField(v, { v = it }, Modifier.fillMaxWidth(), singleLine = true, placeholder = { Text(hint) }, keyboardOptions = DONE, keyboardActions = doneKey(v.isNotBlank(), go)) }, containerColor = LocalLook.current.surface)
}
