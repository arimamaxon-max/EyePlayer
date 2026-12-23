package com.frosteye.player.data

import android.content.Context
import android.net.Uri
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.ensureActive
import kotlinx.coroutines.withContext
import okhttp3.OkHttpClient
import okhttp3.Request
import java.io.File
import java.io.FileOutputStream
import java.util.concurrent.ConcurrentHashMap
import java.util.concurrent.TimeUnit

class AudioDiskCache(context: Context) {
    private val cacheDir = File(context.applicationContext.cacheDir, "audio_cache").apply { mkdirs() }
    private val inFlight = ConcurrentHashMap<String, Boolean>()

    private val client = OkHttpClient.Builder()
        .connectTimeout(8, TimeUnit.SECONDS)
        .readTimeout(15, TimeUnit.SECONDS)
        .followRedirects(true)
        .build()

    private fun safeKey(videoId: String): String =
        videoId.trim().replace(Regex("[^A-Za-z0-9_-]"), "_")

    fun getCachedFile(videoId: String): File? {
        val key = safeKey(videoId)
        if (key.isEmpty()) return null
        val files = cacheDir.listFiles() ?: return null
        for (f in files) {
            if (!f.isFile) continue
            val name = f.name
            if (name.startsWith("$key.") && !name.endsWith(".part") && f.length() > MIN_VALID_BYTES) {
                try {
                    f.setLastModified(System.currentTimeMillis())
                } catch (_: Exception) {
                }
                return f
            }
        }
        return null
    }

    fun delete(videoId: String) {
        val key = safeKey(videoId)
        if (key.isEmpty()) return
        cacheDir.listFiles()?.forEach { f ->
            if (f.isFile && f.name.startsWith("$key.")) {
                try { f.delete() } catch (_: Exception) { }
            }
        }
    }

    fun getCacheSizeBytes(): Long {
        return cacheDir.listFiles()?.filter { it.isFile && !it.name.endsWith(".part") }?.sumOf { it.length() } ?: 0L
    }

    fun getCachedFileCount(): Int {
        return cacheDir.listFiles()?.count { it.isFile && !it.name.endsWith(".part") && it.length() > MIN_VALID_BYTES } ?: 0
    }

    fun clearAll() {
        cacheDir.listFiles()?.forEach { f ->
            if (f.isFile) {
                try { f.delete() } catch (_: Exception) { }
            }
        }
    }

    suspend fun prefetchTrack(track: TrackItem, yt: YouTubeService): Boolean = withContext(Dispatchers.IO) {
        if (track.source == "local" || track.hasLocalSource()) return@withContext false
        val id = track.videoId.trim()
        if (id.isEmpty()) return@withContext false
        // Skip huge mixes (> 15 min) so one long video does not evict dozens of songs
        if (track.durationSeconds > 900) return@withContext false
        if (getCachedFile(id) != null) return@withContext true

        val key = safeKey(id)
        if (inFlight.putIfAbsent(key, true) != null) return@withContext false

        val tmpFile = File(cacheDir, "$key.part")
        try {
            ensureActive()
            val resolved = yt.resolveAudioUrl(id, allowHls = false, preferHls = false, skipCache = true)
            ensureActive()
            if (resolved.url.isBlank() || resolved.isHls) return@withContext false

            val ext = when {
                track.source == "sc" -> "mp3"
                resolved.url.contains("mime=audio%2Fwebm", ignoreCase = true) ||
                    resolved.url.contains("mime=audio/webm", ignoreCase = true) -> "webm"
                else -> "m4a"
            }
            val finalFile = File(cacheDir, "$key.$ext")
            if (tmpFile.exists()) tmpFile.delete()

            val isYtPlayback = resolved.url.contains("googlevideo.com/videoplayback", ignoreCase = true)
            val ok = if (isYtPlayback) {
                downloadChunked(resolved.url, resolved.userAgent, tmpFile)
            } else {
                downloadDirect(resolved.url, resolved.userAgent, tmpFile)
            }

            if (!ok || tmpFile.length() <= MIN_VALID_BYTES) {
                tmpFile.delete()
                return@withContext false
            }

            if (finalFile.exists()) finalFile.delete()
            if (!tmpFile.renameTo(finalFile)) {
                tmpFile.copyTo(finalFile, overwrite = true)
                tmpFile.delete()
            }
            try { finalFile.setLastModified(System.currentTimeMillis()) } catch (_: Exception) { }
            trimCacheIfNeeded()
            true
        } catch (e: CancellationException) {
            try { if (tmpFile.exists()) tmpFile.delete() } catch (_: Exception) { }
            throw e
        } catch (_: Exception) {
            try { if (tmpFile.exists()) tmpFile.delete() } catch (_: Exception) { }
            false
        } finally {
            inFlight.remove(key)
        }
    }

    private suspend fun downloadDirect(url: String, userAgent: String, outFile: File): Boolean = withContext(Dispatchers.IO) {
        val req = Request.Builder()
            .url(url)
            .header("User-Agent", userAgent)
            .build()
        client.newCall(req).execute().use { resp ->
            if (!resp.isSuccessful) return@withContext false
            val body = resp.body ?: return@withContext false
            var total = 0L
            body.byteStream().use { input ->
                FileOutputStream(outFile).use { output ->
                    val buf = ByteArray(16 * 1024)
                    while (true) {
                        ensureActive()
                        val read = input.read(buf)
                        if (read <= 0) break
                        total += read
                        if (total > MAX_SINGLE_FILE_BYTES) return@withContext false
                        output.write(buf, 0, read)
                    }
                    output.flush()
                }
            }
            total > MIN_VALID_BYTES
        }
    }

    private suspend fun downloadChunked(url: String, userAgent: String, outFile: File): Boolean = withContext(Dispatchers.IO) {
        var totalLength = Uri.parse(url).getQueryParameter("clen")?.toLongOrNull() ?: -1L
        if (totalLength > MAX_SINGLE_FILE_BYTES) return@withContext false

        var pos = 0L
        val buf = ByteArray(16 * 1024)
        FileOutputStream(outFile).use { output ->
            while (true) {
                ensureActive()
                if (totalLength > 0L && pos >= totalLength) break
                val end = if (totalLength > 0L) minOf(pos + CHUNK_SIZE - 1L, totalLength - 1L) else (pos + CHUNK_SIZE - 1L)
                val req = Request.Builder()
                    .url(url)
                    .header("User-Agent", userAgent)
                    .header("Range", "bytes=$pos-$end")
                    .build()

                var chunkRead = 0L
                client.newCall(req).execute().use { resp ->
                    if (!resp.isSuccessful && resp.code != 206) return@withContext false
                    if (totalLength <= 0L) {
                        val cr = resp.header("Content-Range")
                        val slash = cr?.lastIndexOf('/') ?: -1
                        if (slash > 0 && slash + 1 < cr!!.length) {
                            val parsed = cr.substring(slash + 1).trim().toLongOrNull()
                            if (parsed != null && parsed > 0L) {
                                totalLength = parsed
                                if (totalLength > MAX_SINGLE_FILE_BYTES) return@withContext false
                            }
                        }
                    }
                    val body = resp.body ?: return@withContext false
                    body.byteStream().use { input ->
                        while (true) {
                            ensureActive()
                            val r = input.read(buf)
                            if (r <= 0) break
                            output.write(buf, 0, r)
                            chunkRead += r
                            pos += r
                            if (pos > MAX_SINGLE_FILE_BYTES) return@withContext false
                        }
                    }
                }
                if (chunkRead <= 0L) break
                if (totalLength <= 0L && chunkRead < CHUNK_SIZE) break
            }
            output.flush()
        }
        pos > MIN_VALID_BYTES && (totalLength <= 0L || pos >= totalLength)
    }

    private fun trimCacheIfNeeded() {
        val now = System.currentTimeMillis()
        cacheDir.listFiles()?.forEach { f ->
            if (f.isFile && f.name.endsWith(".part") && now - f.lastModified() > 10 * 60_000L) {
                try { f.delete() } catch (_: Exception) { }
            }
        }
        val files = cacheDir.listFiles()?.filter { it.isFile && !it.name.endsWith(".part") } ?: return
        var total = files.sumOf { it.length() }
        if (total <= MAX_CACHE_BYTES) return
        val sortedOldestFirst = files.sortedBy { it.lastModified() }
        for (f in sortedOldestFirst) {
            if (total <= TARGET_AFTER_TRIM_BYTES) break
            val len = f.length()
            if (f.delete()) {
                total -= len
            }
        }
    }

    companion object {
        private const val CHUNK_SIZE = 512L * 1024L
        private const val MIN_VALID_BYTES = 8L * 1024L
        private const val MAX_SINGLE_FILE_BYTES = 35L * 1024L * 1024L
        private const val MAX_CACHE_BYTES = 250L * 1024L * 1024L
        private const val TARGET_AFTER_TRIM_BYTES = 200L * 1024L * 1024L
    }
}
