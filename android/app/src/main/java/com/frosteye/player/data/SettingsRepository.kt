package com.frosteye.player.data

import android.content.Context
import org.json.JSONObject

class SettingsRepository(context: Context) {
    private val prefs = context.applicationContext.getSharedPreferences("frosteye_settings", Context.MODE_PRIVATE)

    fun load(): AppSettings {
        val raw = prefs.getString("settings_json", null) ?: return AppSettings()
        return try {
            AppSettings.fromJson(JSONObject(raw))
        } catch (_: Exception) {
            AppSettings()
        }
    }

    fun save(settings: AppSettings) {
        try {
            prefs.edit().putString("settings_json", settings.normalized().toJson().toString()).apply()
        } catch (_: Exception) {
        }
    }
}
