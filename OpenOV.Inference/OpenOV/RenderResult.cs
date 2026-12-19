using System.Collections.Generic;

namespace OpenOV;

public sealed record RenderResult(float[] Samples, int SampleRate, float[] PitchCents, IReadOnlyList<TimedPhoneme> Phonemes, double ScoreOriginSeconds);
