// SPAKE2 over Ed25519, BoringSSL 과 같은 방식 (adbd 가 짝짓기에 씀: crypto/curve25519/spake25519.cc).
//   Q. 왜 직접? Android 에는 이 계산을 하는 공개 API 가 없음. 한 번 쓰고 버리는 6자리 코드 + 한 번 쓰는 난수라 BigInteger 로 충분함
package com.namulabs.adb

import java.io.ByteArrayOutputStream
import java.math.BigInteger
import java.nio.ByteBuffer
import java.nio.ByteOrder
import java.security.MessageDigest
import java.security.SecureRandom

internal class Spake2(private val client: Boolean, private val myName: ByteArray, private val theirName: ByteArray, password: ByteArray, random: SecureRandom = SecureRandom()) {
    private val hash = sha512(password)
    private val scalar: BigInteger
    private val secret: BigInteger
    /** The 32 bytes to send to the other side. */
    val message: ByteArray

    init {
        // 코드의 해시를 l 로 나눈 나머지에 l 의 배수를 더해 8 의 배수로 (BoringSSL 의 호환용 처리)
        var s = le(hash).mod(L); var o = L
        for (bit in 0..2) { if (s.testBit(bit)) s = s.add(o); o = o.shiftLeft(1) }
        scalar = s
        secret = le(ByteArray(64).also(random::nextBytes)).mod(L).shiftLeft(3)
        message = (B * secret + (if (client) M else N) * scalar).encode()
    }

    /** Shared key material (64 bytes), or null when the peer's message is not a curve point. */
    fun process(theirs: ByteArray): ByteArray? {
        if (theirs.size != 32) return null
        val q = Point.decode(theirs) ?: return null
        val shared = ((q + -((if (client) N else M) * scalar)) * secret).encode()
        val h = ByteArrayOutputStream()
        fun add(d: ByteArray) { h.write(ByteBuffer.allocate(8).order(ByteOrder.LITTLE_ENDIAN).putLong(d.size.toLong()).array()); h.write(d) }
        if (client) { add(myName); add(theirName); add(message); add(theirs) } else { add(theirName); add(myName); add(theirs); add(message) }
        add(shared); add(hash)
        return sha512(h.toByteArray())
    }

    /** Twisted Edwards point in extended coordinates */
    internal class Point(val x: BigInteger, val y: BigInteger, val z: BigInteger, val t: BigInteger) {
        operator fun plus(o: Point): Point {
            val a = m((y - x) * (o.y - o.x)); val b = m((y + x) * (o.y + o.x)); val c = m(m(t * D2) * o.t); val d = m(z * o.z).shiftLeft(1)
            val e = b - a; val f = d - c; val g = d + c; val h = b + a
            return Point(m(e * f), m(g * h), m(f * g), m(e * h))
        }
        operator fun unaryMinus() = Point(P - x, y, z, P - t)
        operator fun times(k: BigInteger): Point { var r = ZERO; for (i in k.bitLength() - 1 downTo 0) { r += r; if (k.testBit(i)) r += this }; return r }
        fun encode(): ByteArray {
            val i = z.modInverse(P); val ax = m(x * i); val ay = m(y * i)
            val b = ay.toByteArray().reversedArray().copyOf(32)
            if (ax.testBit(0)) b[31] = (b[31].toInt() or 0x80).toByte()
            return b
        }
        companion object {
            val ZERO = Point(BigInteger.ZERO, BigInteger.ONE, BigInteger.ONE, BigInteger.ZERO)
            fun decode(b: ByteArray): Point? {
                val sign = b[31].toInt() and 0x80 != 0
                val y = le(b.copyOf().also { it[31] = (it[31].toInt() and 0x7f).toByte() }); if (y >= P) return null
                val y2 = m(y * y); val u = m(y2 - BigInteger.ONE); val v = m(D * y2 + BigInteger.ONE)
                var x = m(u * v.modInverse(P)).modPow((P + BigInteger.valueOf(3)).shiftRight(3), P); val want = m(u * v.modInverse(P))
                if (m(x * x) != want) { x = m(x * SQRT_M1); if (m(x * x) != want) return null }
                if (x.signum() == 0 && sign) return null
                if (x.testBit(0) != sign) x = P - x
                return Point(x, y, BigInteger.ONE, m(x * y))
            }
        }
    }

    companion object {
        private val P: BigInteger = BigInteger.ONE.shiftLeft(255) - BigInteger.valueOf(19)
        private val L: BigInteger = BigInteger.ONE.shiftLeft(252) + BigInteger("27742317777372353535851937790883648493")
        private val D: BigInteger = m(BigInteger.valueOf(-121665) * BigInteger.valueOf(121666).modInverse(P))
        private val D2: BigInteger = m(D.shiftLeft(1))
        private val SQRT_M1: BigInteger = BigInteger.valueOf(2).modPow((P - BigInteger.ONE).shiftRight(2), P)
        private fun m(v: BigInteger): BigInteger = v.mod(P)
        private fun le(b: ByteArray) = BigInteger(1, b.reversedArray())
        private fun sha512(b: ByteArray) = MessageDigest.getInstance("SHA-512").digest(b)
        internal fun hex(s: String) = ByteArray(s.length / 2) { s.substring(it * 2, it * 2 + 2).toInt(16).toByte() }
        internal val B = Point.decode(hex("5866666666666666666666666666666666666666666666666666666666666666"))!!
        internal val M = Point.decode(hex("5ada7e4bf6ddd9adb6626d32131c6b5c51a1e347a3478f53cfcf441b88eed12e"))!!
        internal val N = Point.decode(hex("10e3df0ae37d8e7a99b5fe74b44672103dbddcbd06af680d71329a11693bc778"))!!
    }
}
