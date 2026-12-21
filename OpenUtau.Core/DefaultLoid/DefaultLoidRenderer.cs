// OpenUtau.Core/DefaultLoid/DefaultLoidRenderer.cs
// Renderer de DefaultLoid: sintetiza con DefaultLoidVoice (glotis + formantes + ruido); no usa archivos de banco.

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using OpenUtau.Core.Render;
using OpenUtau.Core.Ustx;
using Serilog;

namespace OpenUtau.Core.DefaultLoid {

    public sealed class DefaultLoidRenderer : IRenderer {

        private const double kTailMs = 30.0;

        private static readonly HashSet<string> supportedExp = new HashSet<string> {
            Format.Ustx.DYN,
            Format.Ustx.PITD,
            Format.Ustx.VEL,
            Format.Ustx.VOL,
            Format.Ustx.GENC,
            Format.Ustx.BREC,
            Format.Ustx.TENC,
        };

        public USingerType SingerType => EngineSingerTypes.DefaultLoid;
        public bool SupportsRenderPitch => false;
        public bool SupportsPhonemeEnvelope => false;

        public bool SupportsExpression(UExpressionDescriptor descriptor)
            => supportedExp.Contains(descriptor.abbr);

        public RenderResult Layout(RenderPhrase phrase) => new RenderResult {
            leadingMs = phrase.leadingMs,
            positionMs = phrase.positionMs,
            estimatedLengthMs = phrase.durationMs + phrase.leadingMs + kTailMs,
        };

        public Task<RenderResult> Render(RenderPhrase phrase, Progress progress, int trackNo,
                CancellationTokenSource cancellation, bool isPreRender = false, RenderPhraseEvents? renderEvents = null) {
            return Task.Run(() => {
                string info = "DefaultLoid " + phrase.singer.Name;
                progress.Complete(0, info);
                float[] samples;
                try {
                    samples = DefaultLoidVoice.Synthesize(phrase, kTailMs, cancellation.Token);
                } catch (Exception ex) {
                    Log.Error(ex, "[DefaultLoidRenderer] render failed");
                    samples = new float[Math.Max(1, (int)Math.Ceiling(
                        (phrase.durationMs + phrase.leadingMs + kTailMs) / 1000.0 * DefaultLoidVoice.SampleRate))];
                }
                var result = new RenderResult {
                    samples = samples,
                    leadingMs = phrase.leadingMs,
                    positionMs = phrase.positionMs,
                    estimatedLengthMs = phrase.durationMs + phrase.leadingMs + kTailMs,
                };
                Renderers.ApplyDynamics(phrase, result);
                progress.Complete(phrase.phones.Length, info);
                return result;
            }, cancellation.Token);
        }

        public RenderPitchResult LoadRenderedPitch(RenderPhrase phrase)
            => new RenderPitchResult { ticks = Array.Empty<float>(), tones = Array.Empty<float>() };

        public UExpressionDescriptor[] GetSuggestedExpressions(USinger singer, URenderSettings renderSettings)
            => Array.Empty<UExpressionDescriptor>();

        public override string ToString() => Renderers.DEFAULTLOID;
    }
}
