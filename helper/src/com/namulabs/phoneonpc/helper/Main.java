// PhoneOnPc 도우미: adb shell 권한으로 잠깐 돌며 앱 이름 · 아이콘을 읽어 줌 (설치되지 않음, 끝나면 사라짐)
//   CLASSPATH=/data/local/tmp/phoneonpc-helper.dex app_process / com.namulabs.phoneonpc.helper.Main apps
//   … icons <크기> <패키지,패키지,…>
//   … clip get | clip set <base64(UTF-8)>
package com.namulabs.phoneonpc.helper;

import android.content.AttributionSource;
import android.content.ClipData;
import android.content.ClipboardManager;
import android.content.Context;
import android.content.ContextWrapper;
import android.content.pm.ApplicationInfo;
import android.content.pm.PackageInfo;
import android.content.pm.PackageManager;
import android.graphics.Bitmap;
import android.graphics.Canvas;
import android.graphics.drawable.Drawable;
import android.os.Build;
import android.os.Looper;
import android.os.Process;
import android.util.Base64;
import java.io.BufferedOutputStream;
import java.io.ByteArrayOutputStream;
import java.io.File;
import java.io.FileDescriptor;
import java.io.FileOutputStream;
import java.io.PrintStream;
import java.lang.reflect.Constructor;
import java.lang.reflect.Field;
import org.json.JSONObject;

public final class Main {
    static PrintStream out;

    public static void main(String[] a) {
        int code = 0;
        try {
            out = new PrintStream(new BufferedOutputStream(new FileOutputStream(FileDescriptor.out), 1 << 16), false, "UTF-8");
            Context sys = context();
            PackageManager pm = sys.getPackageManager();
            if (a.length > 1 && a[0].equals("clip")) code = clip(sys, a);
            else if (a.length > 0 && a[0].equals("apps")) apps(pm);
            else if (a.length > 2 && a[0].equals("icons")) icons(pm, Integer.parseInt(a[1]), a[2].split(","));
            else code = 2;
            out.flush();
        } catch (Throwable e) {
            System.err.println("helper: " + e);
            code = 1;
        }
        System.exit(code);
    }

    static Context context() throws Exception {
        if (Looper.getMainLooper() == null) Looper.prepareMainLooper();
        Class<?> c = Class.forName("android.app.ActivityThread");
        Constructor<?> k = c.getDeclaredConstructor();
        k.setAccessible(true);
        Object t = k.newInstance();
        Field cur = c.getDeclaredField("sCurrentActivityThread");
        cur.setAccessible(true);
        cur.set(null, t);
        Field sys = c.getDeclaredField("mSystemThread");
        sys.setAccessible(true);
        sys.setBoolean(t, true);
        return (Context) c.getDeclaredMethod("getSystemContext").invoke(t);
    }

    /** 셸 이름으로 부르는 문맥 (클립보드 서비스가 부른 쪽의 패키지 이름을 확인함) */
    static final class Shell extends ContextWrapper {
        Shell(Context c) { super(c); }
        @Override public String getPackageName() { return "com.android.shell"; }
        @Override public String getOpPackageName() { return "com.android.shell"; }
        @Override public Context getApplicationContext() { return this; }
        @SuppressWarnings("unused") public int getDeviceId() { return 0; }
        @Override public AttributionSource getAttributionSource() { return new AttributionSource.Builder(Process.SHELL_UID).setPackageName("com.android.shell").build(); }
    }
    static int clip(Context sys, String[] a) throws Exception {
        ClipboardManager m = (ClipboardManager) sys.getSystemService(Context.CLIPBOARD_SERVICE);
        try {
            Field f = ClipboardManager.class.getDeclaredField("mContext");
            f.setAccessible(true);
            f.set(m, new Shell(sys));
        } catch (NoSuchFieldException e) { }
        if (a[1].equals("set") && a.length > 2) {
            m.setPrimaryClip(ClipData.newPlainText(null, new String(Base64.decode(a[2], Base64.DEFAULT), "UTF-8")));
            return 0;
        }
        ClipData d = m.getPrimaryClip();
        if (d != null && d.getItemCount() > 0 && d.getItemAt(0).getText() != null) out.print(d.getItemAt(0).getText());
        return 0;
    }

    static void apps(PackageManager pm) throws Exception {
        for (PackageInfo p : pm.getInstalledPackages(PackageManager.MATCH_DISABLED_COMPONENTS)) {
            ApplicationInfo i = p.applicationInfo;
            if (i == null) continue;
            JSONObject o = new JSONObject();
            String label;
            try { label = String.valueOf(i.loadLabel(pm)); } catch (Throwable e) { label = p.packageName; }
            long size = len(i.sourceDir);
            int splits = 0;
            if (i.splitSourceDirs != null) for (String s : i.splitSourceDirs) { size += len(s); splits++; }
            o.put("p", p.packageName).put("l", label.replace('\n', ' ').trim()).put("v", p.versionName == null ? "" : p.versionName)
                .put("c", Build.VERSION.SDK_INT >= 28 ? p.getLongVersionCode() : p.versionCode)
                .put("u", i.uid).put("t", i.targetSdkVersion).put("m", i.minSdkVersion)
                .put("s", (i.flags & ApplicationInfo.FLAG_SYSTEM) != 0).put("e", i.enabled)
                .put("d", (i.flags & ApplicationInfo.FLAG_DEBUGGABLE) != 0)
                .put("f", p.firstInstallTime).put("w", p.lastUpdateTime).put("z", size).put("n", splits)
                .put("src", i.sourceDir == null ? "" : i.sourceDir);
            String from = null;
            try { from = Build.VERSION.SDK_INT >= 30 ? pm.getInstallSourceInfo(p.packageName).getInstallingPackageName() : pm.getInstallerPackageName(p.packageName); } catch (Throwable e) { }
            o.put("i", from == null ? "" : from);
            boolean launch = false;
            try { launch = pm.getLaunchIntentForPackage(p.packageName) != null; } catch (Throwable e) { }
            o.put("a", launch);
            out.println(o.toString());
        }
    }
    static long len(String f) { return f == null ? 0 : new File(f).length(); }

    static void icons(PackageManager pm, int size, String[] pkgs) {
        for (String p : pkgs) {
            try {
                Drawable d = pm.getApplicationInfo(p, PackageManager.MATCH_DISABLED_COMPONENTS).loadUnbadgedIcon(pm);
                Bitmap b = Bitmap.createBitmap(size, size, Bitmap.Config.ARGB_8888);
                d.setBounds(0, 0, size, size);
                d.draw(new Canvas(b));
                ByteArrayOutputStream o = new ByteArrayOutputStream();
                b.compress(Bitmap.CompressFormat.PNG, 100, o);
                b.recycle();
                out.println(p + "\t" + Base64.encodeToString(o.toByteArray(), Base64.NO_WRAP));
            } catch (Throwable e) {
                out.println(p + "\t");
            }
            out.flush();
        }
    }
}
