package ir.sapioai.android

import androidx.compose.ui.test.assertIsNotEnabled
import androidx.compose.ui.test.assertIsDisplayed
import androidx.compose.ui.test.junit4.createAndroidComposeRule
import androidx.compose.ui.test.onAllNodesWithText
import androidx.compose.ui.test.onNodeWithText
import org.junit.Rule
import org.junit.Test

class SignInScreenTest {
    @get:Rule val compose = createAndroidComposeRule<MainActivity>()

    @Test
    fun signedOutAppExposesPersianCredentialsAndDisablesEmptySubmission() {
        compose.waitUntil(10_000) {
            compose.onAllNodesWithText("ورود به حساب").fetchSemanticsNodes().isNotEmpty()
        }
        compose.onNodeWithText("ایمیل").assertIsDisplayed()
        compose.onNodeWithText("گذرواژه").assertIsDisplayed()
        compose.onNodeWithText("ورود").assertIsNotEnabled()
        compose.onNodeWithText("ساخت حساب").assertDoesNotExist()
        compose.onNodeWithText("هنوز حساب کاربری ندارید؟", substring = true).assertExists()
    }
}
