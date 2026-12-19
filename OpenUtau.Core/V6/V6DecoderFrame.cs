namespace OpenUtau.Core.V6;

public sealed record V6DecoderFrame(int Index, float Level, float NoiseDb, float SampleRate, float[] Harmonics, float[] Noise);
