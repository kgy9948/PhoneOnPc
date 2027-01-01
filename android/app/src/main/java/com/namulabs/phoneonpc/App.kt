// 앱 전체: 설정 값 · 지금 보는 화면 · 기록(문의에 붙임)
package com.namulabs.phoneonpc

import android.app.Application
import android.content.Context
import android.content.SharedPreferences
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import com.namulabs.phoneonpc.core.MirrorOpt
import com.namulabs.phoneonpc.core.Parse
import com.namulabs.theme.Look
import com.namulabs.theme.NowThemes
import java.io.File

/** 보이는 이름 (build.gradle.kts 의 appName 한 곳에서) */
const val APP = BuildConfig.APP
const val DONATE = "https://kgy9948.github.io/#support"
const val BRAND = 0x8A35BF; const val BRAND_DARK = 0xB87FDB
const val SITE = "https://kgy9948.github.io/$APP/"; const val REPO = "https://github.com/kgy9948/$APP"

class App : Application() {
    override fun onCreate() {
        super.onCreate(); me = this
        Prefs.init(this)
        NowThemes.init(this, Look.simple(false, BRAND), Look.simple(true, BRAND_DARK))
        com.namulabs.phoneonpc.core.Ops.dex = { assets.open("helper.dex").use { it.readBytes() } }; Log.init(this); Hub.init(this); if (BuildConfig.PUBLIC) Updater.init(this)
        File(cacheDir, "share").listFiles()?.forEach { it.delete() }
    }
    companion object { lateinit var me: App; private set }
}

object Prefs {
    lateinit var sp: SharedPreferences; private set
    /** 화면 언어 (auto · ko · en) */
    var lang by mutableStateOf("auto"); private set
    var firstRun by mutableStateOf(false)
    /** 아는 기기가 근처에 나타나면 스스로 연결 */
    var auto by mutableStateOf(true); private set
    var mirror by mutableStateOf(MirrorOpt()); private set
    /** 셸: 자주 쓰는 명령 */
    var saved by mutableStateOf<List<String>>(emptyList()); private set
    /** 실험실 */
    var labUsb by mutableStateOf(false); private set
    var labDisplay by mutableStateOf(false); private set

    fun init(c: Context) {
        sp = c.getSharedPreferences("app", Context.MODE_PRIVATE)
        lang = sp.getString("lang", "auto") ?: "auto"; Lang.pick = { lang }; firstRun = !sp.getBoolean("firstRunDone", false); auto = sp.getBoolean("auto", true)
        mirror = MirrorOpt(sp.getInt("m.size", 1280), sp.getInt("m.mbps", 8), sp.getInt("m.fps", 60), sp.getBoolean("m.audio", true), sp.getBoolean("m.control", true), sp.getBoolean("m.off", false), sp.getBoolean("m.awake", true))
        saved = (sp.getString("saved", null) ?: "getprop ro.product.model\ndf -h /sdcard\ndumpsys battery\npm list packages -3\nip addr").split('\n').filter { it.isNotBlank() }
        labUsb = sp.getBoolean("lab.usb", false); labDisplay = sp.getBoolean("lab.display", false)
    }
    fun saveLang(v: String) { lang = v; sp.edit().putString("lang", v).apply() }
    fun saveAuto(v: Boolean) { auto = v; sp.edit().putBoolean("auto", v).apply() }
    fun saveMirror(o: MirrorOpt) { mirror = o; sp.edit().putInt("m.size", o.maxSize).putInt("m.mbps", o.mbps).putInt("m.fps", o.fps).putBoolean("m.audio", o.audio).putBoolean("m.control", o.control).putBoolean("m.off", o.screenOff).putBoolean("m.awake", o.awake).apply() }
    fun saveCmds(l: List<String>) { saved = l; sp.edit().putString("saved", l.joinToString("\n")).apply() }
    fun saveUsb(v: Boolean) { labUsb = v; sp.edit().putBoolean("lab.usb", v).apply() }
    fun saveDisplay(v: Boolean) { labDisplay = v; sp.edit().putBoolean("lab.display", v).apply() }
    fun seen() { sp.edit().putBoolean("firstRunDone", true).apply() }
}

/** 지금 보고 있는 화면과, 어디서나 뜨는 말 */
object Ui {
    const val DEVICES = "devices"; const val APPS = "apps"; const val FILES = "files"; const val TOOLS = "tools"; const val SETTINGS = "settings"
    var tab by mutableStateOf(DEVICES)
    /** 도구 안의 화면 (빈칸 = 도구 목록) */
    var tool by mutableStateOf("")
    var say by mutableStateOf<String?>(null)
    /** 확인을 받을 일: 제목 · 설명 · 버튼 이름 · 할 일 */
    var ask by mutableStateOf<Ask?>(null)
    fun fail(e: Throwable) { Log.add("error: " + e.javaClass.simpleName + " " + e.message); say = Explain.error(e) }
}
class Ask(val title: String, val text: String, val ok: String, val danger: Boolean = false, val run: () -> Unit)

/** 이 폰 안에만 남기는 짧은 기록. 주소 · 일련번호 · 메일은 가림 */
object Log {
    private var f: File? = null
    fun init(c: Context) { f = File(c.filesDir, "log.txt").also { if (it.length() > 300_000) it.writeText(it.readText().takeLast(100_000)) }; add("start " + BuildConfig.VERSION_NAME) }
    @Synchronized fun add(s: String) { android.util.Log.i(APP, redact(s).take(500)); runCatching { f?.appendText(java.text.SimpleDateFormat("MM-dd HH:mm:ss", java.util.Locale.US).format(java.util.Date()) + " " + redact(s).take(500) + "\n") } }
    fun read() = runCatching { f?.readText() }.getOrNull() ?: ""
    fun redact(s: String) = s.replace(Regex("""\b\d{1,3}(\.\d{1,3}){3}\b"""), "<ip>").replace(Regex("""\[?[0-9a-fA-F]{1,4}(:[0-9a-fA-F]{0,4}){3,}]?"""), "<ip6>").replace(Regex("""adb-[\w.\-]+"""), "<serial>").replace(Regex("""[\w.+-]+@[\w.-]+\.\w+"""), "<mail>").replace(Regex("""\b\d{6}\b"""), "<code>")
}
