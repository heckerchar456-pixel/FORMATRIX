// V4Renderer.cs - OpenLoidXV4 渲染器：把乐句交给原生库 fxv4（VOCALOID4 / DSE4 合成核心）渲染。
// 已映射：歌词、音高、起止时间、力度（VEL）、用户手绘的音高偏差（PITD）、语言；音量 / 动态由宿主统一应用。
// 暂未映射：音符的颤音与滑音（已烘焙进宿主音高曲线，直接传入会与引擎自带的滑音重复）。

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using OpenUtau.Core.Render;
using OpenUtau.Core.Ustx;
using Serilog;

namespace OpenUtau.Core.V4 {

    public sealed class V4Renderer : IRenderer {

        /// <summary>宿主以 44.1 kHz 混音，fxv4 也以 44.1 kHz 输出。</summary>
        private const int kHostSampleRate = 44100;
        /// <summary>音高偏差曲线的采样间隔（毫秒）。</summary>
        private const double kCurveStepMs = 20.0;
        /// <summary>宿主音高曲线每 5 tick 一个采样。</summary>
        private const double kPitchTickStep = 5.0;

        private static readonly HashSet<string> supportedExp = new HashSet<string> {
            Format.Ustx.DYN,
            Format.Ustx.PITD,
            Format.Ustx.VEL,
            Format.Ustx.VOL,
        };

        public USingerType SingerType => EngineSingerTypes.V4;
        public bool SupportsRenderPitch => false;
        public bool SupportsPhonemeEnvelope => false;

        public bool SupportsExpression(UExpressionDescriptor descriptor)
            => supportedExp.Contains(descriptor.abbr);

        public RenderResult Layout(RenderPhrase phrase) => new RenderResult {
            leadingMs = phrase.leadingMs,
            positionMs = phrase.positionMs,
            estimatedLengthMs = phrase.durationMs + phrase.leadingMs,
        };

        public Task<RenderResult> Render(RenderPhrase phrase, Progress progress, int trackNo,
                CancellationTokenSource cancellation, bool isPreRender = false, RenderPhraseEvents? renderEvents = null) {
            return Task.Run(() => {
                cancellation.Token.ThrowIfCancellationRequested();
                if (phrase.singer is not V4Singer singer) {
                    throw new InvalidOperationException("V4Renderer 只能渲染 OpenLoidXV4 歌手。");
                }
                if (!File.Exists(singer.VoicePath)) {
                    throw new FileNotFoundException("找不到 VOCALOID4 声库（.ddb）：" + singer.VoicePath, singer.VoicePath);
                }
                string info = "OpenLoidXV4 " + singer.Name;
                progress.Complete(0, info);

                var result = Layout(phrase);
                List<V4Note> notes = BuildNotes(phrase);
                if (notes.Count == 0) {
                    result.samples = new float[Math.Max(1, (int)Math.Ceiling(
                        (phrase.durationMs + phrase.leadingMs) / 1000.0 * kHostSampleRate))];
                    progress.Complete(phrase.phones.Length, info);
                    return result;
                }

                try {
                    var engine = V4EngineCache.Get(singer.VoicePath);
                    V4Rendered rendered = engine.Render(notes, ResolveLanguage(phrase), cancellation.Token);
                    if (rendered.SampleRate != kHostSampleRate) {
                        throw new InvalidOperationException(
                            $"V4 引擎输出 {rendered.SampleRate} Hz，宿主需要 {kHostSampleRate} Hz。");
                    }
                    foreach (string warning in rendered.Warnings) Log.Warning("[V4Renderer] {Warning}", warning);
                    result.samples = AlignToHost(rendered, phrase);
                } catch (OperationCanceledException) {
                    throw;
                } catch (Exception ex) {
                    Log.Error(ex, "[V4Renderer] render failed");
                    throw;
                }
                Renderers.ApplyDynamics(phrase, result);
                progress.Complete(phrase.phones.Length, info);
                return result;
            }, cancellation.Token);
        }

        /// <summary>宿主音素 → V4 音符：去掉空歌词，裁掉重叠，音高限制在 0..127，力度 1.0 对应 64。</summary>
        private static List<V4Note> BuildNotes(RenderPhrase phrase) {
            var notes = new List<V4Note>(phrase.phones.Length);
            double previousEnd = double.NegativeInfinity;
            foreach (var phone in phrase.phones) {
                string lyric = (phone.phoneme ?? string.Empty).Trim();
                if (lyric.Length == 0) continue;
                double start = Math.Max(phone.positionMs / 1000.0, previousEnd);
                double end = Math.Max(phone.endMs / 1000.0, start + 0.02);
                int velocity = Math.Clamp((int)Math.Round(phone.velocity * 64.0), 1, 127);
                notes.Add(new V4Note(
                    lyric,
                    Math.Clamp(phone.tone, 0, 127),
                    start,
                    end,
                    velocity,
                    BuildPitchCurve(phrase, start * 1000.0, end * 1000.0)));
                previousEnd = end;
            }
            return notes;
        }

        /// <summary>
        /// 只取用户手绘的音高偏差（pitches 与 pitchesBeforeDeviation 之差，单位为音分）。
        /// 引擎端点值乘以 10 得到音分，所以这里写入 音分 / 10；形状码 1 为线性插值。
        /// 偏差全部小于 1 音分时返回 null，不传曲线。
        /// </summary>
        private static float[][]? BuildPitchCurve(RenderPhrase phrase, double startMs, double endMs) {
            float[] pitches = phrase.pitches;
            float[] baseline = phrase.pitchesBeforeDeviation;
            if (pitches.Length == 0 || baseline.Length != pitches.Length) return null;

            var points = new List<float[]>();
            bool any = false;
            for (double t = startMs; ; t += kCurveStepMs) {
                double at = Math.Min(t, endMs);
                double ticks = phrase.timeAxis.MsPosToNonExactTickPos(at) - phrase.position + phrase.leading;
                int index = Math.Clamp((int)Math.Round(ticks / kPitchTickStep), 0, pitches.Length - 1);
                float deviation = pitches[index] - baseline[index];
                if (Math.Abs(deviation) >= 1f) any = true;
                points.Add([(float)(at - startMs), deviation / 10f, 1f]);
                if (at >= endMs) break;
            }
            return any ? points.ToArray() : null;
        }

        /// <summary>取乐句内出现最多的语言 ID；没有指定时返回 null，交给引擎自动判断。</summary>
        private static string? ResolveLanguage(RenderPhrase phrase) {
            int? id = phrase.phones
                .Where(p => p.languageId.HasValue)
                .GroupBy(p => p.languageId!.Value)
                .OrderByDescending(g => g.Count())
                .Select(g => (int?)g.Key)
                .FirstOrDefault();
            return id switch {
                0 => "japanese",
                1 => "english",
                4 => "chinese",
                _ => null,
            };
        }

        /// <summary>
        /// 宿主期望 samples[0] 位于 (positionMs - leadingMs)；引擎音频起点为 AudioStartFrame，
        /// 这里补零或裁掉开头使两者对齐。
        /// </summary>
        private static float[] AlignToHost(V4Rendered rendered, RenderPhrase phrase) {
            double hostStartMs = phrase.positionMs - phrase.leadingMs;
            double audioStartMs = rendered.AudioStartFrame * 1000.0 / rendered.SampleRate;
            int shiftFrames = (int)Math.Round((audioStartMs - hostStartMs) * kHostSampleRate / 1000.0);
            if (shiftFrames == 0) return rendered.Samples;
            if (shiftFrames > 0) {
                var padded = new float[rendered.Samples.Length + shiftFrames];
                Array.Copy(rendered.Samples, 0, padded, shiftFrames, rendered.Samples.Length);
                return padded;
            }
            int drop = Math.Min(-shiftFrames, rendered.Samples.Length);
            var trimmed = new float[rendered.Samples.Length - drop];
            Array.Copy(rendered.Samples, drop, trimmed, 0, trimmed.Length);
            return trimmed;
        }

        public RenderPitchResult LoadRenderedPitch(RenderPhrase phrase)
            => new RenderPitchResult { ticks = Array.Empty<float>(), tones = Array.Empty<float>() };

        public UExpressionDescriptor[] GetSuggestedExpressions(USinger singer, URenderSettings renderSettings)
            => Array.Empty<UExpressionDescriptor>();

        public override string ToString() => Renderers.VOCALOID4_LOCAL;
    }
}
