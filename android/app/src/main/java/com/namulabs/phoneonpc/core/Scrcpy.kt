// scrcpy-server(5.2, Apache-2.0) 와 말하는 법: 명령줄 · 영상 묶음 머리 · 조작 메시지. 화면과 무관 (단위 시험 대상)
package com.namulabs.phoneonpc.core

import java.io.ByteArrayOutputStream
import java.io.DataInputStream
import java.io.DataOutputStream

/** 화면 보기 설정 */
data class MirrorOpt(val maxSize: Int = 1280, val mbps: Int = 8, val fps: Int = 60, val audio: Boolean = true, val control: Boolean = true, val screenOff: Boolean = false, val awake: Boolean = true,
                     /** 새 가상 화면 "1080x1920/320" (빈칸 = 폰 화면 그대로) */ val display: String = "", /** 켠 뒤 열 앱 */ val app: String = "")

object Scrcpy {
    const val VERSION = "5.2"; const val REMOTE = "/data/local/tmp/phoneonpc-scrcpy-server.jar"
    const val H264 = 0x68323634; const val RAW = 0x00726177
    fun socket(scid: Int) = "localabstract:scrcpy_%08x".format(scid)
    fun command(scid: Int, o: MirrorOpt, sdk: Int): String = buildList {
        add("CLASSPATH=$REMOTE app_process / com.genymobile.scrcpy.Server $VERSION"); add("scid=%08x".format(scid)); add("log_level=info"); add("tunnel_forward=true"); add("video_codec=h264")
        if (o.maxSize > 0) add("max_size=${o.maxSize}"); add("video_bit_rate=${o.mbps * 1_000_000}"); if (o.fps > 0) add("max_fps=${o.fps}")
        if (o.audio && sdk >= 30) add("audio_codec=raw") else add("audio=false")
        if (!o.control) add("control=false") else add("clipboard_autosync=false"); if (o.awake && o.control) add("stay_awake=true")
        if (o.display.isNotEmpty()) add("new_display=${o.display}")
    }.joinToString(" ")
    fun audioOn(o: MirrorOpt, sdk: Int) = o.audio && sdk >= 30

    /** 영상 · 소리 흐름의 한 묶음. session 이면 화면 크기 알림 (data 없음) */
    class Pack(val session: Boolean, val width: Int, val height: Int, val config: Boolean, val key: Boolean, val pts: Long, val data: ByteArray)
    fun read(i: DataInputStream): Pack {
        val a = i.readLong(); val n = i.readInt()
        if (a < 0) return Pack(true, (a and 0xFFFFFFFFL).toInt(), n, false, false, 0, ByteArray(0))
        if (n < 0 || n > 32 shl 20) throw java.io.IOException("bad packet size $n")
        val d = ByteArray(n); i.readFully(d); return Pack(false, 0, 0, a and (1L shl 62) != 0L, a and (1L shl 61) != 0L, a and (1L shl 61) - 1, d)
    }

    private fun msg(type: Int, f: DataOutputStream.() -> Unit = {}): ByteArray { val b = ByteArrayOutputStream(); DataOutputStream(b).apply { writeByte(type); f() }; return b.toByteArray() }
    private fun DataOutputStream.text(s: String, max: Int = 200_000) { var b = s.toByteArray(); if (b.size > max) { var n = max; while (n > 0 && b[n].toInt() and 0xC0 == 0x80) n--; b = b.copyOf(n) }; writeInt(b.size); write(b) }
    fun key(action: Int, code: Int, repeat: Int = 0, meta: Int = 0) = msg(0) { writeByte(action); writeInt(code); writeInt(repeat); writeInt(meta) }
    fun text(s: String) = msg(1) { text(s, 300) }
    fun touch(action: Int, id: Long, x: Int, y: Int, w: Int, h: Int, pressure: Float, button: Int = 0, buttons: Int = 0) = msg(2) { writeByte(action); writeLong(id); writeInt(x); writeInt(y); writeShort(w); writeShort(h); writeShort(u16(pressure)); writeInt(button); writeInt(buttons) }
    fun scroll(x: Int, y: Int, w: Int, h: Int, dx: Float, dy: Float) = msg(3) { writeInt(x); writeInt(y); writeShort(w); writeShort(h); writeShort(i16(dx / 16)); writeShort(i16(dy / 16)); writeInt(0) }
    fun backOrOn(action: Int) = msg(4) { writeByte(action) }
    fun notifications() = msg(5); fun collapse() = msg(7); fun rotate() = msg(11)
    fun getClipboard() = msg(8) { writeByte(0) }
    fun setClipboard(s: String, paste: Boolean) = msg(9) { writeLong(0); writeBoolean(paste); text(s) }
    fun power(on: Boolean) = msg(10) { writeBoolean(on) }
    fun start(pkg: String) = msg(16) { val b = pkg.toByteArray(); writeByte(b.size); write(b) }
    internal fun u16(f: Float) = (f.coerceIn(0f, 1f) * 65536).toInt().coerceAtMost(0xFFFF)
    internal fun i16(f: Float) = (f.coerceIn(-1f, 1f) * 32768).toInt().coerceAtMost(0x7FFF)
    /** 글자판으로 바로 넣을 수 있는 글 (나머지는 클립보드로 붙여 넣음) */
    fun typable(s: String) = s.length <= 300 && s.all { it in ' '..'~' }
}
