package com.frosteye.player.playback

import android.net.Uri
import androidx.annotation.OptIn
import androidx.media3.common.C
import androidx.media3.common.PlaybackException
import androidx.media3.common.util.UnstableApi
import androidx.media3.datasource.BaseDataSource
import androidx.media3.datasource.DataSourceException
import androidx.media3.datasource.DataSpec
import androidx.media3.datasource.HttpDataSource
import okhttp3.OkHttpClient
import okhttp3.Request
import okhttp3.Response
import okhttp3.ResponseBody
import java.io.IOException
import java.io.InputStream
import java.io.InterruptedIOException

/**
 * Lightweight, zero-extra-dependency Media3 HttpDataSource backed by a shared OkHttpClient.
 * Reuses YouTubeService's warm HTTP/2 + TLS ConnectionPool so playback starts immediately
 * after resolve/probe with zero extra DNS/TCP/TLS handshakes.
 */
@OptIn(UnstableApi::class)
class OkHttpStreamDataSource(
    private val client: OkHttpClient,
    private val userAgentProvider: () -> String,
    private val defaultRequestProperties: Map<String, String> = emptyMap()
) : BaseDataSource(true), HttpDataSource {

    class Factory(
        private val client: OkHttpClient,
        initialUserAgent: String,
        private val defaultRequestProperties: Map<String, String> = emptyMap()
    ) : HttpDataSource.Factory {
        @Volatile
        private var currentUserAgent: String = initialUserAgent

        private val requestProperties = HttpDataSource.RequestProperties().apply {
            set(defaultRequestProperties)
        }

        fun setUserAgent(userAgent: String): Factory {
            if (userAgent.isNotBlank()) currentUserAgent = userAgent
            return this
        }

        override fun setDefaultRequestProperties(defaultRequestProperties: Map<String, String>): HttpDataSource.Factory {
            requestProperties.clearAndSet(defaultRequestProperties)
            return this
        }

        override fun createDataSource(): HttpDataSource {
            return OkHttpStreamDataSource(
                client = client,
                userAgentProvider = { currentUserAgent },
                defaultRequestProperties = requestProperties.snapshot
            )
        }
    }

    private val instanceProperties = HttpDataSource.RequestProperties()
    private var dataSpec: DataSpec? = null
    private var response: Response? = null
    private var responseBody: ResponseBody? = null
    private var responseStream: InputStream? = null
    private var opened = false
    private var bytesToRead = C.LENGTH_UNSET.toLong()
    private var bytesRead = 0L

    override fun open(dataSpec: DataSpec): Long {
        this.dataSpec = dataSpec
        bytesRead = 0L
        bytesToRead = C.LENGTH_UNSET.toLong()
        transferInitializing(dataSpec)

        val request = buildRequest(dataSpec)
        val resp = try {
            client.newCall(request).execute()
        } catch (e: IOException) {
            throw HttpDataSource.HttpDataSourceException.createForIOException(
                e,
                dataSpec,
                HttpDataSource.HttpDataSourceException.TYPE_OPEN
            )
        }
        response = resp
        val code = resp.code
        val headers = resp.headers.toMultimap()

        if (!resp.isSuccessful) {
            val errorBody = try {
                resp.body?.bytes() ?: ByteArray(0)
            } catch (_: Exception) {
                ByteArray(0)
            }
            closeConnectionQuietly()
            throw HttpDataSource.InvalidResponseCodeException(
                code,
                resp.message,
                if (code == 416) DataSourceException(PlaybackException.ERROR_CODE_IO_READ_POSITION_OUT_OF_RANGE) else null,
                headers,
                dataSpec,
                errorBody
            )
        }

        val body = resp.body ?: run {
            closeConnectionQuietly()
            throw HttpDataSource.HttpDataSourceException(
                "Empty response body",
                dataSpec,
                PlaybackException.ERROR_CODE_IO_UNSPECIFIED,
                HttpDataSource.HttpDataSourceException.TYPE_OPEN
            )
        }
        responseBody = body
        responseStream = body.byteStream()
        opened = true

        val contentLength = body.contentLength()
        // If server returned 200 instead of 206 for a non-zero start position, skip prefix bytes
        val bytesToSkip = if (code == 200 && dataSpec.position > 0L) dataSpec.position else 0L
        if (dataSpec.length != C.LENGTH_UNSET.toLong()) {
            bytesToRead = dataSpec.length
        } else if (contentLength != -1L) {
            bytesToRead = (contentLength - bytesToSkip).coerceAtLeast(0L)
        }

        if (bytesToSkip > 0L) {
            try {
                skipFully(bytesToSkip)
            } catch (e: IOException) {
                closeConnectionQuietly()
                throw HttpDataSource.HttpDataSourceException.createForIOException(
                    e,
                    dataSpec,
                    HttpDataSource.HttpDataSourceException.TYPE_OPEN
                )
            }
        }

        transferStarted(dataSpec)
        return bytesToRead
    }

    private fun buildRequest(dataSpec: DataSpec): Request {
        val builder = Request.Builder().url(dataSpec.uri.toString())

        val headers = LinkedHashMap<String, String>()
        headers.putAll(defaultRequestProperties)
        headers.putAll(instanceProperties.snapshot)
        headers.putAll(dataSpec.httpRequestHeaders)

        var hasUa = false
        var hasEnc = false
        for ((k, v) in headers) {
            if (k.equals("User-Agent", ignoreCase = true)) hasUa = true
            if (k.equals("Accept-Encoding", ignoreCase = true)) hasEnc = true
            builder.header(k, v)
        }
        if (!hasUa) {
            val ua = userAgentProvider()
            if (ua.isNotBlank()) builder.header("User-Agent", ua)
        }
        // Keep identity encoding so Content-Length / byte Range offsets match 1:1 for audio seeking
        if (!hasEnc) {
            builder.header("Accept-Encoding", "identity")
        }

        val start = dataSpec.position
        val len = dataSpec.length
        if (start != 0L || len != C.LENGTH_UNSET.toLong()) {
            val end = if (len != C.LENGTH_UNSET.toLong()) (start + len - 1L).toString() else ""
            builder.header("Range", "bytes=$start-$end")
        }

        return builder.build()
    }

    @Throws(IOException::class)
    private fun skipFully(count: Long) {
        val stream = responseStream ?: return
        var remaining = count
        val buf = ByteArray(4096)
        while (remaining > 0L) {
            if (Thread.currentThread().isInterrupted) throw InterruptedIOException()
            val read = stream.read(buf, 0, minOf(remaining, buf.size.toLong()).toInt())
            if (read == -1) break
            remaining -= read
            bytesTransferred(read)
        }
    }

    override fun read(buffer: ByteArray, offset: Int, length: Int): Int {
        if (length == 0) return 0
        if (bytesToRead != C.LENGTH_UNSET.toLong()) {
            val remaining = bytesToRead - bytesRead
            if (remaining <= 0L) return C.RESULT_END_OF_INPUT
        }
        val toRead = if (bytesToRead != C.LENGTH_UNSET.toLong()) {
            minOf(length.toLong(), bytesToRead - bytesRead).toInt()
        } else length
        val stream = responseStream ?: return C.RESULT_END_OF_INPUT
        val read = try {
            stream.read(buffer, offset, toRead)
        } catch (e: IOException) {
            throw HttpDataSource.HttpDataSourceException.createForIOException(
                e,
                dataSpec ?: DataSpec(Uri.EMPTY),
                HttpDataSource.HttpDataSourceException.TYPE_READ
            )
        }
        if (read == -1) return C.RESULT_END_OF_INPUT
        bytesRead += read
        bytesTransferred(read)
        return read
    }

    override fun getUri(): Uri? {
        val respUrl = response?.request?.url?.toString()
        return if (!respUrl.isNullOrEmpty()) Uri.parse(respUrl) else dataSpec?.uri
    }

    override fun getResponseCode(): Int = response?.code ?: -1

    override fun getResponseHeaders(): Map<String, List<String>> =
        response?.headers?.toMultimap() ?: emptyMap()

    override fun setRequestProperty(name: String, value: String) {
        instanceProperties.set(name, value)
    }

    override fun clearRequestProperty(name: String) {
        instanceProperties.remove(name)
    }

    override fun clearAllRequestProperties() {
        instanceProperties.clear()
    }

    override fun close() {
        closeConnectionQuietly()
        if (opened) {
            opened = false
            transferEnded()
        }
        dataSpec = null
    }

    private fun closeConnectionQuietly() {
        try { responseStream?.close() } catch (_: Exception) { }
        try { responseBody?.close() } catch (_: Exception) { }
        try { response?.close() } catch (_: Exception) { }
        responseStream = null
        responseBody = null
        response = null
    }
}
