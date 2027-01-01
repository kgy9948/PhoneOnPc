// 이 휴대폰 자신을 자기 무선 디버깅으로 다루기 (Android 11+): 켜기 · 짝짓기 · 포트 찾기 · 끊기면 다시
package com.namulabs.adb

import android.Manifest
import android.content.Context
import android.content.pm.PackageManager
import android.os.Build
import android.provider.Settings
import java.io.Closeable
import java.util.concurrent.locks.ReentrantLock
import kotlin.concurrent.withLock

/**
 * All calls block: use them off the main thread. One instance per app is enough.
 *
 *  1. first time: the user opens "Pair device with pairing code" and types the code into your app → [pair]
 *  2. [client] gives a live connection whenever you need one; it finds the port again after it changed
 *  3. once connected, [allowRestart] lets the app switch wireless debugging on by itself later (it turns off at reboot)
 */
class AdbSelf(context: Context, val keys: AdbKeys) : Closeable {
    private val ctx = context.applicationContext; private val prefs = ctx.getSharedPreferences("adb-self", Context.MODE_PRIVATE); private val lock = ReentrantLock()
    @Volatile private var live: AdbClient? = null
    val connected: Boolean get() = live?.isClosed == false

    /** Wireless debugging needs Android 11. */
    val supported: Boolean get() = Build.VERSION.SDK_INT >= 30
    /** null = the system does not tell */
    val enabled: Boolean? get() = runCatching { Settings.Global.getInt(ctx.contentResolver, WIFI, 0) == 1 }.getOrNull()
    val developerOptions: Boolean get() = runCatching { Settings.Global.getInt(ctx.contentResolver, Settings.Global.DEVELOPMENT_SETTINGS_ENABLED, 0) == 1 }.getOrDefault(false)
    val canEnable: Boolean get() = ctx.checkSelfPermission(Manifest.permission.WRITE_SECURE_SETTINGS) == PackageManager.PERMISSION_GRANTED
    /** Switches wireless debugging on. Works after [allowRestart], on a Wi-Fi network the user already allowed. */
    fun enable(): Boolean = canEnable && runCatching { Settings.Global.putInt(ctx.contentResolver, WIFI, 1) }.getOrDefault(false)
    fun disable(): Boolean = canEnable && runCatching { Settings.Global.putInt(ctx.contentResolver, WIFI, 0) }.getOrDefault(false)

    /** Was this phone paired with this app before? (The user can still remove it in the settings.) */
    val paired: Boolean get() = prefs.getBoolean("paired", false)

    /** Waits for the open pairing window of this phone and returns its port, null if none appears. */
    fun pairingPort(timeoutMs: Long = 60_000): Int? = AdbDiscovery(ctx).use { it.start(AdbDiscovery.Type.PAIRING).await(timeoutMs) { s -> s.local }?.port }
    /** Pairs with the code shown on this phone; the window must stay open. [port] is looked up when not given. */
    fun pair(code: String, port: Int? = null) {
        val p = port ?: pairingPort(15_000) ?: throw AdbException(AdbException.Kind.UNREACHABLE, "no open pairing window")
        AdbPairing.pair(LOCAL, p, code, keys); prefs.edit().putBoolean("paired", true).apply()
    }

    /** The live connection, or a new one. Kinds: UNREACHABLE = wireless debugging is off, NOT_AUTHORIZED = pair (again) first. */
    fun client(findMs: Long = 8_000): AdbClient = lock.withLock {
        live?.let { if (!it.isClosed) return it }; var last: AdbException? = null
        fun attempt(port: Int): AdbClient? = try { AdbClient.connect(LOCAL, port, keys, 5_000, 1, needTls = port != 5555).also { live = it; prefs.edit().putInt("port", port).putBoolean("paired", true).apply() } } catch (e: AdbException) { if (last?.kind != AdbException.Kind.NOT_AUTHORIZED) last = e; null }
        // ① 지난번 포트 ② 꺼져 있고 켤 수 있으면 켜기 ③ 지금 포트를 찾기 ④ 'adb tcpip 5555' 로 열어 둔 포트
        prefs.getInt("port", 0).let { if (it > 0) attempt(it)?.let { c -> return c } }
        if (enabled == false) enable()
        if (supported) AdbDiscovery(ctx).use { d -> val s = d.start(AdbDiscovery.Type.CONNECT).await(findMs) { it.local }; if (s != null) attempt(s.port)?.let { c -> return c } }
        if (last?.kind != AdbException.Kind.NOT_AUTHORIZED) attempt(5555)?.let { c -> return c }
        throw last ?: AdbException(AdbException.Kind.UNREACHABLE, "wireless debugging is off")
    }
    /** Gives this app WRITE_SECURE_SETTINGS (it must be in the manifest) so that [enable] works from now on. Ask the user first. */
    fun allowRestart(): Boolean { client().sh("pm grant --user 0 ${ctx.packageName} ${Manifest.permission.WRITE_SECURE_SETTINGS}"); return canEnable }

    @Volatile private var keeper: Thread? = null
    /** Keeps a connection alive in the background until [close]/[stopKeeping]; [onState] tells true/false. Waits longer after each failure. */
    fun keep(onState: (Boolean) -> Unit = {}) {
        if (keeper != null) return
        keeper = Thread({ var wait = 1_000L; try { while (keeper === Thread.currentThread()) { val c = try { client() } catch (e: AdbException) { null }; if (c != null) { wait = 1_000; onState(true); val gate = Object(); c.onClosed = { synchronized(gate) { gate.notifyAll() } }; synchronized(gate) { while (!c.isClosed) gate.wait(30_000) }; onState(false) }; Thread.sleep(wait); wait = minOf(wait * 2, 60_000) } } catch (_: InterruptedException) { } }, "adb-keep").apply { isDaemon = true; start() }
    }
    fun stopKeeping() { val k = keeper; keeper = null; k?.interrupt() }
    override fun close() { stopKeeping(); live?.close(); live = null }

    private companion object { const val WIFI = "adb_wifi_enabled"; const val LOCAL = "127.0.0.1" }
}
