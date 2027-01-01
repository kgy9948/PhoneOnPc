# 짝짓기용 Conscrypt (Android 8~11): 자기 네이티브 코드가 이름으로 부름
-keep class org.conscrypt.** { *; }
-dontwarn org.conscrypt.**
-dontwarn com.android.org.conscrypt.**
-dontwarn org.apache.harmony.**
-keepattributes SourceFile,LineNumberTable
-renamesourcefileattribute SourceFile
