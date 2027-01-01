// 기기 출력 읽기 (글 → 값). 연결 없이 시험할 수 있게 모두 순수 함수 (PC 판 src/Core/Parse.cs 를 옮김)
package com.namulabs.phoneonpc.core

data class Proc(val pid: Int, val ppid: Int, val user: String, val state: String, val rss: Long, val name: String, var cpu: Double = 0.0)
data class LogLine(val date: String, val time: String, val pid: Int, val tid: Int, val level: Char, val tag: String, val text: String, val raw: String)
data class Battery(val level: Int = -1, val temp: Double = 0.0, val volt: Double = 0.0, val charging: Boolean = false, val plug: String = "")
class CpuTicks(val busy: Long, val total: Long)
data class AppItem(val pkg: String, val label: String = "", val version: String = "", val code: Long = 0, val uid: Int = 0, val target: Int = 0, val min: Int = 0, val system: Boolean = false, val enabled: Boolean = true,
                   val debuggable: Boolean = false, val launchable: Boolean = true, val size: Long = 0, val splits: Int = 0, val source: String = "", val installer: String = "", val first: Long = 0, val updated: Long = 0) {
    val name get() = label.ifEmpty { pkg }
}
data class Perm(val name: String, val granted: Boolean, val runtime: Boolean)

object Parse {
    private fun lines(s: String?) = (s ?: "").replace("\r\n", "\n").split('\n')
    private fun l(s: String?) = s?.trim()?.toLongOrNull() ?: 0L
    private val WS = Regex("\\s+")
    private fun cols(s: String) = s.trim().split(WS)

    /** [키]: [값] (값이 여러 줄이어도) */
    fun getProp(s: String?): Map<String, String> = Regex("""^\[([^\]]+)]: \[(.*?)]\r?$""", setOf(RegexOption.MULTILINE, RegexOption.DOT_MATCHES_ALL)).findAll(s ?: "").associate { it.groupValues[1] to it.groupValues[2] }

    fun battery(s: String?): Battery {
        if (s == null || "level:" !in s) return Battery()
        fun v(k: String) = Regex("^\\s*" + Regex.escape(k) + ":\\s*(.+?)\\s*$", RegexOption.MULTILINE).find(s)?.groupValues?.get(1) ?: ""
        val lv = l(v("level")); val sc = l(v("scale")); val volt = v("voltage").toDoubleOrNull() ?: 0.0; val st = v("status")
        return Battery((if (sc > 0) lv * 100 / sc else lv).toInt(), (v("temperature").toDoubleOrNull() ?: 0.0) / 10, if (volt > 1000) volt / 1000 else volt, st == "2" || st == "5",
            when ("true") { v("AC powered") -> "AC"; v("USB powered") -> "USB"; v("Wireless powered") -> "Wireless"; v("Dock powered") -> "Dock"; else -> "" })
    }
    /** /proc/meminfo (KB → 바이트) */
    fun memInfo(s: String?): Map<String, Long> = Regex("""^(\w+(?:\(\w+\))?):\s+(\d+)(?: kB)?""", RegexOption.MULTILINE).findAll(s ?: "").associate { it.groupValues[1] to l(it.groupValues[2]) * 1024 }
    /** /proc/stat → 전체와 코어마다 */
    fun cpuStat(s: String?): Map<String, CpuTicks> {
        val d = LinkedHashMap<String, CpuTicks>()
        for (x in lines(s)) { if (!x.startsWith("cpu")) continue; val p = cols(x); if (p.size < 5) continue; var tot = 0L; var idle = 0L; for (i in 1..minOf(8, p.size - 1)) { val v = l(p[i]); tot += v; if (i == 4 || i == 5) idle += v }; d[p[0]] = CpuTicks(tot - idle, tot) }
        return d
    }
    /** /proc/PID/stat 여러 줄 → pid 마다 utime+stime */
    fun pidStat(s: String?): Map<Int, Long> {
        val d = HashMap<Int, Long>()
        for (x in lines(s)) { val a = x.indexOf('('); val b = x.lastIndexOf(')'); if (a <= 0 || b < a) continue; val pid = x.substring(0, a).trim().toIntOrNull() ?: continue; val p = cols(x.substring(b + 1)); if (p.size < 22) continue; d[pid] = l(p[11]) + l(p[12]) }
        return d
    }
    /** ps -A -o PID,PPID,USER,S,RSS,NAME */
    fun ps(s: String?): List<Proc> = lines(s).mapNotNull { x -> val p = x.trim().split(WS, 6); if (p.size < 6) null else p[0].toIntOrNull()?.let { Proc(it, l(p[1]).toInt(), p[2], p[3], l(p[4]) * 1024, p[5].trim()) } }
    /** /proc/net/dev → lo · 가상 장치를 뺀 받은 · 보낸 바이트 */
    fun netDev(s: String?): Pair<Long, Long> {
        var rx = 0L; var tx = 0L; val skip = listOf("dummy", "tun", "ip_vti", "sit", "ip6", "ifb")
        for (x in lines(s)) { val c = x.indexOf(':'); if (c < 0) continue; val n = x.substring(0, c).trim(); if (n.isEmpty() || ' ' in n || '|' in n || n == "lo" || skip.any(n::startsWith)) continue; val p = cols(x.substring(c + 1)); if (p.size < 9) continue; rx += l(p[0]); tx += l(p[8]) }
        return rx to tx
    }
    /** dumpsys thermalservice 의 현재 온도 */
    fun thermal(s: String?): List<Pair<String, Double>> {
        var b = s ?: ""; val c = b.indexOf("Current temperatures from HAL"); if (c >= 0) b = b.substring(c); val e = b.indexOf("Current cooling devices"); if (e > 0) b = b.substring(0, e)
        return Regex("""Temperature\{mValue=([-\d.]+), mType=(-?\d+), mName=([^,}]+)""").findAll(b).map { it.groupValues[3].trim() to (it.groupValues[1].toDoubleOrNull() ?: 0.0) }.filter { it.second > 0 && it.second < 200 }.distinctBy { it.first }.toList()
    }
    private val LOG = Regex("""^(?:\d{4}-)?(\d\d-\d\d) (\d\d:\d\d:\d\d\.\d+)\s+(?:\w+\s+)??(\d+)\s+(\d+) ([VDIWEFAS]) (.*?)\s*:(?: (.*))?$""")
    /** logcat -v threadtime (연도가 붙은 것 · uid 가 붙은 것도) */
    fun log(s: String): LogLine? { val g = (LOG.find(s) ?: return null).groupValues; return LogLine(g[1], g[2], l(g[3]).toInt(), l(g[4]).toInt(), if (g[5] == "A") 'F' else g[5][0], g[6].trim(), g[7], s) }
    /** df -k 의 마지막 맞는 줄 (전체 · 사용 바이트) */
    fun df(s: String?): Pair<Long, Long> { for (x in lines(s).reversed()) { val p = cols(x); if (p.size >= 6 && l(p[1]) > 0) return l(p[1]) * 1024 to l(p[2]) * 1024 }; return 0L to 0L }
    /** wm size */
    fun wmSize(s: String?): Pair<Int, Int> { val m = Regex("""Override size: (\d+)x(\d+)""").find(s ?: "") ?: Regex("""Physical size: (\d+)x(\d+)""").find(s ?: "") ?: return 0 to 0; return m.groupValues[1].toInt() to m.groupValues[2].toInt() }
    /** dumpsys package 에서 권한 */
    fun permissions(s: String?): List<Perm> {
        val r = LinkedHashMap<String, Perm>(); var mode = 0; var user0 = false; val user = Regex("""^User \d+:.*"""); val row = Regex("""^([\w.\-]+): granted=(true|false)""")
        for (x in lines(s)) {
            val t = x.trim(); if (user.matches(t)) { user0 = t.startsWith("User 0:"); mode = 0 }
            if (t == "install permissions:") { mode = 1; continue }; if (t == "runtime permissions:") { mode = 2; continue }
            val m = row.find(t); if (m == null) { if (mode != 0 && t.endsWith(":") && "granted=" !in t) mode = 0; continue }
            if ((mode == 1 || (mode == 2 && user0)) && m.groupValues[1] !in r) r[m.groupValues[1]] = Perm(m.groupValues[1], m.groupValues[2] == "true", mode == 2)
        }
        return r.values.toList()
    }
    /** dumpsys activity activities 의 맨 앞 앱 */
    fun topActivity(s: String?) = Regex("""(?:topResumedActivity|mResumedActivity|ResumedActivity|mCurrentFocus|mFocusedApp)\S*[=:].*?\s([\w.]+/[\w.$]+)""").find(s ?: "")?.groupValues?.get(1) ?: ""
    /** dumpsys SurfaceFlinger --latency: 최근 화면에 나온 시각들 (ns) */
    fun latency(s: String?): List<Long> = lines(s).drop(1).mapNotNull { x -> val p = cols(x); if (p.size >= 3) l(p[1]).takeIf { it > 0 && it < Long.MAX_VALUE / 2 } else null }
    fun packages(s: String?): List<String> = Regex("""^package:(\S+)""", RegexOption.MULTILINE).findAll(s ?: "").map { it.groupValues[1] }.toList()
    /** 도우미를 못 쓰는 기기: pm list 로 패키지 이름만 */
    fun pm(all: String?, third: String?, off: String?): List<AppItem> {
        val user = packages(third).toSet(); val dis = packages(off).toSet()
        return Regex("""^package:(.+)=([\w.]+)(?:\s+versionCode:(\d+))?(?:\s+uid:(\d+))?""", RegexOption.MULTILINE).findAll(all ?: "").map { m -> val g = m.groupValues; AppItem(g[2], source = g[1], code = l(g[3]), uid = l(g[4]).toInt(), system = g[2] !in user, enabled = g[2] !in dis) }.toList()
    }
    /** 도우미의 앱 목록 (한 줄에 JSON 하나) */
    fun helper(s: String?): List<AppItem> = lines(s).filter { it.startsWith("{") }.mapNotNull { x ->
        val o = runCatching { org.json.JSONObject(x) }.getOrNull() ?: return@mapNotNull null
        AppItem(o.optString("p"), o.optString("l"), o.optString("v"), o.optLong("c"), o.optInt("u"), o.optInt("t"), o.optInt("m"), o.optBoolean("s"), o.optBoolean("e", true), o.optBoolean("d"), o.optBoolean("a"), o.optLong("z"), o.optInt("n"), o.optString("src"), o.optString("i"), o.optLong("f"), o.optLong("w")).takeIf { it.pkg.isNotEmpty() }
    }

    /** '1.2.3.4', '1.2.3.4:5555', '[::1]:5555', 'host', 'adb connect …' → 주소 · 포트 (틀리면 null) */
    fun address(src: String?, port: Int = 5555): Pair<String, Int>? {
        val s = (src ?: "").trim().removePrefix("adb connect ").trim(); if (s.isEmpty() || s.any(Char::isWhitespace)) return null; val host = Regex("^[\\w.\\-]+$")
        fun p(x: String) = x.toIntOrNull()?.takeIf { it in 1..65535 }
        if (s[0] == '[') { val e = s.indexOf(']'); if (e < 0) return null; val h = s.substring(1, e); if (e == s.length - 1) return h to port; return if (s[e + 1] == ':') p(s.substring(e + 2))?.let { h to it } else null }
        val c = s.indexOf(':'); if (c < 0) return if (host.matches(s)) s to port else null
        if (s.indexOf(':', c + 1) > 0) return s to port
        return if (host.matches(s.substring(0, c))) p(s.substring(c + 1))?.let { s.substring(0, c) to it } else null
    }

    /** 나뉜 APK 가운데 이 기기에 필요한 것 고르기 (CPU · 언어 · 화면). 모르는 이름은 모두 넣음 */
    fun pickSplits(names: List<String>, abis: List<String>, density: Int, langs: List<String>): List<String> {
        val re = Regex("""(?:^|[.\-_])config[.\-_](.+)$"""); val abiAll = setOf("arm64_v8a", "armeabi_v7a", "armeabi", "x86_64", "x86", "mips", "mips64", "riscv64")
        val dens = mapOf("ldpi" to 120, "mdpi" to 160, "tvdpi" to 213, "hdpi" to 240, "xhdpi" to 320, "xxhdpi" to 480, "xxxhdpi" to 640)
        val keys = names.associateWith { n -> re.find(n.substringAfterLast('/').substringBeforeLast('.').lowercase())?.groupValues?.get(1)?.replace('-', '_') }
        val abi = abis.map { it.trim().replace('-', '_').lowercase() }.firstOrNull { it in keys.values }
        val have = keys.values.filterNotNull().filter { it in dens }.distinct().sortedBy { dens[it] }; val best = have.firstOrNull { dens[it]!! >= density } ?: have.lastOrNull(); val lang = Regex("^[a-z]{2,3}(_r?[a-z]{2})?$")
        return names.filter { n -> val k = keys[n]; when { k == null -> true; k in abiAll -> k == abi; k in dens -> k == best; lang.matches(k) -> k == "en" || langs.any { it.lowercase().startsWith(k.substringBefore('_')) }; else -> true } }
    }
    /** 터미널 꾸밈 문자(ANSI) 없애기 */
    fun plain(s: String) = s.replace(Regex("\u001B\\[[0-9;?]*[ -/]*[@-~]|\u001B[()][A-Z0-9]|\u001B\\][^\u0007]*\u0007"), "").replace("\r\n", "\n").replace("\u0007", "")
    fun size(n: Long): String = when { n < 1024 -> "$n B"; n < 1L shl 20 -> "%.0f KB".format(java.util.Locale.US, n / 1024.0); n < 1L shl 30 -> "%.1f MB".format(java.util.Locale.US, n / 1048576.0); else -> "%.2f GB".format(java.util.Locale.US, n / 1073741824.0) }
}
