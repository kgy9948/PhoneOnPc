// 이 휴대폰과 짝짓기: 설정의 짝짓기 창은 다른 앱으로 가면 닫히므로, 창을 띄운 채 알림에서 코드를 넣게 함
package com.namulabs.phoneonpc

import android.app.*
import android.content.*
import android.os.Build
import android.provider.Settings

object SelfPair {
    private const val CH = "pair"; private const val ID = 11; const val KEY = "code"
    fun open(c: Context): Boolean {
        // 개발자 옵션 안의 '무선 디버깅' 줄로 (바로 가는 공식 주소가 없음)
        val i = Intent(Settings.ACTION_APPLICATION_DEVELOPMENT_SETTINGS).putExtra(":settings:fragment_args_key", "toggle_adb_wireless").putExtra(":settings:show_fragment_args", android.os.Bundle().apply { putString(":settings:fragment_args_key", "toggle_adb_wireless") }).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
        return runCatching { c.startActivity(i) }.isSuccess
    }
    fun canNotify(c: Context) = c.getSystemService(NotificationManager::class.java).areNotificationsEnabled()
    fun ask(c: Context, text: String? = null) {
        val m = c.getSystemService(NotificationManager::class.java); m.createNotificationChannel(NotificationChannel(CH, t("이 휴대폰과 짝짓기", "Pairing with this phone"), NotificationManager.IMPORTANCE_HIGH))
        val pi = PendingIntent.getBroadcast(c, 1, Intent(c, PairReceiver::class.java), PendingIntent.FLAG_UPDATE_CURRENT or if (Build.VERSION.SDK_INT >= 31) PendingIntent.FLAG_MUTABLE else 0)
        val a = Notification.Action.Builder(null, t("코드 넣기", "Enter code"), pi).addRemoteInput(RemoteInput.Builder(KEY).setLabel(t("6자리 코드", "6-digit code")).build()).build()
        m.notify(ID, Notification.Builder(c, CH).setSmallIcon(R.drawable.ic_stat).setColor(0xFF000000.toInt() or BRAND).setContentTitle(t("짝짓기 코드를 여기에 넣으세요", "Enter the pairing code here"))
            .setStyle(Notification.BigTextStyle().bigText(text ?: t("설정에서 '무선 디버깅' › '페어링 코드로 기기 페어링' 을 열어 둔 채로, 이 알림의 '코드 넣기' 를 누르세요.", "Keep Settings › 'Wireless debugging' › 'Pair device with pairing code' open and tap 'Enter code' on this notification."))).addAction(a).setOngoing(false).setAutoCancel(false).build())
    }
    fun note(c: Context, title: String, text: String = "") = c.getSystemService(NotificationManager::class.java).notify(ID, Notification.Builder(c, CH).setSmallIcon(R.drawable.ic_stat).setColor(0xFF000000.toInt() or BRAND).setContentTitle(title).setContentText(text).setAutoCancel(true)
        .setContentIntent(PendingIntent.getActivity(c, 2, Intent(c, MainActivity::class.java).addFlags(Intent.FLAG_ACTIVITY_SINGLE_TOP), PendingIntent.FLAG_IMMUTABLE)).build())
    fun clear(c: Context) = c.getSystemService(NotificationManager::class.java).cancel(ID)
}

class PairReceiver : BroadcastReceiver() {
    override fun onReceive(c: Context, i: Intent) {
        val code = RemoteInput.getResultsFromIntent(i)?.getCharSequence(SelfPair.KEY)?.filter { it.isDigit() }?.toString() ?: return; val app = c.applicationContext
        if (code.length != 6) { SelfPair.ask(app, t("숫자 6자리를 넣어 주세요.", "Enter all 6 digits.")); return }
        SelfPair.note(app, t("짝짓는 중입니다…", "Pairing…")); val p = goAsync()
        Thread { try { Hub.pairSelf(code); SelfPair.note(app, t("이 휴대폰과 연결했습니다", "Connected to this phone"), t("눌러서 $APP 로 돌아가기", "Tap to go back to $APP")) } catch (e: Throwable) { Log.add("self pair: ${e.message}"); SelfPair.ask(app, Explain.error(e)) } finally { p.finish() } }.start()
    }
}
