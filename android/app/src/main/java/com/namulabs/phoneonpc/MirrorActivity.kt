// 화면 보기 창: 상대 화면 + 조작 막대 (세로면 아래, 가로면 오른쪽) + 글자 넣기 + 화질 고르기
package com.namulabs.phoneonpc

import android.content.ClipData
import android.content.ClipboardManager
import android.content.Context
import android.content.Intent
import android.os.Bundle
import android.view.KeyEvent
import android.view.MotionEvent
import android.view.SurfaceHolder
import android.view.SurfaceView
import android.view.WindowManager
import androidx.activity.ComponentActivity
import androidx.activity.compose.BackHandler
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.compose.foundation.*
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.text.KeyboardActions
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.outlined.*
import androidx.compose.material.icons.outlined.*
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.focus.FocusRequester
import androidx.compose.ui.focus.focusRequester
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.text.input.ImeAction
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.viewinterop.AndroidView
import androidx.core.view.WindowCompat
import androidx.core.view.WindowInsetsCompat
import androidx.core.view.WindowInsetsControllerCompat
import com.namulabs.phoneonpc.core.Scrcpy
import com.namulabs.theme.*

class MirrorActivity : ComponentActivity() {
    companion object {
        fun start(c: Context, d: Dev, app: String = "") { Hub.pick(d); c.startActivity(Intent(c, MirrorActivity::class.java).putExtra("id", d.id).putExtra("app", app)) }
    }
    private var m by mutableStateOf<Mirror?>(null); private var typing by mutableStateOf(false); private var full by mutableStateOf(false); private var turn by mutableIntStateOf(0)
    /** 끊긴 뒤 스스로 다시 이어 보는 횟수 (장면이 나오면 0) */
    private var tries by mutableIntStateOf(0)
    private var view: SurfaceView? = null; private lateinit var d: Dev

    override fun onCreate(b: Bundle?) {
        super.onCreate(b); enableEdgeToEdge(); window.addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
        d = Hub.devices.find { it.id == intent.getStringExtra("id") } ?: run { finish(); return }
        setContent { NowLook { Screen() } }
    }
    private fun begin(h: SurfaceHolder) {
        val app = intent.getStringExtra("app") ?: ""; val o = Prefs.mirror
        val dm = resources.displayMetrics; val side = if (o.maxSize > 0) o.maxSize else 1920; val r = side.toFloat() / maxOf(dm.widthPixels, dm.heightPixels)
        val disp = if (app.isEmpty()) "" else "${(dm.widthPixels * r).toInt() and -8}x${(dm.heightPixels * r).toInt() and -8}/${(dm.densityDpi * r).toInt().coerceIn(120, 640)}"
        m = Mirror(d, o.copy(display = disp, app = app), h.surface) { assets.open("scrcpy-server").use { it.readBytes() } }.also { x -> x.onClipboard = { s -> getSystemService(ClipboardManager::class.java).setPrimaryClip(ClipData.newPlainText("$APP", s)); Ui.say = t("${d.title} 의 클립보드를 가져왔습니다.", "Copied from the clipboard of ${d.title}.") }; x.start() }
    }
    private fun again() { m?.close(); view?.holder?.let { if (it.surface.isValid) begin(it) } }

    override fun dispatchKeyEvent(e: KeyEvent): Boolean {
        // 붙여 둔 키보드의 글쇠는 상대에게 (글자 넣기 칸을 쓰는 중이 아닐 때)
        val k = m; if (k == null || typing || e.isSystem || e.keyCode == KeyEvent.KEYCODE_BACK || e.deviceId <= 0 || !Prefs.mirror.control) return super.dispatchKeyEvent(e)
        if (e.action == KeyEvent.ACTION_DOWN || e.action == KeyEvent.ACTION_UP) k.send(Scrcpy.key(e.action, e.keyCode, e.repeatCount, e.metaState)); return true
    }
    override fun onDestroy() { m?.close(); super.onDestroy() }

    @Composable
    private fun Screen() {
        val l = LocalLook.current; var opts by remember { mutableStateOf(false) }; val bars = remember { WindowInsetsControllerCompat(window, window.decorView) }
        LaunchedEffect(full) { bars.systemBarsBehavior = WindowInsetsControllerCompat.BEHAVIOR_SHOW_TRANSIENT_BARS_BY_SWIPE; if (full) bars.hide(WindowInsetsCompat.Type.systemBars()) else bars.show(WindowInsetsCompat.Type.systemBars()) }
        BackHandler { if (typing) typing = false else if (full) full = false else finish() }
        BoxWithConstraints(Modifier.fillMaxSize().background(Color.Black).then(if (full) Modifier else Modifier.safeDrawingPadding())) {
            val side = maxWidth > maxHeight
            if (side) Row(Modifier.fillMaxSize()) { Picture(Modifier.weight(1f).fillMaxHeight()); if (!full) Bar(true) { opts = true } }
            else Column(Modifier.fillMaxSize()) { Picture(Modifier.weight(1f).fillMaxWidth()); if (typing) TypeRow(); if (!full) Bar(false) { opts = true } }
            if (side && typing) Box(Modifier.align(Alignment.BottomCenter).widthIn(max = 640.dp)) { TypeRow() }
            if (full) Box(Modifier.align(Alignment.CenterEnd).padding(4.dp).size(48.dp).clip(CircleShape).background(Color.Black.copy(alpha = .45f)).border(1.dp, Color.White.copy(alpha = .5f), CircleShape).clickable { full = false }, Alignment.Center) { Icon(Icons.Outlined.FullscreenExit, t("막대 다시 보기", "Show the bar"), tint = Color.White) }
        }
        if (opts) OptDialog { changed -> opts = false; if (changed) again() }
        Asks()
    }

    @Composable
    private fun Picture(mod: Modifier) = BoxWithConstraints(mod, Alignment.Center) {
        val s = m; val w = s?.width ?: 0; val h = s?.height ?: 0; val r = if (w > 0 && h > 0) w.toFloat() / h else maxWidth / maxHeight; val fit = if (maxWidth / maxHeight > r) Modifier.fillMaxHeight().aspectRatio(r, true) else Modifier.fillMaxWidth().aspectRatio(r)
        AndroidView({ c -> SurfaceView(c).also { v -> view = v
            v.holder.addCallback(object : SurfaceHolder.Callback { override fun surfaceCreated(h: SurfaceHolder) = begin(h); override fun surfaceChanged(h: SurfaceHolder, f: Int, w: Int, x: Int) {}; override fun surfaceDestroyed(h: SurfaceHolder) { m?.close() } })
            v.setOnTouchListener { x, e -> m?.touch(e, x.width, x.height) ?: true }; v.setOnGenericMotionListener { x, e -> if (e.actionMasked == MotionEvent.ACTION_SCROLL) { m?.scroll(e, x.width, x.height); true } else false }
            v.contentDescription = t("${d.title} 의 화면", "Screen of ${d.title}") } }, fit)
        val end = s?.ended; val retry = end != null && (s.cut || tries > 0) && tries < 4
        LaunchedEffect(s, end) { if (retry) { kotlinx.coroutines.delay(1200L * (tries + 1)); if (m === s) { tries++; again() } } }; LaunchedEffect(s, s?.live) { if (s?.live == true) tries = 0 }
        if (end != null && !retry) Column(Modifier.fillMaxSize().background(Color.Black).padding(24.dp), Arrangement.spacedBy(16.dp, Alignment.CenterVertically), Alignment.CenterHorizontally) { Text(end, color = Color.White, fontSize = 15.sp, lineHeight = 22.sp); NowBtn(t("다시 보기", "View again"), kind = Kind.FILL) { tries = 0; again() } }
        else if (retry || s?.live != true) Column(Modifier.fillMaxSize().background(Color.Black), Arrangement.spacedBy(12.dp, Alignment.CenterVertically), Alignment.CenterHorizontally) { NowDots(color = Color.White); Text(if (retry || tries > 0) t("연결이 끊겨 다시 잇는 중…", "The link dropped. Reconnecting…") else t("${d.title} 의 화면을 켜는 중…", "Starting the screen of ${d.title}…"), color = Color.White, fontSize = 14.sp) }
    }

    @Composable
    private fun Bar(side: Boolean, opts: () -> Unit) {
        val l = LocalLook.current; var menu by remember { mutableStateOf(false) }; val c = Prefs.mirror.control
        val items = @Composable {
            if (c) { IconBtn(Icons.AutoMirrored.Outlined.ArrowBack, t("뒤로", "Back")) { m?.key(4) }; IconBtn(Icons.Outlined.Home, t("홈", "Home")) { m?.key(3) }; IconBtn(Icons.Outlined.ViewCarousel, t("최근 앱", "Recent apps")) { m?.key(187) }; IconBtn(Icons.Outlined.Keyboard, t("글자 넣기", "Type text"), tint = if (typing) l.accent else l.text) { typing = !typing } }
            IconBtn(Icons.Outlined.Fullscreen, t("전체 화면", "Full screen")) { full = true; typing = false }
            Box { IconBtn(Icons.Outlined.MoreVert, t("더 보기", "More")) { menu = true }
                DropdownMenu(menu, { menu = false }, containerColor = l.surface) {
                    @Composable fun it(s: String, close: Boolean = true, f: () -> Unit) = DropdownMenuItem({ Text(s) }, { if (close) menu = false; f() })
                    if (c) { it(t("소리 크게", "Volume up"), false) { m?.key(24) }; it(t("소리 작게", "Volume down"), false) { m?.key(25) }; it(t("전원 버튼", "Power button")) { m?.key(26) }; it(t("알림창 내리기", "Open notifications")) { m?.send(Scrcpy.notifications()) }; it(t("상대 화면 돌리기", "Rotate the device")) { m?.send(Scrcpy.rotate()) }
                        it(t("상대 화면만 끄기", "Turn its screen off")) { m?.send(Scrcpy.power(false)) }; it(t("상대 화면 켜기", "Turn its screen on")) { m?.send(Scrcpy.power(true)) }
                        it(t("내 클립보드 붙여 넣기", "Paste my clipboard")) { val s = getSystemService(ClipboardManager::class.java).primaryClip?.takeIf { it.itemCount > 0 }?.getItemAt(0)?.coerceToText(this@MirrorActivity)?.toString(); if (s.isNullOrEmpty()) Ui.say = t("클립보드가 비어 있습니다.", "The clipboard is empty.") else m?.send(Scrcpy.setClipboard(s, true)) }; it(t("상대 클립보드 가져오기", "Copy its clipboard")) { m?.send(Scrcpy.getClipboard()) } }
                    it(t("화질 · 소리 설정", "Quality and sound"), f = opts)
                } }
            IconBtn(Icons.Outlined.Close, t("끝내기", "Close")) { finish() }
        }
        if (side) Column(Modifier.fillMaxHeight().width(56.dp).background(l.surface).verticalScroll(rememberScrollState()), Arrangement.SpaceEvenly, Alignment.CenterHorizontally) { items() } else Row(Modifier.fillMaxWidth().height(56.dp).background(l.surface), Arrangement.SpaceEvenly, Alignment.CenterVertically) { items() }
    }

    @Composable
    private fun TypeRow() {
        var s by remember { mutableStateOf("") }; val f = remember { FocusRequester() }; LaunchedEffect(Unit) { runCatching { f.requestFocus() } }; val go = { if (s.isEmpty()) m?.key(66) else { m?.type(s); s = "" } }
        Row(Modifier.fillMaxWidth().background(LocalLook.current.surface).padding(horizontal = 8.dp, vertical = 6.dp), Arrangement.spacedBy(2.dp), Alignment.CenterVertically) {
            NowField(s, { s = it }, Modifier.weight(1f).focusRequester(f), singleLine = true, placeholder = { Text(t("보낼 글", "Text to send")) }, keyboardOptions = KeyboardOptions(imeAction = ImeAction.Send), keyboardActions = KeyboardActions(onSend = { go() }))
            IconBtn(Icons.AutoMirrored.Outlined.Backspace, t("상대에서 한 글자 지우기", "Delete one character there")) { m?.key(67) }; IconBtn(Icons.AutoMirrored.Outlined.KeyboardReturn, t("상대에서 Enter", "Press Enter there")) { m?.key(66) }; IconBtn(Icons.AutoMirrored.Outlined.Send, t("보내기", "Send"), s.isNotEmpty(), LocalLook.current.accent) { go() }
        }
    }
}

/** 화질 · 소리 · 조작. 닫을 때 바뀐 것이 있는지 알려 줌 */
@Composable
fun MirrorOptions() {
    val o = Prefs.mirror
    Body(t("화면 크기", "Picture size")); NowChips(listOf("800" to t("작게 (빠름)", "Small (fast)"), "1280" to t("보통", "Normal"), "1920" to t("크게", "Large"), "0" to t("원본", "Original")), o.maxSize.toString()) { Prefs.saveMirror(o.copy(maxSize = it.toInt())) }
    Body(t("화질 (Mbps)", "Quality (Mbps)")); NowChips(listOf("2", "4", "8", "16").map { it to it }, o.mbps.toString()) { Prefs.saveMirror(o.copy(mbps = it.toInt())) }
    Body(t("초당 장면", "Frames per second")); NowChips(listOf("30", "60", "120").map { it to it }, o.fps.toString()) { Prefs.saveMirror(o.copy(fps = it.toInt())) }
    NowToggle(t("소리도 이 휴대폰에서 듣기", "Play its sound here"), t("Android 11 이상인 기기에서 됩니다. 듣는 동안 그 기기에서는 소리가 나지 않습니다", "Works with Android 11 or newer. The device itself stays silent meanwhile"), o.audio) { Prefs.saveMirror(o.copy(audio = it)) }
    NowToggle(t("손으로 조작하기", "Control by touch"), t("끄면 보기만 합니다", "Off means view only"), o.control) { Prefs.saveMirror(o.copy(control = it)) }
    NowToggle(t("보는 동안 상대 화면 끄기", "Turn its screen off while viewing"), t("배터리를 아끼고 남이 보지 못하게 합니다", "Saves battery and keeps it private"), o.screenOff, o.control) { Prefs.saveMirror(o.copy(screenOff = it)) }
    NowToggle(t("충전 중이면 잠들지 않게", "Keep it awake while charging"), null, o.awake, o.control) { Prefs.saveMirror(o.copy(awake = it)) }
}
@Composable
private fun OptDialog(close: (Boolean) -> Unit) { val was = remember { Prefs.mirror }
    AlertDialog({ close(Prefs.mirror != was) }, { NowBtn(t("적용", "Apply"), kind = Kind.FILL) { close(Prefs.mirror != was) } }, title = { Text(t("화질 · 소리", "Quality and sound"), fontSize = 20.sp) }, text = { Column(Modifier.verticalScroll(rememberScrollState()), Arrangement.spacedBy(8.dp)) { MirrorOptions() } }, containerColor = LocalLook.current.surface)
}
