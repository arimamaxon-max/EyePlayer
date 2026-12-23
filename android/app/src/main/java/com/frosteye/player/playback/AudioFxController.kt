package com.frosteye.player.playback

import android.media.audiofx.BassBoost
import android.media.audiofx.DynamicsProcessing
import android.media.audiofx.Equalizer
import android.os.Build
import androidx.annotation.RequiresApi
import androidx.media3.common.PlaybackParameters
import androidx.media3.common.Player
import kotlin.math.abs
import kotlin.math.roundToInt

class AudioFxController {
    private var equalizer: Equalizer? = null
    private var bassBoost: BassBoost? = null
    private var dynamics: DynamicsProcessing? = null
    private var attachedSessionId: Int = 0

    private var currentPreset: String = "normal"
    private var currentSpeed: Float = 1.0f
    private var currentEqGains: List<Float> = listOf(0f, 0f, 0f, 0f, 0f)
    private var currentAutoGains: List<Float> = listOf(0f, 0f, 0f, 0f, 0f)
    private var currentStudio: Boolean = true

    fun attachSession(audioSessionId: Int) {
        if (audioSessionId <= 0 || audioSessionId == attachedSessionId) return
        releaseEffects()
        attachedSessionId = audioSessionId

        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.P) {
            attachDynamicsProcessing(audioSessionId)
        }
        if (dynamics == null) {
            try {
                equalizer = Equalizer(0, audioSessionId).apply { enabled = true }
            } catch (_: Exception) {
                equalizer = null
            }
        }
        try {
            bassBoost = BassBoost(0, audioSessionId)
        } catch (_: Exception) {
            bassBoost = null
        }
        applyEffectsOnly()
    }

    @RequiresApi(Build.VERSION_CODES.P)
    private fun attachDynamicsProcessing(audioSessionId: Int) {
        try {
            val cfg = DynamicsProcessing.Config.Builder(
                DynamicsProcessing.VARIANT_FAVOR_FREQUENCY_RESOLUTION,
                2,
                true, 5,   // preEq
                true, 3,   // mbc
                false, 0,  // postEq
                true       // limiter
            ).build()
            dynamics = DynamicsProcessing(0, audioSessionId, cfg).apply { enabled = true }
        } catch (_: Exception) {
            dynamics = null
        }
    }

    fun applySettings(
        player: Player?,
        preset: String,
        speed: Float,
        eqGains: List<Float>,
        autoGains: List<Float> = emptyList(),
        studio: Boolean = true
    ) {
        currentPreset = preset
        currentSpeed = speed.coerceIn(0.75f, 1.50f)
        currentEqGains = (0 until 5).map { (eqGains.getOrNull(it) ?: 0f).coerceIn(-12f, 12f) }
        currentAutoGains = (0 until 5).map { (autoGains.getOrNull(it) ?: 0f).coerceIn(-12f, 12f) }
        currentStudio = studio

        if (player != null) {
            try {
                val params = when (preset) {
                    "slowed" -> PlaybackParameters(0.84f, 0.84f)
                    "nightcore" -> PlaybackParameters(1.18f, 1.18f)
                    else -> PlaybackParameters(currentSpeed, 1.0f)
                }
                player.playbackParameters = params
            } catch (_: Exception) {
            }
        }
        applyEffectsOnly()
    }

    private fun applyEffectsOnly() {
        val combined = (0 until 5).map { idx ->
            var sum = (currentEqGains.getOrElse(idx) { 0f } + currentAutoGains.getOrElse(idx) { 0f })
            if (currentPreset == "bass" && idx == 0) {
                sum += 5f
            }
            sum.coerceIn(-12f, 12f)
        }

        val dp = dynamics
        if (dp != null && Build.VERSION.SDK_INT >= Build.VERSION_CODES.P) {
            applyDynamicsEffects(dp, combined)
        } else {
            try {
                val eq = equalizer
                if (eq != null) {
                    val numBands = eq.numberOfBands.toInt()
                    val range = eq.bandLevelRange
                    val minMb = range.getOrNull(0)?.toInt() ?: -1500
                    val maxMb = range.getOrNull(1)?.toInt() ?: 1500

                    val targetHz = intArrayOf(60, 230, 910, 3600, 14000)
                    for (bandIdx in 0 until numBands) {
                        val centerHz = eq.getCenterFreq(bandIdx.toShort()) / 1000
                        var closest = 0
                        var bestDiff = Int.MAX_VALUE
                        for (t in targetHz.indices) {
                            val d = abs(centerHz - targetHz[t])
                            if (d < bestDiff) {
                                bestDiff = d
                                closest = t
                            }
                        }
                        val gainDb = combined.getOrElse(closest) { 0f }
                        val mb = (gainDb * 100f).roundToInt().coerceIn(minMb, maxMb).toShort()
                        eq.setBandLevel(bandIdx.toShort(), mb)
                    }
                    eq.enabled = combined.any { abs(it) >= 0.15f }
                }
            } catch (_: Exception) {
            }
        }

        try {
            val bass = bassBoost
            if (bass != null) {
                if (currentPreset == "bass") {
                    bass.enabled = true
                    if (bass.strengthSupported) {
                        bass.setStrength(520.toShort())
                    }
                } else {
                    bass.enabled = false
                }
            }
        } catch (_: Exception) {
        }
    }

    @RequiresApi(Build.VERSION_CODES.P)
    private fun applyDynamicsEffects(dp: DynamicsProcessing, combined: List<Float>) {
        try {
            val cutoffs = floatArrayOf(120f, 460f, 1800f, 7000f, 20000f)
            val eqActive = combined.any { abs(it) >= 0.15f }
            val eq = DynamicsProcessing.Eq(true, eqActive, 5)
            for (i in 0 until 5) {
                eq.setBand(i, DynamicsProcessing.EqBand(true, cutoffs[i], combined[i]))
            }
            dp.setPreEqAllChannelsTo(eq)

            val mbc = DynamicsProcessing.Mbc(true, currentStudio, 3)
            mbc.setBand(0, DynamicsProcessing.MbcBand(true, 200f, 10f, 120f, 2.5f, -20f, 6f, -90f, 1f, 0f, 2f))
            mbc.setBand(1, DynamicsProcessing.MbcBand(true, 4000f, 8f, 100f, 2.0f, -18f, 6f, -90f, 1f, 0f, 1.5f))
            mbc.setBand(2, DynamicsProcessing.MbcBand(true, 20000f, 5f, 80f, 2.0f, -22f, 6f, -90f, 1f, 0f, 2f))
            dp.setMbcAllChannelsTo(mbc)

            val limiterActive = currentStudio || combined.any { it >= 0.15f }
            dp.setLimiterAllChannelsTo(
                DynamicsProcessing.Limiter(true, limiterActive, 0, 1f, 60f, 10f, -1.5f, 0f)
            )
        } catch (_: Exception) {
        }
    }

    fun releaseEffects() {
        attachedSessionId = 0
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.P) {
            try { dynamics?.release() } catch (_: Exception) { }
        }
        dynamics = null
        try { equalizer?.release() } catch (_: Exception) { }
        try { bassBoost?.release() } catch (_: Exception) { }
        equalizer = null
        bassBoost = null
    }
}
