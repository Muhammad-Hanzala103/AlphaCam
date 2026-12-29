plugins { id("com.android.application") version "9.4.1" }
android {
    namespace = "app.alphacam.mobile"
    compileSdk { version = release(37) }
    defaultConfig {
        applicationId = "app.alphacam.mobile"
        minSdk = 26
        targetSdk = 35
        versionCode = 10
        versionName = "0.9.0"
    }
    packaging { jniLibs { useLegacyPackaging = true } }
    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }
}
dependencies {
    implementation("com.google.zxing:core:3.5.3")
    implementation("com.microsoft.onnxruntime:onnxruntime-android:1.24.3")
}
