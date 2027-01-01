package com.namulabs.adb

import java.io.ByteArrayOutputStream
import java.net.InetAddress
import java.net.ServerSocket
import java.net.Socket
import java.nio.ByteBuffer
import java.nio.ByteOrder
import java.util.concurrent.ConcurrentHashMap
import java.util.concurrent.LinkedBlockingQueue
import javax.crypto.Cipher
import javax.net.ssl.SSLSocket
import kotlin.concurrent.thread

/** 시험용 가짜 기기: adbd 의 인사 · 인증 · TLS · 셸 · 파일 · 설치 세션을 흉내 냄 */
class FakePhone(private val known: Set<String> = emptySet(), private val tls: Boolean = false, private val allow: Boolean = true, private val v2: Boolean = true, private val token: Int = 20) : AutoCloseable {
    private val server = ServerSocket(0, 8, InetAddress.getLoopbackAddress()); val port get() = server.localPort
    val asked = LinkedBlockingQueue<String>(); val files = ConcurrentHashMap<String, ByteArray>(); val commands = LinkedBlockingQueue<String>(); val sessions = ConcurrentHashMap<Int, MutableMap<String, ByteArray>>(); @Volatile var installed: Map<String, ByteArray>? = null
    @Volatile var error: Throwable? = null; private val socks = ArrayList<Socket>(); private val me = AdbKeys.loadOrCreate(createTempDir("phone"), "phone")
    init { thread(isDaemon = true) { while (true) { val s = try { server.accept() } catch (_: Exception) { break }; synchronized(socks) { socks.add(s) }; thread(isDaemon = true) { try { talk(s) } catch (e: java.io.IOException) { } catch (e: Throwable) { error = e } finally { s.close() } } } } }
    override fun close() { server.close(); drop() }
    /** 말없이 사라진 기기 흉내: 연결은 그대로인데 더 읽지도 답하지도 않음 */
    @Volatile var mute = false
    /** 우리에게 온 서명의 수 */ val signed = java.util.concurrent.atomic.AtomicInteger(); /** 꾸며 낸 파일 이름 · 길이 */ @Volatile var extraNames: List<String> = emptyList(); @Volatile var badData: Int? = null; @Volatile var badName: Int? = null
    fun drop() = synchronized(socks) { socks.forEach { runCatching { it.close() } }; socks.clear() }

    private fun serverTls(s: Socket): SSLSocket = (Tls.context(me).socketFactory.createSocket(s, "phone", s.port, true) as SSLSocket).apply { useClientMode = false; enabledProtocols = arrayOf("TLSv1.3"); needClientAuth = true; startHandshake() }

    private class St(val remote: Int) { val q = LinkedBlockingQueue<ByteArray>(); val ok = java.util.concurrent.Semaphore(0); @Volatile var open = true }
    private fun talk(sock: Socket) {
        var s = sock; var i = s.inputStream; var o = s.outputStream; val w = Any(); fun send(p: Packet) = synchronized(w) { o.write(p.bytes(true)); o.flush() }
        val hi = Packet.read(i); check(hi.cmd == Packet.CNXN && String(hi.data).startsWith("host::"))
        if (tls) {
            send(Packet(Packet.STLS, Packet.STLS_VERSION, 0)); check(Packet.read(i).cmd == Packet.STLS); val t = serverTls(s); s = t; i = t.inputStream; o = t.outputStream
            val pub = java.util.Base64.getEncoder().encodeToString(AdbKeys.encode(t.session.peerCertificates[0].publicKey as java.security.interfaces.RSAPublicKey)); if (pub !in known) { t.close(); return }
        } else {
            val token = ByteArray(token) { (it * 7).toByte() }; send(Packet(Packet.AUTH, 1, 0, token)); val a = Packet.read(i); check(a.arg0 == Packet.AUTH_SIGNATURE); signed.incrementAndGet()
            val good = known.any { k -> val raw = java.util.Base64.getDecoder().decode(k); val n = java.math.BigInteger(1, raw.copyOfRange(8, 264).reversedArray()); val pk = java.security.KeyFactory.getInstance("RSA").generatePublic(java.security.spec.RSAPublicKeySpec(n, java.math.BigInteger.valueOf(65537))); runCatching { Cipher.getInstance("RSA/ECB/PKCS1Padding").run { init(Cipher.DECRYPT_MODE, pk); doFinal(a.data) } }.getOrNull()?.takeLast(20)?.toByteArray().contentEquals(token) }
            if (!good) { send(Packet(Packet.AUTH, 1, 0, token)); val k = Packet.read(i); check(k.arg0 == Packet.AUTH_PUBKEY); asked.add(String(k.data).trimEnd('\u0000')); if (!allow) { Thread.sleep(3000); return } }
        }
        send(Packet(Packet.CNXN, Packet.VERSION, 65_536, "device::ro.product.name=fake;ro.product.model=Fake One;features=${if (v2) "shell_v2,cmd,stat_v2,ls_v2" else "x"}".toByteArray()))
        val st = ConcurrentHashMap<Int, St>(); var next = 100
        while (true) {
            val p = Packet.read(i); while (mute) Thread.sleep(50)
            when (p.cmd) {
                Packet.OPEN -> { val id = next++; val x = St(p.arg0); st[id] = x; val svc = String(p.data).trimEnd('\u0000'); if (svc.startsWith("nope")) { send(Packet(Packet.CLSE, 0, p.arg0)); st.remove(id) } else { send(Packet(Packet.OKAY, id, p.arg0)); thread(isDaemon = true) { try { serve(svc, In(x) { send(Packet(Packet.OKAY, id, x.remote)) }) { d -> var k = 0; while (k < d.size) { val n = minOf(65_536, d.size - k); send(Packet(Packet.WRTE, id, x.remote, d.copyOfRange(k, k + n))); k += n; check(x.ok.tryAcquire(10, java.util.concurrent.TimeUnit.SECONDS)) { "no OKAY" } } } } catch (_: java.io.IOException) { } catch (e: Throwable) { error = e }; if (st.remove(id) != null) runCatching { send(Packet(Packet.CLSE, id, x.remote)) } } } }
                Packet.WRTE -> { val x = st[p.arg1]; if (x != null) { if (x.q.isNotEmpty()) error = IllegalStateException("WRTE before OKAY"); x.q.add(p.data) } }
                Packet.OKAY -> st[p.arg1]?.ok?.release(); Packet.CLSE -> st.remove(p.arg1)?.let { it.open = false; it.q.add(Packet.NONE); it.ok.release(1000) }
            }
        }
    }
    private class In(val x: St, val ack: () -> Unit) : java.io.InputStream() {
        private var d = ByteArray(0); private var at = 0
        override fun read(): Int { val b = ByteArray(1); return if (read(b, 0, 1) < 0) -1 else b[0].toInt() and 0xff }
        override fun read(b: ByteArray, off: Int, len: Int): Int { while (at == d.size) { if (!x.open && x.q.isEmpty()) return -1; val n = x.q.take(); if (n.isEmpty()) return -1; d = n; at = 0; ack() }; val n = minOf(len, d.size - at); d.copyInto(b, off, at, at + n); at += n; return n }
    }
    private fun serve(svc: String, i: java.io.InputStream, out: (ByteArray) -> Unit) {
        fun le(vararg v: Int) = ByteBuffer.allocate(v.size * 4).order(ByteOrder.LITTLE_ENDIAN).also { b -> v.forEach(b::putInt) }.array()
            fun pk(id: Int, d: ByteArray) = out(byteArrayOf(id.toByte()) + le(d.size) + d)
        when {
            svc.startsWith("shell,v2") -> {
                val cmd = svc.substringAfter(':'); commands.add(cmd)
                when {
                    cmd == "cat" -> { while (true) { val id = i.read(); if (id < 0) return; val n = i.int32(); val d = i.exact(n); if (id == 4) break; if (id == 0) pk(1, d) }; pk(3, byteArrayOf(0)) }
                    cmd == "fail" -> { pk(1, "some".toByteArray()); pk(2, "bad thing\n".toByteArray()); pk(3, byteArrayOf(42)) }
                    cmd == "big" -> { repeat(200) { pk(1, ByteArray(50_000) { k -> (k + it).toByte() }) }; pk(3, byteArrayOf(0)) }
                    cmd.startsWith("getprop") -> { pk(1, "35\n".toByteArray()); pk(3, byteArrayOf(0)) }
                    "install-create" in cmd -> { sessions[77] = java.util.TreeMap(); pk(1, "Success: created install session [77]\n".toByteArray()); pk(3, byteArrayOf(0)) }
                    "install-commit" in cmd -> { val a = sessions.remove(77)!!; if (a.keys.any { "bad" in it }) { pk(2, "Failure [INSTALL_FAILED_INVALID_APK: split bad]\n".toByteArray()); pk(3, byteArrayOf(1)) } else { installed = a; pk(1, "Success\n".toByteArray()); pk(3, byteArrayOf(0)) } }
                    "install-abandon" in cmd -> { sessions.clear(); pk(1, "Success\n".toByteArray()); pk(3, byteArrayOf(0)) }
                    else -> { pk(1, "ran $cmd".toByteArray()); pk(3, byteArrayOf(0)) }
                }
            }
            svc.startsWith("shell:(") -> { commands.add(svc); out("hi\r\n\r\n@@adb-exit=9\r\n".toByteArray()) }
            svc.startsWith("exec:cmd package install-write") -> { val m = Regex("-S (\\d+) (\\d+) (\\S+) -").find(svc)!!; val d = i.exact(m.groupValues[1].toInt()); sessions[m.groupValues[2].toInt()]!![m.groupValues[3]] = d; out("Success: streamed ${d.size} bytes\n".toByteArray()) }
            svc == "sync:" -> while (true) {
                val id = String(i.exact(4)); val a = i.exact(i.int32())
                when (id) {
                    "SEND" -> { val path = String(a).substringBeforeLast(','); if (path.startsWith("/system")) { out("FAIL".toByteArray() + le(21) + "Read-only file system".toByteArray()); return }; val b = ByteArrayOutputStream(); while (true) { val t = String(i.exact(4)); val n = i.int32(); if (t == "DONE") break; check(t == "DATA"); b.write(i.exact(n)) }; files[path] = b.toByteArray(); out("OKAY".toByteArray() + le(0)) }
                    "RECV" -> if (badData != null) { out("DATA".toByteArray() + le(badData!!) + ByteArray(8)); return } else { val f = files[String(a)]; if (f == null) out("FAIL".toByteArray() + le(6) + "nofile".toByteArray()) else { f.toList().chunked(65_536).forEach { out("DATA".toByteArray() + le(it.size) + it.toByteArray()) }; out("DONE".toByteArray() + le(0)) } }
                    "LIS2" -> { extraNames.forEach { k -> val n = k.toByteArray(); out("DNT2".toByteArray() + ByteBuffer.allocate(72).order(ByteOrder.LITTLE_ENDIAN).putInt(20, 0x81A4).putInt(68, badName ?: n.size).array() + n) }; files.forEach { (k, v) -> val n = k.substringAfterLast('/').toByteArray(); out("DNT2".toByteArray() + ByteBuffer.allocate(72).order(ByteOrder.LITTLE_ENDIAN).putInt(20, 0x81A4).putLong(36, v.size.toLong()).putLong(52, 1234).putInt(68, n.size).array() + n) }; out("DONE".toByteArray() + ByteArray(72)) }
                    "STA2" -> { val f = files[String(a)]; out("STA2".toByteArray() + ByteBuffer.allocate(68).order(ByteOrder.LITTLE_ENDIAN).putInt(0, if (f == null) 2 else 0).putInt(20, 0x81A4).putLong(36, (f?.size ?: 0).toLong()).putLong(52, 99).array()) }
                    "QUIT" -> return
                }
            }
            svc == "echo:" -> { val b = ByteArray(4096); while (true) { val n = i.read(b); if (n < 0) return; out(b.copyOf(n)) } }
        }
    }

    /** 짝짓기 창 흉내: 코드가 맞으면 상대의 공개 열쇠를 돌려줌 */
    class Pairing(private val code: String) : AutoCloseable {
        private val server = ServerSocket(0, 1, InetAddress.getLoopbackAddress()); val port get() = server.localPort; val got = LinkedBlockingQueue<String>(); private val me = AdbKeys.loadOrCreate(createTempDir("pair"), "phone")
        init { thread(isDaemon = true) { try { while (true) server.accept().use { s -> try { val t = (Tls.context(me).socketFactory.createSocket(s, "phone", s.port, true) as SSLSocket).apply { useClientMode = false; enabledProtocols = arrayOf("TLSv1.3"); needClientAuth = true; startHandshake() }; val r = AdbPairing.exchange(t, code.toByteArray(), false, AdbPairing.info(1, "adb-FAKE-abcdef".toByteArray())); got.add(String(r, 1, r.size - 1).substringBefore('\u0000')) } catch (e: Exception) { got.add("ERR " + e.javaClass.simpleName) } } } catch (_: Exception) { } } }
        override fun close() = server.close()
    }
}
