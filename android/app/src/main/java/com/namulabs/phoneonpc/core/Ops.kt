// 연결된 기기에 시키는 일: 앱 · 파일 · 화면 찍기 · 성능 · 다시 시작. 모두 백그라운드에서 부름
package com.namulabs.phoneonpc.core

import com.namulabs.adb.*
import java.io.IOException
import java.io.InputStream
import java.io.OutputStream
import java.util.zip.ZipEntry
import java.util.zip.ZipOutputStream

object Ops {
    /** 작은 도우미 (앱 이름 · 아이콘). App 이 자산에서 읽어 넣어 줌 */
    var dex: () -> ByteArray = { ByteArray(0) }
    private const val HELPER = "/data/local/tmp/phoneonpc-helper.dex"
    private val md5 by lazy { md5(dex()) }
    private fun md5(b: ByteArray) = java.security.MessageDigest.getInstance("MD5").digest(b).joinToString("") { "%02x".format(it) }
    /** 파일이 없거나 다를 때만 올림 */
    fun place(c: AdbClient, path: String, data: ByteArray, hash: String = md5(data)) { if (!c.shell("md5sum $path 2>/dev/null").out.startsWith(hash)) c.push(data.inputStream(), path) }
    private fun helper(c: AdbClient, args: String): String { place(c, HELPER, dex(), md5); return "CLASSPATH=$HELPER app_process / com.namulabs.phoneonpc.helper.Main $args" }

    private fun check(r: ShellResult) { if (!r.ok || "Failure" in r.all || r.out.startsWith("Error") || "Exception" in r.err) throw IOException(r.all.ifEmpty { "exit code ${r.code}" }) }
    private val q = ::shellQuote

    /* ── 앱 ── */
    fun apps(c: AdbClient): List<AppItem> {
        val l = runCatching { Parse.helper(c.shell(helper(c, "apps")).out) }.getOrDefault(emptyList()); if (l.isNotEmpty()) return l
        return Parse.pm(c.shell("pm list packages --user 0 -f --show-versioncode -U || pm list packages --user 0 -f").out, c.shell("pm list packages --user 0 -3").out, c.shell("pm list packages --user 0 -d").out)
    }
    /** 아이콘 (PNG) 을 받는 대로 넘김 */
    fun icons(c: AdbClient, pkgs: List<String>, size: Int, stop: () -> Boolean, got: (String, ByteArray) -> Unit) {
        for (part in pkgs.chunked(60)) { if (stop()) return
            c.shellSession(helper(c, "icons $size " + part.joinToString(",")) + " 2>/dev/null", pty = false).use { s -> s.timeoutMs = 30_000
                s.stdout.bufferedReader().forEachLine { x -> val k = x.indexOf('\t'); if (k > 0 && k < x.length - 1) runCatching { java.util.Base64.getDecoder().decode(x.substring(k + 1)) }.getOrNull()?.let { got(x.substring(0, k), it) } } }
        }
    }
    fun launch(c: AdbClient, p: String, display: String = "") {
        val a = c.shell("cmd package resolve-activity --brief --user 0 -c android.intent.category.LAUNCHER ${q(p)}").out.trim().lines().last().trim()
        if ('/' !in a) { if ("No activities found" in c.shell("monkey -p ${q(p)} -c android.intent.category.LAUNCHER 1").all) throw IOException("no activity"); return }
        check(c.shell("am start --user 0${if (display.isEmpty()) "" else " --display $display"} -n ${q(a)}"))
    }
    fun stop(c: AdbClient, p: String) = check(c.shell("am force-stop --user 0 ${q(p)}"))
    fun clear(c: AdbClient, p: String) = check(c.shell("pm clear --user 0 ${q(p)}"))
    fun enable(c: AdbClient, p: String, on: Boolean) = check(c.shell((if (on) "pm enable" else "pm disable-user") + " --user 0 ${q(p)}"))
    fun grant(c: AdbClient, p: String, perm: String, on: Boolean) = check(c.shell("pm ${if (on) "grant" else "revoke"} --user 0 ${q(p)} ${q(perm)}"))
    fun permissions(c: AdbClient, p: String) = Parse.permissions(c.shell("dumpsys package ${q(p)}").out)
    /** 앱 꺼내기: 하나면 .apk, 나뉜 앱이면 .apks (묶음) */
    fun paths(c: AdbClient, p: String) = Parse.packages(c.shell("pm path --user 0 ${q(p)}").out).ifEmpty { throw IOException("No such file or directory") }
    fun extract(c: AdbClient, paths: List<String>, to: OutputStream, progress: (Long, Long) -> Unit) = c.sync().use { s ->
        val f = paths.map { s.stat(it) }; val total = f.sumOf { it.size }; var done = 0L
        if (f.size == 1) s.pull(paths[0], to) { progress(it, total) }
        else ZipOutputStream(to).use { z -> z.setLevel(0); f.forEachIndexed { i, x -> z.putNextEntry(ZipEntry(paths[i].substringAfterLast('/'))); val at = done; s.pull(paths[i], object : OutputStream() { override fun write(b: Int) = z.write(b); override fun write(b: ByteArray, o: Int, n: Int) = z.write(b, o, n) }) { progress(at + it, total) }; z.closeEntry(); done += x.size } }
    }

    /* ── 파일 ── */
    fun list(c: AdbClient, dir: String): List<RemoteFile> {
        own(dir)
        val l = c.sync().use { it.list(dir) }.filter { it.name != "." && it.name != ".." }
        if (l.isEmpty()) { val r = c.shell("ls ${q("$dir/")} >/dev/null"); if (!r.ok && r.err.isNotBlank()) throw IOException(r.err.trim()) }
        return l
    }
    /** 듀얼 앱 · 보안 폴더처럼 다른 사용자(0 이 아닌)의 저장 공간인지 */
    fun foreign(p: String): Boolean { val x = ArrayList<String>(); p.split('/').forEach { if (it == "..") x.removeLastOrNull() else if (it.isNotEmpty() && it != ".") x += it }; return Regex("""^(storage/emulated|data/media|data/user(_de)?|mnt/user|mnt/runtime/\w+/emulated|mnt/pass_through/\d+/emulated|data/misc_ce|data/system_ce)/(?!0(/|$))\d+(/.*)?$""").matches(x.joinToString("/")) }
    fun own(vararg p: String) { if (p.any(::foreign)) throw IOException("other user") }
    fun mkdir(c: AdbClient, p: String) = own(p).also { check(c.shell("mkdir ${q(p)}")) }
    fun move(c: AdbClient, from: String, to: String) { own(from, to); if (c.shell("[ -e ${q(to)} ]").ok) throw IOException("exists"); check(c.shell("mv ${q(from)} ${q(to)}")) }
    /** 여러 개 지우기. 지울 수 없는 뿌리 · 공유 저장소 자체는 거절 */
    fun delete(c: AdbClient, p: List<String>) { own(*p.toTypedArray()); require(p.none { it.trimEnd('/') in setOf("", "/sdcard", "/storage", "/storage/emulated", "/storage/emulated/0", "/data", "/system") }); p.chunked(40).forEach { check(c.shell("rm -rf -- " + it.joinToString(" ") { x -> q(x) })) } }
    fun scan(c: AdbClient, p: String) { runCatching { c.shell("am broadcast -a android.intent.action.MEDIA_SCANNER_SCAN_FILE -d ${q("file://$p")}", null, 8_000) } }

    /* ── 화면 · 입력 · 다시 시작 ── */
    fun shot(c: AdbClient): ByteArray { val b = c.exec("screencap -p"); if (b.size < 100 || b[1] != 'P'.code.toByte()) throw IOException("screencap " + String(b.copyOf(minOf(b.size, 200)))); return b }
    fun key(c: AdbClient, code: Int) = check(c.shell("input keyevent $code"))
    fun reboot(c: AdbClient, how: String) { runCatching { c.shell(if (how.isEmpty()) "reboot" else "reboot $how", null, 5_000) } }

    /* ── 성능 ── */
    class Sample(val cpu: Double, val cores: List<Double>, val memTotal: Long, val memUsed: Long, val rx: Double, val tx: Double, val batt: Battery, val hot: Double, val fps: Double, val top: String, val procs: List<Proc>)
    class Monitor(private val c: AdbClient) {
        private var cpu: Map<String, CpuTicks>? = null; private var pid: Map<Int, Long> = emptyMap(); private var net = 0L to 0L; private var at = 0L; private var n = 0
        private var batt = Battery(); private var temps: List<Pair<String, Double>> = emptyList(); private val last = HashMap<String, Long>(); private var gfx = -1; private var gfxAt = 0L; private var gfxApp = ""
        fun next(): Sample {
            val slow = n++ % 5 == 0; val m = "@@@"
            val o = c.shell("head -n 20 /proc/stat; echo $m; cat /proc/meminfo; echo $m; cat /proc/net/dev; echo $m; cat /proc/[0-9]*/stat 2>/dev/null; echo $m; ps -A -o PID,PPID,USER,S,RSS,NAME; echo $m; " + (if (slow) "dumpsys battery; echo $m; dumpsys thermalservice 2>/dev/null; echo $m; " else "echo $m; echo $m; ") + "dumpsys activity activities | grep -E 'ResumedActivity' | head -n 3").out.split("$m\n")
            fun g(i: Int) = o.getOrElse(i) { "" }
            val now = System.nanoTime(); val dt = maxOf(0.2, (now - at) / 1e9); val was = cpu; val cur = Parse.cpuStat(g(0))
            fun pct(k: String): Double { val a = cur[k] ?: return 0.0; val b = was?.get(k) ?: return 0.0; return if (a.total <= b.total) 0.0 else (100.0 * (a.busy - b.busy) / (a.total - b.total)).coerceIn(0.0, 100.0) }
            val mem = Parse.memInfo(g(1)); val total = mem["MemTotal"] ?: 0; val used = total - (mem["MemAvailable"] ?: ((mem["MemFree"] ?: 0) + (mem["Cached"] ?: 0)))
            val nd = Parse.netDev(g(2)); val rx = if (was == null) 0.0 else maxOf(0.0, (nd.first - net.first) / dt); val tx = if (was == null) 0.0 else maxOf(0.0, (nd.second - net.second) / dt)
            val ps = Parse.ps(g(4)); val ticks = Parse.pidStat(g(3)); val all = (cur["cpu"]?.total ?: 0) - (was?.get("cpu")?.total ?: 0)
            if (was != null && all > 0) ps.forEach { p -> val a = ticks[p.pid]; val b = pid[p.pid]; if (a != null && b != null && a >= b) p.cpu = 100.0 * (a - b) / all }
            if (slow) { batt = Parse.battery(g(5)); temps = Parse.thermal(g(6)) }; val top = Parse.topActivity(g(7))
            cpu = cur; pid = ticks; net = nd; at = now; val app = top.substringBefore('/')
            val fps = if (app.isEmpty()) -1.0 else runCatching { fps(app) }.getOrDefault(-1.0)
            return Sample(pct("cpu"), cur.keys.filter { it.length > 3 }.map(::pct), total, used, rx, tx, batt, temps.maxOfOrNull { it.second } ?: batt.temp, fps, top, ps)
        }
        /** 앱의 화면 속도: SurfaceFlinger 가 최근 화면에 낸 시각들로. 안 되는 기기는 앱이 그린 장면 수(gfxinfo)로 */
        private fun fps(app: String): Double {
            var best = -1.0
            val layers = c.shell("dumpsys SurfaceFlinger --list | grep -F ${q(app)} | head -n 12", null, 8_000).out.lines().map { it.trim().replace(Regex("""^RequestedLayerState\{(.+?) parentId=.*$"""), "$1") }.filter { it.isNotEmpty() }
            for (l in layers.sortedByDescending { "SurfaceView" in it }.take(4)) { val t = Parse.latency(c.shell("dumpsys SurfaceFlinger --latency ${q(l)}", null, 6_000).out); if (t.size < 2) continue; val e = t.last(); val old = last.put(l, e); best = maxOf(best, if (old == e) 0.0 else t.count { it > e - 1_000_000_000L }.toDouble()) }
            if (best > 0) return best
            val f = Regex("""rendered: (\d+)""").find(c.shell("dumpsys gfxinfo ${q(app)} | grep -m1 'Total frames rendered'", null, 8_000).out)?.groupValues?.get(1)?.toIntOrNull() ?: return best
            val now = System.nanoTime(); val v = if (gfx >= 0 && gfxApp == app && f >= gfx) (f - gfx) / maxOf(0.2, (now - gfxAt) / 1e9) else -1.0; gfx = f; gfxAt = now; gfxApp = app; return maxOf(best, v)
        }
    }

    /** 고른 파일들(APK · 나뉜 APK · xapk/apkm/apks 묶음 하나)에서 이 기기에 넣을 APK 고르기. 묶음은 dir 에 풀어 둠 → (APK 들, OBB 들) */
    class Src(val name: String, val size: Long, val open: () -> InputStream)
    class Bundle(val apks: List<ApkPart>, val obb: List<Pair<java.io.File, String>>)
    fun bundle(src: List<Src>, dir: java.io.File, abis: List<String>, density: Int, langs: List<String>, step: () -> Unit = {}): Bundle {
        val one = src.singleOrNull(); if (one == null || one.name.lowercase().endsWith(".apk")) return Bundle(src.filter { it.name.lowercase().endsWith(".apk") }.map { ApkPart(it.name, it.size, it.open) }.ifEmpty { throw IOException("no apk") }, emptyList())
        dir.deleteRecursively(); dir.mkdirs(); val apks = LinkedHashMap<String, java.io.File>(); val obb = ArrayList<Pair<java.io.File, String>>(); val obbRe = Regex("""^Android/obb/[\w.]+/[^/]+\.obb$""")
        java.util.zip.ZipInputStream(one.open().buffered()).use { z -> var i = 0; while (true) { val e = z.nextEntry ?: break; step(); if (e.isDirectory || ".." in e.name) continue
            if (e.name.lowercase().endsWith(".apk")) { val f = java.io.File(dir, "${i++}.apk"); f.outputStream().use { z.copyTo(it) }; apks[e.name] = f }
            else if (obbRe.matches(e.name)) { val f = java.io.File(dir, "${i++}.obb"); f.outputStream().use { z.copyTo(it) }; obb += f to "/sdcard/" + e.name } } }
        // apks(bundletool) 는 standalones/ · splits/ 로 나뉨. 나뉜 것이 있으면 그것만
        val names = apks.keys.let { k -> k.filter { it.startsWith("splits/") }.ifEmpty { k.toList() } }; val pick = Parse.pickSplits(names, abis, density, langs)
        if (pick.isEmpty()) throw IOException("no apk")
        return Bundle(pick.map { n -> val f = apks[n]!!; ApkPart(n.substringAfterLast('/'), f.length()) { f.inputStream() } }, obb)
    }
}
