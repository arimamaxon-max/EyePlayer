package com.frosteye.player.playback

import android.app.Application
import android.content.ComponentName
import android.net.Uri
import android.os.Handler
import android.os.Looper
import android.util.Log
import androidx.compose.ui.graphics.ImageBitmap
import androidx.core.content.ContextCompat
import androidx.lifecycle.AndroidViewModel
import androidx.lifecycle.viewModelScope
import androidx.media3.common.MediaItem
import androidx.media3.common.MediaMetadata
import androidx.media3.common.MimeTypes
import androidx.media3.common.PlaybackException
import androidx.media3.common.Player
import androidx.media3.session.MediaController
import androidx.media3.session.SessionToken
import com.frosteye.player.data.AppSettings
import com.frosteye.player.data.AudioDiskCache
import com.frosteye.player.data.AutoEq
import com.frosteye.player.data.CoverCache
import com.frosteye.player.data.LocalPlaylist
import com.frosteye.player.data.LyricsResult
import com.frosteye.player.data.LyricsService
import com.frosteye.player.data.MixCard
import com.frosteye.player.data.SettingsRepository
import com.frosteye.player.data.SoundCloudService
import com.frosteye.player.data.TrackItem
import com.frosteye.player.data.YouTubeAuth
import com.frosteye.player.data.YouTubeService
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.async
import kotlinx.coroutines.ensureActive
import android.net.ConnectivityManager
import android.net.Network
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.update
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import kotlinx.coroutines.withTimeoutOrNull
import okhttp3.OkHttpClient
import okhttp3.Request
import org.json.JSONArray
import org.json.JSONObject
import java.io.File
import java.net.DatagramPacket
import java.net.DatagramSocket
import java.net.InetSocketAddress
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale
import java.util.concurrent.TimeUnit

data class FrostUiState(
    val settings: AppSettings = AppSettings(),
    val isAuthenticated: Boolean = false,
    val isSessionExpired: Boolean = false,
    val cookieCount: Int = 0,
    val mixes: List<MixCard> = emptyList(),
    val userPlaylists: List<MixCard> = emptyList(),
    val queue: List<TrackItem> = emptyList(),
    val queueIndex: Int = -1,
    val searchTracks: List<TrackItem> = emptyList(),
    val offlineTracks: List<TrackItem> = emptyList(),
    val isInfiniteMix: Boolean = false,
    val activeMixPlaylistId: String = "",
    val isPlaying: Boolean = false,
    val isBuffering: Boolean = false,
    val repeatMode: Int = 0, // 0=off, 1=playlist, 2=track
    val positionSec: Double = 0.0,
    val bufferedSec: Double = 0.0,
    val durationSec: Double = 0.0,
    val currentCover: ImageBitmap? = null,
    val lyricsOpen: Boolean = false,
    val lyricsLoading: Boolean = false,
    val lyricsResult: LyricsResult? = null,
    val sleepRemainingSec: Int = 0,
    val sleepAfterTrack: Boolean = false,
    val downloadingIds: Set<String> = emptySet(),
    val toastMessage: String? = null,
    val toastIsError: Boolean = false,
    val loadingMixes: Boolean = false,
    val statusNote: String = "",
    val autoEqLabel: String = "",
    val searchSource: String = "all",
    val isSearching: Boolean = false,
    val cacheSizeBytes: Long = 0L,
    val cacheFileCount: Int = 0,
    val cachedVideoIds: Set<String> = emptySet(),
    val checkingUpdate: Boolean = false
) {
    val currentTrack: TrackItem?
        get() = queue.getOrNull(queueIndex)
}

class FrostViewModel(application: Application) : AndroidViewModel(application) {
    private val settingsRepo = SettingsRepository(application)
    val auth = YouTubeAuth(application)
    private val yt = YouTubeService(auth)
    private val diskCache = AudioDiskCache(application)
    private val lyricsService = LyricsService()
    private val coverCache = CoverCache

    private val _uiState = MutableStateFlow(
        settingsRepo.load().let { loaded ->
            FrostUiState(
                settings = loaded,
                repeatMode = loaded.repeatMode,
                isAuthenticated = auth.isAuthenticated,
                isSessionExpired = auth.isSessionExpired,
                cookieCount = auth.cookieCount,
                mixes = yt.getStarterMixes()
            )
        }
    )
    val uiState: StateFlow<FrostUiState> = _uiState.asStateFlow()

    private var mediaController: MediaController? = null
    private var playJob: Job? = null
    private var startWatch: Job? = null
    private var prefetchJob: Job? = null
    private var searchJob: Job? = null
    private var lyricsJob: Job? = null
    private var toastJob: Job? = null
    private var pendingResumeSeekSec: Double = -1.0
    private var extendingMix = false
    private var retriedTrackKey: String = ""
    private var crossfadeTriggered = false
    private var fadeJob: Job? = null

    private val mainHandler = Handler(Looper.getMainLooper())

    private val connectivity = getApplication<Application>().getSystemService(ConnectivityManager::class.java)
    private var lastNetwork: Network? = connectivity?.activeNetwork
    private var usedAlternative = false
    private var playingFromDiskCache = false
    private var consecutiveFailures = 0
    private var lastPlayedVideoId = ""
    private val recentPinnedIds = ArrayDeque<String>()
    private var lastYtFavSyncMs = 0L
    private var ytFavSyncRunning = false
    private val networkListener = object : ConnectivityManager.NetworkCallback() {
        override fun onAvailable(network: Network) {
            if (network == lastNetwork) return
            lastNetwork = network
            yt.networkChanged()
            viewModelScope.launch {
                val state = _uiState.value
                val ctrl = mediaController
                // Only reload current stream if it is actually stalled/buffering, never interrupt smooth playback
                if (!playingFromDiskCache && state.currentTrack?.source in listOf("yt", "sc") &&
                    ctrl?.playWhenReady == true && (state.isBuffering || !ctrl.isPlaying)) {
                    pendingResumeSeekSec = state.positionSec
                    playQueueIndex(state.queueIndex, alternative = usedAlternative)
                }
            }
        }
    }

    init {
        connectivity?.registerDefaultNetworkCallback(networkListener)
        FrostPlaybackService.onRemoteNext = { mainHandler.post { playNext() } }
        FrostPlaybackService.onRemotePrev = { mainHandler.post { playPrevious() } }

        restoreLastSession()
        // Pre-warm visitorData & current track URL immediately so first Play tap is near-instant!
        viewModelScope.launch(Dispatchers.IO) {
            yt.prewarmVisitorData()
            val first = _uiState.value.currentTrack
            if (first != null && first.source == "yt" && !first.hasLocalSource() && first.videoId.isNotEmpty()) {
                yt.prefetchAudioUrl(first.videoId)
            }
        }
        migrateLegacyLlFavoritesIfNeeded()
        refreshOfflineTracks(silent = true)
        refreshCacheSize()
        loadMixesAndPlaylists()
        connectMediaController()
        startPositionTicker()
    }

    private fun connectMediaController() {
        val app = getApplication<Application>()
        val token = SessionToken(app, ComponentName(app, FrostPlaybackService::class.java))
        val future = MediaController.Builder(app, token).buildAsync()
        future.addListener({
            try {
                val ctrl = future.get()
                mediaController = ctrl
                ctrl.addListener(object : Player.Listener {
                    override fun onIsPlayingChanged(isPlaying: Boolean) {
                        if (isPlaying) {
                            startWatch?.cancel()
                            consecutiveFailures = 0
                        }
                        _uiState.update { it.copy(isPlaying = isPlaying) }
                    }

                    override fun onPlaybackStateChanged(playbackState: Int) {
                        if (ctrl.currentMediaItem?.mediaId != _uiState.value.currentTrack?.uniqueKey()) return
                        val buffering = playbackState == Player.STATE_BUFFERING
                        if (buffering && !playingFromDiskCache) {
                            // Never let background prefetch compete for bandwidth while the active track is rebuffering
                            prefetchJob?.cancel()
                            diskCache.cancelActivePrefetch()
                        }
                        _uiState.update { it.copy(isBuffering = buffering) }
                        if (playbackState == Player.STATE_READY && pendingResumeSeekSec > 1.0) {
                            val resumeMs = (pendingResumeSeekSec * 1000.0).toLong()
                            pendingResumeSeekSec = -1.0
                            ctrl.seekTo(resumeMs)
                        }
                        if (playbackState == Player.STATE_ENDED) {
                            handleTrackEnded()
                        }
                    }

                    override fun onPlayerError(error: PlaybackException) {
                        val st = _uiState.value
                        val cur = st.currentTrack
                        if (cur?.uniqueKey() != mediaController?.currentMediaItem?.mediaId) return
                        logPlaybackError(cur?.videoId.orEmpty(), "exoplayer", error.errorCodeName + ": " + (error.message ?: ""))
                        if (cur != null && !cur.hasLocalSource() && cur.videoId.isNotEmpty() && retriedTrackKey != cur.uniqueKey()) {
                            retriedTrackKey = cur.uniqueKey()
                            // Only delete cached file if ExoPlayer specifically reports a corrupt/unparseable file
                            // — NEVER wipe a valid offline track on a transient/network glitch!
                            val isCorruptFile = error.errorCode in setOf(
                                PlaybackException.ERROR_CODE_PARSING_CONTAINER_MALFORMED,
                                PlaybackException.ERROR_CODE_PARSING_CONTAINER_UNSUPPORTED,
                                PlaybackException.ERROR_CODE_PARSING_MANIFEST_MALFORMED,
                                PlaybackException.ERROR_CODE_IO_FILE_NOT_FOUND
                            )
                            if (playingFromDiskCache && isCorruptFile) diskCache.delete(cur.videoId)
                            yt.invalidateAudioUrl(cur.videoId)
                            showToast("Пробуем резервный поток...", false)
                            pendingResumeSeekSec = st.positionSec
                            // Always retry with fast direct 512KB progressive stream (never force slow HLS on transient error!)
                            playQueueIndex(st.queueIndex, preferHls = false, alternative = usedAlternative, bypassDiskCache = isCorruptFile)
                            return
                        }
                        if (cur != null) {
                            if (cur.source == "yt" && !usedAlternative) {
                                showToast("YouTube (${error.errorCodeName}) · ищу на SoundCloud", true)
                            }
                            recover(cur)
                        }
                    }
                })
                FrostPlaybackService.activeService?.let { svc ->
                    val s = _uiState.value.settings
                    applyFxToService()
                    svc.updateBecomingNoisy(s.autoPauseHeadphones)
                }
            } catch (_: Exception) {
            }
        }, ContextCompat.getMainExecutor(app))
    }

    private fun startPositionTicker() {
        viewModelScope.launch {
            var tickCount = 0
            while (true) {
                delay(250)
                val ctrl = mediaController
                val st = _uiState.value
                if (ctrl != null && ctrl.currentMediaItem?.mediaId == st.currentTrack?.uniqueKey() && st.currentTrack != null) {
                    val pos = (ctrl.currentPosition.coerceAtLeast(0L)) / 1000.0
                    val durRaw = ctrl.duration
                    val dur = if (durRaw > 0) durRaw / 1000.0 else (st.currentTrack?.durationSeconds?.toDouble() ?: 0.0)
                    val buf = ctrl.bufferedPosition.coerceAtLeast(0L) / 1000.0
                    val playingNow = ctrl.isPlaying
                    if (playingNow || kotlin.math.abs(st.positionSec - pos) > 0.05 ||
                        kotlin.math.abs(st.bufferedSec - buf) > 0.1 ||
                        kotlin.math.abs(st.durationSec - dur) > 0.1 ||
                        st.isPlaying != playingNow
                    ) {
                        _uiState.update {
                            it.copy(
                                positionSec = pos,
                                bufferedSec = buf,
                                durationSec = dur,
                                isPlaying = playingNow
                            )
                        }
                    }
                    val cfSec = st.settings.crossfadeSec
                    if (cfSec > 0 && playingNow && st.repeatMode != 2 && !st.sleepAfterTrack &&
                        st.queueIndex >= 0 && st.queueIndex + 1 < st.queue.size && dur > cfSec + 6.0
                    ) {
                        val rem = dur - pos
                        if (rem > cfSec + 1.0) {
                            crossfadeTriggered = false
                        } else if (rem <= cfSec && rem > 0.25 && !crossfadeTriggered) {
                            crossfadeTriggered = true
                            val nextIdx = st.queueIndex + 1
                            val fadeOutMs = minOf((rem - 0.15) * 1000.0, cfSec * 650.0).toLong().coerceAtLeast(350L)
                            val fadeInMs = cfSec * 550L
                            fadeJob?.cancel()
                            fadeJob = viewModelScope.launch {
                                val steps = 14
                                val stepMs = (fadeOutMs / steps).coerceAtLeast(25L)
                                for (s in 1..steps) {
                                    ensureActive()
                                    if (!ctrl.isPlaying) {
                                        try { ctrl.volume = 1.0f } catch (_: Exception) { }
                                        crossfadeTriggered = false
                                        return@launch
                                    }
                                    val t = s.toDouble() / steps
                                    val vol = (0.06 + 0.94 * 0.5 * (1.0 + kotlin.math.cos(kotlin.math.PI * t))).toFloat()
                                    try { ctrl.volume = vol } catch (_: Exception) { }
                                    delay(stepMs)
                                }
                                if (_uiState.value.queueIndex + 1 == nextIdx && ctrl.isPlaying) {
                                    playQueueIndex(nextIdx, preferHls = false, fadeInMs = fadeInMs)
                                } else {
                                    try { ctrl.volume = 1.0f } catch (_: Exception) { }
                                }
                            }
                        }
                    }
                }
                tickCount++
                if (tickCount % 4 == 0) {
                    val rem = _uiState.value.sleepRemainingSec
                    if (rem > 0) {
                        val nextRem = rem - 1
                        if (nextRem <= 0) {
                            ctrl?.pause()
                            _uiState.update { it.copy(sleepRemainingSec = 0) }
                            showToast("Таймер сна: воспроизведение остановлено", false)
                        } else {
                            _uiState.update { it.copy(sleepRemainingSec = nextRem) }
                        }
                    }
                }
                if (tickCount % 24 == 0) {
                    saveSessionSnapshot()
                }
            }
        }
    }

    private fun restoreLastSession() {
        val s = _uiState.value.settings
        if (s.lastQueue.isNotEmpty()) {
            val idx = s.lastQueueIndex.coerceIn(0, s.lastQueue.size - 1)
            pendingResumeSeekSec = if (s.lastPositionSeconds > 2.0) s.lastPositionSeconds else -1.0
            _uiState.update {
                it.copy(
                    queue = s.lastQueue,
                    queueIndex = idx,
                    isInfiniteMix = s.lastIsInfiniteMix,
                    activeMixPlaylistId = s.lastMixPlaylistId,
                    positionSec = s.lastPositionSeconds.coerceAtLeast(0.0),
                    durationSec = s.lastQueue[idx].durationSeconds.toDouble()
                )
            }
            s.lastQueue[idx].videoId.takeIf { it.isNotEmpty() }?.let { vid ->
                viewModelScope.launch {
                    coverCache.loadCover(vid, s.lastQueue[idx].thumbnailUrl)?.let { bmp ->
                        _uiState.update { if (it.currentTrack?.videoId == vid) it.copy(currentCover = bmp) else it }
                    }
                }
            }
        }
    }

    fun loadMixesAndPlaylists() {
        viewModelScope.launch {
            _uiState.update { it.copy(loadingMixes = true) }
            val mixes = mutableListOf<MixCard>()
            val pls = mutableListOf<MixCard>()
            if (auth.isAuthenticated) {
                try {
                    mixes.addAll(yt.getHomeMixes())
                } catch (_: Exception) {
                }
                try {
                    pls.addAll(yt.getUserPlaylists())
                } catch (_: Exception) {
                }
            }
            if (mixes.isEmpty()) {
                mixes.addAll(yt.getStarterMixes())
            }
            _uiState.update {
                it.copy(
                    mixes = mixes,
                    userPlaylists = pls,
                    isAuthenticated = auth.isAuthenticated,
                    isSessionExpired = auth.isSessionExpired,
                    cookieCount = auth.cookieCount,
                    loadingMixes = false
                )
            }
            if (auth.isAuthenticated && auth.isSessionExpired) {
                showToast("Сессия YouTube истекла — обнови вход в Настройках", true)
            } else if (auth.isAuthenticated && !auth.isSessionExpired) {
                syncYouTubeFavorites(force = true)
            }
        }
    }

    fun syncYouTubeFavoritesIfStale() {
        if (!auth.isAuthenticated || auth.isSessionExpired) return
        if (System.currentTimeMillis() - lastYtFavSyncMs < 25_000L) return
        syncYouTubeFavorites(force = false)
    }

    private fun migrateLegacyLlFavoritesIfNeeded() {
        val cur = _uiState.value.settings
        if (cur.favoritesSyncVersion >= 2) return
        val oldSynced = cur.syncedYtLikeIds.toHashSet()
        val cleaned = if (oldSynced.isNotEmpty()) {
            cur.savedTracks.filterNot { it.source == "yt" && it.videoId.isNotEmpty() && oldSynced.contains(it.videoId) }
        } else cur.savedTracks
        val removed = cur.savedTracks.size - cleaned.size
        updateSettings {
            it.copy(
                savedTracks = cleaned,
                syncedYtLikeIds = emptyList(),
                favoritesPlaylistId = "",
                favoritesSyncVersion = 2
            )
        }
        if (removed > 0) {
            showToast("Очищено $removed случайных видео YouTube из Избранного", false)
        }
    }

    private fun syncYouTubeFavorites(force: Boolean) {
        migrateLegacyLlFavoritesIfNeeded()
        if (ytFavSyncRunning || !auth.isAuthenticated || auth.isSessionExpired) return
        if (!force && System.currentTimeMillis() - lastYtFavSyncMs < 25_000L) return
        ytFavSyncRunning = true
        viewModelScope.launch {
            try {
                var pid = _uiState.value.settings.favoritesPlaylistId
                if (pid.isEmpty() || pid.equals("LL", ignoreCase = true)) {
                    pid = yt.findOrCreateFavoritesPlaylist()
                    if (pid.isEmpty()) return@launch
                    updateSettings { it.copy(favoritesPlaylistId = pid) }
                }

                val remoteLiked = yt.getPlaylistTracks(pid).filter {
                    it.videoId.isNotEmpty() && it.title.isNotBlank() && !it.title.trim().equals(it.videoId.trim(), ignoreCase = false)
                }
                lastYtFavSyncMs = System.currentTimeMillis()

                val remoteIds = remoteLiked.map { it.videoId }.toHashSet()
                val curSettings = _uiState.value.settings
                val localById = curSettings.savedTracks
                    .filter { it.videoId.isNotEmpty() }
                    .associateBy { it.videoId }
                val prevSynced = curSettings.syncedYtLikeIds.toHashSet()

                val merged = mutableListOf<TrackItem>()
                val seen = HashSet<String>()
                val toPush = mutableListOf<String>()
                var addedCount = 0
                var removedCount = 0

                // 1. Remote tracks from private EyePlayer Favorites playlist
                for (rt in remoteLiked) {
                    if (!seen.add(rt.videoId)) continue
                    val existing = localById[rt.videoId]
                    if (existing != null) {
                        merged.add(
                            existing.copy(
                                title = existing.title.ifBlank { rt.title },
                                author = existing.author.ifBlank { rt.author },
                                durationSeconds = if (existing.durationSeconds > 0) existing.durationSeconds else rt.durationSeconds,
                                durationText = if (existing.durationSeconds > 0) existing.durationText else rt.durationText
                            )
                        )
                    } else {
                        merged.add(rt.copy(source = "yt"))
                        addedCount++
                    }
                }

                // 2. Keep SC/local; push local YT tracks up; remove previously-synced tracks deleted elsewhere
                for (lt in curSettings.savedTracks) {
                    if (lt.videoId.isEmpty() || lt.source != "yt") {
                        merged.add(lt)
                        continue
                    }
                    if (seen.contains(lt.videoId)) continue
                    if (prevSynced.contains(lt.videoId)) {
                        removedCount++
                        continue
                    }
                    seen.add(lt.videoId)
                    merged.add(lt)
                    toPush.add(lt.videoId)
                }

                val nextSynced = remoteIds.toMutableSet()
                for (vid in toPush) {
                    if (yt.addVideoToPlaylist(pid, vid)) {
                        nextSynced.add(vid)
                    }
                }

                val syncedChanged = prevSynced != nextSynced
                val listChanged = addedCount > 0 || removedCount > 0
                if (listChanged || syncedChanged) {
                    updateSettings {
                        it.copy(
                            savedTracks = if (listChanged) merged else it.savedTracks,
                            syncedYtLikeIds = nextSynced.toList()
                        )
                    }
                }
                if (listChanged) {
                    val diff = when {
                        addedCount > 0 && removedCount > 0 -> "+$addedCount, -$removedCount"
                        addedCount > 0 -> "+$addedCount"
                        else -> "-$removedCount"
                    }
                    showToast("Избранное EyePlayer синхронизировано ($diff)", false)
                }
            } catch (_: Exception) {
            } finally {
                ytFavSyncRunning = false
            }
        }
    }

    fun onWebViewLoginSuccess(cookieStr: String, authUser: String, pageId: String) {
        if (auth.importFromWebView(cookieStr, authUser, pageId)) {
            _uiState.update {
                it.copy(
                    isAuthenticated = auth.isAuthenticated,
                    isSessionExpired = false,
                    cookieCount = auth.cookieCount
                )
            }
            showToast("Аккаунт YouTube подключён!", false)
            loadMixesAndPlaylists()
        } else {
            showToast("Не удалось получить cookies YouTube", true)
        }
    }

    fun logoutYouTube() {
        auth.clear()
        _uiState.update {
            it.copy(
                isAuthenticated = false,
                isSessionExpired = false,
                cookieCount = 0,
                userPlaylists = emptyList(),
                mixes = yt.getStarterMixes()
            )
        }
        showToast("Вышли из аккаунта YouTube", false)
    }

    fun cancelSearch() {
        searchJob?.cancel()
        _uiState.update { it.copy(isSearching = false) }
    }

    fun clearSearch() {
        searchJob?.cancel()
        _uiState.update { it.copy(isSearching = false, searchTracks = emptyList()) }
    }

    fun setSearchSource(source: String) {
        val clean = source.takeIf { it in setOf("sc","yt") } ?: "all"
        _uiState.update { it.copy(searchSource = clean) }
    }

    fun searchOrUrl(rawQuery: String, onOpenQueue: () -> Unit = {}) {
        val query = rawQuery.trim()
        if (query.isEmpty()) return
        searchJob?.cancel()
        searchJob = viewModelScope.launch {
            _uiState.update { it.copy(isSearching = true) }
            try {
                if (YouTubeService.looksLikeYouTubeUrl(query)) {
                    showToast(if (SoundCloudService.looksLikeSoundCloudUrl(query)) "Загружаем SoundCloud..." else "Загружаем ссылку YouTube...", false)
                    val res = yt.resolveUrl(query)
                    ensureActive()
                    if (res.tracks.isNotEmpty()) {
                        startQueue(res.tracks, res.startIndex, res.isMix, res.activePlaylistId)
                        onOpenQueue()
                        showToast(res.statusText, false)
                    } else {
                        showToast(res.statusText.ifEmpty { "Ссылка не распознана" }, true)
                    }
                    return@launch
                }

                val forcedSc = query.startsWith("sc ", true) || query.startsWith("ск ", true)
                val forcedYt = query.startsWith("yt ", true) || query.startsWith("ют ", true)
                val term = if (forcedSc || forcedYt) query.drop(3).trim() else query
                val mode = when {
                    forcedSc -> "sc"
                    forcedYt -> "yt"
                    else -> _uiState.value.searchSource
                }
                val left = async { if (mode == "sc") emptyList() else findTracks(term, false) }
                val right = async { if (mode == "yt") emptyList() else findTracks(term, true) }
                if (mode == "all") {
                    launch {
                        val fast = left.await()
                        if (fast.isNotEmpty() && !right.isCompleted) {
                            _uiState.update { it.copy(searchTracks = fast) }
                        }
                    }
                    launch {
                        val fast = right.await()
                        if (fast.isNotEmpty() && !left.isCompleted) {
                            _uiState.update { it.copy(searchTracks = fast) }
                        }
                    }
                }
                val a = left.await()
                val b = right.await()
                ensureActive()
                val tracks = buildList {
                    repeat(maxOf(a.size, b.size)) { i ->
                        a.getOrNull(i)?.let { add(it) }
                        b.getOrNull(i)?.let { add(it) }
                    }
                }
                _uiState.update { it.copy(searchTracks = tracks) }
                if (tracks.isEmpty()) showToast("Ничего не найдено", true)
            } catch (e: Exception) {
                if (e !is CancellationException) showToast("Ошибка: ${e.message}", true)
            } finally {
                _uiState.update { it.copy(isSearching = false) }
            }
        }
    }

    private suspend fun findTracks(query: String, sc: Boolean): List<TrackItem> = try {
        withTimeoutOrNull(5500L) {
            if (sc) SoundCloudService.search(query) else yt.search(query).tracks
        } ?: emptyList()
    } catch (e: CancellationException) {
        throw e
    } catch (_: Exception) { emptyList() }

    fun activateMixCard(card: MixCard, onOpenQueue: () -> Unit = {}) {
        viewModelScope.launch {
            showToast("Запускаем: ${card.title}", false)
            try {
                if (card.category == "starter") {
                    val bundle = yt.search(card.seedVideoId)
                    if (bundle.tracks.isNotEmpty()) {
                        val seed = bundle.tracks[0]
                        val mixTracks = yt.getMix(seed.videoId, "RD${seed.videoId}")
                        if (mixTracks.isNotEmpty()) startQueue(mixTracks, 0, true, "RD${seed.videoId}")
                        else startQueue(bundle.tracks, 0, false, "")
                        onOpenQueue()
                    } else {
                        showToast("Не удалось найти треки для микса", true)
                    }
                    return@launch
                }
                if (card.playlistId.startsWith("RD", ignoreCase = true)) {
                    val mixTracks = yt.getMix(card.seedVideoId, card.playlistId)
                    if (mixTracks.isNotEmpty()) {
                        startQueue(mixTracks, 0, true, card.playlistId)
                        onOpenQueue()
                    } else {
                        showToast(
                            if (auth.isSessionExpired) "Сессия истекла — обнови вход в Настройках"
                            else "Джем пуст — проверь подключение аккаунта",
                            true
                        )
                    }
                    return@launch
                }
                if (card.playlistId.isNotEmpty()) {
                    val plTracks = yt.getPlaylistTracks(card.playlistId)
                    if (plTracks.isNotEmpty()) {
                        startQueue(plTracks, 0, false, card.playlistId)
                        onOpenQueue()
                    } else {
                        showToast("Плейлист пуст или недоступен", true)
                    }
                }
            } catch (e: Exception) {
                showToast("Ошибка: ${e.message}", true)
            }
        }
    }

    fun startJamFromTrack(track: TrackItem, onOpenQueue: () -> Unit = {}) {
        if (track.videoId.isEmpty()) return
        viewModelScope.launch {
            showToast("Джем от: ${track.title}", false)
            try {
                var mixId = ""
                var related: List<TrackItem> = emptyList()
                if (track.source == "sc") {
                    related = try {
                        SoundCloudService.related(track.videoId).filter { it.videoId != track.videoId }
                    } catch (_: Exception) { emptyList() }
                }
                if (related.isEmpty()) {
                    val seed = if (track.source == "yt") track else
                        findTracks("${track.author} ${track.title}", false).firstOrNull()
                    if (seed != null) {
                        mixId = "RD${seed.videoId}"
                        related = yt.getMix(seed.videoId, mixId).filter { it.videoId != track.videoId }
                    }
                }
                if (related.isEmpty()) {
                    showToast("Не нашёл похожих треков для джема", true)
                    return@launch
                }
                val mixTracks = listOf(track) + related
                val st = _uiState.value
                val samePlaying = st.currentTrack?.videoId == track.videoId && (st.isPlaying || st.isBuffering)
                if (samePlaying) {
                    _uiState.update {
                        it.copy(
                            queue = mixTracks,
                            queueIndex = 0,
                            isInfiniteMix = mixId.isNotEmpty(),
                            activeMixPlaylistId = mixId
                        )
                    }
                    saveSessionSnapshot()
                    showToast("Джем собран (${mixTracks.size} треков)", false)
                } else {
                    startQueue(mixTracks, 0, mixId.isNotEmpty(), mixId)
                }
                onOpenQueue()
            } catch (e: Exception) {
                showToast("Ошибка джема: ${e.message}", true)
            }
        }
    }

    fun startPersonalJam(onOpenQueue: () -> Unit = {}) {
        viewModelScope.launch {
            showToast("Запускаем бесконечный джем...", false)
            val card = _uiState.value.mixes.firstOrNull { it.playlistId == "RDMM" } ?: _uiState.value.mixes.firstOrNull()
            if (card != null) {
                activateMixCard(card, onOpenQueue)
            } else {
                val cur = _uiState.value.currentTrack
                if (cur != null && cur.videoId.isNotEmpty()) startJamFromTrack(cur, onOpenQueue)
            }
        }
    }

    fun startQueue(tracks: List<TrackItem>, startIndex: Int, isInfiniteMix: Boolean, mixPlaylistId: String) {
        if (tracks.isEmpty()) return
        val idx = startIndex.coerceIn(0, tracks.size - 1)
        pendingResumeSeekSec = -1.0
        _uiState.update {
            it.copy(
                queue = tracks.toList(),
                queueIndex = idx,
                isInfiniteMix = isInfiniteMix,
                activeMixPlaylistId = mixPlaylistId
            )
        }
        playQueueIndex(idx)
    }

    private fun logPlaybackError(videoId: String, stage: String, message: String) {
        Log.w("FrostEye", "[$stage] videoId=$videoId err=$message")
        try {
            val ts = SimpleDateFormat("yyyy-MM-dd HH:mm:ss", Locale.US).format(Date())
            val detail = buildString {
                appendLine("Timestamp: $ts")
                appendLine("VideoId: $videoId")
                appendLine("Stage: $stage")
                appendLine("Message: $message")
                val attempts = yt.lastResolveError
                if (attempts.isNotEmpty()) {
                    appendLine("Attempts: $attempts")
                }
            }
            File(getApplication<Application>().filesDir, "last_playback_error.log").writeText(detail)
        } catch (_: Exception) {
        }
    }

    private fun recover(track: TrackItem) {
        if (_uiState.value.currentTrack != track) return
        startWatch?.cancel()
        playJob?.cancel()
        playJob = viewModelScope.launch {
            if (!usedAlternative && track.source != "local") {
                usedAlternative = true
                val other = findTracks("${track.author} ${track.title}", track.source == "yt").firstOrNull {
                    track.durationSeconds <= 0 || it.durationSeconds <= 0 ||
                        kotlin.math.abs(it.durationSeconds - track.durationSeconds) <= 20
                }
                ensureActive()
                val st = _uiState.value
                if (st.currentTrack != track) return@launch
                if (other != null) {
                    _uiState.update { it.copy(queue = it.queue.toMutableList().apply { set(st.queueIndex, other) }) }
                    showToast("Другой источник · ${other.source.uppercase()}", false)
                    playQueueIndex(st.queueIndex, alternative = true)
                    return@launch
                }
            }
            val st = _uiState.value
            pendingResumeSeekSec = -1.0
            consecutiveFailures++
            val nextIdx = st.queueIndex + 1
            val nextTrack = st.queue.getOrNull(nextIdx)
            val nextIsLocalOrCached = nextTrack != null && (nextTrack.hasLocalSource() || diskCache.getCachedFile(nextTrack.videoId, nextTrack.durationSeconds) != null)
            if (nextTrack != null && (consecutiveFailures < 3 || nextIsLocalOrCached)) {
                playQueueIndex(nextIdx)
            } else {
                consecutiveFailures = 0
                _uiState.update { it.copy(isBuffering = false, isPlaying = false) }
                showToast("Не удалось воспроизвести трек (проверь сеть)", true)
            }
        }
    }

    fun playQueueIndex(
        index: Int,
        preferHls: Boolean = false,
        fadeInMs: Long = 0L,
        alternative: Boolean = false,
        bypassDiskCache: Boolean = false
    ) {
        val st = _uiState.value
        val track = st.queue.getOrNull(index) ?: return

        val prevTrackId = st.currentTrack?.videoId.orEmpty()
        val prevTrackDur = st.currentTrack?.durationSeconds ?: 0
        if (prevTrackId.isNotEmpty() && prevTrackId != track.videoId) {
            lastPlayedVideoId = prevTrackId
            recentPinnedIds.remove(prevTrackId)
            recentPinnedIds.addFirst(prevTrackId)
            while (recentPinnedIds.size > 7) recentPinnedIds.removeLast()
            saveLongTrackPosition(prevTrackId, st.positionSec, prevTrackDur.toDouble())
        }
        diskCache.setPinnedTracks(track.videoId, recentPinnedIds)

        if (index != st.queueIndex) {
            val savedLong = if (track.durationSeconds >= 600 && track.videoId.isNotEmpty()) {
                st.settings.longTrackPositions[track.videoId] ?: 0.0
            } else 0.0
            pendingResumeSeekSec = if (savedLong >= 15.0 && savedLong < track.durationSeconds - 30.0) {
                showToast("Продолжаем с ${YouTubeService.formatSeconds(savedLong.toInt())}", false)
                savedLong
            } else -1.0
        }
        startWatch?.cancel()
        prefetchJob?.cancel()
        diskCache.cancelActivePrefetch()
        usedAlternative = alternative
        if (!preferHls && !bypassDiskCache) retriedTrackKey = ""
        // Use pause() instead of stop()+clearMediaItems() when switching tracks so Android keeps
        // the notification shade / MediaSession alive smoothly without flickering away!
        mediaController?.pause()
        fadeJob?.cancel()
        crossfadeTriggered = false
        playJob?.cancel()
        _uiState.update {
            it.copy(
                queueIndex = index,
                isBuffering = true,
                positionSec = if (pendingResumeSeekSec > 1.0) pendingResumeSeekSec else 0.0,
                durationSec = track.durationSeconds.toDouble(),
                bufferedSec = 0.0,
                currentCover = coverCache.getCached(track.videoId)
            )
        }

        recordHistory(track)
        saveSessionSnapshot()
        refreshLyricsForCurrentTrack()

        if (track.source != "local" && track.videoId.isNotEmpty()) {
            viewModelScope.launch {
                coverCache.loadCover(track.videoId, track.thumbnailUrl)?.let { bmp ->
                    if (_uiState.value.currentTrack == track) {
                        _uiState.update { it.copy(currentCover = bmp) }
                    }
                }
            }
        }

        playJob = viewModelScope.launch {
            try {
                var isHlsStream = false
                val isLongTrack = track.durationSeconds > 900
                val cachedDiskFile = if (!bypassDiskCache && !track.hasLocalSource() && track.videoId.isNotEmpty() && !isLongTrack) {
                    diskCache.getCachedFile(track.videoId, track.durationSeconds)
                } else null
                playingFromDiskCache = cachedDiskFile != null
                val mediaUri: Uri = when {
                    track.contentUri.isNotEmpty() -> Uri.parse(track.contentUri)
                    track.localPath.isNotEmpty() && File(track.localPath).exists() -> Uri.fromFile(File(track.localPath))
                    cachedDiskFile != null -> Uri.fromFile(cachedDiskFile)
                    else -> {
                        if (track.source == "local") throw IllegalStateException("Файл остался на ПК")
                        // Always prefer direct progressive 512KB-chunked audio (ANDROID_VR / IOS) for ALL tracks
                        // (2-3 min and 30 min alike) to avoid HLS 2-5s segment stall loops; fall back to HLS only on retry.
                        val useHls = preferHls
                        val resolved = yt.resolveAudioUrl(track.videoId, allowHls = useHls, preferHls = useHls)
                        ensureActive()
                        isHlsStream = resolved.isHls
                        FrostPlaybackService.activeService?.updateStreamOptions(resolved.userAgent, resolved.useChunkedRange)
                        Uri.parse(resolved.url)
                    }
                }

                ensureActive()
                val metaBuilder = MediaMetadata.Builder()
                    .setTitle(track.title)
                    .setArtist(track.author)
                if (track.thumbnailUrl.isNotBlank()) metaBuilder.setArtworkUri(Uri.parse(track.thumbnailUrl))

                val itemBuilder = MediaItem.Builder()
                    .setUri(mediaUri)
                    .setMediaId(track.uniqueKey())
                    .setMediaMetadata(metaBuilder.build())
                if (isHlsStream) {
                    itemBuilder.setMimeType(MimeTypes.APPLICATION_M3U8)
                }
                val mediaItem = itemBuilder.build()

                val ctrl = mediaController
                if (ctrl == null) {
                    _uiState.update { it.copy(isBuffering = false) }
                    showToast("Плеер ещё запускается...", true)
                    return@launch
                }

                ctrl.setMediaItem(mediaItem)
                ctrl.volume = if (fadeInMs > 0L) 0.06f else 1.0f
                ctrl.prepare()
                ctrl.play()

                if (track.source in listOf("yt", "sc") && !track.hasLocalSource() && !playingFromDiskCache) {
                    startWatch?.cancel()
                    // Progress-aware watchdog: never kill a long track (e.g. 30 min) while bytes are actively buffering!
                    val stallLimitMs = when {
                        track.source == "sc" -> 12_000L
                        isLongTrack -> 20_000L
                        preferHls -> 12_000L
                        else -> 16_000L
                    }
                    val totalLimitMs = if (isLongTrack) 45_000L else 30_000L
                    startWatch = viewModelScope.launch {
                        val startedAt = System.currentTimeMillis()
                        var lastProgressAt = startedAt
                        var lastBufferedMs = 0L
                        while (true) {
                            delay(2_000L)
                            val c = mediaController
                            if (_uiState.value.currentTrack != track || c == null || !c.playWhenReady) return@launch
                            if (c.isPlaying || (c.playbackState == Player.STATE_READY && c.currentPosition > 0L)) return@launch

                            val now = System.currentTimeMillis()
                            val bufNow = c.bufferedPosition.coerceAtLeast(0L)
                            if (bufNow > lastBufferedMs + 500L) {
                                lastBufferedMs = bufNow
                                lastProgressAt = now
                            }
                            if (now - lastProgressAt >= stallLimitMs || now - startedAt >= totalLimitMs) {
                                logPlaybackError(track.videoId, "buffering-timeout", "Поток завис (buf=${bufNow}ms, ${track.source}, long=$isLongTrack)")
                                if (track.source == "sc" && !usedAlternative) {
                                    showToast("SoundCloud завис · ищу на YouTube", true)
                                }
                                recover(track)
                                return@launch
                            }
                        }
                    }
                }

                if (fadeInMs > 0L) {
                    fadeJob?.cancel()
                    fadeJob = viewModelScope.launch {
                        val steps = 14
                        val stepMs = (fadeInMs / steps).coerceAtLeast(25L)
                        for (s in 1..steps) {
                            val t = s.toDouble() / steps
                            val vol = (0.06 + 0.94 * 0.5 * (1.0 - kotlin.math.cos(kotlin.math.PI * t))).toFloat()
                            try { ctrl.volume = vol } catch (_: Exception) { }
                            delay(stepMs)
                        }
                        try { ctrl.volume = 1.0f } catch (_: Exception) { }
                    }
                }

                applyFxToService()

                // Immediately warm URLs (tiny ~15KB JSON, zero audio bandwidth impact!) for next 2 tracks
                // so tapping Next or auto-advancing skips InnerTube resolve completely (even on >10 min mixes!)
                viewModelScope.launch(Dispatchers.IO) {
                    val qNow = _uiState.value.queue
                    for (offset in 1..2) {
                        val next = qNow.getOrNull(index + offset) ?: continue
                        if (next.source == "yt" && !next.hasLocalSource() && next.videoId.isNotEmpty()) {
                            yt.prefetchAudioUrl(next.videoId)
                        }
                    }
                }

                prefetchJob = viewModelScope.launch(Dispatchers.IO) {
                    // Wait until playback starts smoothly with a healthy 8s buffer (much faster than old 25s+3s!)
                    // so CURRENT and JUST-PLAYED tracks get safely cached for instant offline replay!
                    var waited = 0
                    while (waited < 30) {
                        ensureActive()
                        val sNow = _uiState.value
                        val ready = sNow.currentTrack == track && sNow.isPlaying && !sNow.isBuffering &&
                            (playingFromDiskCache || sNow.bufferedSec - sNow.positionSec >= 8.0)
                        if (ready) break
                        delay(500L)
                        waited++
                    }
                    delay(800L)
                    if (_uiState.value.currentTrack != track) return@launch
                    val q = _uiState.value.queue
                    val candidates = buildList {
                        // 1. Always cache CURRENT track first (up to 15 min, incl. unknown duration)
                        if (!playingFromDiskCache && track.source != "local" && !track.hasLocalSource() &&
                            track.durationSeconds <= 900) {
                            add(track)
                        }
                        // 2. Also ensure PREVIOUS track in queue stays cached for instant replay without internet
                        val prevTrack = q.getOrNull(index - 1)
                        if (prevTrack != null && prevTrack.source != "local" && !prevTrack.hasLocalSource() &&
                            prevTrack.durationSeconds <= 900 && prevTrack.videoId != track.videoId) {
                            add(prevTrack)
                        }
                        // 3. Cache next 2 upcoming tracks so playback stays uninterrupted on the road
                        var addedNext = 0
                        var offset = 1
                        while (addedNext < 2 && index + offset < q.size && offset <= 5) {
                            val cand = q[index + offset]
                            if (cand.source != "local" && !cand.hasLocalSource() && cand.durationSeconds <= 900) {
                                add(cand)
                                addedNext++
                            }
                            offset++
                        }
                    }
                    for (cand in candidates) {
                        ensureActive()
                        if (cand.videoId.isNotEmpty()) {
                            try {
                                // Update cached badge/size immediately after EACH track finishes!
                                if (diskCache.prefetchTrack(cand, yt)) refreshCacheSize()
                            } catch (e: CancellationException) {
                                throw e
                            } catch (_: Exception) {
                            }
                        }
                    }
                }

                if (_uiState.value.isInfiniteMix && !extendingMix && _uiState.value.queue.size - index <= 3) {
                    extendInfiniteMix()
                }
            } catch (e: Exception) {
                if (e !is CancellationException) {
                    ensureActive()
                    val msg = e.message?.take(80).orEmpty().ifEmpty { "нет потока" }
                    logPlaybackError(track.videoId, "resolve", e.message ?: e.javaClass.simpleName)
                    if (track.source == "yt" && !alternative) {
                        showToast("YouTube: $msg · ищу на SoundCloud", true)
                    }
                    recover(track)
                }
            }
        }
    }

    private fun extendInfiniteMix() {
        val st = _uiState.value
        val tail = st.queue.lastOrNull() ?: return
        if (tail.source != "yt" || tail.videoId.isEmpty()) return
        extendingMix = true
        viewModelScope.launch {
            try {
                val pid = st.activeMixPlaylistId.ifEmpty { "RD${tail.videoId}" }
                val more = yt.getMix(tail.videoId, pid)
                if (_uiState.value.queue.lastOrNull() != tail) return@launch
                val existing = st.queue.mapNotNull { it.videoId.takeIf { v -> v.isNotEmpty() } }.toHashSet()
                val added = more.filter { it.videoId.isNotEmpty() && existing.add(it.videoId) }
                if (added.isNotEmpty()) {
                    _uiState.update { it.copy(queue = it.queue + added) }
                    saveSessionSnapshot()
                }
            } catch (_: Exception) {
            } finally {
                extendingMix = false
            }
        }
    }

    private fun handleTrackEnded() {
        val st = _uiState.value
        st.currentTrack?.let { cur ->
            if (cur.videoId.isNotEmpty() && st.durationSec >= 600.0) {
                saveLongTrackPosition(cur.videoId, 0.0, st.durationSec)
            }
        }
        if (st.sleepAfterTrack) {
            _uiState.update { it.copy(sleepAfterTrack = false, isPlaying = false) }
            showToast("Таймер сна: трек завершён", false)
            return
        }
        if (st.repeatMode == 2 && st.queueIndex >= 0) {
            playQueueIndex(st.queueIndex)
        } else if (st.queueIndex + 1 < st.queue.size) {
            playQueueIndex(st.queueIndex + 1)
        } else if (st.repeatMode == 1 && st.queue.isNotEmpty()) {
            playQueueIndex(0)
        } else {
            _uiState.update { it.copy(isPlaying = false) }
        }
    }

    fun togglePlayPause() {
        val ctrl = mediaController
        val st = _uiState.value
        if (ctrl == null) return
        fadeJob?.cancel()
        crossfadeTriggered = false
        try { ctrl.volume = 1.0f } catch (_: Exception) { }
        if (st.queueIndex >= 0 && ctrl.currentMediaItem == null) {
            playQueueIndex(st.queueIndex)
            return
        }
        if (ctrl.isPlaying) ctrl.pause() else ctrl.play()
    }

    fun playNext() {
        val st = _uiState.value
        if (st.queue.isEmpty()) return
        val next = st.queueIndex + 1
        if (next < st.queue.size) {
            playQueueIndex(next)
        } else if (st.repeatMode != 0) {
            playQueueIndex(0)
        } else {
            showToast("Очередь закончилась", false)
        }
    }

    fun playPrevious() {
        val st = _uiState.value
        if (st.queue.isEmpty()) return
        val ctrl = mediaController
        if (ctrl != null && ctrl.currentMediaItem?.mediaId == st.currentTrack?.uniqueKey() && ctrl.currentPosition > 4000L) {
            ctrl.seekTo(0L)
            return
        }
        val prev = if (st.queueIndex > 0) st.queueIndex - 1 else if (st.repeatMode == 1) st.queue.lastIndex else 0
        playQueueIndex(prev)
    }

    fun seekToSeconds(sec: Double) {
        val targetMs = (sec.coerceAtLeast(0.0) * 1000.0).toLong()
        mediaController?.seekTo(targetMs)
        _uiState.update { it.copy(positionSec = sec.coerceAtLeast(0.0)) }
    }

    fun toggleLoop() {
        val next = (_uiState.value.repeatMode + 1) % 3
        _uiState.update { it.copy(repeatMode = next) }
        updateSettings { it.copy(repeatMode = next) }
        val msg = when (next) {
            1 -> "Повтор плейлиста включён"
            2 -> "Повтор трека включён"
            else -> "Повтор выключен"
        }
        showToast(msg, false)
    }

    fun shuffleQueue() {
        val st = _uiState.value
        if (st.queue.size <= 1) return
        val cur = st.currentTrack
        val rest = st.queue.filterIndexed { i, _ -> i != st.queueIndex }.shuffled()
        val updated = if (cur != null) listOf(cur) + rest else rest
        _uiState.update { it.copy(queue = updated, queueIndex = if (cur != null) 0 else -1) }
        saveSessionSnapshot()
        showToast("Очередь перемешана", false)
    }

    fun clearQueue() {
        startWatch?.cancel()
        prefetchJob?.cancel()
        diskCache.cancelActivePrefetch()
        playJob?.cancel()
        fadeJob?.cancel()
        crossfadeTriggered = false
        try { mediaController?.volume = 1.0f } catch (_: Exception) { }
        // Use pause() instead of stop()+clearMediaItems() when switching tracks so Android keeps
        // the notification shade / MediaSession alive smoothly without flickering away!
        mediaController?.pause()
        pendingResumeSeekSec = -1.0
        _uiState.update { it.copy(currentCover = null, isBuffering = false, bufferedSec = 0.0, queue = emptyList(), queueIndex = -1, isPlaying = false, positionSec = 0.0, durationSec = 0.0) }
        saveSessionSnapshot()
    }

    fun addTrackNext(track: TrackItem) {
        val st = _uiState.value
        val insertAt = if (st.queueIndex in st.queue.indices) st.queueIndex + 1 else st.queue.size
        val mutable = st.queue.toMutableList()
        mutable.add(insertAt, track)
        _uiState.update { it.copy(queue = mutable) }
        saveSessionSnapshot()
        showToast("Добавлено следующим", false)
    }

    fun addTrackEnd(track: TrackItem) {
        val mutable = _uiState.value.queue.toMutableList()
        mutable.add(track)
        _uiState.update { it.copy(queue = mutable) }
        saveSessionSnapshot()
        showToast("Добавлено в очередь", false)
    }

    fun removeTrackFromQueue(index: Int) {
        val st = _uiState.value
        if (index !in st.queue.indices) return
        val wasCurrent = index == st.queueIndex
        val mutable = st.queue.toMutableList()
        mutable.removeAt(index)
        var newIdx = st.queueIndex
        if (index < newIdx) newIdx--
        else if (wasCurrent) {
            if (mutable.isEmpty()) newIdx = -1
            else newIdx = newIdx.coerceAtMost(mutable.size - 1)
        }
        _uiState.update { it.copy(queue = mutable, queueIndex = newIdx) }
        if (wasCurrent) {
            if (newIdx >= 0) playQueueIndex(newIdx)
            else clearQueue()
        }
        saveSessionSnapshot()
    }

    fun toggleFavoriteTrack(track: TrackItem) {
        val key = track.uniqueKey()
        val cur = _uiState.value.settings.savedTracks.toMutableList()
        val idx = cur.indexOfFirst { it.uniqueKey() == key }
        val added = idx < 0
        if (idx >= 0) cur.removeAt(idx) else cur.add(0, track)
        updateSettings { it.copy(savedTracks = cur) }
        showToast(if (added) "Добавлено в избранное" else "Убрано из избранного", false)
        if (auth.isAuthenticated && track.source == "yt" && track.videoId.isNotEmpty()) {
            val vid = track.videoId
            viewModelScope.launch {
                var pid = _uiState.value.settings.favoritesPlaylistId
                if (pid.isEmpty() || pid.equals("LL", ignoreCase = true)) {
                    pid = yt.findOrCreateFavoritesPlaylist()
                }
                val ok = if (pid.isNotEmpty()) {
                    if (added) yt.addVideoToPlaylist(pid, vid) else yt.removeVideoFromPlaylist(pid, vid)
                } else false
                if (ok) {
                    updateSettings { s ->
                        val next = s.syncedYtLikeIds.toMutableSet()
                        if (added) next.add(vid) else next.remove(vid)
                        s.copy(favoritesPlaylistId = pid, syncedYtLikeIds = next.toList())
                    }
                    showToast(if (added) "Избранное синхронизировано" else "Убрано из избранного (синк)", false)
                }
            }
        }
    }

    fun toggleSavedMix(card: MixCard) {
        val cur = _uiState.value.settings.savedMixes.toMutableList()
        val idx = cur.indexOfFirst { it.id == card.id }
        if (idx >= 0) cur.removeAt(idx) else cur.add(0, card)
        updateSettings { it.copy(savedMixes = cur) }
    }

    fun createLocalPlaylist(name: String, initialTrack: TrackItem? = null) {
        val clean = name.trim()
        if (clean.isEmpty()) return
        val pl = LocalPlaylist(
            id = "pl_${System.currentTimeMillis()}",
            name = clean,
            tracks = if (initialTrack != null) listOf(initialTrack) else emptyList()
        )
        updateSettings { it.copy(localPlaylists = it.localPlaylists + pl) }
        showToast("Плейлист «$clean» создан", false)
    }

    fun addTrackToLocalPlaylist(playlistId: String, track: TrackItem) {
        val updated = _uiState.value.settings.localPlaylists.map { pl ->
            if (pl.id == playlistId) pl.copy(tracks = pl.tracks + track) else pl
        }
        updateSettings { it.copy(localPlaylists = updated) }
        showToast("Добавлено в плейлист", false)
    }

    fun removeTrackFromLocalPlaylist(playlistId: String, trackIndex: Int) {
        val updated = _uiState.value.settings.localPlaylists.map { pl ->
            if (pl.id == playlistId && trackIndex in pl.tracks.indices) {
                pl.copy(tracks = pl.tracks.toMutableList().apply { removeAt(trackIndex) })
            } else pl
        }
        updateSettings { it.copy(localPlaylists = updated) }
        showToast("Удалено из плейлиста", false)
    }

    fun deleteLocalPlaylist(playlistId: String) {
        val updated = _uiState.value.settings.localPlaylists.filterNot { it.id == playlistId }
        updateSettings { it.copy(localPlaylists = updated) }
        showToast("Плейлист удалён", false)
    }

    fun refreshCacheSize() {
        viewModelScope.launch(Dispatchers.IO) {
            val bytes = diskCache.getCacheSizeBytes()
            val count = diskCache.getCachedFileCount()
            val ids = diskCache.getCachedVideoIds()
            _uiState.update { it.copy(cacheSizeBytes = bytes, cacheFileCount = count, cachedVideoIds = ids) }
        }
    }

    fun clearAudioCache() {
        viewModelScope.launch(Dispatchers.IO) {
            diskCache.clearAll()
            _uiState.update { it.copy(cacheSizeBytes = 0L, cacheFileCount = 0, cachedVideoIds = emptySet()) }
            showToast("Аудио-кэш очищен", false)
        }
    }

    fun setShowStartupIntro(enabled: Boolean) = updateSettings { it.copy(showStartupIntro = enabled) }

    private fun saveLongTrackPosition(videoId: String, posSec: Double, durSec: Double) {
        if (videoId.isBlank() || durSec < 600.0) return
        val curMap = _uiState.value.settings.longTrackPositions.toMutableMap()
        if (posSec >= 15.0 && posSec < durSec - 30.0) {
            curMap[videoId] = posSec
        } else {
            curMap.remove(videoId)
        }
        if (curMap != _uiState.value.settings.longTrackPositions) {
            updateSettings { it.copy(longTrackPositions = curMap) }
        }
    }

    fun checkForUpdates(onNewVersion: (url: String, tag: String) -> Unit) {
        if (_uiState.value.checkingUpdate) return
        _uiState.update { it.copy(checkingUpdate = true) }
        viewModelScope.launch {
            val result = withContext(Dispatchers.IO) {
                try {
                    val http = OkHttpClient.Builder()
                        .connectTimeout(6, TimeUnit.SECONDS)
                        .readTimeout(8, TimeUnit.SECONDS)
                        .callTimeout(10, TimeUnit.SECONDS)
                        .build()
                    val req = Request.Builder()
                        .url("https://api.github.com/repos/arimamaxon-max/EyePlayer/releases/latest")
                        .header("User-Agent", "EyePlayer/1.2.0")
                        .header("Accept", "application/vnd.github+json")
                        .build()
                    http.newCall(req).execute().use { resp ->
                        if (!resp.isSuccessful) return@withContext null
                        val obj = JSONObject(resp.body?.string().orEmpty())
                        val tag = obj.optString("tag_name", "").trim()
                        val htmlUrl = obj.optString("html_url", "https://github.com/arimamaxon-max/EyePlayer/releases/latest").trim()
                        if (tag.isNotEmpty()) tag to htmlUrl else null
                    }
                } catch (_: Exception) {
                    null
                }
            }
            _uiState.update { it.copy(checkingUpdate = false) }
            if (result == null) {
                showToast("Не удалось проверить обновления", true)
                return@launch
            }
            val (tag, url) = result
            val remote = tag.removePrefix("v").trim()
            if (isVersionNewer(remote, APP_VERSION)) {
                showToast("Доступна версия $tag!", false)
                onNewVersion(url, tag)
            } else {
                showToast("У тебя последняя версия (v$APP_VERSION)", false)
            }
        }
    }

    private fun isVersionNewer(remote: String, local: String): Boolean {
        val rp = remote.split(".").mapNotNull { it.filter { ch -> ch.isDigit() }.toIntOrNull() }
        val lp = local.split(".").mapNotNull { it.filter { ch -> ch.isDigit() }.toIntOrNull() }
        for (i in 0 until maxOf(rp.size, lp.size)) {
            val rv = rp.getOrElse(i) { 0 }
            val lv = lp.getOrElse(i) { 0 }
            if (rv != lv) return rv > lv
        }
        return false
    }

    fun refreshOfflineTracks(silent: Boolean = false) {
        viewModelScope.launch {
            val scanned = YouTubeService.scanOfflineFolder(getApplication())
            _uiState.update { it.copy(offlineTracks = scanned) }
            if (!silent) showToast("Офлайн-треков: ${scanned.size}", false)
        }
    }

    fun downloadTrackOffline(track: TrackItem) {
        if (track.videoId.isEmpty() || track.source == "local" || track.hasLocalSource()) return
        if (_uiState.value.downloadingIds.contains(track.videoId)) {
            showToast("Трек уже скачивается...", false)
            return
        }
        viewModelScope.launch {
            _uiState.update { it.copy(downloadingIds = it.downloadingIds + track.videoId) }
            showToast("Скачивание: ${track.title}", false)
            try {
                val path = yt.downloadTrackOffline(getApplication(), track)
                val updatedQueue = _uiState.value.queue.map {
                    if (it.videoId == track.videoId) it.copy(localPath = path) else it
                }
                _uiState.update { it.copy(queue = updatedQueue) }
                refreshOfflineTracks(silent = true)
                saveSessionSnapshot()
                showToast("Сохранено в Офлайн: ${track.title}", false)
            } catch (e: Exception) {
                showToast("Ошибка скачивания: ${e.message}", true)
            } finally {
                _uiState.update { it.copy(downloadingIds = it.downloadingIds - track.videoId) }
            }
        }
    }

    fun deleteOfflineFile(track: TrackItem) {
        if (track.localPath.isEmpty()) return
        try {
            File(track.localPath).delete()
            val updatedQueue = _uiState.value.queue.map {
                if (it.localPath == track.localPath) it.copy(localPath = "") else it
            }
            _uiState.update { it.copy(queue = updatedQueue) }
            refreshOfflineTracks(silent = true)
            showToast("Файл удалён", false)
        } catch (e: Exception) {
            showToast("Ошибка удаления: ${e.message}", true)
        }
    }

    fun importLocalUris(uris: List<Uri>, onOpenQueue: () -> Unit = {}) {
        if (uris.isEmpty()) return
        val tracks = uris.map { YouTubeService.createTrackFromUri(getApplication(), it) }
        val st = _uiState.value
        if (st.queue.isEmpty()) {
            startQueue(tracks, 0, false, "")
        } else {
            val startAt = st.queue.size
            _uiState.update { it.copy(queue = st.queue + tracks) }
            playQueueIndex(startAt)
        }
        onOpenQueue()
        showToast("Добавлено файлов: ${tracks.size}", false)
    }

    fun importCookiesFromUri(uri: Uri) {
        viewModelScope.launch {
            try {
                val content = getApplication<Application>().contentResolver.openInputStream(uri)?.use {
                    it.bufferedReader(Charsets.UTF_8).readText()
                }.orEmpty()
                if (auth.importFromNetscapeOrRaw(content)) {
                    _uiState.update {
                        it.copy(
                            isAuthenticated = auth.isAuthenticated,
                            isSessionExpired = false,
                            cookieCount = auth.cookieCount
                        )
                    }
                    showToast("Cookies подключены (${auth.cookieCount})!", false)
                    loadMixesAndPlaylists()
                } else {
                    showToast("В файле не найден SAPISID (нужен cookies.txt YouTube)", true)
                }
            } catch (e: Exception) {
                showToast("Ошибка чтения cookies.txt: ${e.message}", true)
            }
        }
    }

    fun setLyricsOpen(open: Boolean) {
        _uiState.update { it.copy(lyricsOpen = open) }
        if (open) refreshLyricsForCurrentTrack()
    }

    private fun refreshLyricsForCurrentTrack() {
        lyricsJob?.cancel()
        val track = _uiState.value.currentTrack
        if (track == null) {
            _uiState.update { it.copy(lyricsResult = null, lyricsLoading = false) }
            return
        }
        val key = track.uniqueKey()
        lyricsService.tryGetCached(key)?.let { cached ->
            _uiState.update { it.copy(lyricsResult = cached, lyricsLoading = false) }
            return
        }
        if (!_uiState.value.lyricsOpen) {
            _uiState.update { it.copy(lyricsResult = null, lyricsLoading = false) }
            return
        }
        lyricsJob = viewModelScope.launch {
            _uiState.update { it.copy(lyricsLoading = true, lyricsResult = null) }
            val res = lyricsService.getLyrics(track)
            if (_uiState.value.currentTrack?.uniqueKey() == key) {
                _uiState.update { it.copy(lyricsLoading = false, lyricsResult = res) }
            }
        }
    }

    fun setAudioPreset(preset: String) {
        updateSettings { it.copy(audioPreset = preset) }
        applyFxToService()
    }

    fun setPlaybackSpeed(speed: Float) {
        val cur = _uiState.value.settings
        val nextPreset = if (cur.audioPreset == "slowed" || cur.audioPreset == "nightcore") "normal" else cur.audioPreset
        updateSettings { it.copy(audioPreset = nextPreset, playbackSpeed = speed.coerceIn(0.75f, 1.50f)) }
        applyFxToService()
    }

    fun setEqBand(band: Int, gainDb: Float) {
        if (band !in 0..4) return
        val cur = _uiState.value.settings.eqGains.toMutableList()
        while (cur.size < 5) cur.add(0f)
        cur[band] = gainDb.coerceIn(-12f, 12f)
        updateSettings { it.copy(eqGains = cur) }
        applyFxToService()
    }

    fun resetEq() {
        updateSettings { it.copy(eqGains = listOf(0f, 0f, 0f, 0f, 0f)) }
        applyFxToService()
        showToast("Эквалайзер сброшен", false)
    }

    private fun currentAutoGains(): List<Float> {
        val st = _uiState.value
        val p = AutoEq.detect(st.currentTrack?.title, st.currentTrack?.author)
        if (st.autoEqLabel != p.label) {
            _uiState.update { it.copy(autoEqLabel = p.label) }
        }
        return if (st.settings.autoEq) p.gains else listOf(0f, 0f, 0f, 0f, 0f)
    }

    private fun applyFxToService() {
        val s = _uiState.value.settings
        FrostPlaybackService.activeService?.updateFx(
            s.audioPreset,
            s.playbackSpeed,
            s.eqGains,
            currentAutoGains(),
            s.studioSound
        )
    }

    fun setAutoEq(enabled: Boolean) {
        updateSettings { it.copy(autoEq = enabled) }
        applyFxToService()
        showToast(if (enabled) "Auto-EQ: ${_uiState.value.autoEqLabel.ifEmpty { "Balanced" }}" else "Auto-EQ выключен", false)
    }

    fun setStudioSound(enabled: Boolean) {
        updateSettings { it.copy(studioSound = enabled) }
        applyFxToService()
        showToast(if (enabled) "Studio звук включён" else "Studio звук выключен", false)
    }

    fun setCrossfadeSec(sec: Int) {
        val valid = if (sec in listOf(0, 3, 5, 8)) sec else 3
        updateSettings { it.copy(crossfadeSec = valid) }
        showToast(if (valid > 0) "Crossfade: ${valid}с" else "Crossfade выключен", false)
    }

    fun discoverPcOnLan(onResult: (hostPort: String?, pin: String?) -> Unit) {
        viewModelScope.launch {
            val found = withContext(Dispatchers.IO) {
                var sock: DatagramSocket? = null
                try {
                    sock = DatagramSocket(null).apply {
                        reuseAddress = true
                        broadcast = true
                        bind(InetSocketAddress(48721))
                        soTimeout = 10000
                    }
                    val buf = ByteArray(512)
                    val packet = DatagramPacket(buf, buf.size)
                    sock.receive(packet)
                    val text = String(packet.data, 0, packet.length, Charsets.UTF_8).trim()
                    if (text.startsWith("EYESYNC|")) {
                        val parts = text.split("|")
                        if (parts.size >= 4) {
                            "${parts[1]}:${parts[2]}" to parts[3]
                        } else null
                    } else null
                } catch (_: Exception) {
                    null
                } finally {
                    try { sock?.close() } catch (_: Exception) { }
                }
            }
            onResult(found?.first, found?.second)
        }
    }

    fun syncFromPc(hostPortRaw: String, pinRaw: String, onDone: (Boolean, String) -> Unit) {
        val hostPort = hostPortRaw.trim().removePrefix("http://").removePrefix("https://").trimEnd('/')
        val pin = pinRaw.trim()
        if (hostPort.isEmpty() || pin.isEmpty()) {
            onDone(false, "Укажи адрес ПК и 6-значный PIN")
            return
        }
        viewModelScope.launch {
            val res = withContext(Dispatchers.IO) {
                try {
                    val http = OkHttpClient.Builder()
                        .connectTimeout(6, TimeUnit.SECONDS)
                        .readTimeout(10, TimeUnit.SECONDS)
                        .build()
                    val req = Request.Builder()
                        .url("http://$hostPort/sync?pin=$pin")
                        .get()
                        .build()
                    http.newCall(req).execute().use { resp ->
                        val body = resp.body?.string().orEmpty()
                        if (!resp.isSuccessful) {
                            val err = try { JSONObject(body).optString("error", "HTTP ${resp.code}") } catch (_: Exception) { "HTTP ${resp.code}" }
                            return@withContext false to err
                        }
                        val root = JSONObject(body)

                        fun parseTrack(o: JSONObject?): TrackItem? {
                            if (o == null) return null
                            val vid = o.optString("videoId").ifEmpty { o.optString("VideoId") }
                            val title = o.optString("title").ifEmpty { o.optString("Title") }
                            if (vid.isEmpty() && title.isEmpty()) return null
                            return TrackItem(
                                videoId = vid,
                                source = o.optString("Source").ifBlank { o.optString("source").ifBlank {
                                    if (vid.startsWith("sc:")) "sc" else if (vid.startsWith("local:") || vid.isBlank()) "local" else "yt"
                                } },
                                sourceUrl = o.optString("SourceUrl", o.optString("sourceUrl")),
                                thumbnailUrl = o.optString("ThumbnailUrl", o.optString("thumbnailUrl")),
                                title = title.ifEmpty { vid },
                                author = o.optString("author").ifEmpty { o.optString("Author", "YouTube") },
                                durationText = o.optString("durationText").ifEmpty { o.optString("DurationText") },
                                durationSeconds = if (o.has("durationSeconds")) o.optInt("durationSeconds") else o.optInt("DurationSeconds"),
                                playlistId = o.optString("playlistId").ifEmpty { o.optString("PlaylistId") },
                                isMixTrack = o.optBoolean("isMixTrack", o.optBoolean("IsMixTrack", false))
                            )
                        }

                        fun parseTracks(arr: JSONArray?): List<TrackItem> {
                            val list = mutableListOf<TrackItem>()
                            if (arr != null) {
                                for (i in 0 until arr.length()) parseTrack(arr.optJSONObject(i))?.let { list.add(it) }
                            }
                            return list
                        }

                        val newTracks = parseTracks(root.optJSONArray("savedTracks"))
                        val newMixes = mutableListOf<MixCard>()
                        root.optJSONArray("savedMixes")?.let { arr ->
                            for (i in 0 until arr.length()) {
                                val o = arr.optJSONObject(i) ?: continue
                                val id = o.optString("id").ifEmpty { o.optString("Id") }
                                val title = o.optString("title").ifEmpty { o.optString("Title") }
                                if (id.isNotEmpty() || title.isNotEmpty()) {
                                    newMixes.add(
                                        MixCard(
                                            id = id,
                                            title = title,
                                            subtitle = o.optString("subtitle").ifEmpty { o.optString("Subtitle") },
                                            playlistId = o.optString("playlistId").ifEmpty { o.optString("PlaylistId") },
                                            seedVideoId = o.optString("seedVideoId").ifEmpty { o.optString("SeedVideoId") },
                                            category = o.optString("category").ifEmpty { o.optString("Category") }
                                        )
                                    )
                                }
                            }
                        }

                        val newPlaylists = mutableListOf<LocalPlaylist>()
                        root.optJSONArray("localPlaylists")?.let { arr ->
                            for (i in 0 until arr.length()) {
                                val o = arr.optJSONObject(i) ?: continue
                                val id = o.optString("id").ifEmpty { o.optString("Id") }
                                val name = o.optString("name").ifEmpty { o.optString("Name") }
                                val tArr = o.optJSONArray("tracks") ?: o.optJSONArray("Tracks")
                                if (name.isNotEmpty()) {
                                    newPlaylists.add(LocalPlaylist(id.ifEmpty { "pl_$i" }, name, parseTracks(tArr)))
                                }
                            }
                        }

                        val eqList = mutableListOf<Float>()
                        root.optJSONArray("eqGains")?.let { arr ->
                            for (i in 0 until minOf(5, arr.length())) eqList.add(arr.optDouble(i, 0.0).toFloat())
                        }
                        while (eqList.size < 5) eqList.add(0f)

                        val history = parseTracks(root.optJSONArray("playHistory"))
                        withContext(Dispatchers.Main.immediate) {
                            updateSettings { cur ->
                                val mergedTracks = (newTracks + cur.savedTracks).distinctBy { it.uniqueKey() }
                                val mergedMixes = (newMixes + cur.savedMixes).distinctBy { it.id }
                                val mergedPls = (cur.localPlaylists + newPlaylists).groupBy { it.name.trim().lowercase() }
                                    .values.map { group -> group.first().copy(tracks = group.flatMap { it.tracks }.distinctBy { it.uniqueKey() }) }
                                cur.copy(
                                    theme = root.optString("theme", cur.theme),
                                    autoEq = root.optBoolean("autoEq", cur.autoEq),
                                    studioSound = root.optBoolean("studioSound", cur.studioSound),
                                    crossfadeSec = root.optInt("crossfadeSec", cur.crossfadeSec),
                                    eqGains = eqList,
                                    savedTracks = mergedTracks,
                                    playHistory = (history + cur.playHistory).distinctBy { it.uniqueKey() },
                                    savedMixes = mergedMixes,
                                    localPlaylists = mergedPls
                                )
                            }
                        }
                        val summary = buildString {
                            append("Синхронизировано: ${newTracks.size} избр., ${newPlaylists.size} плейлистов")

                        }
                        true to summary
                    }
                } catch (e: Exception) {
                    false to "Не удалось подключиться: ${e.message}"
                }
            }
            if (res.first) {
                applyFxToService()
                _uiState.update {
                    it.copy(
                        isAuthenticated = auth.isAuthenticated,
                        isSessionExpired = auth.isSessionExpired,
                        cookieCount = auth.cookieCount
                    )
                }
                loadMixesAndPlaylists()
                showToast(res.second, false)
            } else {
                showToast(res.second, true)
            }
            onDone(res.first, res.second)
        }
    }

    fun setTheme(theme: String) = updateSettings { it.copy(theme = theme) }
    fun setEyeMode(mode: String) = updateSettings { it.copy(eyeMode = mode) }
    fun setEyeVisualizer(enabled: Boolean) = updateSettings { it.copy(eyeVisualizer = enabled) }

    fun setAutoPauseHeadphones(enabled: Boolean) {
        updateSettings { it.copy(autoPauseHeadphones = enabled) }
        FrostPlaybackService.activeService?.updateBecomingNoisy(enabled)
    }

    fun setSleepTimerMinutes(minutes: Int) {
        _uiState.update { it.copy(sleepAfterTrack = false, sleepRemainingSec = minutes * 60) }
        showToast(if (minutes <= 0) "Таймер сна отключён" else "Таймер сна: $minutes мин", false)
    }

    fun setSleepAfterTrack() {
        _uiState.update { it.copy(sleepAfterTrack = true, sleepRemainingSec = 0) }
        showToast("Пауза после текущего трека", false)
    }

    fun clearToast() {
        _uiState.update { it.copy(toastMessage = null) }
    }

    fun showToast(message: String, isError: Boolean) {
        toastJob?.cancel()
        _uiState.update { it.copy(toastMessage = message, toastIsError = isError) }
        toastJob = viewModelScope.launch {
            delay(2800)
            _uiState.update { it.copy(toastMessage = null) }
        }
    }

    private fun recordHistory(track: TrackItem) {
        val key = track.uniqueKey()
        val list = _uiState.value.settings.playHistory.filterNot { it.uniqueKey() == key }.toMutableList()
        list.add(0, track)
        updateSettings(save = false) { it.copy(playHistory = list.take(80)) }
    }

    private fun saveSessionSnapshot() {
        val st = _uiState.value
        val nextLong = st.settings.longTrackPositions.toMutableMap()
        val cur = st.currentTrack
        if (cur != null && cur.videoId.isNotEmpty() && st.durationSec >= 600.0) {
            if (st.positionSec >= 15.0 && st.positionSec < st.durationSec - 30.0) nextLong[cur.videoId] = st.positionSec
            else nextLong.remove(cur.videoId)
        }
        val nextSettings = st.settings.copy(
            lastQueue = st.queue.take(100),
            lastQueueIndex = st.queueIndex,
            lastPositionSeconds = st.positionSec,
            lastIsInfiniteMix = st.isInfiniteMix,
            lastMixPlaylistId = st.activeMixPlaylistId,
            longTrackPositions = nextLong
        )
        _uiState.update { it.copy(settings = nextSettings) }
        settingsRepo.save(nextSettings)
    }

    private inline fun updateSettings(save: Boolean = true, transform: (AppSettings) -> AppSettings) {
        val next = transform(_uiState.value.settings).normalized()
        _uiState.update { it.copy(settings = next) }
        if (save) settingsRepo.save(next)
    }

    override fun onCleared() {
        connectivity?.unregisterNetworkCallback(networkListener)
        saveSessionSnapshot()
        FrostPlaybackService.onRemoteNext = null
        FrostPlaybackService.onRemotePrev = null
        mediaController?.release()
        mediaController = null
        super.onCleared()
    }

    companion object {
        const val APP_VERSION = "1.7.6"
    }
}
