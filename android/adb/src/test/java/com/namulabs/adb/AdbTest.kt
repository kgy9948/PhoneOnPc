package com.namulabs.adb

import org.junit.Assert.*
import org.junit.Test
import java.io.ByteArrayInputStream
import java.io.ByteArrayOutputStream
import java.io.File
import java.math.BigInteger
import java.util.concurrent.TimeUnit
import javax.crypto.Cipher
import kotlin.concurrent.thread

@Suppress("DEPRECATION") internal fun createTempDir(n: String): File = java.nio.file.Files.createTempDirectory("adbtest-$n").toFile().also { it.deleteOnExit() }
private val keys by lazy { AdbKeys.loadOrCreate(createTempDir("keys"), "my phone") }
private fun kind(f: () -> Unit): AdbException.Kind? = try { f(); null } catch (e: AdbException) { e.kind }

class AdbTest {
    @Test fun spake2BothSidesAgree() {
        val a = "adb pair client\u0000".toByteArray(); val b = "adb pair server\u0000".toByteArray()
        repeat(3) { val c = Spake2(true, a, b, "123456".toByteArray()); val s = Spake2(false, b, a, "123456".toByteArray()); assertEquals(32, c.message.size); assertArrayEquals(c.process(s.message), s.process(c.message)); assertEquals(64, c.process(s.message)!!.size) }
        val c = Spake2(true, a, b, "123456".toByteArray()); val s = Spake2(false, b, a, "123457".toByteArray()); assertFalse(c.process(s.message)!!.contentEquals(s.process(c.message)!!)); assertNull(c.process(ByteArray(31))); assertNull(c.process(ByteArray(32) { -1 }))
    }
    @Test fun ed25519Arithmetic() {
        val l = BigInteger.ONE.shiftLeft(252) + BigInteger("27742317777372353535851937790883648493"); val one = Spake2.Point.ZERO.encode()
        for (p in listOf(Spake2.B, Spake2.M, Spake2.N)) { assertArrayEquals("order", one, (p * (if (p === Spake2.B) l else l.shiftLeft(3))).encode()); assertArrayEquals(p.encode(), Spake2.Point.decode(p.encode())!!.encode()); assertArrayEquals(one, (p + -p).encode()) }
        // RFC 8032 시험 1: 비밀 열쇠 9d61… 의 공개 열쇠
        val h = java.security.MessageDigest.getInstance("SHA-512").digest(Spake2.hex("9d61b19deffd5a60ba844af492ec2cc44449c5697b326919703bac031cae7f60")).copyOf(32); h[0] = (h[0].toInt() and 248).toByte(); h[31] = (h[31].toInt() and 127 or 64).toByte()
        assertArrayEquals(Spake2.hex("d75a980182b10ab7d54bfed3c964073a0ee172f3daa62325af021a68f707511a"), (Spake2.B * BigInteger(1, h.reversedArray())).encode())
    }
    @Test fun hkdfVector() = assertArrayEquals(Spake2.hex("8da4e775a563c18f715f802a063c5a31b8a11f5c5ee1879ec3454e5f3c738d2d9d201395faa4b61a96c8"), AdbPairing.hkdf(ByteArray(22) { 0x0b }, ByteArray(0), 42))
    @Test fun keyFormat() {
        val d = createTempDir("k"); val k = AdbKeys.loadOrCreate(d, "a b\nc한"); assertEquals("abc", k.name); assertEquals(k.publicText, AdbKeys.loadOrCreate(d, "x").publicText); assertEquals(listOf("adbkey.p8"), d.list()!!.toList())
        val b = java.nio.ByteBuffer.wrap(java.util.Base64.getDecoder().decode(k.publicText)).order(java.nio.ByteOrder.LITTLE_ENDIAN); assertEquals(524, b.capacity()); assertEquals(64, b.int); val inv = b.int; val n = ByteArray(256).also(b::get); val rr = ByteArray(256).also(b::get); assertEquals(65537, b.int)
        val m = BigInteger(1, n.reversedArray()); assertEquals(k.publicKey.modulus, m); assertEquals(-1, m.toInt() * inv); assertEquals(BigInteger.ONE.shiftLeft(4096).mod(m), BigInteger(1, rr.reversedArray()))
        val t = ByteArray(20) { it.toByte() }; val open = Cipher.getInstance("RSA/ECB/PKCS1Padding").run { init(Cipher.DECRYPT_MODE, k.publicKey); doFinal(k.sign(t)) }; assertEquals(35, open.size); assertArrayEquals(t, open.copyOfRange(15, 35))
        k.certificate.verify(k.publicKey); k.certificate.checkValidity(); assertEquals(k.publicKey, k.certificate.publicKey); assertEquals(16, k.fingerprint.split(":").size)
        File(d, "adbkey.p8").writeText("broken"); assertNotEquals(k.publicText, AdbKeys.loadOrCreate(d, "x").publicText)
    }
    @Test fun packets() {
        val p = Packet(Packet.WRTE, 1, 2, "hello".toByteArray()); val r = Packet.read(ByteArrayInputStream(p.bytes(true))); assertEquals("WRTE", Packet.name(r.cmd)); assertEquals("hello", String(r.data)); val b = p.bytes(true); b[20] = 0; assertEquals(AdbException.Kind.PROTOCOL, kind { Packet.read(ByteArrayInputStream(b)) })
        val big = p.bytes(true); big[15] = 0x7f; assertEquals(AdbException.Kind.PROTOCOL, kind { Packet.read(ByteArrayInputStream(big)) })
    }
    @Test fun pairing() {
        FakePhone.Pairing("424242").use { f -> assertEquals("adb-FAKE-abcdef", AdbPairing.pair("127.0.0.1", f.port, " 424242 ", keys)); assertEquals("${keys.publicText} ${keys.name}", f.got.poll(5, TimeUnit.SECONDS)) }
        FakePhone.Pairing("424242").use { f -> assertEquals(AdbException.Kind.WRONG_CODE, kind { AdbPairing.pair("127.0.0.1", f.port, "000000", keys) }); assertTrue(f.got.poll(5, TimeUnit.SECONDS)!!.startsWith("ERR")) }
        assertEquals(AdbException.Kind.UNREACHABLE, kind { AdbPairing.pair("127.0.0.1", 1, "1", keys, 2000) })
    }
    @Test fun authKnownAsksNobody() = FakePhone(setOf(keys.publicText)).use { f -> var asked = false; AdbClient.connect("127.0.0.1", f.port, keys) { asked = true }.use { c -> assertFalse(asked); assertEquals("device", c.state); assertEquals("Fake One", c.info["ro.product.model"]); assertTrue("shell_v2" in c.features) }; assertNull(f.error) }
    @Test fun authNewAsks() { FakePhone().use { f -> var asked = false; AdbClient.connect("127.0.0.1", f.port, keys) { asked = true }.close(); assertTrue(asked); assertEquals("${keys.publicText} ${keys.name}", f.asked.poll()) }; FakePhone(allow = false).use { f -> assertEquals(AdbException.Kind.NOT_AUTHORIZED, kind { AdbClient.connect("127.0.0.1", f.port, keys, askMs = 500) }) } }
    @Test fun tls() { FakePhone(setOf(keys.publicText), tls = true).use { f -> AdbClient.connect("127.0.0.1", f.port, keys).use { c -> assertEquals("ran x", c.sh("x")) }; assertNull(f.error) }; FakePhone(tls = true).use { f -> assertEquals(AdbException.Kind.NOT_AUTHORIZED, kind { AdbClient.connect("127.0.0.1", f.port, keys) }) } }
    /** 암호화로 만나던 기기를 흉내 내는 상대에게는 서명해 주지 않음 */
    @Test fun noDowngrade() = FakePhone(setOf(keys.publicText)).use { f ->
        val e = runCatching { AdbClient.connect("127.0.0.1", f.port, keys, needTls = true) }.exceptionOrNull() as AdbException
        assertEquals(AdbException.Kind.PROTOCOL, e.kind); assertEquals("not encrypted any more", e.message); Thread.sleep(200); assertEquals("nothing was signed", 0, f.signed.get())
        AdbClient.connect("127.0.0.1", f.port, keys).use { c -> assertFalse(c.secure) }; assertEquals(1, f.signed.get())
    }
    @Test fun tlsIsKnown() = FakePhone(setOf(keys.publicText), tls = true).use { f -> AdbClient.connect("127.0.0.1", f.port, keys, needTls = true).use { c -> assertTrue(c.secure); assertEquals("ran x", c.sh("x")) } }
    /** adb 의 20바이트 값이 아닌 것에는 서명하지 않음 */
    @Test fun signsOnlyTokens() { for (n in listOf(0, 19, 21, 200)) FakePhone(setOf(keys.publicText), token = n).use { f -> assertEquals(AdbException.Kind.PROTOCOL, kind { AdbClient.connect("127.0.0.1", f.port, keys) }); assertEquals(0, f.signed.get()) } }
    /** 꾸며 낸 이름과 길이 */
    @Test fun lyingPhone() = FakePhone(setOf(keys.publicText)).use { f -> AdbClient.connect("127.0.0.1", f.port, keys).use { c ->
        f.extraNames = listOf("../../up", "/etc/x", "a/b", "ok.txt", "..", "."); c.sync().use { s -> assertEquals(listOf("ok.txt"), s.list("/sdcard").map { it.name }) }
        for (n in listOf(-1, Int.MIN_VALUE, Int.MAX_VALUE)) { f.badData = n; assertEquals("data $n", AdbException.Kind.PROTOCOL, kind { c.pull("/sdcard/a", java.io.ByteArrayOutputStream()) }); f.badName = n; assertEquals("name $n", AdbException.Kind.PROTOCOL, kind { c.sync().use { it.list("/sdcard") } }) }
    } }
    @Test fun shell() = FakePhone(setOf(keys.publicText)).use { f ->
        AdbClient.connect("127.0.0.1", f.port, keys).use { c ->
            val r = c.shell("fail"); assertEquals(42, r.code); assertEquals("some", r.out); assertEquals("bad thing\n", r.err); assertEquals("some\nbad thing", r.all); val e = runCatching { c.sh("fail") }.exceptionOrNull() as AdbException; assertEquals(AdbException.Kind.REMOTE, e.kind)
            val d = ByteArray(1_000_000) { (it * 31).toByte() }; var n = 0; c.shellSession("cat", pty = false).use { s -> thread { s.stdin.write(d); s.closeStdin() }; val o = ByteArrayOutputStream(); assertEquals(0, s.collect({ b, k -> o.write(b, 0, k) })); assertArrayEquals(d, o.toByteArray()); n++ }; assertEquals(1, n)
            c.shellSession("big", pty = false).use { s -> assertEquals(10_000_000, s.stdout.readBytes().size) }; assertEquals("it'\\''s", shellQuote("it's").trim('\'')); assertEquals(AdbException.Kind.REMOTE, kind { c.open("nope:") })
            // 여러 줄기를 한꺼번에
            val ok = java.util.concurrent.atomic.AtomicInteger(); (1..8).map { k -> thread { repeat(20) { if (c.sh("t$k-$it") == "ran t$k-$it") ok.incrementAndGet() } } }.forEach { it.join() }; assertEquals(160, ok.get())
            c.open("echo:").use { s -> s.timeoutMs = 300; assertEquals(AdbException.Kind.TIMEOUT, kind { s.input.read() }); s.timeoutMs = 5000; s.output.write("abc".toByteArray()); assertEquals("abc", String(s.input.exact(3))) }
        }; assertNull(f.error)
    }
    @Test fun oldShell() = FakePhone(setOf(keys.publicText), v2 = false).use { f -> AdbClient.connect("127.0.0.1", f.port, keys).use { c -> val r = c.shell("ls"); assertEquals(9, r.code); assertEquals("hi\r\n", r.out) } }
    @Test fun files() = FakePhone(setOf(keys.publicText)).use { f ->
        AdbClient.connect("127.0.0.1", f.port, keys).use { c ->
            val d = ByteArray(300_001) { (it * 13).toByte() }; var last = 0L; c.push(d.inputStream(), "/sdcard/가 나.bin") { last = it }; assertEquals(d.size.toLong(), last); assertArrayEquals(d, f.files["/sdcard/가 나.bin"])
            c.sync().use { s -> assertEquals(d.size.toLong(), s.stat("/sdcard/가 나.bin").size); assertFalse(s.stat("/x").exists); val l = s.list("/sdcard"); assertEquals("가 나.bin", l.single().name); assertEquals("/sdcard/가 나.bin", l.single().path); assertTrue(l.single().isFile); val o = ByteArrayOutputStream(); s.pull("/sdcard/가 나.bin", o); assertArrayEquals(d, o.toByteArray()); assertEquals("nofile", runCatching { s.pull("/no", o) }.exceptionOrNull()?.message) }
            val e = runCatching { c.push(d.inputStream(), "/system/x") }.exceptionOrNull() as AdbException; assertEquals("Read-only file system", e.message); assertEquals("ran still", c.sh("still"))
        }
    }
    @Test fun installs() = FakePhone(setOf(keys.publicText)).use { f ->
        AdbClient.connect("127.0.0.1", f.port, keys).use { c ->
            fun part(n: String, size: Int) = ByteArray(size) { (it * n.length).toByte() }.let { d -> ApkPart(n, size.toLong()) { d.inputStream() } }
            var p = 0L
            c.install(listOf(part("base.apk", 200_000), part("split ko.apk", 70_000)), InstallOptions(downgrade = true, grantPermissions = true, bypassLowTargetSdk = true, installer = "a.b")) { a, t -> p = a; assertEquals(270_000, t) }; assertEquals(270_000, p); assertEquals(setOf("0_base.apk", "1_split_ko.apk"), f.installed!!.keys); assertEquals(70_000, f.installed!!["1_split_ko.apk"]!!.size)
            val made = f.commands.first { "install-create" in it }; assertEquals("cmd package install-create -r -d -g -t --bypass-low-target-sdk-block -i 'a.b' --user 0 -S 270000", made)
            val e = runCatching { c.install(listOf(part("bad.apk", 10))) }.exceptionOrNull() as AdbException; assertEquals(AdbException.Kind.INSTALL, e.kind); assertTrue(e.message!!.startsWith("INSTALL_FAILED_INVALID_APK")); assertTrue(f.sessions.isEmpty())
            assertEquals(AdbException.Kind.INSTALL, kind { c.install(listOf(part("a.apk", 900_000)), cancelled = { true }) }); assertEquals("ran still", c.sh("still")); assertFalse("--bypass" in InstallOptions(bypassLowTargetSdk = true).flags(30)); assertTrue(InstallOptions().flags(26).endsWith("--user 0"))
        }; assertNull(f.error)
    }
    @Test fun closing() = FakePhone(setOf(keys.publicText)).use { f ->
        val c = AdbClient.connect("127.0.0.1", f.port, keys); val gone = java.util.concurrent.CountDownLatch(1); c.onClosed = { gone.countDown() }; val s = c.open("echo:"); val r = java.util.concurrent.atomic.AtomicReference<Any>(); val t = thread { r.set(runCatching { s.input.read() }.fold({ it }, { (it as AdbException).kind })) }; Thread.sleep(200); f.drop()
        assertTrue(gone.await(5, TimeUnit.SECONDS)); t.join(5000); assertEquals(AdbException.Kind.CLOSED, r.get()); assertEquals(AdbException.Kind.CLOSED, kind { c.sh("x") }); assertTrue(c.isClosed)
    }
    /** 말없이 끊긴 연결: 물어봐서 답이 없으면 닫히고, 기다리던 쪽도 깨어남 */
    @Test fun silence() = FakePhone(setOf(keys.publicText)).use { f ->
        val c = AdbClient.connect("127.0.0.1", f.port, keys); val s = c.open("echo:"); val r = java.util.concurrent.atomic.AtomicReference<Any>(); val t = thread { r.set(kind { s.input.read() }) }; f.mute = true
        assertEquals(AdbException.Kind.TIMEOUT, kind { c.open("echo:", 500) }); t.join(5000); assertEquals(AdbException.Kind.CLOSED, r.get()); assertTrue(c.isClosed); f.mute = false
    }
    /** 보내다가 막혀 있어도 닫을 수 있음 */
    @Test fun closeWhileBlocked() = FakePhone(setOf(keys.publicText)).use { f ->
        val c = AdbClient.connect("127.0.0.1", f.port, keys); val l = (1..200).map { c.open("echo:") }; f.mute = true; val w = l.map { s -> thread(isDaemon = true) { runCatching { s.output.write(ByteArray(65_536)) } } }
        Thread.sleep(700); assertTrue(w.any { it.isAlive }); val x = thread(isDaemon = true) { c.close() }; x.join(5000); assertFalse(x.isAlive); w.forEach { it.join(5000); assertFalse(it.isAlive) }; f.mute = false
    }
}

/** 실제 에뮬레이터로 (환경 변수가 있을 때만): ADB_LIVE=호스트:포트  ADB_PAIR=호스트:포트:코드  ADB_APK=파일 */
class LiveTest {
    @Test fun live() {
        System.getenv("ADB_PAIR")?.split(':')?.let { (h, p, c) -> println("paired " + AdbPairing.pair(h, p.toInt(), c, liveKeys)) }
        val (h, p) = System.getenv("ADB_LIVE")?.split(':') ?: return; val c = AdbClient.connect(h, p.toInt(), liveKeys) { println("asking") }
        c.use {
            println(c.state + " " + c.info["ro.product.model"] + " " + c.features.size); assertEquals(3, c.shell("echo a; echo b >&2; exit 3").code); assertEquals("한글\n", c.sh("echo 한글")); assertEquals("in", c.shell("cat", "in".toByteArray()).out)
            val d = ByteArray(20_000_000) { (it xor (it shr 9)).toByte() }; var t = System.nanoTime(); c.push(d.inputStream(), "/sdcard/Download/adb live.bin"); println("push ${(System.nanoTime() - t) / 1_000_000} ms"); t = System.nanoTime(); val o = ByteArrayOutputStream(); c.pull("/sdcard/Download/adb live.bin", o); println("pull ${(System.nanoTime() - t) / 1_000_000} ms"); assertArrayEquals(d, o.toByteArray()); c.sh("rm '/sdcard/Download/adb live.bin'"); c.sync().use { s -> assertTrue(s.list("/sdcard").any { it.name == "Download" && it.isDir }) }
            assertEquals("Read-only", runCatching { c.push(ByteArray(3_000_000).inputStream(), "/system/x") }.exceptionOrNull()?.message?.let { if ("ead-only" in it || "denied" in it) "Read-only" else it })
            System.getenv("ADB_APK")?.split(';')?.let { f -> c.install(f.map { ApkPart(File(it)) }); println("installed"); val e = runCatching { c.install(listOf(ApkPart("x.apk", 5) { "hello".toByteArray().inputStream() })) }.exceptionOrNull(); println("bad apk: ${e?.message?.take(90)}"); assertEquals(AdbException.Kind.INSTALL, (e as AdbException).kind) }
            c.shellSession().use { s -> s.resize(90, 30); s.stdin.write("stty size; exit 5\n".toByteArray()); val b = StringBuilder(); assertEquals(5, s.collect({ x, n -> b.append(String(x, 0, n)) })); assertTrue(b.toString(), "30 90" in b) }
        }
    }
    private val liveKeys by lazy { AdbKeys.loadOrCreate(File(System.getenv("ADB_KEYDIR") ?: System.getProperty("java.io.tmpdir"), "adb-live-keys"), "PhoneOnPc-test") }
}
