using System;

namespace OpenUtau.Core.Vocaloid;

[Serializable]
public class VocaloidNoteData
{
	public int PositionTick { get; set; }

	public int DurationTick { get; set; }

	public int Tone { get; set; }

	public string Lyric { get; set; } = string.Empty;

	public string Phoneme { get; set; } = string.Empty;

	public int Velocity { get; set; } = 64;
}
