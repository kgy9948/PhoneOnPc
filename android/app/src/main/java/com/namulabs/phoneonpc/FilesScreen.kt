// 파일: 폴더 보기 · 여러 개 고르기 · 이 휴대폰과 주고받기 · 미리 보기 · 이름 바꾸기 · 지우기
package com.namulabs.phoneonpc

import android.graphics.BitmapFactory
import androidx.activity.compose.BackHandler
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.*
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.text.selection.SelectionContainer
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.outlined.InsertDriveFile
import androidx.compose.material.icons.outlined.*
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.namulabs.adb.*
import com.namulabs.phoneonpc.core.Ops
import com.namulabs.phoneonpc.core.Parse
import com.namulabs.theme.*
import java.io.ByteArrayOutputStream
import java.text.DateFormat
import java.util.Date
import java.util.zip.ZipEntry
import java.util.zip.ZipOutputStream

@Composable fun FilesScreen() = NeedDev { d -> Files(d) }
private val lastDir = HashMap<String, String>()
private fun join(a: String, b: String) = a.trimEnd('/') + "/" + b

@OptIn(ExperimentalFoundationApi::class, ExperimentalLayoutApi::class)
@Composable
private fun Files(d: Dev) {
    val ctx = LocalContext.current; val app = ctx.applicationContext; val l = LocalLook.current; var dir by remember(d) { mutableStateOf(lastDir[d.id] ?: "/sdcard") }; val sel = remember(d, dir) { mutableStateListOf<RemoteFile>() }
    var hidden by remember { mutableStateOf(false) }; var sort by remember { mutableIntStateOf(0) }; var menu by remember { mutableStateOf(false) }; var mk by remember { mutableStateOf(false) }; var ren by remember { mutableStateOf<RemoteFile?>(null) }; var view by remember { mutableStateOf<RemoteFile?>(null) }; var goto by remember { mutableStateOf(false) }
    LaunchedEffect(dir) { lastDir[d.id] = dir }
    val load = rememberLoad(d, dir) { d.io { Ops.list(it, dir) } }
    val rows = remember(load.value, hidden, sort) { (load.value ?: emptyList()).filter { hidden || !it.name.startsWith(".") }.sortedWith(compareByDescending<RemoteFile> { it.isDir || it.isLink }.then(when (sort) { 1 -> compareByDescending { it.mtime }; 2 -> compareByDescending { it.size }; else -> compareBy { it.name.lowercase() } })) }
    val top = dir == "/sdcard" || dir == "/"
    BackHandler(sel.isNotEmpty() || !top) { if (sel.isNotEmpty()) sel.clear() else dir = dir.substringBeforeLast('/').ifEmpty { "/" } }
    val up = rememberLauncherForActivityResult(ActivityResultContracts.OpenMultipleDocuments()) { us -> val to = dir; us.forEach { u ->
        Jobs.add(t("보내는 중", "Sending"), { if (dir == to) load.again() }) { j -> Ops.own(to); val s = Save.src(app, u); val c = d.live(); val n = Save.safe(s.name); Hub.ui { j.title = t("보내는 중: ", "Sending: ") + n }; var p = join(to, n); var i = 1; while (c.shell("[ -e ${shellQuote(p)} ]").ok) p = join(to, n.substringBeforeLast('.') + " (${i++})" + n.substringAfterLast('.', "").let { if (it.isEmpty()) "" else ".$it" })
            try { s.open().use { c.push(it, p) { x -> j.progress(x, s.size) } } } catch (e: Throwable) { runCatching { c.shell("rm -f ${shellQuote(p)}") }; throw e }; Ops.scan(c, p); t("보냈습니다: ", "Sent: ") + p } } }
    fun pull(f: List<RemoteFile>) = f.forEach { x ->
        Jobs.add(t("받는 중: ", "Receiving: ") + x.name) { j -> val c = d.live(); t("저장했습니다: ", "Saved: ") + if (x.isDir) Save.put(app, x.name + ".zip") { o -> zip(c, x.path, o, j) } else Save.put(app, x.name) { o -> c.pull(x.path, o) { n -> j.progress(n, x.size) } } }
    }
    fun act(f: (AdbClient) -> Unit) = Hub.work { val e = runCatching { f(d.live()) }.exceptionOrNull(); Hub.ui { sel.clear(); load.again(); if (e != null) if (e.message == "exists") Ui.say = t("같은 이름이 이미 있습니다.", "That name already exists.") else Ui.fail(e) } }
    fun remove(f: List<RemoteFile>) { Ui.ask = Ask(if (f.size == 1) t("${f[0].name} 을(를) 지울까요?", "Delete ${f[0].name}?") else t("${f.size}개를 지울까요?", "Delete ${f.size} items?"), d.title + "\n" + f.take(8).joinToString("\n") { "· " + it.name } + (if (f.size > 8) "\n…" else "") + "\n\n" + t("기기에서 바로 지워지며 되돌릴 수 없습니다. 폴더는 안의 것까지 지웁니다.", "This happens on the device right away and can't be undone. Folders are deleted with everything inside."), t("지우기", "Delete"), true) { act { Ops.delete(it, f.map { x -> x.path }) } } }
    val list = @Composable {
        NowPage(t("파일", "Files"), load.value?.let { t("${rows.size}개", if (rows.size == 1) "1 item" else "${rows.size} items") }, actions = { IconBtn(Icons.Outlined.MoreVert, t("더 보기", "More")) { menu = true }
            DropdownMenu(menu, { menu = false }, containerColor = l.surface) { @Composable fun it(s: String, f: () -> Unit) = DropdownMenuItem({ Text(s) }, { menu = false; f() })
                it(t("새 폴더", "New folder")) { mk = true }; it(t("새로 고침", "Refresh")) { load.again() }; it(t("위치 넣기", "Go to path")) { goto = true }; it(if (hidden) t("숨긴 파일 감추기", "Hide hidden files") else t("숨긴 파일 보기", "Show hidden files")) { hidden = !hidden }
                HorizontalDivider(color = l.line); listOf(t("이름순", "By name"), t("최근 바뀐 순", "By date"), t("큰 순", "By size")).forEachIndexed { i, s -> it((if (sort == i) "✓ " else "") + s) { sort = i } } }
            DevPick() }, full = true, dock = {
            if (sel.isEmpty()) NowDock { NowBtn(t("여기로 보내기", "Send files here"), kind = Kind.FILL, icon = Icons.Outlined.Upload) { up.launch(arrayOf("*/*")) } }
            else NowDock(t("${sel.size}개 고름", "${sel.size} selected")) { NowBtn(t("지우기", "Delete"), kind = Kind.DANGER) { remove(sel.toList()) }; if (sel.size == 1) NowBtn(t("이름", "Rename")) { ren = sel[0] }; NowBtn(t("받기", "Receive"), kind = Kind.FILL, icon = Icons.Outlined.Download) { pull(sel.toList()); sel.clear() } }
        }) {
            Row(Modifier.nowColumn().horizontalScroll(rememberScrollState()).padding(horizontal = 12.dp), verticalAlignment = Alignment.CenterVertically) {
                val parts = dir.trim('/').split('/').filter { it.isNotEmpty() }; Crumb("/") { dir = "/" }
                parts.forEachIndexed { i, p -> if (i > 0) Sub("/"); Crumb(p) { dir = "/" + parts.take(i + 1).joinToString("/") } }
            }
            Loaded(load) { if (rows.isEmpty()) Column(Modifier.nowColumn()) { NowEmpty(t("빈 폴더입니다.", "This folder is empty.")) } else LazyColumn(Modifier.fillMaxSize().nowColumn(), contentPadding = PaddingValues(vertical = 6.dp)) { items(rows, { it.name }) { f ->
                val on = sel.any { it.name == f.name }; fun flip() { if (on) sel.removeAll { it.name == f.name } else sel += f }
                Row(Modifier.fillMaxWidth().marked(on || view?.path == f.path).combinedClickable(onLongClick = { flip() }) { if (sel.isNotEmpty()) flip() else if (f.isDir || f.isLink) dir = f.path else view = f }.heightIn(min = 56.dp).padding(start = 16.dp, end = 4.dp), Arrangement.spacedBy(14.dp), Alignment.CenterVertically) {
                    Icon(if (f.isDir) Icons.Outlined.Folder else if (f.isLink) Icons.Outlined.FolderSpecial else if (isImage(f.name)) Icons.Outlined.Image else Icons.AutoMirrored.Outlined.InsertDriveFile, null, tint = if (f.isDir || f.isLink) l.accent else l.sub)
                    Column(Modifier.weight(1f)) { Body(f.name, max = 2); Sub((if (f.isDir || f.isLink) "" else Parse.size(f.size) + " · ") + when_(f.mtime), max = 1) }
                    NowCheck(on, { flip() })
                }
            } } }
        }
    }
    NowListDetail(view != null, { view = null }, 420.dp, t("파일을 누르면 여기에 미리 보여 줍니다.", "Tap a file to preview it here."), list) { view?.let { f -> key(f.path) { Preview(d, f, { view = null }, { pull(listOf(f)) }, { ren = f }) { view = null; remove(listOf(f)) } } } }
    if (mk) InputDialog(t("새 폴더", "New folder"), "", t("만들기", "Create"), close = { mk = false }) { n -> act { Ops.mkdir(it, join(dir, n.replace("/", "_"))) } }
    if (goto) InputDialog(t("위치 넣기", "Go to path"), dir, t("가기", "Go"), close = { goto = false }) { n -> dir = ("/" + n.trim('/')).ifEmpty { "/" } }
    ren?.let { f -> InputDialog(t("이름 바꾸기", "Rename"), f.name, t("바꾸기", "Rename"), close = { ren = null }) { n -> if (n != f.name) { view = null; act { Ops.move(it, f.path, join(f.path.substringBeforeLast('/'), n.replace("/", "_"))) } } } }
}
@Composable private fun Crumb(s: String, f: () -> Unit) = Text(s, Modifier.clip(LocalLook.current.btn).clickable(onClick = f).heightIn(min = 44.dp).wrapContentHeight().padding(horizontal = 7.dp), color = LocalLook.current.text, fontSize = 14.sp, maxLines = 1)
private fun when_(s: Long) = if (s <= 0) "" else DateFormat.getDateTimeInstance(DateFormat.SHORT, DateFormat.SHORT).format(Date(s * 1000))
private fun isImage(n: String) = n.substringAfterLast('.', "").lowercase() in setOf("jpg", "jpeg", "png", "gif", "webp", "bmp", "heic")
private fun isText(n: String) = n.substringAfterLast('.', "").lowercase() in setOf("txt", "log", "md", "json", "xml", "csv", "ini", "conf", "prop", "yml", "yaml", "html", "js", "css", "kt", "java", "py", "sh", "srt")

/** 폴더 하나를 묶어서 받기 */
private fun zip(c: AdbClient, root: String, to: java.io.OutputStream, j: Job) = c.sync().use { s -> ZipOutputStream(to).use { z ->
    var done = 0L; val base = root.substringBeforeLast('/').length + 1
    fun walk(p: String) { for (f in s.list(p)) { if (f.name == "." || f.name == "..") continue; if (j.cancelled) throw Job.Stopped(); if (f.isDir) walk(f.path) else if (f.isFile) { z.putNextEntry(ZipEntry(f.path.substring(base))); s.pull(f.path, object : java.io.OutputStream() { override fun write(b: Int) = z.write(b); override fun write(b: ByteArray, o: Int, n: Int) = z.write(b, o, n) }) { j.progress(done + it, 0) }; z.closeEntry(); done += f.size } } }
    walk(root)
} }

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun Preview(d: Dev, f: RemoteFile, back: () -> Unit, get: () -> Unit, rename: () -> Unit, remove: () -> Unit) {
    val ctx = LocalContext.current; val can = (isImage(f.name) && f.size < 40L shl 20) || (isText(f.name))
    val load = rememberLoad(d, f.path) { if (!can) null else d.io { c -> if (isImage(f.name)) { val o = ByteArrayOutputStream(); c.pull(f.path, o); val b = o.toByteArray(); val s = BitmapFactory.Options().apply { inJustDecodeBounds = true }; BitmapFactory.decodeByteArray(b, 0, b.size, s); s.inSampleSize = maxOf(1, maxOf(s.outWidth, s.outHeight) / 2000); s.inJustDecodeBounds = false; BitmapFactory.decodeByteArray(b, 0, b.size, s)?.asImageBitmap() } else String(c.exec("head -c 200000 ${shellQuote(f.path)}")) } }
    NowPage(f.name, Parse.size(f.size) + " · " + when_(f.mtime), onBack = if (wide() == Wide.EXPANDED) null else back, dock = { NowDock { NowBtn(t("지우기", "Delete"), kind = Kind.DANGER, onClick = remove); NowBtn(t("이름", "Rename"), onClick = rename); NowBtn(t("받기", "Receive"), kind = Kind.FILL, icon = Icons.Outlined.Download, onClick = get) } }) {
        if (!can) Sub(t("미리 볼 수 없는 파일입니다. 받아서 열어 보세요.", "This file can't be previewed. Receive it and open it.")) else if (load.busy) NowDots() else if (load.error != null) Sub(load.error!!)
        else when (val v = load.value) { is androidx.compose.ui.graphics.ImageBitmap -> Image(v, f.name, Modifier.fillMaxWidth().clip(LocalLook.current.card), contentScale = ContentScale.FillWidth); is String -> SelectionContainer { Mono(v) }; else -> Sub(t("파일을 읽지 못했습니다.", "Couldn't read the file.")) }
    }
}
