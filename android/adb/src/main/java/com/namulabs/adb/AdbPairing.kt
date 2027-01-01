// 무선 디버깅 짝짓기 (Android 11+): TLS → SPAKE2(6자리 코드 + TLS 에서 뽑은 열쇠) → AES-128-GCM 으로 서로의 신원 교환
package com.namulabs.adb

import java.io.DataInputStream
import java.io.IOException
import java.net.InetSocketAddress
import java.net.Socket
import java.nio.ByteBuffer
import java.nio.ByteOrder
import javax.crypto.AEADBadTagException
import javax.crypto.Cipher
import javax.crypto.Mac
import javax.crypto.spec.GCMParameterSpec
import javax.crypto.spec.SecretKeySpec
import javax.net.ssl.SSLException
import javax.net.ssl.SSLSocket

object AdbPairing {
    internal const val PEER_INFO = 8192
    private val CLIENT = "adb pair client\u0000".toByteArray(); private val SERVER = "adb pair server\u0000".toByteArray()

    /** True when this phone can pair as the controlling side (Android 12+, or older with org.conscrypt bundled). */
    val supported: Boolean get() = Tls.canPair

    /**
     * Pairs with the phone that shows [code] in "Pair device with pairing code" (or the password of a QR code).
     * [port] is the one of the pairing window, not the one of the wireless-debugging page. Returns the phone's guid ("adb-SERIAL-xxxxxx").
     */
    fun pair(host: String, port: Int, code: String, keys: AdbKeys, timeoutMs: Int = 10_000): String {
        val s = Socket()
        try { s.connect(InetSocketAddress(host, port), timeoutMs) } catch (e: IOException) { s.close(); throw AdbException(AdbException.Kind.UNREACHABLE, "cannot reach $host:$port", e) }
        s.use {
            s.soTimeout = timeoutMs; s.tcpNoDelay = true
            try { Tls.wrap(s, keys).use { return exchange(it, code.trim().toByteArray(), true, info(0, "${keys.publicText} ${keys.name}\u0000".toByteArray())).let { p -> String(p, 1, p.size - 1).substringBefore('\u0000') } } }
            catch (e: AEADBadTagException) { throw AdbException(AdbException.Kind.WRONG_CODE, "wrong pairing code", e) }
            catch (e: AdbException) { throw e }
            catch (e: SSLException) { throw AdbException(AdbException.Kind.PROTOCOL, "not a pairing port", e) }
            // 코드가 틀리면 기기가 아무 말 없이 끊음
            catch (e: IOException) { throw AdbException(AdbException.Kind.WRONG_CODE, "the phone closed the pairing connection (wrong code?)", e) }
        }
    }

    internal fun info(type: Int, data: ByteArray) = ByteArray(PEER_INFO).also { it[0] = type.toByte(); data.copyInto(it, 1, 0, minOf(data.size, PEER_INFO - 1)) }

    internal fun exchange(t: SSLSocket, code: ByteArray, client: Boolean, mine: ByteArray): ByteArray {
        val sp = Spake2(client, if (client) CLIENT else SERVER, if (client) SERVER else CLIENT, code + Tls.export(t)); val i = DataInputStream(t.inputStream); val o = t.outputStream
        fun send(type: Int, d: ByteArray) { o.write(ByteBuffer.allocate(6 + d.size).put(1).put(type.toByte()).putInt(d.size).put(d).array()); o.flush() }
        fun recv(type: Int): ByteArray {
            val v = i.readUnsignedByte(); val k = i.readUnsignedByte(); val n = i.readInt()
            if (v != 1 || k != type || n <= 0 || n > PEER_INFO * 2) throw AdbException(AdbException.Kind.PROTOCOL, "bad pairing message"); return ByteArray(n).also(i::readFully)
        }
        send(0, sp.message); val key = sp.process(recv(0)) ?: throw AdbException(AdbException.Kind.PROTOCOL, "bad pairing message")
        val aes = SecretKeySpec(hkdf(key, "adb pairing_auth aes-128-gcm key".toByteArray(), 16), "AES")
        fun gcm(mode: Int, seq: Long, d: ByteArray) = Cipher.getInstance("AES/GCM/NoPadding").run { init(mode, aes, GCMParameterSpec(128, ByteBuffer.allocate(12).order(ByteOrder.LITTLE_ENDIAN).putLong(seq).array())); doFinal(d) }
        // 서버는 우리 것을 풀어 본 뒤에 자기 것을 보내지 않을 수도 있으므로(코드가 틀림) 먼저 보냄
        send(1, gcm(Cipher.ENCRYPT_MODE, 0, mine)); val r = gcm(Cipher.DECRYPT_MODE, 0, recv(1))
        if (r.size != PEER_INFO) throw AdbException(AdbException.Kind.PROTOCOL, "bad peer info"); return r
    }
    /** RFC 5869, SHA-256, no salt */
    internal fun hkdf(secret: ByteArray, info: ByteArray, n: Int): ByteArray {
        fun mac(k: ByteArray, d: ByteArray) = Mac.getInstance("HmacSHA256").run { init(SecretKeySpec(k, "HmacSHA256")); doFinal(d) }
        val prk = mac(ByteArray(32), secret); var t = ByteArray(0); var out = ByteArray(0); var c = 1
        while (out.size < n) { t = mac(prk, t + info + c.toByte()); out += t; c++ }
        return out.copyOf(n)
    }
}
