import java.util.Properties

plugins {
    id("com.android.application")
    id("org.jetbrains.kotlin.android")
    id("org.jetbrains.kotlin.plugin.compose")
}

// 보이는 이름은 여기 한 줄 (앱 이름 · 저장 폴더 · 저장소 · 릴리스 파일 이름이 모두 따라옴). 앱 ID 는 바꾸지 말 것
val appName = "PhoneOnPc"
// 앱 안 업데이트 (사이트 · GitHub 에 새 버전을 묻고, 시스템 설치 창으로 넘김). 스토어용 빌드처럼 스스로 업데이트하면 안 될 때만 false
val isPublic = true

android {
    namespace = "com.namulabs.phoneonpc"
    compileSdk = 35
    defaultConfig {
        applicationId = "com.namulabs.phoneonpc"
        minSdk = 26
        targetSdk = 35
        // 새 버전을 낼 때마다 둘 다 올림 (versionCode 가 그대로면 업데이트가 설치되지 않음)
        versionCode = (findProperty("testCode") as String?)?.toInt() ?: 4
        versionName = (findProperty("testVersion") as String?) ?: "0.11.0"
        manifestPlaceholders["appName"] = appName
        buildConfigField("boolean", "PUBLIC", "$isPublic")
        buildConfigField("String", "APP", "\"$appName\"")
        // 업데이트 시험에서만: 가짜 릴리스 서버 주소 (배포판은 빈칸 = 실제 주소)
        buildConfigField("String", "UPDATE_BASE", "\"" + ((findProperty("updateBase") as String?) ?: "") + "\"")
    }
    // 배포 키: android/signing/keystore.properties + release.jks (저장소에 넣지 말 것 · 잃어버리면 업데이트 불가). 없으면 debug 키
    val ksFile = rootProject.file("signing/keystore.properties")
    val ks = Properties().apply { if (ksFile.exists()) ksFile.inputStream().use { load(it) } }
    signingConfigs {
        if (ksFile.exists()) create("release") {
            storeFile = rootProject.file("signing/" + ks.getProperty("storeFile"))
            storePassword = ks.getProperty("storePassword")
            keyAlias = ks.getProperty("keyAlias")
            keyPassword = ks.getProperty("keyPassword")
        }
    }
    buildTypes {
        release {
            isMinifyEnabled = true
            isShrinkResources = true
            proguardFiles(getDefaultProguardFile("proguard-android-optimize.txt"), "proguard-rules.pro")
            signingConfig = signingConfigs.findByName("release") ?: signingConfigs.getByName("debug")
        }
    }
    if (isPublic) sourceSets { getByName("debug").manifest.srcFile("src/public/AndroidManifest.xml"); getByName("release").manifest.srcFile("src/public/AndroidManifest.xml") }
    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }
    kotlinOptions { jvmTarget = "17"; freeCompilerArgs += listOf("-opt-in=androidx.compose.foundation.layout.ExperimentalLayoutApi", "-opt-in=androidx.compose.foundation.ExperimentalFoundationApi") }
    buildFeatures { compose = true; buildConfig = true }
    testOptions { unitTests.isReturnDefaultValues = true }
    packaging { resources { excludes += listOf("META-INF/DEPENDENCIES", "META-INF/*.md", "META-INF/INDEX.LIST") } }
}

dependencies {
    implementation(project(":adb"))
    implementation(platform("androidx.compose:compose-bom:2024.12.01"))
    implementation("androidx.core:core-ktx:1.15.0")
    implementation("androidx.activity:activity-compose:1.9.3")
    implementation("androidx.lifecycle:lifecycle-runtime-ktx:2.8.7")
    implementation("androidx.compose.ui:ui")
    implementation("androidx.compose.foundation:foundation")
    implementation("androidx.compose.material3:material3")
    implementation("androidx.compose.material:material-icons-extended")
    implementation("org.jetbrains.kotlinx:kotlinx-coroutines-android:1.9.0")
    implementation("org.conscrypt:conscrypt-android:2.5.2")          // Android 8~11 에서 짝짓기할 때만 씀

    testImplementation("junit:junit:4.13.2")
    testImplementation("org.json:json:20240303")
}
