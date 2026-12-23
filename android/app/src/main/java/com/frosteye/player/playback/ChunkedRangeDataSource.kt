package com.frosteye.player.playback

import android.net.Uri
import androidx.annotation.OptIn
import androidx.media3.common.C
import androidx.media3.common.util.UnstableApi
import androidx.media3.datasource.DataSource
import androidx.media3.datasource.DataSpec
import androidx.media3.datasource.HttpDataSource
import androidx.media3.datasource.TransferListener

@OptIn(UnstableApi::class)
class ChunkedRangeDataSource(
    private val upstream: HttpDataSource,
    private val chunkSize: Long = 512L * 1024L
) : DataSource {

    class Factory(
        private val upstreamFactory: HttpDataSource.Factory,
        private val chunkSize: Long = 512L * 1024L
    ) : DataSource.Factory {
        override fun createDataSource(): DataSource {
            return ChunkedRangeDataSource(upstreamFactory.createDataSource(), chunkSize)
        }
    }

    private var baseSpec: DataSpec? = null
    private var chunkedMode = false
    private var currentPosition = 0L
    private var knownTotalLength = C.LENGTH_UNSET.toLong()
    private var remainingInChunk = 0L
    private var chunkBytesRead = 0L
    private var chunkOpen = false
    private var eof = false

    override fun addTransferListener(transferListener: TransferListener) {
        upstream.addTransferListener(transferListener)
    }

    override fun open(dataSpec: DataSpec): Long {
        val uriStr = dataSpec.uri.toString()
        val isYtPlayback = uriStr.contains("googlevideo.com/videoplayback", ignoreCase = true) &&
            !uriStr.contains(".m3u8", ignoreCase = true) &&
            !uriStr.contains("/manifest/", ignoreCase = true)

        if (!isYtPlayback || dataSpec.length != C.LENGTH_UNSET.toLong()) {
            chunkedMode = false
            baseSpec = dataSpec
            return upstream.open(dataSpec)
        }

        chunkedMode = true
        baseSpec = dataSpec
        currentPosition = dataSpec.position
        knownTotalLength = dataSpec.uri.getQueryParameter("clen")?.toLongOrNull() ?: C.LENGTH_UNSET.toLong()
        remainingInChunk = 0L
        chunkBytesRead = 0L
        chunkOpen = false
        eof = false

        openNextChunk()
        return if (knownTotalLength > 0L) {
            (knownTotalLength - dataSpec.position).coerceAtLeast(0L)
        } else {
            C.LENGTH_UNSET.toLong()
        }
    }

    private fun openNextChunk() {
        closeChunkQuietly()
        val spec = baseSpec ?: run {
            eof = true
            return
        }
        if (knownTotalLength > 0L && currentPosition >= knownTotalLength) {
            eof = true
            return
        }
        val reqLen = if (knownTotalLength > 0L) {
            minOf(chunkSize, knownTotalLength - currentPosition)
        } else {
            chunkSize
        }
        if (reqLen <= 0L) {
            eof = true
            return
        }

        val chunkSpec = spec.buildUpon()
            .setPosition(currentPosition)
            .setLength(reqLen)
            .build()

        val openedLen = upstream.open(chunkSpec)
        chunkOpen = true
        chunkBytesRead = 0L

        if (knownTotalLength <= 0L) {
            val contentRange = upstream.responseHeaders["Content-Range"]?.firstOrNull()
                ?: upstream.responseHeaders["content-range"]?.firstOrNull()
            val slashIdx = contentRange?.lastIndexOf('/') ?: -1
            if (slashIdx > 0 && slashIdx + 1 < contentRange!!.length) {
                val parsedTotal = contentRange.substring(slashIdx + 1).trim().toLongOrNull()
                if (parsedTotal != null && parsedTotal > 0L) {
                    knownTotalLength = parsedTotal
                }
            }
        }

        remainingInChunk = when {
            openedLen != C.LENGTH_UNSET.toLong() && openedLen > 0L -> openedLen
            knownTotalLength > 0L -> minOf(reqLen, knownTotalLength - currentPosition)
            else -> reqLen
        }
        if (remainingInChunk <= 0L) {
            eof = true
        }
    }

    override fun read(buffer: ByteArray, offset: Int, length: Int): Int {
        if (!chunkedMode) {
            return upstream.read(buffer, offset, length)
        }
        if (length == 0) return 0

        while (true) {
            if (eof) return C.RESULT_END_OF_INPUT
            if (!chunkOpen || remainingInChunk <= 0L) {
                if (knownTotalLength > 0L && currentPosition >= knownTotalLength) {
                    eof = true
                    return C.RESULT_END_OF_INPUT
                }
                openNextChunk()
                if (eof) return C.RESULT_END_OF_INPUT
            }

            val toRead = minOf(length.toLong(), remainingInChunk).toInt()
            val read = upstream.read(buffer, offset, toRead)
            if (read == C.RESULT_END_OF_INPUT) {
                closeChunkQuietly()
                if (knownTotalLength > 0L && currentPosition >= knownTotalLength) {
                    eof = true
                    return C.RESULT_END_OF_INPUT
                }
                if (chunkBytesRead <= 0L) {
                    eof = true
                    return C.RESULT_END_OF_INPUT
                }
                continue
            }
            if (read > 0) {
                currentPosition += read
                remainingInChunk -= read
                chunkBytesRead += read
                return read
            }
            return read
        }
    }

    override fun getUri(): Uri? = upstream.uri ?: baseSpec?.uri

    override fun getResponseHeaders(): Map<String, List<String>> = upstream.responseHeaders

    override fun close() {
        closeChunkQuietly()
        baseSpec = null
        chunkedMode = false
        eof = false
    }

    private fun closeChunkQuietly() {
        if (chunkOpen || !chunkedMode) {
            try {
                upstream.close()
            } catch (_: Exception) {
            }
            chunkOpen = false
        }
    }
}
