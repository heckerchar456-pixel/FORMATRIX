namespace OpenUtau.Core.V7;

public sealed class V7VoiceType
{
	public string Name { get; set; } = "";

	public string TimbreModel { get; set; } = "";

	public string PitchModel { get; set; } = "";

	public string TimingModel { get; set; } = "";

	public int TimbreRow { get; set; }

	public int PitchRow { get; set; }

	public float ParamDyn { get; set; }

	public int ParamExp { get; set; } = 50;

	public int ParamAir { get; set; }

	public int ParamChar { get; set; }

	public float VibratoGain { get; set; } = 1f;
}
