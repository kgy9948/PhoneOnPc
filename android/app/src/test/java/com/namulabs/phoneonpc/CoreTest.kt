package com.namulabs.phoneonpc

import com.namulabs.phoneonpc.core.*
import org.junit.Assert.*
import org.junit.Test
import java.io.ByteArrayInputStream
import java.io.ByteArrayOutputStream
import java.io.DataInputStream
import java.io.DataOutputStream

class CoreTest {
    @Test fun addresses() {
        assertEquals("1.2.3.4" to 5555, Parse.address("1.2.3.4")); assertEquals("1.2.3.4" to 37123, Parse.address(" 1.2.3.4:37123 ")); assertEquals("1.2.3.4" to 5, Parse.address("adb connect 1.2.3.4:5"))
        assertEquals("fe80::1" to 40, Parse.address("[fe80::1]:40")); assertEquals("::1" to 5555, Parse.address("[::1]")); assertEquals("fe80::1" to 5555, Parse.address("fe80::1")); assertEquals("tv.local" to 5555, Parse.address("tv.local"))
        for (x in listOf("", "  ", "1.2.3.4:0", "1.2.3.4:70000", "a b", "a;b", "1.2.3.4:x", "[::1", "[::1]5")) assertNull(x, Parse.address(x))
    }
    @Test fun batteryAndProps() {
        val b = Parse.battery("Current Battery Service state:\n  AC powered: false\n  USB powered: true\n  status: 2\n  level: 40\n  scale: 50\n  voltage: 4100\n  temperature: 305\n")
        assertEquals(80, b.level); assertEquals(30.5, b.temp, .01); assertEquals(4.1, b.volt, .001); assertTrue(b.charging); assertEquals("USB", b.plug); assertEquals(-1, Parse.battery("x").level)
        val p = Parse.getProp("[a.b]: [1]\r\n[c]: [line1\nline2]\n[d]: []\n"); assertEquals("1", p["a.b"]); assertEquals("line1\nline2", p["c"]); assertEquals("", p["d"])
    }
    @Test fun system() {
        val c = Parse.cpuStat("cpu  10 0 10 70 10 0 0 0 0 0\ncpu0 1 0 1 7 1 0 0 0\nintr 5"); assertEquals(100, c["cpu"]!!.total); assertEquals(20, c["cpu"]!!.busy); assertEquals(2, c.size)
        val ps = Parse.ps("  PID  PPID USER S   RSS NAME\n    1     0 root S  2048 init\n 4321   500 u0_a9 R 10 com.a.b:svc x\n"); assertEquals(2, ps.size); assertEquals(2048L * 1024, ps[0].rss); assertEquals("com.a.b:svc x", ps[1].name)
        val t = Parse.pidStat("77 (a) b) S " + (4..52).joinToString(" ")); assertEquals(29L, t[77])
        assertEquals(100L to 50L, Parse.netDev("Inter-| Receive\n face |bytes\n    lo: 9 9 9 9 9 9 9 9 9\n wlan0: 100 1 0 0 0 0 0 0 50 1\n dummy0: 7 1 0 0 0 0 0 0 7 1"))
        assertEquals(listOf("CPU" to 41.5), Parse.thermal("Cached temperatures:\n Temperature{mValue=1, mType=0, mName=X, mStatus=0}\nCurrent temperatures from HAL:\n Temperature{mValue=41.5, mType=0, mName=CPU, mStatus=0}\nCurrent cooling devices from HAL:"))
        assertEquals(1000L * 1024 to 400L * 1024, Parse.df("Filesystem 1K-blocks Used Available Use% Mounted on\n/dev/x 1000 400 600 40% /data")); assertEquals(720 to 1280, Parse.wmSize("Physical size: 1080x1920\nOverride size: 720x1280"))
        assertEquals("com.a/.Main", Parse.topActivity("  topResumedActivity=ActivityRecord{1 u0 com.a/.Main t5}")); assertEquals(listOf(5L, 9L), Parse.latency("16666666\n1\t5\t6\n0\t0\t0\n2\t9\t9\n3\t9223372036854775807\t1"))
    }
    @Test fun logs() {
        val x = Parse.log("12-24 03:04:05.678  1000  1234  5678 E Act:Mgr : hello: world")!!; assertEquals('E', x.level); assertEquals(1234, x.pid); assertEquals("hello: world", x.text.trim()); assertEquals("03:04:05.678", x.time); assertNull(Parse.log("--------- beginning of main"))
    }
    @Test fun packages() {
        val l = Parse.pm("package:/data/app/a/base.apk=com.a versionCode:7 uid:10100\npackage:/system/b.apk=com.b versionCode:1 uid:1000", "package:com.a", "package:com.b"); assertFalse(l[0].system); assertTrue(l[1].system); assertFalse(l[1].enabled); assertEquals(7L, l[0].code)
        val h = Parse.helper("junk\n{\"p\":\"com.a\",\"l\":\"앱\",\"v\":\"1.0\",\"c\":7,\"s\":false,\"e\":true,\"z\":2048}\n{bad"); assertEquals(1, h.size); assertEquals("앱", h[0].name)
        val p = Parse.permissions("  install permissions:\n    a.INTERNET: granted=true\n  User 0: ceDataInode=1\n    runtime permissions:\n      a.CAMERA: granted=false, flags=[ ]\n  User 10: x\n    runtime permissions:\n      a.MIC: granted=true"); assertEquals(listOf("a.INTERNET", "a.CAMERA"), p.map { it.name }); assertTrue(p[1].runtime); assertFalse(p[1].granted)
    }
    @Test fun splits() {
        val n = listOf("base.apk", "split_config.arm64_v8a.apk", "split_config.armeabi_v7a.apk", "split_config.xxhdpi.apk", "split_config.hdpi.apk", "split_config.ko.apk", "split_config.fr.apk", "split_config.en.apk", "feature_map.apk")
        assertEquals(listOf("base.apk", "split_config.arm64_v8a.apk", "split_config.xxhdpi.apk", "split_config.ko.apk", "split_config.en.apk", "feature_map.apk"), Parse.pickSplits(n, listOf("arm64-v8a", "armeabi-v7a"), 420, listOf("ko-KR")))
        assertEquals("split_config.xxhdpi.apk", Parse.pickSplits(n, listOf("x86"), 640, listOf("en")).first { "hdpi" in it })
    }
    @Test fun text() {
        assertEquals("red ok\nx", Parse.plain("\u001B[31mred\u001B[0m ok\r\nx")); val u = Utf8(); val b = "가나a".toByteArray(); assertEquals("", u.add(b, 2)); assertEquals("가나a", u.add(b.copyOfRange(2, b.size), b.size - 2))
        val r = Log.redact("to 192.168.0.12:5555 adb-R5CT1234-abcdef me@x.com code 123456"); for (s in listOf("192.168", "R5CT", "me@", "123456")) assertFalse(s, s in r)
    }
    @Test fun scrcpyCommand() {
        val c = Scrcpy.command(0x1a, MirrorOpt(1280, 8, 60, true, true), 30); assertTrue(c, "Server 5.2 scid=0000001a" in c && "audio_codec=raw" in c && "video_bit_rate=8000000" in c && "new_display" !in c); assertTrue("audio=false" in Scrcpy.command(1, MirrorOpt(), 29)); assertTrue("control=false" in Scrcpy.command(1, MirrorOpt(control = false), 34)); assertEquals("localabstract:scrcpy_0000001a", Scrcpy.socket(0x1a))
    }
    @Test fun scrcpyPackets() {
        val o = ByteArrayOutputStream(); DataOutputStream(o).apply { writeInt(1 shl 31); writeInt(720); writeInt(1280); writeLong(1L shl 62); writeInt(3); write(byteArrayOf(1, 2, 3)); writeLong((1L shl 61) or 99); writeInt(1); write(7) }
        val i = DataInputStream(ByteArrayInputStream(o.toByteArray())); val s = Scrcpy.read(i); assertTrue(s.session); assertEquals(720, s.width); assertEquals(1280, s.height); val c = Scrcpy.read(i); assertTrue(c.config); assertEquals(3, c.data.size); val k = Scrcpy.read(i); assertTrue(k.key && !k.config); assertEquals(99L, k.pts)
    }
    @Test fun scrcpyControl() {
        val t = Scrcpy.touch(0, 3, 10, 20, 720, 1280, 1f); assertEquals(32, t.size); val i = DataInputStream(ByteArrayInputStream(t)); assertEquals(2, i.readUnsignedByte()); assertEquals(0, i.readUnsignedByte()); assertEquals(3L, i.readLong()); assertEquals(10, i.readInt()); assertEquals(20, i.readInt()); assertEquals(720, i.readUnsignedShort()); assertEquals(1280, i.readUnsignedShort()); assertEquals(0xFFFF, i.readUnsignedShort())
        assertEquals(14, Scrcpy.key(0, 4).size); assertEquals(21, Scrcpy.scroll(1, 1, 2, 2, 0f, 1f).size); assertEquals(2048, Scrcpy.i16(1f / 16)); assertEquals(1 + 8 + 1 + 4 + 6, Scrcpy.setClipboard("가나", true).size)
        assertTrue(Scrcpy.typable("a b!")); assertFalse(Scrcpy.typable("가"))
    }
    @Test fun otherUsers() {
        for (p in listOf("/storage/emulated/95/DCIM", "/storage/emulated/0/../95", "/data/user/150", "/mnt/user/10/x", "/data/media/95/")) assertTrue(p, Ops.foreign(p))
        for (p in listOf("/sdcard/95", "/storage/emulated/0/DCIM", "/storage/emulated/0", "/data/local/tmp", "/", "/storage/emulated", "/data/user/0/x")) assertFalse(p, Ops.foreign(p))
    }

    /** 네트워크에서 보인 것을 아는 기기의 새 주소로 믿는 기준 */
    @Test fun trust() {
        assertTrue("wireless debugging moves to a new port", Trust.follow(true, false, true)); assertFalse("the old protocol can't take its place", Trust.follow(true, true, false)); assertFalse(Trust.follow(true, false, false))
        assertTrue("an old-style device stays at its address", Trust.follow(false, true, false)); assertFalse("but nobody can move it", Trust.follow(false, false, false)); assertFalse(Trust.follow(false, false, true))
        assertTrue(Trust.follow(null, false, true)); assertTrue(Trust.follow(null, true, false)); assertFalse(Trust.follow(null, false, false))
    }
}
