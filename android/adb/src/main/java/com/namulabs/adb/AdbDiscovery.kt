// 같은 네트워크(와 이 휴대폰 자신)의 무선 디버깅 찾기 (mDNS, NsdManager)
package com.namulabs.adb

import android.content.Context
import android.net.nsd.NsdManager
import android.net.nsd.NsdServiceInfo
import android.os.Build
import java.io.Closeable
import java.net.Inet4Address
import java.net.InetAddress
import java.net.NetworkInterface
import java.util.concurrent.ConcurrentHashMap
import java.util.concurrent.Executors
import java.util.concurrent.TimeUnit

class AdbDiscovery(ctx: Context) : Closeable {
    /** [local] = this very phone */
    data class Service(val name: String, val type: Type, val host: String, val port: Int, val local: Boolean) {
        /** Serial number inside "adb-SERIAL-xxxxxx" */
        val serial: String get() = Regex("^adb-(.+)-\\w{6}$").find(name)?.groupValues?.get(1) ?: name.removePrefix("adb-")
    }
    enum class Type(val dns: String) {
        /** The open "pair with code / QR" window */ PAIRING("_adb-tls-pairing._tcp"),
        /** Wireless debugging is on (Android 11+) */ CONNECT("_adb-tls-connect._tcp"),
        /** Classic "adb tcpip" */ CLASSIC("_adb._tcp"),
    }

    private val nsd = ctx.applicationContext.getSystemService(Context.NSD_SERVICE) as NsdManager
    private val found = ConcurrentHashMap<String, Service>(); private val listeners = ArrayList<NsdManager.DiscoveryListener>(); private val watches = ConcurrentHashMap<String, Any>()
    private val work = Executors.newSingleThreadExecutor { Thread(it, "adb-nsd").apply { isDaemon = true } }
    /** 닫은 뒤에도 시스템이 마지막 알림을 보내므로, 그때 거절 예외가 앱을 죽이지 않게 */
    private val safe = java.util.concurrent.Executor { r -> try { work.execute(r) } catch (_: java.util.concurrent.RejectedExecutionException) { } }
    private val changed = Object(); @Volatile private var open = false

    val services: List<Service> get() = found.values.sortedBy { it.name }
    /** Called on a background thread whenever [services] changes. */
    @Volatile var onChange: (List<Service>) -> Unit = {}

    @Synchronized fun start(vararg types: Type = Type.entries.toTypedArray()): AdbDiscovery {
        if (open) return this; open = true
        for (t in types) {
            val l = object : NsdManager.DiscoveryListener {
                override fun onDiscoveryStarted(s: String?) {}
                override fun onDiscoveryStopped(s: String?) {}
                override fun onStartDiscoveryFailed(s: String?, e: Int) { synchronized(listeners) { listeners.remove(this) } }
                override fun onStopDiscoveryFailed(s: String?, e: Int) {}
                override fun onServiceFound(i: NsdServiceInfo) { if (open) safe.execute { resolve(i, t) } }
                override fun onServiceLost(i: NsdServiceInfo) { val k = t.dns + "/" + i.serviceName; unwatch(k); if (found.remove(k) != null) tell() }
            }
            runCatching { nsd.discoverServices(t.dns, NsdManager.PROTOCOL_DNS_SD, l) }.onSuccess { synchronized(listeners) { listeners.add(l) } }
        }
        return this
    }
    private fun tell() { synchronized(changed) { changed.notifyAll() }; runCatching { onChange(services) } }

    private fun put(i: NsdServiceInfo, t: Type, k: String) {
        val all = if (Build.VERSION.SDK_INT >= 34) i.hostAddresses else listOfNotNull(@Suppress("DEPRECATION") i.host)
        val a = all.firstOrNull { it is Inet4Address } ?: all.firstOrNull() ?: return; if (i.port <= 0) return
        val s = Service(i.serviceName, t, a.hostAddress?.substringBefore('%') ?: return, i.port, all.any(::isMine)); if (found.put(k, s) != s) tell()
    }
    private fun resolve(i: NsdServiceInfo, t: Type) {
        if (!open) return; val k = t.dns + "/" + i.serviceName
        if (Build.VERSION.SDK_INT >= 34) {
            unwatch(k); val cb = object : NsdManager.ServiceInfoCallback {
                override fun onServiceInfoCallbackRegistrationFailed(e: Int) { watches.remove(k) }
                override fun onServiceUpdated(s: NsdServiceInfo) = put(s, t, k)   // 포트가 바뀌어도 새로 알려 줌
                override fun onServiceLost() { if (found.remove(k) != null) tell() }
                override fun onServiceInfoCallbackUnregistered() {}
            }
            watches[k] = cb; runCatching { nsd.registerServiceInfoCallback(i, safe, cb) }; return
        }
        // 옛 방식은 한 번에 하나씩만 물어볼 수 있음 → 차례로, 바쁘면 다시
        repeat(6) {
            val gate = Object(); var end = false; var busy = false
            @Suppress("DEPRECATION") val r = runCatching {
                nsd.resolveService(i, object : NsdManager.ResolveListener {
                    override fun onResolveFailed(s: NsdServiceInfo?, e: Int) = synchronized(gate) { busy = e == NsdManager.FAILURE_ALREADY_ACTIVE; end = true; gate.notifyAll() }
                    override fun onServiceResolved(s: NsdServiceInfo) { put(s, t, k); synchronized(gate) { end = true; gate.notifyAll() } }
                })
            }
            if (r.isFailure) return; synchronized(gate) { if (!end) gate.wait(5000) }; if (!busy || !open) return; Thread.sleep(300)
        }
    }
    private fun unwatch(k: String) { val w = watches.remove(k) ?: return; if (Build.VERSION.SDK_INT >= 34) runCatching { nsd.unregisterServiceInfoCallback(w as NsdManager.ServiceInfoCallback) } }

    /** Waits until a service fits, or null after [timeoutMs]. Call [start] first. */
    fun await(timeoutMs: Long, fits: (Service) -> Boolean): Service? {
        val end = System.nanoTime() + TimeUnit.MILLISECONDS.toNanos(timeoutMs)
        synchronized(changed) { while (true) { services.firstOrNull(fits)?.let { return it }; val left = TimeUnit.NANOSECONDS.toMillis(end - System.nanoTime()); if (left <= 0) return null; changed.wait(left) } }
    }
    @Synchronized override fun close() {
        if (!open) return; open = false
        synchronized(listeners) { listeners.forEach { runCatching { nsd.stopServiceDiscovery(it) } }; listeners.clear() }; watches.keys.toList().forEach(::unwatch); work.shutdown(); found.clear(); synchronized(changed) { changed.notifyAll() }
    }

    companion object {
        /** Is this address one of this phone's own? */
        fun isMine(a: InetAddress): Boolean = a.isLoopbackAddress || runCatching { NetworkInterface.getByInetAddress(a) != null }.getOrDefault(false)
    }
}
