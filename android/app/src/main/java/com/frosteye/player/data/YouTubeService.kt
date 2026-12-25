package com.frosteye.player.data

import android.content.Context
import android.net.Uri
import android.os.Environment
import android.provider.OpenableColumns
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.ensureActive
import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.sync.withLock
import kotlinx.coroutines.withContext
import okhttp3.MediaType.Companion.toMediaType
import okhttp3.OkHttpClient
import okhttp3.Protocol
import okhttp3.Request
import okhttp3.RequestBody.Companion.toRequestBody
import org.json.JSONArray
import org.json.JSONObject
import java.io.File
import java.io.FileOutputStream
import java.io.IOException
import java.net.URLDecoder
import java.net.URLEncoder
import java.util.concurrent.ConcurrentHashMap
import java.util.concurrent.TimeUnit

data class ResolvedAudio(
    val url: String,
    val userAgent: String,
    val isHls: Boolean = false,
    val useChunkedRange: Boolean = false
)

class YouTubeService(private val auth: YouTubeAuth) {

    private data class CachedAudioUrl(val audio: ResolvedAudio, val expiresAtMs: Long)

    private val client = sharedStreamClient

    private val http1Client = OkHttpClient.Builder()
        .connectionPool(okhttp3.ConnectionPool(4, 5, TimeUnit.MINUTES))
        .protocols(listOf(Protocol.HTTP_1_1))
        .connectTimeout(3500, TimeUnit.MILLISECONDS)
        .readTimeout(6, TimeUnit.SECONDS)
        .callTimeout(7, TimeUnit.SECONDS)
        .followRedirects(true)
        .build()

    private val playerClient = client.newBuilder()
        .connectTimeout(3500, TimeUnit.MILLISECONDS)
        .readTimeout(4500, TimeUnit.MILLISECONDS)
        .callTimeout(5000, TimeUnit.MILLISECONDS)
        .build()

    private val probeClient = client.newBuilder()
        .connectTimeout(2500, TimeUnit.MILLISECONDS)
        .readTimeout(2500, TimeUnit.MILLISECONDS)
        .callTimeout(3000, TimeUnit.MILLISECONDS)
        .build()

    private val prefetchInFlight = ConcurrentHashMap<String, Boolean>()
    private val visitorMutex = Mutex()
    private var visitorData: String = ""
    private var visitorExpiresMs: Long = 0L

    private val audioCache = ConcurrentHashMap<String, CachedAudioUrl>()

    @Volatile
    var lastResolveError: String = ""
        private set

    fun getStarterMixes(): List<MixCard> = listOf(
        MixCard("starter_lofi", "Зимний Lo-Fi / Уют", "Тёплый фоновый бит для отдыха", "", "lofi hip hop winter chill beats mix", "starter"),
        MixCard("starter_phonk", "Фонк для каток", "Плотный бас и драйв в катку", "", "phonk gaming drift mix", "starter"),
        MixCard("starter_synth", "Ночной Synthwave", "Неон, ретро и концентрация", "", "dark synthwave retrowave gaming mix", "starter"),
        MixCard("starter_rock", "Драйв Rock / Metal", "Энергичный рок и метал микс", "", "alternative rock metal gaming mix", "starter"),
        MixCard("starter_ambient", "Dark Ambient / Focus", "Глубокий атмосферный эмбиент", "", "dark ambient atmospheric winter focus mix", "starter"),
        MixCard("starter_newyear", "Новогодний Вайб", "Зимние треки и уютный вечер", "", "new year winter cozy music playlist", "starter")
    )

    suspend fun search(query: String): SearchResultBundle = withContext(Dispatchers.IO) {
        val clean = query.trim()
        if (clean.isEmpty()) return@withContext SearchResultBundle()
        val body = JSONObject().put("query", clean)
        val root = postInnertube("search", body) ?: return@withContext SearchResultBundle()

        val seenVideos = HashSet<String>()
        val tracks = mutableListOf<TrackItem>()
        val videoNodes = mutableListOf<JSONObject>()
        findObjectsWithKey(root, "videoRenderer", videoNodes)
        for (node in videoNodes) {
            if (tracks.size >= 25) break
            val item = parseVideoRenderer(node) ?: continue
            if (item.videoId.isNotEmpty() && seenVideos.add(item.videoId)) {
                tracks.add(item)
            }
        }

        val seenMixes = HashSet<String>()
        val mixes = mutableListOf<MixCard>()
        extractMixesAndPlaylists(root, mixes, seenMixes, "search", true)
        SearchResultBundle(tracks, mixes)
    }

    suspend fun getMix(seedVideoId: String, playlistId: String): List<TrackItem> = withContext(Dispatchers.IO) {
        val seed = seedVideoId.trim()
        val pid = playlistId.trim()
        if (seed.isEmpty() && pid.isEmpty()) return@withContext emptyList()

        val targetPlaylist = pid.ifEmpty { "RD$seed" }
        val body = JSONObject().apply {
            if (seed.isNotEmpty()) put("videoId", seed)
            put("playlistId", targetPlaylist)
            put("isAudioOnly", true)
        }
        var root = postInnertube("next", body)
        var tracks = if (root != null) parsePlaylistPanelTracks(root, targetPlaylist) else emptyList()

        if (tracks.isEmpty() && seed.isNotEmpty()) {
            val fallback = "RD$seed"
            if (fallback != targetPlaylist) {
                val fbBody = JSONObject().apply {
                    put("videoId", seed)
                    put("playlistId", fallback)
                    put("isAudioOnly", true)
                }
                root = postInnertube("next", fbBody)
                if (root != null) {
                    tracks = parsePlaylistPanelTracks(root, fallback)
                }
            }
        }
        tracks
    }

    suspend fun getHomeMixes(): List<MixCard> = withContext(Dispatchers.IO) {
        if (!auth.isAuthenticated) return@withContext emptyList()
        val mixes = mutableListOf<MixCard>()
        val seen = HashSet<String>().apply { add("RDMM") }
        try {
            val root = postInnertube("browse", JSONObject().put("browseId", "FEwhat_to_watch"))
            if (auth.isSessionExpired) return@withContext emptyList()
            if (root != null) {
                extractMixesAndPlaylists(root, mixes, seen, "home_mix", true)
            }
        } catch (_: Exception) {
        }
        if (auth.isSessionExpired) return@withContext emptyList()
        mixes.add(0, MixCard("RDMM", "Мой джем (My Mix)", "Персональный бесконечный микс YouTube", "RDMM", "", "my_mix"))
        mixes
    }

    suspend fun getUserPlaylists(): List<MixCard> = withContext(Dispatchers.IO) {
        if (!auth.isAuthenticated) return@withContext emptyList()
        val pls = mutableListOf<MixCard>()
        val seen = HashSet<String>().apply { add("LL") }
        pls.add(MixCard("LL", "Понравившиеся видео", "Твои лайки на YouTube", "LL", "", "playlist"))
        for (browseId in listOf("FEplaylist_aggregation", "FElibrary")) {
            try {
                val root = postInnertube("browse", JSONObject().put("browseId", browseId))
                if (root != null) {
                    extractMixesAndPlaylists(root, pls, seen, "playlist", false)
                }
            } catch (_: Exception) {
            }
        }
        pls
    }

    suspend fun findOrCreateFavoritesPlaylist(): String = withContext(Dispatchers.IO) {
        if (!auth.isAuthenticated || auth.isSessionExpired) return@withContext ""
        try {
            val pls = getUserPlaylists()
            for (p in pls) {
                val t = p.title.trim()
                if (t.equals("EyePlayer Favorites", ignoreCase = true) || t.equals("Eye Favorites", ignoreCase = true)) {
                    if (p.playlistId.isNotEmpty()) return@withContext p.playlistId
                }
            }
            val body = JSONObject()
                .put("title", "EyePlayer Favorites")
                .put("description", "Synced favorites between EyePlayer PC and Android")
                .put("privacyStatus", "PRIVATE")
            val root = postInnertube("playlist/create", body)
            val pid = root?.optString("playlistId", "").orEmpty().trim()
            if (pid.isNotEmpty() && !pid.equals("null", ignoreCase = true)) pid else ""
        } catch (_: Exception) {
            ""
        }
    }

    suspend fun addVideoToPlaylist(playlistId: String, videoId: String): Boolean = withContext(Dispatchers.IO) {
        if (!auth.isAuthenticated || playlistId.isBlank() || videoId.isBlank()) return@withContext false
        try {
            val action = JSONObject()
                .put("action", "ACTION_ADD_VIDEO")
                .put("addedVideoId", videoId.trim())
            val body = JSONObject()
                .put("playlistId", playlistId.trim())
                .put("actions", JSONArray().put(action))
            val root = postInnertube("browse/edit_playlist", body)
            root != null && !auth.isSessionExpired
        } catch (_: Exception) {
            false
        }
    }

    suspend fun removeVideoFromPlaylist(playlistId: String, videoId: String): Boolean = withContext(Dispatchers.IO) {
        if (!auth.isAuthenticated || playlistId.isBlank() || videoId.isBlank()) return@withContext false
        try {
            val action = JSONObject()
                .put("action", "ACTION_REMOVE_VIDEO_BY_VIDEO_ID")
                .put("removedVideoId", videoId.trim())
            val body = JSONObject()
                .put("playlistId", playlistId.trim())
                .put("actions", JSONArray().put(action))
            val root = postInnertube("browse/edit_playlist", body)
            root != null && !auth.isSessionExpired
        } catch (_: Exception) {
            false
        }
    }

    suspend fun setVideoLike(videoId: String, like: Boolean): Boolean = withContext(Dispatchers.IO) {
        if (!auth.isAuthenticated || videoId.isBlank()) return@withContext false
        try {
            val body = JSONObject().put("target", JSONObject().put("videoId", videoId.trim()))
            val root = postInnertube(if (like) "like/like" else "like/removelike", body)
            root != null && !auth.isSessionExpired
        } catch (_: Exception) {
            false
        }
    }

    suspend fun getPlaylistTracks(playlistId: String): List<TrackItem> = withContext(Dispatchers.IO) {
        val pid = playlistId.trim()
        if (pid.isEmpty()) return@withContext emptyList()
        if (pid.startsWith("RD", ignoreCase = true)) {
            val mixTracks = getMix("", pid)
            if (mixTracks.isNotEmpty()) return@withContext mixTracks
        }
        val tracks = mutableListOf<TrackItem>()
        try {
            val browseId = if (pid.startsWith("VL", ignoreCase = true)) pid else "VL$pid"
            val seen = HashSet<String>()
            val usedTokens = HashSet<String>()
            var current = postInnertube("browse", JSONObject().put("browseId", browseId))
            var page = 0
            while (current != null && page < 8) {
                val before = tracks.size
                val nodes = mutableListOf<JSONObject>()
                findObjectsWithKey(current, "playlistVideoRenderer", nodes)
                for (n in nodes) {
                    val t = parsePlaylistVideoRenderer(n, pid) ?: continue
                    if (t.videoId.isNotEmpty() && seen.add(t.videoId)) tracks.add(t)
                }
                if (tracks.isEmpty() && page == 0) {
                    tracks.addAll(parsePlaylistPanelTracks(current, pid))
                    tracks.forEach { if (it.videoId.isNotEmpty()) seen.add(it.videoId) }
                }
                if (page > 0 && tracks.size == before) break
                val nextToken = extractContinuationToken(current)
                if (nextToken.isEmpty() || !usedTokens.add(nextToken)) break
                current = postInnertube("browse", JSONObject().put("continuation", nextToken))
                page++
            }
        } catch (_: Exception) {
        }
        tracks
    }

    private fun extractContinuationToken(root: JSONObject): String {
        val contNodes = mutableListOf<JSONObject>()
        findObjectsWithKey(root, "continuationItemRenderer", contNodes)
        for (i in contNodes.indices.reversed()) {
            val tok = contNodes[i]
                .optJSONObject("continuationEndpoint")
                ?.optJSONObject("continuationCommand")
                ?.optString("token", "")
                .orEmpty()
                .trim()
            if (tok.isNotEmpty()) return tok
        }
        return ""
    }

    suspend fun resolveUrl(inputUrl: String): UrlResolveResult = withContext(Dispatchers.IO) {
        val raw = inputUrl.trim()
        if (raw.isEmpty()) return@withContext UrlResolveResult()
        if (SoundCloudService.looksLikeSoundCloudUrl(raw)) {
            val scTracks = SoundCloudService.resolveUrl(raw)
            val label = if (scTracks.isNotEmpty()) "SoundCloud (${scTracks.size} треков)" else "Ссылка SoundCloud не распознана"
            return@withContext UrlResolveResult(label, scTracks, "", false, 0)
        }

        var videoId = extractQueryParam(raw, "v")
        val listId = extractQueryParam(raw, "list")
        if (videoId.isEmpty()) {
            Regex("""youtu\.be/([A-Za-z0-9_-]{11})""", RegexOption.IGNORE_CASE).find(raw)?.let {
                videoId = it.groupValues[1]
            } ?: Regex("""youtube\.com/(?:shorts|live)/([A-Za-z0-9_-]{11})""", RegexOption.IGNORE_CASE).find(raw)?.let {
                videoId = it.groupValues[1]
            }
        }

        if (listId.isNotEmpty()) {
            val isMix = listId.startsWith("RD", ignoreCase = true)
            val tracks = if (isMix) getMix(videoId, listId) else getPlaylistTracks(listId)
            if (tracks.isNotEmpty()) {
                val startIdx = tracks.indexOfFirst { it.videoId == videoId }.coerceAtLeast(0)
                val label = if (isMix) "Джем загружен (${tracks.size} треков)" else "Плейлист загружен (${tracks.size} треков)"
                return@withContext UrlResolveResult(label, tracks, listId, isMix, startIdx)
            }
        }

        if (videoId.isNotEmpty()) {
            val mixId = "RD$videoId"
            val mixTracks = getMix(videoId, mixId)
            if (mixTracks.isNotEmpty()) {
                val startIdx = mixTracks.indexOfFirst { it.videoId == videoId }.coerceAtLeast(0)
                return@withContext UrlResolveResult("Трек + Джем (${mixTracks.size} треков)", mixTracks, mixId, true, startIdx)
            }
        }

        UrlResolveResult("Не удалось распознать ссылку YouTube.")
    }

    fun tryGetCachedAudioUrl(videoId: String): ResolvedAudio? {
        val id = videoId.trim()
        if (id.isEmpty()) return null
        val now = System.currentTimeMillis()
        if (audioCache.size > 120) {
            audioCache.entries.removeIf { it.value.expiresAtMs <= now }
            if (audioCache.size > 120) audioCache.clear()
        }
        val cached = audioCache[id] ?: return null
        if (cached.expiresAtMs > now && cached.audio.url.isNotEmpty()) {
            return cached.audio
        }
        audioCache.remove(id)
        return null
    }

    private val generation = java.util.concurrent.atomic.AtomicLong()
    fun networkChanged() {
        generation.incrementAndGet()
        SoundCloudService.networkChanged()
        audioCache.clear()
        client.connectionPool.evictAll()
        http1Client.connectionPool.evictAll()
    }

    fun invalidateAudioUrl(videoId: String) {
        val id = videoId.trim()
        if (id.isNotEmpty()) audioCache.remove(id)
    }

    suspend fun resolveAudioUrl(
        videoId: String,
        allowHls: Boolean = true,
        preferHls: Boolean = false,
        skipCache: Boolean = false
    ): ResolvedAudio = withContext(Dispatchers.IO) {
        val id = videoId.trim()
        if (id.isEmpty()) throw IllegalArgumentException("Пустой videoId")
        val version = generation.get()
        val resolverContext = coroutineContext
        val cached = if (skipCache) null else tryGetCachedAudioUrl(id)
        if (cached != null && (!preferHls || cached.isHls) && (allowHls || !cached.isHls)) {
            return@withContext cached
        }
        if (SoundCloudService.isSoundCloudId(id)) {
            val scAudio = SoundCloudService.resolveAudioUrl(id)
            resolverContext.ensureActive()
            if (!skipCache && version == generation.get()) audioCache[id] = CachedAudioUrl(scAudio, System.currentTimeMillis() + 15 * 60_000L)
            return@withContext scAudio
        }

        var vd = ensureVisitorData()
        val deadline = System.nanoTime() + TimeUnit.SECONDS.toNanos(16)
        val attemptsLog = mutableListOf<String>()

        fun attempt(
            tag: String,
            endpointUrl: String,
            clientName: String,
            clientVersion: String,
            deviceMake: String,
            deviceModel: String,
            osName: String,
            osVersion: String,
            androidSdk: Int,
            headerId: String,
            ua: String,
            sendVisitor: Boolean,
            hl: String,
            gl: String,
            useAuth: Boolean,
            useChunkedRange: Boolean,
            thirdPartyEmbed: Boolean = false
        ): ResolvedAudio? {
            resolverContext.ensureActive()
            if (System.nanoTime() >= deadline) return null
            return resolveWithClient(
                tag = tag,
                endpointUrl = endpointUrl,
                videoId = id,
                vd = vd,
                sendVisitor = sendVisitor,
                clientName = clientName,
                clientVersion = clientVersion,
                deviceMake = deviceMake,
                deviceModel = deviceModel,
                osName = osName,
                osVersion = osVersion,
                androidSdkVersion = androidSdk,
                headerClientId = headerId,
                userAgent = ua,
                hl = hl,
                gl = gl,
                useAuth = useAuth,
                useChunkedRange = useChunkedRange,
                thirdPartyEmbed = thirdPartyEmbed,
                allowHls = allowHls,
                preferHls = preferHls,
                attemptsLog = attemptsLog
            )
        }

        // CRITICAL (verified live 2026-12-25 on nbc0-oDLCy8):
        // YouTube throttles open-ended / NO-Range requests to ~30 KB/s (15-17s for 512KB -> stalls & skips to SC!),
        // while 512 KB bounded Range chunks hit 1,620-1,869 KB/s (274ms = 62x FASTER!).
        // With OkHttpStreamDataSource's shared warm HTTP/2+TLS pool, 512KB chunks have ZERO handshake overhead!
        var resolved =
            attempt("www:VIS", WWW_PLAYER_URL, "VISIONOS", "0.1", "Apple", "RealityDevice14,1", "visionOS", "1.3.21O771", 0, "101", VISIONOS_UA, true, "en", "US", false, useChunkedRange = true)

        if (resolved == null) {
            // Refresh visitorData once and retry VISIONOS immediately (recovers HTTP 400 / stale token / TCP reset)
            val freshVd = ensureVisitorData(forceRefresh = true)
            if (freshVd.isNotEmpty()) vd = freshVd
            resolved = attempt("www:VIS_RETRY", WWW_PLAYER_URL, "VISIONOS", "0.1", "Apple", "RealityDevice14,1", "visionOS", "1.3.21O771", 0, "101", VISIONOS_UA, true, "en", "US", false, useChunkedRange = true)
                ?: attempt("www:VIS_RU", WWW_PLAYER_URL, "VISIONOS", "0.1", "Apple", "RealityDevice14,1", "visionOS", "1.3.21O771", 0, "101", VISIONOS_UA, true, "ru", "RU", false, useChunkedRange = true)
                ?: attempt("www:IOS", WWW_PLAYER_URL, "IOS", "20.11.6", "Apple", "iPhone16,2", "iOS", "18.3.2.22D82", 0, "5", IOS_UA, true, "en", "US", false, useChunkedRange = true)
                ?: attempt("www:VR156", WWW_PLAYER_URL, "ANDROID_VR", "1.56.21", "Oculus", "Quest 3", "Android", "12", 32, "28", VR_156_UA, true, "en", "US", false, useChunkedRange = true)
                ?: attempt("www:AND", WWW_PLAYER_URL, "ANDROID", "20.10.38", "", "", "Android", "11", 30, "3", ANDROID_UA, true, "en", "US", false, useChunkedRange = true)
        }

        if (resolved == null && auth.isAuthenticated) {
            resolved = attempt("auth:VIS", WWW_PLAYER_URL, "VISIONOS", "0.1", "Apple", "RealityDevice14,1", "visionOS", "1.3.21O771", 0, "101", VISIONOS_UA, true, "ru", "RU", true, useChunkedRange = true)
                ?: attempt("auth:IOS", WWW_PLAYER_URL, "IOS", "20.11.6", "Apple", "iPhone16,2", "iOS", "18.3.2.22D82", 0, "5", IOS_UA, true, "ru", "RU", true, useChunkedRange = true)
                ?: attempt("auth:VR156", WWW_PLAYER_URL, "ANDROID_VR", "1.56.21", "Oculus", "Quest 3", "Android", "12", 32, "28", VR_156_UA, true, "ru", "RU", true, useChunkedRange = true)
        }

        if (resolved == null || resolved.url.isEmpty()) {
            val fullLog = attemptsLog.distinct().joinToString(" | ").trim()
            lastResolveError = fullLog
            val detail = attemptsLog.distinct().takeLast(3).joinToString(" | ").trim()
            throw IllegalStateException(if (detail.isNotEmpty()) detail else "YouTube не отдал аудиопоток")
        }

        lastResolveError = ""
        resolverContext.ensureActive()
        if (!skipCache && version == generation.get()) audioCache[id] = CachedAudioUrl(resolved, System.currentTimeMillis() + 45 * 60_000L)
        resolved
    }

    suspend fun prewarmVisitorData() {
        try {
            withContext(Dispatchers.IO) { ensureVisitorData(forceRefresh = false) }
        } catch (_: Exception) {
        }
    }

    suspend fun prefetchAudioUrl(videoId: String) {
        val id = videoId.trim()
        if (id.isEmpty() || tryGetCachedAudioUrl(id) != null) return
        if (prefetchInFlight.putIfAbsent(id, true) != null) return
        try {
            resolveAudioUrl(id, allowHls = false, preferHls = false, skipCache = false)
        } catch (_: Exception) {
        } finally {
            prefetchInFlight.remove(id)
        }
    }

    suspend fun downloadTrackOffline(context: Context, track: TrackItem): String = withContext(Dispatchers.IO) {
        val id = track.videoId.trim()
        if (id.isEmpty()) throw IllegalArgumentException("Нет videoId для скачивания")

        val dir = getDownloadsFolder(context)
        dir.listFiles()?.firstOrNull { it.isFile && it.name.contains("[$id]") && isSupportedAudioFile(it.name) }?.let {
            return@withContext it.absolutePath
        }

        val resolved = resolveAudioUrl(id, allowHls = false, preferHls = false)
        val rawName = if (track.author.isBlank()) track.title else "${track.author} - ${track.title}"
        val baseName = sanitizeFileName(rawName)
        if (resolved.isHls) throw IllegalStateException("Доступен только поток HLS, файл не сохранён")
        val ext = if (track.source == "sc") "mp3" else if (resolved.url.contains("mime=audio%2Fwebm") || resolved.url.contains("mime=audio/webm")) "webm" else "m4a"
        val finalFile = File(dir, "$baseName [$id].$ext")
        val tmpFile = File(dir, "$baseName [$id].part")

        val req = Request.Builder()
            .url(resolved.url)
            .header("User-Agent", resolved.userAgent)
            .build()

        client.newCall(req).execute().use { resp ->
            if (!resp.isSuccessful) throw IllegalStateException("HTTP ${resp.code}")
            val body = resp.body ?: throw IllegalStateException("Пустой ответ потока")
            body.byteStream().use { input ->
                FileOutputStream(tmpFile).use { output ->
                    val buf = ByteArray(16 * 1024)
                    while (true) {
                        val read = input.read(buf)
                        if (read <= 0) break
                        output.write(buf, 0, read)
                    }
                    output.flush()
                }
            }
        }

        if (finalFile.exists()) finalFile.delete()
        if (!tmpFile.renameTo(finalFile)) {
            tmpFile.copyTo(finalFile, overwrite = true)
            tmpFile.delete()
        }
        finalFile.absolutePath
    }

    private fun resolveWithClient(
        tag: String,
        endpointUrl: String,
        videoId: String,
        vd: String,
        sendVisitor: Boolean,
        clientName: String,
        clientVersion: String,
        deviceMake: String,
        deviceModel: String,
        osName: String,
        osVersion: String,
        androidSdkVersion: Int,
        headerClientId: String,
        userAgent: String,
        hl: String,
        gl: String,
        useAuth: Boolean,
        useChunkedRange: Boolean,
        thirdPartyEmbed: Boolean,
        allowHls: Boolean,
        preferHls: Boolean,
        attemptsLog: MutableList<String>
    ): ResolvedAudio? {
        return try {
            val clientObj = JSONObject().apply {
                put("clientName", clientName)
                put("clientVersion", clientVersion)
                if (deviceMake.isNotEmpty()) put("deviceMake", deviceMake)
                if (deviceModel.isNotEmpty()) put("deviceModel", deviceModel)
                if (osName.isNotEmpty()) put("osName", osName)
                if (osVersion.isNotEmpty()) put("osVersion", osVersion)
                if (androidSdkVersion > 0) put("androidSdkVersion", androidSdkVersion)
                if (sendVisitor && vd.isNotEmpty()) put("visitorData", vd)
                put("hl", hl)
                put("gl", gl)
            }
            val contextObj = JSONObject().apply {
                put("client", clientObj)
                if (thirdPartyEmbed) {
                    put("thirdParty", JSONObject().put("embedUrl", "https://www.youtube.com/"))
                }
            }
            val payload = JSONObject().apply {
                put("context", contextObj)
                put("videoId", videoId)
                put("contentCheckOk", true)
                put("racyCheckOk", true)
            }
            val builder = Request.Builder()
                .url(endpointUrl)
                .post(payload.toString().toRequestBody(JSON_MEDIA))
                .header("User-Agent", userAgent)
                .header("X-YouTube-Client-Name", headerClientId)
                .header("X-YouTube-Client-Version", clientVersion)
            if (sendVisitor && vd.isNotEmpty()) builder.header("X-Goog-Visitor-Id", vd)
            if (useAuth && auth.isAuthenticated) {
                auth.applyAuthHeaders(builder)
            }

            val req = builder.build()
            val resp = playerClient.newCall(req).execute()
            resp.use { r ->
                if (!r.isSuccessful) {
                    val errBody = r.body?.string().orEmpty()
                    val apiMsg = try {
                        JSONObject(errBody).optJSONObject("error")?.optString("message", "").orEmpty().trim()
                    } catch (_: Exception) {
                        ""
                    }
                    val shortMsg = apiMsg.take(60)
                    attemptsLog.add("$tag:HTTP ${r.code}${if (shortMsg.isNotEmpty()) "($shortMsg)" else ""}")
                    return null
                }
                val text = r.body?.string() ?: run {
                    attemptsLog.add("$tag:empty")
                    return null
                }
                val root = JSONObject(text)
                val playability = root.optJSONObject("playabilityStatus")
                val status = playability?.optString("status", "").orEmpty()
                if (!status.equals("OK", ignoreCase = true)) {
                    val reason = playability?.optString("reason", "").orEmpty().trim().take(48)
                    attemptsLog.add("$tag:${status.ifEmpty { "ERR" }}${if (reason.isNotEmpty()) "($reason)" else ""}")
                    return null
                }
                val streamingData = root.optJSONObject("streamingData") ?: run {
                    attemptsLog.add("$tag:no-stream")
                    return null
                }
                val hlsUrl = streamingData.optString("hlsManifestUrl", "")
                val formats = streamingData.optJSONArray("adaptiveFormats")

                var bestUrl = ""
                var bestScore = -1
                if (formats != null) {
                    for (i in 0 until formats.length()) {
                        val fmt = formats.optJSONObject(i) ?: continue
                        val mime = fmt.optString("mimeType", "")
                        if (!mime.startsWith("audio/", ignoreCase = true)) continue
                        val directUrl = fmt.optString("url", "")
                        if (directUrl.isEmpty()) continue
                        val bitrate = fmt.optInt("bitrate", 0)
                        val bonus = when {
                            // Prefer Opus/WebM for instant playback startup (no M4A moov-at-end extra Range seek!)
                            mime.contains("opus", ignoreCase = true) || mime.contains("webm", ignoreCase = true) -> 60000
                            mime.contains("mp4a", ignoreCase = true) -> 45000
                            else -> 0
                        }
                        val score = bitrate + bonus
                        if (score > bestScore) {
                            bestScore = score
                            bestUrl = directUrl
                        }
                    }
                }

                val candidate = when {
                    allowHls && preferHls && hlsUrl.isNotEmpty() -> ResolvedAudio(hlsUrl, userAgent, isHls = true, useChunkedRange = false)
                    bestUrl.isNotEmpty() -> ResolvedAudio(bestUrl, userAgent, isHls = false, useChunkedRange = useChunkedRange)
                    allowHls && hlsUrl.isNotEmpty() -> ResolvedAudio(hlsUrl, userAgent, isHls = true, useChunkedRange = false)
                    else -> {
                        attemptsLog.add("$tag:no-audio")
                        return null
                    }
                }

                if (!candidate.isHls) {
                    // For IOS/ANDROID_VR fallback, probe at byte 1MB+ (catches mid-track 403s that pass byte 0-0!).
                    // For VISIONOS, probe byte 0-0 (warms the shared OkHttp TLS/HTTP2 socket & catches dead links).
                    val isVision = tag.contains("VIS")
                    val probeCode = probeStreamUrl(candidate.url, candidate.userAgent, if (isVision) "bytes=0-0" else "bytes=1048576-1048576")
                    if (probeCode == 401 || probeCode == 403 || probeCode == 404 || probeCode == 410 || probeCode == 429) {
                        attemptsLog.add("$tag:stream-$probeCode")
                        return null
                    }
                }
                candidate
            }
        } catch (e: Exception) {
            val msg = e.message?.trim()?.take(48).orEmpty()
            attemptsLog.add("$tag:${msg.ifEmpty { e.javaClass.simpleName }}")
            null
        }
    }

    private fun probeStreamUrl(url: String, userAgent: String, rangeHeader: String = "bytes=0-0"): Int {
        return try {
            val req = Request.Builder()
                .url(url)
                .header("User-Agent", userAgent)
                .header("Accept-Encoding", "identity")
                .header("Range", rangeHeader)
                .build()
            probeClient.newCall(req).execute().use { r ->
                // Drain tiny 1-byte body so OkHttp returns the warm connection to the pool for ExoPlayer!
                try { r.body?.bytes() } catch (_: Exception) { }
                r.code
            }
        } catch (_: Exception) {
            0
        }
    }

    private suspend fun ensureVisitorData(forceRefresh: Boolean = false): String {
        val now = System.currentTimeMillis()
        if (!forceRefresh && visitorData.isNotEmpty() && now < visitorExpiresMs) return visitorData
        return visitorMutex.withLock {
            val innerNow = System.currentTimeMillis()
            if (!forceRefresh && visitorData.isNotEmpty() && innerNow < visitorExpiresMs) return@withLock visitorData
            for (http in listOf(playerClient, http1Client)) {
                try {
                    val payload = JSONObject().put(
                        "context",
                        JSONObject().put(
                            "client",
                            JSONObject().put("clientName", "WEB").put("clientVersion", CLIENT_VERSION)
                        )
                    )
                    val req = Request.Builder()
                        .url("https://www.youtube.com/youtubei/v1/visitor_id?prettyPrint=false")
                        .post(payload.toString().toRequestBody(JSON_MEDIA))
                        .header("User-Agent", WEB_UA)
                        .header("X-YouTube-Client-Name", "1")
                        .header("X-YouTube-Client-Version", CLIENT_VERSION)
                        .build()
                    http.newCall(req).execute().use { r ->
                        if (r.isSuccessful) {
                            val txt = r.body?.string().orEmpty()
                            val vd = JSONObject(txt).optJSONObject("responseContext")?.optString("visitorData", "").orEmpty()
                            if (vd.isNotEmpty()) {
                                visitorData = vd
                                visitorExpiresMs = System.currentTimeMillis() + 3 * 3600_000L
                                return@withLock visitorData
                            }
                        }
                    }
                } catch (_: Exception) {
                }
            }
            visitorData
        }
    }

    private fun postInnertube(endpoint: String, extraBody: JSONObject, allowAuth: Boolean = true): JSONObject? {
        val clientObj = JSONObject().apply {
            put("clientName", "WEB")
            put("clientVersion", CLIENT_VERSION)
            put("hl", "ru")
            put("gl", "RU")
            put("utcOffsetMinutes", 180)
        }
        val payload = JSONObject().apply {
            put("context", JSONObject().put("client", clientObj))
            val keys = extraBody.keys()
            while (keys.hasNext()) {
                val k = keys.next()
                put(k, extraBody.get(k))
            }
        }

        val builder = Request.Builder()
            .url("https://www.youtube.com/youtubei/v1/$endpoint?prettyPrint=false")
            .post(payload.toString().toRequestBody(JSON_MEDIA))
            .header("User-Agent", WEB_UA)
            .header("X-YouTube-Client-Name", "1")
            .header("X-YouTube-Client-Version", CLIENT_VERSION)

        val appliedAuth = allowAuth && auth.hasAnyCookies
        if (appliedAuth) {
            auth.applyAuthHeaders(builder)
        }

        val failedWithAuth = try {
            client.newCall(builder.build()).execute().use { resp ->
                if (appliedAuth) auth.updateCookiesFromResponse(resp)
                if (!resp.isSuccessful) {
                    if (appliedAuth) return postInnertube(endpoint, extraBody, allowAuth = false)
                    return null
                }
                val bodyStr = resp.body?.string() ?: return null
                val root = JSONObject(bodyStr)
                if (appliedAuth && auth.isAuthenticated) {
                    when (checkLoggedInFlag(root)) {
                        "0" -> auth.markSessionExpired(true)
                        "1" -> auth.markSessionExpired(false)
                    }
                }
                return root
            }
        } catch (e: Exception) {
            if (appliedAuth) true else throw e
        }
        return if (failedWithAuth) postInnertube(endpoint, extraBody, allowAuth = false) else null
    }

    private fun checkLoggedInFlag(root: JSONObject): String {
        val services = root.optJSONObject("responseContext")?.optJSONArray("serviceTrackingParams") ?: return ""
        for (i in 0 until services.length()) {
            val prms = services.optJSONObject(i)?.optJSONArray("params") ?: continue
            for (j in 0 until prms.length()) {
                val p = prms.optJSONObject(j) ?: continue
                if (p.optString("key") == "logged_in") return p.optString("value", "")
            }
        }
        return ""
    }

    private fun parsePlaylistPanelTracks(root: JSONObject, playlistId: String): List<TrackItem> {
        val list = mutableListOf<TrackItem>()
        val seen = HashSet<String>()
        val nodes = mutableListOf<JSONObject>()
        findObjectsWithKey(root, "playlistPanelVideoRenderer", nodes)
        for (node in nodes) {
            val item = parsePlaylistPanelVideoRenderer(node, playlistId) ?: continue
            if (item.videoId.isNotEmpty() && seen.add(item.videoId)) {
                list.add(item)
            }
        }
        return list
    }

    private fun parseVideoRenderer(node: JSONObject): TrackItem? {
        val videoId = node.optString("videoId", "")
        if (videoId.isEmpty()) return null
        val title = extractText(node.optJSONObject("title")).ifEmpty { videoId }
        val author = extractText(node.optJSONObject("ownerText"))
            .ifEmpty { extractText(node.optJSONObject("longBylineText")) }
            .ifEmpty { extractText(node.optJSONObject("shortBylineText")) }
            .ifEmpty { "YouTube" }
        val durText = extractText(node.optJSONObject("lengthText"))
        return TrackItem(
            videoId = videoId,
            title = title,
            author = author,
            durationText = durText,
            durationSeconds = parseDurationText(durText)
        )
    }

    private fun parsePlaylistVideoRenderer(node: JSONObject, playlistId: String): TrackItem? {
        val videoId = node.optString("videoId", "")
        if (videoId.isEmpty()) return null
        val title = extractText(node.optJSONObject("title")).ifEmpty { videoId }
        val author = extractText(node.optJSONObject("shortBylineText"))
            .ifEmpty { extractText(node.optJSONObject("longBylineText")) }
            .ifEmpty { "YouTube" }
        val durText = extractText(node.optJSONObject("lengthText"))
        return TrackItem(
            videoId = videoId,
            title = title,
            author = author,
            durationText = durText,
            durationSeconds = parseDurationText(durText),
            playlistId = playlistId
        )
    }

    private fun parsePlaylistPanelVideoRenderer(node: JSONObject, playlistId: String): TrackItem? {
        val videoId = node.optString("videoId", "")
        if (videoId.isEmpty()) return null
        val title = extractText(node.optJSONObject("title")).ifEmpty { videoId }
        val author = extractText(node.optJSONObject("shortBylineText"))
            .ifEmpty { extractText(node.optJSONObject("longBylineText")) }
            .ifEmpty { "YouTube" }
        val durText = extractText(node.optJSONObject("lengthText"))
        return TrackItem(
            videoId = videoId,
            title = title,
            author = author,
            durationText = durText,
            durationSeconds = parseDurationText(durText),
            playlistId = playlistId,
            isMixTrack = true
        )
    }

    private fun extractMixesAndPlaylists(
        root: JSONObject,
        target: MutableList<MixCard>,
        seenIds: MutableSet<String>,
        defaultCategory: String,
        onlyMixesWhenLockup: Boolean
    ) {
        val radios = mutableListOf<JSONObject>()
        findObjectsWithKey(root, "radioRenderer", radios)
        for (r in radios) {
            val pid = r.optString("playlistId", "")
            if (pid.isEmpty() || !seenIds.add(pid)) continue
            val title = extractText(r.optJSONObject("title"))
            if (title.isEmpty()) continue
            val sub = extractText(r.optJSONObject("longBylineText")).ifEmpty { "Джем YouTube" }
            val seed = extractWatchEndpointVideoId(r)
            val cat = if (pid.startsWith("RD", ignoreCase = true)) defaultCategory else "playlist"
            target.add(MixCard(pid, title, sub, pid, seed, cat))
        }

        val lockups = mutableListOf<JSONObject>()
        findObjectsWithKey(root, "lockupViewModel", lockups)
        for (l in lockups) {
            val cid = l.optString("contentId", "")
            val ctype = l.optString("contentType", "")
            if (cid.isEmpty()) continue
            val isMix = cid.startsWith("RD", ignoreCase = true)
            val isPlaylist = ctype.contains("PLAYLIST", ignoreCase = true) ||
                cid.startsWith("PL", ignoreCase = true) ||
                cid.startsWith("OL", ignoreCase = true) || isMix
            if (!isPlaylist || (onlyMixesWhenLockup && !isMix) || !seenIds.add(cid)) continue
            val title = extractLockupTitle(l)
            if (title.isEmpty()) continue
            val sub = extractLockupSubtitle(l).ifEmpty { if (isMix) "Персональный джем" else "Плейлист YouTube" }
            val seed = extractWatchEndpointVideoId(l)
            target.add(MixCard(cid, title, sub, cid, seed, if (isMix) defaultCategory else "playlist"))
        }

        if (onlyMixesWhenLockup) return

        for (key in listOf("playlistRenderer", "gridPlaylistRenderer")) {
            val pls = mutableListOf<JSONObject>()
            findObjectsWithKey(root, key, pls)
            for (p in pls) {
                val pid = p.optString("playlistId", "")
                if (pid.isEmpty() || !seenIds.add(pid)) continue
                val title = extractText(p.optJSONObject("title"))
                if (title.isEmpty()) continue
                val count = extractText(p.optJSONObject("videoCountShortText"))
                    .ifEmpty { extractText(p.optJSONObject("videoCountText")) }
                val sub = if (count.isEmpty()) "Плейлист YouTube" else "$count видео"
                target.add(MixCard(pid, title, sub, pid, "", "playlist"))
            }
        }
    }

    private fun extractLockupTitle(lockup: JSONObject): String {
        val metaVm = lockup.optJSONObject("metadata")?.optJSONObject("lockupMetadataViewModel") ?: lockup
        val titleObj = metaVm.optJSONObject("title") ?: return ""
        return titleObj.optString("content", "").ifEmpty { extractText(titleObj) }
    }

    private fun extractLockupSubtitle(lockup: JSONObject): String {
        val rows = mutableListOf<JSONObject>()
        findObjectsWithKey(lockup, "metadataParts", rows)
        for (row in rows) {
            val arr = row.optJSONArray("metadataParts") ?: continue
            val parts = mutableListOf<String>()
            for (j in 0 until arr.length()) {
                val s = arr.optJSONObject(j)?.optJSONObject("text")?.optString("content", "").orEmpty()
                if (s.isNotEmpty()) parts.add(s)
            }
            if (parts.isNotEmpty()) return parts.joinToString(" • ")
        }
        return ""
    }

    private fun extractWatchEndpointVideoId(node: JSONObject): String {
        val eps = mutableListOf<JSONObject>()
        findObjectsWithKey(node, "watchEndpoint", eps)
        for (ep in eps) {
            val vid = ep.optString("videoId", "")
            if (vid.isNotEmpty()) return vid
        }
        return ""
    }

    private fun findObjectsWithKey(node: Any?, targetKey: String, results: MutableList<JSONObject>) {
        when (node) {
            is JSONObject -> {
                if (node.has(targetKey)) {
                    val child = node.optJSONObject(targetKey)
                    results.add(child ?: node)
                }
                val keys = node.keys()
                while (keys.hasNext()) {
                    findObjectsWithKey(node.opt(keys.next()), targetKey, results)
                }
            }
            is JSONArray -> {
                for (i in 0 until node.length()) {
                    findObjectsWithKey(node.opt(i), targetKey, results)
                }
            }
        }
    }

    private fun extractText(obj: JSONObject?): String {
        if (obj == null) return ""
        val simple = obj.optString("simpleText", "")
        if (simple.isNotEmpty()) return simple
        val content = obj.optString("content", "")
        if (content.isNotEmpty()) return content
        val runs = obj.optJSONArray("runs") ?: return ""
        val sb = StringBuilder()
        for (i in 0 until runs.length()) {
            sb.append(runs.optJSONObject(i)?.optString("text", "").orEmpty())
        }
        return sb.toString().trim()
    }

    companion object {
        val sharedStreamClient: OkHttpClient by lazy {
            OkHttpClient.Builder()
                .connectionPool(okhttp3.ConnectionPool(8, 5, TimeUnit.MINUTES))
                .connectTimeout(5, TimeUnit.SECONDS)
                .readTimeout(12, TimeUnit.SECONDS)
                .followRedirects(true)
                .build()
        }

        const val DEFAULT_STREAM_UA = "Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/17.0 Safari/605.1.15"
        private const val VR_171_UA = "com.google.android.apps.youtube.vr.oculus/1.71.26 (Linux; U; Android 12L; eureka-user Build/SQ3A.220605.009.A1) gzip"
        private const val ANDROID_UA = "com.google.android.youtube/20.10.38 (Linux; U; Android 11) gzip"
        private const val ANDROID_MUSIC_UA = "com.google.android.apps.youtube.music/7.27.52 (Linux; U; Android 11) gzip"
        private const val TV_EMBEDDED_UA = "Mozilla/5.0 (PlayStation; PlayStation 4/12.00) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/15.4 Safari/605.1.15"
        private const val VR_156_UA = "com.google.android.apps.youtube.vr.oculus/1.56.21 (Linux; U; Android 12; eureka-user Build/SQ3A.220605.009.A1) gzip"
        private const val VISIONOS_UA = "Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/17.0 Safari/605.1.15"
        private const val IOS_UA = "com.google.ios.youtube/20.11.6 (iPhone16,2; U; CPU iOS 18_3_2 like Mac OS X;)"
        private const val WEB_UA = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36"
        private const val CLIENT_VERSION = "2.20261206.00.00"
        private const val GAPI_PLAYER_URL = "https://youtubei.googleapis.com/youtubei/v1/player?prettyPrint=false"
        private const val WWW_PLAYER_URL = "https://www.youtube.com/youtubei/v1/player?prettyPrint=false"
        private val JSON_MEDIA = "application/json".toMediaType()

        fun looksLikeYouTubeUrl(text: String): Boolean {
            val s = text.trim().lowercase()
            return s.startsWith("http://") || s.startsWith("https://") ||
                s.contains("youtube.com/") || s.contains("youtu.be/") ||
                s.contains("soundcloud.com/")
        }

        fun extractQueryParam(url: String, param: String): String {
            val m = Regex("[?&]${Regex.escape(param)}=([^&#\\s]+)", RegexOption.IGNORE_CASE).find(url) ?: return ""
            return try {
                URLDecoder.decode(m.groupValues[1], "UTF-8")
            } catch (_: Exception) {
                m.groupValues[1]
            }
        }

        fun parseDurationText(text: String): Int {
            val parts = text.trim().split(':')
            return when (parts.size) {
                2 -> {
                    val m = parts[0].toIntOrNull() ?: return 0
                    val s = parts[1].toIntOrNull() ?: return 0
                    m * 60 + s
                }
                3 -> {
                    val h = parts[0].toIntOrNull() ?: return 0
                    val m = parts[1].toIntOrNull() ?: return 0
                    val s = parts[2].toIntOrNull() ?: return 0
                    h * 3600 + m * 60 + s
                }
                else -> 0
            }
        }

        fun formatSeconds(totalSeconds: Int): String {
            val sec = totalSeconds.coerceAtLeast(0)
            val h = sec / 3600
            val m = (sec % 3600) / 60
            val s = sec % 60
            return if (h > 0) "%d:%02d:%02d".format(h, m, s) else "%d:%02d".format(m, s)
        }

        fun getDownloadsFolder(context: Context): File {
            val base = context.getExternalFilesDir(Environment.DIRECTORY_MUSIC) ?: context.filesDir
            val dir = File(base, "FrostEye")
            if (!dir.exists()) dir.mkdirs()
            return dir
        }

        fun isSupportedAudioFile(nameOrPath: String): Boolean {
            val lower = nameOrPath.lowercase()
            return lower.endsWith(".mp3") || lower.endsWith(".m4a") || lower.endsWith(".webm") ||
                lower.endsWith(".opus") || lower.endsWith(".ogg") || lower.endsWith(".flac") ||
                lower.endsWith(".wav") || lower.endsWith(".aac")
        }

        fun sanitizeFileName(name: String): String {
            val s = name.replace(Regex("[\\\\/:*?\"<>|]"), "_").replace(Regex("\\s+"), " ").trim()
            return s.take(80).ifEmpty { "Track" }
        }

        fun createLocalTrack(file: File): TrackItem {
            val rawName = file.nameWithoutExtension
            val idMatch = Regex("\\[(sc:[0-9]+|[A-Za-z0-9_-]{11})]\\s*$").find(rawName)
            val videoId = idMatch?.groupValues?.getOrNull(1).orEmpty()
            val clean = rawName.replace(Regex("\\s*\\[(?:sc:[0-9]+|[A-Za-z0-9_-]{11})]\\s*$"), "").trim().ifEmpty { rawName }
            var author = "Локальный файл"
            var title = clean
            val sep = listOf(" - ", " — ").firstOrNull { clean.contains(it) }
            if (sep != null) {
                val idx = clean.indexOf(sep)
                if (idx > 0 && idx < clean.length - sep.length) {
                    author = clean.substring(0, idx).trim()
                    title = clean.substring(idx + sep.length).trim()
                }
            }
            return TrackItem(
                videoId = videoId,
                title = title,
                author = author,
                durationText = "Офлайн",
                localPath = file.absolutePath
            )
        }

        fun createTrackFromUri(context: Context, uri: Uri): TrackItem {
            var displayName = uri.lastPathSegment ?: "Аудиофайл"
            try {
                context.contentResolver.query(uri, arrayOf(OpenableColumns.DISPLAY_NAME), null, null, null)?.use { cursor ->
                    if (cursor.moveToFirst()) {
                        val idx = cursor.getColumnIndex(OpenableColumns.DISPLAY_NAME)
                        if (idx >= 0) displayName = cursor.getString(idx) ?: displayName
                    }
                }
            } catch (_: Exception) {
            }
            val clean = displayName.substringBeforeLast('.').trim().ifEmpty { displayName }
            var author = "Телефон"
            var title = clean
            val idx = clean.indexOf(" - ")
            if (idx > 0 && idx < clean.length - 3) {
                author = clean.substring(0, idx).trim()
                title = clean.substring(idx + 3).trim()
            }
            return TrackItem(
                title = title,
                author = author,
                durationText = "Файл",
                contentUri = uri.toString()
            )
        }

        fun scanOfflineFolder(context: Context): List<TrackItem> {
            val dir = getDownloadsFolder(context)
            val files = dir.listFiles()?.filter { it.isFile && isSupportedAudioFile(it.name) }
                ?.sortedByDescending { it.lastModified() }
                ?: return emptyList()
            return files.map { createLocalTrack(it) }
        }
    }
}
