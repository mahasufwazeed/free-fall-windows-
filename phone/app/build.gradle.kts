import java.util.Properties

plugins {
    id("com.android.application")
    id("org.jetbrains.kotlin.plugin.compose")
}

// The key an update must be signed with. It is not in the repository: see README.md.
val keys = providers.environmentVariable("FREEFALL_PHONE_KEYS").orNull?.let { file(it) }?.takeIf { it.exists() }
    ?.let { f -> Properties().apply { f.inputStream().use { load(it) } } }

android {
    namespace = "run.freefall.phone"
    compileSdk {
        version = release(37)
    }
    defaultConfig {
        applicationId = "run.freefall.phone"
        minSdk = 26
        targetSdk = 37
        versionCode = 7
        versionName = "1.6.0"
        // Every phone since Android 8, and the emulator.
        ndk { abiFilters += listOf("arm64-v8a", "armeabi-v7a", "x86_64") }
    }
    signingConfigs {
        if (keys != null) create("own") {
            storeFile = file(keys.getProperty("store"))
            storePassword = keys.getProperty("password")
            keyAlias = keys.getProperty("alias")
            keyPassword = keys.getProperty("password")
        }
    }
    buildTypes {
        release {
            isMinifyEnabled = true
            isShrinkResources = true
            proguardFiles(getDefaultProguardFile("proguard-android-optimize.txt"), "proguard-rules.pro")
            signingConfig = signingConfigs.getByName(if (keys != null) "own" else "debug")
        }
    }
    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }
    buildFeatures {
        compose = true
        buildConfig = true
    }
    packaging {
        // A smaller download: the APK does not come from a store that would do this.
        jniLibs { useLegacyPackaging = true }
        resources {
            excludes += "/META-INF/{AL2.0,LGPL2.1}"
        }
    }
}

dependencies {
    implementation(platform("androidx.compose:compose-bom:2026.02.01"))
    implementation("androidx.compose.ui:ui")
    implementation("androidx.compose.material3:material3")
    implementation("androidx.activity:activity-compose:1.10.1")
    implementation("androidx.core:core-ktx:1.15.0")
    implementation("androidx.lifecycle:lifecycle-runtime-compose:2.10.0")
    implementation("org.jetbrains.kotlinx:kotlinx-serialization-json:1.13.0")
    // Reads the code of the PC on the phone itself, also without Google Play.
    implementation("androidx.camera:camera-camera2:1.6.0")
    implementation("androidx.camera:camera-lifecycle:1.6.0")
    implementation("androidx.camera:camera-view:1.6.0")
    implementation("com.google.mlkit:barcode-scanning:17.3.0")
    // Hears “Hey Freefall” on the phone itself. tools/hear.sh puts it there, with its model.
    implementation(files("libs/sherpa-onnx.aar"))
    // The scanner itself asks for older ones.
    constraints {
        implementation("androidx.fragment:fragment:1.8.9")
        implementation("androidx.lifecycle:lifecycle-livedata:2.10.0")
        implementation("com.google.mlkit:vision-common:17.3.0")
        implementation("com.google.mlkit:common:18.11.0")
        implementation("androidx.appcompat:appcompat:1.7.1")
    }
    testImplementation("junit:junit:4.13.2")
}
