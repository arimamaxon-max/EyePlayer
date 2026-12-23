package com.frosteye.player.data

import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.sync.withLock
import kotlinx.coroutines.withContext
import okhttp3.OkHttpClient
import okhttp3.Request
import org.json.JSONArray
import org.json.JSONObject
import java.net.URLEncoder
import java.util.concurrent.ConcurrentHashMap
import java.util.concurrent.TimeUnit

object SoundCloudService {
    const val USER_AGENT = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36"
    private const val MOBILE_USER_AGENT = "Mozilla/5.0 (iPhone; CPU iPhone OS 17_0 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/17.0 Mobile/15E148 Safari/604.1"

    private val client = OkHttpClient.Builder()
        .connectTimeout(6, TimeUnit.SECONDS)
        .readTimeout(8, TimeUnit.SECONDS)
        .callTimeout(9, TimeUnit.SECONDS)
        .followRedirects(true)
        .build()

    private val cidMutex = Mutex()
    @Volatile
    private var clientId: String = ""
    @Volatile
    private var clientIdExpiresMs: Long = 0L

    private val artworkMap = ConcurrentHashMap<String, String>()
    private val transcodeMap = ConcurrentHashMap<String, Pair<String, Boolean>>() // scId -> (url, isHls)
    private val trackAuthMap = ConcurrentHashMap<String, String>()

    fun networkChanged() {
        client.connectionPool.evictAll()
        transcodeMap.clear()
        trackAuthMap.clear()
    }

    private fun invalidateClientId() {
        clientId = ""
        clientIdExpiresMs = 0L
    }

    private fun JSONObject.optNonNullString(key: String): String {
        if (isNull(key)) return ""
        val v = optString(key, "").trim()
        return if (v.equals("null", ignoreCase = true)) "" else v
    }

    fun isSoundCloudId(videoId: String): Boolean = videoId.startsWith("sc:", ignoreCase = true)

    fun looksLikeSoundCloudUrl(text: String): Boolean {
        val s = text.trim().lowercase()
        return s.contains("soundcloud.com/") || s.contains("on.soundcloud.com/")
    }

    fun getArtworkUrl(videoId: String): String = artworkMap[videoId].orEmpty()

    private suspend fun ensureClientId(): String {
        val now = System.currentTimeMillis()
        if (clientId.isNotEmpty() && now < clientIdExpiresMs) return clientId
        return cidMutex.withLock {
            if (clientId.isNotEmpty() && System.currentTimeMillis() < clientIdExpiresMs) return@withLock clientId
            // 1. Fast primary path: m.soundcloud.com embeds runtimeConfig.clientId directly in HTML
            try {
                val mobReq = Request.Builder()
                    .url("https://m.soundcloud.com/")
                    .header("User-Agent", MOBILE_USER_AGENT)
                    .build()
                val mobHtml = client.newCall(mobReq).execute().use { if (it.isSuccessful) it.body?.string().orEmpty() else "" }
                if (mobHtml.isNotEmpty()) {
                    val m1 = Regex(""""clientId"\s*:\s*"([A-Za-z0-9]{24,40})"""").find(mobHtml)
                        ?: Regex("""client_id"?\s*[:=]\s*"([A-Za-z0-9]{24,40})"""").find(mobHtml)
                    if (m1 != null) {
                        clientId = m1.groupValues[1]
                        clientIdExpiresMs = System.currentTimeMillis() + 10 * 3600_000L
                        return@withLock clientId
                    }
                }
            } catch (_: Exception) {
            }
            // 2. Fallback: scrape desktop soundcloud.com JS bundles
            try {
                val homeReq = Request.Builder().url("https://soundcloud.com/").header("User-Agent", USER_AGENT).build()
                val html = client.newCall(homeReq).execute().use { if (it.isSuccessful) it.body?.string().orEmpty() else "" }
                val scripts = Regex("""https://a-v2\.sndcdn\.com/assets/[^"]+\.js""").findAll(html).map { it.value }.distinct().toList()
                val cidRegex = Regex("""client_id\s*:\s*"([A-Za-z0-9]{24,40})"""")
                val deadlineMs = System.currentTimeMillis() + 5500L
                var checked = 0
                for (i in scripts.indices.reversed()) {
                    if (System.currentTimeMillis() >= deadlineMs || checked >= 5) break
                    checked++
                    try {
                        val jsReq = Request.Builder().url(scripts[i]).header("User-Agent", USER_AGENT).build()
                        val js = client.newCall(jsReq).execute().use { if (it.isSuccessful) it.body?.string().orEmpty() else "" }
                        val m = cidRegex.find(js)
                        if (m != null) {
                            clientId = m.groupValues[1]
                            clientIdExpiresMs = System.currentTimeMillis() + 10 * 3600_000L
                            break
                        }
                    } catch (_: Exception) {
                    }
                }
            } catch (_: Exception) {
            }
            clientId
        }
    }

    suspend fun search(query: String): List<TrackItem> = withContext(Dispatchers.IO) {
        val clean = query.trim()
        if (clean.isEmpty()) return@withContext emptyList()

        for (attempt in 0 until 2) {
            val cid = ensureClientId()
            if (cid.isEmpty()) break
            val url = "https://api-v2.soundcloud.com/search/tracks?q=${URLEncoder.encode(clean, "UTF-8")}&client_id=$cid&limit=25"
            val req = Request.Builder().url(url).header("User-Agent", USER_AGENT).build()
            var retry = false
            val json = try {
                client.newCall(req).execute().use { resp ->
                    if ((resp.code == 401 || resp.code == 403) && attempt == 0) {
                        invalidateClientId()
                        retry = true
                        ""
                    } else if (resp.isSuccessful) resp.body?.string().orEmpty() else ""
                }
            } catch (_: Exception) {
                ""
            }
            if (retry) continue
            if (json.isNotEmpty()) {
                val col = JSONObject(json).optJSONArray("collection") ?: return@withContext emptyList()
                val out = mutableListOf<TrackItem>()
                for (i in 0 until col.length()) {
                    parseTrack(col.optJSONObject(i))?.let { out.add(it) }
                }
                return@withContext out
            }
            break
        }

        // Fallback search via m.soundcloud.com __NEXT_DATA__ (works without client_id)
        try {
            val mobUrl = "https://m.soundcloud.com/search/sounds?q=${URLEncoder.encode(clean, "UTF-8")}"
            val mobReq = Request.Builder().url(mobUrl).header("User-Agent", MOBILE_USER_AGENT).build()
            val html = client.newCall(mobReq).execute().use { if (it.isSuccessful) it.body?.string().orEmpty() else "" }
            parseMobileSearchHtml(html)
        } catch (_: Exception) {
            emptyList()
        }
    }

    private fun parseMobileSearchHtml(html: String): List<TrackItem> {
        if (html.isEmpty()) return emptyList()
        val m = Regex("""<script[^>]*id="__NEXT_DATA__"[^>]*>([\s\S]*?)</script>""", RegexOption.IGNORE_CASE).find(html)
            ?: return emptyList()
        val root = try { JSONObject(m.groupValues[1]) } catch (_: Exception) { return emptyList() }
        val runtimeCid = root.optJSONObject("runtimeConfig")?.optNonNullString("clientId").orEmpty()
        if (runtimeCid.length >= 24) {
            clientId = runtimeCid
            clientIdExpiresMs = System.currentTimeMillis() + 10 * 3600_000L
        }
        val entities = root.optJSONObject("props")
            ?.optJSONObject("pageProps")
            ?.optJSONObject("initialStoreState")
            ?.optJSONObject("entities") ?: return emptyList()
        val tracksObj = entities.optJSONObject("tracks") ?: return emptyList()
        val usersObj = entities.optJSONObject("users")
        val out = mutableListOf<TrackItem>()
        val keys = tracksObj.keys()
        while (keys.hasNext()) {
            val k = keys.next()
            val td = tracksObj.optJSONObject(k)?.optJSONObject("data") ?: continue
            val userRaw = td.opt("user")
            if (userRaw is String && usersObj != null) {
                val ud = usersObj.optJSONObject(userRaw)?.optJSONObject("data")
                if (ud != null) td.put("user", ud)
            }
            parseTrack(td)?.let { out.add(it) }
        }
        return out
    }

    suspend fun related(scVideoId: String): List<TrackItem> = withContext(Dispatchers.IO) {
        if (!isSoundCloudId(scVideoId)) return@withContext emptyList()
        val numId = scVideoId.removePrefix("sc:").trim()
        if (numId.isEmpty()) return@withContext emptyList()

        for (attempt in 0 until 2) {
            val cid = ensureClientId()
            if (cid.isEmpty()) return@withContext emptyList()
            val url = "https://api-v2.soundcloud.com/tracks/${URLEncoder.encode(numId, "UTF-8")}/related?client_id=$cid&limit=25"
            val req = Request.Builder().url(url).header("User-Agent", USER_AGENT).build()
            var retry = false
            val json = try {
                client.newCall(req).execute().use { resp ->
                    if ((resp.code == 401 || resp.code == 403) && attempt == 0) {
                        invalidateClientId()
                        retry = true
                        ""
                    } else if (resp.isSuccessful) resp.body?.string().orEmpty() else ""
                }
            } catch (_: Exception) {
                ""
            }
            if (retry) continue
            if (json.isEmpty()) return@withContext emptyList()
            val col = JSONObject(json).optJSONArray("collection") ?: return@withContext emptyList()
            val out = mutableListOf<TrackItem>()
            for (i in 0 until col.length()) {
                parseTrack(col.optJSONObject(i))?.let { out.add(it) }
            }
            return@withContext out
        }
        emptyList()
    }

    suspend fun resolveUrl(scUrl: String): List<TrackItem> = withContext(Dispatchers.IO) {
        val clean = scUrl.trim()
        if (clean.isEmpty()) return@withContext emptyList()

        for (attempt in 0 until 2) {
            val cid = ensureClientId()
            if (cid.isEmpty()) return@withContext emptyList()
            val url = "https://api-v2.soundcloud.com/resolve?url=${URLEncoder.encode(clean, "UTF-8")}&client_id=$cid"
            val req = Request.Builder().url(url).header("User-Agent", USER_AGENT).build()
            var retry = false
            val json = try {
                client.newCall(req).execute().use { resp ->
                    if ((resp.code == 401 || resp.code == 403) && attempt == 0) {
                        invalidateClientId()
                        retry = true
                        ""
                    } else if (resp.isSuccessful) resp.body?.string().orEmpty() else ""
                }
            } catch (_: Exception) {
                ""
            }
            if (retry) continue
            if (json.isEmpty()) return@withContext emptyList()
            val root = JSONObject(json)
            if (root.optString("kind").equals("playlist", ignoreCase = true)) {
                val arr = root.optJSONArray("tracks") ?: JSONArray()
                val out = mutableListOf<TrackItem>()
                for (i in 0 until arr.length()) {
                    val obj = arr.optJSONObject(i)
                    var parsed = parseTrack(obj)
                    if (parsed == null && obj != null) {
                        val tid = obj.optLong("id", 0L)
                        if (tid > 0L) {
                            try {
                                val detailReq = Request.Builder()
                                    .url("https://api-v2.soundcloud.com/tracks/$tid?client_id=$cid")
                                    .header("User-Agent", USER_AGENT)
                                    .build()
                                val detailJson = client.newCall(detailReq).execute().use {
                                    if (it.isSuccessful) it.body?.string().orEmpty() else ""
                                }
                                if (detailJson.isNotEmpty()) parsed = parseTrack(JSONObject(detailJson))
                            } catch (_: Exception) {
                            }
                        }
                    }
                    parsed?.let { out.add(it) }
                }
                return@withContext out
            } else {
                return@withContext listOfNotNull(parseTrack(root))
            }
        }
        emptyList()
    }

    suspend fun resolveAudioUrl(scVideoId: String): ResolvedAudio = withContext(Dispatchers.IO) {
        val numId = scVideoId.removePrefix("sc:").trim()
        if (numId.isEmpty()) throw IllegalStateException("Некорректный ID SoundCloud")

        for (attempt in 0 until 2) {
            val cid = ensureClientId()
            if (cid.isEmpty()) throw IllegalStateException("SoundCloud client_id недоступен")

            var entry = transcodeMap[scVideoId]
            if (entry == null) {
                val metaReq = Request.Builder()
                    .url("https://api-v2.soundcloud.com/tracks/$numId?client_id=$cid")
                    .header("User-Agent", USER_AGENT)
                    .build()
                var metaRetry = false
                val metaJson = client.newCall(metaReq).execute().use { resp ->
                    if ((resp.code == 401 || resp.code == 403) && attempt == 0) {
                        invalidateClientId()
                        metaRetry = true
                        ""
                    } else if (resp.isSuccessful) resp.body?.string().orEmpty() else ""
                }
                if (metaRetry) continue
                if (metaJson.isNotEmpty()) {
                    parseTrack(JSONObject(metaJson))
                    entry = transcodeMap[scVideoId]
                }
            }
            val (transcodeUrl, isHls) = entry ?: throw IllegalStateException("SoundCloud не отдал поток для трека")
            val sep = if (transcodeUrl.contains("?")) "&" else "?"
            val authPart = trackAuthMap[scVideoId]?.takeIf { it.isNotEmpty() }
                ?.let { "&track_authorization=${URLEncoder.encode(it, "UTF-8")}" }
                .orEmpty()
            val resReq = Request.Builder()
                .url("$transcodeUrl${sep}client_id=$cid$authPart")
                .header("User-Agent", USER_AGENT)
                .build()
            var resRetry = false
            val resJson = client.newCall(resReq).execute().use { resp ->
                if ((resp.code == 401 || resp.code == 403) && attempt == 0) {
                    invalidateClientId()
                    resRetry = true
                    ""
                } else if (resp.isSuccessful) resp.body?.string().orEmpty() else ""
            }
            if (resRetry) continue
            val streamUrl = if (resJson.isNotEmpty()) JSONObject(resJson).optNonNullString("url") else ""
            if (streamUrl.isEmpty()) throw IllegalStateException("Пустая ссылка потока SoundCloud")
            return@withContext ResolvedAudio(streamUrl, USER_AGENT, isHls = isHls)
        }
        throw IllegalStateException("Не удалось авторизоваться в SoundCloud")
    }

    private fun parseTrack(obj: JSONObject?): TrackItem? {
        if (obj == null) return null
        val id = obj.optLong("id", 0L)
        val title = obj.optNonNullString("title")
        if (id <= 0L || title.isEmpty()) return null

        val scId = "sc:$id"
        val author = obj.optJSONObject("user")?.optNonNullString("username").orEmpty().ifEmpty { "SoundCloud" }
        val durSec = (obj.optLong("duration", 0L) / 1000L).toInt().coerceAtLeast(0)
        val art = obj.optNonNullString("artwork_url")
        if (art.startsWith("https://")) {
            artworkMap[scId] = art.replace("-large.", "-t500x500.")
        }
        val trackAuth = obj.optNonNullString("track_authorization")
        if (trackAuth.isNotEmpty()) {
            trackAuthMap[scId] = trackAuth
        }

        val transcodings = obj.optJSONObject("media")?.optJSONArray("transcodings") ?: return null
        var progUrl = ""
        var hlsUrl = ""
        for (i in 0 until transcodings.length()) {
            val tr = transcodings.optJSONObject(i) ?: continue
            val u = tr.optNonNullString("url")
            if (u.isEmpty()) continue
            val proto = tr.optJSONObject("format")?.optNonNullString("protocol").orEmpty()
            if (proto.equals("progressive", ignoreCase = true) && progUrl.isEmpty()) progUrl = u
            else if (proto.equals("hls", ignoreCase = true) && hlsUrl.isEmpty()) hlsUrl = u
        }
        val chosen = when {
            progUrl.isNotEmpty() -> progUrl to false
            hlsUrl.isNotEmpty() -> hlsUrl to true
            else -> return null
        }
        transcodeMap[scId] = chosen

        return TrackItem(
            videoId = scId,
            title = title,
            author = author,
            sourceUrl = obj.optNonNullString("permalink_url"),
            thumbnailUrl = getArtworkUrl(scId),
            durationText = YouTubeService.formatSeconds(durSec),
            durationSeconds = durSec
        )
    }
}
