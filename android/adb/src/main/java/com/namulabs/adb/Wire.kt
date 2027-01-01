// ADB 메시지 한 개 (머리 24바이트 + 내용)
package com.namulabs.adb

import java.io.EOFException
import java.io.IOException
import java.io.InputStream
import java.nio.ByteBuffer
import java.nio.ByteOrder

/** What went wrong, so an app can show its own wording. [message] is a short English text for logs. */
class AdbException(val kind: Kind, message: String, cause: Throwable? = null) : IOException(message, cause) {
    enum class Kind {
        /** Nothing listens there, or no route: wrong address/port, debugging off, other network. */
        UNREACHABLE,
        /** The phone does not know our key: it needs pairing (wireless debugging) or a tap on "Allow". */
        NOT_AUTHORIZED,
        /** Pairing: the 6-digit code is wrong or the pairing window was closed. */
        WRONG_CODE,
        TIMEOUT, CLOSED, PROTOCOL,
        /** The phone refused a service, file or command; [message] is the phone's own text. */
        REMOTE,
        /** Package manager said no; [message] starts with INSTALL_FAILED_… when it gave a code. */
        INSTALL,
        /** This Android version cannot do it (see message). */
        UNSUPPORTED,
    }
}

internal class Packet(val cmd: Int, val arg0: Int, val arg1: Int, val data: ByteArray = NONE, val len: Int = data.size) {
    companion object {
        val NONE = ByteArray(0)
        const val CNXN = 0x4e584e43; const val OPEN = 0x4e45504f; const val OKAY = 0x59414b4f
        const val CLSE = 0x45534c43; const val WRTE = 0x45545257; const val AUTH = 0x48545541; const val STLS = 0x534c5453
        const val TOKEN_SIZE = 20; const val AUTH_TOKEN = 1; const val AUTH_SIGNATURE = 2; const val AUTH_PUBKEY = 3
        const val VERSION = 0x01000001; const val VERSION_NO_SUM = 0x01000001; const val STLS_VERSION = 0x01000000
        const val MAX_DATA = 1024 * 1024
        fun name(c: Int) = String(ByteBuffer.allocate(4).order(ByteOrder.LITTLE_ENDIAN).putInt(c).array(), Charsets.ISO_8859_1)

        fun sum(d: ByteArray, n: Int): Int { var s = 0; for (i in 0 until n) s += d[i].toInt() and 0xff; return s }

        fun read(i: InputStream, max: Int = MAX_DATA): Packet {
            val h = ByteBuffer.wrap(i.exact(24)).order(ByteOrder.LITTLE_ENDIAN)
            val cmd = h.int; val a0 = h.int; val a1 = h.int; val len = h.int; h.int; val magic = h.int
            if (cmd xor magic != -1) throw AdbException(AdbException.Kind.PROTOCOL, "bad packet")
            if (len < 0 || len > max) throw AdbException(AdbException.Kind.PROTOCOL, "packet too big: $len")
            return Packet(cmd, a0, a1, if (len == 0) NONE else i.exact(len))
        }
    }
    /** header + data in one array, so that a small packet leaves in one TCP segment */
    fun bytes(withSum: Boolean): ByteArray {
        val b = ByteBuffer.allocate(24 + len).order(ByteOrder.LITTLE_ENDIAN)
        b.putInt(cmd).putInt(arg0).putInt(arg1).putInt(len).putInt(if (withSum) sum(data, len) else 0).putInt(cmd.inv()).put(data, 0, len)
        return b.array()
    }
}

internal fun InputStream.exact(n: Int): ByteArray {
    if (n < 0) throw AdbException(AdbException.Kind.PROTOCOL, "bad length $n")
    val b = ByteArray(n); var o = 0
    while (o < n) { val r = read(b, o, n - o); if (r < 0) throw EOFException("closed"); o += r }
    return b
}
/** A length the phone announced. Checked before memory is taken for it. */
internal fun InputStream.size(max: Int): Int = int32().also { if (it < 0 || it > max) throw AdbException(AdbException.Kind.PROTOCOL, "bad length $it") }
internal fun InputStream.int32(): Int = ByteBuffer.wrap(exact(4)).order(ByteOrder.LITTLE_ENDIAN).int
