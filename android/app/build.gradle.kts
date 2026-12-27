plugins { id("com.android.application") version "9.4.1" }
android {
    namespace = "app.alphacam.mobile"
    compileSdk { version = release(37) }
    defaultConfig {
        applicationId = "app.alphacam.mobile"
        minSdk = 26
        targetSdk = 35
        versionCode = 7
        versionName = "0.7.0"
    }
    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }
}
dependencies { implementation("com.google.zxing:core:3.5.3") }