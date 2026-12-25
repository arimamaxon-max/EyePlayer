package com.frosteye.player.ui

import android.graphics.Bitmap
import android.graphics.Canvas as AndroidCanvas
import android.graphics.Paint
import android.graphics.Typeface
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.gestures.detectDragGestures
import androidx.compose.foundation.gestures.detectTapGestures
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableFloatStateOf
import androidx.compose.runtime.mutableLongStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.runtime.withFrameNanos
import androidx.compose.ui.Modifier
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.FilterQuality
import androidx.compose.ui.graphics.Path
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.unit.IntOffset
import androidx.compose.ui.unit.IntSize
import androidx.compose.ui.unit.dp
import kotlin.math.PI
import kotlin.math.abs
import kotlin.math.atan2
import kotlin.math.cos
import kotlin.math.exp
import kotlin.math.floor
import kotlin.math.min
import kotlin.math.pow
import kotlin.math.sin
import kotlin.math.sqrt

private const val CELL_W = 5
private const val CELL_H = 9
private const val GRID_COLS = 104
private const val GRID_ROWS = 48
private const val BUF_W = GRID_COLS * CELL_W
private const val BUF_H = GRID_ROWS * CELL_H

private const val RAMP_CHARS = " .,:;-=+*#%@8BWM"
private const val RAMP_COUNT = 16

private class GlyphAtlas {
    val glyphs: Array<IntArray> = Array(RAMP_COUNT) { IntArray(CELL_W * CELL_H) }

    init {
        val bmp = Bitmap.createBitmap(CELL_W, CELL_H, Bitmap.Config.ARGB_8888)
        val canvas = AndroidCanvas(bmp)
        val paint = Paint(Paint.ANTI_ALIAS_FLAG).apply {
            typeface = Typeface.create(Typeface.MONOSPACE, Typeface.BOLD)
            textSize = 8.2f
            textAlign = Paint.Align.CENTER
            color = android.graphics.Color.WHITE
        }
        val tmp = IntArray(CELL_W * CELL_H)
        for (idx in 1 until RAMP_COUNT) {
            bmp.eraseColor(android.graphics.Color.TRANSPARENT)
            canvas.drawText(RAMP_CHARS[idx].toString(), CELL_W * 0.5f, CELL_H * 0.82f, paint)
            bmp.getPixels(tmp, 0, CELL_W, 0, 0, CELL_W, CELL_H)
            for (p in tmp.indices) {
                glyphs[idx][p] = (tmp[p] ushr 24) and 0xFF
            }
        }
        bmp.recycle()
    }
}

@Composable
fun AsciiEyeCanvas(
    isPlaying: Boolean,
    theme: String,
    eyeMode: String,
    visualizerEnabled: Boolean,
    modifier: Modifier = Modifier
) {
    val palette = remember(theme) { FrostThemes.forName(theme) }
    val atlas = remember { GlyphAtlas() }
    val bitmap = remember { Bitmap.createBitmap(BUF_W, BUF_H, Bitmap.Config.ARGB_8888) }
    val pixelBuf = remember { IntArray(BUF_W * BUF_H) }
    val rowScratch = remember { IntArray(BUF_W) }

    val aspect = remember { BUF_W.toFloat() / BUF_H.toFloat() }
    val colEx = remember {
        FloatArray(GRID_COLS) { gx ->
            val nx = ((gx + 0.5f) / GRID_COLS * 2f - 1f) * aspect
            nx * 0.72f
        }
    }
    val rowEy = remember {
        FloatArray(GRID_ROWS) { gy ->
            val ny = (gy + 0.5f) / GRID_ROWS * 2f - 1f
            ny * 1.05f
        }
    }
    val cellHash = remember {
        FloatArray(GRID_COLS * GRID_ROWS) { idx ->
            val gx = idx % GRID_COLS
            val gy = idx / GRID_COLS
            val h = ((gx * 73856093) xor (gy * 19349663) xor 0x5A17) and 0xFFFF
            h / 65535f
        }
    }

    var timeSec by remember { mutableFloatStateOf(0f) }
    var wakeTimer by remember { mutableFloatStateOf(0f) }
    var targetGazeX by remember { mutableFloatStateOf(0f) }
    var targetGazeY by remember { mutableFloatStateOf(0f) }
    var idleTimer by remember { mutableFloatStateOf(2f) }
    var saccadeTimer by remember { mutableFloatStateOf(0f) }
    var saccadeX by remember { mutableFloatStateOf(0f) }
    var saccadeY by remember { mutableFloatStateOf(0f) }
    var yaw by remember { mutableFloatStateOf(0f) }
    var pitch by remember { mutableFloatStateOf(0f) }
    var pupilScale by remember { mutableFloatStateOf(1f) }
    var lidOpen by remember { mutableFloatStateOf(0.05f) }
    var blinkTimer by remember { mutableFloatStateOf(3.0f) }
    var blinkProgress by remember { mutableFloatStateOf(-1f) }
    var lastBlinkAge by remember { mutableFloatStateOf(10f) }
    var glitchBurstTime by remember { mutableFloatStateOf(-10f) }
    var glitchGain by remember { mutableFloatStateOf(1f) }
    var frameTick by remember { mutableLongStateOf(0L) }

    LaunchedEffect(eyeMode, isPlaying) {
        if (eyeMode == "off") {
            wakeTimer = 1.0f
            lidOpen = 1.0f
            frameTick++
            return@LaunchedEffect
        }
        var lastNs = 0L
        var ecoAccum = 0f
        while (true) {
            withFrameNanos { frameNs ->
                if (lastNs == 0L) lastNs = frameNs
                val rawDt = ((frameNs - lastNs) / 1_000_000_000f).coerceIn(0.001f, 0.05f)
                lastNs = frameNs

                if (eyeMode == "eco") {
                    ecoAccum += rawDt
                    if (ecoAccum < 0.032f) return@withFrameNanos
                }
                val dt = if (eyeMode == "eco") ecoAccum.also { ecoAccum = 0f } else rawDt

                timeSec += dt
                wakeTimer += dt
                idleTimer += dt
                lastBlinkAge += dt

                var gxTarget = targetGazeX
                var gyTarget = targetGazeY
                if (idleTimer > 1.8f) {
                    saccadeTimer -= dt
                    if (saccadeTimer <= 0f) {
                        saccadeTimer = 1.1f + ((timeSec * 13.7f) % 1.8f)
                        saccadeX = sin(timeSec * 2.71f) * 0.56f
                        saccadeY = cos(timeSec * 1.93f) * 0.34f
                    }
                    gxTarget = saccadeX + sin(timeSec * 1.9f) * 0.018f
                    gyTarget = saccadeY + cos(timeSec * 1.3f + 1.8f) * 0.014f
                }

                val prevYaw = yaw
                val prevPitch = pitch
                val followRate = 1f - exp(-14f * dt)
                yaw += (gxTarget * 0.52f - yaw) * followRate
                pitch += (gyTarget * 0.44f - pitch) * followRate

                val speed = sqrt((yaw - prevYaw) * (yaw - prevYaw) + (pitch - prevPitch) * (pitch - prevPitch)) / dt.coerceAtLeast(0.004f)
                if (speed > 1.8f && (timeSec - glitchBurstTime) > 1.6f) {
                    glitchBurstTime = timeSec
                    glitchGain = 0.90f
                }

                val beat = if (isPlaying) {
                    (0.14f + 0.14f * sin(timeSec * 5.2f) + 0.06f * cos(timeSec * 2.3f))
                } else {
                    sin(timeSec * 1.22f) * 0.04f + sin(timeSec * 2.06f + 1.4f) * 0.02f
                }
                if (isPlaying && beat > 0.28f && (timeSec - glitchBurstTime) > 1.5f) {
                    glitchBurstTime = timeSec
                    glitchGain = 0.72f
                }

                val dist = sqrt(gxTarget * gxTarget + gyTarget * gyTarget)
                val reflex = if (lastBlinkAge < 1.1f) (0.09f * sin(PI.toFloat() * lastBlinkAge / 1.1f)) else 0f
                val targetPupil = 0.96f - (1f - dist * 1.35f).coerceIn(0f, 1f) * 0.16f + beat - reflex
                pupilScale += (targetPupil - pupilScale) * (1f - exp(-8f * dt))

                val wakeProg = (wakeTimer / 0.65f).coerceIn(0f, 1f)
                val invW = 1f - wakeProg
                val wakeOpen = 1f - invW * invW * invW

                blinkTimer -= dt
                if (blinkTimer <= 0f && blinkProgress < 0f && wakeProg >= 1f) {
                    blinkProgress = 0f
                    blinkTimer = 3.0f + ((timeSec * 7.3f) % 4.0f)
                }
                var autoBlink = 1f
                if (blinkProgress >= 0f) {
                    blinkProgress += dt * 4.9f
                    if (blinkProgress >= 1f) {
                        blinkProgress = -1f
                        lastBlinkAge = 0f
                    } else {
                        autoBlink = 1f - sin(blinkProgress * PI.toFloat()) * 0.97f
                    }
                }
                val downDrop = maxOf(0f, pitch) * 0.12f
                lidOpen = maxOf(0.02f, wakeOpen * autoBlink * (1f - downDrop))

                frameTick++
            }
        }
    }

    val outerPath = remember { Path() }
    val innerPath = remember { Path() }

    Canvas(
        modifier = modifier
            .pointerInput(Unit) {
                detectTapGestures { offset ->
                    val cx = size.width * 0.5f
                    val cy = size.height * 0.5f
                    targetGazeX = ((offset.x - cx) / (size.width * 0.45f)).coerceIn(-0.9f, 0.9f)
                    targetGazeY = ((offset.y - cy) / (size.height * 0.45f)).coerceIn(-0.8f, 0.8f)
                    idleTimer = 0f
                    if (blinkProgress < 0f) blinkProgress = 0f
                    glitchBurstTime = timeSec
                    glitchGain = 0.95f
                }
            }
            .pointerInput(Unit) {
                detectDragGestures { change, _ ->
                    val cx = size.width * 0.5f
                    val cy = size.height * 0.5f
                    targetGazeX = ((change.position.x - cx) / (size.width * 0.45f)).coerceIn(-0.9f, 0.9f)
                    targetGazeY = ((change.position.y - cy) / (size.height * 0.45f)).coerceIn(-0.8f, 0.8f)
                    idleTimer = 0f
                }
            }
    ) {
        @Suppress("UNUSED_EXPRESSION")
        frameTick

        val w = size.width
        val h = size.height
        val cx = w * 0.5f
        val cy = h * 0.5f
        val beatEnergy = if (isPlaying) {
            (0.42f + 0.36f * sin(timeSec * 4.4f) + 0.22f * cos(timeSec * 7.8f)).coerceIn(0f, 1f)
        } else 0.0f

        val auraRadius = min(w, h) * (0.54f + beatEnergy * 0.05f)
        drawCircle(
            brush = Brush.radialGradient(
                colors = listOf(
                    palette.accent.copy(alpha = if (isPlaying) 0.16f + beatEnergy * 0.08f else 0.07f),
                    palette.accent.copy(alpha = 0.03f),
                    Color.Transparent
                ),
                center = Offset(cx, cy),
                radius = auraRadius
            ),
            radius = auraRadius,
            center = Offset(cx, cy)
        )

        if (visualizerEnabled) {
            val baseRx = min(w * 0.45f, h * 0.58f)
            val baseRy = baseRx * 0.62f
            val segs = 56
            outerPath.reset()
            innerPath.reset()
            val amp = if (isPlaying) 1.0f else 0.14f
            for (i in 0 until segs) {
                val t = (i.toFloat() / segs) * (2f * PI.toFloat())
                val ct = cos(t)
                val st = sin(t)
                val wave = 0.5f + 0.5f * sin(t * 5f + timeSec * 3.8f) * cos(t * 3f - timeSec * 2.4f)
                val disp = (wave * 14f + beatEnergy * 11f) * amp * density
                val ox = cx + ct * (baseRx + disp)
                val oy = cy + st * (baseRy + disp * 0.85f)
                val ix = cx + ct * (baseRx * 0.90f - disp * 0.36f)
                val iy = cy + st * (baseRy * 0.90f - disp * 0.32f)
                if (i == 0) {
                    outerPath.moveTo(ox, oy)
                    innerPath.moveTo(ix, iy)
                } else {
                    outerPath.lineTo(ox, oy)
                    innerPath.lineTo(ix, iy)
                }
            }
            outerPath.close()
            innerPath.close()
            drawPath(outerPath, palette.accent.copy(alpha = if (isPlaying) 0.32f else 0.09f), style = Stroke(width = 1.3f * density))
            drawPath(innerPath, palette.accent.copy(alpha = if (isPlaying) 0.15f else 0.04f), style = Stroke(width = 0.85f * density))
        }

        pixelBuf.fill(0)

        val eyeRadius = 0.74f
        val eyeRadiusSq = eyeRadius * eyeRadius
        val invRadius = 1f / eyeRadius
        val cosY = cos(yaw)
        val sinY = sin(yaw)
        val cosP = cos(pitch)
        val sinP = sin(pitch)

        val fx = sinY * cosP
        val fy = sinP
        val fz = cosY * cosP

        val baseIrisR = 0.55f
        val corneaR = 0.72f
        val limbusZ = sqrt((1f - baseIrisR * baseIrisR).coerceAtLeast(0.05f))
        val capCenter = limbusZ - sqrt((corneaR * corneaR - baseIrisR * baseIrisR).coerceAtLeast(0.01f))

        val pupilRatio = 0.45f * pupilScale
        val glowBoost = if (isPlaying) (1.06f + beatEnergy * 0.28f) else 1.0f
        val lidSpan = 0.96f
        val invLidSpan = 1f / lidSpan
        val lidMaxOpen = 0.55f * lidOpen

        val isCrimson = theme == "crimson"
        val isFrost = theme == "frost"

        fun blitGlyph(glyphIdx: Int, cellX: Int, cellY: Int, argb: Int) {
            val gAlpha = atlas.glyphs[glyphIdx]
            val cR = (argb ushr 16) and 0xFF
            val cG = (argb ushr 8) and 0xFF
            val cB = argb and 0xFF
            for (ly in 0 until CELL_H) {
                val py = cellY + ly
                if (py !in 0 until BUF_H) continue
                val rowOff = py * BUF_W
                val gOff = ly * CELL_W
                for (lx in 0 until CELL_W) {
                    val a = gAlpha[gOff + lx]
                    if (a < 20) continue
                    val px = cellX + lx
                    if (px !in 0 until BUF_W) continue
                    pixelBuf[rowOff + px] = (a shl 24) or (cR shl 16) or (cG shl 8) or cB
                }
            }
        }

        for (gy in 0 until GRID_ROWS) {
            val ey = rowEy[gy]
            val pyStart = gy * CELL_H
            for (gx in 0 until GRID_COLS) {
                val ex = colEx[gx]
                val lidX = ex * invLidSpan
                val lidCurve = 1f - lidX * lidX
                val seamY = 0.03f * lidX
                val topLimit = if (lidCurve > 0f) (seamY - lidMaxOpen * lidCurve * 1.06f) else seamY
                val botLimit = if (lidCurve > 0f) (seamY + lidMaxOpen * lidCurve * 0.94f) else seamY

                val insideLid = lidCurve > 0.01f && ey > topLimit && ey < botLimit && lidOpen > 0.03f
                val r2 = ex * ex + ey * ey
                val hash = cellHash[gy * GRID_COLS + gx]

                if (insideLid && r2 < eyeRadiusSq) {
                    val sx = ex * invRadius
                    val sy = ey * invRadius
                    val szSq = 1f - sx * sx - sy * sy
                    val sz = if (szSq > 0f) sqrt(szSq) else 0f

                    val lx = sx * cosY - sz * sinY
                    val rz1 = sx * sinY + sz * cosY
                    val ly = sy * cosP - rz1 * sinP
                    val lz = (sy * sinP + rz1 * cosP).coerceAtLeast(0.04f)

                    val rad = sqrt(lx * lx + ly * ly)
                    val ang = atan2(ly, lx)

                    val limbWobble = baseIrisR * (1f + 0.014f * sin(3f * ang + 0.4f) + 0.011f * sin(7f * ang))
                    val pupWobble = limbWobble * pupilRatio * (1f + 0.042f * cos(ang + 0.3f) + 0.022f * sin(5f * ang - 0.6f))

                    val span = (botLimit - topLimit).coerceAtLeast(0.05f)
                    val distTop = (ey - topLimit) / span
                    val distBot = (botLimit - ey) / span
                    val lidShadow = (minOf(distTop, distBot) * 4.2f).coerceIn(0.14f, 1f)
                    val upperCast = (distTop * 2.8f + 0.28f).coerceIn(0.25f, 1f)

                    val light = 0.18f + 0.64f * maxOf(0f, -0.35f * sx - 0.41f * sy + 0.84f * sz) + 0.34f * sz
                    val edgeFade = ((abs(sx) - 0.56f) / 0.38f).coerceIn(0f, 1f)
                    val cornerOcc = 1f - 0.82f * edgeFade * edgeFade * (3f - 2f * edgeFade)
                    val grain = (hash - 0.5f) * 0.07f

                    val ccx = (sx - capCenter * fx) / corneaR
                    val ccy = (sy - capCenter * fy) / corneaR
                    val cczSq = 1f - ccx * ccx - ccy * ccy
                    var reflection = 0f
                    if (cczSq > 0f) {
                        val ccz = sqrt(cczSq)
                        if (capCenter * fz + corneaR * ccz > sz - 0.06f) {
                            val keyDot = (-0.14f * ccx - 0.18f * ccy + 0.973f * ccz).coerceIn(0f, 1f)
                            val fillDot = (0.30f * ccx + 0.16f * ccy + 0.940f * ccz).coerceIn(0f, 1f)
                            reflection = (0.95f * keyDot.pow(150f) + 0.14f * keyDot.pow(26f) + 0.34f * fillDot.pow(200f)).coerceIn(0f, 1f)
                        }
                    }

                    val rCol: Float
                    val gCol: Float
                    val bCol: Float
                    val lum: Float

                    if (rad < pupWobble) {
                        val pNorm = rad / pupWobble.coerceAtLeast(0.02f)
                        val dark = 0.02f + 0.06f * pNorm * pNorm
                        lum = (dark * lidShadow + reflection * 0.95f).coerceIn(0f, 1f)
                        rCol = (dark * 0.8f + reflection * 0.98f).coerceIn(0f, 1f)
                        gCol = (dark * 0.9f + reflection * 0.99f).coerceIn(0f, 1f)
                        bCol = (dark * 1.1f + reflection).coerceIn(0f, 1f)
                    } else if (rad < limbWobble) {
                        val t = (rad - pupWobble) / (limbWobble - pupWobble).coerceAtLeast(0.02f)
                        val fibers = 0.55f + 0.25f * sin(ang * 28f + t * 4.5f) + 0.15f * sin(ang * 53f - t * 9f + 1.3f)
                        val collarette = exp(-((t - 0.32f) * (t - 0.32f)) * 26f)
                        val limbalRing = 1f - ((t - 0.78f) / 0.22f).coerceIn(0f, 1f) * 0.74f
                        val shade = ((0.36f + fibers * 0.56f + collarette * 0.42f) * limbalRing * light * upperCast * lidShadow * glowBoost + grain).coerceIn(0.06f, 1.25f)
                        val irR: Float
                        val irG: Float
                        val irB: Float
                        if (isCrimson) {
                            irR = (shade * (1.08f + collarette * 0.22f)).coerceIn(0f, 1f)
                            irG = (shade * (0.14f + collarette * 0.24f)).coerceIn(0f, 1f)
                            irB = (shade * (0.18f + collarette * 0.15f)).coerceIn(0f, 1f)
                        } else if (isFrost) {
                            irR = (shade * (0.20f + collarette * 0.42f)).coerceIn(0f, 1f)
                            irG = (shade * (0.74f + collarette * 0.28f)).coerceIn(0f, 1f)
                            irB = (shade * (1.12f + collarette * 0.18f)).coerceIn(0f, 1f)
                        } else {
                            irR = (shade * 0.92f).coerceIn(0f, 1f)
                            irG = (shade * 0.96f).coerceIn(0f, 1f)
                            irB = (shade * 1.04f).coerceIn(0f, 1f)
                        }
                        rCol = irR * (1f - reflection) + 0.98f * reflection
                        gCol = irG * (1f - reflection) + 0.99f * reflection
                        bCol = irB * (1f - reflection) + 1.00f * reflection
                        lum = (shade * 0.88f + reflection * 0.95f).coerceIn(0.05f, 1f)
                    } else {
                        val scl = ((light * 0.84f + grain) * cornerOcc * upperCast * lidShadow).coerceIn(0.05f, 0.95f)
                        val sr = scl * (if (isCrimson) 0.96f else if (isFrost) 0.88f else 0.90f)
                        val sg = scl * (if (isCrimson) 0.87f else if (isFrost) 0.93f else 0.92f)
                        val sb = scl * (if (isCrimson) 0.90f else if (isFrost) 0.99f else 0.96f)
                        rCol = sr * (1f - reflection * 0.8f) + 0.98f * reflection * 0.8f
                        gCol = sg * (1f - reflection * 0.8f) + 0.99f * reflection * 0.8f
                        bCol = sb * (1f - reflection * 0.8f) + 1.00f * reflection * 0.8f
                        lum = (scl * 0.92f + reflection * 0.7f).coerceIn(0.04f, 1f)
                    }

                    val glyphIdx = (lum * (RAMP_COUNT - 1) + 0.5f).toInt().coerceIn(1, RAMP_COUNT - 1)
                    val argb = (255 shl 24) or
                        ((rCol * 255f).toInt().coerceIn(0, 255) shl 16) or
                        ((gCol * 255f).toInt().coerceIn(0, 255) shl 8) or
                        (bCol * 255f).toInt().coerceIn(0, 255)
                    blitGlyph(glyphIdx, gx * CELL_W, pyStart, argb)
                } else {
                    val ellX = ex / 1.18f
                    val ellY = ey / 0.78f
                    val fieldR2 = ellX * ellX + ellY * ellY
                    if (fieldR2 < 1.32f) {
                        val env = exp(-fieldR2 * 2.2f)
                        val distToLid = if (lidCurve > 0f) {
                            minOf(abs(ey - topLimit), abs(ey - botLimit))
                        } else {
                            sqrt((abs(ex) - lidSpan) * (abs(ex) - lidSpan) + (ey - seamY) * (ey - seamY))
                        }
                        val rimGlow = exp(-distToLid * 12f) * (if (lidCurve > 0f) 0.54f else 0.16f)
                        val creaseDist = abs(ey - (topLimit - 0.14f - (1f - lidOpen) * 0.06f))
                        val creaseShadow = if (lidCurve > 0.05f) (1f - 0.52f * exp(-creaseDist * 18f)) else 1f
                        val closedSeam = if (lidOpen < 0.15f && lidCurve > 0f && abs(ey - seamY) < 0.035f) 0.12f else 1f
                        val skinWave = 0.5f + 0.5f * sin(ex * 7.5f + ey * 9.0f + timeSec * 0.35f)
                        val skinLum = ((env * (0.28f + skinWave * 0.14f) + rimGlow * env) * creaseShadow * closedSeam + (hash - 0.5f) * 0.06f).coerceIn(0f, 0.72f)
                        if (skinLum > 0.055f) {
                            val glyphIdx = (skinLum * (RAMP_COUNT - 1) + 0.5f).toInt().coerceIn(1, RAMP_COUNT - 1)
                            val tintR = if (isCrimson) 0.90f else if (isFrost) 0.80f else 0.88f
                            val tintG = if (isCrimson) 0.78f else if (isFrost) 0.86f else 0.88f
                            val tintB = if (isCrimson) 0.80f else if (isFrost) 0.96f else 0.91f
                            val argb = (255 shl 24) or
                                ((skinLum * 215f * tintR).toInt().coerceIn(0, 255) shl 16) or
                                ((skinLum * 215f * tintG).toInt().coerceIn(0, 255) shl 8) or
                                (skinLum * 215f * tintB).toInt().coerceIn(0, 255)
                            blitGlyph(glyphIdx, gx * CELL_W, pyStart, argb)
                        }
                    }
                }
            }
        }

        bitmap.setPixels(pixelBuf, 0, BUF_W, 0, 0, BUF_W, BUF_H)

        val scale = min(w / BUF_W.toFloat(), h / BUF_H.toFloat()) * 0.98f
        val dstW = (BUF_W * scale).toInt().coerceAtLeast(1)
        val dstH = (BUF_H * scale).toInt().coerceAtLeast(1)
        val dstX = ((w - dstW) * 0.5f).toInt()
        val dstY = ((h - dstH) * 0.5f).toInt()

        drawImage(
            image = bitmap.asImageBitmap(),
            dstOffset = IntOffset(dstX, dstY),
            dstSize = IntSize(dstW, dstH),
            filterQuality = FilterQuality.Medium
        )

        // Subtle organic solar cornea reflection gliding with eye gaze & fading cleanly during blinks
        if (lidOpen > 0.25f) {
            val openVis = ((lidOpen - 0.25f) / 0.75f).coerceIn(0f, 1f)
            val eyeScale = min(dstW, dstH) * 0.42f
            val glintCol = when (theme) {
                "crimson" -> Color(0xFFFFD7CE)
                "frost" -> Color(0xFFE0F4FF)
                else -> Color(0xFFFFF0DA)
            }
            val gxOff = sin(yaw) * eyeScale * 0.36f
            val gyOff = sin(pitch) * eyeScale * 0.28f
            val gx = cx + eyeScale * 0.26f + gxOff + sin(timeSec * 0.7f) * 2.dp.toPx()
            val gy = cy - eyeScale * 0.26f + gyOff + cos(timeSec * 0.55f) * 1.5.dp.toPx()
            val glintR = eyeScale * (0.28f + beatEnergy * 0.06f)
            drawCircle(
                brush = Brush.radialGradient(
                    colors = listOf(
                        glintCol.copy(alpha = (0.18f + beatEnergy * 0.07f) * openVis),
                        Color.Transparent
                    ),
                    center = Offset(gx, gy),
                    radius = glintR
                ),
                radius = glintR,
                center = Offset(gx, gy)
            )
            // Soft curved wet-cornea crescent highlight hugging upper-right curve
            val arcR = eyeScale * 0.46f
            drawArc(
                color = Color.White.copy(alpha = (0.28f + beatEnergy * 0.08f) * openVis),
                startAngle = -66f + sin(timeSec * 0.45f) * 4f,
                sweepAngle = 34f,
                useCenter = false,
                topLeft = Offset(cx + gxOff * 0.65f - arcR, cy + gyOff * 0.65f - arcR),
                size = androidx.compose.ui.geometry.Size(arcR * 2f, arcR * 2f),
                style = Stroke(width = 1.6.dp.toPx(), cap = androidx.compose.ui.graphics.StrokeCap.Round)
            )
            // Faint warm lower-left opposing fill reflection
            val rimR = eyeScale * 0.50f
            drawArc(
                color = glintCol.copy(alpha = 0.13f * openVis),
                startAngle = 118f,
                sweepAngle = 30f,
                useCenter = false,
                topLeft = Offset(cx + gxOff * 0.65f - rimR, cy + gyOff * 0.65f - rimR),
                size = androidx.compose.ui.geometry.Size(rimR * 2f, rimR * 2f),
                style = Stroke(width = 1.1.dp.toPx(), cap = androidx.compose.ui.graphics.StrokeCap.Round)
            )
        }
    }
}
