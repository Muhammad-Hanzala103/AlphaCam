plugins {
    id("com.android.application") version "9.5.3"
    // Select the compiler for AGP's built-in Kotlin integration.
    id("org.jetbrains.kotlin.jvm") version "2.5.0" apply false
}
val modern = !providers.gradleProperty("android8").isPresent
android {
    namespace = "app.alphacam.mobile"
    compileSdk { version = release(37) }
    defaultConfig {
        applicationId = "app.alphacam.mobile"
        minSdk = if(modern) 28 else 26
        targetSdk = 37
        versionCode = 15
        versionName = "0.11.2"
    }
    packaging { jniLibs { useLegacyPackaging = true } }
    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }
}
dependencies {
    testImplementation("junit:junit:4.13.2")
    if(modern) implementation("com.google.mediapipe:tasks-vision:1.5.0")
    else implementation("com.google.mediapipe:tasks-vision") {
        version { strictly("0.10.29") }
        because("Keep Android 8 support. MediaPipe 1.5 requires Android 9.")
    }
    implementation("com.google.zxing:core:3.6.0")
    implementation("com.microsoft.onnxruntime:onnxruntime-android:1.32.0")
}
