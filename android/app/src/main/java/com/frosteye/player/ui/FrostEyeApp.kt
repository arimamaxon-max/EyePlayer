package com.frosteye.player.ui

import android.net.Uri
import androidx.activity.compose.BackHandler
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.ui.res.painterResource
import com.frosteye.player.R
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.animation.AnimatedContent
import androidx.compose.animation.AnimatedVisibility
import androidx.compose.animation.Crossfade
import androidx.compose.animation.animateColorAsState
import androidx.compose.animation.core.FastOutSlowInEasing
import androidx.compose.animation.core.RepeatMode
import androidx.compose.animation.core.Spring
import androidx.compose.animation.core.animateDpAsState
import androidx.compose.animation.core.animateFloat
import androidx.compose.animation.core.animateFloatAsState
import androidx.compose.animation.core.infiniteRepeatable
import androidx.compose.animation.core.rememberInfiniteTransition
import androidx.compose.animation.core.spring
import androidx.compose.animation.core.tween
import androidx.compose.animation.fadeIn
import androidx.compose.animation.fadeOut
import androidx.compose.animation.scaleIn
import androidx.compose.animation.scaleOut
import androidx.compose.animation.slideInVertically
import androidx.compose.animation.slideOutVertically
import androidx.compose.animation.togetherWith
import androidx.compose.foundation.border
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.interaction.collectIsPressedAsState
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.LinearProgressIndicator
import androidx.compose.ui.hapticfeedback.HapticFeedbackType
import androidx.compose.ui.platform.LocalHapticFeedback
import androidx.compose.ui.draw.shadow
import androidx.compose.foundation.pager.HorizontalPager
import androidx.compose.foundation.pager.rememberPagerState
import androidx.compose.foundation.layout.aspectRatio
import androidx.compose.foundation.layout.heightIn
import androidx.compose.runtime.produceState
import androidx.compose.runtime.rememberUpdatedState
import androidx.compose.ui.draw.drawWithCache
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.graphics.FilterQuality
import androidx.compose.ui.graphics.drawscope.drawIntoCanvas
import com.frosteye.player.data.CoverCache
import androidx.compose.foundation.clickable
import androidx.compose.foundation.gestures.detectHorizontalDragGestures
import androidx.compose.foundation.gestures.detectTapGestures
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.statusBarsPadding
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.itemsIndexed
import androidx.compose.foundation.lazy.rememberLazyListState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.BasicTextField
import androidx.compose.foundation.text.KeyboardActions
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.filled.QueueMusic
import androidx.compose.material.icons.filled.AcUnit
import androidx.compose.material.icons.filled.Add
import androidx.compose.material.icons.filled.Bedtime
import androidx.compose.material.icons.filled.Close
import androidx.compose.material.icons.filled.Delete
import androidx.compose.material.icons.filled.Download
import androidx.compose.material.icons.filled.Equalizer
import androidx.compose.material.icons.filled.Fullscreen
import androidx.compose.material.icons.filled.FullscreenExit
import androidx.compose.material.icons.filled.LibraryMusic
import androidx.compose.material.icons.filled.Lyrics
import androidx.compose.material.icons.filled.MoreVert
import androidx.compose.material.icons.filled.Pause
import androidx.compose.material.icons.filled.PlayArrow
import androidx.compose.material.icons.filled.Refresh
import androidx.compose.material.icons.filled.Repeat
import androidx.compose.material.icons.filled.RepeatOne
import androidx.compose.material.icons.filled.Search
import androidx.compose.material.icons.filled.Settings
import androidx.compose.material.icons.filled.Shuffle
import androidx.compose.material.icons.filled.SkipNext
import androidx.compose.material.icons.filled.SkipPrevious
import androidx.compose.material.icons.filled.Star
import androidx.compose.material.icons.filled.StarBorder
import androidx.compose.material.icons.filled.Visibility
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.ModalBottomSheet
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Slider
import androidx.compose.material3.SliderDefaults
import androidx.compose.material3.SwipeToDismissBox
import androidx.compose.material3.SwipeToDismissBoxValue
import androidx.compose.material3.Switch
import androidx.compose.material3.SwitchDefaults
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.rememberSwipeToDismissBoxState
import androidx.compose.ui.platform.LocalUriHandler
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableFloatStateOf
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.blur
import androidx.compose.ui.draw.clip
import androidx.compose.ui.window.Dialog
import androidx.compose.ui.window.DialogProperties
import androidx.compose.ui.geometry.CornerRadius
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.SolidColor
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.platform.LocalSoftwareKeyboardController
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.ImeAction
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.frosteye.player.data.LocalPlaylist
import com.frosteye.player.data.MixCard
import com.frosteye.player.data.TrackItem
import com.frosteye.player.data.YouTubeService
import com.frosteye.player.playback.FrostUiState
import com.frosteye.player.playback.FrostViewModel

@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun FrostEyeApp(vm: FrostViewModel) {
    val state by vm.uiState.collectAsState()
    val base = remember(state.settings.theme) { FrostThemes.forName(state.settings.theme) }
    val target = remember(base, state.currentTrack?.videoId, state.currentCover) {
        if (base.name == "chameleon") CoverCache.color(state.currentTrack?.videoId.orEmpty())?.let { Color(it) }
            ?: FrostThemes.Frost.accent else base.accent
    }
    val accent by animateColorAsState(target, tween(580), label = "Cover accent")
    val palette = remember(base, accent) { base.copy(accent = accent) }

    var selectedTab by remember { mutableIntStateOf(0) } // 0=Player, 1=Mixes/Search, 2=Queue, 3=Library
    var libSubTab by remember { mutableIntStateOf(0) } // 0=Playlists, 1=Favorites, 2=History, 3=Offline
    var openLocalPlId by remember { mutableStateOf("") }
    var searchQuery by remember { mutableStateOf("") }
    LaunchedEffect(selectedTab) { if (selectedTab != 1) vm.cancelSearch() }

    var showFxSheet by remember { mutableStateOf(false) }
    var showSleepSheet by remember { mutableStateOf(false) }
    var showSettingsSheet by remember { mutableStateOf(false) }
    var showLoginDialog by remember { mutableStateOf(false) }
    var showPcSyncDialog by remember { mutableStateOf(false) }
    var eyeOnlyMode by remember { mutableStateOf(false) }
    var showSplash by remember { mutableStateOf(state.settings.showStartupIntro) }
    var newPlaylistTrack by remember { mutableStateOf<TrackItem?>(null) }
    var showNewPlaylistDialog by remember { mutableStateOf(false) }
    var deletePlaylistTarget by remember { mutableStateOf<LocalPlaylist?>(null) }
    var menuTrackPair by remember { mutableStateOf<Pair<Int, TrackItem>?>(null) }

    LaunchedEffect(Unit) {
        if (showSplash) {
            kotlinx.coroutines.delay(2280L)
            showSplash = false
        }
    }

    BackHandler(enabled = eyeOnlyMode) { eyeOnlyMode = false }

    val filePicker = rememberLauncherForActivityResult(
        contract = ActivityResultContracts.OpenMultipleDocuments()
    ) { uris: List<Uri> ->
        if (uris.isNotEmpty()) {
            vm.importLocalUris(uris) { selectedTab = 2 }
        }
    }

    val cookiesPicker = rememberLauncherForActivityResult(
        contract = ActivityResultContracts.OpenDocument()
    ) { uri: Uri? ->
        if (uri != null) {
            vm.importCookiesFromUri(uri)
        }
    }

    Box(
        modifier = Modifier
            .fillMaxSize()
            .background(Brush.verticalGradient(listOf(palette.bgTop, palette.bgBottom)))
    ) {
        Column(
            modifier = Modifier
                .fillMaxSize()
                .statusBarsPadding()
                .navigationBarsPadding()
        ) {
            // Top bar: Brand + Auth status + Settings
            Row(
                modifier = Modifier
                    .fillMaxWidth()
                    .padding(horizontal = 16.dp, vertical = 8.dp),
                verticalAlignment = Alignment.CenterVertically
            ) {
                Image(
                    painter = painterResource(id = R.drawable.eyeplayer_brand_icon),
                    contentDescription = "EyePlayer",
                    contentScale = ContentScale.Crop,
                    modifier = Modifier
                        .size(26.dp)
                        .shadow(8.dp, RoundedCornerShape(8.dp), spotColor = palette.accent.copy(alpha = 0.55f))
                        .clip(RoundedCornerShape(7.dp))
                )
                Spacer(Modifier.width(9.dp))
                Text("EyePlayer", color = palette.textPrimary, fontWeight = FontWeight.SemiBold, fontSize = 17.sp)
                Spacer(Modifier.weight(1f))

                Row(Modifier.clip(RoundedCornerShape(18.dp)).background(palette.cardBg).padding(3.dp)) {
                    listOf("all", "yt", "sc").forEach { src ->
                        val active = state.searchSource == src
                        val chipBg by animateColorAsState(if (active) palette.pillBg else Color.Transparent, tween(200), label = "srcBg")
                        val chipFg by animateColorAsState(
                            if (!active) palette.textSecondary else if (src == "sc") Color(0xFFFF894F) else palette.accent,
                            tween(200),
                            label = "srcFg"
                        )
                        Text(src.uppercase(), fontSize = 11.sp, fontWeight = FontWeight.SemiBold,
                            color = chipFg,
                            modifier = Modifier.clip(RoundedCornerShape(14.dp))
                                .background(chipBg)
                                .clickable {
                                    vm.setSearchSource(src)
                                    if (selectedTab == 1 && searchQuery.isNotBlank()) vm.searchOrUrl(searchQuery) { selectedTab = 2 }
                                }.padding(horizontal = 11.dp, vertical = 7.dp))
                    }
                }
                Spacer(Modifier.width(4.dp))
                IconButton(onClick = { vm.refreshCacheSize(); showSettingsSheet = true }, modifier = Modifier.size(36.dp)) {
                    Icon(Icons.Default.Settings, contentDescription = "Настройки", tint = palette.textSecondary, modifier = Modifier.size(20.dp))
                }
            }

            // Content area
            Box(modifier = Modifier.weight(1f).fillMaxWidth()) {
                Crossfade(targetState = selectedTab, animationSpec = tween(220), label = "tabCrossfade") { tab ->
                    when (tab) {
                        0 -> PlayerEyeStage(
                            state = state,
                            palette = palette,
                            renderEye = !eyeOnlyMode,
                            onEnterEyeOnly = { eyeOnlyMode = true },
                            onTogglePlay = { vm.togglePlayPause() },
                            onPrev = { vm.playPrevious() },
                            onNext = { vm.playNext() },
                            onSeek = { vm.seekToSeconds(it) },
                            onJam = {
                                val cur = state.currentTrack
                                if (cur != null && cur.videoId.isNotEmpty()) {
                                    vm.startJamFromTrack(cur) { selectedTab = 2 }
                                } else {
                                    vm.startPersonalJam { selectedTab = 2 }
                                }
                            },
                            onLoop = { vm.toggleLoop() },
                            onFav = { state.currentTrack?.let { vm.toggleFavoriteTrack(it) } },
                            onFx = { showFxSheet = true },
                            onLyrics = { vm.setLyricsOpen(true) },
                            onSleep = { showSleepSheet = true }
                        )

                        1 -> MixesAndSearchStage(
                            state = state,
                            palette = palette,
                            query = searchQuery,
                            onQueryChange = {
                                searchQuery = it
                                if (it.isBlank()) vm.clearSearch()
                            },
                            onClearSearch = {
                                searchQuery = ""
                                vm.clearSearch()
                            },
                            onSearchSubmit = { vm.searchOrUrl(searchQuery) { selectedTab = 2 } },
                            onRefreshMixes = { vm.loadMixesAndPlaylists() },
                            onPersonalJam = { vm.startPersonalJam { selectedTab = 2 } },
                            onMixClick = { card -> vm.activateMixCard(card) { selectedTab = 2 } },
                            onMixFav = { vm.toggleSavedMix(it) },
                            onTrackClick = { idx -> vm.startQueue(state.searchTracks, idx, false, ""); selectedTab = 2 },
                            onTrackMenu = { idx, t -> menuTrackPair = idx to t }
                        )

                        2 -> QueueStage(
                            state = state,
                            palette = palette,
                            onShuffle = { vm.shuffleQueue() },
                            onClear = { vm.clearQueue() },
                            onTrackClick = { idx -> vm.playQueueIndex(idx) },
                            onRemove = { idx -> vm.removeTrackFromQueue(idx) },
                            onTrackMenu = { idx, t -> menuTrackPair = idx to t }
                        )

                        3 -> LibraryStage(
                            state = state,
                            palette = palette,
                            subTab = libSubTab,
                            openPlaylistId = openLocalPlId,
                            onSubTabChange = {
                                libSubTab = it
                                openLocalPlId = ""
                                if (it == 1) vm.syncYouTubeFavoritesIfStale()
                                if (it == 3) vm.refreshOfflineTracks(silent = true)
                            },
                            onOpenPlaylist = { openLocalPlId = it },
                            onBackFromPlaylist = { openLocalPlId = "" },
                            onNewPlaylist = {
                                newPlaylistTrack = null
                                showNewPlaylistDialog = true
                            },
                            onPickLocalFiles = { filePicker.launch(arrayOf("audio/*")) },
                            onMixClick = { card ->
                                if (card.category == "local") openLocalPlId = card.id
                                else vm.activateMixCard(card) { selectedTab = 2 }
                            },
                            onPlayTracks = { list, idx ->
                                vm.startQueue(list, idx, false, "")
                                selectedTab = 2
                            },
                            onTrackMenu = { idx, t -> menuTrackPair = idx to t },
                            onDeletePlaylist = { plId ->
                                deletePlaylistTarget = state.settings.localPlaylists.firstOrNull { it.id == plId }
                            }
                        )
                    }
                }

                // Mini player dock on tabs 1..3
                androidx.compose.animation.AnimatedVisibility(
                    visible = selectedTab != 0 && state.currentTrack != null,
                    enter = slideInVertically(initialOffsetY = { it / 2 }) + fadeIn(tween(220)),
                    exit = slideOutVertically(targetOffsetY = { it / 2 }) + fadeOut(tween(180)),
                    modifier = Modifier
                        .align(Alignment.BottomCenter)
                        .padding(horizontal = 14.dp, vertical = 6.dp)
                ) {
                    MiniDockBar(
                        state = state,
                        palette = palette,
                        onOpenPlayer = { selectedTab = 0 },
                        onTogglePlay = { vm.togglePlayPause() },
                        onNext = { vm.playNext() }
                    )
                }

                // Non-intrusive toast banner cleanly anchored at the bottom above nav bar
                var lastToastMsg by remember { mutableStateOf("") }
                var lastToastErr by remember { mutableStateOf(false) }
                if (state.toastMessage != null) {
                    lastToastMsg = state.toastMessage.orEmpty()
                    lastToastErr = state.toastIsError
                }
                val bottomPad by animateDpAsState(
                    targetValue = if (selectedTab != 0 && state.currentTrack != null) 74.dp else 10.dp,
                    animationSpec = tween(220),
                    label = "toastBottomPad"
                )
                androidx.compose.animation.AnimatedVisibility(
                    visible = state.toastMessage != null,
                    enter = slideInVertically(initialOffsetY = { it / 2 }) + fadeIn(tween(180)),
                    exit = slideOutVertically(targetOffsetY = { it / 2 }) + fadeOut(tween(200)),
                    modifier = Modifier
                        .align(Alignment.BottomCenter)
                        .padding(bottom = bottomPad, start = 20.dp, end = 20.dp)
                ) {
                    val borderCol = if (lastToastErr) Color(0x66F87171) else palette.accent.copy(alpha = 0.32f)
                    Row(
                        modifier = Modifier
                            .clip(RoundedCornerShape(14.dp))
                            .background(Color(0xF211141C))
                            .border(1.dp, borderCol, RoundedCornerShape(14.dp))
                            .padding(horizontal = 14.dp, vertical = 9.dp),
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.spacedBy(8.dp)
                    ) {
                        Box(
                            modifier = Modifier
                                .size(6.dp)
                                .clip(CircleShape)
                                .background(if (lastToastErr) Color(0xFFF87171) else palette.accent)
                        )
                        Text(
                            lastToastMsg,
                            color = palette.textPrimary,
                            fontSize = 12.sp,
                            maxLines = 2,
                            overflow = TextOverflow.Ellipsis,
                            textAlign = TextAlign.Center
                        )
                    }
                }
            }

            // Sleek Floating Frosted Glass Navigation Bar
            Row(
                modifier = Modifier
                    .fillMaxWidth()
                    .padding(horizontal = 14.dp, vertical = 8.dp)
                    .clip(RoundedCornerShape(22.dp))
                    .background(palette.cardBg)
                    .padding(vertical = 6.dp),
                horizontalArrangement = Arrangement.SpaceEvenly
            ) {
                NavPillItem("Плеер", Icons.Default.Visibility, selectedTab == 0, palette) { selectedTab = 0 }
                NavPillItem("Джемы", Icons.Default.Search, selectedTab == 1, palette) { selectedTab = 1 }
                NavPillItem("Очередь (${state.queue.size})", Icons.AutoMirrored.Filled.QueueMusic, selectedTab == 2, palette) { selectedTab = 2 }
                NavPillItem("Медиатека", Icons.Default.LibraryMusic, selectedTab == 3, palette) { selectedTab = 3 }
            }
        }

        // Fullscreen "Only Eye" Zen overlay (pure live 3D ASCII eye, tap anywhere or Back to exit)
        androidx.compose.animation.AnimatedVisibility(
            visible = eyeOnlyMode,
            enter = fadeIn(tween(260)) + scaleIn(initialScale = 0.96f, animationSpec = tween(260)),
            exit = fadeOut(tween(220)) + scaleOut(targetScale = 0.96f, animationSpec = tween(220))
        ) {
            EyeOnlyFullscreenStage(
                state = state,
                palette = palette,
                onExit = { eyeOnlyMode = false },
                onPrev = { vm.playPrevious() },
                onNext = { vm.playNext() },
                onTogglePlay = { vm.togglePlayPause() }
            )
        }

        // Apple-style animated startup intro preview
        androidx.compose.animation.AnimatedVisibility(
            visible = showSplash,
            enter = fadeIn(tween(120)),
            exit = fadeOut(tween(420)) + scaleOut(targetScale = 1.09f, animationSpec = tween(420))
        ) {
            StartupIntroOverlay(palette = palette)
        }
    }

    // Track context actions sheet
    menuTrackPair?.let { (rowIdx, track) ->
        ModalBottomSheet(
            onDismissRequest = { menuTrackPair = null },
            containerColor = palette.bgBottom,
            contentColor = palette.textPrimary
        ) {
            Column(modifier = Modifier.fillMaxWidth().padding(horizontal = 20.dp, vertical = 8.dp)) {
                Text(track.displayTitle, fontWeight = FontWeight.SemiBold, fontSize = 15.sp, maxLines = 1, overflow = TextOverflow.Ellipsis)
                Text(track.displayArtist, color = palette.textSecondary, fontSize = 12.sp, maxLines = 1)
                Spacer(Modifier.height(12.dp))

                SheetActionItem("Играть следующим") { vm.addTrackNext(track); menuTrackPair = null }
                SheetActionItem("Добавить в конец очереди") { vm.addTrackEnd(track); menuTrackPair = null }
                if (track.videoId.isNotEmpty()) {
                    SheetActionItem("Запустить джем от трека") {
                        menuTrackPair = null
                        vm.startJamFromTrack(track) { selectedTab = 2 }
                    }
                }
                val isFav = state.settings.savedTracks.any { it.uniqueKey() == track.uniqueKey() }
                SheetActionItem(if (isFav) "Убрать из избранного" else "В избранное") {
                    vm.toggleFavoriteTrack(track)
                    menuTrackPair = null
                }
                SheetActionItem("Добавить в плейлист...") {
                    newPlaylistTrack = track
                    menuTrackPair = null
                    showNewPlaylistDialog = true
                }
                if (track.videoId.isNotEmpty() && track.source != "local" && !track.hasLocalSource()) {
                    val isDownloading = state.downloadingIds.contains(track.videoId)
                    SheetActionItem(if (isDownloading) "Скачивается..." else "Скачать в Офлайн", tint = if (isDownloading) palette.accent else null) {
                        if (!isDownloading) vm.downloadTrackOffline(track)
                        menuTrackPair = null
                    }
                } else if (track.localPath.isNotEmpty()) {
                    SheetActionItem("Удалить скачанный файл") {
                        vm.deleteOfflineFile(track)
                        menuTrackPair = null
                    }
                }
                if (selectedTab == 3 && openLocalPlId.isNotEmpty()) {
                    SheetActionItem("Удалить из плейлиста", tint = Color(0xFFF87171)) {
                        vm.removeTrackFromLocalPlaylist(openLocalPlId, rowIdx)
                        menuTrackPair = null
                    }
                }
                if (selectedTab == 2) {
                    SheetActionItem("Удалить из очереди", tint = Color(0xFFF87171)) {
                        vm.removeTrackFromQueue(rowIdx)
                        menuTrackPair = null
                    }
                }
                Spacer(Modifier.height(16.dp))
            }
        }
    }

    if (state.lyricsOpen) {
        LyricsBottomSheet(
            state = state,
            palette = palette,
            onSeek = { vm.seekToSeconds(it) },
            onPrev = { vm.playPrevious() },
            onPlayPause = { vm.togglePlayPause() },
            onNext = { vm.playNext() },
            onDismiss = { vm.setLyricsOpen(false) }
        )
    }

    if (showFxSheet) {
        FxBottomSheet(
            state = state,
            palette = palette,
            onAutoEq = { vm.setAutoEq(it) },
            onStudio = { vm.setStudioSound(it) },
            onCrossfade = { vm.setCrossfadeSec(it) },
            onPreset = { vm.setAudioPreset(it) },
            onSpeed = { vm.setPlaybackSpeed(it) },
            onEqChange = { b, v -> vm.setEqBand(b, v) },
            onEqReset = { vm.resetEq() },
            onDismiss = { showFxSheet = false }
        )
    }

    if (showSleepSheet) {
        ModalBottomSheet(
            onDismissRequest = { showSleepSheet = false },
            containerColor = palette.bgBottom,
            contentColor = palette.textPrimary
        ) {
            Column(modifier = Modifier.fillMaxWidth().padding(20.dp)) {
                Text("Таймер сна", fontWeight = FontWeight.SemiBold, fontSize = 17.sp)
                Spacer(Modifier.height(14.dp))
                Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    listOf("Выкл" to 0, "15м" to 15, "30м" to 30, "60м" to 60).forEach { (label, mins) ->
                        OutlinedButton(
                            onClick = { vm.setSleepTimerMinutes(mins); showSleepSheet = false },
                            modifier = Modifier.weight(1f),
                            contentPadding = PaddingValues(0.dp)
                        ) { Text(label, color = palette.textPrimary, fontSize = 12.sp) }
                    }
                }
                Spacer(Modifier.height(8.dp))
                OutlinedButton(
                    onClick = { vm.setSleepAfterTrack(); showSleepSheet = false },
                    modifier = Modifier.fillMaxWidth()
                ) { Text("Остановить после текущего трека", color = palette.accent) }
                Spacer(Modifier.height(16.dp))
            }
        }
    }

    if (showSettingsSheet) {
        val uriHandler = LocalUriHandler.current
        SettingsBottomSheet(
            state = state,
            palette = palette,
            onLoginClick = { showSettingsSheet = false; showLoginDialog = true },
            onImportCookiesClick = { cookiesPicker.launch(arrayOf("text/*", "*/*")) },
            onSyncPcClick = { showSettingsSheet = false; showPcSyncDialog = true },
            onLogoutClick = { vm.logoutYouTube() },
            onTheme = { vm.setTheme(it) },
            onEyeMode = { vm.setEyeMode(it) },
            onVisualizerToggle = { vm.setEyeVisualizer(it) },
            onStartupIntroToggle = { vm.setShowStartupIntro(it) },
            onHeadphonesPauseToggle = { vm.setAutoPauseHeadphones(it) },
            onClearCache = { vm.clearAudioCache() },
            onCheckUpdate = {
                vm.checkForUpdates { url, _ ->
                    try { uriHandler.openUri(url) } catch (_: Exception) { }
                }
            },
            onDismiss = { showSettingsSheet = false }
        )
    }

    deletePlaylistTarget?.let { targetPl ->
        AlertDialog(
            onDismissRequest = { deletePlaylistTarget = null },
            containerColor = palette.searchBg,
            titleContentColor = palette.textPrimary,
            textContentColor = palette.textSecondary,
            title = { Text("Удалить плейлист?") },
            text = { Text("Плейлист «${targetPl.name}» (${targetPl.tracks.size} треков) будет удалён с устройства.") },
            confirmButton = {
                TextButton(onClick = {
                    vm.deleteLocalPlaylist(targetPl.id)
                    if (openLocalPlId == targetPl.id) openLocalPlId = ""
                    deletePlaylistTarget = null
                }) { Text("Удалить", color = Color(0xFFF87171)) }
            },
            dismissButton = {
                TextButton(onClick = { deletePlaylistTarget = null }) { Text("Отмена", color = palette.textSecondary) }
            }
        )
    }

    if (showPcSyncDialog) {
        PcSyncDialog(
            palette = palette,
            onDiscover = { cb -> vm.discoverPcOnLan(cb) },
            onSync = { host, pin, cb -> vm.syncFromPc(host, pin, cb) },
            onDismiss = { showPcSyncDialog = false }
        )
    }

    if (showNewPlaylistDialog) {
        var plName by remember { mutableStateOf("") }
        AlertDialog(
            onDismissRequest = { showNewPlaylistDialog = false },
            containerColor = palette.searchBg,
            titleContentColor = palette.textPrimary,
            textContentColor = palette.textPrimary,
            title = { Text(if (newPlaylistTrack == null) "Новый плейлист" else "Добавить в плейлист") },
            text = {
                Column {
                    if (newPlaylistTrack != null && state.settings.localPlaylists.isNotEmpty()) {
                        state.settings.localPlaylists.forEach { pl ->
                            TextButton(
                                onClick = {
                                    vm.addTrackToLocalPlaylist(pl.id, newPlaylistTrack!!)
                                    showNewPlaylistDialog = false
                                }
                            ) {
                                Text("• ${pl.name} (${pl.tracks.size})", color = palette.accent)
                            }
                        }
                        Spacer(Modifier.height(6.dp))
                    }
                    OutlinedTextField(
                        value = plName,
                        onValueChange = { plName = it },
                        placeholder = { Text("Название плейлиста", color = palette.textSecondary) },
                        singleLine = true
                    )
                }
            },
            confirmButton = {
                TextButton(onClick = {
                    if (plName.isNotBlank()) vm.createLocalPlaylist(plName, newPlaylistTrack)
                    showNewPlaylistDialog = false
                }) { Text("Создать", color = palette.accent) }
            },
            dismissButton = {
                TextButton(onClick = { showNewPlaylistDialog = false }) { Text("Отмена", color = palette.textSecondary) }
            }
        )
    }

    if (showLoginDialog) {
        LoginWebViewDialog(
            forcePrompt = state.isSessionExpired,
            palette = palette,
            onSuccess = { cookieStr, idx, pid ->
                showLoginDialog = false
                vm.onWebViewLoginSuccess(cookieStr, idx, pid)
            },
            onDismiss = { showLoginDialog = false }
        )
    }
}

@Composable
private fun SleekSeekBar(
    progress: Float,
    buffered: Float,
    trackKey: String,
    accent: Color,
    onSeekFraction: (Float) -> Unit,
    modifier: Modifier = Modifier
) {
    val seek by rememberUpdatedState(onSeekFraction)
    val haptic = LocalHapticFeedback.current
    val wave = remember(trackKey) {
        val random = kotlin.random.Random(trackKey.hashCode())
        FloatArray(96) { i -> .14f + random.nextFloat() * (.60f + .22f * kotlin.math.sin(i * .31f)) }
    }
    var dragging by remember(trackKey) { mutableStateOf(false) }
    var dragFrac by remember { mutableFloatStateOf(progress) }
    val shown = if (dragging) dragFrac else progress.coerceIn(0f, 1f)
    val thumbRadius by animateFloatAsState(
        targetValue = if (dragging) 5.5f else 0f,
        animationSpec = spring(dampingRatio = Spring.DampingRatioMediumBouncy, stiffness = Spring.StiffnessMedium),
        label = "seekThumbRadius"
    )

    Canvas(
        modifier = modifier
            .fillMaxWidth()
            .height(22.dp)
            .pointerInput(trackKey) {
                detectTapGestures { offset ->
                    haptic.performHapticFeedback(HapticFeedbackType.TextHandleMove)
                    val frac = (offset.x / size.width.coerceAtLeast(1)).coerceIn(0f, 1f)
                    seek(frac)
                }
            }
            .pointerInput(trackKey) {
                detectHorizontalDragGestures(
                    onDragStart = { offset ->
                        haptic.performHapticFeedback(HapticFeedbackType.TextHandleMove)
                        dragging = true
                        dragFrac = (offset.x / size.width.coerceAtLeast(1)).coerceIn(0f, 1f)
                    },
                    onDragEnd = {
                        dragging = false
                        seek(dragFrac)
                    },
                    onDragCancel = { dragging = false }
                ) { change, _ ->
                    dragFrac = (change.position.x / size.width.coerceAtLeast(1)).coerceIn(0f, 1f)
                }
            }
    ) {
        val step = size.width / wave.size
        wave.forEachIndexed { i, amplitude ->
            val ratio = (i + .5f) / wave.size
            val h = amplitude * size.height * .84f
            val x = ratio * size.width
            val paint = when {
                ratio <= shown -> accent
                ratio <= buffered -> accent.copy(alpha = .46f)
                else -> Color.White.copy(alpha = .21f)
            }
            drawLine(paint, Offset(x, (size.height - h) / 2), Offset(x, (size.height + h) / 2),
                step * .56f, androidx.compose.ui.graphics.StrokeCap.Round)
        }
        if (thumbRadius > 0.2f) {
            drawCircle(accent.copy(alpha = 0.28f), (thumbRadius + 3.5f).dp.toPx(), Offset(size.width * shown, size.height / 2))
            drawCircle(accent, thumbRadius.dp.toPx(), Offset(size.width * shown, size.height / 2))
        }
    }
}

@Composable
private fun StartupIntroOverlay(palette: FrostPalette) {
    val progress = remember { androidx.compose.animation.core.Animatable(0f) }
    LaunchedEffect(Unit) {
        progress.animateTo(
            targetValue = 2.25f,
            animationSpec = tween(durationMillis = 2250, easing = androidx.compose.animation.core.LinearEasing)
        )
    }
    val t = progress.value
    fun clamp01(v: Float) = v.coerceIn(0f, 1f)
    fun easeOutCubic(x: Float): Float { val u = 1f - x; return 1f - u * u * u }
    fun easeOutBack(x: Float): Float {
        if (x >= 1f) return 1f
        val c1 = 1.70158f; val c3 = c1 + 1f; val u = x - 1f
        return 1f + c3 * u * u * u + c1 * u * u
    }

    val handT = easeOutCubic(clamp01(t / 1.05f))
    val handAlpha = clamp01(t / 0.36f)
    val iconRawT = clamp01((t - 0.36f) / 0.62f)
    val iconScale = 0.44f + 0.56f * easeOutBack(iconRawT)
    val iconAlpha = clamp01((t - 0.32f) / 0.32f)
    val titleT = easeOutCubic(clamp01((t - 0.78f) / 0.55f))
    val burstT = clamp01((t - 0.42f) / 1.15f)
    val ring1T = clamp01((t - 0.44f) / 0.96f)
    val ring2T = clamp01((t - 0.62f) / 0.96f)
    val sparkGlow = easeOutCubic(clamp01((t - 0.36f) / 0.65f))

    Box(
        modifier = Modifier
            .fillMaxSize()
            .background(Color(0xFF020204)),
        contentAlignment = Alignment.Center
    ) {
        // Luminous monochrome glow + stardust & radial fingertip spark burst
        Canvas(modifier = Modifier.fillMaxSize()) {
            val cx = size.width * 0.5f
            val cy = size.height * 0.47f

            if (sparkGlow > 0.01f) {
                val auraR = (150.dp.toPx() + sparkGlow * 95.dp.toPx())
                drawCircle(
                    brush = Brush.radialGradient(
                        colors = listOf(Color(0xFFEAF2FF).copy(alpha = 0.24f * sparkGlow), Color.Transparent),
                        center = Offset(cx, cy),
                        radius = auraR
                    ),
                    radius = auraR,
                    center = Offset(cx, cy)
                )
            }

            // Drifting inward stardust + fingertip spark burst
            for (i in 0 until 44) {
                val seed = i * 2.3999632f
                val ang = seed + (if (i % 2 == 0) 0.12f else -0.12f) * t
                if (i < 22) {
                    val pNorm = (t * 0.22f + i / 22f) % 1f
                    val dist = (1f - pNorm) * minOf(size.width, size.height) * 0.55f + 26.dp.toPx()
                    val px = cx + kotlin.math.cos(ang) * dist
                    val py = cy + kotlin.math.sin(ang) * dist * 0.72f
                    val pa = kotlin.math.sin(pNorm * kotlin.math.PI).toFloat() * 0.58f
                    if (pa > 0.02f) {
                        drawCircle(
                            color = Color(0xFFF0F4FF).copy(alpha = pa),
                            radius = (1.1f + (i % 3) * 0.55f).dp.toPx(),
                            center = Offset(px, py)
                        )
                    }
                } else if (burstT > 0.01f && burstT < 1f) {
                    val be = easeOutCubic(burstT)
                    val bDist = 26.dp.toPx() + be * (72.dp.toPx() + (i % 5) * 24.dp.toPx())
                    val px = cx + kotlin.math.cos(ang) * bDist
                    val py = cy + kotlin.math.sin(ang) * bDist * 0.90f
                    val ba = (1f - burstT) * (1f - burstT) * 0.92f
                    if (ba > 0.02f) {
                        drawCircle(
                            color = if (i % 4 == 0) palette.accent.copy(alpha = ba) else Color.White.copy(alpha = ba),
                            radius = ((1.3f + (i % 3) * 0.6f) * (1f - burstT * 0.35f)).dp.toPx(),
                            center = Offset(px, py)
                        )
                    }
                }
            }

            // Dual concentric pulse rings between the fingertips
            if (ring1T > 0.01f && ring1T < 1f) {
                val r = 34.dp.toPx() + easeOutCubic(ring1T) * 112.dp.toPx()
                drawCircle(
                    color = Color(0xFFF0F6FF).copy(alpha = (1f - ring1T) * (1f - ring1T) * 0.48f),
                    radius = r,
                    center = Offset(cx, cy),
                    style = androidx.compose.ui.graphics.drawscope.Stroke(width = (1.8f - ring1T * 0.8f).dp.toPx())
                )
            }
            if (ring2T > 0.01f && ring2T < 1f) {
                val r = 34.dp.toPx() + easeOutCubic(ring2T) * 138.dp.toPx()
                drawCircle(
                    color = palette.accent.copy(alpha = (1f - ring2T) * (1f - ring2T) * 0.42f),
                    radius = r,
                    center = Offset(cx, cy),
                    style = androidx.compose.ui.graphics.drawscope.Stroke(width = (1.6f - ring2T * 0.7f).dp.toPx())
                )
            }
        }

        // Classical monochrome Creation of Adam hands anchored flush to screen edges (zero wrist cut-off!)
        Row(
            modifier = Modifier
                .fillMaxWidth()
                .graphicsLayer { translationY = (-size.height * 0.03f) },
            verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.SpaceBetween
        ) {
            Image(
                painter = painterResource(id = R.drawable.hand_left),
                contentDescription = null,
                contentScale = ContentScale.FillWidth,
                modifier = Modifier
                    .weight(1f)
                    .graphicsLayer {
                        alpha = handAlpha
                        scaleX = 1.18f
                        scaleY = 1.18f
                        transformOrigin = androidx.compose.ui.graphics.TransformOrigin(1f, 0.5f)
                        translationX = -((1f - handT) * 145.dp.toPx())
                    }
            )
            Spacer(Modifier.width(92.dp))
            Image(
                painter = painterResource(id = R.drawable.hand_right),
                contentDescription = null,
                contentScale = ContentScale.FillWidth,
                modifier = Modifier
                    .weight(1f)
                    .graphicsLayer {
                        alpha = handAlpha
                        scaleX = 1.18f
                        scaleY = 1.18f
                        transformOrigin = androidx.compose.ui.graphics.TransformOrigin(0f, 0.5f)
                        translationX = ((1f - handT) * 145.dp.toPx())
                    }
            )
        }

        // Sculpted Apple-glass EyePlayer icon blooming RIGHT BETWEEN THE FINGERTIPS
        Image(
            painter = painterResource(id = R.drawable.eyeplayer_brand_icon),
            contentDescription = "EyePlayer",
            contentScale = ContentScale.Crop,
            modifier = Modifier
                .size(78.dp)
                .graphicsLayer {
                    translationY = -18.dp.toPx()
                    scaleX = iconScale
                    scaleY = iconScale
                    alpha = iconAlpha
                }
                .shadow(28.dp, RoundedCornerShape(19.dp), spotColor = Color(0xCCFFFFFF))
                .clip(RoundedCornerShape(19.dp))
        )

        // Editorial two-tone luxury wordmark: bold crisp "EYE" + vertical accent bar + airy light silver "PLAYER"
        Column(
            horizontalAlignment = Alignment.CenterHorizontally,
            modifier = Modifier
                .align(Alignment.Center)
                .padding(top = 185.dp)
                .graphicsLayer {
                    alpha = titleT
                    translationY = (1f - titleT) * 14.dp.toPx()
                }
        ) {
            Row(
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(10.dp)
            ) {
                Box(Modifier.width(34.dp).height(1.dp).background(Color.White.copy(alpha = 0.28f)))
                Text(
                    text = "EYE",
                    color = Color(0xFFFAFCFF),
                    fontWeight = FontWeight.Bold,
                    fontSize = 18.sp,
                    letterSpacing = 4.sp
                )
                Box(Modifier.width(1.2.dp).height(14.dp).background(palette.accent.copy(alpha = 0.72f)))
                Text(
                    text = "PLAYER",
                    color = Color(0xFFBFCBE0),
                    fontWeight = FontWeight.Light,
                    fontSize = 12.sp,
                    letterSpacing = 5.5.sp
                )
                Box(Modifier.width(34.dp).height(1.dp).background(Color.White.copy(alpha = 0.28f)))
            }
            Spacer(Modifier.height(6.dp))
            Text(
                text = "YOUTUBE  ·  SOUNDCLOUD",
                color = Color.White.copy(alpha = 0.42f),
                fontSize = 9.sp,
                fontWeight = FontWeight.Medium,
                letterSpacing = 2.sp
            )
        }
    }
}

@Composable
private fun CosmicCornerBackdrop(
    palette: FrostPalette,
    isPlaying: Boolean,
    modifier: Modifier = Modifier
) {
    val inf = rememberInfiniteTransition(label = "cosmicBackdrop")
    val clock by inf.animateFloat(
        initialValue = 0f,
        targetValue = 24f,
        animationSpec = infiniteRepeatable(
            tween(24000, easing = androidx.compose.animation.core.LinearEasing)
        ),
        label = "cosmicClock"
    )

    // Reusable volumetric Gargantua shader buffers (ZERO per-frame allocation, ZERO static PNGs!)
    val bhW = 100
    val bhH = 70
    val bhState = remember { BhShaderBuffers(bhW, bhH) }
    val isObsidian = palette.name == "obsidian"

    Box(modifier = modifier) {
        // 1. Seamless corner ambient aurora glows + twinkling stars + 4-point flares + shooting stars
        Canvas(modifier = Modifier.fillMaxSize()) {
            val w = size.width
            val h = size.height
            if (w <= 0f || h <= 0f) return@Canvas

            val glowA = if (isPlaying) 0.16f else 0.10f
            drawCircle(
                brush = Brush.radialGradient(
                    colors = listOf(palette.accent.copy(alpha = glowA), Color.Transparent),
                    center = Offset(w * 0.96f, h * 0.04f),
                    radius = w * 0.62f
                ),
                radius = w * 0.62f,
                center = Offset(w * 0.96f, h * 0.04f)
            )
            drawCircle(
                brush = Brush.radialGradient(
                    colors = listOf(palette.accent.copy(alpha = glowA * 0.85f), Color.Transparent),
                    center = Offset(w * 0.04f, h * 0.94f),
                    radius = w * 0.56f
                ),
                radius = w * 0.56f,
                center = Offset(w * 0.04f, h * 0.94f)
            )

            // 26 twinkling stars + 4-point diamond flares along outer edges
            for (i in 0 until 26) {
                val seed = i * 1.6180339f
                val xb = (seed * 347.3f) % 1f
                val yb = (seed * 619.7f) % 1f
                val x = ((xb + kotlin.math.sin(clock * 0.4f + seed * 5f) * 0.015f) * w)
                val y = (((yb - clock * (0.012f + (i % 3) * 0.008f)) % 1f + 1f) % 1f) * h
                val twinkle = 0.5f + 0.5f * kotlin.math.sin(clock * (1.2f + (i % 4) * 0.35f) + seed * 7f)
                val a = 0.10f + twinkle * (if (isPlaying) 0.34f else 0.24f)
                val col = if (i % 3 == 0) palette.accent.copy(alpha = a) else Color.White.copy(alpha = a)
                val r = (0.85f + (i % 3) * 0.45f).dp.toPx()
                drawCircle(color = col, radius = r, center = Offset(x, y))
                if (i % 4 == 0 && twinkle > 0.62f) {
                    val arm = (4f + (twinkle - 0.62f) * 14f).dp.toPx()
                    drawLine(col.copy(alpha = a * 0.8f), Offset(x - arm, y), Offset(x + arm, y), strokeWidth = 1.dp.toPx())
                    drawLine(col.copy(alpha = a * 0.8f), Offset(x, y - arm), Offset(x, y + arm), strokeWidth = 1.dp.toPx())
                }
            }

            // 4 diagonal shooting stars sweeping cleanly along edges
            val sx = floatArrayOf(0.88f, 0.34f, 0.96f, 0.62f)
            val sy = floatArrayOf(-0.04f, -0.05f, 0.14f, 0.62f)
            val per = floatArrayOf(6f, 8f, 6f, 8f)
            val off = floatArrayOf(0.3f, 2.5f, 4.1f, 1.2f)
            val lenArr = floatArrayOf(96f, 76f, 88f, 82f)
            val dx = -0.80f
            val dy = 0.60f
            for (m in sx.indices) {
                val c = ((clock + off[m]) % per[m]) / per[m]
                if (c > 0.40f) continue
                val u = c / 0.40f
                val fade = kotlin.math.sin(u * kotlin.math.PI).toFloat()
                if (fade < 0.04f) continue
                val travel = u * (kotlin.math.max(w, h) * 0.58f)
                val hx = sx[m] * w + dx * travel
                val hy = sy[m] * h + dy * travel
                val tailLen = lenArr[m].dp.toPx() * (0.55f + 0.45f * fade)
                val tx = hx - dx * tailLen
                val ty = hy - dy * tailLen
                drawLine(
                    brush = Brush.linearGradient(
                        0f to Color.White.copy(alpha = fade * 0.85f),
                        0.30f to palette.accent.copy(alpha = fade * 0.48f),
                        1f to Color.Transparent,
                        start = Offset(hx, hy),
                        end = Offset(tx, ty)
                    ),
                    start = Offset(hx, hy),
                    end = Offset(tx, ty),
                    strokeWidth = (if (m % 2 == 0) 1.7f else 1.25f).dp.toPx(),
                    cap = androidx.compose.ui.graphics.StrokeCap.Round
                )
                drawCircle(palette.accent.copy(alpha = fade * 0.35f), 4.5.dp.toPx(), Offset(hx, hy))
                drawCircle(Color.White.copy(alpha = fade * 0.92f), 1.8.dp.toPx(), Offset(hx, hy))
            }
        }

        // 2. Real-time volumetric Interstellar Gargantua VFX strictly in FREE outer corners (ZERO static PNGs!)
        Canvas(modifier = Modifier.fillMaxSize()) {
            val w = size.width
            val h = size.height
            if (w <= 0f || h <= 0f) return@Canvas
            drawCinematicBlackHoleVfx(
                buffers = bhState,
                bx = 68.dp.toPx(),
                by = 56.dp.toPx(),
                halfW = 68.dp.toPx(),
                t = clock,
                period = 12f,
                offset = 0.8f,
                tiltSign = 1f,
                accent = palette.accent,
                isObsidian = isObsidian
            )
            drawCinematicBlackHoleVfx(
                buffers = bhState,
                bx = w - 64.dp.toPx(),
                by = h - 54.dp.toPx(),
                halfW = 62.dp.toPx(),
                t = clock,
                period = 12f,
                offset = 6.8f,
                tiltSign = -1f,
                accent = palette.accent,
                isObsidian = isObsidian
            )
        }
    }
}

private class BhShaderBuffers(val w: Int, val h: Int) {
    val px = IntArray(w * h)
    val bmp: android.graphics.Bitmap = android.graphics.Bitmap.createBitmap(w, h, android.graphics.Bitmap.Config.ARGB_8888)
}

private fun bhSmooth(e0: Float, e1: Float, x: Float): Float {
    val v = ((x - e0) / (e1 - e0)).coerceIn(0f, 1f)
    return v * v * (3f - 2f * v)
}

private fun bhFastExpNeg(x: Float): Float {
    if (x > 8f) return 0f
    var t = 1f - x * 0.0625f
    if (t <= 0f) return 0f
    t *= t; t *= t; t *= t; t *= t
    return t
}

private fun bhGasFlow(r: Float, ang: Float, t: Float, tiltSign: Float): Float {
    val p1 = ang * 2.0f - kotlin.math.ln(r + 0.08f) * 6.5f * tiltSign + t * 2.4f * tiltSign
    val p2 = ang * 4.0f - r * 14.0f * tiltSign + t * 3.8f * tiltSign
    val p3 = ang * 7.0f + r * 26.0f * tiltSign - t * 5.2f * tiltSign
    val f1 = 0.5f + 0.5f * kotlin.math.sin(p1 + 0.65f * kotlin.math.sin(r * 11f - t * 1.9f))
    val f2 = 0.5f + 0.5f * kotlin.math.sin(p2)
    val f3 = 0.5f + 0.5f * kotlin.math.sin(p3)
    val lanes = 0.72f + 0.28f * kotlin.math.sin(r * 38f - t * 3.4f + f1 * 1.5f)
    return (0.50f + 0.85f * (f1 * 0.48f + f2 * 0.32f + f3 * 0.20f)) * lanes
}

private fun androidx.compose.ui.graphics.drawscope.DrawScope.drawCinematicBlackHoleVfx(
    buffers: BhShaderBuffers,
    bx: Float,
    by: Float,
    halfW: Float,
    t: Float,
    period: Float,
    offset: Float,
    tiltSign: Float,
    accent: Color,
    isObsidian: Boolean
) {
    val cyc = ((t + offset) % period) / period
    if (cyc > 0.72f) return
    val u = cyc / 0.72f

    var openEase: Float
    var diskOpen: Float
    var spinBoost: Float
    var flash: Float
    var shockR: Float
    var shockA: Float
    var flareA: Float
    var envA: Float

    when {
        u < 0.16f -> {
            val k = u / 0.16f
            val e = k * k
            openEase = 0.04f + 0.26f * e
            diskOpen = 0.08f + 0.32f * e
            spinBoost = 2.8f - 1.0f * k
            flash = kotlin.math.sin(k * kotlin.math.PI).toFloat() * 1.25f
            shockR = 0.05f + k * 0.86f
            shockA = (1f - k * 0.65f) * bhSmooth(0f, 0.15f, k)
            flareA = kotlin.math.sin(k * kotlin.math.PI).toFloat() * 1.05f
            envA = bhSmooth(0f, 0.22f, k)
        }
        u < 0.34f -> {
            val k = (u - 0.16f) / 0.18f
            val e = 1f - (1f - k) * (1f - k) * (1f - k)
            openEase = 0.30f + 0.70f * e
            diskOpen = 0.40f + 0.60f * e
            spinBoost = 1.8f - 0.8f * e
            flash = (1f - e) * 0.50f
            shockR = 0.91f + k * 0.08f
            shockA = (1f - e) * 0.28f
            flareA = (1f - e) * 0.60f + 0.14f
            envA = 1f
        }
        u < 0.76f -> {
            openEase = 1f + 0.022f * kotlin.math.sin(t * 2.0f)
            diskOpen = 1f + 0.018f * kotlin.math.cos(t * 1.6f)
            spinBoost = 1.0f
            flash = 0f
            shockR = 0f
            shockA = 0f
            flareA = 0.15f + 0.04f * kotlin.math.sin(t * 2.5f)
            envA = 1f
        }
        else -> {
            val k = (u - 0.76f) / 0.24f
            val impl = k * k
            openEase = (1f - impl * 0.98f).coerceAtLeast(0.02f)
            diskOpen = (1f - impl * 0.96f).coerceAtLeast(0.03f)
            spinBoost = 1.0f + impl * 4.5f
            flash = kotlin.math.sin((k * 1.15f).coerceAtMost(1f) * kotlin.math.PI).toFloat() * 1.35f
            shockR = 0.06f + k * 0.88f
            shockA = (1f - k) * 0.90f * bhSmooth(0.12f, 0.38f, k)
            flareA = kotlin.math.sin(k * kotlin.math.PI).toFloat() * 1.05f
            envA = bhSmooth(1.0f, 0.70f, k)
        }
    }
    if (envA < 0.015f) return

    val w = buffers.w
    val h = buffers.h
    val px = buffers.px
    val accR = if (isObsidian) 0.96f else accent.red
    val accG = if (isObsidian) 0.68f else accent.green
    val accB = if (isObsidian) 0.34f else accent.blue
    val midR = 0.38f + 0.62f * accR
    val midG = 0.38f * 0.86f + 0.62f * accG
    val midB = 0.38f * 0.72f + 0.62f * accB

    val aspectX = w.toFloat() / h.toFloat()
    val rS = 0.24f * openEase
    val tilt = tiltSign * (-0.21f + 0.04f * kotlin.math.sin(t * 0.44f))
    val ct = kotlin.math.cos(tilt)
    val st = kotlin.math.sin(tilt)
    val tEff = t * (0.88f + 0.32f * spinBoost)
    val invW = 2.0f * aspectX / (w - 1)
    val invH = 2.0f / (h - 1)
    val shockInv = 1.0f / 0.042f
    val rSpan = 1.18f * diskOpen
    val invDiskVar = 1.0f / (0.038f * diskOpen * diskOpen).coerceAtLeast(0.006f)
    val invBridgeVar = 1.0f / (0.0022f * openEase).coerceAtLeast(0.0005f)
    val invPhotonW = 1.0f / (0.017f * openEase).coerceAtLeast(0.011f)
    val invPhotonGW = 1.0f / (0.068f * openEase).coerceAtLeast(0.025f)
    val invArchBase = 1.0f / (0.068f * diskOpen).coerceAtLeast(0.025f)
    val shockRadTrue = shockR * 0.90f

    for (iy in 0 until h) {
        val ny0 = iy * invH - 1f
        val rowOff = iy * w
        for (ix in 0 until w) {
            val nx0 = ix * invW - aspectX
            val ex = nx0 / aspectX
            val edgeNorm = kotlin.math.sqrt(ex * ex + ny0 * ny0)
            if (edgeNorm > 0.98f) {
                px[rowOff + ix] = 0
                continue
            }

            val x = nx0 * ct - ny0 * st
            val y = nx0 * st + ny0 * ct
            val r = kotlin.math.sqrt(x * x + y * y) + 1e-5f
            val invR = 1.0f / r
            val edgeFade = bhSmooth(0.97f, 0.54f, edgeNorm)

            val doppler = (0.80f - 0.52f * (x / (r + 0.26f)) * tiltSign).coerceIn(0.36f, 1.38f)

            val shadow = bhSmooth(rS * 0.94f, rS * 1.02f, r)
            val drP = (r - rS * 1.012f) * invPhotonW
            val photon = bhFastExpNeg(drP * drP) * 1.28f * openEase
            val drPg = (r - rS * 1.06f) * invPhotonGW
            val photonGlow = bhFastExpNeg(drPg * drPg) * 0.62f * openEase

            val ang = kotlin.math.atan2(y, x)
            val absSin = kotlin.math.abs(y * invR)
            val dLensOut = (r - rS * 1.01f).coerceAtLeast(0f) / ((0.14f + 0.14f * absSin) * diskOpen).coerceAtLeast(0.04f)
            val lensSheet = bhFastExpNeg(dLensOut * dLensOut * 1.15f) * shadow
            val archR = rS * (1.16f + 0.12f * absSin)
            val dArch = (r - archR) * invArchBase
            val archStream = 0.72f + 0.38f * kotlin.math.sin(ang * 3.0f - tEff * 2.8f * tiltSign + 0.5f * kotlin.math.cos(r * 12f))
            val arch = bhFastExpNeg(dArch * dArch) * (0.45f + 0.75f * absSin) * archStream * (if (y < 0f) 1.18f else 0.85f) * diskOpen * shadow
            val lensI = (lensSheet * (0.36f + 0.64f * absSin) * (if (y < 0f) 1.15f else 0.82f) * 0.72f + arch * 0.78f) * diskOpen

            val yAbs = kotlin.math.abs(y)
            val diskH = (0.048f + 0.056f * (r / 1.1f).coerceAtMost(1f)) * diskOpen
            val dyDisk = yAbs / diskH.coerceAtLeast(0.014f)
            val diskVertical = bhFastExpNeg(dyDisk * dyDisk * 1.25f)
            val diskInner = bhSmooth(rS * 0.96f, rS * 1.20f, r)
            val diskOuter = bhSmooth(rSpan, rSpan * 0.24f, r)
            val front = bhSmooth(-0.028f, 0.042f, y)

            val dEll = kotlin.math.sqrt(x * x + (y * 4.8f) * (y * 4.8f))
            val gas = bhGasFlow(dEll, ang, tEff, tiltSign)
            val frontBridge = bhFastExpNeg((y * y) * invBridgeVar) * bhSmooth(rS * 1.52f, rS * 0.52f, kotlin.math.abs(x)) * front * 1.05f * diskOpen
            val diskI = diskVertical * diskInner * diskOuter * gas * (front + (1f - front) * shadow) * 1.08f
            val outerSheet = bhFastExpNeg((y * y) * invDiskVar) * bhSmooth(rSpan * 1.1f, rSpan * 0.20f, r) * bhSmooth(rS * 0.85f, rS * 1.4f, r) * 0.42f * (front * 0.7f + 0.3f * shadow)

            val flare = if (flareA > 0.01f) bhFastExpNeg((y * y) / 0.0022f) * bhFastExpNeg((x * x) / 0.42f) * flareA * 1.05f else 0f
            val shock = if (shockA > 0.01f) {
                val ds = (r - shockRadTrue) * shockInv
                bhFastExpNeg(ds * ds) * shockA * 0.96f
            } else 0f
            val coreFlash = if (flash > 0.01f) {
                val df = r / (0.13f + flash * 0.14f)
                bhFastExpNeg(df * df * 1.5f) * flash * 1.45f
            } else 0f

            val whiteCore = (photon * 1.25f + frontBridge * 1.15f + coreFlash * 1.45f + shock * 0.58f + flare * 0.90f) * doppler
            val hotPlasma = (diskI * 1.05f + lensI * 1.02f + photonGlow * 0.92f) * doppler
            val halo = (outerSheet + shock * 0.65f + flare * 0.52f) * (0.76f + 0.24f * doppler)

            val lum = whiteCore + hotPlasma * 0.86f + halo * 0.62f
            val incand = bhSmooth(0.42f, 1.38f, lum)

            var cr = halo * accR * 0.96f + hotPlasma * midR + whiteCore
            var cg = halo * accG * 0.90f + hotPlasma * midG + whiteCore * 0.97f
            var cb = halo * accB * 0.95f + hotPlasma * midB + whiteCore * 0.98f

            cr = cr * (1f - incand * 0.48f) + lum * (incand * 0.54f)
            cg = cg * (1f - incand * 0.48f) + lum * (incand * 0.51f)
            cb = cb * (1f - incand * 0.48f) + lum * (incand * 0.49f)

            cr = cr / (1f + cr * 0.62f) * 1.28f
            cg = cg / (1f + cg * 0.62f) * 1.25f
            cb = cb / (1f + cb * 0.62f) * 1.28f

            val plasmaA = (lum * 1.18f).coerceIn(0f, 1f)
            val voidA = (1f - shadow) * (if (rS > 0.04f) 0.98f else 0f)
            val a = kotlin.math.max(plasmaA, voidA) * edgeFade * envA

            val frontOcc = kotlin.math.max(frontBridge, diskI * front * 0.85f)
            if (shadow < 0.5f && frontOcc < 0.35f && coreFlash < 0.1f) {
                val keep = bhSmooth(0f, 0.35f, frontOcc + coreFlash + photon * 0.45f)
                cr *= keep; cg *= keep; cb *= keep
            }

            val ir = (cr.coerceIn(0f, 1f) * 255f).toInt()
            val ig = (cg.coerceIn(0f, 1f) * 255f).toInt()
            val ib = (cb.coerceIn(0f, 1f) * 255f).toInt()
            val ia = (a.coerceIn(0f, 1f) * 255f).toInt()
            px[rowOff + ix] = (ia shl 24) or (ir shl 16) or (ig shl 8) or ib
        }
    }

    buffers.bmp.setPixels(px, 0, w, 0, 0, w, h)
    val drawW = halfW * 2f
    val drawH = drawW * h / w
    drawImage(
        image = buffers.bmp.asImageBitmap(),
        dstOffset = androidx.compose.ui.unit.IntOffset((bx - halfW).toInt(), (by - drawH * 0.5f).toInt()),
        dstSize = androidx.compose.ui.unit.IntSize(drawW.toInt().coerceAtLeast(1), drawH.toInt().coerceAtLeast(1)),
        filterQuality = FilterQuality.Medium
    )

    // Soft glowing plasma stardust motes orbiting tightly inside the accretion plane
    if (diskOpen > 0.25f) {
        drawContext.canvas.save()
        drawContext.canvas.translate(bx, by)
        drawContext.canvas.rotate(tiltSign * (-12f + 2.3f * kotlin.math.sin(t * 0.44f)))
        val warmSpark = Color(midR.coerceIn(0f, 1f), midG.coerceIn(0f, 1f), midB.coerceIn(0f, 1f), 1f)
        for (p in 0 until 16) {
            val pPeriod = 2.4f + (p % 5) * 0.48f
            val life = ((t + p * 0.37f) % pPeriod) / pPeriod
            val invL = 1f - life
            val radX = (halfW * 0.80f * diskOpen) * (0.28f + 0.72f * invL)
            val radY = (drawH * 0.16f * diskOpen) * (0.35f + 0.65f * invL)
            val angP = p * 1.19f + life * (6.2f + spinBoost * 1.4f) * tiltSign
            val px1 = kotlin.math.cos(angP) * radX
            val py1 = kotlin.math.sin(angP) * radY
            if (kotlin.math.sin(angP) < -0.1f && kotlin.math.abs(px1) < halfW * 0.22f * openEase) continue
            val ea = kotlin.math.sin(life * kotlin.math.PI).toFloat() * envA * 0.76f
            if (ea < 0.03f) continue
            val rDot = (if (p % 4 == 0) 1.15f else 0.78f).dp.toPx()
            val cCore = if (p % 2 == 0) Color.White else warmSpark
            drawCircle(warmSpark.copy(alpha = ea * 0.34f), radius = rDot * 2.6f, center = Offset(px1, py1))
            drawCircle(cCore.copy(alpha = ea), radius = rDot, center = Offset(px1, py1))
        }
        drawContext.canvas.restore()
    }
}

@Composable
private fun EyeOnlyFullscreenStage(
    state: FrostUiState,
    palette: FrostPalette,
    onExit: () -> Unit,
    onPrev: () -> Unit,
    onNext: () -> Unit,
    onTogglePlay: () -> Unit
) {
    val haptic = LocalHapticFeedback.current
    var dragAccum by remember { mutableFloatStateOf(0f) }
    Box(
        modifier = Modifier
            .fillMaxSize()
            .background(Brush.verticalGradient(listOf(Color(0xFF04060A), palette.bgBottom)))
            .background(Brush.radialGradient(listOf(palette.accent.copy(alpha = 0.22f), Color.Transparent)))
            .pointerInput(Unit) {
                detectTapGestures(
                    onTap = { onExit() },
                    onDoubleTap = {
                        haptic.performHapticFeedback(HapticFeedbackType.TextHandleMove)
                        onTogglePlay()
                    }
                )
            }
            .pointerInput(Unit) {
                detectHorizontalDragGestures(
                    onDragStart = { dragAccum = 0f },
                    onDragEnd = {
                        if (dragAccum > 120f) {
                            haptic.performHapticFeedback(HapticFeedbackType.TextHandleMove)
                            onPrev()
                        } else if (dragAccum < -120f) {
                            haptic.performHapticFeedback(HapticFeedbackType.TextHandleMove)
                            onNext()
                        }
                        dragAccum = 0f
                    },
                    onDragCancel = { dragAccum = 0f }
                ) { _, dragAmount ->
                    dragAccum += dragAmount
                }
            },
        contentAlignment = Alignment.Center
    ) {
        val tint = palette.accent
        val filter = if (palette.name != "chameleon") Modifier else Modifier.drawWithCache {
            val matrix = androidx.compose.ui.graphics.ColorMatrix(floatArrayOf(
                .18f, 0f, tint.red * .87f, 0f, 0f,
                0f, .18f, tint.green * .85f, 0f, 0f,
                0f, 0f, tint.blue, 0f, 0f,
                0f, 0f, 0f, 1f, 0f))
            val paint = androidx.compose.ui.graphics.Paint().apply {
                colorFilter = androidx.compose.ui.graphics.ColorFilter.colorMatrix(matrix)
            }
            onDrawWithContent {
                val canvas = drawContext.canvas
                canvas.saveLayer(androidx.compose.ui.geometry.Rect(Offset.Zero, size), paint)
                drawContent()
                canvas.restore()
            }
        }
        CosmicCornerBackdrop(palette = palette, isPlaying = state.isPlaying, modifier = Modifier.fillMaxSize())
        AsciiEyeCanvas(
            isPlaying = state.isPlaying,
            theme = if (palette.name == "chameleon") "frost" else palette.name,
            eyeMode = if (state.settings.eyeMode == "off") "full" else state.settings.eyeMode,
            visualizerEnabled = state.settings.eyeVisualizer,
            modifier = Modifier
                .fillMaxSize()
                .graphicsLayer { scaleX = 1.12f; scaleY = 1.12f }
                .then(filter)
        )
        // Subtle translucent exit chip in top-right corner
        IconButton(
            onClick = onExit,
            modifier = Modifier
                .align(Alignment.TopEnd)
                .statusBarsPadding()
                .padding(top = 10.dp, end = 12.dp)
                .size(36.dp)
                .clip(CircleShape)
                .background(Color.White.copy(alpha = 0.08f))
        ) {
            Icon(
                Icons.Default.FullscreenExit,
                contentDescription = "Выйти из режима глаза",
                tint = Color.White.copy(alpha = 0.55f),
                modifier = Modifier.size(20.dp)
            )
        }
        // Minimal whisper hint at bottom
        Text(
            text = state.currentTrack?.displayTitle?.takeIf { it.isNotBlank() } ?: "EyePlayer",
            color = Color.White.copy(alpha = 0.24f),
            fontSize = 11.sp,
            maxLines = 1,
            overflow = TextOverflow.Ellipsis,
            modifier = Modifier
                .align(Alignment.BottomCenter)
                .navigationBarsPadding()
                .padding(bottom = 18.dp, start = 28.dp, end = 28.dp)
        )
    }
}

@Composable
private fun PlayerEyeStage(
    state: FrostUiState,
    palette: FrostPalette,
    renderEye: Boolean = true,
    onEnterEyeOnly: () -> Unit = {},
    onTogglePlay: () -> Unit,
    onPrev: () -> Unit,
    onNext: () -> Unit,
    onSeek: (Double) -> Unit,
    onJam: () -> Unit,
    onLoop: () -> Unit,
    onFav: () -> Unit,
    onFx: () -> Unit,
    onLyrics: () -> Unit,
    onSleep: () -> Unit
) {
    val cur = state.currentTrack
    Column(
        modifier = Modifier
            .fillMaxSize()
            .padding(horizontal = 14.dp, vertical = 4.dp),
        horizontalAlignment = Alignment.CenterHorizontally
    ) {
        val pager = rememberPagerState(pageCount = { 2 })
        val auraInf = rememberInfiniteTransition(label = "auraPulse")
        val auraAlpha by auraInf.animateFloat(
            initialValue = 0.13f,
            targetValue = 0.25f,
            animationSpec = infiniteRepeatable(tween(2400, easing = FastOutSlowInEasing), RepeatMode.Reverse),
            label = "auraAlpha"
        )
        Box(Modifier.weight(1f).fillMaxWidth().background(Brush.radialGradient(
            listOf(palette.accent.copy(alpha = if (state.isPlaying) auraAlpha else 0.14f), Color.Transparent)))) {
            // Full cosmic backdrop: corner nebula glows, shooting stars, 4-point sparkles & periodic Gargantua black holes!
            CosmicCornerBackdrop(palette = palette, isPlaying = state.isPlaying, modifier = Modifier.fillMaxSize())
            HorizontalPager(state = pager, modifier = Modifier.fillMaxSize()) { page ->
                Box(Modifier.fillMaxSize(), contentAlignment = Alignment.Center) {
                    if (page == 0) {
                        val tint = palette.accent
                        val filter = if (palette.name != "chameleon") Modifier else Modifier.drawWithCache {
                            val matrix = androidx.compose.ui.graphics.ColorMatrix(floatArrayOf(
                                .18f, 0f, tint.red * .87f, 0f, 0f,
                                0f, .18f, tint.green * .85f, 0f, 0f,
                                0f, 0f, tint.blue, 0f, 0f,
                                0f, 0f, 0f, 1f, 0f))
                            val paint = androidx.compose.ui.graphics.Paint().apply {
                                colorFilter = androidx.compose.ui.graphics.ColorFilter.colorMatrix(matrix)
                            }
                            onDrawWithContent {
                                val canvas = drawContext.canvas
                                canvas.saveLayer(androidx.compose.ui.geometry.Rect(Offset.Zero, size), paint)
                                drawContent()
                                canvas.restore()
                            }
                        }
                        if (renderEye) {
                            AsciiEyeCanvas(isPlaying = state.isPlaying,
                                theme = if (palette.name == "chameleon") "frost" else palette.name,
                                eyeMode = state.settings.eyeMode, visualizerEnabled = state.settings.eyeVisualizer,
                                modifier = Modifier.fillMaxSize().graphicsLayer { scaleX = 1.13f; scaleY = 1.13f }.then(filter))
                        }
                    } else {
                        val coverScale by animateFloatAsState(
                            targetValue = if (state.isPlaying) 1.0f else 0.92f,
                            animationSpec = spring(dampingRatio = 0.72f, stiffness = Spring.StiffnessLow),
                            label = "coverScale"
                        )
                        Crossfade(targetState = state.currentCover, animationSpec = tween(280), label = "coverCrossfade") { cover ->
                            Box(Modifier.fillMaxSize(), contentAlignment = Alignment.Center) {
                                if (cover != null) Image(
                                    bitmap = cover,
                                    contentDescription = "Обложка",
                                    contentScale = ContentScale.Crop,
                                    modifier = Modifier
                                        .padding(18.dp)
                                        .heightIn(max = 360.dp)
                                        .aspectRatio(1f)
                                        .graphicsLayer {
                                            scaleX = coverScale
                                            scaleY = coverScale
                                        }
                                        .shadow(
                                            elevation = if (state.isPlaying) 24.dp else 8.dp,
                                            shape = RoundedCornerShape(26.dp),
                                            ambientColor = palette.accent.copy(alpha = 0.45f),
                                            spotColor = palette.accent.copy(alpha = 0.55f)
                                        )
                                        .clip(RoundedCornerShape(26.dp))
                                )
                                else Text("Нет обложки", color = palette.textSecondary)
                            }
                        }
                    }
                }
            }
            if (pager.currentPage == 0) {
                IconButton(
                    onClick = onEnterEyeOnly,
                    modifier = Modifier
                        .align(Alignment.TopEnd)
                        .padding(top = 6.dp, end = 6.dp)
                        .size(34.dp)
                        .clip(CircleShape)
                        .background(Color.White.copy(alpha = 0.08f))
                ) {
                    Icon(
                        Icons.Default.Fullscreen,
                        contentDescription = "Только глаз",
                        tint = palette.textSecondary.copy(alpha = 0.85f),
                        modifier = Modifier.size(19.dp)
                    )
                }
            }
            Row(Modifier.align(Alignment.BottomCenter).padding(bottom = 6.dp), horizontalArrangement = Arrangement.spacedBy(5.dp)) {
                repeat(2) { page ->
                    val dotWidth by animateDpAsState(if (pager.currentPage == page) 16.dp else 5.dp, tween(220), label = "pagerDotW")
                    val dotColor by animateColorAsState(if (pager.currentPage == page) palette.accent else palette.pillBg, tween(220), label = "pagerDotC")
                    Box(Modifier.size(dotWidth, 5.dp).clip(RoundedCornerShape(4.dp)).background(dotColor))
                }
            }
        }

        // Floating Glass Player Capsule matching FrostEye PC
        val haptic = LocalHapticFeedback.current
        Column(
            modifier = Modifier
                .fillMaxWidth()
                .clip(RoundedCornerShape(22.dp))
                .background(palette.cardBg)
                .border(1.dp, Color.White.copy(alpha = 0.06f), RoundedCornerShape(22.dp))
                .padding(horizontal = 14.dp, vertical = 12.dp)
        ) {
            AnimatedContent(
                targetState = cur,
                transitionSpec = {
                    (fadeIn(tween(240)) + slideInVertically { it / 5 }) togetherWith
                        (fadeOut(tween(180)) + slideOutVertically { -it / 5 })
                },
                label = "trackMetaAnim"
            ) { trackItem ->
                Row(verticalAlignment = Alignment.CenterVertically) {
                    val coverBmp = state.currentCover
                    if (coverBmp != null) {
                        Image(
                            bitmap = coverBmp,
                            contentDescription = null,
                            contentScale = ContentScale.Crop,
                            modifier = Modifier
                                .size(44.dp)
                                .clip(RoundedCornerShape(10.dp))
                        )
                        Spacer(Modifier.width(12.dp))
                    }
                    Column(modifier = Modifier.weight(1f)) {
                        Text(
                            text = trackItem?.displayTitle ?: "Eye Audio",
                            color = palette.textPrimary,
                            fontWeight = FontWeight.SemiBold,
                            fontSize = 15.sp,
                            maxLines = 1,
                            overflow = TextOverflow.Ellipsis
                        )
                        val fxLabel = when (state.settings.audioPreset) {
                            "bass" -> " • BASS"
                            "slowed" -> " • SLOWED"
                            "nightcore" -> " • NIGHT"
                            else -> ""
                        }
                        Text(
                            text = (trackItem?.displayArtist ?: "Выбери джем или найди трек") + fxLabel,
                            color = palette.textSecondary,
                            fontSize = 12.sp,
                            maxLines = 1,
                            overflow = TextOverflow.Ellipsis
                        )
                    }
                    val isFav = trackItem != null && state.settings.savedTracks.any { it.uniqueKey() == trackItem.uniqueKey() }
                    val favScale by animateFloatAsState(
                        targetValue = if (isFav) 1.12f else 1.0f,
                        animationSpec = spring(dampingRatio = Spring.DampingRatioMediumBouncy),
                        label = "favScale"
                    )
                    IconButton(onClick = { haptic.performHapticFeedback(HapticFeedbackType.TextHandleMove); onFav() }, modifier = Modifier.size(34.dp)) {
                        Icon(
                            if (isFav) Icons.Default.Star else Icons.Default.StarBorder,
                            contentDescription = "Избранное",
                            tint = if (isFav) palette.gold else palette.textSecondary,
                            modifier = Modifier.size(20.dp).graphicsLayer { scaleX = favScale; scaleY = favScale }
                        )
                    }
                }
            }

            Spacer(Modifier.height(6.dp))

            val dur = state.durationSec.coerceAtLeast(1.0)
            val pos = state.positionSec.coerceIn(0.0, dur)
            SleekSeekBar(
                progress = (pos / dur).toFloat(),
                buffered = (state.bufferedSec / dur).toFloat(),
                trackKey = cur?.uniqueKey().orEmpty(),
                accent = palette.accent,
                onSeekFraction = { frac -> onSeek(frac * dur) }
            )
            Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween) {
                Text(YouTubeService.formatSeconds(pos.toInt()), color = palette.textSecondary, fontSize = 10.sp)
                Text(YouTubeService.formatSeconds(state.durationSec.toInt()), color = palette.textSecondary, fontSize = 10.sp)
            }

            Spacer(Modifier.height(4.dp))

            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.SpaceEvenly,
                verticalAlignment = Alignment.CenterVertically
            ) {
                IconButton(onClick = { haptic.performHapticFeedback(HapticFeedbackType.TextHandleMove); onJam() }, modifier = Modifier.size(36.dp)) {
                    Icon(Icons.Default.AcUnit, contentDescription = "Джем", tint = if (state.isInfiniteMix) palette.accent else palette.textSecondary, modifier = Modifier.size(20.dp))
                }
                IconButton(onClick = { haptic.performHapticFeedback(HapticFeedbackType.TextHandleMove); onPrev() }, modifier = Modifier.size(40.dp)) {
                    Icon(Icons.Default.SkipPrevious, contentDescription = "Назад", tint = palette.textPrimary, modifier = Modifier.size(28.dp))
                }
                val playInteraction = remember { MutableInteractionSource() }
                val playPressed by playInteraction.collectIsPressedAsState()
                val playScale by animateFloatAsState(
                    targetValue = if (playPressed) 0.88f else 1.0f,
                    animationSpec = spring(dampingRatio = Spring.DampingRatioMediumBouncy, stiffness = Spring.StiffnessMedium),
                    label = "playBounce"
                )
                Box(
                    modifier = Modifier
                        .size(48.dp)
                        .graphicsLayer { scaleX = playScale; scaleY = playScale }
                        .shadow(elevation = if (state.isPlaying) 12.dp else 4.dp, shape = CircleShape, spotColor = palette.accent.copy(alpha = 0.5f))
                        .clip(CircleShape)
                        .background(Color(0xFFF1F5F9))
                        .clickable(interactionSource = playInteraction, indication = null) {
                            haptic.performHapticFeedback(HapticFeedbackType.TextHandleMove)
                            onTogglePlay()
                        },
                    contentAlignment = Alignment.Center
                ) {
                    AnimatedContent(
                        targetState = when {
                            state.isBuffering -> 2
                            state.isPlaying -> 1
                            else -> 0
                        },
                        transitionSpec = {
                            (fadeIn(tween(150)) + scaleIn(initialScale = 0.72f)) togetherWith
                                (fadeOut(tween(120)) + scaleOut(targetScale = 0.72f))
                        },
                        label = "playIconMorph"
                    ) { mode ->
                        when (mode) {
                            2 -> CircularProgressIndicator(modifier = Modifier.size(22.dp), color = palette.bgTop, strokeWidth = 2.2.dp)
                            1 -> Icon(Icons.Default.Pause, contentDescription = "Пауза", tint = Color(0xFF07080B), modifier = Modifier.size(28.dp))
                            else -> Icon(Icons.Default.PlayArrow, contentDescription = "Старт", tint = Color(0xFF07080B), modifier = Modifier.size(28.dp))
                        }
                    }
                }
                IconButton(onClick = { haptic.performHapticFeedback(HapticFeedbackType.TextHandleMove); onNext() }, modifier = Modifier.size(40.dp)) {
                    Icon(Icons.Default.SkipNext, contentDescription = "Вперёд", tint = palette.textPrimary, modifier = Modifier.size(28.dp))
                }
                IconButton(onClick = { haptic.performHapticFeedback(HapticFeedbackType.TextHandleMove); onLoop() }, modifier = Modifier.size(36.dp)) {
                    val loopTint by animateColorAsState(if (state.repeatMode != 0) palette.accent else palette.textSecondary, tween(200), label = "loopTint")
                    Icon(
                        imageVector = if (state.repeatMode == 2) Icons.Default.RepeatOne else Icons.Default.Repeat,
                        contentDescription = when (state.repeatMode) {
                            1 -> "Повтор плейлиста"
                            2 -> "Повтор трека"
                            else -> "Повтор выключен"
                        },
                        tint = loopTint,
                        modifier = Modifier.size(20.dp)
                    )
                }
            }

            Spacer(Modifier.height(6.dp))

            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.spacedBy(8.dp)
            ) {
                val eqActive = state.settings.audioPreset != "normal" || state.settings.eqGains.any { kotlin.math.abs(it) >= 0.2f }
                val sleepActive = state.sleepRemainingSec > 0 || state.sleepAfterTrack

                UtilityChipPill("Текст", Icons.Default.Lyrics, state.lyricsOpen, palette, Modifier.weight(1f), onLyrics)
                UtilityChipPill("FX / EQ", Icons.Default.Equalizer, eqActive, palette, Modifier.weight(1f), onFx)
                UtilityChipPill(
                    if (state.sleepRemainingSec > 0) "${state.sleepRemainingSec / 60 + 1}м" else "Сон",
                    Icons.Default.Bedtime,
                    sleepActive,
                    palette,
                    Modifier.weight(1f),
                    onSleep
                )
            }
        }
    }
}

@Composable
private fun UtilityChipPill(
    label: String,
    icon: androidx.compose.ui.graphics.vector.ImageVector,
    active: Boolean,
    palette: FrostPalette,
    modifier: Modifier = Modifier,
    onClick: () -> Unit
) {
    val bg by animateColorAsState(if (active) palette.accent.copy(alpha = 0.16f) else palette.pillBg, tween(200), label = "pillBg")
    val fg by animateColorAsState(if (active) palette.accent else palette.textPrimary, tween(200), label = "pillFg")
    val icTint by animateColorAsState(if (active) palette.accent else palette.textSecondary, tween(200), label = "pillIc")
    Row(
        modifier = modifier
            .clip(RoundedCornerShape(12.dp))
            .background(bg)
            .clickable(onClick = onClick)
            .padding(vertical = 7.dp),
        horizontalArrangement = Arrangement.Center,
        verticalAlignment = Alignment.CenterVertically
    ) {
        Icon(icon, contentDescription = null, tint = icTint, modifier = Modifier.size(14.dp))
        Spacer(Modifier.width(5.dp))
        Text(label, color = fg, fontSize = 11.sp, fontWeight = FontWeight.Medium)
    }
}

@Composable
private fun MixesAndSearchStage(
    state: FrostUiState,
    palette: FrostPalette,
    query: String,
    onQueryChange: (String) -> Unit,
    onClearSearch: () -> Unit,
    onSearchSubmit: () -> Unit,
    onRefreshMixes: () -> Unit,
    onPersonalJam: () -> Unit,
    onMixClick: (MixCard) -> Unit,
    onMixFav: (MixCard) -> Unit,
    onTrackClick: (Int) -> Unit,
    onTrackMenu: (Int, TrackItem) -> Unit
) {
    val kb = LocalSoftwareKeyboardController.current
    Column(modifier = Modifier.fillMaxSize().padding(horizontal = 14.dp)) {
        Row(
            modifier = Modifier
                .fillMaxWidth()
                .height(44.dp)
                .clip(RoundedCornerShape(14.dp))
                .background(palette.searchBg)
                .padding(horizontal = 12.dp),
            verticalAlignment = Alignment.CenterVertically
        ) {
            Icon(Icons.Default.Search, contentDescription = null, tint = palette.textSecondary, modifier = Modifier.size(18.dp))
            Spacer(Modifier.width(8.dp))
            Box(modifier = Modifier.weight(1f)) {
                if (query.isEmpty()) {
                    Text(
                        if (state.searchSource == "sc") "Поиск или ссылка SoundCloud..." else "Поиск или ссылка (YT / SC)...",
                        color = palette.textSecondary,
                        fontSize = 14.sp
                    )
                }
                BasicTextField(
                    value = query,
                    onValueChange = onQueryChange,
                    singleLine = true,
                    textStyle = TextStyle(color = palette.textPrimary, fontSize = 14.sp),
                    cursorBrush = SolidColor(palette.accent),
                    keyboardOptions = KeyboardOptions(imeAction = ImeAction.Search),
                    keyboardActions = KeyboardActions(onSearch = { kb?.hide(); onSearchSubmit() }),
                    modifier = Modifier.fillMaxWidth()
                )
            }
            if (query.isNotEmpty()) {
                IconButton(onClick = onClearSearch, modifier = Modifier.size(28.dp)) {
                    Icon(Icons.Default.Close, contentDescription = "Очистить", tint = palette.textSecondary, modifier = Modifier.size(16.dp))
                }
            }
        }

        AnimatedVisibility(visible = state.isSearching) {
            LinearProgressIndicator(
                color = palette.accent,
                trackColor = palette.pillBg,
                modifier = Modifier
                    .fillMaxWidth()
                    .padding(top = 6.dp)
                    .height(2.5.dp)
                    .clip(RoundedCornerShape(2.dp))
            )
        }

        Spacer(Modifier.height(10.dp))

        Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween, verticalAlignment = Alignment.CenterVertically) {
            Text(
                text = when {
                    state.isSearching -> "Поиск..."
                    state.searchTracks.isNotEmpty() && query.isNotBlank() -> "Найдено: ${state.searchTracks.size}"
                    else -> "Джемы YouTube"
                },
                color = palette.textSecondary,
                fontSize = 13.sp,
                fontWeight = FontWeight.Medium
            )
            Row {
                TextButton(onClick = onRefreshMixes) {
                    Icon(Icons.Default.Refresh, contentDescription = null, tint = palette.textSecondary, modifier = Modifier.size(15.dp))
                    Spacer(Modifier.width(4.dp))
                    Text("Обновить", color = palette.textSecondary, fontSize = 12.sp)
                }
                TextButton(onClick = onPersonalJam) {
                    Text("Джем", color = palette.accent, fontSize = 12.sp, fontWeight = FontWeight.SemiBold)
                }
            }
        }

        if (state.searchTracks.isNotEmpty() && query.isNotBlank()) {
            LazyColumn(contentPadding = PaddingValues(bottom = 84.dp)) {
                itemsIndexed(
                    items = state.searchTracks,
                    key = { idx, t -> "${t.uniqueKey()}_$idx" }
                ) { idx, t ->
                    val isCur = t.uniqueKey() == state.currentTrack?.uniqueKey()
                    TrackRowItem(
                        idx, t, isCur, state.isPlaying && isCur, palette,
                        modifier = Modifier.animateItem(),
                        isCached = isTrackCached(t, state.cachedVideoIds),
                        onClick = { onTrackClick(idx) },
                        onMenu = { onTrackMenu(idx, t) }
                    )
                }
            }
        } else {
            val savedIds = remember(state.settings.savedMixes) { state.settings.savedMixes.map { it.id }.toSet() }
            LazyColumn(contentPadding = PaddingValues(bottom = 84.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
                itemsIndexed(
                    items = state.mixes,
                    key = { idx, card -> "${card.id}_$idx" }
                ) { _, card ->
                    MixRowItem(
                        card, savedIds.contains(card.id), palette,
                        modifier = Modifier.animateItem(),
                        onClick = { onMixClick(card) },
                        onFav = { onMixFav(card) }
                    )
                }
            }
        }
    }
}

private fun isTrackCached(track: TrackItem, cachedIds: Set<String>): Boolean {
    if (track.videoId.isEmpty() || cachedIds.isEmpty()) return false
    val key = track.videoId.trim().replace(Regex("[^A-Za-z0-9_-]"), "_")
    return key in cachedIds
}

@Composable
private fun CompactFilterPill(
    value: String,
    placeholder: String,
    palette: FrostPalette,
    onValueChange: (String) -> Unit
) {
    Row(
        modifier = Modifier
            .fillMaxWidth()
            .padding(bottom = 6.dp)
            .height(36.dp)
            .clip(RoundedCornerShape(11.dp))
            .background(palette.searchBg)
            .padding(horizontal = 10.dp),
        verticalAlignment = Alignment.CenterVertically
    ) {
        Icon(Icons.Default.Search, contentDescription = null, tint = palette.textSecondary, modifier = Modifier.size(15.dp))
        Spacer(Modifier.width(7.dp))
        Box(modifier = Modifier.weight(1f)) {
            if (value.isEmpty()) Text(placeholder, color = palette.textSecondary, fontSize = 12.sp)
            BasicTextField(
                value = value,
                onValueChange = onValueChange,
                singleLine = true,
                textStyle = TextStyle(color = palette.textPrimary, fontSize = 12.sp),
                cursorBrush = SolidColor(palette.accent),
                modifier = Modifier.fillMaxWidth()
            )
        }
        if (value.isNotEmpty()) {
            IconButton(onClick = { onValueChange("") }, modifier = Modifier.size(22.dp)) {
                Icon(Icons.Default.Close, contentDescription = "Очистить", tint = palette.textSecondary, modifier = Modifier.size(14.dp))
            }
        }
    }
}

@OptIn(ExperimentalMaterial3Api::class)
@Composable
private fun QueueStage(
    state: FrostUiState,
    palette: FrostPalette,
    onShuffle: () -> Unit,
    onClear: () -> Unit,
    onTrackClick: (Int) -> Unit,
    onRemove: (Int) -> Unit,
    onTrackMenu: (Int, TrackItem) -> Unit
) {
    val listState = rememberLazyListState()
    var filterQuery by remember { mutableStateOf("") }
    val totalSec = remember(state.queue) { state.queue.sumOf { it.durationSeconds } }
    val filtered = remember(state.queue, filterQuery) {
        val q = filterQuery.trim().lowercase()
        if (q.isEmpty()) state.queue.mapIndexed { idx, t -> idx to t }
        else state.queue.mapIndexedNotNull { idx, t ->
            if (t.displayTitle.lowercase().contains(q) || t.displayArtist.lowercase().contains(q)) idx to t else null
        }
    }
    LaunchedEffect(Unit) {
        if (filterQuery.isEmpty() && state.queueIndex > 3 && state.queueIndex < state.queue.size) {
            listState.scrollToItem((state.queueIndex - 2).coerceAtLeast(0))
        }
    }
    Column(modifier = Modifier.fillMaxSize().padding(horizontal = 14.dp)) {
        Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween, verticalAlignment = Alignment.CenterVertically) {
            Column(modifier = Modifier.weight(1f)) {
                Text(if (state.isInfiniteMix) "Бесконечный джем" else "Очередь", color = palette.textPrimary, fontWeight = FontWeight.SemiBold, fontSize = 16.sp)
                if (state.queue.isNotEmpty()) {
                    val durLabel = if (totalSec > 0) " · ${YouTubeService.formatSeconds(totalSec)}" else ""
                    Text("${state.queue.size} треков$durLabel", color = palette.textSecondary, fontSize = 11.sp)
                }
            }
            Row {
                TextButton(onClick = onShuffle, enabled = state.queue.size > 1) {
                    Icon(Icons.Default.Shuffle, contentDescription = null, tint = if (state.queue.size > 1) palette.textSecondary else palette.textSecondary.copy(alpha = 0.35f), modifier = Modifier.size(16.dp))
                    Spacer(Modifier.width(4.dp))
                    Text("Мешать", color = if (state.queue.size > 1) palette.textSecondary else palette.textSecondary.copy(alpha = 0.35f), fontSize = 12.sp)
                }
                TextButton(onClick = onClear, enabled = state.queue.isNotEmpty()) {
                    Text("Очистить", color = if (state.queue.isNotEmpty()) Color(0xFFF87171) else Color(0xFFF87171).copy(alpha = 0.35f), fontSize = 12.sp)
                }
            }
        }
        if (state.queue.size >= 8) {
            CompactFilterPill(filterQuery, "Фильтр по очереди...", palette) { filterQuery = it }
        }
        if (state.queue.isEmpty()) {
            Box(Modifier.fillMaxSize(), contentAlignment = Alignment.Center) {
                Text("Очередь пуста — выбери джем или трек", color = palette.textSecondary, textAlign = TextAlign.Center)
            }
        } else if (filtered.isEmpty()) {
            Box(Modifier.fillMaxSize(), contentAlignment = Alignment.Center) {
                Text("По фильтру ничего не найдено", color = palette.textSecondary, fontSize = 13.sp)
            }
        } else {
            LazyColumn(state = listState, contentPadding = PaddingValues(bottom = 84.dp)) {
                itemsIndexed(
                    items = filtered,
                    key = { _, pair -> "${pair.second.uniqueKey()}_q${pair.first}" }
                ) { _, (origIdx, t) ->
                    val isCur = origIdx == state.queueIndex
                    val isCached = isTrackCached(t, state.cachedVideoIds)
                    val dismissState = rememberSwipeToDismissBoxState(
                        confirmValueChange = { value ->
                            if (value == SwipeToDismissBoxValue.EndToStart) {
                                onRemove(origIdx)
                                true
                            } else false
                        }
                    )
                    SwipeToDismissBox(
                        state = dismissState,
                        enableDismissFromStartToEnd = false,
                        modifier = Modifier.animateItem(),
                        backgroundContent = {
                            Box(
                                modifier = Modifier
                                    .fillMaxSize()
                                    .padding(vertical = 2.dp)
                                    .clip(RoundedCornerShape(12.dp))
                                    .background(Color(0x55F87171))
                                    .padding(end = 18.dp),
                                contentAlignment = Alignment.CenterEnd
                            ) {
                                Icon(Icons.Default.Delete, contentDescription = "Удалить", tint = Color(0xFFFCA5A5), modifier = Modifier.size(18.dp))
                            }
                        }
                    ) {
                        TrackRowItem(
                            origIdx, t, isCur, state.isPlaying && isCur, palette,
                            isCached = isCached,
                            onClick = { onTrackClick(origIdx) },
                            onMenu = { onTrackMenu(origIdx, t) }
                        )
                    }
                }
            }
        }
    }
}

@Composable
private fun LibraryStage(
    state: FrostUiState,
    palette: FrostPalette,
    subTab: Int,
    openPlaylistId: String,
    onSubTabChange: (Int) -> Unit,
    onOpenPlaylist: (String) -> Unit,
    onBackFromPlaylist: () -> Unit,
    onNewPlaylist: () -> Unit,
    onPickLocalFiles: () -> Unit,
    onMixClick: (MixCard) -> Unit,
    onPlayTracks: (List<TrackItem>, Int) -> Unit,
    onTrackMenu: (Int, TrackItem) -> Unit,
    onDeletePlaylist: (String) -> Unit
) {
    Column(modifier = Modifier.fillMaxSize().padding(horizontal = 14.dp)) {
        if (openPlaylistId.isNotEmpty()) {
            val pl: LocalPlaylist? = state.settings.localPlaylists.firstOrNull { it.id == openPlaylistId }
            Row(modifier = Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                TextButton(onClick = onBackFromPlaylist) { Text("← Назад", color = palette.accent) }
                Text(pl?.name ?: "Плейлист", color = palette.textPrimary, fontWeight = FontWeight.SemiBold, modifier = Modifier.weight(1f), maxLines = 1, overflow = TextOverflow.Ellipsis)
                if (pl != null && pl.tracks.isNotEmpty()) {
                    TextButton(onClick = { onPlayTracks(pl.tracks, 0) }) { Text("Играть", color = palette.accent) }
                }
            }
            val list = pl?.tracks ?: emptyList()
            var plFilter by remember(openPlaylistId) { mutableStateOf("") }
            val filteredList = remember(list, plFilter) {
                val q = plFilter.trim().lowercase()
                if (q.isEmpty()) list.mapIndexed { idx, t -> idx to t }
                else list.mapIndexedNotNull { idx, t ->
                    if (t.displayTitle.lowercase().contains(q) || t.displayArtist.lowercase().contains(q)) idx to t else null
                }
            }
            if (list.size >= 8) {
                CompactFilterPill(plFilter, "Фильтр по плейлисту...", palette) { plFilter = it }
            }
            if (list.isEmpty()) {
                Box(Modifier.fillMaxSize(), contentAlignment = Alignment.Center) {
                    Text("Плейлист пока пуст. Добавляй треки через меню «⋮».", color = palette.textSecondary, textAlign = TextAlign.Center, modifier = Modifier.padding(24.dp))
                }
            } else {
                LazyColumn(contentPadding = PaddingValues(bottom = 84.dp)) {
                    itemsIndexed(
                        items = filteredList,
                        key = { _, pair -> "${pair.second.uniqueKey()}_pl${pair.first}" }
                    ) { _, (origIdx, t) ->
                        val isCur = t.uniqueKey() == state.currentTrack?.uniqueKey()
                        TrackRowItem(
                            origIdx, t, isCur, state.isPlaying && isCur, palette,
                            modifier = Modifier.animateItem(),
                            isCached = isTrackCached(t, state.cachedVideoIds),
                            onClick = { onPlayTracks(list, origIdx) },
                            onMenu = { onTrackMenu(origIdx, t) }
                        )
                    }
                }
            }
            return
        }

        Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(6.dp), verticalAlignment = Alignment.CenterVertically) {
            listOf("Плейлисты", "Избранное", "История", "Офлайн").forEachIndexed { idx, label ->
                val active = subTab == idx
                val tabBg by animateColorAsState(if (active) palette.accent.copy(alpha = 0.20f) else palette.pillBg, tween(180), label = "libBg")
                val tabFg by animateColorAsState(if (active) palette.accent else palette.textSecondary, tween(180), label = "libFg")
                Box(
                    modifier = Modifier
                        .clip(RoundedCornerShape(10.dp))
                        .background(tabBg)
                        .clickable { onSubTabChange(idx) }
                        .padding(horizontal = 10.dp, vertical = 6.dp)
                ) {
                    Text(label, color = tabFg, fontSize = 12.sp, fontWeight = FontWeight.Medium)
                }
            }
            Spacer(Modifier.weight(1f))
            IconButton(onClick = onNewPlaylist, modifier = Modifier.size(30.dp)) {
                Icon(Icons.Default.Add, contentDescription = "Новый плейлист", tint = palette.textPrimary)
            }
        }

        Spacer(Modifier.height(10.dp))

        when (subTab) {
            0 -> {
                val combined = remember(state.settings.localPlaylists, state.userPlaylists, state.settings.savedMixes) {
                    state.settings.localPlaylists.map {
                        MixCard(it.id, it.name, "Мой плейлист • ${it.tracks.size} треков", it.id, "", "local")
                    } + state.userPlaylists + state.settings.savedMixes
                }
                if (combined.isEmpty()) {
                    Box(Modifier.fillMaxSize(), contentAlignment = Alignment.Center) {
                        Text("Создай свой плейлист кнопкой «+» или подключи YouTube в Настройках.", color = palette.textSecondary, textAlign = TextAlign.Center, modifier = Modifier.padding(24.dp))
                    }
                } else {
                    LazyColumn(contentPadding = PaddingValues(bottom = 84.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
                        itemsIndexed(
                            items = combined,
                            key = { idx, card -> "${card.category}_${card.id}_$idx" }
                        ) { _, card ->
                            Row(modifier = Modifier.animateItem(), verticalAlignment = Alignment.CenterVertically) {
                                Box(modifier = Modifier.weight(1f)) {
                                    MixRowItem(card, false, palette,
                                        onClick = { if (card.category == "local") onOpenPlaylist(card.id) else onMixClick(card) },
                                        onFav = {})
                                }
                                if (card.category == "local") {
                                    IconButton(onClick = { onDeletePlaylist(card.id) }) {
                                        Icon(Icons.Default.Delete, contentDescription = "Удалить", tint = Color(0xFFF87171), modifier = Modifier.size(18.dp))
                                    }
                                }
                            }
                        }
                    }
                }
            }
            1 -> {
                val favs = state.settings.savedTracks
                if (favs.isEmpty()) {
                    Box(Modifier.fillMaxSize(), contentAlignment = Alignment.Center) {
                        Text("В избранном пока пусто. Нажми ★ на любом треке.", color = palette.textSecondary, textAlign = TextAlign.Center, modifier = Modifier.padding(24.dp))
                    }
                } else {
                    LazyColumn(contentPadding = PaddingValues(bottom = 84.dp)) {
                        itemsIndexed(
                            items = favs,
                            key = { idx, t -> "${t.uniqueKey()}_fav$idx" }
                        ) { idx, t ->
                            val isCur = t.uniqueKey() == state.currentTrack?.uniqueKey()
                            TrackRowItem(
                                idx, t, isCur, state.isPlaying && isCur, palette,
                                modifier = Modifier.animateItem(),
                                isCached = isTrackCached(t, state.cachedVideoIds),
                                onClick = { onPlayTracks(favs, idx) },
                                onMenu = { onTrackMenu(idx, t) }
                            )
                        }
                    }
                }
            }
            2 -> {
                val hist = state.settings.playHistory
                if (hist.isEmpty()) {
                    Box(Modifier.fillMaxSize(), contentAlignment = Alignment.Center) {
                        Text("История прослушивания появится после первого трека.", color = palette.textSecondary, textAlign = TextAlign.Center, modifier = Modifier.padding(24.dp))
                    }
                } else {
                    LazyColumn(contentPadding = PaddingValues(bottom = 84.dp)) {
                        itemsIndexed(
                            items = hist,
                            key = { idx, t -> "${t.uniqueKey()}_hist$idx" }
                        ) { idx, t ->
                            val isCur = t.uniqueKey() == state.currentTrack?.uniqueKey()
                            TrackRowItem(
                                idx, t, isCur, state.isPlaying && isCur, palette,
                                modifier = Modifier.animateItem(),
                                isCached = isTrackCached(t, state.cachedVideoIds),
                                onClick = { onPlayTracks(hist, idx) },
                                onMenu = { onTrackMenu(idx, t) }
                            )
                        }
                    }
                }
            }
            else -> {
                Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween, verticalAlignment = Alignment.CenterVertically) {
                    Text("Скачанные треки (${state.offlineTracks.size})", color = palette.textSecondary, fontSize = 12.sp)
                    TextButton(onClick = onPickLocalFiles) {
                        Text("+ Файл с телефона", color = palette.accent, fontSize = 12.sp)
                    }
                }
                val offline = state.offlineTracks
                if (offline.isEmpty()) {
                    Box(Modifier.fillMaxSize(), contentAlignment = Alignment.Center) {
                        Text("Пока пусто. Нажми «⋮ → Скачать в Офлайн» у любого трека или выбери файл с телефона.", color = palette.textSecondary, textAlign = TextAlign.Center, modifier = Modifier.padding(24.dp))
                    }
                } else {
                    LazyColumn(contentPadding = PaddingValues(bottom = 84.dp)) {
                        itemsIndexed(
                            items = offline,
                            key = { idx, t -> "${t.uniqueKey()}_off$idx" }
                        ) { idx, t ->
                            val isCur = t.uniqueKey() == state.currentTrack?.uniqueKey()
                            TrackRowItem(
                                idx, t, isCur, state.isPlaying && isCur, palette,
                                modifier = Modifier.animateItem(),
                                onClick = { onPlayTracks(offline, idx) },
                                onMenu = { onTrackMenu(idx, t) }
                            )
                        }
                    }
                }
            }
        }
    }
}

@Composable
private fun MiniEqualizerBars(color: Color, isPlaying: Boolean, modifier: Modifier = Modifier) {
    val inf = rememberInfiniteTransition(label = "miniEq")
    val b1 by inf.animateFloat(
        initialValue = 0.25f, targetValue = 1.0f,
        animationSpec = infiniteRepeatable(tween(420, easing = FastOutSlowInEasing), RepeatMode.Reverse),
        label = "eq1"
    )
    val b2 by inf.animateFloat(
        initialValue = 0.9f, targetValue = 0.22f,
        animationSpec = infiniteRepeatable(tween(340, easing = FastOutSlowInEasing), RepeatMode.Reverse),
        label = "eq2"
    )
    val b3 by inf.animateFloat(
        initialValue = 0.35f, targetValue = 0.88f,
        animationSpec = infiniteRepeatable(tween(500, easing = FastOutSlowInEasing), RepeatMode.Reverse),
        label = "eq3"
    )
    val h1 = if (isPlaying) b1 else 0.32f
    val h2 = if (isPlaying) b2 else 0.56f
    val h3 = if (isPlaying) b3 else 0.38f
    Row(
        modifier = modifier.height(14.dp),
        horizontalArrangement = Arrangement.spacedBy(2.dp),
        verticalAlignment = Alignment.Bottom
    ) {
        Box(Modifier.width(2.5.dp).height((14f * h1).dp).clip(RoundedCornerShape(2.dp)).background(color))
        Box(Modifier.width(2.5.dp).height((14f * h2).dp).clip(RoundedCornerShape(2.dp)).background(color))
        Box(Modifier.width(2.5.dp).height((14f * h3).dp).clip(RoundedCornerShape(2.dp)).background(color))
    }
}

@Composable
private fun TrackRowItem(
    index: Int,
    track: TrackItem,
    isActive: Boolean,
    isPlayingNow: Boolean,
    palette: FrostPalette,
    modifier: Modifier = Modifier,
    isCached: Boolean = false,
    onClick: () -> Unit,
    onMenu: () -> Unit
) {
    val rowBg by animateColorAsState(if (isActive) palette.accent.copy(alpha = 0.14f) else Color.Transparent, tween(200), label = "rowBg")
    Row(
        modifier = modifier
            .fillMaxWidth()
            .padding(vertical = 2.dp)
            .clip(RoundedCornerShape(12.dp))
            .background(rowBg)
            .clickable(onClick = onClick)
            .padding(horizontal = 10.dp, vertical = 9.dp),
        verticalAlignment = Alignment.CenterVertically
    ) {
        val cover by produceState(CoverCache.getCached(track.videoId), track.videoId, track.thumbnailUrl) {
            value = CoverCache.getCached(track.videoId)
            if (value == null && track.source != "local") value = CoverCache.loadCover(track.videoId, track.thumbnailUrl)
        }
        Box(Modifier.size(40.dp).clip(RoundedCornerShape(9.dp)).background(palette.pillBg), contentAlignment = Alignment.Center) {
            cover?.let { Image(bitmap = it, contentDescription = null, modifier = Modifier.fillMaxSize(), contentScale = ContentScale.Crop) }
                ?: Text((index + 1).toString(), fontSize = 11.sp, color = palette.textSecondary)
            if (isActive) {
                Box(
                    Modifier
                        .fillMaxSize()
                        .background(Color.Black.copy(alpha = .58f)),
                    contentAlignment = Alignment.Center
                ) {
                    MiniEqualizerBars(palette.accent, isPlayingNow)
                }
            }
        }
        Column(modifier = Modifier.weight(1f).padding(horizontal = 10.dp)) {
            Text(track.displayTitle, color = if (isActive) palette.accent else palette.textPrimary, fontWeight = FontWeight.Medium, fontSize = 14.sp, maxLines = 1, overflow = TextOverflow.Ellipsis)
            Row(verticalAlignment = Alignment.CenterVertically) {
                if (track.source != "local") Text(track.source.uppercase(), color = if (track.source == "sc") Color(0xFFFF894F) else palette.accent,
                    fontWeight = FontWeight.Bold, fontSize = 10.sp, modifier = Modifier.padding(end = 6.dp))
                Text(track.displayArtist, color = palette.textSecondary, fontSize = 12.sp, maxLines = 1, overflow = TextOverflow.Ellipsis)
            }
        }
        if (track.hasLocalSource()) {
            Icon(Icons.Default.Download, contentDescription = "Офлайн", tint = Color(0xFF6EE7B7), modifier = Modifier.size(14.dp))
            Spacer(Modifier.width(6.dp))
        } else if (isCached) {
            Box(
                modifier = Modifier
                    .size(5.dp)
                    .clip(CircleShape)
                    .background(Color(0xFF6EE7B7))
            )
            Spacer(Modifier.width(6.dp))
        }
        if (track.durationText.isNotEmpty()) {
            Text(track.durationText, color = palette.textSecondary, fontSize = 11.sp)
        }
        IconButton(onClick = onMenu, modifier = Modifier.size(30.dp)) {
            Icon(Icons.Default.MoreVert, contentDescription = "Меню", tint = palette.textSecondary, modifier = Modifier.size(18.dp))
        }
    }
}

@Composable
private fun MixRowItem(
    card: MixCard,
    isSaved: Boolean,
    palette: FrostPalette,
    modifier: Modifier = Modifier,
    onClick: () -> Unit,
    onFav: () -> Unit
) {
    Row(
        modifier = modifier
            .fillMaxWidth()
            .clip(RoundedCornerShape(14.dp))
            .background(palette.cardBg)
            .clickable(onClick = onClick)
            .padding(horizontal = 14.dp, vertical = 12.dp),
        verticalAlignment = Alignment.CenterVertically
    ) {
        Column(modifier = Modifier.weight(1f)) {
            val chip = when (card.category) {
                "local" -> "МОЙ ПЛЕЙЛИСТ"
                "my_mix", "home_mix" -> "ДЖЕМ"
                "playlist" -> "ПЛЕЙЛИСТ"
                else -> "МИКС"
            }
            Text(chip, color = palette.accent, fontSize = 10.sp, fontWeight = FontWeight.Bold)
            Text(card.title, color = palette.textPrimary, fontWeight = FontWeight.SemiBold, fontSize = 14.sp, maxLines = 1, overflow = TextOverflow.Ellipsis)
            Text(card.subtitle, color = palette.textSecondary, fontSize = 12.sp, maxLines = 1, overflow = TextOverflow.Ellipsis)
        }
        if (card.category != "local") {
            IconButton(onClick = onFav) {
                Icon(
                    if (isSaved) Icons.Default.Star else Icons.Default.StarBorder,
                    contentDescription = null,
                    tint = if (isSaved) palette.gold else palette.textSecondary
                )
            }
        }
    }
}

@Composable
private fun MiniDockBar(
    state: FrostUiState,
    palette: FrostPalette,
    modifier: Modifier = Modifier,
    onOpenPlayer: () -> Unit,
    onTogglePlay: () -> Unit,
    onNext: () -> Unit
) {
    val cur = state.currentTrack ?: return
    val frac = (state.positionSec / state.durationSec.coerceAtLeast(1.0)).toFloat().coerceIn(0f, 1f)
    Column(
        modifier = modifier
            .fillMaxWidth()
            .clip(RoundedCornerShape(16.dp))
            .background(Color(0xF511141C))
            .border(1.dp, Color.White.copy(alpha = 0.08f), RoundedCornerShape(16.dp))
            .clickable(onClick = onOpenPlayer)
    ) {
        Row(
            modifier = Modifier
                .fillMaxWidth()
                .padding(horizontal = 12.dp, vertical = 8.dp),
            verticalAlignment = Alignment.CenterVertically
        ) {
            state.currentCover?.let { bmp ->
                Image(bitmap = bmp, contentDescription = null, contentScale = ContentScale.Crop, modifier = Modifier.size(36.dp).clip(RoundedCornerShape(8.dp)))
                Spacer(Modifier.width(10.dp))
            }
            Column(modifier = Modifier.weight(1f)) {
                Text(cur.displayTitle, color = palette.textPrimary, fontWeight = FontWeight.SemiBold, fontSize = 13.sp, maxLines = 1, overflow = TextOverflow.Ellipsis)
                Text(cur.displayArtist, color = palette.textSecondary, fontSize = 11.sp, maxLines = 1, overflow = TextOverflow.Ellipsis)
            }
            MiniEqualizerBars(palette.accent, state.isPlaying, modifier = Modifier.padding(horizontal = 6.dp))
            IconButton(onClick = onTogglePlay, modifier = Modifier.size(36.dp)) {
                if (state.isBuffering) {
                    CircularProgressIndicator(modifier = Modifier.size(18.dp), color = palette.accent, strokeWidth = 2.dp)
                } else {
                    Icon(if (state.isPlaying) Icons.Default.Pause else Icons.Default.PlayArrow, contentDescription = null, tint = palette.textPrimary)
                }
            }
            IconButton(onClick = onNext, modifier = Modifier.size(36.dp)) {
                Icon(Icons.Default.SkipNext, contentDescription = null, tint = palette.textPrimary)
            }
        }
        Box(
            modifier = Modifier
                .fillMaxWidth()
                .height(2.dp)
                .background(Color.White.copy(alpha = 0.08f))
        ) {
            Box(
                modifier = Modifier
                    .fillMaxWidth(frac)
                    .height(2.dp)
                    .background(palette.accent)
            )
        }
    }
}

@Composable
private fun NavPillItem(
    label: String,
    icon: androidx.compose.ui.graphics.vector.ImageVector,
    selected: Boolean,
    palette: FrostPalette,
    onClick: () -> Unit
) {
    val tint by animateColorAsState(if (selected) palette.accent else palette.textSecondary, tween(200), label = "navTint")
    Column(
        modifier = Modifier
            .clip(RoundedCornerShape(12.dp))
            .clickable(onClick = onClick)
            .padding(horizontal = 10.dp, vertical = 4.dp),
        horizontalAlignment = Alignment.CenterHorizontally
    ) {
        Icon(icon, contentDescription = label, tint = tint, modifier = Modifier.size(19.dp))
        Text(label, color = tint, fontSize = 10.sp, maxLines = 1)
    }
}

@Composable
private fun SheetActionItem(text: String, tint: Color? = null, onClick: () -> Unit) {
    Text(
        text = text,
        color = tint ?: Color(0xFFF8FAFC),
        fontSize = 15.sp,
        modifier = Modifier
            .fillMaxWidth()
            .clickable(onClick = onClick)
            .padding(vertical = 12.dp)
    )
}

@Composable
private fun LyricsBottomSheet(
    state: FrostUiState,
    palette: FrostPalette,
    onSeek: (Double) -> Unit,
    onPrev: () -> Unit,
    onPlayPause: () -> Unit,
    onNext: () -> Unit,
    onDismiss: () -> Unit
) {
    val res = state.lyricsResult
    val activeIdx = remember(res, state.positionSec) {
        if (res == null || !res.isSynced) -1
        else res.lines.indexOfLast { it.timeSeconds <= state.positionSec + 0.15 }
    }
    val listState = rememberLazyListState()
    LaunchedEffect(activeIdx) {
        if (activeIdx >= 0) {
            listState.animateScrollToItem((activeIdx - 2).coerceAtLeast(0))
        }
    }

    Dialog(
        onDismissRequest = onDismiss,
        properties = DialogProperties(usePlatformDefaultWidth = false)
    ) {
        Box(
            modifier = Modifier
                .fillMaxSize()
                .background(palette.bgTop)
        ) {
            state.currentCover?.let { bmp ->
                val bgInf = rememberInfiniteTransition(label = "lyricsBgBreath")
                val bgScale by bgInf.animateFloat(
                    initialValue = 1.05f,
                    targetValue = 1.15f,
                    animationSpec = infiniteRepeatable(tween(7000, easing = FastOutSlowInEasing), RepeatMode.Reverse),
                    label = "lyricsBgScale"
                )
                Image(
                    bitmap = bmp,
                    contentDescription = null,
                    contentScale = ContentScale.Crop,
                    modifier = Modifier
                        .fillMaxSize()
                        .graphicsLayer { scaleX = bgScale; scaleY = bgScale }
                        .blur(40.dp)
                )
            }
            Box(
                modifier = Modifier
                    .fillMaxSize()
                    .background(
                        Brush.verticalGradient(
                            colors = listOf(
                                Color(0xCC06070B),
                                Color(0xB806070B),
                                Color(0xEE050609)
                            )
                        )
                    )
            )

            Column(
                modifier = Modifier
                    .fillMaxSize()
                    .statusBarsPadding()
                    .navigationBarsPadding()
                    .padding(horizontal = 22.dp, vertical = 12.dp)
            ) {
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    state.currentCover?.let { bmp ->
                        Image(
                            bitmap = bmp,
                            contentDescription = null,
                            contentScale = ContentScale.Crop,
                            modifier = Modifier
                                .size(46.dp)
                                .clip(RoundedCornerShape(10.dp))
                        )
                        Spacer(Modifier.width(12.dp))
                    }
                    Column(modifier = Modifier.weight(1f)) {
                        Text(
                            text = state.currentTrack?.displayTitle ?: "Текст песни",
                            color = palette.textPrimary,
                            fontWeight = FontWeight.Bold,
                            fontSize = 16.sp,
                            maxLines = 1,
                            overflow = TextOverflow.Ellipsis
                        )
                        Text(
                            text = when {
                                state.lyricsLoading -> "Поиск текста..."
                                res != null && res.found && res.isSynced -> "${state.currentTrack?.displayArtist.orEmpty()} • нажми на строку"
                                res != null && res.found -> state.currentTrack?.displayArtist ?: "Текст песни"
                                else -> "Текст не найден"
                            },
                            color = palette.textSecondary,
                            fontSize = 12.sp,
                            maxLines = 1,
                            overflow = TextOverflow.Ellipsis
                        )
                    }
                    IconButton(onClick = onDismiss) {
                        Icon(Icons.Default.Close, contentDescription = "Закрыть", tint = palette.textPrimary)
                    }
                }

                Spacer(Modifier.height(14.dp))

                Box(modifier = Modifier.weight(1f).fillMaxWidth()) {
                    if (state.lyricsLoading) {
                        Box(Modifier.fillMaxSize(), contentAlignment = Alignment.Center) {
                            CircularProgressIndicator(color = palette.accent)
                        }
                    } else if (res != null && res.found) {
                        LazyColumn(
                            state = listState,
                            modifier = Modifier.fillMaxSize(),
                            contentPadding = PaddingValues(top = 24.dp, bottom = 48.dp)
                        ) {
                            itemsIndexed(
                                items = res.lines,
                                key = { idx, line -> "${idx}_${line.timeSeconds}" }
                            ) { idx, line ->
                                val isCur = idx == activeIdx
                                val targetAlpha = when {
                                    isCur -> 1.0f
                                    activeIdx >= 0 && idx < activeIdx -> 0.34f
                                    else -> 0.58f
                                }
                                val lineColor by animateColorAsState(
                                    targetValue = if (isCur) Color.White else palette.textPrimary.copy(alpha = targetAlpha),
                                    animationSpec = tween(260),
                                    label = "lyricColor"
                                )
                                val lineScale by animateFloatAsState(
                                    targetValue = if (isCur) 1.04f else 0.96f,
                                    animationSpec = tween(260),
                                    label = "lyricScale"
                                )
                                Text(
                                    text = line.text,
                                    color = lineColor,
                                    fontWeight = if (isCur) FontWeight.ExtraBold else FontWeight.SemiBold,
                                    fontSize = 22.sp,
                                    lineHeight = 29.sp,
                                    textAlign = TextAlign.Start,
                                    modifier = Modifier
                                        .fillMaxWidth()
                                        .graphicsLayer {
                                            scaleX = lineScale
                                            scaleY = lineScale
                                            transformOrigin = androidx.compose.ui.graphics.TransformOrigin(0f, 0.5f)
                                        }
                                        .clip(RoundedCornerShape(12.dp))
                                        .clickable(enabled = res.isSynced && line.timeSeconds >= 0) { onSeek(line.timeSeconds) }
                                        .padding(vertical = 10.dp, horizontal = 6.dp)
                                )
                            }
                        }
                    } else {
                        Box(Modifier.fillMaxSize(), contentAlignment = Alignment.Center) {
                            Text("Текст для этого трека не найден", color = palette.textSecondary, fontSize = 15.sp)
                        }
                    }
                }

                Spacer(Modifier.height(10.dp))
                Row(
                    modifier = Modifier.fillMaxWidth().padding(bottom = 6.dp),
                    horizontalArrangement = Arrangement.Center,
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    IconButton(onClick = onPrev) {
                        Icon(Icons.Default.SkipPrevious, contentDescription = "Назад", tint = palette.textPrimary, modifier = Modifier.size(30.dp))
                    }
                    Spacer(Modifier.width(18.dp))
                    Box(
                        modifier = Modifier
                            .size(52.dp)
                            .clip(CircleShape)
                            .background(Color.White.copy(alpha = 0.92f))
                            .clickable(onClick = onPlayPause),
                        contentAlignment = Alignment.Center
                    ) {
                        Icon(
                            imageVector = if (state.isPlaying) Icons.Default.Pause else Icons.Default.PlayArrow,
                            contentDescription = "Пауза",
                            tint = Color(0xFF0A0B0F),
                            modifier = Modifier.size(28.dp)
                        )
                    }
                    Spacer(Modifier.width(18.dp))
                    IconButton(onClick = onNext) {
                        Icon(Icons.Default.SkipNext, contentDescription = "Вперёд", tint = palette.textPrimary, modifier = Modifier.size(30.dp))
                    }
                }
            }
        }
    }
}

@OptIn(ExperimentalMaterial3Api::class)
@Composable
private fun FxBottomSheet(
    state: FrostUiState,
    palette: FrostPalette,
    onAutoEq: (Boolean) -> Unit,
    onStudio: (Boolean) -> Unit,
    onCrossfade: (Int) -> Unit,
    onPreset: (String) -> Unit,
    onSpeed: (Float) -> Unit,
    onEqChange: (Int, Float) -> Unit,
    onEqReset: () -> Unit,
    onDismiss: () -> Unit
) {
    ModalBottomSheet(onDismissRequest = onDismiss, containerColor = palette.bgBottom, contentColor = palette.textPrimary) {
        Column(modifier = Modifier.fillMaxWidth().padding(horizontal = 20.dp, vertical = 8.dp)) {
            Text("Аудио-эффекты и Эквалайзер", fontWeight = FontWeight.SemiBold, fontSize = 17.sp)
            Spacer(Modifier.height(12.dp))

            Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                val autoActive = state.settings.autoEq
                val autoText = if (autoActive) "Auto-EQ · ${state.autoEqLabel.ifEmpty { "Balanced" }}" else "Auto-EQ выкл"
                Box(
                    modifier = Modifier
                        .weight(1f)
                        .clip(RoundedCornerShape(10.dp))
                        .background(if (autoActive) palette.accent.copy(alpha = 0.22f) else palette.pillBg)
                        .clickable { onAutoEq(!autoActive) }
                        .padding(vertical = 10.dp),
                    contentAlignment = Alignment.Center
                ) {
                    Text(autoText, color = if (autoActive) palette.accent else palette.textSecondary, fontSize = 12.sp, fontWeight = FontWeight.Medium)
                }

                val studioActive = state.settings.studioSound
                Box(
                    modifier = Modifier
                        .weight(1f)
                        .clip(RoundedCornerShape(10.dp))
                        .background(if (studioActive) palette.accent.copy(alpha = 0.22f) else palette.pillBg)
                        .clickable { onStudio(!studioActive) }
                        .padding(vertical = 10.dp),
                    contentAlignment = Alignment.Center
                ) {
                    Text(
                        if (studioActive) "Studio звук" else "Studio выкл",
                        color = if (studioActive) palette.accent else palette.textSecondary,
                        fontSize = 12.sp,
                        fontWeight = FontWeight.Medium
                    )
                }
            }

            Spacer(Modifier.height(10.dp))

            Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                listOf("normal" to "Обычный", "bass" to "Bass", "slowed" to "Slowed", "nightcore" to "Night").forEach { (id, label) ->
                    val active = state.settings.audioPreset == id
                    Box(
                        modifier = Modifier
                            .weight(1f)
                            .clip(RoundedCornerShape(10.dp))
                            .background(if (active) palette.accent.copy(alpha = 0.22f) else palette.pillBg)
                            .clickable { onPreset(id) }
                            .padding(vertical = 8.dp),
                        contentAlignment = Alignment.Center
                    ) {
                        Text(label, color = if (active) palette.accent else palette.textPrimary, fontSize = 12.sp, fontWeight = FontWeight.Medium)
                    }
                }
            }

            Spacer(Modifier.height(10.dp))
            Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                listOf(0.75f, 0.85f, 1.0f, 1.15f, 1.25f).forEach { sp ->
                    val active = state.settings.audioPreset !in listOf("slowed", "nightcore") && kotlin.math.abs(state.settings.playbackSpeed - sp) < 0.02f
                    Box(
                        modifier = Modifier
                            .weight(1f)
                            .clip(RoundedCornerShape(10.dp))
                            .background(if (active) palette.accent.copy(alpha = 0.22f) else palette.pillBg)
                            .clickable { onSpeed(sp) }
                            .padding(vertical = 7.dp),
                        contentAlignment = Alignment.Center
                    ) {
                        Text("${sp}x", color = if (active) palette.accent else palette.textSecondary, fontSize = 12.sp)
                    }
                }
            }

            Spacer(Modifier.height(10.dp))
            Row(modifier = Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                Text("Crossfade", color = palette.textSecondary, fontSize = 12.sp, modifier = Modifier.width(66.dp))
                listOf(0 to "Выкл", 3 to "3с", 5 to "5с", 8 to "8с").forEach { (sec, label) ->
                    val active = state.settings.crossfadeSec == sec
                    Box(
                        modifier = Modifier
                            .weight(1f)
                            .clip(RoundedCornerShape(10.dp))
                            .background(if (active) palette.accent.copy(alpha = 0.22f) else palette.pillBg)
                            .clickable { onCrossfade(sec) }
                            .padding(vertical = 7.dp),
                        contentAlignment = Alignment.Center
                    ) {
                        Text(label, color = if (active) palette.accent else palette.textSecondary, fontSize = 12.sp)
                    }
                }
            }

            Spacer(Modifier.height(14.dp))
            Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween, verticalAlignment = Alignment.CenterVertically) {
                Text("Ручной эквалайзер (+ к Auto-EQ)", color = palette.textSecondary, fontSize = 13.sp)
                TextButton(onClick = onEqReset) { Text("Сброс", color = palette.accent, fontSize = 12.sp) }
            }

            val bandLabels = listOf("60 Hz", "230 Hz", "910 Hz", "3.6k Hz", "14k Hz")
            bandLabels.forEachIndexed { idx, label ->
                val gain = state.settings.eqGains.getOrElse(idx) { 0f }
                Row(verticalAlignment = Alignment.CenterVertically) {
                    Text(label, color = palette.textSecondary, fontSize = 12.sp, modifier = Modifier.width(52.dp))
                    Slider(
                        value = gain,
                        onValueChange = { onEqChange(idx, it) },
                        valueRange = -12f..12f,
                        modifier = Modifier.weight(1f),
                        colors = SliderDefaults.colors(thumbColor = palette.accent, activeTrackColor = palette.accent)
                    )
                    Text("%+d".format(kotlin.math.round(gain).toInt()), color = palette.textPrimary, fontSize = 12.sp, modifier = Modifier.width(34.dp), textAlign = TextAlign.End)
                }
            }
            Spacer(Modifier.height(12.dp))
        }
    }
}

@OptIn(ExperimentalMaterial3Api::class)
@Composable
private fun SettingsBottomSheet(
    state: FrostUiState,
    palette: FrostPalette,
    onLoginClick: () -> Unit,
    onImportCookiesClick: () -> Unit,
    onSyncPcClick: () -> Unit,
    onLogoutClick: () -> Unit,
    onTheme: (String) -> Unit,
    onEyeMode: (String) -> Unit,
    onVisualizerToggle: (Boolean) -> Unit,
    onStartupIntroToggle: (Boolean) -> Unit,
    onHeadphonesPauseToggle: (Boolean) -> Unit,
    onClearCache: () -> Unit,
    onCheckUpdate: () -> Unit,
    onDismiss: () -> Unit
) {
    ModalBottomSheet(onDismissRequest = onDismiss, containerColor = palette.bgBottom, contentColor = palette.textPrimary) {
        Column(
            modifier = Modifier
                .fillMaxWidth()
                .verticalScroll(rememberScrollState())
                .padding(horizontal = 20.dp, vertical = 8.dp)
        ) {
            Text("Настройки", fontWeight = FontWeight.SemiBold, fontSize = 18.sp)
            Spacer(Modifier.height(14.dp))

            // 1. Аккаунт и синк
            Text("АККАУНТ И СИНК", fontWeight = FontWeight.Bold, fontSize = 10.sp, letterSpacing = 1.1.sp, color = palette.accent)
            Spacer(Modifier.height(4.dp))
            Text(
                text = when {
                    state.isAuthenticated && state.isSessionExpired -> "Сессия истекла — обнови вход или импортируй cookies.txt"
                    state.isAuthenticated -> "YouTube подключён (${state.cookieCount} cookies) · синк EyePlayer Favorites"
                    else -> "Гостевой режим · доступны поиск и публичные плейлисты"
                },
                color = if (state.isSessionExpired) palette.gold else palette.textSecondary,
                fontSize = 12.sp
            )
            Spacer(Modifier.height(8.dp))
            Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                Button(
                    onClick = onLoginClick,
                    colors = ButtonDefaults.buttonColors(containerColor = palette.accent.copy(alpha = 0.22f), contentColor = palette.accent),
                    modifier = Modifier.weight(1f),
                    contentPadding = PaddingValues(horizontal = 8.dp)
                ) { Text("Войти в YouTube", fontSize = 12.sp) }
                OutlinedButton(
                    onClick = onImportCookiesClick,
                    contentPadding = PaddingValues(horizontal = 10.dp)
                ) { Text("cookies.txt", color = palette.textPrimary, fontSize = 12.sp) }
                OutlinedButton(
                    onClick = onLogoutClick,
                    contentPadding = PaddingValues(horizontal = 10.dp)
                ) { Text("Выйти", color = palette.textSecondary, fontSize = 12.sp) }
            }
            Spacer(Modifier.height(8.dp))
            Button(
                onClick = onSyncPcClick,
                colors = ButtonDefaults.buttonColors(containerColor = palette.accent.copy(alpha = 0.16f), contentColor = palette.accent),
                modifier = Modifier.fillMaxWidth()
            ) {
                Text("Медиатека с ПК по Wi-Fi", fontSize = 12.sp)
            }

            Spacer(Modifier.height(16.dp))
            // 2. Звук и кэш
            Text("ЗВУК И КЭШ", fontWeight = FontWeight.Bold, fontSize = 10.sp, letterSpacing = 1.1.sp, color = palette.accent)
            Spacer(Modifier.height(6.dp))
            Row(modifier = Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.SpaceBetween) {
                Text("Пауза при отключении наушников", fontSize = 14.sp)
                Switch(
                    checked = state.settings.autoPauseHeadphones,
                    onCheckedChange = onHeadphonesPauseToggle,
                    colors = SwitchDefaults.colors(checkedThumbColor = palette.accent, checkedTrackColor = palette.accent.copy(alpha = 0.35f))
                )
            }
            val cacheMb = String.format(java.util.Locale.US, "%.1f", state.cacheSizeBytes / (1024.0 * 1024.0))
            Row(
                modifier = Modifier
                    .fillMaxWidth()
                    .clip(RoundedCornerShape(12.dp))
                    .background(palette.cardBg)
                    .padding(horizontal = 14.dp, vertical = 10.dp),
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.SpaceBetween
            ) {
                Column(modifier = Modifier.weight(1f)) {
                    Text("Офлайн-кэш предзагрузки", fontSize = 13.sp, fontWeight = FontWeight.Medium)
                    Text("${state.cacheFileCount} треков · $cacheMb МБ (лимит 120 МБ)", color = palette.textSecondary, fontSize = 11.sp)
                }
                TextButton(onClick = onClearCache, enabled = state.cacheSizeBytes > 0L) {
                    Text("Очистить", color = if (state.cacheSizeBytes > 0L) Color(0xFFF87171) else palette.textSecondary.copy(alpha = 0.4f), fontSize = 12.sp)
                }
            }

            Spacer(Modifier.height(16.dp))
            // 3. Внешний вид
            Text("ВНЕШНИЙ ВИД", fontWeight = FontWeight.Bold, fontSize = 10.sp, letterSpacing = 1.1.sp, color = palette.accent)
            Spacer(Modifier.height(6.dp))
            Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                listOf("obsidian" to "Obsidian", "frost" to "Frost", "crimson" to "Crimson", "chameleon" to "Chameleon").forEach { (id, label) ->
                    val active = state.settings.theme == id
                    Box(
                        modifier = Modifier
                            .weight(if (id == "chameleon") 1.36f else 1f)
                            .clip(RoundedCornerShape(10.dp))
                            .background(if (active) palette.accent.copy(alpha = 0.22f) else palette.pillBg)
                            .clickable { onTheme(id) }
                            .padding(vertical = 8.dp),
                        contentAlignment = Alignment.Center
                    ) { Text(label, color = if (active) palette.accent else palette.textPrimary, fontSize = 11.sp, maxLines = 1) }
                }
            }
            Spacer(Modifier.height(10.dp))
            Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                listOf("full" to "120 Hz", "eco" to "30 FPS", "off" to "Выкл").forEach { (id, label) ->
                    val active = state.settings.eyeMode == id
                    Box(
                        modifier = Modifier
                            .weight(1f)
                            .clip(RoundedCornerShape(10.dp))
                            .background(if (active) palette.accent.copy(alpha = 0.22f) else palette.pillBg)
                            .clickable { onEyeMode(id) }
                            .padding(vertical = 8.dp),
                        contentAlignment = Alignment.Center
                    ) { Text(label, color = if (active) palette.accent else palette.textPrimary, fontSize = 13.sp) }
                }
            }
            Spacer(Modifier.height(8.dp))
            Row(modifier = Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.SpaceBetween) {
                Text("Волна-визуализатор вокруг глаза", fontSize = 14.sp)
                Switch(
                    checked = state.settings.eyeVisualizer,
                    onCheckedChange = onVisualizerToggle,
                    colors = SwitchDefaults.colors(checkedThumbColor = palette.accent, checkedTrackColor = palette.accent.copy(alpha = 0.35f))
                )
            }
            Row(modifier = Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.SpaceBetween) {
                Text("Анимированная заставка при запуске", fontSize = 14.sp)
                Switch(
                    checked = state.settings.showStartupIntro,
                    onCheckedChange = onStartupIntroToggle,
                    colors = SwitchDefaults.colors(checkedThumbColor = palette.accent, checkedTrackColor = palette.accent.copy(alpha = 0.35f))
                )
            }

            Spacer(Modifier.height(10.dp))
            OutlinedButton(
                onClick = onCheckUpdate,
                enabled = !state.checkingUpdate,
                modifier = Modifier.fillMaxWidth()
            ) {
                if (state.checkingUpdate) {
                    CircularProgressIndicator(modifier = Modifier.size(14.dp), strokeWidth = 2.dp, color = palette.accent)
                    Spacer(Modifier.width(8.dp))
                }
                Text(
                    if (state.checkingUpdate) "Проверяем..." else "Проверить обновление (v${FrostViewModel.APP_VERSION})",
                    color = palette.textPrimary,
                    fontSize = 12.sp
                )
            }
            Spacer(Modifier.height(22.dp))
        }
    }
}

@Composable
private fun PcSyncDialog(
    palette: FrostPalette,
    onDiscover: ((String?, String?) -> Unit) -> Unit,
    onSync: (String, String, (Boolean, String) -> Unit) -> Unit,
    onDismiss: () -> Unit
) {
    var hostPort by remember { mutableStateOf("") }
    var pin by remember { mutableStateOf("") }
    var scanning by remember { mutableStateOf(true) }
    var foundPc by remember { mutableStateOf(false) }
    var showManual by remember { mutableStateOf(false) }
    var status by remember { mutableStateOf("Ищем твой ПК Eye в Wi-Fi...") }
    var busy by remember { mutableStateOf(false) }

    fun startScan() {
        scanning = true
        foundPc = false
        status = "Ищем твой ПК Eye в Wi-Fi...\nОткрой на ПК: Настройки → «Wi-Fi → Телефон»"
        onDiscover { foundHost, foundPin ->
            scanning = false
            if (!foundHost.isNullOrBlank() && !foundPin.isNullOrBlank()) {
                hostPort = foundHost
                pin = foundPin
                foundPc = true
                status = "ПК найден! Нажми «Синхронизировать», чтобы перенести плейлисты, избранное, историю и настройки."
            } else {
                status = "ПК пока не найден. Убедись, что на ПК открыто окно «Wi-Fi → Телефон» и оба устройства в одной Wi-Fi сети."
            }
        }
    }

    LaunchedEffect(Unit) { startScan() }

    AlertDialog(
        onDismissRequest = onDismiss,
        containerColor = palette.bgBottom,
        title = { Text("Синхронизация с ПК", color = palette.textPrimary, fontSize = 17.sp, fontWeight = FontWeight.SemiBold) },
        text = {
            Column(
                modifier = Modifier.fillMaxWidth(),
                horizontalAlignment = Alignment.CenterHorizontally,
                verticalArrangement = Arrangement.spacedBy(12.dp)
            ) {
                if (scanning || busy) {
                    CircularProgressIndicator(color = palette.accent, modifier = Modifier.size(32.dp), strokeWidth = 2.5.dp)
                }
                Text(status, color = if (foundPc) palette.textPrimary else palette.textSecondary, fontSize = 13.sp, textAlign = TextAlign.Center)

                if (showManual) {
                    OutlinedTextField(
                        value = hostPort,
                        onValueChange = { hostPort = it },
                        label = { Text("Адрес ПК") },
                        singleLine = true,
                        modifier = Modifier.fillMaxWidth()
                    )
                    OutlinedTextField(
                        value = pin,
                        onValueChange = { pin = it },
                        label = { Text("Код с экрана ПК") },
                        singleLine = true,
                        modifier = Modifier.fillMaxWidth()
                    )
                } else if (!scanning && !foundPc) {
                    TextButton(onClick = { showManual = true }) {
                        Text("Ввести вручную", color = palette.textSecondary, fontSize = 12.sp)
                    }
                }
            }
        },
        confirmButton = {
            if (foundPc || (showManual && hostPort.isNotBlank() && pin.isNotBlank())) {
                Button(
                    enabled = !busy,
                    onClick = {
                        busy = true
                        status = "Переносим медиатеку и настройки..."
                        onSync(hostPort, pin) { ok, msg ->
                            busy = false
                            status = msg
                            if (ok) onDismiss()
                        }
                    },
                    colors = ButtonDefaults.buttonColors(containerColor = palette.accent, contentColor = Color(0xFF0A0B0F))
                ) {
                    Text(if (busy) "Перенос..." else "Синхронизировать")
                }
            } else {
                Button(
                    enabled = !scanning,
                    onClick = { startScan() },
                    colors = ButtonDefaults.buttonColors(containerColor = palette.accent.copy(alpha = 0.22f), contentColor = palette.accent)
                ) {
                    Text(if (scanning) "Поиск..." else "Искать снова")
                }
            }
        },
        dismissButton = {
            TextButton(onClick = onDismiss) { Text("Закрыть", color = palette.textSecondary) }
        }
    )
}
