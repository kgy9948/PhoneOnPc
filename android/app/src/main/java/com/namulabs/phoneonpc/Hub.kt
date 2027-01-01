// 기기 목록과 연결: 아는 기기 보관 · 근처 찾기 · 짝짓기 · 다시 연결
package com.namulabs.phoneonpc

import android.app.PendingIntent
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.hardware.usb.UsbDevice
import android.hardware.usb.UsbManager
import android.os.Build
import android.os.Handler
import android.os.Looper
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateListOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import com.namulabs.adb.*
import com.namulabs.phoneonpc.core.Battery
import com.namulabs.phoneonpc.core.Parse
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import org.json.JSONArray
import org.json.JSONObject
import java.io.File
import java.util.concurrent.Executors

enum class St { OFF, CONNECTING, ASKING, ON }

/** 기기 하나. self = 이 휴대폰 (자기 무선 디버깅으로), usb = 케이블 (저장하지 않음) */
class Dev(val id: String, val self: Boolean = false, val usb: UsbDevice? = null) {
    var name by mutableStateOf(""); var model by mutableStateOf(""); var host by mutableStateOf(""); var port by mutableStateOf(0)
    var serial by mutableStateOf(""); var release by mutableStateOf(""); var sdk by mutableStateOf(0)
    /** 암호화된 무선 디버깅으로 연결한 적이 있는가 (null = 아직 모름). 그런 기기가 암호화 없이 답하면 남이 흉내 내는 것일 수 있어 연결하지 않음 */
    @Volatile var tls: Boolean? = null
    /** mDNS 로 보이는 이름표 (일련번호). ro.serialno 와 다를 수 있음 */
    var tag = ""
    var state by mutableStateOf(St.OFF); var error by mutableStateOf<String?>(null); var battery by mutableStateOf(Battery())
    /** 사용자가 끊은 기기는 스스로 다시 연결하지 않음 */
    @Volatile var wanted = true
    @Volatile var client: AdbClient? = null
    var props: Map<String, String> = emptyMap()
    val on get() = state == St.ON
    val title get() = name.ifEmpty { model.ifEmpty { if (self) t("이 휴대폰", "This phone") else address } }
    val address get() = if (self) "" else if (usb != null) "USB" else if (':' in host) "[$host]:$port" else "$host:$port"
    val abis get() = (props["ro.product.cpu.abilist"] ?: "").split(',')

    /** 연결을 써서 일하기 (백그라운드). 끊겨 있으면 한 번 다시 연결 */
    suspend fun <T> io(f: (AdbClient) -> T): T = withContext(Dispatchers.IO) { f(live()) }
    fun live(): AdbClient { client?.let { if (!it.isClosed) return it }; return Hub.open(this) }
}

/** 저절로 하는 일의 기준 (화면 없이 시험) */
object Trust {
    /** 네트워크에서 보인 것을 아는 기기의 새 주소로 믿어도 되는가. 암호화된 기기는 암호화된 알림만, 옛 방식의 기기는 주소가 그대로일 때만 */
    fun follow(tls: Boolean?, sameAddress: Boolean, encrypted: Boolean) = if (tls == false) sameAddress else encrypted || (tls == null && sameAddress)
}

object Hub {
    private lateinit var app: Context
    private val main = Handler(Looper.getMainLooper()); private val pool = Executors.newCachedThreadPool { Thread(it, "adb-work").apply { isDaemon = true } }
    lateinit var keys: AdbKeys; private set
    lateinit var me: AdbSelf; private set
    val devices = mutableStateListOf<Dev>()
    val self get() = devices.first { it.self }
    /** 지금 다루는 기기 */
    var cur by mutableStateOf<Dev?>(null); private set
    var nearby by mutableStateOf<List<AdbDiscovery.Service>>(emptyList()); private set
    private var disc: AdbDiscovery? = null; private val locks = java.util.concurrent.ConcurrentHashMap<String, Any>()

    fun init(c: Context) {
        app = c.applicationContext
        keys = AdbKeys.loadOrCreate(File(app.noBackupFilesDir, "adb"), "$APP@" + Build.MODEL.replace(Regex("[^A-Za-z0-9._-]+"), "-").take(32)); me = AdbSelf(app, keys)
        devices += Dev("self", self = true).apply { model = Build.MODEL; release = Build.VERSION.RELEASE; sdk = Build.VERSION.SDK_INT }
        runCatching { val a = JSONArray(Prefs.sp.getString("devices", "[]")); for (i in 0 until a.length()) { val o = a.getJSONObject(i); devices += Dev(o.getString("id")).apply { name = o.optString("name"); model = o.optString("model"); host = o.optString("host"); port = o.optInt("port"); serial = o.optString("serial"); tag = o.optString("tag"); release = o.optString("release"); sdk = o.optInt("sdk"); wanted = o.optBoolean("wanted", true); tls = if (o.has("tls")) o.optBoolean("tls") else port != 5555 } } }
        self.wanted = me.paired
    }
    private fun save() {
        val a = JSONArray(); devices.filter { !it.self && it.usb == null }.forEach { a.put(JSONObject().put("id", it.id).put("name", it.name).put("model", it.model).put("host", it.host).put("port", it.port).put("serial", it.serial).put("tag", it.tag).put("release", it.release).put("sdk", it.sdk).put("wanted", it.wanted).apply { it.tls?.let { s -> put("tls", s) } }) }
        Prefs.sp.edit().putString("devices", a.toString()).apply()
    }
    fun ui(f: () -> Unit) { if (Looper.myLooper() == Looper.getMainLooper()) f() else main.post(f) }
    fun work(f: () -> Unit) { pool.execute { try { f() } catch (e: Throwable) { ui { Ui.fail(e) } } } }

    /* ── 보이는 동안: 찾기 + 상태 확인 ── */
    private val tick = object : Runnable { override fun run() {
        val lost = devices.filter { it.on && it.client?.isClosed != false }; lost.forEach { it.state = St.OFF; it.client = null; if (it.usb != null) devices.remove(it) }
        if (Prefs.auto) lost.filter { it.wanted && it.usb == null }.forEach { connect(it, quiet = true) }
        devices.filter { it.on }.forEach { d -> if (++beat % 10 == 0) pool.execute { runCatching { d.client?.let { c -> Parse.battery(c.shell("dumpsys battery", null, 8000).out) } }.getOrNull()?.let { b -> ui { d.battery = b } } } }
        main.postDelayed(this, 3000)
    } }
    private var beat = 0
    fun start() {
        if (disc != null) return
        disc = AdbDiscovery(app).also { d -> d.onChange = { l -> ui { seen(l) } }; d.start() }
        main.removeCallbacks(tick); main.postDelayed(tick, 3000)
        // 옛 방식(5555)으로 연 기기는 상대가 누구인지 확인할 길이 없어, 켤 때 저절로 연결하지 않음 (다른 Wi-Fi 에서 같은 주소를 쓰는 남의 기기일 수 있음)
        if (Prefs.auto) devices.filter { it.wanted && !it.on && it.usb == null && ((it.host.isNotEmpty() && it.tls != false) || (it.self && me.paired)) }.forEach { connect(it, quiet = true) }
    }
    fun stop() { disc?.close(); disc = null; main.removeCallbacks(tick) }
    private fun seen(l: List<AdbDiscovery.Service>) {
        nearby = l.filter { !it.local }
        for (s in nearby) if (s.type != AdbDiscovery.Type.PAIRING) known(s)?.let { d ->
            if (!Trust.follow(d.tls, d.host == s.host && d.port == s.port, s.type == AdbDiscovery.Type.CONNECT)) return@let
            if (d.host != s.host || d.port != s.port) { if (!d.on) { d.host = s.host; d.port = s.port; save() } }
            if (Prefs.auto && d.wanted && d.state == St.OFF && d.tls != false) connect(d, quiet = true)
        }
    }
    fun known(s: AdbDiscovery.Service) = devices.find { !it.self && it.usb == null && ((it.tag.isNotEmpty() && it.tag == s.serial) || (it.serial.isNotEmpty() && it.serial == s.serial)) } ?: devices.find { !it.self && it.host == s.host && it.port == s.port }

    /* ── 연결 ── */
    fun pick(d: Dev) { cur = d }
    /** 지금 스레드에서 연결 (이미 열려 있으면 그것) */
    fun open(d: Dev): AdbClient = synchronized(locks.getOrPut(d.id) { Any() }) {
        d.client?.let { if (!it.isClosed) return it }
        ui { d.state = St.CONNECTING; d.error = null }
        try {
            val c = when { d.self -> me.client(); d.usb != null -> AdbClient.connect(UsbLink(app.getSystemService(UsbManager::class.java), d.usb), keys) { ui { d.state = St.ASKING } }
                else -> reach(d) }
            val p = Parse.getProp(c.shell("getprop", null, 15_000).out); val b = runCatching { Parse.battery(c.shell("dumpsys battery", null, 8_000).out) }.getOrDefault(Battery())
            c.onClosed = { x -> x.lost?.let { e -> Log.add("connection lost: ${e.javaClass.simpleName} ${e.message}") } }; d.client = c; d.props = p; if (!d.self && d.usb == null) d.tls = c.secure; ui { fill(d, p, b) }; return c
        } catch (e: Throwable) { ui { d.state = St.OFF; d.error = Explain.error(e) }; throw e }
    }
    /** 아는 주소로. 닿지 않으면 근처에서 같은 기기의 지금 포트를 찾아 한 번 더 (무선 디버깅은 켤 때마다 포트가 바뀜) */
    private fun reach(d: Dev): AdbClient {
        fun go() = AdbClient.connect(d.host, d.port, keys, 8_000, needTls = d.tls == true) { ui { d.state = St.ASKING } }
        try { return go() } catch (e: AdbException) {
            if (e.kind != AdbException.Kind.UNREACHABLE || (d.tag.isEmpty() && d.serial.isEmpty())) throw e
            val s = AdbDiscovery(app).use { it.start(AdbDiscovery.Type.CONNECT).await(5_000) { s -> !s.local && (s.serial == d.tag || s.serial == d.serial) } } ?: throw e
            if (s.host == d.host && s.port == d.port) throw e
            java.util.concurrent.FutureTask { d.host = s.host; d.port = s.port; save() }.let { t -> ui { t.run() }; t.get() }; return go()
        }
    }
    private fun fill(d: Dev, p: Map<String, String>, b: Battery) {
        fun v(vararg k: String) = k.firstNotNullOfOrNull { p[it]?.takeIf(String::isNotBlank) } ?: ""
        val maker = v("ro.product.manufacturer").replaceFirstChar { it.uppercase() }; val m = v("ro.product.model"); val nice = v("ro.product.marketname", "ro.config.marketing_name", "ro.vendor.product.display")
        d.model = nice.ifEmpty { if (m.startsWith(maker, true)) m else "$maker $m" }.trim(); d.serial = v("ro.serialno"); d.release = v("ro.build.version.release"); d.sdk = v("ro.build.version.sdk").toIntOrNull() ?: 0
        d.battery = b; d.state = St.ON; d.wanted = true; d.error = null
        // 같은 기기가 다른 주소로 또 있으면 하나로
        if (!d.self && d.serial.isNotEmpty()) devices.filter { it !== d && !it.self && it.serial == d.serial && it.usb == null && d.usb == null }.forEach { o -> if (d.name.isEmpty()) d.name = o.name; o.client?.close(); if (cur === o) cur = d; devices.remove(o) }
        if (cur == null || cur?.on != true) cur = d
        Log.add("connected sdk ${d.sdk} self=${d.self} usb=${d.usb != null}"); save()
    }
    fun connect(d: Dev, quiet: Boolean = false, then: (Throwable?) -> Unit = {}) {
        if (d.state != St.OFF) return; d.state = St.CONNECTING; if (!quiet) d.wanted = true
        pool.execute { val e = runCatching { open(d) }.exceptionOrNull(); ui { if (e != null) { if (quiet) d.error = null else Log.add("connect: ${e.message}") }; then(e) } }
    }
    fun disconnect(d: Dev) { d.wanted = false; val c = d.client; d.client = null; d.state = St.OFF; d.error = null; save(); pool.execute { c?.close() }; if (d.usb != null) { devices.remove(d); if (cur === d) cur = null } }
    fun forget(d: Dev) { disconnect(d); if (!d.self) devices.remove(d); if (cur === d) cur = devices.firstOrNull { it.on }; save() }
    fun rename(d: Dev, n: String) { d.name = n.trim().take(40); save() }
    /** 새 주소의 기기를 목록에 넣음 (이미 있으면 그것). 연결은 따로 */
    fun add(host: String, port: Int, tag: String = "", label: String = "", tls: Boolean? = null): Dev {
        val o = devices.find { !it.self && ((tag.isNotEmpty() && it.tag == tag) || (it.host == host && it.port == port)) }
        val d = o ?: Dev(java.util.UUID.randomUUID().toString().take(8)).also { it.model = label; devices += it }
        d.host = host; d.port = port; if (tag.isNotEmpty()) d.tag = tag; d.tls = tls; save(); return d
    }

    /* ── 짝짓기 ── */
    /** 다른 폰과 짝짓고 연결까지. 백그라운드에서 부름. 연결 포트는 근처 찾기로 알아냄 */
    fun pairAndConnect(host: String, port: Int, code: String): Dev {
        val guid = AdbPairing.pair(host, port, code, keys); val tag = Regex("^adb-(.+)-\\w{6}$").find(guid)?.groupValues?.get(1) ?: guid.removePrefix("adb-"); Log.add("paired")
        val s = AdbDiscovery(app).use { it.start(AdbDiscovery.Type.CONNECT).await(12_000) { s -> s.host == host || s.serial == tag || s.name == guid } }
            ?: throw AdbException(AdbException.Kind.UNREACHABLE, "paired, but the connect port was not found")
        val made = java.util.concurrent.FutureTask { add(s.host, s.port, s.serial, tls = true) }; ui { made.run() }; val d = made.get(); open(d); return d
    }
    /** 이 휴대폰: 짝짓기 창이 떠 있는 동안 코드로 */
    fun pairSelf(code: String) { me.pair(code); open(self) }

    /* ── USB (실험실) ── */
    fun usbDevices(): List<UsbDevice> = runCatching { UsbLink.devices(app.getSystemService(UsbManager::class.java)) }.getOrDefault(emptyList())
    fun connectUsb(u: UsbDevice) {
        val m = app.getSystemService(UsbManager::class.java); val go = { val d = devices.find { it.usb?.deviceName == u.deviceName } ?: Dev("usb-" + u.deviceName, usb = u).also { it.model = u.productName ?: "USB"; devices += it }; connect(d) { e -> if (e != null) { devices.remove(d); Ui.fail(e) } } }
        if (m.hasPermission(u)) { go(); return }
        val act = app.packageName + ".USB"
        val r = object : BroadcastReceiver() { override fun onReceive(c: Context, i: Intent) { app.unregisterReceiver(this); if (m.hasPermission(u)) go() } }
        androidx.core.content.ContextCompat.registerReceiver(app, r, IntentFilter(act), androidx.core.content.ContextCompat.RECEIVER_NOT_EXPORTED)
        m.requestPermission(u, PendingIntent.getBroadcast(app, 7, Intent(act).setPackage(app.packageName), if (Build.VERSION.SDK_INT >= 31) PendingIntent.FLAG_MUTABLE else 0))
    }
}
