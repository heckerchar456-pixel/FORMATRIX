// VocaloidLocalRenderer.cs - "VOCALOID LOCAL": renders a VOCALOID2-4 bank inside the app (no Windows bridge).
// Input phonemes are the bank's own X-SAMPA names ("k a", "k' i", "N\", "p\ M"), as produced by
// VocaloidJapanesePhonemizer. STATUS: not compiled, not auditioned. Quality limits: see VocaloidLocalVoice.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using OpenUtau.Core.Render;
using OpenUtau.Core.Ustx;
using OpenUtau.Core.Util;
using Serilog;

namespace OpenUtau.Core.VocaloidLocal {

    public sealed class VocaloidLocalRenderer : IRenderer {
        public const string Name = "VOCALOID LOCAL";
        private const double LeadMs = 300.0, TailMs = 600.0, ConsonantMs = 70.0, RestGapMs = 120.0, SilLeadMs = 100.0;
        private const int Fs = VocaloidLocalBank.SampleRate;
        private const int PitchInterval = 5;

        public USingerType SingerType => EngineSingerTypes.Vocaloid;
        public bool SupportsRenderPitch => false;
        public bool SupportsPhonemeEnvelope => false;
        public bool SupportsExpression(UExpressionDescriptor descriptor) => descriptor.abbr == "dyn" || descriptor.abbr == "pitd";
        public UExpressionDescriptor[] GetSuggestedExpressions(USinger singer, URenderSettings renderSettings) => Array.Empty<UExpressionDescriptor>();
        public RenderPitchResult LoadRenderedPitch(RenderPhrase phrase) => null!;
        public override string ToString() => Name;

        public RenderResult Layout(RenderPhrase phrase) => new RenderResult {
            positionMs = phrase.positionMs,
            leadingMs = LeadMs,
            estimatedLengthMs = phrase.durationMs + LeadMs + TailMs,
        };

        public Task<RenderResult> Render(RenderPhrase phrase, Progress progress, int trackNo,
                CancellationTokenSource cancellation, bool isPreRender = false, RenderPhraseEvents? renderEvents = null) {
            return Task.Run(() => {
                var singer = phrase.singer as VocaloidLocalSinger
                    ?? throw new InvalidOperationException("VOCALOID LOCAL needs a bank installed under Singers/" + VocaloidLocalSinger.FolderName);
                var result = Layout(phrase);
                string info = $"Track {trackNo + 1}: VOCALOID LOCAL {singer.Name}";
                progress.Complete(0, info);
                CancellationToken token = cancellation.Token;
                token.ThrowIfCancellationRequested();

                VocaloidLocalVoice voice = singer.GetVoice();
                var segs = BuildSegments(phrase, voice.Bank, out double firstStartMs);
                int total = (int)Math.Ceiling(result.estimatedLengthMs / 1000.0 * Fs);
                result.samples = new float[Math.Max(total, 1)];
                if (segs.Count == 0) return result;

                double originMs = result.positionMs - result.leadingMs;
                int pitchStartTick = phrase.position - phrase.leading;
                Func<double, double> hzAt = msFromFirst => {
                    int ticks = phrase.timeAxis.MsPosToTickPos(firstStartMs + msFromFirst) - pitchStartTick;
                    int index = Math.Clamp(ticks / PitchInterval, 0, phrase.pitches.Length - 1);
                    return MusicMath.ToneToFreq(phrase.pitches[index] * 0.01);
                };
                float[] audio = voice.Render(segs, hzAt, token);
                int offset = (int)Math.Round((firstStartMs - originMs) / 1000.0 * Fs);
                for (int i = 0; i < audio.Length; i++) {
                    int j = i + offset;
                    if (j >= 0 && j < result.samples.Length) result.samples[j] = audio[i];
                }
                progress.Complete(phrase.phones.Length, info);
                Renderers.ApplyDynamics(phrase, result);
                return result;
            }, cancellation.Token);
        }

        /// <summary>
        /// Turns phones ("k a") into timed bank phonemes: the vowel lands on the note start, leading consonants before it,
        /// trailing consonants at the end of the phone, Sil inserted at the start, the end and across rests.
        /// </summary>
        internal static List<VocaloidLocalSegment> BuildSegments(RenderPhrase phrase, VocaloidLocalBank bank, out double firstStartMs) {
            var starts = new List<(int Id, double Start)>();
            double prevEnd = double.NaN;
            foreach (RenderPhone phone in phrase.phones) {
                var ids = new List<int>();
                foreach (string tok in (phone.phoneme ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries)) {
                    if (bank.Ids.TryGetValue(tok, out int id)) ids.Add(id);
                    else Log.Warning("VOCALOID LOCAL: phoneme '{Token}' is not in the bank's table", tok);
                }
                if (ids.Count == 0) continue;
                int v = ids.FindIndex(i => bank.Sta.ContainsKey(i));
                if (v < 0) v = ids.Count - 1;
                int tail = ids.Count - 1 - v;
                double vs = phone.positionMs, ve = Math.Max(phone.endMs, vs + 50);
                var pending = new List<(int, double)>();
                for (int k = 0; k < v; k++) pending.Add((ids[k], vs - (v - k) * ConsonantMs));
                pending.Add((ids[v], vs));
                for (int k = 1; k <= tail; k++) pending.Add((ids[v + k], Math.Max(vs + 30, ve - (tail - k + 1) * ConsonantMs)));
                double firstNew = pending[0].Item2;
                if (!double.IsNaN(prevEnd) && firstNew - prevEnd > RestGapMs) starts.Add((bank.SilId, prevEnd));
                foreach (var (id, s) in pending) {
                    double st = s;
                    if (starts.Count > 0 && st < starts[^1].Start + 20) st = starts[^1].Start + 20;
                    starts.Add((id, st));
                }
                prevEnd = ve;
            }
            var segs = new List<VocaloidLocalSegment>();
            firstStartMs = 0;
            if (starts.Count == 0) return segs;
            starts.Insert(0, (bank.SilId, starts[0].Start - SilLeadMs));
            starts.Add((bank.SilId, Math.Max(prevEnd, starts[^1].Start + 50)));
            firstStartMs = starts[0].Start;
            for (int i = 0; i < starts.Count; i++) {
                double dur = i + 1 < starts.Count ? starts[i + 1].Start - starts[i].Start : SilLeadMs;
                segs.Add(new VocaloidLocalSegment(starts[i].Id, Math.Max(dur, 10)));
            }
            return segs;
        }
    }
}
