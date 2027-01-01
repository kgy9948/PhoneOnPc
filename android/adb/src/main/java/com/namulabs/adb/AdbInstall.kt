// 앱 설치: 기기에 파일을 남기지 않고 바로 흘려 넣음. 나뉜 APK 는 세션 하나로
package com.namulabs.adb

import java.io.File
import java.io.InputStream

/** One APK to send; [open] is called once. [size] must be exact. */
class ApkPart(val name: String, val size: Long, val open: () -> InputStream) { constructor(f: File) : this(f.name, f.length(), { f.inputStream() }) }

/**
 * Options of `pm install`. The user is always the main one (0): never dual-app or secure-folder copies.
 * Flags the phone's Android version does not know are left out.
 */
class InstallOptions(
    val replace: Boolean = true,
    /** Older version over a newer one (debuggable apps, or phones that allow it) */ val downgrade: Boolean = false,
    val grantPermissions: Boolean = false, val allowTest: Boolean = true,
    /** Apps made for very old Android versions (Android 14+) */ val bypassLowTargetSdk: Boolean = false,
    /** Package shown as the installer, e.g. com.android.vending */ val installer: String? = null,
    /** Skip Play Protect's check of apps installed by adb (Android 14+) */ val skipVerification: Boolean = false,
    /** 0 auto, 1 internal only, 2 prefer external */ val location: Int = 0,
    val abi: String? = null,
    /** Further raw `pm install` flags, one element per word */ val extra: List<String> = emptyList(),
) {
    internal fun flags(sdk: Int): String = buildList {
        if (replace) add("-r"); if (downgrade) add("-d"); if (grantPermissions && sdk >= 23) add("-g"); if (allowTest) add("-t")
        if (bypassLowTargetSdk && sdk >= 34) add("--bypass-low-target-sdk-block"); if (skipVerification && sdk >= 34) add("--skip-verification")
        if (installer != null) { add("-i"); add(shellQuote(installer)) }; if (location in 1..2) { add("--install-location"); add("$location") }; if (abi != null) { add("--abi"); add(shellQuote(abi)) }
        extra.forEach { add(shellQuote(it)) }; add("--user"); add("0")
    }.joinToString(" ")
}

private fun fail(text: String): Nothing { val t = text.trim(); val code = Regex("INSTALL_[A-Z_]+|DELETE_[A-Z_]+").find(t)?.value; throw AdbException(AdbException.Kind.INSTALL, if (code != null && !t.startsWith(code)) "$code: $t" else t.ifEmpty { "INSTALL_FAILED_ABORTED" }) }
val AdbClient.sdk: Int get() = shell("getprop ro.build.version.sdk").out.trim().toIntOrNull() ?: 0

/**
 * Installs one app: a single APK or all its splits. [progress] gets (sent, total) bytes; [cancelled] is asked between blocks.
 * Throws [AdbException] with kind INSTALL and the package manager's text.
 */
fun AdbClient.install(parts: List<ApkPart>, options: InstallOptions = InstallOptions(), cancelled: () -> Boolean = { false }, progress: (Long, Long) -> Unit = { _, _ -> }) {
    require(parts.isNotEmpty()) { "no APK" }; val sdk = sdk; val pm = if ("cmd" in features) "cmd package" else "pm"; val run = if ("cmd" in features) "exec:" else "shell:"; val total = parts.sumOf { it.size }; var sent = 0L
    val made = shell("$pm install-create ${options.flags(sdk)} -S $total"); val id = Regex("""\[(\d+)]""").find(made.out)?.groupValues?.get(1) ?: fail(made.all); var done = false
    try {
        parts.forEachIndexed { k, p ->
            open("$run$pm install-write -S ${p.size} $id ${k}_${p.name.replace(Regex("[^A-Za-z0-9._-]"), "_").takeLast(80)} -").use { s ->
                s.timeoutMs = 120_000; val b = ByteArray(262_144); var left = p.size
                try { p.open().use { i -> while (left > 0) { if (cancelled()) throw AdbException(AdbException.Kind.INSTALL, "INSTALL_FAILED_ABORTED: cancelled"); val n = i.read(b, 0, minOf(b.size.toLong(), left).toInt()); if (n < 0) throw AdbException(AdbException.Kind.INSTALL, "${p.name} is shorter than expected"); s.output.write(b, 0, n); left -= n; sent += n; progress(sent, total) } } }
                catch (e: AdbException) { if (e.kind != AdbException.Kind.CLOSED || isClosed) throw e }   // 기기가 먼저 끊음 → 이유는 아래 글에
                val r = String(s.input.readBytes()); if ("Success" !in r) fail(r)
            }
        }
        val r = shell("$pm install-commit $id", null, 300_000); if ("Success" !in r.all) fail(r.all); done = true
    } finally { if (!done && !isClosed) runCatching { shell("$pm install-abandon $id") } }
}
fun AdbClient.install(apk: File, options: InstallOptions = InstallOptions(), progress: (Long, Long) -> Unit = { _, _ -> }) = install(listOf(ApkPart(apk)), options, { false }, progress)

/** Compiles an installed app ahead of time: "speed-profile", "speed", "verify" … */
fun AdbClient.compile(pkg: String, mode: String = "speed-profile") { val r = shell("cmd package compile -m ${shellQuote(mode)} -f ${shellQuote(pkg)}", null, 300_000); if ("Success" !in r.all) throw AdbException(AdbException.Kind.REMOTE, r.all) }

fun AdbClient.uninstall(pkg: String, keepData: Boolean = false) { val r = shell("pm uninstall ${if (keepData) "-k " else ""}--user 0 ${shellQuote(pkg)}"); if ("Success" !in r.all) fail(r.all) }
