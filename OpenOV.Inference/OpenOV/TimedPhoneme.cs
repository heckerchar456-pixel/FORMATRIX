namespace OpenOV;

public sealed record TimedPhoneme(double Start, double End, string Name, float Pitch, bool NoteStart, bool Nucleus, int Class, int Note = -1)
{
	public double Duration => End - Start;
}
