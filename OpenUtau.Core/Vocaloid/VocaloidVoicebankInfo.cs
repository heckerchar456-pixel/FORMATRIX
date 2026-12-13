using System.Collections.Generic;
using System.IO;

namespace OpenUtau.Core.Vocaloid;

public class VocaloidVoicebankInfo
{
	public string Id { get; set; } = string.Empty;

	public string Name { get; set; } = string.Empty;

	public VocaloidVersion Version { get; set; } = VocaloidVersion.Vocaloid3;

	public string ComponentId { get; set; } = string.Empty;

	public string InstallPath { get; set; } = string.Empty;

	public string? DdbPath { get; set; }

	public string? DdiPath { get; set; }

	public string Language { get; set; } = "Japanese";

	public string Author { get; set; } = "Crypton Future Media / Yamaha";

	public string VoiceActor { get; set; } = string.Empty;

	public string? AvatarPath { get; set; }

	public string? PortraitPath { get; set; }

	public bool HasXsy { get; set; }

	public bool HasGrowl { get; set; }

	public bool HasEvec { get; set; }

	public List<string> Colors { get; set; } = new List<string>();

	public Dictionary<string, string> SubbankDdbPaths { get; set; } = new Dictionary<string, string>();

	public Dictionary<string, string> SubbankDdiPaths { get; set; } = new Dictionary<string, string>();

	public bool IsValid
	{
		get
		{
			if (!string.IsNullOrEmpty(Name))
			{
				if (string.IsNullOrEmpty(DdbPath) || !File.Exists(DdbPath))
				{
					return Directory.Exists(InstallPath);
				}
				return true;
			}
			return false;
		}
	}
}
