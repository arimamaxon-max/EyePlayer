using System;

namespace FrostEyePlayer
{
    public class AutoEqProfile
    {
        public string Id;
        public string Label;
        public double[] Gains; // 60, 230, 910, 3600, 14000 Hz

        public AutoEqProfile(string id, string label, double[] gains)
        {
            Id = id;
            Label = label;
            Gains = gains;
        }
    }

    public static class AutoEq
    {
        private static bool Has(string s, string[] keys)
        {
            for (int i = 0; i < keys.Length; i++)
            {
                if (s.IndexOf(keys[i], StringComparison.Ordinal) >= 0) return true;
            }
            return false;
        }

        public static AutoEqProfile Detect(string title, string author)
        {
            string s = ((title ?? string.Empty) + " " + (author ?? string.Empty)).ToLowerInvariant();
            if (Has(s, new string[] { "phonk", "фонк", "drift", "cowbell" })) return new AutoEqProfile("phonk", "Phonk", new double[] { 5.0, 1.5, -2.0, 1.5, 2.5 });
            if (Has(s, new string[] { "lofi", "lo-fi", "lo fi", "лофи", "chillhop", "chill hop", "jazzhop", "study beats", "sleep" })) return new AutoEqProfile("lofi", "Lo-Fi", new double[] { 2.5, 1.5, 0.0, 1.0, 1.0 });
            if (Has(s, new string[] { "synthwave", "retrowave", "darksynth", "outrun", "80s", "vaporwave" })) return new AutoEqProfile("synth", "Synthwave", new double[] { 3.0, 0.5, -1.0, 2.0, 3.5 });
            if (Has(s, new string[] { "metal", "rock", "рок", "punk", "grunge", "metalcore", "djent" })) return new AutoEqProfile("rock", "Rock", new double[] { 3.0, -1.0, -1.5, 2.5, 3.0 });
            if (Has(s, new string[] { "edm", "dubstep", "drum and bass", "dnb", "d&b", "house", "techno", "trance", "bass boosted", "trap", "hardstyle", "brostep" })) return new AutoEqProfile("edm", "EDM / Bass", new double[] { 4.5, 1.0, -1.5, 2.0, 3.0 });
            if (Has(s, new string[] { "rap", "рэп", "реп", "hip hop", "hip-hop", "хип", "drill", "boom bap" })) return new AutoEqProfile("hiphop", "Hip-Hop", new double[] { 4.0, 2.0, -1.0, 1.5, 1.5 });
            if (Has(s, new string[] { "piano", "пиано", "classical", "классика", "orchestra", "orchestral", "symphony", "ost", "soundtrack", "acoustic", "ambient", "эмбиент" })) return new AutoEqProfile("acoustic", "Acoustic", new double[] { 0.5, 0.5, 0.0, 1.0, 2.0 });
            if (Has(s, new string[] { "pop", "поп", "ballad", "vocal", "cover", "karaoke", "r&b", "rnb", "soul" })) return new AutoEqProfile("vocal", "Vocal / Pop", new double[] { 1.0, 0.0, 1.0, 2.5, 2.0 });
            return new AutoEqProfile("balanced", "Balanced", new double[] { 1.5, 0.5, -0.5, 1.5, 2.0 });
        }
    }
}
