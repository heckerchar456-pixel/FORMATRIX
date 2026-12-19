using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OpenUtau.Classic;
using OpenUtau.Core.Ustx;
using OpenUtau.Core.Util;
using Serilog;

namespace OpenUtau.Core.V7;

public sealed class V7Singer : USinger
{
	private readonly List<string> errors = new List<string>();

	private readonly List<USubbank> subbanks = new List<USubbank>();

	private V7Manifest? manifest;

	public V7Manifest? Manifest => manifest;

	public override string Id { get; }

	public override string Name { get; }

	public override string Version => manifest?.Version ?? "7.0.0";

	public override USingerType SingerType => EngineSingerTypes.V7;

	public override string Location { get; }

	public override string BasePath => Location;

	public override IList<string> Errors => errors;

	public override IList<USubbank> Subbanks => subbanks;

	public override string DefaultPhonemizer
	{
		get
		{
			string text = (manifest?.BankName ?? Name ?? "").ToLowerInvariant();
			string text2 = (Location ?? "").ToLowerInvariant();
			if (text.Contains("english") || text.Contains(" eng") || text.EndsWith("eng") || text.Contains("po-uta") || text.Contains("allen") || text.Contains("chris") || text2.Contains("english") || text2.Contains("_eng") || text2.Contains("po-uta"))
			{
				return typeof(V7EnglishPhonemizer).FullName;
			}
			return typeof(V7JapanesePhonemizer).FullName;
		}
	}

	public override bool AllowsTrailingPhonemes => true;

	public override string Avatar
	{
		get
		{
			string text = Path.Combine(Location, "icon.png");
			if (!File.Exists(text))
			{
				return null;
			}
			return text;
		}
	}

	public override string Portrait
	{
		get
		{
			string text = Path.Combine(Location, "overlay.png");
			if (File.Exists(text))
			{
				return text;
			}
			text = Path.Combine(Location, "setup.bmp");
			if (!File.Exists(text))
			{
				return null;
			}
			return text;
		}
	}

	public V7Singer(string directory)
	{
		Location = Path.GetFullPath(directory);
		manifest = V7Manifest.Load(Location);
		Name = ((!string.IsNullOrEmpty(manifest?.BankName)) ? manifest.BankName : Path.GetFileName(Location));
		Id = "v7:" + Name.ToLowerInvariant();
		found = true;
		Reload();
	}

	public V7Singer(Voicebank voicebank)
	{
		Location = Path.GetFullPath(Path.GetDirectoryName(voicebank.File));
		manifest = V7Manifest.Load(Location);
		Name = ((!string.IsNullOrEmpty(manifest?.BankName)) ? manifest.BankName : voicebank.Name);
		Id = "v7:" + Name.ToLowerInvariant();
		found = true;
		Reload();
	}

	public override void EnsureLoaded()
	{
		if (!loaded)
		{
			Reload();
		}
	}

	public override void Reload()
	{
		loaded = false;
		errors.Clear();
		subbanks.Clear();
		manifest = V7Manifest.Load(Location);
		if (manifest == null)
		{
			errors.Add("No valid VOCALOID7 .vmanifest found in " + Location);
			return;
		}
		if (manifest.VoiceTypes.Count > 0)
		{
			for (int i = 0; i < manifest.VoiceTypes.Count; i++)
			{
				V7VoiceType v7VoiceType = manifest.VoiceTypes[i];
				subbanks.Add(new USubbank(new Subbank
				{
					Color = ((i == 0) ? "" : v7VoiceType.Name),
					Suffix = v7VoiceType.Name,
					ToneRanges = new string[1] { "C0-G9" }
				}));
			}
		}
		else
		{
			subbanks.Add(new USubbank(new Subbank
			{
				Color = "",
				Suffix = "",
				ToneRanges = new string[1] { "C0-G9" }
			}));
		}
		loaded = true;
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

	public static IEnumerable<USinger> FindAll()
	{
		HashSet<string> visitedDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFiles), "VOCALOID7", "VoiceBank");
		if (Directory.Exists(path))
		{
			foreach (string item in Directory.EnumerateDirectories(path))
			{
				if (visitedDirs.Add(item) && Directory.EnumerateFiles(item, "*.vmanifest").Any())
				{
					V7Singer v7Singer = null;
					try
					{
						v7Singer = new V7Singer(item);
					}
					catch (Exception ex)
					{
						Log.Warning<string>(ex, "Failed to load VOCALOID7 singer at {Path}", item);
					}
					if (v7Singer != null && v7Singer.Loaded)
					{
						yield return v7Singer;
					}
				}
			}
		}
		string environmentVariable = Environment.GetEnvironmentVariable("OPENV7_VOICES");
		if (!string.IsNullOrEmpty(environmentVariable) && Directory.Exists(environmentVariable))
		{
			foreach (string item2 in Directory.EnumerateDirectories(environmentVariable))
			{
				if (visitedDirs.Add(item2) && Directory.EnumerateFiles(item2, "*.vmanifest").Any())
				{
					V7Singer v7Singer2 = null;
					try
					{
						v7Singer2 = new V7Singer(item2);
					}
					catch (Exception ex2)
					{
						Log.Warning<string>(ex2, "Failed to load VOCALOID7 singer at {Path}", item2);
					}
					if (v7Singer2 != null && v7Singer2.Loaded)
					{
						yield return v7Singer2;
					}
				}
			}
		}
		if (SingletonBase<PathManager>.Inst?.SingersPaths == null)
		{
			yield break;
		}
		foreach (string singersPath in SingletonBase<PathManager>.Inst.SingersPaths)
		{
			if (!Directory.Exists(singersPath))
			{
				continue;
			}
			foreach (string item3 in Directory.EnumerateFiles(singersPath, "*.vmanifest", SearchOption.AllDirectories))
			{
				string directoryName = Path.GetDirectoryName(item3);
				if (visitedDirs.Add(directoryName))
				{
					V7Singer v7Singer3 = null;
					try
					{
						v7Singer3 = new V7Singer(directoryName);
					}
					catch (Exception ex3)
					{
						Log.Warning<string>(ex3, "Failed to load VOCALOID7 singer at {Path}", directoryName);
					}
					if (v7Singer3 != null && v7Singer3.Loaded)
					{
						yield return v7Singer3;
					}
				}
			}
		}
	}
}
