// 오래 걸리는 일 하나씩 차례로 (주고받기 · 설치 · 꺼내기) + 이 휴대폰에 저장 · 공유
package com.namulabs.phoneonpc

import android.content.ClipData
import android.content.ContentValues
import android.content.Context
import android.content.Intent
import android.net.Uri
import android.os.Build
import android.os.Environment
import android.provider.MediaStore
import android.provider.OpenableColumns
import android.webkit.MimeTypeMap
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateListOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import androidx.core.content.FileProvider
import java.io.File
import java.io.IOException
import java.io.OutputStream
import java.util.concurrent.Executors

class Job(title: String) {
    var title by mutableStateOf(title)
    var note by mutableStateOf(""); var part by mutableStateOf<Float?>(null); var over by mutableStateOf(false); var bad by mutableStateOf<String?>(null); var result by mutableStateOf<String?>(null)
    @Volatile var cancelled = false; private var shown = 0L
    fun progress(done: Long, total: Long) {
        if (cancelled) throw Stopped(); val now = System.currentTimeMillis(); if (now - shown < 120 && done < total) return; shown = now
        Hub.ui { part = if (total > 0) (done.toFloat() / total).coerceIn(0f, 1f) else null; note = com.namulabs.phoneonpc.core.Parse.size(done) + if (total > 0) " / " + com.namulabs.phoneonpc.core.Parse.size(total) else "" }
    }
    class Stopped : IOException("stopped")
}

object Jobs {
    val list = mutableStateListOf<Job>(); private val one = Executors.newSingleThreadExecutor { Thread(it, "adb-job").apply { isDaemon = true } }
    val busy get() = list.any { !it.over }
    /** f 는 끝난 뒤 보여 줄 말을 돌려줌 */
    fun add(title: String, done: () -> Unit = {}, f: (Job) -> String) {
        val j = Job(title); list += j; JobService.start()
        one.execute {
            val r = runCatching { if (j.cancelled) throw Job.Stopped(); f(j) }
            Hub.ui {
                j.over = true; val e = r.exceptionOrNull()
                if (e == null) { j.result = r.getOrNull(); done() } else if (j.cancelled || e is Job.Stopped) list.remove(j) else { j.bad = Explain.error(e); Log.add("job failed: ${e.message}") }
                while (list.count { it.over } > 4) list.remove(list.first { it.over })
            }
        }
    }
}

/** 하는 일이 있는 동안 앱을 내려놓아도 이어지게 하는 알림. 끝나면 스스로 사라짐 */
class JobService : android.app.Service() {
    private val h = android.os.Handler(android.os.Looper.getMainLooper())
    private val tick = object : Runnable { override fun run() { if (!Jobs.busy) { stopForeground(STOP_FOREGROUND_REMOVE); stopSelf() } else { getSystemService(android.app.NotificationManager::class.java).notify(ID, note()); h.postDelayed(this, 1000) } } }
    override fun onBind(i: Intent?) = null
    override fun onStartCommand(i: Intent?, f: Int, id: Int): Int {
        if (Build.VERSION.SDK_INT >= 29) startForeground(ID, note(), android.content.pm.ServiceInfo.FOREGROUND_SERVICE_TYPE_DATA_SYNC) else startForeground(ID, note())
        h.removeCallbacks(tick); h.postDelayed(tick, 500); return START_NOT_STICKY
    }
    override fun onTimeout(startId: Int, type: Int) { stopSelf() }
    override fun onDestroy() { h.removeCallbacks(tick); super.onDestroy() }
    private fun note(): android.app.Notification {
        getSystemService(android.app.NotificationManager::class.java).createNotificationChannel(android.app.NotificationChannel(CH, t("주고받기 · 설치", "Transfers and installs"), android.app.NotificationManager.IMPORTANCE_LOW))
        val j = Jobs.list.firstOrNull { !it.over }; val p = j?.part
        return android.app.Notification.Builder(this, CH).setSmallIcon(R.drawable.ic_stat).setColor(0xFF000000.toInt() or BRAND).setContentTitle(j?.title ?: APP).setContentText(j?.note).setProgress(100, ((p ?: 0f) * 100).toInt(), p == null).setOngoing(true).setOnlyAlertOnce(true)
            .setContentIntent(android.app.PendingIntent.getActivity(this, 3, Intent(this, MainActivity::class.java).addFlags(Intent.FLAG_ACTIVITY_SINGLE_TOP), android.app.PendingIntent.FLAG_IMMUTABLE)).build()
    }
    companion object { private const val CH = "jobs"; private const val ID = 12; fun start() { runCatching { androidx.core.content.ContextCompat.startForegroundService(App.me, Intent(App.me, JobService::class.java)) }.onFailure { Log.add("job service: ${it.message}") } } }
}

object Save {
    const val DIR = "$APP"
    fun mime(name: String) = MimeTypeMap.getSingleton().getMimeTypeFromExtension(name.substringAfterLast('.', "").lowercase()) ?: "application/octet-stream"
    fun safe(n: String) = n.replace(Regex("[\\\\/:*?\"<>|\\x00-\\x1f]"), "_").trim().ifEmpty { "file" }.take(120)
    /** 이 휴대폰의 다운로드(또는 사진) › PhoneOnPc 에 저장하고, 저장한 곳을 돌려줌. 쓰다 실패하면 지움 */
    fun put(c: Context, name0: String, image: Boolean = false, write: (OutputStream) -> Unit): String {
        val name = safe(name0)
        if (Build.VERSION.SDK_INT < 29) {   // Android 8 · 9: 저장소 권한을 받지 않고 앱 폴더에
            val dir = File(c.getExternalFilesDir(null) ?: c.filesDir, if (image) "Pictures" else "Download").apply { mkdirs() }; var f = File(dir, name); var i = 1; while (f.exists()) f = File(dir, name.substringBeforeLast('.') + " (${i++})." + name.substringAfterLast('.', ""))
            try { f.outputStream().buffered().use(write) } catch (e: Throwable) { f.delete(); throw e }; return f.path
        }
        val base = if (image) MediaStore.Images.Media.EXTERNAL_CONTENT_URI else MediaStore.Downloads.EXTERNAL_CONTENT_URI; val dir = (if (image) Environment.DIRECTORY_PICTURES else Environment.DIRECTORY_DOWNLOADS) + "/" + DIR; val r = c.contentResolver
        val u = r.insert(base, ContentValues().apply { put(MediaStore.MediaColumns.DISPLAY_NAME, name); put(MediaStore.MediaColumns.MIME_TYPE, mime(name)); put(MediaStore.MediaColumns.RELATIVE_PATH, dir); put(MediaStore.MediaColumns.IS_PENDING, 1) }) ?: throw IOException("no storage")
        try { (r.openOutputStream(u) ?: throw IOException("no storage")).buffered(1 shl 16).use(write); r.update(u, ContentValues().apply { put(MediaStore.MediaColumns.IS_PENDING, 0) }, null, null) } catch (e: Throwable) { runCatching { r.delete(u, null, null) }; throw e }
        return "$dir/$name"
    }
    fun share(c: Context, f: File, mime: String) {
        val u = FileProvider.getUriForFile(c, c.packageName + ".files", f)
        c.startActivity(Intent.createChooser(Intent(Intent.ACTION_SEND).setType(mime).putExtra(Intent.EXTRA_STREAM, u).addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION).apply { clipData = ClipData.newRawUri("", u) }, null).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK))
    }
    fun temp(c: Context, name: String) = File(File(c.cacheDir, "share").apply { mkdirs() }, safe(name))
    /** 고른 파일의 이름과 크기 */
    fun src(c: Context, u: Uri): com.namulabs.phoneonpc.core.Ops.Src {
        var name = u.lastPathSegment?.substringAfterLast('/') ?: "file"; var size = -1L
        runCatching { c.contentResolver.query(u, arrayOf(OpenableColumns.DISPLAY_NAME, OpenableColumns.SIZE), null, null, null)?.use { q -> if (q.moveToFirst()) { q.getString(0)?.let { name = it }; if (!q.isNull(1)) size = q.getLong(1) } } }
        if (size < 0) size = runCatching { c.contentResolver.openAssetFileDescriptor(u, "r")?.use { it.length } }.getOrNull() ?: -1
        return com.namulabs.phoneonpc.core.Ops.Src(name, size) { c.contentResolver.openInputStream(u) ?: throw IOException("No such file or directory") }
    }
}
