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
    // Translucent frosted Liquid Glass matching EyePlayer PC
    val Obsidian = FrostPalette(
        name = "obsidian",
        bgTop = Color(0xFF06080D),
        bgBottom = Color(0xFF06080D),
        cardBg = Color(0x5A111319),
        cardBorder = Color(0x28FFFFFF),
        searchBg = Color(0x7016181F),
        pillBg = Color(0x4620232C),
        accent = Color(0xFFE5E9F2),
        gold = Color(0xFFFBBF24),
        textPrimary = Color(0xFFF8FAFC),
        textSecondary = Color(0xFFAEBACB)
    )

    val Frost = FrostPalette(
        name = "frost",
        bgTop = Color(0xFF060910),
        bgBottom = Color(0xFF060910),
        cardBg = Color(0x560E1420),
        cardBorder = Color(0x28FFFFFF),
        searchBg = Color(0x70141C2B),
        pillBg = Color(0x461E283A),
        accent = Color(0xFF64C6FF),
        gold = Color(0xFFFCD34D),
        textPrimary = Color(0xFFF2F8FF),
        textSecondary = Color(0xFFA6BCD8)
    )

    val Crimson = FrostPalette(
        name = "crimson",
        bgTop = Color(0xFF0A0609),
        bgBottom = Color(0xFF0A0609),
        cardBg = Color(0x5A180F15),
        cardBorder = Color(0x28FFFFFF),
        searchBg = Color(0x7022161E),
        pillBg = Color(0x462E1D27),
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
