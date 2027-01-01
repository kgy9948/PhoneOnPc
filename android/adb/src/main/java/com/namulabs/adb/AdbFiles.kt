// 파일 (sync): 목록 · 정보 · 받기 · 올리기
package com.namulabs.adb

import java.io.Closeable
import java.io.InputStream
import java.io.OutputStream
import java.nio.ByteBuffer
import java.nio.ByteOrder

class RemoteFile(val name: String, val path: String, val mode: Int, val size: Long, val mtime: Long) {
    val exists get() = mode != 0; val isDir get() = mode and 0xF000 == 0x4000; val isLink get() = mode and 0xF000 == 0xA000; val isFile get() = mode and 0xF000 == 0x8000
}

fun AdbClient.sync(): AdbSync = AdbSync(this)
/** Sends [from] to [path] (a full file path; missing folders are made). */
fun AdbClient.push(from: InputStream, path: String, mode: Int = 420 /* 0644 */, mtime: Long = System.currentTimeMillis() / 1000, progress: (Long) -> Unit = {}) = sync().use { it.push(from, path, mode, mtime, progress) }
fun AdbClient.pull(path: String, to: OutputStream, progress: (Long) -> Unit = {}) = sync().use { it.pull(path, to, progress) }

/** A file session; several operations one after another. Not for use from two threads at once. */
class AdbSync internal constructor(c: AdbClient) : Closeable {
    private val s = c.open("sync:").apply { timeoutMs = 60_000 }; private val ls2 = "ls_v2" in c.features; private val st2 = "stat_v2" in c.features
    private val i = java.io.BufferedInputStream(s.input, 1 shl 16)
    private fun req(id: String, d: ByteArray) = s.output.write(ByteBuffer.allocate(8 + d.size).order(ByteOrder.LITTLE_ENDIAN).put(id.toByteArray()).putInt(d.size).put(d).array())
    private fun id() = String(i.exact(4), Charsets.ISO_8859_1)
    private fun le(n: Int): ByteBuffer = ByteBuffer.wrap(i.exact(n)).order(ByteOrder.LITTLE_ENDIAN)
    private fun fail(): Nothing { val n = i.int32().coerceIn(0, 65_536); throw AdbException(AdbException.Kind.REMOTE, String(i.exact(n))) }

    fun list(dir: String): List<RemoteFile> {
        val base = if (dir.endsWith("/")) dir else "$dir/"; req(if (ls2) "LIS2" else "LIST", base.toByteArray()); val r = ArrayList<RemoteFile>()
        while (true) {
            val t = id(); if (t == "FAIL") fail(); val mode: Int; val size: Long; val time: Long; val n: Int
            if (ls2) { val b = le(72); mode = b.getInt(20); size = b.getLong(36); time = b.getLong(52); n = b.getInt(68) } else { val b = le(16); mode = b.int; size = b.int.toLong() and 0xffffffffL; time = b.int.toLong() and 0xffffffffL; n = b.int }
            if (t == "DONE") return r; if (n < 0 || n > 65_536) throw AdbException(AdbException.Kind.PROTOCOL, "bad length $n"); val nm = String(i.exact(n))
            // 이름에 / 가 든 항목은 정상 기기에는 없음 (다른 폴더를 가리키게 꾸민 것)
            if (nm != "." && nm != ".." && '/' !in nm && '\u0000' !in nm) r += RemoteFile(nm, base + nm, mode, size, time)
        }
    }
    /** [RemoteFile.exists] is false when there is nothing (or no permission). */
    fun stat(path: String): RemoteFile {
        val nm = path.trimEnd('/').substringAfterLast('/')
        if (st2) { req("STA2", path.toByteArray()); id(); val b = le(68); return if (b.getInt(0) != 0) RemoteFile(nm, path, 0, 0, 0) else RemoteFile(nm, path, b.getInt(20), b.getLong(36), b.getLong(52)) }
        req("STAT", path.toByteArray()); id(); val b = le(12); return RemoteFile(nm, path, b.int, b.int.toLong() and 0xffffffffL, b.int.toLong() and 0xffffffffL)
    }
    fun pull(path: String, to: OutputStream, progress: (Long) -> Unit = {}) {
        req("RECV", path.toByteArray()); var done = 0L
        while (true) when (val t = id()) { "DATA" -> { val d = i.exact(i.size(1 shl 20)); to.write(d); done += d.size; progress(done) }; "DONE" -> { i.int32(); return }; "FAIL" -> fail(); else -> throw AdbException(AdbException.Kind.PROTOCOL, "bad sync answer $t") }
    }
    fun push(from: InputStream, path: String, mode: Int = 420, mtime: Long = System.currentTimeMillis() / 1000, progress: (Long) -> Unit = {}) {
        req("SEND", "$path,${mode and 0xFFF or 0x8000}".toByteArray()); var done = 0L; val b = ByteBuffer.allocate(8 + CHUNK).order(ByteOrder.LITTLE_ENDIAN); b.put("DATA".toByteArray()); val a = b.array()
        try {
            while (true) { val n = from.read(a, 8, CHUNK); if (n <= 0) break; b.putInt(4, n); s.output.write(a, 0, 8 + n); done += n; progress(done) }
            s.output.write(ByteBuffer.allocate(8).order(ByteOrder.LITTLE_ENDIAN).put("DONE".toByteArray()).putInt(mtime.toInt()).array())
        } catch (e: AdbException) { if (s.input.available() == 0) throw e }   // 기기가 먼저 거절했으면 아래에서 이유를 읽음
        when (val t = id()) { "OKAY" -> i.int32(); "FAIL" -> fail(); else -> throw AdbException(AdbException.Kind.PROTOCOL, "bad sync answer $t") }
    }
    override fun close() { runCatching { req("QUIT", ByteArray(0)) }; s.close() }
    private companion object { const val CHUNK = 65_536 }
}
