namespace OpenUtau.Core.Vocaloid;

public class DdbSampleEntry
{
	public string Phoneme { get; set; } = string.Empty;

	public long Offset { get; set; }

	public long Length { get; set; }

	public int SampleRate { get; set; } = 44100;

	public int Channels { get; set; } = 1;

	public int BitsPerSample { get; set; } = 16;

	public double Preutterance { get; set; } = 30.0;

	public double Overlap { get; set; } = 15.0;

	public double Consonant { get; set; } = 50.0;

	public double Cutoff { get; set; }
}
