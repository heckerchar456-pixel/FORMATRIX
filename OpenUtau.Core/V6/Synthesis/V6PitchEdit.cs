namespace OpenUtau.Core.V6.Synthesis;

public sealed record V6PitchEdit(long[] Ticks, float[] MidiCents, double TickSeconds, double OriginSeconds);
