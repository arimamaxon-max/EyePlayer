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
    @Volatile
    private var pinnedKeys: Set<String> = emptySet()

    private val client = YouTubeService.sharedStreamClient.newBuilder()
        .connectTimeout(7, TimeUnit.SECONDS)
        .readTimeout(12, TimeUnit.SECONDS)
        .callTimeout(55, TimeUnit.SECONDS)
        .build()

    private fun safeKey(videoId: String): String =
        videoId.trim().replace(Regex("[^A-Za-z0-9_-]"), "_")

    fun setPinnedTracks(currentVideoId: String?, recentVideoIds: Collection<String>) {
        val next = mutableSetOf<String>()
        currentVideoId?.takeIf { it.isNotBlank() }?.let { next.add(safeKey(it)) }
        for (id in recentVideoIds) {
            if (id.isNotBlank()) next.add(safeKey(id))
            if (next.size >= MAX_PINNED_TRACKS) break
        }
        pinnedKeys = next
    }

    fun setPinnedTracks(currentVideoId: String?, lastVideoId: String?) {
        setPinnedTracks(currentVideoId, if (!lastVideoId.isNullOrBlank()) listOf(lastVideoId) else emptyList())
    }

    fun cancelActivePrefetch() {
        try {
            client.dispatcher.cancelAll()
        } catch (_: Exception) {
        }
    }

    fun getCachedFile(videoId: String, expectedDurationSec: Int = 0): File? {
        val key = safeKey(videoId)
        if (key.isEmpty()) return null
        val files = cacheDir.listFiles() ?: return null
        val minExpected = if (expectedDurationSec > 0) {
            maxOf(MIN_VALID_BYTES, expectedDurationSec.toLong() * MIN_BYTES_PER_SEC)
        } else {
            MIN_VALID_BYTES
        }
        for (f in files) {
            if (!f.isFile) continue
            val name = f.name
            if (name.startsWith("$key.") && !name.endsWith(".part")) {
                if (f.length() >= minExpected) {
                    try {
                        f.setLastModified(System.currentTimeMillis())
                    } catch (_: Exception) {
                    }
                    return f
                } else {
                    // Remove corrupt/truncated stub so playback/replay streams cleanly
                    try { f.delete() } catch (_: Exception) { }
                }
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

    fun getCachedVideoIds(): Set<String> {
        val files = cacheDir.listFiles() ?: return emptySet()
        val out = HashSet<String>()
        for (f in files) {
            if (!f.isFile || f.name.endsWith(".part") || f.length() < MIN_VALID_BYTES) continue
            val dot = f.name.indexOf('.')
            val raw = if (dot > 0) f.name.substring(0, dot) else f.name
            if (raw.isNotEmpty()) out.add(raw)
        }
        return out
    }

    fun clearAll() {
        cancelActivePrefetch()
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
        // Skip only very long mixes (> 15 min) so they never clog mobile cache.
        // Allow durationSeconds == 0 (unknown duration) and enforce byte cap via clen / MAX_SINGLE_FILE_BYTES.
        if (track.durationSeconds > MAX_PREFETCH_DURATION_SEC) return@withContext false
        if (getCachedFile(id, track.durationSeconds) != null) return@withContext true

        // Keep healthy free space on device storage
        val usable = try { cacheDir.usableSpace } catch (_: Exception) { Long.MAX_VALUE }
        if (usable < MIN_FREE_SPACE_BYTES) {
            trimCacheIfNeeded(forceTargetBytes = LOW_SPACE_TARGET_BYTES)
            if (try { cacheDir.usableSpace } catch (_: Exception) { Long.MAX_VALUE } < MIN_FREE_SPACE_BYTES) {
                return@withContext false
            }
        }

        val key = safeKey(id)
        if (inFlight.putIfAbsent(key, true) != null) return@withContext false

        val tmpFile = File(cacheDir, "$key.part")
        try {
            ensureActive()
            val resolved = yt.resolveAudioUrl(id, allowHls = false, preferHls = false, skipCache = false)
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

            val minExpected = maxOf(MIN_VALID_BYTES, track.durationSeconds.toLong() * MIN_BYTES_PER_SEC)
            if (!ok || tmpFile.length() < minExpected) {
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
            val expectedLen = body.contentLength()
            if (expectedLen > MAX_SINGLE_FILE_BYTES) return@withContext false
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
            total > MIN_VALID_BYTES && (expectedLen <= 0L || total >= expectedLen)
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
        // Only accept complete verified files (never save truncated chunks as playable tracks)
        pos > MIN_VALID_BYTES && totalLength > 0L && pos >= totalLength
    }

    private fun trimCacheIfNeeded(forceTargetBytes: Long = TARGET_AFTER_TRIM_BYTES) {
        val now = System.currentTimeMillis()
        cacheDir.listFiles()?.forEach { f ->
            if (f.isFile && f.name.endsWith(".part") && now - f.lastModified() > 5 * 60_000L) {
                try { f.delete() } catch (_: Exception) { }
            }
        }
        val files = cacheDir.listFiles()?.filter { it.isFile && !it.name.endsWith(".part") } ?: return
        var total = files.sumOf { it.length() }
        val limit = if (forceTargetBytes < TARGET_AFTER_TRIM_BYTES) forceTargetBytes else MAX_CACHE_BYTES
        if (total <= limit) return
        val pinned = pinnedKeys
        // Evict unpinned oldest files first so currently playing & just-played tracks survive for replay
        val unpinnedOldestFirst = files.filter { f ->
            val dot = f.name.indexOf('.')
            val base = if (dot > 0) f.name.substring(0, dot) else f.name
            base !in pinned
        }.sortedBy { it.lastModified() }
        for (f in unpinnedOldestFirst) {
            if (total <= forceTargetBytes) break
            val len = f.length()
            if (f.delete()) {
                total -= len
            }
        }
    }

    companion object {
        private const val CHUNK_SIZE = 512L * 1024L
        private const val MIN_VALID_BYTES = 16L * 1024L
        private const val MIN_BYTES_PER_SEC = 1_500L // gentle floor (~12 kbps) so quiet VBR Opus tracks are never falsely evicted
        private const val MAX_PREFETCH_DURATION_SEC = 900 // 15 min max for background caching
        private const val MAX_SINGLE_FILE_BYTES = 20L * 1024L * 1024L
        private const val MAX_CACHE_BYTES = 250L * 1024L * 1024L
        private const val TARGET_AFTER_TRIM_BYTES = 190L * 1024L * 1024L
        private const val LOW_SPACE_TARGET_BYTES = 60L * 1024L * 1024L
        private const val MIN_FREE_SPACE_BYTES = 150L * 1024L * 1024L
        private const val MAX_PINNED_TRACKS = 8 // current + last 7 played tracks stay pinned for instant offline replay
    }
}
