namespace OpenUtau.Core.V6.Synthesis;

public sealed record V6Phoneme(double Start, double End, string Name, float Pitch, bool NoteStart, bool Nucleus, int Class, int Note = -1)
{
	public double Duration => End - Start;
}
