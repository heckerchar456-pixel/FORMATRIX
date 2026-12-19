using System.Collections.Generic;
using System.IO;
using System.Linq;
using YamlDotNet.Serialization;

namespace OpenOV;

public sealed class VoiceConfig
{
	[YamlMember(Alias = "format_version", ApplyNamingConventions = false)]
	public int FormatVersion { get; set; } = 1;

	public string Timbre { get; set; } = string.Empty;

	public string Pitch { get; set; } = string.Empty;

	public string Timing { get; set; } = string.Empty;

	public List<VoiceStyle> Styles { get; set; } = new List<VoiceStyle>();

	public void Validate()
	{
		if (FormatVersion != 1)
		{
			throw new InvalidDataException($"Unsupported Omnivocal package version {FormatVersion}.");
		}
		if (string.IsNullOrWhiteSpace(Timbre) || string.IsNullOrWhiteSpace(Pitch) || string.IsNullOrWhiteSpace(Timing))
		{
			throw new InvalidDataException("omnivocal.yaml requires timbre, pitch and timing model paths.");
		}
		if (Styles == null || Styles.Count == 0)
		{
			throw new InvalidDataException("omnivocal.yaml lists no styles.");
		}
		if (Styles.Any((VoiceStyle s) => s == null || string.IsNullOrWhiteSpace(s.Name) || s.Timbre < 0 || s.Pitch < 0 || s.Timing < 0))
		{
			throw new InvalidDataException("Every style needs a name and nonnegative model indices.");
		}
		IGrouping<string, VoiceStyle> grouping = (from s in Styles
			group s by s.Name).FirstOrDefault((IGrouping<string, VoiceStyle> g) => g.Count() > 1);
		if (grouping != null)
		{
			throw new InvalidDataException("omnivocal.yaml lists style '" + grouping.Key + "' twice.");
		}
	}
}
