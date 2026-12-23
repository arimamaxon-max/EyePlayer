package com.frosteye.player.ui

import androidx.compose.ui.graphics.Color

data class FrostPalette(
    val name: String,
    val bgTop: Color,
    val bgBottom: Color,
    val cardBg: Color,
    val cardBorder: Color,
    val searchBg: Color,
    val pillBg: Color,
    val accent: Color,
    val gold: Color,
    val textPrimary: Color,
    val textSecondary: Color
)

object FrostThemes {
    // True monochrome platinum-obsidian OLED matching FrostEye PC
    val Obsidian = FrostPalette(
        name = "obsidian",
        bgTop = Color(0xFF09090B),
        bgBottom = Color(0xFF09090B),
        cardBg = Color(0xFF131316),
        cardBorder = Color(0x10FFFFFF),
        searchBg = Color(0xFF131316),
        pillBg = Color(0xFF1E1E24),
        accent = Color(0xFFE5E9F2),
        gold = Color(0xFFFBBF24),
        textPrimary = Color(0xFFF8FAFC),
        textSecondary = Color(0xFF94A3B8)
    )

    val Frost = FrostPalette(
        name = "frost",
        bgTop = Color(0xFF09090B),
        bgBottom = Color(0xFF09090B),
        cardBg = Color(0xFF131316),
        cardBorder = Color(0x10FFFFFF),
        searchBg = Color(0xFF131316),
        pillBg = Color(0xFF1E1E24),
        accent = Color(0xFF38BDF8),
        gold = Color(0xFFFCD34D),
        textPrimary = Color(0xFFF0F9FF),
        textSecondary = Color(0xFF93C5FD)
    )

    val Crimson = FrostPalette(
        name = "crimson",
        bgTop = Color(0xFF09090B),
        bgBottom = Color(0xFF09090B),
        cardBg = Color(0xFF131316),
        cardBorder = Color(0x10FFFFFF),
        searchBg = Color(0xFF131316),
        pillBg = Color(0xFF1E1E24),
        accent = Color(0xFFF43F5E),
        gold = Color(0xFFFBBF24),
        textPrimary = Color(0xFFFFF1F2),
        textSecondary = Color(0xFFFDA4AF)
    )

    fun forName(name: String): FrostPalette = when (name) {
        "chameleon" -> Frost.copy(name = name)
        "frost" -> Frost
        "crimson" -> Crimson
        else -> Obsidian
    }
}
