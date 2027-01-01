#!/bin/bash
# 도우미를 다시 만들기 (Android SDK · JDK 필요) → src/res/helper.dex
set -e; cd "$(dirname "$0")"
SDK=${ANDROID_HOME:-$LOCALAPPDATA/Android/Sdk}; rm -rf build; mkdir -p build/c build/d
javac -nowarn -source 8 -target 8 -encoding UTF-8 -cp "$(cygpath -w "$SDK/platforms/android-35/android.jar")" -d build/c src/com/namulabs/phoneonpc/helper/Main.java 2>&1 | grep -v "warning\|경고" || true
java -cp "$(cygpath -w "$SDK/build-tools/35.0.0/lib/d8.jar")" com.android.tools.r8.D8 --release --min-api 26 --output build/d $(find build/c -name '*.class')
cp build/d/classes.dex ../src/res/helper.dex; ls -l ../src/res/helper.dex
