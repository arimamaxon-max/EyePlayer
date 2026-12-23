package com.frosteye.player.data

import android.graphics.BitmapFactory
import android.util.LruCache
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.graphics.asImageBitmap
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.sync.withPermit
import kotlinx.coroutines.withContext
import okhttp3.OkHttpClient
import okhttp3.Request
import java.util.concurrent.TimeUnit

object CoverCache {
    private val accents = LruCache<String, Int>(96)
    private val slots = kotlinx.coroutines.sync.Semaphore(6)
    fun color(id: String) = accents.get(id)
    private val client = OkHttpClient.Builder()
        .connectTimeout(5, TimeUnit.SECONDS)
        .readTimeout(6, TimeUnit.SECONDS)
        .callTimeout(7, TimeUnit.SECONDS)
        .build()

    private val lru = LruCache<String, ImageBitmap>(64)

    fun getCached(videoId: String): ImageBitmap? = if (videoId.isEmpty()) null else lru.get(videoId)

    suspend fun loadCover(videoId: String, thumbnail: String = ""): ImageBitmap? = slots.withPermit {
        fetch(videoId, thumbnail)
    }

    private suspend fun fetch(videoId: String, thumbnail: String): ImageBitmap? = withContext(Dispatchers.IO) {
        if (videoId.isBlank() || videoId.startsWith("local:")) return@withContext null
        lru.get(videoId)?.let { return@withContext it }

        val urls = buildList {
            if (thumbnail.startsWith("https://")) add(thumbnail)
            if (SoundCloudService.isSoundCloudId(videoId)) {
                SoundCloudService.getArtworkUrl(videoId).takeIf { it.startsWith("https://") && it !in this }?.let { add(it) }
            } else {
                val hq = "https://i.ytimg.com/vi/$videoId/hqdefault.jpg"
                val mq = "https://i.ytimg.com/vi/$videoId/mqdefault.jpg"
                if (hq !in this) add(hq)
                if (mq !in this) add(mq)
            }
        }.distinct()
        for (url in urls) {
            try {
                val req = Request.Builder().url(url).build()
                client.newCall(req).execute().use { resp ->
                    if (!resp.isSuccessful) continue
                    val bytes = resp.body?.bytes() ?: continue
                    val bmp = BitmapFactory.decodeByteArray(bytes, 0, bytes.size) ?: continue
                    val square = if (bmp.width > 512 || bmp.height > 512) {
                        val scale = 512f / maxOf(bmp.width, bmp.height)
                        android.graphics.Bitmap.createScaledBitmap(bmp, (bmp.width * scale).toInt().coerceAtLeast(1),
                            (bmp.height * scale).toInt().coerceAtLeast(1), true)
                    } else bmp
                    val palette = androidx.palette.graphics.Palette.from(square).maximumColorCount(16).generate()
                    val swatch = palette.vibrantSwatch ?: palette.lightVibrantSwatch
                        ?: palette.dominantSwatch?.takeIf { it.hsl[1] > .32f }
                    if (swatch != null) {
                        val hsl = swatch.hsl.clone()
                        hsl[2] = hsl[2].coerceIn(.60f, .78f)
                        accents.put(videoId, androidx.core.graphics.ColorUtils.HSLToColor(hsl))
                    }
                    val img = square.asImageBitmap()
                    lru.put(videoId, img)
                    return@withContext img
                }
            } catch (_: Exception) {
            }
        }
        null
    }
}
