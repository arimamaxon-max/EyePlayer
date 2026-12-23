package com.frosteye.player.data

import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import okhttp3.OkHttpClient
import okhttp3.Request
import org.json.JSONArray
import org.json.JSONObject
import java.net.URLEncoder
import java.util.concurrent.ConcurrentHashMap
import java.util.concurrent.TimeUnit

class LyricsService {
    private val client = OkHttpClient.Builder()
        .connectTimeout(6, TimeUnit.SECONDS)
        .readTimeout(8, TimeUnit.SECONDS)
        .callTimeout(10, TimeUnit.SECONDS)
        .build()

    private val cache = ConcurrentHashMap<String, LyricsResult>()

    fun tryGetCached(key: String): LyricsResult? = if (key.isEmpty()) null else cache[key]

    suspend fun getLyrics(track: TrackItem): LyricsResult = withContext(Dispatchers.IO) {
        val key = track.uniqueKey()
        if (key.isNotEmpty()) {
            cache[key]?.let { return@withContext it }
        }

        val (cleanTitle, cleanArtist) = cleanTrackMeta(track.title, track.author)
        if (cleanTitle.isEmpty()) return@withContext LyricsResult()

        var res: LyricsResult? = null
        try {
            if (cleanArtist.isNotEmpty() && track.durationSeconds > 0) {
                val url = "https://lrclib.net/api/get?track_name=${enc(cleanTitle)}&artist_name=${enc(cleanArtist)}&duration=${track.durationSeconds}"
                res = querySingle(url)
            }
            if (res == null || !res.found) {
                val q = if (cleanArtist.isNotEmpty()) "$cleanArtist $cleanTitle" else cleanTitle
                res = querySearch("https://lrclib.net/api/search?q=${enc(q)}", track.durationSeconds)
            }
            if (res == null || !res.found) {
                res = querySearch("https://lrclib.net/api/search?track_name=${enc(cleanTitle)}", track.durationSeconds)
            }
        } catch (_: Exception) {
            res = null
        }

        val finalRes = res ?: LyricsResult()
        if (key.isNotEmpty()) {
            if (cache.size > 120) cache.clear()
            cache[key] = finalRes
        }
        finalRes
    }

    private fun querySingle(url: String): LyricsResult? {
        val req = Request.Builder().url(url).header("User-Agent", "FrostEyeAndroid/1.0").build()
        client.newCall(req).execute().use { resp ->
            if (!resp.isSuccessful) return null
            val body = resp.body?.string() ?: return null
            return extractFromObject(JSONObject(body))
        }
    }

    private fun querySearch(url: String, targetDuration: Int): LyricsResult? {
        val req = Request.Builder().url(url).header("User-Agent", "FrostEyeAndroid/1.0").build()
        client.newCall(req).execute().use { resp ->
            if (!resp.isSuccessful) return null
            val body = resp.body?.string() ?: return null
            val arr = JSONArray(body)
            var bestSynced: LyricsResult? = null
            var bestScore = Double.NEGATIVE_INFINITY
            var bestPlain: LyricsResult? = null

            for (i in 0 until arr.length()) {
                val obj = arr.optJSONObject(i) ?: continue
                val cand = extractFromObject(obj) ?: continue
                if (!cand.found) continue
                val dur = obj.optDouble("duration", 0.0)
                var score = if (cand.isSynced) 100.0 else 10.0
                if (targetDuration > 0 && dur > 0) {
                    score -= minOf(40.0, kotlin.math.abs(targetDuration - dur) * 1.2)
                }
                if (cand.isSynced && score > bestScore) {
                    bestScore = score
                    bestSynced = cand
                } else if (!cand.isSynced && bestPlain == null) {
                    bestPlain = cand
                }
            }
            return bestSynced ?: bestPlain
        }
    }

    private fun extractFromObject(obj: JSONObject): LyricsResult? {
        val synced = obj.optString("syncedLyrics", "")
        if (synced.isNotBlank() && synced != "null") {
            val parsed = parseLrc(synced)
            if (parsed.isNotEmpty()) {
                return LyricsResult(found = true, isSynced = true, source = "LRCLIB", lines = parsed)
            }
        }
        val plain = obj.optString("plainLyrics", "")
        if (plain.isNotBlank() && plain != "null") {
            val lines = plain.replace("\r\n", "\n").split('\n').map { LyricLine(-1.0, it.trim()) }
            if (lines.isNotEmpty()) {
                return LyricsResult(found = true, isSynced = false, source = "LRCLIB", lines = lines)
            }
        }
        return null
    }

    companion object {
        private val NOISE_RX = Regex(
            """\s*[\(\[](?:official\s*(?:music\s*)?video|official\s*audio|lyric\s*video|lyrics?|audio|hd|4k|hq|mv|m/v|feat\.?[^\)\]]*|ft\.?[^\)\]]*|prod\.?[^\)\]]*|slowed[^\)\]]*|reverb[^\)\]]*|bass\s*boosted[^\)\]]*)[\)\]]""",
            RegexOption.IGNORE_CASE
        )
        private val FEAT_RX = Regex("""\s+(?:feat\.?|ft\.?|featuring)\s+.*$""", RegexOption.IGNORE_CASE)
        private val LRC_RX = Regex("""\[(\d{1,3}):(\d{1,2})(?:[.:](\d{1,3}))?]""")

        private fun enc(s: String): String = URLEncoder.encode(s, "UTF-8")

        fun cleanTrackMeta(rawTitle: String, rawAuthor: String): Pair<String, String> {
            var title = NOISE_RX.replace(rawTitle.trim(), "").trim()
            var artist = rawAuthor.trim()
                .replace(Regex("""\s*-\s*Topic$""", RegexOption.IGNORE_CASE), "")
                .replace(Regex("""\s+VEVO$""", RegexOption.IGNORE_CASE), "")
                .trim()

            val sep = listOf(" - ", " — ", " – ").firstOrNull { title.contains(it) }
            if (sep != null) {
                val idx = title.indexOf(sep)
                if (idx in 1 until (title.length - sep.length)) {
                    val left = title.substring(0, idx).trim()
                    val right = title.substring(idx + sep.length).trim()
                    if (artist.isEmpty() || title.contains(artist, ignoreCase = true) || left.length <= 42) {
                        artist = left
                        title = right
                    }
                }
            }
            title = FEAT_RX.replace(NOISE_RX.replace(title, "").trim(), "").trim().take(120)
            artist = FEAT_RX.replace(artist, "").trim().take(80)
            return title to artist
        }

        fun parseLrc(lrcText: String): List<LyricLine> {
            val out = mutableListOf<LyricLine>()
            for (raw in lrcText.replace("\r\n", "\n").split('\n')) {
                val line = raw.trim()
                if (line.isEmpty()) continue
                val matches = LRC_RX.findAll(line).toList()
                if (matches.isEmpty()) continue
                val body = LRC_RX.replace(line, "").trim().ifEmpty { "♪" }
                for (m in matches) {
                    val mins = m.groupValues[1].toIntOrNull() ?: 0
                    val secs = m.groupValues[2].toIntOrNull() ?: 0
                    val fracStr = m.groupValues.getOrNull(3).orEmpty()
                    val frac = fracStr.toIntOrNull() ?: 0
                    val fracSec = when (fracStr.length) {
                        1 -> frac * 0.1
                        2 -> frac * 0.01
                        else -> frac * 0.001
                    }
                    out.add(LyricLine(mins * 60.0 + secs + fracSec, body))
                }
            }
            return out.sortedBy { it.timeSeconds }
        }
    }
}
