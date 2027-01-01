// 화면 보기의 속: scrcpy-server 를 올려 켜고, 영상은 MediaCodec 으로 화면에, 소리는 AudioTrack 으로, 조작은 거꾸로 보냄
package com.namulabs.phoneonpc

import android.media.*
import android.os.Build
import android.os.Handler
import android.os.HandlerThread
import android.view.MotionEvent
import android.view.Surface
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import com.namulabs.adb.*
import com.namulabs.phoneonpc.core.MirrorOpt
import com.namulabs.phoneonpc.core.Ops
import com.namulabs.phoneonpc.core.Scrcpy
import java.io.DataInputStream
import java.io.IOException
import java.util.concurrent.LinkedBlockingQueue
import java.util.concurrent.TimeUnit

class Mirror(private val d: Dev, private val opt: MirrorOpt, private val surface: Surface, private val server: () -> ByteArray) {
    var width by mutableStateOf(0); private set
    var height by mutableStateOf(0); private set
    /** 첫 장면이 나왔는지 */
    var live by mutableStateOf(false); private set
    var ended by mutableStateOf<String?>(null); private set
    /** 잘 보이다가 연결만 끊긴 경우 → 창이 스스로 한 번 더 이어 봄 */
    var cut by mutableStateOf(false); private set
    private val born = android.os.SystemClock.elapsedRealtime()
    var onClipboard: (String) -> Unit = {}
    @Volatile var frames = 0; private set
    @Volatile private var over = false
    private val open = java.util.Collections.synchronizedList(ArrayList<java.io.Closeable>()); private val out = LinkedBlockingQueue<ByteArray>(); private val said = StringBuffer()
    private var codec: MediaCodec? = null; private val lock = Any(); private var inputs = LinkedBlockingQueue<Int>(); private var looper: HandlerThread? = null

    fun start() { thread("mirror") { val e = runCatching { run() }.exceptionOrNull(); end(e) } }
    private fun thread(n: String, f: () -> Unit) = Thread(f, "adb-$n").apply { isDaemon = true; start() }
    private fun end(e: Throwable?) {
        if (over) return; val why = Regex("""ERROR: (.+)""").findAll(said).lastOrNull()?.groupValues?.get(1); Log.add("mirror ended: ${e?.message} / $why"); close()
        val c = (e as? AdbException)?.kind == AdbException.Kind.CLOSED && frames > 0 && android.os.SystemClock.elapsedRealtime() - born > 5_000
        Hub.ui { cut = c; ended = why ?: if (e == null || e is java.io.EOFException) t("기기가 화면 보내기를 끝냈습니다.", "The device stopped sending its screen.") else Explain.error(e) }
    }
    private fun run() {
        val c = d.live(); val sdk = d.sdk; if (sdk in 1..20) throw IOException("Android 5+"); Ops.place(c, Scrcpy.REMOTE, server())
        val scid = java.security.SecureRandom().nextInt(Int.MAX_VALUE); val sh = c.shellSession(Scrcpy.command(scid, opt, sdk), pty = false); open += sh; sh.timeoutMs = Long.MAX_VALUE / 4_000_000
        thread("mirror-log") { runCatching { sh.collect({ b, n -> said.append(String(b, 0, n)); if (said.length > 8000) said.delete(0, 4000) }) }; dead = true }
        // 서버가 소켓을 열 때까지 다시 두드림
        var v: AdbStream? = null; val until = System.currentTimeMillis() + 12_000
        while (v == null) { if (over) return; v = runCatching { c.open(Scrcpy.socket(scid), 2_000) }.getOrNull(); if (v == null) { if (c.isClosed) throw AdbException(AdbException.Kind.CLOSED, "closed"); if (dead || System.currentTimeMillis() > until) throw IOException(said.toString().trim().ifEmpty { "scrcpy-server did not start" }.takeLast(400)); Thread.sleep(100) } }
        // 말없이 끊긴 연결 (Wi-Fi 가 꺼짐 등) 알아채기: 그림이 안 바뀌는 것과 구별이 안 되므로 가끔 물어봄. 답이 없으면 open 이 연결을 닫음
        thread("mirror-watch") { while (!over && !c.isClosed) { Thread.sleep(5_000); if (!over) runCatching { c.open("shell:true", 8_000).close() } } }
        open += v; v.timeoutMs = Long.MAX_VALUE / 4_000_000; val i = DataInputStream(v.input.buffered(1 shl 18)); i.readByte()
        if (Scrcpy.audioOn(opt, sdk)) { val a = c.open(Scrcpy.socket(scid)); open += a; a.timeoutMs = v.timeoutMs; thread("mirror-audio") { runCatching { audio(a) }.exceptionOrNull()?.let { if (!over) Log.add("audio: ${it.message}") } } }
        if (opt.control) { val k = c.open(Scrcpy.socket(scid)); open += k; k.timeoutMs = v.timeoutMs; thread("mirror-send") { runCatching { while (!over) out.poll(1, TimeUnit.SECONDS)?.let { k.output.write(it) } } }; thread("mirror-back") { runCatching { back(DataInputStream(k.input)) } } }
        i.readFully(ByteArray(64)); val id = i.readInt(); if (id != Scrcpy.H264) throw IOException("the device could not start its video encoder")
        if (opt.screenOff) send(Scrcpy.power(false)); if (opt.app.isNotEmpty()) send(Scrcpy.start(opt.app))
        while (!over) { val p = Scrcpy.read(i); if (p.session) { drop(); Hub.ui { width = p.width; height = p.height }; w = p.width; h = p.height } else if (p.config) make(p.data) else feed(p) }
    }
    @Volatile private var dead = false; private var w = 0; private var h = 0

    /* 영상 */
    private fun make(csd: ByteArray) = synchronized(lock) {
        drop(); if (over || !surface.isValid) return
        val f = MediaFormat.createVideoFormat("video/avc", w, h).apply { setByteBuffer("csd-0", java.nio.ByteBuffer.wrap(csd)); setInteger(MediaFormat.KEY_PRIORITY, 0); if (Build.VERSION.SDK_INT >= 30) setInteger(MediaFormat.KEY_LOW_LATENCY, 1) }
        val t = looper ?: HandlerThread("adb-codec").also { it.start(); looper = it }; val q = LinkedBlockingQueue<Int>(); inputs = q
        val c = MediaCodec.createDecoderByType("video/avc")
        c.setCallback(object : MediaCodec.Callback() {
            override fun onInputBufferAvailable(x: MediaCodec, i: Int) { q.offer(i) }
            override fun onOutputBufferAvailable(x: MediaCodec, i: Int, b: MediaCodec.BufferInfo) { runCatching { x.releaseOutputBuffer(i, true) }; if (frames++ == 0) Hub.ui { live = true } }
            override fun onError(x: MediaCodec, e: MediaCodec.CodecException) { Log.add("codec: ${e.diagnosticInfo}"); if (codec === x) end(IOException(e.message ?: "video decoder")) }
            override fun onOutputFormatChanged(x: MediaCodec, f: MediaFormat) {}
        }, Handler(t.looper))
        try { c.configure(f, surface, null, 0); c.start(); codec = c } catch (e: Throwable) { c.release(); throw e }
    }
    private fun feed(p: Scrcpy.Pack) {
        val q = inputs; var n: Int? = null; while (n == null) { if (over || codec == null) return; n = q.poll(200, TimeUnit.MILLISECONDS) }
        synchronized(lock) { val c = codec ?: return; if (q !== inputs) return; try { val b = c.getInputBuffer(n) ?: return; b.clear(); b.put(p.data); c.queueInputBuffer(n, 0, p.data.size, p.pts, 0) } catch (e: IllegalStateException) { if (!over) throw IOException("video decoder", e) } }
    }
    private fun drop() = synchronized(lock) { val c = codec; codec = null; if (c != null) { runCatching { c.stop() }; c.release() } }

    /* 소리: 48 kHz 스테레오 PCM. 밀리면 버려서 따라잡음 */
    private fun audio(s: AdbStream) {
        val i = DataInputStream(s.input.buffered(1 shl 16)); val id = i.readInt(); if (id != Scrcpy.RAW) { Log.add("no audio ($id)"); return }
        val f = AudioFormat.Builder().setSampleRate(48000).setEncoding(AudioFormat.ENCODING_PCM_16BIT).setChannelMask(AudioFormat.CHANNEL_OUT_STEREO).build(); val size = maxOf(AudioTrack.getMinBufferSize(48000, AudioFormat.CHANNEL_OUT_STEREO, AudioFormat.ENCODING_PCM_16BIT), 48000 * 4 / 10)
        val tr = AudioTrack.Builder().setAudioAttributes(AudioAttributes.Builder().setUsage(AudioAttributes.USAGE_MEDIA).setContentType(AudioAttributes.CONTENT_TYPE_MOVIE).build()).setAudioFormat(f).setBufferSizeInBytes(size).setTransferMode(AudioTrack.MODE_STREAM).apply { if (Build.VERSION.SDK_INT >= 26) setPerformanceMode(AudioTrack.PERFORMANCE_MODE_LOW_LATENCY) }.build()
        try { tr.play(); while (!over) { val p = Scrcpy.read(i); if (p.session || p.config) continue; if (i.available() > 48000 * 4 * 3 / 10) continue; tr.write(p.data, 0, p.data.size) } } finally { runCatching { tr.pause(); tr.flush() }; tr.release() }
    }

    /* 조작 */
    fun send(b: ByteArray) { if (opt.control && !over) out.offer(b) }
    private fun back(i: DataInputStream) { while (!over) when (i.readUnsignedByte()) { 0 -> { val n = i.readInt(); if (n !in 0..(1 shl 18)) return; val b = ByteArray(n); i.readFully(b); Hub.ui { onClipboard(String(b)) } }; 1 -> i.readLong(); 2 -> { i.readUnsignedShort(); i.readFully(ByteArray(i.readUnsignedShort())) }; else -> return } }
    fun key(code: Int, meta: Int = 0) { send(Scrcpy.key(0, code, 0, meta)); send(Scrcpy.key(1, code, 0, meta)) }
    /** 글자판으로 넣을 수 없는 글은 상대 클립보드로 붙여 넣음 */
    fun type(s: String) { if (s.isEmpty()) return; if (Scrcpy.typable(s)) send(Scrcpy.text(s)) else send(Scrcpy.setClipboard(s, true)) }
    fun touch(e: MotionEvent, vw: Int, vh: Int): Boolean {
        val w = width; val h = height; if (!opt.control || w == 0 || vw == 0) return true
        fun one(i: Int, a: Int, at: Int = -1) { val x = if (at < 0) e.getX(i) else e.getHistoricalX(i, at); val y = if (at < 0) e.getY(i) else e.getHistoricalY(i, at); send(Scrcpy.touch(a, e.getPointerId(i).toLong(), (x * w / vw).toInt().coerceIn(0, w - 1), (y * h / vh).toInt().coerceIn(0, h - 1), w, h, if (a == 1) 0f else e.getPressure(i).coerceIn(.05f, 1f))) }
        when (e.actionMasked) {
            MotionEvent.ACTION_DOWN, MotionEvent.ACTION_POINTER_DOWN -> one(e.actionIndex, 0); MotionEvent.ACTION_UP, MotionEvent.ACTION_POINTER_UP -> one(e.actionIndex, 1)
            MotionEvent.ACTION_MOVE -> for (i in 0 until e.pointerCount) one(i, 2); MotionEvent.ACTION_CANCEL -> for (i in 0 until e.pointerCount) one(i, 1)
        }
        return true
    }
    fun scroll(e: MotionEvent, vw: Int, vh: Int) { val w = width; val h = height; if (w > 0) send(Scrcpy.scroll((e.x * w / vw).toInt().coerceIn(0, w - 1), (e.y * h / vh).toInt().coerceIn(0, h - 1), w, h, e.getAxisValue(MotionEvent.AXIS_HSCROLL), e.getAxisValue(MotionEvent.AXIS_VSCROLL))) }

    /** 여러 번 불러도 됨. 돌아온 뒤에는 surface 를 쓰지 않음 */
    fun close() { over = true; drop(); looper?.quitSafely(); val l = synchronized(open) { open.toList().also { open.clear() } }; Hub.work { l.asReversed().forEach { runCatching { it.close() } } } }
}
