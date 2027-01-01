# adb — ADB client for Android apps

Talks to a phone's `adbd` directly: another phone over Wi-Fi or USB, or this very phone through its own wireless debugging. Kotlin, no UI, no dependencies, minSdk 26, MIT. Package `com.namulabs.adb`. All calls block: use them off the main thread.

```kotlin
val keys = AdbKeys.loadOrCreate(File(noBackupFilesDir, "adb"), "MyApp")   // app-private, never copy it out

// this phone itself (Android 11+)
val me = AdbSelf(context, keys)
me.pair("123456")                       // while "Pair device with pairing code" is open; the port is found by itself
val c = me.client()                     // live connection; finds the port again when it changed
me.allowRestart()                       // optional: may switch wireless debugging on again after a reboot
me.keep { connected -> }                // optional: reconnect in the background

// another phone
AdbPairing.pair(host, pairPort, code, keys)
val c = AdbClient.connect(host, port, keys) { /* the phone shows "Allow debugging?" */ }
AdbDiscovery(context).start().apply { onChange = { services -> } }

val r = c.shell("id")                   // r.code, r.out, r.err (sh() throws when code != 0)
c.shellSession("logcat", pty = false).use { it.stdout.bufferedReader().forEachLine { l -> } }
c.push(stream, "/sdcard/Download/a.txt"); c.sync().use { it.list("/sdcard") }
c.install(listOf(ApkPart(base), ApkPart(split)), InstallOptions(grantPermissions = true)) { sent, total -> }
c.open("localabstract:name")            // any adb service
```

Errors are `AdbException` with a `kind`: `UNREACHABLE` (debugging off / wrong address), `NOT_AUTHORIZED` (pair or press Allow), `WRONG_CODE`, `INSTALL` (message starts with `INSTALL_FAILED_…`), `REMOTE`, `TIMEOUT`, `CLOSED`, `UNSUPPORTED`.

Installs always go to the main user (`--user 0`).

**Use it from another project** (`settings.gradle.kts`): `include(":adb"); project(":adb").projectDir = file("<path>/PhoneOnPc/android/adb")`, then `implementation(project(":adb"))`. The root build file must declare the `com.android.library` and `org.jetbrains.kotlin.android` plugins.

**Limits**
- Pairing as the controlling side needs Android 12. For Android 8-11 add `org.conscrypt:conscrypt-android` (about 5 MB, Apache 2.0); it is picked up by itself. `AdbPairing.supported` tells.
- `allowRestart()` needs `WRITE_SECURE_SETTINGS` in the app's manifest, and only works on a Wi-Fi network the user allowed before.
- Wireless debugging needs a Wi-Fi connection; Android switches it off at reboot.

**Tests**: `gradlew :adb:testDebugUnitTest` (fake phone: auth, TLS, pairing, shell, files, installs). Real device: `ADB_LIVE=host:port` / `ADB_PAIR=host:port:code` / `ADB_APK=file` for `LiveTest`, and `SelfTest` on the phone itself.
