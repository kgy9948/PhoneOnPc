// 기기 하나와의 ADB 연결: 인사 · 인증 · 여러 줄기(stream) 동시에
package com.namulabs.adb

import java.io.Closeable
import java.io.IOException
import java.io.InputStream
import java.io.OutputStream
import java.net.InetSocketAddress
import java.net.Socket
import java.net.SocketTimeoutException
import java.util.ArrayDeque
import java.util.concurrent.ConcurrentHashMap
import java.util.concurrent.atomic.AtomicInteger
import javax.net.ssl.SSLException

/** Carries packets: a socket ([TcpLink]) or USB ([UsbLink]). Reads happen on one thread, writes are serialised by the client. */
interface AdbLink : Closeable {
    val input: InputStream
    val output: OutputStream
    val maxData: Int get() = Packet.MAX_DATA
    /** Time limit for one read, 0 = none. Links that cannot do it ignore it. */
    fun timeout(ms: Int) {}
    /** Wireless debugging asks for TLS after the first packet */
    fun startTls(keys: AdbKeys) { throw AdbException(AdbException.Kind.UNSUPPORTED, "TLS is not possible on this link") }
}

class TcpLink(host: String, port: Int, timeoutMs: Int = 10_000) : AdbLink {
    private var s: Socket = Socket()
    init { try { s.connect(InetSocketAddress(host, port), timeoutMs); s.tcpNoDelay = true; s.keepAlive = true } catch (e: IOException) { runCatching { s.close() }; throw AdbException(AdbException.Kind.UNREACHABLE, "cannot reach $host:$port", e) } }
    override val input: InputStream get() = s.inputStream
    override val output: OutputStream get() = s.outputStream
    override fun timeout(ms: Int) { s.soTimeout = ms }
    override fun startTls(keys: AdbKeys) { s = Tls.wrap(s, keys) }
    override fun close() { runCatching { s.close() } }
}

class AdbClient private constructor(private val link: AdbLink) : Closeable {
    /** "device", "recovery" … */ var state = ""; private set
    /** ro.product.name/model/device as the phone introduced itself */ var info: Map<String, String> = emptyMap(); private set
    var features: Set<String> = emptySet(); private set
    /** The connection is encrypted (wireless debugging). False for the classic "adb tcpip" port and for USB */ var secure = false; private set
    private var version = Packet.VERSION; private var maxData = 4096
    private val streams = ConcurrentHashMap<Int, AdbStream>(); private val ids = AtomicInteger(1)
    private val lock = Any(); private val closing = java.util.concurrent.atomic.AtomicBoolean()
    @Volatile var isClosed = false; private set
    /** Called once, from the reader thread, when the connection ends for any reason. */
    @Volatile var onClosed: ((AdbClient) -> Unit)? = null

    companion object {
        private const val FEATURES = "shell_v2,cmd,stat_v2,ls_v2,fixed_push_mkdir"

        /**
         * Connects over the network: the port of the wireless-debugging page (Android 11+, pair first) or 5555 after "adb tcpip".
         * With [needTls] a phone that answers without encryption is refused before anything is signed: use it for every phone that
         * was reached through wireless debugging before, so that nobody on the network can pretend to be it with the old protocol.
         * [onAskUser] is called when the phone shows its "Allow USB debugging?" window; the call then waits up to [askMs].
         */
        fun connect(host: String, port: Int, keys: AdbKeys, timeoutMs: Int = 10_000, askMs: Int = 60_000, needTls: Boolean = false, onAskUser: () -> Unit = {}) = connect(TcpLink(host, port, timeoutMs), keys, timeoutMs, askMs, needTls, onAskUser)

        fun connect(link: AdbLink, keys: AdbKeys, timeoutMs: Int = 10_000, askMs: Int = 60_000, needTls: Boolean = false, onAskUser: () -> Unit = {}): AdbClient {
            val c = AdbClient(link)
            try { c.hello(keys, timeoutMs, askMs, needTls, onAskUser) } catch (e: Throwable) {
                link.close(); if (e is AdbException) throw e
                if (e is SocketTimeoutException) throw AdbException(AdbException.Kind.TIMEOUT, "no answer", e)
                if (e is IOException) throw AdbException(AdbException.Kind.CLOSED, "the phone closed the connection", e); throw e
            }
            Thread({ c.loop() }, "adb-read").apply { isDaemon = true; start() }
            return c
        }
    }

    private fun send(p: Packet) = synchronized(lock) { if (isClosed) throw AdbException(AdbException.Kind.CLOSED, "connection closed"); link.output.write(p.bytes(version < Packet.VERSION_NO_SUM)); link.output.flush() }

    private fun hello(keys: AdbKeys, timeoutMs: Int, askMs: Int, needTls: Boolean, onAskUser: () -> Unit) {
        link.timeout(timeoutMs)
        // 첫 인사에는 검사합을 넣음 (상대 버전을 아직 모름)
        val hi = Packet(Packet.CNXN, Packet.VERSION, link.maxData, "host::features=$FEATURES".toByteArray())
        synchronized(lock) { link.output.write(hi.bytes(true)); link.output.flush() }
        var tls = false; var signed = 0
        while (true) {
            val p = try { Packet.read(link.input) } catch (e: IOException) {
                // TLS 1.3 은 기기가 우리 열쇠를 거절한 것을 연결한 뒤 첫 읽기에서 알려 줌
                if (tls && e !is SocketTimeoutException && e !is AdbException) throw AdbException(AdbException.Kind.NOT_AUTHORIZED, "the phone does not know this key: pair first", e)
                if (signed > 1 && e is SocketTimeoutException) throw AdbException(AdbException.Kind.NOT_AUTHORIZED, "nobody pressed Allow", e); throw e
            }
            if (needTls && !tls && p.cmd != Packet.STLS) throw AdbException(AdbException.Kind.PROTOCOL, "not encrypted any more")
            when (p.cmd) {
                Packet.STLS -> {
                    if (tls) throw AdbException(AdbException.Kind.PROTOCOL, "second STLS"); tls = true
                    synchronized(lock) { link.output.write(Packet(Packet.STLS, Packet.STLS_VERSION, 0).bytes(true)); link.output.flush() }
                    try { link.startTls(keys) } catch (e: SSLException) { throw AdbException(AdbException.Kind.NOT_AUTHORIZED, "TLS refused: pair first", e) }
                    link.timeout(timeoutMs)
                }
                Packet.AUTH -> {
                    // 열쇠로 서명하는 것은 adb 가 정한 20바이트 값뿐 (다른 것에 서명해 주지 않음)
                    if (p.arg0 != Packet.AUTH_TOKEN || p.data.size != Packet.TOKEN_SIZE) throw AdbException(AdbException.Kind.PROTOCOL, "bad AUTH")
                    val a = if (signed++ == 0) Packet(Packet.AUTH, Packet.AUTH_SIGNATURE, 0, keys.sign(p.data)) else { if (signed > 2) throw AdbException(AdbException.Kind.NOT_AUTHORIZED, "the phone refused the key"); link.timeout(askMs); onAskUser(); Packet(Packet.AUTH, Packet.AUTH_PUBKEY, 0, "${keys.publicText} ${keys.name}\u0000".toByteArray()) }
                    synchronized(lock) { link.output.write(a.bytes(true)); link.output.flush() }
                }
                Packet.CNXN -> {
                    version = minOf(p.arg0, Packet.VERSION); maxData = minOf(p.arg1, link.maxData).coerceIn(256, Packet.MAX_DATA); val b = String(p.data).trimEnd('\u0000').split("::", limit = 2)
                    state = b[0]; info = b.getOrElse(1) { "" }.split(';').mapNotNull { val k = it.indexOf('='); if (k > 0) it.substring(0, k) to it.substring(k + 1) else null }.toMap()
                    features = info["features"].orEmpty().split(',').filter { it.isNotEmpty() }.toSet(); secure = tls; link.timeout(0); return
                }
                else -> throw AdbException(AdbException.Kind.PROTOCOL, "unexpected ${Packet.name(p.cmd)}")
            }
        }
    }

    /** Why the connection ended by itself, null while it lives or after [close]. */
    @Volatile var lost: Throwable? = null; private set
    private fun loop() {
        try {
            while (!isClosed) {
                val p = Packet.read(link.input)
                when (p.cmd) {
                    Packet.OKAY -> streams[p.arg1]?.ready(p.arg0) ?: if (p.arg0 != 0) send(Packet(Packet.CLSE, 0, p.arg0)) else Unit
                    Packet.WRTE -> { val s = streams[p.arg1]; if (s != null && s.remote == p.arg0) s.arrived(p.data) else send(Packet(Packet.CLSE, p.arg1, p.arg0)) }
                    Packet.CLSE -> { val s = streams.remove(p.arg1); s?.ended(refused = p.arg0 == 0 || s.remote == 0) }
                    Packet.OPEN -> send(Packet(Packet.CLSE, 0, p.arg0))   // 기기가 거는 줄기(reverse)는 받지 않음
                }
            }
        } catch (e: Throwable) { if (!isClosed) lost = e } finally { close() }
    }

    /** Opens a service ("shell:…", "sync:", "localabstract:…", "tcp:80"). Blocks until the phone accepts. */
    fun open(service: String, timeoutMs: Long = 15_000): AdbStream {
        val s = AdbStream(this, ids.getAndIncrement(), maxData); streams[s.local] = s
        if (isClosed) { streams.remove(s.local); throw AdbException(AdbException.Kind.CLOSED, "connection closed") }
        try { send(Packet(Packet.OPEN, s.local, 0, (service + "\u0000").toByteArray())); s.awaitOpen(timeoutMs, service) } catch (e: Throwable) { streams.remove(s.local); if (e is AdbException && e.kind == AdbException.Kind.TIMEOUT) close(); throw e }
        return s
    }
    internal fun write(s: AdbStream, d: ByteArray, n: Int) = send(Packet(Packet.WRTE, s.local, s.remote, d, n))
    internal fun ack(s: AdbStream) { if (!isClosed) runCatching { send(Packet(Packet.OKAY, s.local, s.remote)) } }
    internal fun drop(s: AdbStream) { if (streams.remove(s.local) != null && !isClosed && s.remote != 0) runCatching { send(Packet(Packet.CLSE, s.local, s.remote)) } }

    override fun close() {
        // lock 을 기다리지 않음: 끊긴 줄에 쓰다가 막힌 쪽이 lock 을 쥐고 있을 수 있고, 아래의 close 가 그쪽을 풀어 줌
        if (!closing.compareAndSet(false, true)) return; isClosed = true
        link.close(); streams.values.forEach { it.ended(false) }; streams.clear(); onClosed?.invoke(this)
    }
}

/** One service connection. [input] ends when the phone closes it; [output] waits for the phone's confirmation of each packet. */
class AdbStream internal constructor(private val c: AdbClient, internal val local: Int, private val max: Int) : Closeable {
    @Volatile internal var remote = 0
    private val m = Object(); private val q = ArrayDeque<ByteArray>(); private var at = 0
    private var canWrite = false; private var over = false; private var refused = false; private var mine = false
    val isOpen get() = !over

    internal fun ready(id: Int) = synchronized(m) { if (remote == 0) remote = id; canWrite = true; m.notifyAll() }
    internal fun arrived(d: ByteArray) {
        val now = synchronized(m) { if (over) return; if (q.size >= QUEUE * 4) { over = true; q.clear(); m.notifyAll(); throw AdbException(AdbException.Kind.PROTOCOL, "the phone sends without waiting") }; q.add(d); m.notifyAll(); q.size < QUEUE }
        if (now) c.ack(this)   // 줄이 짧으면 바로 '더 보내' (길면 읽는 쪽이 비운 뒤에)
    }
    internal fun ended(refused: Boolean) = synchronized(m) { over = true; if (refused) this.refused = true; m.notifyAll() }
    internal fun awaitOpen(ms: Long, what: String) = synchronized(m) {
        val end = System.nanoTime() + ms * 1_000_000
        while (remote == 0) { if (over) throw if (c.isClosed) AdbException(AdbException.Kind.CLOSED, "connection closed") else AdbException(AdbException.Kind.REMOTE, "the phone refused: ${what.take(60)}"); val left = (end - System.nanoTime()) / 1_000_000; if (left <= 0) throw AdbException(AdbException.Kind.TIMEOUT, "no answer"); m.wait(left) }
    }

    /** Longest wait of one read or write in ms, 0 = no limit. */
    @Volatile var timeoutMs = 0L

    val input: InputStream = object : InputStream() {
        private val one = ByteArray(1)
        override fun read(): Int = if (read(one, 0, 1) < 0) -1 else one[0].toInt() and 0xff
        override fun read(b: ByteArray, off: Int, len: Int): Int {
            if (len == 0) return 0; var n = 0; var ack = false
            synchronized(m) {
                val end = System.nanoTime() + timeoutMs * 1_000_000
                while (q.isEmpty()) { if (over) { if (mine || !c.isClosed) return -1; throw AdbException(AdbException.Kind.CLOSED, "connection closed") }; if (timeoutMs == 0L) m.wait() else { val left = (end - System.nanoTime()) / 1_000_000; if (left <= 0) throw AdbException(AdbException.Kind.TIMEOUT, "no data"); m.wait(left) } }
                val d = q.peek()!!; n = minOf(len, d.size - at); d.copyInto(b, off, at, at + n); at += n
                if (at == d.size) { ack = q.size == QUEUE && !over; q.poll(); at = 0 }
            }
            if (ack) c.ack(this@AdbStream); return n
        }
        override fun available() = synchronized(m) { q.sumOf { it.size } - at }
        override fun close() = this@AdbStream.close()
    }
    val output: OutputStream = object : OutputStream() {
        override fun write(b: Int) = write(byteArrayOf(b.toByte()), 0, 1)
        override fun write(b: ByteArray, off: Int, len: Int) {
            var o = off; val end = off + len
            while (o < end) {
                val n = minOf(max, end - o); await(); c.write(this@AdbStream, if (o == 0) b else b.copyOfRange(o, o + n), n); o += n
            }
        }
        private fun await() = synchronized(m) {
            val end = System.nanoTime() + timeoutMs * 1_000_000
            while (!canWrite) { if (over) throw AdbException(AdbException.Kind.CLOSED, "stream closed"); if (timeoutMs == 0L) m.wait() else { val left = (end - System.nanoTime()) / 1_000_000; if (left <= 0) throw AdbException(AdbException.Kind.TIMEOUT, "the phone does not read"); m.wait(left) } }
            if (over) throw AdbException(AdbException.Kind.CLOSED, "stream closed"); canWrite = false
        }
        override fun close() = this@AdbStream.close()
    }
    override fun close() { synchronized(m) { if (!over) { over = true; mine = true; q.clear(); m.notifyAll() } }; c.drop(this) }

    private companion object { const val QUEUE = 16 }
}
