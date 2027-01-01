# Android 11 이하에서 짝짓기하려고 앱이 Conscrypt 를 함께 넣은 경우 (이름으로 찾아 씀)
-keep class org.conscrypt.Conscrypt { public static *; }
-dontwarn org.conscrypt.**
