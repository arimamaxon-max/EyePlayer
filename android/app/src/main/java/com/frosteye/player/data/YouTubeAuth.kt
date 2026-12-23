package com.frosteye.player.data

import android.content.Context
import okhttp3.Request
import okhttp3.Response
import org.json.JSONObject
import java.security.MessageDigest

class YouTubeAuth(context: Context) {
    private val prefs = context.applicationContext.getSharedPreferences("frosteye_yt_auth", Context.MODE_PRIVATE)
    private val lock = Any()
    private val cookies = LinkedHashMap<String, String>()
    private var authUser: String = "0"
    private var delegatedPageId: String = ""

    @Volatile
    var isSessionExpired: Boolean = false
        private set

    init {
        loadFromPrefs()
    }

    val isAuthenticated: Boolean
        get() = synchronized(lock) {
            cookies.isNotEmpty() && !getSapisidLocked().isNullOrEmpty()
        }

    val hasAnyCookies: Boolean
        get() = synchronized(lock) { cookies.isNotEmpty() }

    val cookieCount: Int
        get() = synchronized(lock) { cookies.size }

    fun markSessionExpired(expired: Boolean) {
        isSessionExpired = expired
    }

    fun importFromWebView(rawCookieString: String, sessionIndex: String, pageId: String): Boolean {
        if (rawCookieString.isBlank()) return false
        val parsed = LinkedHashMap<String, String>()
        rawCookieString.split(';').forEach { part ->
            val trimmed = part.trim()
            val eq = trimmed.indexOf('=')
            if (eq > 0) {
                val name = trimmed.substring(0, eq).trim()
                val value = trimmed.substring(eq + 1).trim()
                if (name.isNotEmpty() && !isGoogleOnlyCookie(name)) {
                    parsed[name] = value
                }
            }
        }
        val hasSapisid = !parsed["SAPISID"].isNullOrEmpty() ||
            !parsed["__Secure-3PAPISID"].isNullOrEmpty() ||
            !parsed["__Secure-1PAPISID"].isNullOrEmpty()
        val hasIdentity = !parsed["SID"].isNullOrEmpty() ||
            !parsed["__Secure-1PSID"].isNullOrEmpty() ||
            !parsed["__Secure-3PSID"].isNullOrEmpty() ||
            !parsed["LOGIN_INFO"].isNullOrEmpty()
        if (!hasSapisid || !hasIdentity) return false

        synchronized(lock) {
            cookies.clear()
            cookies.putAll(parsed)
            authUser = sessionIndex.trim().ifEmpty { "0" }
            delegatedPageId = pageId.trim()
            isSessionExpired = false
            saveLocked()
        }
        return true
    }

    fun importFromNetscapeOrRaw(content: String): Boolean {
        if (content.isBlank()) return false
        val parsed = LinkedHashMap<String, String>()
        var parsedAuthUser = "0"
        var parsedPageId = ""

        val lines = content.replace("\r\n", "\n").split('\n')
        var netscapeHits = 0
        for (rawLine in lines) {
            val trimmed = rawLine.trim()
            if (trimmed.isEmpty()) continue
            if (trimmed.startsWith("# FrostEye-AuthUser:", ignoreCase = true)) {
                val v = trimmed.substring("# FrostEye-AuthUser:".length).trim()
                if (v.isNotEmpty()) parsedAuthUser = v
                continue
            }
            if (trimmed.startsWith("# FrostEye-PageId:", ignoreCase = true)) {
                parsedPageId = trimmed.substring("# FrostEye-PageId:".length).trim()
                continue
            }
            var line = trimmed
            if (line.startsWith("#HttpOnly_", ignoreCase = true)) {
                line = line.substring("#HttpOnly_".length)
            } else if (line.startsWith("#")) {
                continue
            }
            val parts = line.split('\t')
            if (parts.size >= 7) {
                val domain = parts[0].trim().lowercase()
                if (domain.contains("youtube.com") || domain.contains("google.com") || domain.contains("youtu.be")) {
                    val name = parts[5].trim()
                    val value = parts[6].trim()
                    if (name.isNotEmpty() && !isGoogleOnlyCookie(name)) {
                        parsed[name] = value
                        netscapeHits++
                    }
                }
            }
        }

        if (netscapeHits == 0) {
            val cleaned = content.replace(Regex("""^\s*cookie\s*:\s*""", RegexOption.IGNORE_CASE), "").trim()
            cleaned.split(';').forEach { pair ->
                val eq = pair.indexOf('=')
                if (eq > 0) {
                    val name = pair.substring(0, eq).trim()
                    val value = pair.substring(eq + 1).trim()
                    if (name.isNotEmpty() && !isGoogleOnlyCookie(name)) {
                        parsed[name] = value
                    }
                }
            }
        }

        val hasSapisid = !parsed["SAPISID"].isNullOrEmpty() ||
            !parsed["__Secure-3PAPISID"].isNullOrEmpty() ||
            !parsed["__Secure-1PAPISID"].isNullOrEmpty()
        if (!hasSapisid) return false

        synchronized(lock) {
            cookies.clear()
            cookies.putAll(parsed)
            authUser = parsedAuthUser.ifBlank { "0" }
            delegatedPageId = parsedPageId
            isSessionExpired = false
            saveLocked()
        }
        return true
    }

    fun clear() {
        synchronized(lock) {
            cookies.clear()
            authUser = "0"
            delegatedPageId = ""
            isSessionExpired = false
            prefs.edit().clear().apply()
        }
    }

    fun applyAuthHeaders(builder: Request.Builder) {
        val cookieHeader: String
        val authHeader: String
        val userIdx: String
        val pageId: String
        synchronized(lock) {
            if (cookies.isEmpty()) return
            cookieHeader = cookies.entries
                .filter { !isGoogleOnlyCookie(it.key) }
                .joinToString("; ") { "${it.key}=${it.value}" }
            authHeader = buildAuthorizationHeaderLocked(System.currentTimeMillis() / 1000L)
            userIdx = authUser.ifBlank { "0" }
            pageId = delegatedPageId
        }
        if (cookieHeader.isNotEmpty()) {
            builder.header("Cookie", cookieHeader)
        }
        if (authHeader.isNotEmpty()) {
            builder.header("Authorization", authHeader)
            builder.header("X-Origin", YOUTUBE_ORIGIN)
            builder.header("X-Goog-AuthUser", userIdx)
            if (pageId.isNotEmpty()) {
                builder.header("X-Goog-PageId", pageId)
            }
        }
        builder.header("Origin", YOUTUBE_ORIGIN)
        builder.header("Referer", "$YOUTUBE_ORIGIN/")
    }

    fun updateCookiesFromResponse(response: Response) {
        val setCookies = response.headers("Set-Cookie")
        if (setCookies.isEmpty()) return
        var changed = false
        synchronized(lock) {
            for (raw in setCookies) {
                val semi = raw.indexOf(';')
                val nv = (if (semi >= 0) raw.substring(0, semi) else raw).trim()
                val eq = nv.indexOf('=')
                if (eq <= 0) continue
                val name = nv.substring(0, eq).trim()
                val value = nv.substring(eq + 1).trim()
                if (name.isEmpty() || isGoogleOnlyCookie(name)) continue
                if (value.isEmpty() || value.equals("EXPIRED", ignoreCase = true)) continue
                if (cookies.containsKey(name) || TRACKED_SESSION_COOKIES.contains(name)) {
                    if (cookies[name] != value) {
                        cookies[name] = value
                        changed = true
                    }
                }
            }
            if (changed) saveLocked()
        }
    }

    private fun getSapisidLocked(): String? {
        return cookies["SAPISID"]?.takeIf { it.isNotEmpty() }
            ?: cookies["__Secure-3PAPISID"]?.takeIf { it.isNotEmpty() }
            ?: cookies["__Secure-1PAPISID"]?.takeIf { it.isNotEmpty() }
    }

    private fun buildAuthorizationHeaderLocked(unixTs: Long): String {
        val parts = mutableListOf<String>()
        cookies["SAPISID"]?.takeIf { it.isNotEmpty() }?.let {
            parts.add(computeTaggedHash("SAPISIDHASH", it, YOUTUBE_ORIGIN, unixTs))
        }
        cookies["__Secure-1PAPISID"]?.takeIf { it.isNotEmpty() }?.let {
            parts.add(computeTaggedHash("SAPISID1PHASH", it, YOUTUBE_ORIGIN, unixTs))
        }
        cookies["__Secure-3PAPISID"]?.takeIf { it.isNotEmpty() }?.let {
            parts.add(computeTaggedHash("SAPISID3PHASH", it, YOUTUBE_ORIGIN, unixTs))
        }
        return parts.joinToString(" ")
    }

    private fun loadFromPrefs() {
        synchronized(lock) {
            cookies.clear()
            authUser = prefs.getString("auth_user", "0") ?: "0"
            delegatedPageId = prefs.getString("delegated_page_id", "") ?: ""
            isSessionExpired = false
            val raw = prefs.getString("cookies_json", null) ?: return
            try {
                val obj = JSONObject(raw)
                val keys = obj.keys()
                while (keys.hasNext()) {
                    val k = keys.next()
                    val v = obj.optString(k, "")
                    if (!isGoogleOnlyCookie(k) && v.isNotEmpty()) {
                        cookies[k] = v
                    }
                }
            } catch (_: Exception) {
                cookies.clear()
            }
        }
    }

    private fun saveLocked() {
        try {
            val obj = JSONObject()
            cookies.forEach { (k, v) -> obj.put(k, v) }
            prefs.edit()
                .putString("cookies_json", obj.toString())
                .putString("auth_user", authUser)
                .putString("delegated_page_id", delegatedPageId)
                .apply()
        } catch (_: Exception) {
        }
    }

    companion object {
        private const val YOUTUBE_ORIGIN = "https://www.youtube.com"

        private val GOOGLE_ONLY_COOKIES = setOf(
            "OTZ", "ACCOUNT_CHOOSER", "LSID", "__Host-1PLSID", "__Host-3PLSID",
            "__Host-GAPSTS", "__Host-GAPS", "NID"
        )

        private val TRACKED_SESSION_COOKIES = setOf(
            "SID", "HSID", "SSID", "APISID", "SAPISID", "LOGIN_INFO", "SIDCC", "PREF", "VISITOR_INFO1_LIVE",
            "__Secure-1PSID", "__Secure-3PSID", "__Secure-1PAPISID", "__Secure-3PAPISID",
            "__Secure-1PSIDCC", "__Secure-3PSIDCC", "__Secure-1PSIDTS", "__Secure-3PSIDTS",
            "__Secure-1PSIDRTS", "__Secure-3PSIDRTS"
        )

        private fun isGoogleOnlyCookie(name: String): Boolean {
            return GOOGLE_ONLY_COOKIES.any { it.equals(name, ignoreCase = true) }
        }

        private fun computeTaggedHash(tag: String, sapisid: String, origin: String, unixTs: Long): String {
            val payload = "$unixTs $sapisid $origin"
            val digest = MessageDigest.getInstance("SHA-1").digest(payload.toByteArray(Charsets.UTF_8))
            val hex = digest.joinToString("") { "%02x".format(it) }
            return "$tag ${unixTs}_$hex"
        }
    }
}
