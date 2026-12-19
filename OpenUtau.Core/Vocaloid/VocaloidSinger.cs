using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using OpenUtau.Classic;
using OpenUtau.Core.Ustx;
using Serilog;

namespace OpenUtau.Core.Vocaloid;

public class VocaloidSinger : USinger
{
	private readonly List<string> errors = new List<string>();

	private readonly List<USubbank> subbanks = new List<USubbank>();

	private readonly List<UOto> otos = new List<UOto>();

	private readonly Voicebank? voicebank;

	public override string Id => Info.Id;

	public override string Name => Info.Name;

	public override USingerType SingerType => EngineSingerTypes.Vocaloid;

	public override string BasePath => Info.InstallPath;

	public override string Author => Info.Author;

	public override string Voice
	{
		get
		{
			if (!string.IsNullOrEmpty(Info.VoiceActor))
			{
				return Info.VoiceActor;
			}
			return Info.Name;
		}
	}

	public override string Location => Info.InstallPath;

	public override string Web => "https://www.vocaloid.com";

	public override string Version => Info.Version.GetDisplayName();

	public override string OtherInfo => $"Component ID: {Info.ComponentId}\nLanguage: {Info.Language}\nXSY: {Info.HasXsy}\nGrowl: {Info.HasGrowl}";

	public override IList<string> Errors => errors;

	public override string? Avatar => Info.AvatarPath;

	public override string? Portrait => Info.PortraitPath;

	public override float PortraitOpacity => 0.75f;

	public override int PortraitHeight => 0;

	public override string? Sample => null;

	public override string DefaultPhonemizer => "OpenUtau.Plugin.Builtin." + GetLanguageId(Info.Language) switch
	{
		1 => "VocaloidEnglishPhonemizer", 
		2 => "VocaloidKoreanPhonemizer", 
		3 => "VocaloidSpanishPhonemizer", 
		4 => "VocaloidChinesePhonemizer", 
		_ => "VocaloidJapanesePhonemizer", 
	};

	public override Encoding TextFileEncoding => Encoding.UTF8;

	public override IList<USubbank> Subbanks => subbanks;

	public override IList<UOto> Otos => otos;

	public override bool AllowsTrailingPhonemes => true;

	public VocaloidVoicebankInfo Info { get; }

	internal static int GetLanguageId(string? language)
	{
		switch (language?.Trim().ToLowerInvariant())
		{
		case "english":
		case "en":
			return 1;
		case "ko":
		case "korean":
			return 2;
		case "spanish":
		case "es":
			return 3;
		case "chinese":
		case "zh":
		case "mandarin":
			return 4;
		default:
			return 0;
		}
	}

	public override bool TryGetOto(string phoneme, out UOto oto)
	{
		if (string.IsNullOrWhiteSpace(phoneme))
		{
			oto = null;
			return false;
		}
		oto = UOto.OfDummy(phoneme);
		return true;
	}

	public override bool TryGetMappedOto(string phoneme, int tone, out UOto oto)
	{
		return TryGetOto(phoneme, out oto);
	}

	public override bool TryGetMappedOto(string phoneme, int tone, string color, out UOto oto)
	{
		return TryGetOto(phoneme, out oto);
	}

	public override Dictionary<string, UOto> GetSuggestions(string text, bool isAlias)
	{
		return new Dictionary<string, UOto>();
	}

	public VocaloidSinger(VocaloidVoicebankInfo info)
	{
		Info = info;
		found = true;
		loaded = true;
		InitSubbanks();
	}

	public VocaloidSinger(Voicebank v)
	{
		voicebank = v;
		string text = ((!string.IsNullOrEmpty(v.File) && Directory.Exists(Path.GetDirectoryName(v.File))) ? Path.GetDirectoryName(v.File) : v.BasePath);
		string fileName = Path.GetFileName(text);
		string text2 = fileName;
		VocaloidVersion version = VocaloidVersion.Vocaloid2;
		string lang = "Japanese";
		string path = Path.Combine(text, "vocaloid.yaml");
		if (File.Exists(path))
		{
			try
			{
				string[] array = File.ReadAllLines(path);
				for (int i = 0; i < array.Length; i++)
				{
					string text3 = array[i].Trim();
					if (text3.StartsWith("component_id:", StringComparison.OrdinalIgnoreCase))
					{
						text2 = text3.Substring("component_id:".Length).Trim(new char[3] { ' ', '"', '\'' });
					}
					else if (text3.StartsWith("version:", StringComparison.OrdinalIgnoreCase))
					{
						string text4 = text3.Substring("version:".Length).Trim(new char[3] { ' ', '"', '\'' });
						if (text4.Contains("5"))
						{
							version = VocaloidVersion.Vocaloid5;
						}
						else if (text4.Contains("4"))
						{
							version = VocaloidVersion.Vocaloid4;
						}
						else if (text4.Contains("3"))
						{
							version = VocaloidVersion.Vocaloid3;
						}
						else if (text4.Contains("2"))
						{
							version = VocaloidVersion.Vocaloid2;
						}
					}
					else if (text3.StartsWith("language:", StringComparison.OrdinalIgnoreCase))
					{
						lang = text3.Substring("language:".Length).Trim(new char[3] { ' ', '"', '\'' });
					}
				}
			}
			catch
			{
			}
		}
		else if (v.Version != null)
		{
			if (v.Version.Contains("5"))
			{
				version = VocaloidVersion.Vocaloid5;
			}
			else if (v.Version.Contains("4"))
			{
				version = VocaloidVersion.Vocaloid4;
			}
			else if (v.Version.Contains("3"))
			{
				version = VocaloidVersion.Vocaloid3;
			}
			else if (v.Version.Contains("2"))
			{
				version = VocaloidVersion.Vocaloid2;
			}
		}
		VocaloidVoicebankInfo vocaloidVoicebankInfo = VocaloidRegistryScanner.CreateVoicebankInfo((!string.IsNullOrEmpty(v.Id)) ? v.Id : ("vocaloid_" + text2), (!string.IsNullOrEmpty(v.Name)) ? v.Name : fileName, version, text2, text, lang);
		if (!string.IsNullOrEmpty(v.Author))
		{
			vocaloidVoicebankInfo.Author = v.Author;
		}
		if (!string.IsNullOrEmpty(v.Voice))
		{
			vocaloidVoicebankInfo.VoiceActor = v.Voice;
		}
		if (!string.IsNullOrEmpty(v.Image))
		{
			vocaloidVoicebankInfo.AvatarPath = Path.Combine(text, v.Image);
		}
		if (!string.IsNullOrEmpty(v.Portrait))
		{
			vocaloidVoicebankInfo.PortraitPath = Path.Combine(text, v.Portrait);
		}
		if (v.Subbanks != null && v.Subbanks.Count > 0)
		{
			foreach (Subbank subbank in v.Subbanks)
			{
				if (!string.IsNullOrEmpty(subbank.Color) && !vocaloidVoicebankInfo.Colors.Contains(subbank.Color))
				{
					vocaloidVoicebankInfo.Colors.Add(subbank.Color);
				}
			}
		}
		Info = vocaloidVoicebankInfo;
		found = true;
		loaded = true;
		InitSubbanks();
	}

	private void InitSubbanks()
	{
		subbanks.Clear();
		if (Info.Colors.Count > 0)
		{
			foreach (string color in Info.Colors)
			{
				subbanks.Add(new USubbank(new Subbank
				{
					Color = color,
					Suffix = color,
					Prefix = ""
				}));
			}
			return;
		}
		subbanks.Add(new USubbank(new Subbank
		{
			Color = "",
			Suffix = "",
			Prefix = ""
		}));
	}

	public override void EnsureLoaded()
	{
		if (!Loaded)
		{
			Reload();
		}
	}

	public override void Reload()
	{
		if (!Found)
		{
			return;
		}
		try
		{
			InitSubbanks();
			loaded = true;
		}
		catch (Exception ex)
		{
			Log.Error(ex, "Failed to reload Vocaloid singer " + Name);
		}
	}
}
