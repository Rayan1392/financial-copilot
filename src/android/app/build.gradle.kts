import java.net.URI
import org.jetbrains.kotlin.gradle.dsl.JvmTarget

plugins {
    alias(libs.plugins.android.application)
    alias(libs.plugins.kotlin.android)
    alias(libs.plugins.kotlin.compose)
}

fun configuredOrigin(key: String) = providers.gradleProperty(key).orNull?.let { value ->
    val origin = URI(value)
    require(origin.scheme == "https" && origin.host != null && origin.userInfo == null &&
        origin.query == null && origin.fragment == null && origin.path in listOf("", "/")
    ) { "$key must be an HTTPS origin." }
    origin.toASCIIString().trimEnd('/')
}

val apiOrigin = configuredOrigin("sapioApiOrigin")
val webOrigin = configuredOrigin("sapioWebOrigin")
val useEmulatorBackend = providers.gradleProperty("sapioUseEmulatorBackend").orNull == "true"
require(!useEmulatorBackend || apiOrigin == null) { "Select either the local emulator backend or an HTTPS API origin." }

android {
    namespace = "ir.sapioai.android"
    compileSdk = 36

    defaultConfig {
        applicationId = providers.gradleProperty("sapioApplicationId").getOrElse("ir.sapioai.android.staging")
        minSdk = providers.gradleProperty("sapioMinSdk").map(String::toInt).getOrElse(28)
        targetSdk = 36
        testInstrumentationRunner = "androidx.test.runner.AndroidJUnitRunner"
        versionCode = providers.gradleProperty("sapioVersionCode").map(String::toInt).getOrElse(1)
        providers.gradleProperty("sapioVersionName").orNull?.let { versionName = it }
        buildConfigField("String", "API_ORIGIN", "\"${apiOrigin.orEmpty()}\"")
        buildConfigField("String", "WEB_ORIGIN", "\"${webOrigin ?: if (apiOrigin == null) "https://sapioai.ir" else ""}\"")
    }

    buildTypes {
        debug {
            if (useEmulatorBackend) {
                buildConfigField("String", "API_ORIGIN", "\"http://10.0.2.2:5074\"")
                buildConfigField("String", "WEB_ORIGIN", "\"${webOrigin ?: "http://10.0.2.2:8080"}\"")
            }
        }
    }

    buildFeatures {
        buildConfig = true
        compose = true
    }

    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }
}

kotlin {
    compilerOptions.jvmTarget.set(JvmTarget.JVM_17)
}

dependencies {
    implementation(platform(libs.compose.bom))
    implementation(libs.compose.foundation)
    implementation(libs.compose.material3)
    implementation(libs.compose.ui)
    implementation(libs.activity.compose)
    implementation(libs.lifecycle.viewmodel.ktx)
    implementation(libs.lifecycle.runtime.compose)
    implementation(libs.okhttp)
    implementation(libs.coroutines.android)
    testImplementation(libs.junit)
    testImplementation(libs.json)
    testImplementation(libs.okhttp.mockwebserver)
    androidTestImplementation(platform(libs.compose.bom))
    androidTestImplementation(libs.compose.ui.test.junit)
    androidTestImplementation(libs.androidx.test.runner)
}
