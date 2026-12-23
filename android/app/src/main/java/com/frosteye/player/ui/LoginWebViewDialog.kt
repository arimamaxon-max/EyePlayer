package com.frosteye.player.ui

import android.annotation.SuppressLint
import android.webkit.CookieManager
import android.webkit.WebSettings
import android.webkit.WebView
import android.webkit.WebViewClient
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.systemBarsPadding
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.viewinterop.AndroidView
import androidx.compose.ui.window.Dialog
import androidx.compose.ui.window.DialogProperties
import androidx.webkit.WebSettingsCompat
import androidx.webkit.WebViewFeature
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import org.json.JSONObject

@SuppressLint("SetJavaScriptEnabled")
@Composable
fun LoginWebViewDialog(
    forcePrompt: Boolean,
    palette: FrostPalette,
    onSuccess: (cookieString: String, authUser: String, pageId: String) -> Unit,
    onDismiss: () -> Unit
) {
    val scope = rememberCoroutineScope()
    var statusText by remember { mutableStateOf("Войди в YouTube или нажми ⋮ → cookies.txt") }
    var webViewRef by remember { mutableStateOf<WebView?>(null) }
    var completed by remember { mutableStateOf(false) }

    val loginUrl = if (forcePrompt) {
        "https://accounts.google.com/ServiceLogin?service=youtube&passive=false&continue=https%3A%2F%2Fm.youtube.com%2F"
    } else {
        "https://m.youtube.com/signin"
    }

    fun checkYouTubeState(view: WebView) {
        if (completed) return
        val curUrl = view.url.orEmpty()
        val onYt = curUrl.startsWith("https://m.youtube.com", ignoreCase = true) ||
            curUrl.startsWith("https://www.youtube.com", ignoreCase = true)
        if (!onYt) return

        view.evaluateJavascript(
            """(function(){
                try {
                    var li = Boolean(window.ytcfg && typeof window.ytcfg.get === 'function' && window.ytcfg.get('LOGGED_IN') === true);
                    var idx = String((window.ytcfg && typeof window.ytcfg.get === 'function' && window.ytcfg.get('SESSION_INDEX')) || '0');
                    var pid = String((window.ytcfg && typeof window.ytcfg.get === 'function' && window.ytcfg.get('DELEGATED_SESSION_ID')) || '');
                    return JSON.stringify({li: li, idx: idx, pid: pid});
                } catch(e) { return '{"li":false}'; }
            })()""".trimIndent()
        ) { raw ->
            if (completed || raw == null) return@evaluateJavascript
            try {
                val unquoted = JSONObject("{\"v\":$raw}").getString("v")
                val meta = JSONObject(unquoted)
                if (meta.optBoolean("li", false)) {
                    val idx = meta.optString("idx", "0")
                    val pid = meta.optString("pid", "")
                    statusText = "Вход выполнен, сохраняем сессию..."
                    scope.launch {
                        delay(800)
                        if (completed) return@launch
                        val cm = CookieManager.getInstance()
                        cm.flush()
                        val merged = listOf(
                            cm.getCookie("https://www.youtube.com").orEmpty(),
                            cm.getCookie("https://m.youtube.com").orEmpty()
                        ).filter { it.isNotBlank() }.joinToString("; ")
                        if (merged.contains("SAPISID")) {
                            completed = true
                            onSuccess(merged, idx, pid)
                        }
                    }
                }
            } catch (_: Exception) {
            }
        }
    }

    LaunchedEffect(webViewRef) {
        while (!completed) {
            delay(1100)
            webViewRef?.let { checkYouTubeState(it) }
        }
    }

    Dialog(
        onDismissRequest = onDismiss,
        properties = DialogProperties(usePlatformDefaultWidth = false)
    ) {
        Column(
            modifier = Modifier
                .fillMaxSize()
                .background(palette.bgTop)
                .systemBarsPadding()
        ) {
            Row(
                modifier = Modifier
                    .fillMaxWidth()
                    .background(palette.searchBg)
                    .padding(horizontal = 16.dp, vertical = 10.dp),
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.SpaceBetween
            ) {
                Column(modifier = Modifier.weight(1f)) {
                    Text("Вход в YouTube", color = palette.textPrimary, fontWeight = FontWeight.SemiBold, fontSize = 15.sp)
                    Text(statusText, color = palette.textSecondary, fontSize = 12.sp)
                }
                TextButton(onClick = onDismiss) {
                    Text("Закрыть", color = Color(0xFFF87171))
                }
            }

            AndroidView(
                modifier = Modifier.weight(1f).fillMaxWidth(),
                factory = { ctx ->
                    val cm = CookieManager.getInstance()
                    cm.setAcceptCookie(true)
                    WebView(ctx).apply {
                        cm.setAcceptThirdPartyCookies(this, true)
                        settings.javaScriptEnabled = true
                        settings.domStorageEnabled = true
                        settings.mixedContentMode = WebSettings.MIXED_CONTENT_COMPATIBILITY_MODE
                        settings.userAgentString =
                            "Mozilla/5.0 (Linux; Android 14; K) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Mobile Safari/537.36"

                        try {
                            if (WebViewFeature.isFeatureSupported(WebViewFeature.REQUESTED_WITH_HEADER_ALLOW_LIST)) {
                                WebSettingsCompat.setRequestedWithHeaderOriginAllowList(settings, emptySet())
                            }
                        } catch (_: Exception) {
                        }

                        webViewClient = object : WebViewClient() {
                            override fun onPageFinished(view: WebView?, url: String?) {
                                super.onPageFinished(view, url)
                                view?.let { checkYouTubeState(it) }
                            }
                        }
                        loadUrl(loginUrl)
                        webViewRef = this
                    }
                }
            )
        }
    }

    DisposableEffect(Unit) {
        onDispose {
            try {
                webViewRef?.stopLoading()
                webViewRef?.destroy()
            } catch (_: Exception) {
            }
        }
    }
}
