using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using OpenUtau.Classic;
using OpenUtau.Core.Ustx;
using OpenUtau.Core.V6.Synthesis;

namespace OpenUtau.Core.V6;

public sealed class V6Singer : USinger
{
	private readonly Voicebank voicebank;

	private readonly List<string> errors = new List<string>();

	private readonly List<USubbank> subbanks = new List<USubbank>
	{
		new USubbank(new Subbank
		{
			ToneRanges = new string[1] { "C0-G9" }
		})
	};

	private V6Registration? registration;

	private bool? omnivocal;

	private string? modelFingerprint;

	public V6Config Config { get; private set; } = new V6Config();

	public V6Registration Registration => registration ?? (registration = V6Registration.Read(Location, Config.bank_id));

	public override string Id => voicebank.Id;

	public override string Name => voicebank.Name;

	public override Dictionary<string, string> LocalizedNames => voicebank.LocalizedNames;

	public override USingerType SingerType => EngineSingerTypes.V6;

	public override string BasePath => voicebank.BasePath;

	public override string Location => Path.GetDirectoryName(voicebank.File);

	public string ModelDirectory => V6Host.ModelDirectory(Config, Location);

	public bool Omnivocal
	{
		get
		{
			bool valueOrDefault = omnivocal == true;
			if (!omnivocal.HasValue)
			{
				valueOrDefault = OmnivocalModel.Is(V6ModelFile.Load(Path.Combine(ModelDirectory, Registration.TimbreModel + ".vtb2")));
				omnivocal = valueOrDefault;
				return valueOrDefault;
			}
			return valueOrDefault;
		}
	}

	public override string Author => voicebank.Author;

	public override string Voice => voicebank.Voice;

	public override string Web => voicebank.Web;

	public override string Version => voicebank.Version;

	public override string OtherInfo => voicebank.OtherInfo;

	public override IList<string> Errors => errors;

	public override IList<USubbank> Subbanks => subbanks;

	public override string DefaultPhonemizer
	{
		get
		{
			if (Config.language_id == 1)
			{
				return typeof(V6EnglishPhonemizer).FullName;
			}
			if (Config.language_id == 4)
			{
				return typeof(V6ChinesePhonemizer).FullName;
			}
			string text = (Name ?? "").ToLowerInvariant();
			string text2 = (Location ?? "").ToLowerInvariant();
			if (text.Contains("english") || text.Contains(" eng") || text.EndsWith("eng") || text.Contains("po-uta") || text.Contains("allen") || text.Contains("chris") || text2.Contains("english") || text2.Contains("_eng") || text2.Contains("po-uta"))
			{
				return typeof(V6EnglishPhonemizer).FullName;
			}
			return typeof(V6JapanesePhonemizer).FullName;
		}
	}

	public override string Avatar => Asset(voicebank.Image);

	public override byte[] AvatarData => ReadAsset(Avatar);

	public override string Portrait => Asset(voicebank.Portrait);

	public override float PortraitOpacity => voicebank.PortraitOpacity;

	public override int PortraitHeight => voicebank.PortraitHeight;

	public override string Sample => Asset(voicebank.Sample);

	public override IList<UOto> Otos => Array.Empty<UOto>();

	public override bool AllowsTrailingPhonemes => true;

	public V6Singer(Voicebank voicebank)
	{
		this.voicebank = voicebank;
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
		modelFingerprint = null;
		registration = null;
		omnivocal = null;
		V6Host.Invalidate(Location);
		V6LocalVoice.Invalidate(Location);
		subbanks.Clear();
		subbanks.Add(new USubbank(new Subbank
		{
			Color = "",
			Suffix = "",
			ToneRanges = new string[1] { "C0-G9" }
		}));
		Config = new V6Config();
		try
		{
			Config = Yaml.DefaultDeserializer.Deserialize<V6Config>(File.ReadAllText(Path.Combine(Location, "v6.yaml"))) ?? throw new InvalidDataException("v6.yaml is empty.");
			Config.Validate();
			IReadOnlyList<V6Speaker> readOnlyList = V6Speakers.Available(this);
			HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			foreach (V6Speaker item in readOnlyList)
			{
				string text = item.Name?.Trim() ?? "";
				if (!string.IsNullOrEmpty(text) && hashSet.Add(text))
				{
					subbanks.Add(new USubbank(new Subbank
					{
						Color = text,
						Suffix = text,
						ToneRanges = new string[1] { "C0-G9" }
					}));
				}
			}
			loaded = true;
		}
		catch (Exception ex)
		{
			errors.Add(ex.Message);
		}
	}

	public string ModelFingerprint()
	{
		if (modelFingerprint != null)
		{
			return modelFingerprint;
		}
		using IncrementalHash incrementalHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
		foreach (string item in Directory.EnumerateFiles(ModelDirectory).Where((string path) =>
		{
			switch (Path.GetExtension(path))
			{
			case ".vpit":
			case ".vpn2":
			case ".vtmg":
			case ".vtb2":
				return true;
			default:
				return false;
			}
		}).OrderBy((string path) => path, StringComparer.Ordinal)
			.Prepend(Path.Combine(Location, "bank.json")))
		{
			using FileStream source = File.OpenRead(item);
			incrementalHash.AppendData(SHA256.HashData(source));
		}
		return modelFingerprint = Convert.ToHexString(incrementalHash.GetHashAndReset());
	}

	public string ResolvePhonemes(string alias)
	{
		return V6Phonemizer.Decode(alias).phonemes;
	}

	public override bool TryGetOto(string phoneme, out UOto oto)
	{
		oto = null;
		if (!loaded || string.IsNullOrWhiteSpace(phoneme))
		{
			return false;
		}
		if (phoneme != "br")
		{
			try
			{
				V6Phonemizer.Decode(phoneme);
			}
			catch (InvalidDataException)
			{
				return false;
			}
		}
		oto = UOto.OfDummy(phoneme);
		return true;
	}

	private string? Asset(string? path)
	{
		if (!string.IsNullOrEmpty(path))
		{
			return Path.Combine(Location, path);
		}
		return null;
	}

	private static byte[]? ReadAsset(string? path)
	{
		if (path == null || !File.Exists(path))
		{
			return null;
		}
		return File.ReadAllBytes(path);
	}

	public override byte[] LoadPortrait()
	{
		return ReadAsset(Portrait);
	}

	public override byte[] LoadSample()
	{
		return ReadAsset(Sample);
	}
}
