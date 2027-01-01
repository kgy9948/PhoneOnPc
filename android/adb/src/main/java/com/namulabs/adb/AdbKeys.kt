// 이 앱의 ADB 열쇠 (RSA 2048): 앱 전용 폴더에만 둠. adb 형식의 공개 열쇠와 TLS 용 자체 서명 인증서도 여기서 만듦
package com.namulabs.adb

import java.io.ByteArrayOutputStream
import java.io.File
import java.io.FileOutputStream
import java.math.BigInteger
import java.nio.ByteBuffer
import java.nio.ByteOrder
import java.security.KeyFactory
import java.security.KeyPairGenerator
import java.security.MessageDigest
import java.security.PrivateKey
import java.security.Signature
import java.security.cert.CertificateFactory
import java.security.cert.X509Certificate
import java.security.interfaces.RSAPrivateCrtKey
import java.security.interfaces.RSAPublicKey
import java.security.spec.PKCS8EncodedKeySpec
import java.security.spec.RSAPublicKeySpec
import java.util.Base64
import javax.crypto.Cipher

/**
 * The identity a phone remembers after "Allow" or pairing. Keep it in app-private storage ([Context.getFilesDir]/noBackupFilesDir)
 * and never copy it out: whoever has it controls every phone that trusted it.
 * [name] is what the other phone shows in its list of paired devices.
 */
class AdbKeys private constructor(internal val privateKey: PrivateKey, internal val publicKey: RSAPublicKey, val name: String) {
    /** 524-byte key structure of adb, base64 (the text in adbkey.pub) */
    val publicText: String by lazy { Base64.getEncoder().encodeToString(encode(publicKey)) }
    /** MD5 fingerprint as Android shows it in the "Allow debugging?" window */
    val fingerprint: String by lazy { MessageDigest.getInstance("MD5").digest(encode(publicKey)).joinToString(":") { "%02X".format(it) } }
    internal val certificate: X509Certificate by lazy { selfSigned() }

    /** Answer to an AUTH token: PKCS#1 v1.5 signature over the token taken as a SHA-1 digest */
    internal fun sign(token: ByteArray): ByteArray {
        val n = publicKey.modulus.bitLength() / 8; val t = SHA1_PREFIX + token
        val block = ByteArray(n) { 0xff.toByte() }; block[0] = 0; block[1] = 1; block[n - t.size - 1] = 0; t.copyInto(block, n - t.size)
        return Cipher.getInstance("RSA/ECB/NoPadding").run { init(Cipher.DECRYPT_MODE, privateKey); doFinal(block) }
    }

    private fun selfSigned(): X509Certificate {
        val alg = der(0x30, oid(1, 2, 840, 113549, 1, 1, 11), byteArrayOf(5, 0))
        val nm = der(0x30, der(0x31, der(0x30, oid(2, 5, 4, 3), der(0x0c, "adb".toByteArray()))))
        val tbs = der(0x30, der(0xa0, int(BigInteger.valueOf(2))), int(BigInteger(1, MessageDigest.getInstance("SHA-1").digest(publicKey.encoded).copyOf(8)).add(BigInteger.ONE)), alg, nm,
            der(0x30, der(0x17, "200101000000Z".toByteArray()), der(0x18, "20591231235959Z".toByteArray())), nm, publicKey.encoded,
            der(0xa3, der(0x30, der(0x30, oid(2, 5, 29, 19), byteArrayOf(1, 1, -1), der(4, der(0x30, byteArrayOf(1, 1, -1)))))))
        val sig = Signature.getInstance("SHA256withRSA").run { initSign(privateKey); update(tbs); sign() }
        return CertificateFactory.getInstance("X.509").generateCertificate(der(0x30, tbs, alg, der(3, byteArrayOf(0), sig)).inputStream()) as X509Certificate
    }

    companion object {
        private val SHA1_PREFIX = Spake2.hex("3021300906052b0e03021a05000414")
        /** Loads the key in [dir], or makes a new one the first time (takes a moment: call it off the main thread). */
        @Synchronized fun loadOrCreate(dir: File, name: String): AdbKeys {
            val f = File(dir, "adbkey.p8")
            if (f.isFile) runCatching { return from(f.readBytes(), name) }
            val key = KeyPairGenerator.getInstance("RSA").run { initialize(2048); generateKeyPair() }.private.encoded
            dir.mkdirs(); val tmp = File(dir, "adbkey.tmp"); tmp.delete(); tmp.createNewFile()
            tmp.setReadable(false, false); tmp.setWritable(false, false); tmp.setReadable(true, true); tmp.setWritable(true, true)
            FileOutputStream(tmp).use { it.write(key); it.fd.sync() }
            if (!tmp.renameTo(f)) { f.delete(); if (!tmp.renameTo(f)) throw AdbException(AdbException.Kind.PROTOCOL, "cannot store the key") }
            return from(key, name)
        }
        internal fun from(pkcs8: ByteArray, name: String): AdbKeys {
            val kf = KeyFactory.getInstance("RSA"); val k = kf.generatePrivate(PKCS8EncodedKeySpec(pkcs8)) as RSAPrivateCrtKey
            return AdbKeys(k, kf.generatePublic(RSAPublicKeySpec(k.modulus, k.publicExponent)) as RSAPublicKey, name.filter { it.code in 33..126 }.ifEmpty { "phone" }.take(60))
        }
        internal fun encode(k: RSAPublicKey): ByteArray {
            val n = k.modulus; val r32 = BigInteger.ONE.shiftLeft(32); val b = ByteBuffer.allocate(524).order(ByteOrder.LITTLE_ENDIAN)
            fun big(v: BigInteger) = v.toByteArray().reversedArray().copyOf(256)
            b.putInt(64).putInt((r32 - n.mod(r32).modInverse(r32)).toInt()).put(big(n)).put(big(BigInteger.ONE.shiftLeft(4096).mod(n))).putInt(k.publicExponent.toInt())
            return b.array()
        }
        private fun der(tag: Int, vararg p: ByteArray): ByteArray {
            val o = ByteArrayOutputStream(); val n = p.sumOf { it.size }; o.write(tag)
            if (n < 128) o.write(n) else { val l = BigInteger.valueOf(n.toLong()).toByteArray().dropWhile { it.toInt() == 0 }.toByteArray(); o.write(0x80 or l.size); o.write(l) }
            p.forEach { o.write(it) }; return o.toByteArray()
        }
        private fun int(v: BigInteger) = der(2, v.toByteArray())
        private fun oid(vararg v: Int): ByteArray {
            val o = ByteArrayOutputStream(); o.write(v[0] * 40 + v[1])
            for (i in 2 until v.size) { var s = 28; var any = false; while (s >= 0) { val d = v[i] ushr s and 0x7f; if (d != 0 || any || s == 0) { any = true; o.write(if (s > 0) d or 0x80 else d) }; s -= 7 } }
            return der(6, o.toByteArray())
        }
    }
}
