namespace OpenUtau.Core.V6.Synthesis;

public sealed record V6Note(double Start, double End, float? Pitch, string[] Phonemes, int Meter = 4, float Position = 0f, bool Flag = false, int Language = 0, int?[]? PhonemeTicks = null)
{
	public bool Rest => !Pitch.HasValue;
}
