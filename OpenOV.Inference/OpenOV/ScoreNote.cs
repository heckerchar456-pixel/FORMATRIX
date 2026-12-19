namespace OpenOV;

public sealed class ScoreNote
{
	public long StartTick { get; init; }

	public long DurationTick { get; init; }

	public int Pitch { get; init; } = 60;

	public string Lyric { get; init; } = string.Empty;

	public string? Phonemes { get; init; }

	public string? PhoneticHint { get; init; }

	public int?[]? PhonemeOffsets { get; init; }
}
