// 셸 (v2: 출력 · 오류 · 끝난 값이 따로). 옛 기기는 v1 로 (끝난 값은 echo 로 알아냄)
package com.namulabs.adb

import java.io.ByteArrayOutputStream
import java.io.Closeable
import java.io.InputStream
import java.io.OutputStream
import java.nio.ByteBuffer
import java.nio.ByteOrder

class ShellResult(val code: Int, val out: String, val err: String) { val ok get() = code == 0; val all get() = (out + (if (err.isNotEmpty() && out.isNotEmpty() && !out.endsWith("\n")) "\n" else "") + err).trim() }

/** Quotes one argument for the phone's shell. */
fun shellQuote(s: String) = "'" + s.replace("'", "'\\''") + "'"

/** Runs [cmd] and collects everything. [timeoutMs] is the longest silence, 0 = wait for ever. */
fun AdbClient.shell(cmd: String, stdin: ByteArray? = null, timeoutMs: Long = 60_000): ShellResult {
    val o = ByteArrayOutputStream(); val e = ByteArrayOutputStream()
    shellSession(cmd, pty = false).use { s ->
        s.timeoutMs = timeoutMs
        // 넣을 것이 크면 읽으면서 넣어야 서로 기다리다 멈추지 않음
        val w = if (stdin != null && stdin.size > 32_768) Thread { runCatching { s.stdin.write(stdin); s.closeStdin() } }.apply { isDaemon = true; start() } else { runCatching { stdin?.let(s.stdin::write); s.closeStdin() }; null }
        fun put(t: ByteArrayOutputStream, b: ByteArray, n: Int) { if (o.size() + e.size() + n > MAX_TEXT) throw AdbException(AdbException.Kind.PROTOCOL, "too much output"); t.write(b, 0, n) }
        val code = s.collect({ b, n -> put(o, b, n) }, { b, n -> put(e, b, n) }); w?.interrupt(); return ShellResult(code, o.toString("UTF-8"), e.toString("UTF-8"))
    }
}
/** Same, but throws [AdbException] (REMOTE, with the phone's text) when the exit code is not 0. */
fun AdbClient.sh(cmd: String, timeoutMs: Long = 60_000): String = shell(cmd, null, timeoutMs).let { if (!it.ok) throw AdbException(AdbException.Kind.REMOTE, it.all.ifEmpty { "exit code ${it.code}" }); it.out }

/** Raw output of a command (screencap -p, …). */
fun AdbClient.exec(cmd: String, timeoutMs: Long = 60_000): ByteArray = open((if ("shell_v2" in features || "cmd" in features) "exec:" else "shell:") + cmd).use { it.timeoutMs = timeoutMs; it.input.readBytes() }

/** A running command: write [stdin], get output through [collect] (blocking) or [stdout]. With [pty] it is an interactive terminal. */
fun AdbClient.shellSession(cmd: String = "", pty: Boolean = true, term: String = "xterm-256color"): ShellSession {
    val v2 = "shell_v2" in features
    return ShellSession(open(if (v2) "shell,v2,${if (pty) "pty,TERM=$term" else "raw"}:$cmd" else if (pty || cmd.isEmpty()) "shell:$cmd" else "shell:($cmd); echo \"\n$V1_END\$?\""), v2, !pty && cmd.isNotEmpty())
}
private const val MAX_TEXT = 64 shl 20
private const val V1_END = "@@adb-exit="

class ShellSession internal constructor(private val s: AdbStream, private val v2: Boolean, private val marked: Boolean) : Closeable {
    var timeoutMs: Long get() = s.timeoutMs; set(v) { s.timeoutMs = v }
    private val w = Any()
    private fun packet(id: Int, d: ByteArray, off: Int, n: Int) = synchronized(w) { if (v2) s.output.write(ByteBuffer.allocate(5 + n).order(ByteOrder.LITTLE_ENDIAN).put(id.toByte()).putInt(n).put(d, off, n).array()) else if (id == 0) s.output.write(d.copyOfRange(off, off + n)) }
    val stdin: OutputStream = object : OutputStream() {
        override fun write(b: Int) = write(byteArrayOf(b.toByte()), 0, 1)
        override fun write(b: ByteArray, off: Int, len: Int) { var o = off; while (o < off + len) { val n = minOf(32_768, off + len - o); packet(0, b, o, n); o += n } }
    }
    fun closeStdin() { if (v2) packet(4, ByteArray(0), 0, 0) }
    /** Terminal size (pty only) */
    fun resize(cols: Int, rows: Int) { if (v2) "${rows}x$cols,0x0\u0000".toByteArray().let { packet(5, it, 0, it.size) } }

    /** Reads until the command ends and returns its exit code. */
    fun collect(out: (ByteArray, Int) -> Unit, err: (ByteArray, Int) -> Unit = out): Int {
        val i = s.input
        if (!v2) {
            // v1: 출력과 오류가 섞여 오고, 끝에 우리가 붙인 표시가 있음
            val tail = ByteArrayOutputStream(); val b = ByteArray(8192)
            while (true) { val n = i.read(b); if (n < 0) break; if (!marked) out(b, n) else { tail.write(b, 0, n); if (tail.size() > 65_536) { val a = tail.toByteArray(); out(a, a.size - 64); tail.reset(); tail.write(a, a.size - 64, 64) } } }
            if (!marked) return 0; val t = tail.toString("ISO-8859-1"); val k = t.lastIndexOf(V1_END); if (k < 0) { tail.toByteArray().let { out(it, it.size) }; return 0 }
            val body = t.substring(0, k).let { if (it.endsWith("\r\n")) it.dropLast(2) else it.removeSuffix("\n") }.toByteArray(Charsets.ISO_8859_1); out(body, body.size); return t.substring(k + V1_END.length).trim().toIntOrNull() ?: 0
        }
        while (true) {
            val id = i.read(); if (id < 0) throw AdbException(AdbException.Kind.CLOSED, "the command ended without an exit code"); val n = i.int32(); if (n < 0 || n > Packet.MAX_DATA * 2) throw AdbException(AdbException.Kind.PROTOCOL, "bad shell packet"); val d = i.exact(n)
            when (id) { 1 -> out(d, n); 2 -> err(d, n); 3 -> return if (n > 0) d[0].toInt() and 0xff else 0 }
        }
    }
    /** Output and errors together as a plain stream, e.g. for logcat. */
    val stdout: InputStream by lazy {
        if (!v2) s.input else object : InputStream() {
            var d = ByteArray(0); var at = 0; var end = false
            override fun read(): Int { val b = ByteArray(1); return if (read(b, 0, 1) < 0) -1 else b[0].toInt() and 0xff }
            override fun read(b: ByteArray, off: Int, len: Int): Int {
                while (at == d.size) { if (end) return -1; val id = s.input.read(); if (id < 0) { end = true; return -1 }; val n = s.input.size(Packet.MAX_DATA * 2); val p = s.input.exact(n); if (id == 3) { end = true; return -1 }; if (id == 1 || id == 2) { d = p; at = 0 } }
                val n = minOf(len, d.size - at); d.copyInto(b, off, at, at + n); at += n; return n
            }
        }
    }
    override fun close() = s.close()
}
