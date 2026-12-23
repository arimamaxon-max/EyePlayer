package com.frosteye.player.data

object AutoEq {
    data class Profile(val id: String, val label: String, val gains: List<Float>)

    private fun has(s: String, vararg keys: String): Boolean = keys.any { s.contains(it) }

    fun detect(title: String?, author: String?): Profile {
        val s = "${title.orEmpty()} ${author.orEmpty()}".lowercase()
        return when {
            has(s, "phonk", "фонк", "drift", "cowbell") -> Profile("phonk", "Phonk", listOf(5.0f, 1.5f, -2.0f, 1.5f, 2.5f))
            has(s, "lofi", "lo-fi", "lo fi", "лофи", "chillhop", "chill hop", "jazzhop", "study beats", "sleep") -> Profile("lofi", "Lo-Fi", listOf(2.5f, 1.5f, 0.0f, 1.0f, 1.0f))
            has(s, "synthwave", "retrowave", "darksynth", "outrun", "80s", "vaporwave") -> Profile("synth", "Synthwave", listOf(3.0f, 0.5f, -1.0f, 2.0f, 3.5f))
            has(s, "metal", "rock", "рок", "punk", "grunge", "metalcore", "djent") -> Profile("rock", "Rock", listOf(3.0f, -1.0f, -1.5f, 2.5f, 3.0f))
            has(s, "edm", "dubstep", "drum and bass", "dnb", "d&b", "house", "techno", "trance", "bass boosted", "trap", "hardstyle", "brostep") -> Profile("edm", "EDM / Bass", listOf(4.5f, 1.0f, -1.5f, 2.0f, 3.0f))
            has(s, "rap", "рэп", "реп", "hip hop", "hip-hop", "хип", "drill", "boom bap") -> Profile("hiphop", "Hip-Hop", listOf(4.0f, 2.0f, -1.0f, 1.5f, 1.5f))
            has(s, "piano", "пиано", "classical", "классика", "orchestra", "orchestral", "symphony", "ost", "soundtrack", "acoustic", "ambient", "эмбиент") -> Profile("acoustic", "Acoustic", listOf(0.5f, 0.5f, 0.0f, 1.0f, 2.0f))
            has(s, "pop", "поп", "ballad", "vocal", "cover", "karaoke", "r&b", "rnb", "soul") -> Profile("vocal", "Vocal / Pop", listOf(1.0f, 0.0f, 1.0f, 2.5f, 2.0f))
            else -> Profile("balanced", "Balanced", listOf(1.5f, 0.5f, -0.5f, 1.5f, 2.0f))
        }
    }
}
