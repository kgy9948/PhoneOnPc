package com.namulabs.adb

import androidx.test.platform.app.InstrumentationRegistry
import org.junit.Assert.*
import org.junit.Test
import java.io.File

/** 기기 안에서 자기 자신에게 (Android 기본 TLS · mDNS). 짝짓기 창을 연 채로:
 *  adb -s emulator-5580 shell am instrument -w -e code 123456 com.namulabs.adb.test/androidx.test.runner.AndroidJUnitRunner */
class SelfTest {
    @Test fun self() {
        val ctx = InstrumentationRegistry.getInstrumentation().targetContext; val code = InstrumentationRegistry.getArguments().getString("code")
        val keys = AdbKeys.loadOrCreate(File(ctx.noBackupFilesDir, "adb"), "SelfTest")
        AdbSelf(ctx, keys).use { me ->
            if (code != null) me.pair(code); assertTrue(me.paired)
            val c = me.client(); assertTrue("uid=2000" in c.sh("id")); c.push("hi".toByteArray().inputStream(), "/data/local/tmp/adb-self.txt"); assertEquals("hi", c.sh("cat /data/local/tmp/adb-self.txt; rm /data/local/tmp/adb-self.txt"))
            c.close(); assertFalse(me.connected); assertTrue("uid=2000" in me.client().sh("id"))
        }
    }
}
