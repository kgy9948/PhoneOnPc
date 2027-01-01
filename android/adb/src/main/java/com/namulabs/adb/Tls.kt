// TLS 1.3 (무선 디버깅): 양쪽 모두 자체 서명 인증서. 상대가 맞는지는 짝짓기 때 6자리 코드로, 그 뒤에는 기기가 우리 열쇠를 알아보는 것으로 확인
package com.namulabs.adb

import java.net.Socket
import java.security.Principal
import java.security.PrivateKey
import java.security.SecureRandom
import java.security.cert.X509Certificate
import javax.net.ssl.SSLContext
import javax.net.ssl.SSLEngine
import javax.net.ssl.SSLSocket
import javax.net.ssl.X509ExtendedKeyManager
import javax.net.ssl.X509ExtendedTrustManager

internal object Tls {
    private const val LABEL = "adb-label\u0000"   // C 문자열의 끝 0 까지 이름에 들어감

    private class Keys(val k: AdbKeys) : X509ExtendedKeyManager() {
        override fun getClientAliases(t: String?, i: Array<out Principal>?) = arrayOf("adb")
        override fun chooseClientAlias(t: Array<out String>?, i: Array<out Principal>?, s: Socket?) = "adb"
        override fun chooseEngineClientAlias(t: Array<out String>?, i: Array<out Principal>?, e: SSLEngine?) = "adb"
        override fun getServerAliases(t: String?, i: Array<out Principal>?) = arrayOf("adb")
        override fun chooseServerAlias(t: String?, i: Array<out Principal>?, s: Socket?) = "adb"
        override fun chooseEngineServerAlias(t: String?, i: Array<out Principal>?, e: SSLEngine?) = "adb"
        override fun getCertificateChain(a: String?) = arrayOf(k.certificate)
        override fun getPrivateKey(a: String?): PrivateKey = k.privateKey
    }
    /** adb 는 어느 쪽 인증서도 인증 기관으로 확인하지 않음 (공식 adb 와 같음). 신뢰는 위 설명대로 다른 방법으로 */
    @Suppress("CustomX509TrustManager", "TrustAllX509TrustManager")
    private object Any : X509ExtendedTrustManager() {
        override fun checkClientTrusted(c: Array<out X509Certificate>?, a: String?) {}
        override fun checkServerTrusted(c: Array<out X509Certificate>?, a: String?) {}
        override fun checkClientTrusted(c: Array<out X509Certificate>?, a: String?, s: Socket?) {}
        override fun checkServerTrusted(c: Array<out X509Certificate>?, a: String?, s: Socket?) {}
        override fun checkClientTrusted(c: Array<out X509Certificate>?, a: String?, e: SSLEngine?) {}
        override fun checkServerTrusted(c: Array<out X509Certificate>?, a: String?, e: SSLEngine?) {}
        override fun getAcceptedIssuers(): Array<X509Certificate> = arrayOf()
    }

    /** Conscrypt that the app bundles (or null). Needed for TLS 1.3 before Android 10 and for pairing before Android 12. */
    private val bundled: Class<*>? by lazy { runCatching { Class.forName("org.conscrypt.Conscrypt") }.getOrNull() }
    private val platformExport = if (android.os.Build.VERSION.SDK_INT < 31) null else runCatching { Class.forName("android.net.ssl.SSLSockets").getMethod("exportKeyingMaterial", SSLSocket::class.java, String::class.java, ByteArray::class.java, Int::class.javaPrimitiveType) }.getOrNull()
    val canPair get() = platformExport != null || bundled != null

    fun context(keys: AdbKeys): SSLContext {
        val c = if (platformExport == null && bundled != null) SSLContext.getInstance("TLSv1.3", bundled!!.getMethod("newProvider").invoke(null) as java.security.Provider)
        else runCatching { SSLContext.getInstance("TLSv1.3") }.getOrElse { throw AdbException(AdbException.Kind.UNSUPPORTED, "no TLS 1.3 on this Android version", it) }
        c.init(arrayOf(Keys(keys)), arrayOf(Any), SecureRandom()); return c
    }
    fun wrap(s: Socket, keys: AdbKeys): SSLSocket {
        val t = context(keys).socketFactory.createSocket(s, s.inetAddress?.hostAddress ?: "adb", s.port, true) as SSLSocket
        t.useClientMode = true; t.enabledProtocols = arrayOf("TLSv1.3"); t.startHandshake(); return t
    }
    fun export(s: SSLSocket): ByteArray {
        platformExport?.let { m -> return m.invoke(null, s, LABEL, null, 64) as? ByteArray ?: throw AdbException(AdbException.Kind.PROTOCOL, "no key material") }
        val b = bundled ?: throw AdbException(AdbException.Kind.UNSUPPORTED, "pairing needs Android 12, or org.conscrypt in the app")
        return b.getMethod("exportKeyingMaterial", SSLSocket::class.java, String::class.java, ByteArray::class.java, Int::class.javaPrimitiveType).invoke(null, s, LABEL, null, 64) as ByteArray
    }
}
