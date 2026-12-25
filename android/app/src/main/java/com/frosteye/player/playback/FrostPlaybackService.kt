package com.frosteye.player.playback

import android.app.PendingIntent
import android.content.Intent
import androidx.annotation.OptIn
import androidx.media3.common.AudioAttributes
import androidx.media3.common.C
import androidx.media3.common.ForwardingPlayer
import androidx.media3.common.Player
import androidx.media3.common.util.UnstableApi
import androidx.media3.datasource.DefaultDataSource
import androidx.media3.exoplayer.DefaultLoadControl
import androidx.media3.exoplayer.ExoPlayer
import androidx.media3.exoplayer.source.DefaultMediaSourceFactory
import androidx.media3.session.MediaSession
import androidx.media3.session.MediaSessionService
import com.frosteye.player.MainActivity
import com.frosteye.player.data.SettingsRepository
import com.frosteye.player.data.YouTubeService

@OptIn(UnstableApi::class)
class FrostPlaybackService : MediaSessionService() {
    private var player: ExoPlayer? = null
    private var mediaSession: MediaSession? = null
    private var okHttpDataSourceFactory: OkHttpStreamDataSource.Factory? = null
    private var chunkedDataSourceFactory: ChunkedRangeDataSource.Factory? = null
    private val fxController = AudioFxController()

    override fun onCreate() {
        super.onCreate()
        val settings = SettingsRepository(this).load()
        val audioAttrs = AudioAttributes.Builder()
            .setUsage(C.USAGE_MEDIA)
            .setContentType(C.AUDIO_CONTENT_TYPE_MUSIC)
            .build()

        // Share YouTubeService's warm OkHttp ConnectionPool so ExoPlayer skips DNS/TCP/TLS handshakes!
        val httpFactory = OkHttpStreamDataSource.Factory(
            client = YouTubeService.sharedStreamClient,
            initialUserAgent = YouTubeService.DEFAULT_STREAM_UA,
            defaultRequestProperties = mapOf("Connection" to "keep-alive")
        )
        okHttpDataSourceFactory = httpFactory

        val chunkedHttpFactory = ChunkedRangeDataSource.Factory(httpFactory)
        chunkedDataSourceFactory = chunkedHttpFactory
        val dataSourceFactory = DefaultDataSource.Factory(this, chunkedHttpFactory)

        val loadControl = DefaultLoadControl.Builder()
            .setBufferDurationsMs(
                45_000, // minBufferMs (deep 45s runway — zero micro-stalls on mobile!)
                180_000, // maxBufferMs (buffer up to 3 min ahead without downloading whole 30-min tracks)
                550,    // bufferForPlaybackMs (near-instant start!)
                2_500   // bufferForPlaybackAfterRebufferMs (snappy recovery without stutter loops)
            )
            .setPrioritizeTimeOverSizeThresholds(true)
            .build()

        val exo = ExoPlayer.Builder(this)
            .setLoadControl(loadControl)
            .setMediaSourceFactory(DefaultMediaSourceFactory(dataSourceFactory))
            .setAudioAttributes(audioAttrs, true)
            .setHandleAudioBecomingNoisy(settings.autoPauseHeadphones)
            .setWakeMode(C.WAKE_MODE_NETWORK)
            .build()
        exo.trackSelectionParameters = exo.trackSelectionParameters
            .buildUpon()
            .setTrackTypeDisabled(C.TRACK_TYPE_VIDEO, true)
            .build()

        exo.addListener(object : Player.Listener {
            override fun onAudioSessionIdChanged(audioSessionId: Int) {
                fxController.attachSession(audioSessionId)
            }
        })
        fxController.attachSession(exo.audioSessionId)
        fxController.applySettings(exo, settings.audioPreset, settings.playbackSpeed, settings.eqGains, emptyList(), settings.studioSound)

        val forwarding = object : ForwardingPlayer(exo) {
            override fun getAvailableCommands(): Player.Commands {
                return super.getAvailableCommands().buildUpon()
                    .add(Player.COMMAND_SEEK_TO_NEXT)
                    .add(Player.COMMAND_SEEK_TO_NEXT_MEDIA_ITEM)
                    .add(Player.COMMAND_SEEK_TO_PREVIOUS)
                    .add(Player.COMMAND_SEEK_TO_PREVIOUS_MEDIA_ITEM)
                    .build()
            }

            override fun isCommandAvailable(command: Int): Boolean {
                return when (command) {
                    Player.COMMAND_SEEK_TO_NEXT,
                    Player.COMMAND_SEEK_TO_NEXT_MEDIA_ITEM,
                    Player.COMMAND_SEEK_TO_PREVIOUS,
                    Player.COMMAND_SEEK_TO_PREVIOUS_MEDIA_ITEM -> true
                    else -> super.isCommandAvailable(command)
                }
            }

            override fun seekToNext() {
                onRemoteNext?.invoke() ?: super.seekToNext()
            }

            override fun seekToNextMediaItem() {
                onRemoteNext?.invoke() ?: super.seekToNextMediaItem()
            }

            override fun seekToPrevious() {
                onRemotePrev?.invoke() ?: super.seekToPrevious()
            }

            override fun seekToPreviousMediaItem() {
                onRemotePrev?.invoke() ?: super.seekToPreviousMediaItem()
            }
        }

        val launchIntent = Intent(this, MainActivity::class.java)
        val pending = PendingIntent.getActivity(
            this,
            0,
            launchIntent,
            PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE
        )

        mediaSession = MediaSession.Builder(this, forwarding)
            .setSessionActivity(pending)
            .build()

        player = exo
        activeService = this
    }

    override fun onGetSession(controllerInfo: MediaSession.ControllerInfo): MediaSession? = mediaSession

    override fun onTaskRemoved(rootIntent: Intent?) {
        val p = player
        if (p == null || !p.playWhenReady || p.mediaItemCount == 0) {
            stopSelf()
        }
    }

    override fun onDestroy() {
        activeService = null
        fxController.releaseEffects()
        mediaSession?.run {
            player?.release()
            release()
        }
        mediaSession = null
        player = null
        super.onDestroy()
    }

    fun updateStreamUserAgent(userAgent: String) {
        updateStreamOptions(userAgent, false)
    }

    fun updateStreamOptions(userAgent: String, useChunkedRange: Boolean) {
        try {
            if (userAgent.isNotBlank()) {
                okHttpDataSourceFactory?.setUserAgent(userAgent)
            }
            chunkedDataSourceFactory?.setChunkingEnabled(useChunkedRange)
        } catch (_: Exception) {
        }
    }

    fun updateFx(
        preset: String,
        speed: Float,
        eqGains: List<Float>,
        autoGains: List<Float> = emptyList(),
        studio: Boolean = true
    ) {
        fxController.applySettings(player, preset, speed, eqGains, autoGains, studio)
    }

    fun updateBecomingNoisy(enabled: Boolean) {
        try {
            player?.setHandleAudioBecomingNoisy(enabled)
        } catch (_: Exception) {
        }
    }

    companion object {
        @Volatile
        var activeService: FrostPlaybackService? = null

        @Volatile
        var onRemoteNext: (() -> Unit)? = null

        @Volatile
        var onRemotePrev: (() -> Unit)? = null
    }
}
