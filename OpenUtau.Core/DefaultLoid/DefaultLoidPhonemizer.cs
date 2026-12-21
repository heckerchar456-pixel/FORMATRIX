// OpenUtau.Core/DefaultLoid/DefaultLoidPhonemizer.cs
// Fonemizador español de DefaultLoid (portado de OpenLoid-Flame, solo lo necesario).
// Phoneme.position es relativo al inicio de la nota; la consonante inicial va antes del pulso.

using System;
using System.Collections.Generic;
using OpenUtau.Api;
using OpenUtau.Core.Ustx;

namespace OpenUtau.Core.DefaultLoid {

    public abstract class DefaultLoidPhonemizerBase : Phonemizer {

        protected USinger? singer;

        public override void SetSinger(USinger singer) {
            this.singer = singer;
        }

        public override Result Process(Note[] notes, Note? prev, Note? next,
                Note? prevNeighbour, Note? nextNeighbour, Note[] prevs) {

            Note head = notes[0];
            Note last = notes[notes.Length - 1];
            bool hinted = !string.IsNullOrWhiteSpace(head.phoneticHint);
            string lyric = ((hinted ? head.phoneticHint : head.lyric) ?? string.Empty).Trim();

            List<string> symbols = hinted
                ? new List<string>(lyric.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                : MapLyric(lyric);
            if (symbols.Count == 0) symbols.Add("-");

            int totalTicks = Math.Max(1, last.position + last.duration - head.position);
            double totalMs = TickSpanToMs(head.position, totalTicks);
            double maxOnsetMs = prevNeighbour.HasValue
                ? 0.5 * TickSpanToMs(prevNeighbour.Value.position, prevNeighbour.Value.duration)
                : 250.0;

            double[] startMs = LayoutMs(symbols, totalMs, maxOnsetMs);
            var phonemes = new Phoneme[symbols.Count];
            int lastTick = int.MinValue;
            for (int i = 0; i < phonemes.Length; i++) {
                int tick = MsToTicks(head.position, startMs[i]);
                if (i > 0 && tick <= lastTick) tick = lastTick + 1;
                lastTick = tick;
                phonemes[i] = new Phoneme { phoneme = symbols[i], position = tick };
            }
            return new Result { phonemes = phonemes };
        }

        /// <summary>Convierte una letra (o una palabra) en símbolos de fonema.</summary>
        protected abstract List<string> MapLyric(string lyric);

        // ── tiempos ─────────────────────────────────────────────────────────

        /// <summary>Milisegundos que dura un tramo de ticks que empieza en fromTick.</summary>
        protected double TickSpanToMs(int fromTick, int ticks) {
            if (timeAxis == null) return ticks * 60000.0 / (120.0 * 480.0);
            return timeAxis.TickPosToMsPos(fromTick + ticks) - timeAxis.TickPosToMsPos(fromTick);
        }

        /// <summary>Ticks relativos a fromTick que corresponden a ms (puede ser negativo).</summary>
        protected int MsToTicks(int fromTick, double ms) {
            if (ms < 0) return -MsToTicks(fromTick, -ms);
            if (timeAxis == null) return (int)Math.Round(ms * 120.0 * 480.0 / 60000.0);
            double startMs = timeAxis.TickPosToMsPos(fromTick);
            return timeAxis.MsPosToTickPos(startMs + ms) - fromTick;
        }

        /// <summary>
        /// Reparte los fonemas: la consonante inicial va antes de la nota, el núcleo (primera
        /// vocal) cae en el inicio, las consonantes finales se quedan con su duración natural
        /// y las demás vocales se reparten el resto.
        /// </summary>
        private double[] LayoutMs(List<string> sym, double totalMs, double maxOnsetMs) {
            int n = sym.Count;
            var cls = new PhonemeClass[n];
            var fixedMs = new double[n];
            double stretch = Math.Clamp(GetParentConsonantStretchRatio(), 0.4, 2.5);
            for (int i = 0; i < n; i++) {
                if (DefaultLoidPhonemeSet.TryGet(sym[i], out PhonemeSpec spec)) {
                    cls[i] = spec.Class;
                    fixedMs[i] = spec.NaturalMs * stretch;
                } else {
                    cls[i] = PhonemeClass.Plosive;
                    fixedMs[i] = 50.0 * stretch;
                }
            }

            int nucleus = -1;
            for (int i = 0; i < n; i++) {
                if (cls[i] == PhonemeClass.Vowel) { nucleus = i; break; }
            }
            if (nucleus < 0) nucleus = n - 1;

            double onset = 0;
            for (int i = 0; i < nucleus; i++) onset += fixedMs[i];
            if (onset > maxOnsetMs && onset > 0) {
                double k = maxOnsetMs / onset;
                for (int i = 0; i < nucleus; i++) fixedMs[i] *= k;
            }

            var pos = new double[n];
            pos[nucleus] = 0;
            for (int i = nucleus - 1; i >= 0; i--) pos[i] = pos[i + 1] - fixedMs[i];

            double tailFixed = 0;
            int slots = 1;
            for (int j = nucleus + 1; j < n; j++) {
                if (cls[j] == PhonemeClass.Vowel) slots++;
                else tailFixed += fixedMs[j];
            }
            if (tailFixed > 0.6 * totalMs && tailFixed > 0) {
                double k = 0.6 * totalMs / tailFixed;
                for (int j = nucleus + 1; j < n; j++) {
                    if (cls[j] != PhonemeClass.Vowel) fixedMs[j] *= k;
                }
                tailFixed *= k;
            }
            double share = Math.Max(0.0, totalMs - tailFixed) / slots;
            double cursor = share;
            for (int j = nucleus + 1; j < n; j++) {
                pos[j] = cursor;
                cursor += cls[j] == PhonemeClass.Vowel ? share : fixedMs[j];
            }
            return pos;
        }

        // ── utilidades para las tablas de idiomas ───────────────────────────

        /// <summary>Lee "clave=f1 f2;clave2=f3" en un diccionario grafema a fonemas.</summary>
        protected static Dictionary<string, string[]> BuildMap(string def) {
            var map = new Dictionary<string, string[]>(StringComparer.Ordinal);
            foreach (string entry in def.Split(new[] { ';', '\n' }, StringSplitOptions.RemoveEmptyEntries)) {
                string e = entry.Trim();
                if (e.Length == 0) continue;
                int eq = e.IndexOf('=');
                if (eq <= 0) continue;
                string key = e.Substring(0, eq).Trim();
                string val = e.Substring(eq + 1).Trim();
                map[key] = val.Length == 0
                    ? Array.Empty<string>()
                    : val.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            }
            return map;
        }

        /// <summary>Recorre la palabra tomando siempre el grafema más largo que exista en el mapa.</summary>
        protected static List<string> GreedyMap(string word, Dictionary<string, string[]> map, int maxLen) {
            var result = new List<string>();
            string w = word.ToLowerInvariant();
            int i = 0;
            while (i < w.Length) {
                bool hit = false;
                for (int len = Math.Min(maxLen, w.Length - i); len >= 1 && !hit; len--) {
                    if (map.TryGetValue(w.Substring(i, len), out string[]? ph)) {
                        result.AddRange(ph);
                        i += len;
                        hit = true;
                    }
                }
                if (hit) continue;
                char c = w[i];
                if (char.IsLetter(c)) result.Add(c.ToString());
                i++;
            }
            return result;
        }

        /// <summary>Aplica fn a cada palabra de la letra y concatena.</summary>
        protected static List<string> EachWord(string lyric, Func<string, List<string>> fn) {
            var result = new List<string>();
            foreach (string word in lyric.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries)) {
                result.AddRange(fn(word));
            }
            return result;
        }

        protected static bool IsRestLyric(string t) {
            return t == "-" || t == "R" || t == "sp" || t == "SP";
        }

        protected static bool IsBreathLyric(string t) {
            return t == "br" || t == "ap" || t == "息";
        }
    }


    [Phonemizer("DefaultLoid Spanish", "ES DL", "OpenLoid-Flame", language: "ES")]
    public class DefaultLoidSpanishPhonemizer : DefaultLoidPhonemizerBase {

        private static bool IsVowelChar(char c) { return "aeiouáéíóúü".IndexOf(c) >= 0; }

        private static string Plain(char c) {
            switch (c) {
                case 'á': return "a";
                case 'é': return "e";
                case 'í': return "i";
                case 'ó': return "o";
                case 'ú': return "u";
                case 'ü': return "u";
                default: return c.ToString();
            }
        }

        private static List<string> Word(string word) {
            var r = new List<string>();
            string w = word.ToLowerInvariant();
            int n = w.Length;
            for (int i = 0; i < n; i++) {
                char c = w[i];
                char next = i + 1 < n ? w[i + 1] : '\0';
                char prev = i > 0 ? w[i - 1] : '\0';
                bool front = next == 'e' || next == 'i' || next == 'é' || next == 'í';
                switch (c) {
                    case 'a': case 'e': case 'o': case 'á': case 'é': case 'ó':
                        r.Add(Plain(c));
                        break;
                    case 'i': case 'í': case 'u': case 'ú': case 'ü': {
                        // la u es muda en que, qui, gue, gui
                        if (c == 'u' && (prev == 'q' || (prev == 'g' && (next == 'e' || next == 'i' || next == 'é' || next == 'í')))) {
                            break;
                        }
                        bool strong = c == 'í' || c == 'ú';
                        bool prevVowel = IsVowelChar(prev);
                        bool nextVowel = IsVowelChar(next);
                        if (!strong && (c == 'i' || c == 'u') && (prevVowel != nextVowel)) {
                            r.Add(c == 'i' ? "j" : "w"); // hielo, agua, hay, auto
                        } else {
                            r.Add(Plain(c));
                        }
                        break;
                    }
                    case 'b': case 'v': r.Add("b"); break;
                    case 'c':
                        if (next == 'h') { r.Add("tS"); i++; }
                        else r.Add(front ? "s" : "k");
                        break;
                    case 'd': r.Add("d"); break;
                    case 'f': r.Add("f"); break;
                    case 'g': r.Add(front ? "x" : "g"); break;
                    case 'h': break;
                    case 'j': r.Add("x"); break;
                    case 'k': r.Add("k"); break;
                    case 'l':
                        if (next == 'l') { r.Add("j"); i++; } else r.Add("l");
                        break;
                    case 'm': r.Add("m"); break;
                    case 'n': r.Add("n"); break;
                    case 'ñ': r.Add("nj"); break;
                    case 'p': r.Add("p"); break;
                    case 'q': r.Add("k"); break;
                    case 'r':
                        if (next == 'r') { r.Add("rr"); i++; }
                        else if (i == 0 || prev == 'n' || prev == 'l' || prev == 's') r.Add("rr");
                        else r.Add("4");
                        break;
                    case 's': r.Add("s"); break;
                    case 't': r.Add("t"); break;
                    case 'w': r.Add("w"); break;
                    case 'x': r.Add("k"); r.Add("s"); break;
                    case 'y': r.Add(IsVowelChar(next) ? "j" : "i"); break;
                    case 'z': r.Add("s"); break;
                    default:
                        if (char.IsLetter(c)) r.Add(c.ToString());
                        break;
                }
            }
            return r;
        }

        protected override List<string> MapLyric(string lyric) {
            string t = lyric.Trim();
            if (IsRestLyric(t)) return new List<string> { "-" };
            if (IsBreathLyric(t)) return new List<string> { "br" };
            return EachWord(t, Word);
        }
    }

}
