plugins { id("com.android.application") version "9.5.3" }
android {
    namespace = "app.alphacam.mobile"
    compileSdk { version = release(37) }
    defaultConfig {
        applicationId = "app.alphacam.mobile"
        minSdk = 26
        targetSdk = 37
        versionCode = 12
        versionName = "0.10.0"
    }
    packaging { jniLibs { useLegacyPackaging = true } }
    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }
}
dependencies {
    implementation("com.google.mediapipe:tasks-vision") {
        version { strictly("0.10.29") }
        because("Keep Android 8 support. MediaPipe 1.5 requires Android 9.")
    }
    implementation("com.google.zxing:core:3.6.0")
    implementation("com.microsoft.onnxruntime:onnxruntime-android:1.32.0")
}
