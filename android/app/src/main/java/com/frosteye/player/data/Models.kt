package com.frosteye.player.data

import org.json.JSONArray
import org.json.JSONObject
import java.io.File

private fun inferSource(id: String) = when {
    id.startsWith("sc:") -> "sc"
    id.isEmpty() || id.startsWith("local:") -> "local"
    else -> "yt"
}

data class TrackItem(
    val videoId: String = "",
    val title: String = "",
    val author: String = "",
    val durationText: String = "",
    val durationSeconds: Int = 0,
    val playlistId: String = "",
    val isMixTrack: Boolean = false,
    val localPath: String = "",
    val contentUri: String = "",
    val source: String = inferSource(videoId),
    val sourceUrl: String = if (source == "yt") "https://www.youtube.com/watch?v=$videoId" else "",
    val thumbnailUrl: String = if (source == "yt") "https://i.ytimg.com/vi/$videoId/hqdefault.jpg" else ""
) {
    val displayTitle by lazy { noise.replace(title, "").trim().ifEmpty { title } }
    val displayArtist by lazy { author.removeSuffix(" · SC").removeSuffix(" - Topic").trim() }

    fun hasLocalSource(): Boolean {
        if (contentUri.isNotEmpty()) return true
        return localPath.isNotEmpty() && File(localPath).exists()
    }

    fun uniqueKey(): String = when {
        videoId.isNotEmpty() -> videoId
        localPath.isNotEmpty() -> localPath
        contentUri.isNotEmpty() -> contentUri
        else -> "$author|$title"
    }

    fun toJson(): JSONObject = JSONObject().apply {
        put("videoId", videoId)
        put("trackId", videoId)
        put("source", source)
        put("artist", author)
        put("duration", durationSeconds)
        put("sourceUrl", sourceUrl)
        put("thumbnailUrl", thumbnailUrl)
        put("title", title)
        put("author", author)
        put("durationText", durationText)
        put("durationSeconds", durationSeconds)
        put("playlistId", playlistId)
        put("isMixTrack", isMixTrack)
        put("localPath", localPath)
        put("contentUri", contentUri)
    }

    companion object {
        private val noise = Regex("""\s*[\[(]\s*(?:official(?: music)? (?:video|audio)|lyrics?|visualizer|out on all platforms)\s*[\])]""", RegexOption.IGNORE_CASE)
        fun fromJson(obj: JSONObject?): TrackItem? {
            if (obj == null) return null
            val id = obj.optString("videoId").ifEmpty { obj.optString("trackId") }
            val src = obj.optString("source").ifEmpty { inferSource(id) }
            return TrackItem(
                videoId = id,
                source = src,
                sourceUrl = obj.optString("sourceUrl", if (src == "yt") "https://www.youtube.com/watch?v=$id" else ""),
                thumbnailUrl = obj.optString("thumbnailUrl", if (src == "yt") "https://i.ytimg.com/vi/$id/hqdefault.jpg" else ""),
                title = obj.optString("title", ""),
                author = obj.optString("author", obj.optString("artist")),
                durationText = obj.optString("durationText", ""),
                durationSeconds = obj.optInt("durationSeconds", obj.optInt("duration")),
                playlistId = obj.optString("playlistId", ""),
                isMixTrack = obj.optBoolean("isMixTrack", false),
                localPath = obj.optString("localPath", ""),
                contentUri = obj.optString("contentUri", "")
            )
        }
    }
}

data class MixCard(
    val id: String = "",
    val title: String = "",
    val subtitle: String = "",
    val playlistId: String = "",
    val seedVideoId: String = "",
    val category: String = "mix"
) {
    fun toJson(): JSONObject = JSONObject().apply {
        put("id", id)
        put("title", title)
        put("subtitle", subtitle)
        put("playlistId", playlistId)
        put("seedVideoId", seedVideoId)
        put("category", category)
    }

    companion object {
        fun fromJson(obj: JSONObject?): MixCard? {
            if (obj == null) return null
            return MixCard(
                id = obj.optString("id", ""),
                title = obj.optString("title", ""),
                subtitle = obj.optString("subtitle", ""),
                playlistId = obj.optString("playlistId", ""),
                seedVideoId = obj.optString("seedVideoId", ""),
                category = obj.optString("category", "mix")
            )
        }
    }
}

data class LocalPlaylist(
    val id: String = "",
    val name: String = "",
    val tracks: List<TrackItem> = emptyList()
) {
    fun toJson(): JSONObject = JSONObject().apply {
        put("id", id)
        put("name", name)
        put("tracks", JSONArray().apply { tracks.forEach { put(it.toJson()) } })
    }

    companion object {
        fun fromJson(obj: JSONObject?): LocalPlaylist? {
            if (obj == null) return null
            val list = mutableListOf<TrackItem>()
            val arr = obj.optJSONArray("tracks")
            if (arr != null) {
                for (i in 0 until arr.length()) {
                    TrackItem.fromJson(arr.optJSONObject(i))?.let { list.add(it) }
                }
            }
            return LocalPlaylist(
                id = obj.optString("id", ""),
                name = obj.optString("name", "Плейлист"),
                tracks = list
            )
        }
    }
}

data class AppSettings(
    val theme: String = "obsidian",
    val eyeMode: String = "full", // full, eco, off
    val eyeVisualizer: Boolean = true,
    val autoPauseHeadphones: Boolean = true,
    val audioPreset: String = "normal", // normal, bass, slowed, nightcore
    val playbackSpeed: Float = 1.0f,
    val eqGains: List<Float> = listOf(0f, 0f, 0f, 0f, 0f),
    val autoEq: Boolean = true,
    val studioSound: Boolean = true,
    val crossfadeSec: Int = 3,
    val savedMixes: List<MixCard> = emptyList(),
    val savedTracks: List<TrackItem> = emptyList(),
    val localPlaylists: List<LocalPlaylist> = emptyList(),
    val playHistory: List<TrackItem> = emptyList(),
    val lastQueue: List<TrackItem> = emptyList(),
    val lastQueueIndex: Int = -1,
    val lastPositionSeconds: Double = 0.0,
    val lastIsInfiniteMix: Boolean = false,
    val lastMixPlaylistId: String = "",
    val repeatMode: Int = 0,
    val syncedYtLikeIds: List<String> = emptyList(),
    val favoritesPlaylistId: String = "",
    val favoritesSyncVersion: Int = 0,
    val showStartupIntro: Boolean = true,
    val longTrackPositions: Map<String, Double> = emptyMap()
) {
    fun normalized(): AppSettings {
        val cleanEq = (0 until 5).map { idx ->
            (eqGains.getOrNull(idx) ?: 0f).coerceIn(-12f, 12f)
        }
        return copy(
            theme = if (theme in listOf("obsidian", "frost", "crimson", "chameleon")) theme else "obsidian",
            eyeMode = if (eyeMode in listOf("full", "eco", "off")) eyeMode else "full",
            audioPreset = if (audioPreset in listOf("normal", "bass", "slowed", "nightcore")) audioPreset else "normal",
            playbackSpeed = playbackSpeed.coerceIn(0.75f, 1.50f),
            eqGains = cleanEq,
            crossfadeSec = if (crossfadeSec in listOf(0, 3, 5, 8)) crossfadeSec else 3,
            repeatMode = repeatMode.coerceIn(0, 2),
            playHistory = playHistory.take(80),
            lastQueue = lastQueue.take(100),
            longTrackPositions = if (longTrackPositions.size > 40) {
                longTrackPositions.entries.toList().takeLast(40).associate { it.key to it.value }
            } else longTrackPositions
        )
    }

    fun toJson(): JSONObject = JSONObject().apply {
        put("theme", theme)
        put("eyeMode", eyeMode)
        put("eyeVisualizer", eyeVisualizer)
        put("autoPauseHeadphones", autoPauseHeadphones)
        put("audioPreset", audioPreset)
        put("playbackSpeed", playbackSpeed.toDouble())
        put("eqGains", JSONArray().apply { eqGains.forEach { put(it.toDouble()) } })
        put("autoEq", autoEq)
        put("studioSound", studioSound)
        put("crossfadeSec", crossfadeSec)
        put("repeatMode", repeatMode)
        put("syncedYtLikeIds", JSONArray().apply { syncedYtLikeIds.forEach { put(it) } })
        put("favoritesPlaylistId", favoritesPlaylistId)
        put("favoritesSyncVersion", favoritesSyncVersion)
        put("showStartupIntro", showStartupIntro)
        put("longTrackPositions", JSONObject().apply {
            longTrackPositions.forEach { (k, v) -> if (k.isNotEmpty() && v > 0.0) put(k, v) }
        })
        put("savedMixes", JSONArray().apply { savedMixes.forEach { put(it.toJson()) } })
        put("savedTracks", JSONArray().apply { savedTracks.forEach { put(it.toJson()) } })
        put("localPlaylists", JSONArray().apply { localPlaylists.forEach { put(it.toJson()) } })
        put("playHistory", JSONArray().apply { playHistory.forEach { put(it.toJson()) } })
        put("lastQueue", JSONArray().apply { lastQueue.forEach { put(it.toJson()) } })
        put("lastQueueIndex", lastQueueIndex)
        put("lastPositionSeconds", lastPositionSeconds)
        put("lastIsInfiniteMix", lastIsInfiniteMix)
        put("lastMixPlaylistId", lastMixPlaylistId)
    }

    companion object {
        private fun parseTrackArray(arr: JSONArray?): List<TrackItem> {
            val out = mutableListOf<TrackItem>()
            if (arr != null) {
                for (i in 0 until arr.length()) {
                    TrackItem.fromJson(arr.optJSONObject(i))?.let { out.add(it) }
                }
            }
            return out
        }

        fun fromJson(obj: JSONObject?): AppSettings {
            if (obj == null) return AppSettings()
            val eqList = mutableListOf<Float>()
            val eqArr = obj.optJSONArray("eqGains")
            if (eqArr != null) {
                for (i in 0 until minOf(5, eqArr.length())) {
                    eqList.add(eqArr.optDouble(i, 0.0).toFloat())
                }
            }
            val mixList = mutableListOf<MixCard>()
            val mixArr = obj.optJSONArray("savedMixes")
            if (mixArr != null) {
                for (i in 0 until mixArr.length()) {
                    MixCard.fromJson(mixArr.optJSONObject(i))?.let { mixList.add(it) }
                }
            }
            val plList = mutableListOf<LocalPlaylist>()
            val plArr = obj.optJSONArray("localPlaylists")
            if (plArr != null) {
                for (i in 0 until plArr.length()) {
                    LocalPlaylist.fromJson(plArr.optJSONObject(i))?.let { plList.add(it) }
                }
            }
            val syncedIds = mutableListOf<String>()
            val syncedArr = obj.optJSONArray("syncedYtLikeIds")
            if (syncedArr != null) {
                for (i in 0 until syncedArr.length()) {
                    val v = syncedArr.optString(i, "")
                    if (v.isNotEmpty()) syncedIds.add(v)
                }
            }
            val longPosMap = mutableMapOf<String, Double>()
            obj.optJSONObject("longTrackPositions")?.let { lo ->
                val keys = lo.keys()
                while (keys.hasNext()) {
                    val k = keys.next()
                    val v = lo.optDouble(k, 0.0)
                    if (k.isNotEmpty() && v > 0.0) longPosMap[k] = v
                }
            }

            return AppSettings(
                theme = obj.optString("theme", "obsidian"),
                eyeMode = obj.optString("eyeMode", "full"),
                eyeVisualizer = obj.optBoolean("eyeVisualizer", true),
                autoPauseHeadphones = obj.optBoolean("autoPauseHeadphones", true),
                audioPreset = obj.optString("audioPreset", "normal"),
                playbackSpeed = obj.optDouble("playbackSpeed", 1.0).toFloat(),
                eqGains = eqList,
                autoEq = obj.optBoolean("autoEq", true),
                studioSound = obj.optBoolean("studioSound", true),
                crossfadeSec = obj.optInt("crossfadeSec", 3),
                savedMixes = mixList,
                savedTracks = parseTrackArray(obj.optJSONArray("savedTracks")),
                localPlaylists = plList,
                playHistory = parseTrackArray(obj.optJSONArray("playHistory")),
                lastQueue = parseTrackArray(obj.optJSONArray("lastQueue")),
                lastQueueIndex = obj.optInt("lastQueueIndex", -1),
                lastPositionSeconds = obj.optDouble("lastPositionSeconds", 0.0),
                lastIsInfiniteMix = obj.optBoolean("lastIsInfiniteMix", false),
                lastMixPlaylistId = obj.optString("lastMixPlaylistId", ""),
                repeatMode = obj.optInt("repeatMode", 0),
                syncedYtLikeIds = syncedIds,
                favoritesPlaylistId = obj.optString("favoritesPlaylistId", ""),
                favoritesSyncVersion = obj.optInt("favoritesSyncVersion", 0),
                showStartupIntro = obj.optBoolean("showStartupIntro", true),
                longTrackPositions = longPosMap
            ).normalized()
        }
    }
}

data class LyricLine(
    val timeSeconds: Double = -1.0,
    val text: String = ""
)

data class LyricsResult(
    val found: Boolean = false,
    val isSynced: Boolean = false,
    val source: String = "",
    val lines: List<LyricLine> = emptyList()
)

data class SearchResultBundle(
    val tracks: List<TrackItem> = emptyList(),
    val mixes: List<MixCard> = emptyList()
)

data class UrlResolveResult(
    val statusText: String = "",
    val tracks: List<TrackItem> = emptyList(),
    val activePlaylistId: String = "",
    val isMix: Boolean = false,
    val startIndex: Int = 0
)
