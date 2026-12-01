package ir.sapioai.android

import android.os.Bundle
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.lifecycle.ViewModelProvider
import ir.sapioai.android.ui.SapioApp

class MainActivity : ComponentActivity() {
    private lateinit var model: SapioViewModel

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        enableEdgeToEdge()
        model = ViewModelProvider(this)[SapioViewModel::class.java]
        setContent { SapioApp(model) }
    }

    override fun onResume() {
        super.onResume()
        model.resumed(true)
    }

    override fun onPause() {
        model.resumed(false)
        super.onPause()
    }
}
