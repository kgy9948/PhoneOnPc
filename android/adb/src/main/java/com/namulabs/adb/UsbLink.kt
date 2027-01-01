// USB(OTG) 케이블로 꽂은 다른 휴대폰
package com.namulabs.adb

import android.hardware.usb.UsbConstants
import android.hardware.usb.UsbDevice
import android.hardware.usb.UsbDeviceConnection
import android.hardware.usb.UsbEndpoint
import android.hardware.usb.UsbInterface
import android.hardware.usb.UsbManager
import android.hardware.usb.UsbRequest
import java.io.IOException
import java.io.InputStream
import java.io.OutputStream
import java.net.SocketTimeoutException
import java.nio.ByteBuffer
import java.util.concurrent.TimeoutException

/** Ask for the USB permission first ([UsbManager.requestPermission]). */
class UsbLink(manager: UsbManager, device: UsbDevice) : AdbLink {
    private val c: UsbDeviceConnection; private val f: UsbInterface = adbInterface(device) ?: throw AdbException(AdbException.Kind.UNREACHABLE, "USB debugging is off on that phone")
    private val epIn: UsbEndpoint; private val epOut: UsbEndpoint; @Volatile private var closed = false; @Volatile private var limit = 0
    init {
        val e = (0 until f.endpointCount).map(f::getEndpoint).filter { it.type == UsbConstants.USB_ENDPOINT_XFER_BULK }; epIn = e.first { it.direction == UsbConstants.USB_DIR_IN }; epOut = e.first { it.direction == UsbConstants.USB_DIR_OUT }
        c = manager.openDevice(device) ?: throw AdbException(AdbException.Kind.UNREACHABLE, "no USB permission")
        if (!c.claimInterface(f, true)) { c.close(); throw AdbException(AdbException.Kind.UNREACHABLE, "another program uses the USB connection") }
    }
    override val maxData get() = 262_144
    override fun timeout(ms: Int) { limit = ms }

    override val input = object : InputStream() {
        private val buf = ByteBuffer.allocate(16_384); private val req = UsbRequest().apply { initialize(c, epIn) }; private var pending = false; init { buf.limit(0) }
        override fun read(): Int { val b = ByteArray(1); return if (read(b, 0, 1) < 0) -1 else b[0].toInt() and 0xff }
        override fun read(b: ByteArray, off: Int, len: Int): Int {
            var waited = 0
            while (!buf.hasRemaining() || pending) {
                if (closed) return -1
                if (!pending) { buf.clear(); if (!req.queue(buf)) throw IOException("USB read failed"); pending = true }
                try { if (c.requestWait(250) == null) throw IOException("USB unplugged"); pending = false; buf.flip() } catch (e: TimeoutException) { waited += 250; if (limit in 1..waited) throw SocketTimeoutException("USB") }
            }
            val n = minOf(len, buf.remaining()); buf.get(b, off, n); return n
        }
    }
    /** One call = one packet: the 24-byte header travels alone, then the data */
    override val output = object : OutputStream() {
        override fun write(b: Int) = write(byteArrayOf(b.toByte()), 0, 1)
        override fun write(b: ByteArray, off: Int, len: Int) {
            part(b, off, minOf(24, len)); var o = off + 24; val end = off + len; while (o < end) { val n = minOf(16_384, end - o); part(b, o, n); o += n }
            if (len > 24 && (len - 24) % epOut.maxPacketSize == 0) c.bulkTransfer(epOut, ByteArray(0), 0, 1000)
        }
        private fun part(b: ByteArray, off: Int, n: Int) { if (closed) throw IOException("closed"); if (c.bulkTransfer(epOut, b, off, n, 10_000) != n) throw IOException("USB write failed") }
    }
    override fun close() { if (closed) return; closed = true; runCatching { c.releaseInterface(f) }; runCatching { c.close() } }

    companion object {
        fun adbInterface(d: UsbDevice): UsbInterface? = (0 until d.interfaceCount).map(d::getInterface).firstOrNull { it.interfaceClass == 0xff && it.interfaceSubclass == 0x42 && it.interfaceProtocol == 1 }
        /** Phones on the cable that have USB debugging on */
        fun devices(m: UsbManager): List<UsbDevice> = m.deviceList.values.filter { adbInterface(it) != null }
    }
}
