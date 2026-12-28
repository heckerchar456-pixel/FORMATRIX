using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using OpenUtau.Classic;
using OpenUtau.Core.Ustx;
using OpenUtau.Core.Util;
using Serilog;

namespace OpenUtau.Core.OpenSv;

public sealed class OpenSvSinger : USinger
{
	public static readonly string[] Families = new string[4] { "duration", "f0", "acoustic", "vocoder" };

	public static string VoicesPath
	{
		get
		{
			if (!string.IsNullOrWhiteSpace(StudioEngineSettings.Current.OpenSvVoices))
			{
				return StudioEngineSettings.Current.OpenSvVoices;
			}
			return Path.Combine(SingletonBase<PathManager>.Inst.SingersPath, "OpenSV");
		}
	}

	public static string ModelsPath
	{
		get
		{
			if (!string.IsNullOrWhiteSpace(StudioEngineSettings.Current.OpenSvModels))
			{
				return StudioEngineSettings.Current.OpenSvModels;
			}
			return Path.Combine(SingletonBase<PathManager>.Inst.DataPath, "OpenSV", "models");
		}
	}

	public string ConfigurationPath { get; }

	public string ModelDirectory => ResolveModelDirectory(ConfigurationPath, Models, ModelsPath);

	public static string LibraryVoicesPath
	{
		get
		{
			string openSvLibrary = StudioEngineSettings.Current.OpenSvLibrary;
			if (!Directory.Exists(Path.Combine(openSvLibrary, "databases")))
			{
				return openSvLibrary;
			}
			return Path.Combine(openSvLibrary, "databases");
		}
	}

	public string SingingLanguage { get; }

	/// <summary>Synthesizer V Lite voicebank (no neural vocoder); rendered by the OPENSV-LITE plugin.</summary>
	public bool IsLite { get; }

	public string[] Languages { get; }

	public IReadOnlyDictionary<string, string> Models { get; }

	public string Identity { get; }

	public string[] VocalModes { get; }

	public string[] RapLanguages { get; }

	public bool EmbeddedModels { get; }

	public override string Id { get; }

	public override string Name { get; }

	public override string Location => Path.GetDirectoryName(ConfigurationPath);

	public override string BasePath => SingletonBase<PathManager>.Inst.SingersPath;

	public override USingerType SingerType => EngineSingerTypes.OpenSv;

	public override string Author { get; }

	public override string Voice => "OpenSV";

	public override string Version { get; }

	public override float PortraitOpacity => 0.67f;

	public override string Web => "";

	public override string OtherInfo => string.Join(Environment.NewLine, Errors);

	public override IList<string> Errors => (from p in FindMissingModels()
		select "Missing model: " + p).ToList();

	public override IList<USubbank> Subbanks { get; } = new List<USubbank>();

	public Type DefaultPhonemizerType => IsLite ? LitePhonemizerType : SingingLanguage switch
	{
		"english" => typeof(OpenSvEnglishPhonemizer), 
		"japanese" => typeof(OpenSvJapanesePhonemizer), 
		"mandarin" => typeof(OpenSvMandarinPhonemizer), 
		"cantonese" => typeof(OpenSvCantonesePhonemizer), 
		"spanish" => typeof(OpenSvSpanishPhonemizer), 
		"korean" => typeof(OpenSvKoreanPhonemizer), 
		_ => throw new NotSupportedException("Unsupported NOFS default language: " + SingingLanguage), 
	};

	private Type LitePhonemizerType => SingingLanguage switch
	{
		"english" => typeof(LiteSvEnglishPhonemizer), 
		"japanese" => typeof(LiteSvJapanesePhonemizer), 
		"mandarin" => typeof(LiteSvMandarinPhonemizer), 
		"cantonese" => typeof(LiteSvCantonesePhonemizer), 
		"spanish" => typeof(LiteSvSpanishPhonemizer), 
		"korean" => typeof(LiteSvKoreanPhonemizer), 
		_ => typeof(LiteSvAutoPhonemizer), 
	};

	public override string DefaultPhonemizer => DefaultPhonemizerType.FullName;

	public override string Avatar => Path.Combine(Location, "profile.png");

	public override string Portrait => Path.Combine(Location, "background.png");

	public override byte[] AvatarData
	{
		get
		{
			if (!File.Exists(Avatar))
			{
				return Array.Empty<byte>();
			}
			return File.ReadAllBytes(Avatar);
		}
	}

	internal static string ResolveModelDirectory(string configurationPath, IReadOnlyDictionary<string, string> models, string configured)
	{
		if (models.Count == 0 || models.All((KeyValuePair<string, string> m) => File.Exists(ModelPath(m.Key, m.Value, configured))))
		{
			return configured;
		}
		DirectoryInfo parent = Directory.GetParent(configurationPath);
		int num = 0;
		while (parent != null && num < 5)
		{
			string candidate = Path.Combine(parent.FullName, "models");
			if (models.All((KeyValuePair<string, string> m) => File.Exists(ModelPath(m.Key, m.Value, candidate))))
			{
				return candidate;
			}
			num++;
			parent = parent.Parent;
		}
		return configured;
	}

	internal string ResolvedModelPath(string family, string id)
	{
		return ModelPath(family, id, ModelDirectory);
	}

	public override byte[] LoadPortrait()
	{
		if (!File.Exists(Portrait))
		{
			return Array.Empty<byte>();
		}
		return File.ReadAllBytes(Portrait);
	}

	public OpenSvSinger(string configurationPath)
	{
		ConfigurationPath = Path.GetFullPath(configurationPath);
		using JsonDocument jsonDocument = ReadConfigurationPath(ConfigurationPath);
		JsonElement rootElement = jsonDocument.RootElement;
		Name = rootElement.GetProperty("name").GetString() ?? throw new InvalidDataException("Voice name is empty");
		Version = rootElement.GetProperty("version").ToString();
		Author = (rootElement.TryGetProperty("vendor", out var value) ? (value.GetString() ?? "") : "");
		SingingLanguage = rootElement.GetProperty("language").GetString() ?? "english";
		IsLite = rootElement.TryGetProperty("lite", out var liteValue) && liteValue.ValueKind == JsonValueKind.True;
		Languages = (rootElement.TryGetProperty("support_languages", out var value2) ? value2.EnumerateArray().Select((JsonElement p) =>
		{
			JsonElement jsonElement = p;
			return jsonElement.GetString();
		}).ToArray() : new string[1] { SingingLanguage });
		EmbeddedModels = rootElement.TryGetProperty("embedded", out var value3) && value3.ValueKind == JsonValueKind.True;
		Models = (EmbeddedModels ? new Dictionary<string, string>() : ReadModelReferences(rootElement));
		VocalModes = (rootElement.TryGetProperty("styles", out var value4) ? (from n in value4.EnumerateArray().Select((JsonElement s) =>
			{
				JsonElement jsonElement = s;
				return jsonElement.GetProperty("name").GetString();
			})
			where !n.StartsWith('(')
			select n).ToArray() : Array.Empty<string>());
		Subbanks.Add(new USubbank(new Subbank
		{
			Color = "",
			Suffix = "",
			ToneRanges = new string[1] { "C0-G9" }
		}));
		string[] vocalModes = VocalModes;
		foreach (string text in vocalModes)
		{
			if (!string.IsNullOrWhiteSpace(text))
			{
				Subbanks.Add(new USubbank(new Subbank
				{
					Color = text,
					Suffix = text,
					ToneRanges = new string[1] { "C0-G9" }
				}));
			}
		}
		RapLanguages = ((rootElement.TryGetProperty("rap_languages", out var value5) && value5.ValueKind == JsonValueKind.Array) ? value5.EnumerateArray().Select((JsonElement v) =>
		{
			JsonElement jsonElement = v;
			return jsonElement.GetString();
		}).ToArray() : Languages);
		foreach (string value6 in Models.Values)
		{
			if (!IsSafeModelId(value6))
			{
				throw new InvalidDataException("Invalid model identifier");
			}
		}
		Id = Path.GetRelativePath(BasePath, Location).Replace(Path.DirectorySeparatorChar, '/');
		if (!Path.GetFileName(ConfigurationPath).Equals("info.nofs", StringComparison.OrdinalIgnoreCase))
		{
			Id = Id + "/" + Path.GetFileName(ConfigurationPath);
		}
		using (FileStream source = File.OpenRead(ConfigurationPath))
		{
			Identity = Convert.ToHexString(SHA256.HashData(source));
		}
		found = (loaded = true);
	}

	public IEnumerable<string> FindMissingModels()
	{
		if (!EmbeddedModels)
		{
			return MissingModels(Models, ModelDirectory);
		}
		return Array.Empty<string>();
	}

	internal static IEnumerable<string> MissingModels(IReadOnlyDictionary<string, string> models, string? directory = null)
	{
		string[] families = Families;
		string[] array = families;
		foreach (string text in array)
		{
			if (!models.TryGetValue(text, out string value))
			{
				yield return text + " (not specified in info.nofs)";
			}
			else if (!File.Exists(ModelPath(text, value, directory)))
			{
				yield return text + "/" + value + ".dnni";
			}
		}
	}

	internal static string ModelPath(string family, string id, string? directory = null)
	{
		string text = Path.Combine(directory ?? ModelsPath, family);
		string leaf = id + ".dnni";
		string text2 = Path.Combine(text, leaf);
		if (File.Exists(text2) || !Directory.Exists(text))
		{
			return text2;
		}
		return Directory.EnumerateFiles(text).FirstOrDefault((string file) => Path.GetFileName(file).Equals(leaf, StringComparison.OrdinalIgnoreCase)) ?? text2;
	}

	internal static JsonDocument ReadConfigurationPath(string path)
	{
		using FileStream fileStream = File.OpenRead(path);
		Span<byte> span = stackalloc byte[4];
		fileStream.ReadExactly(span);
		if (BinaryPrimitives.ReadUInt32LittleEndian(span) == 62848)
		{
			return OpenSvNative.Inspect(path);
		}
		if (fileStream.Length > 4194500)
		{
			throw new InvalidDataException("Voice metadata exceeds the supported size limit");
		}
		return ReadConfiguration(File.ReadAllBytes(path));
	}

	internal static JsonDocument ReadConfiguration(ReadOnlyMemory<byte> bytes)
	{
		bytes = LegacyVoiceMetadata.Decode(bytes);
		if (bytes.Span.StartsWith("\ufeff"u8))
		{
			bytes = bytes.Slice(3);
		}
		return JsonDocument.Parse(bytes);
	}

	internal static Dictionary<string, string> ReadModelReferences(JsonElement config)
	{
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.Ordinal);
		string[] families = Families;
		foreach (string text in families)
		{
			if (config.TryGetProperty(text, out var value))
			{
				if (value.ValueKind != JsonValueKind.String || !IsSafeModelId(value.GetString()))
				{
					throw new InvalidDataException("Invalid " + text + " model identifier in info.nofs");
				}
				dictionary.Add(text, value.GetString());
			}
		}
		if (!dictionary.ContainsKey("acoustic"))
		{
			throw new InvalidDataException("Voice configuration lacks an acoustic model reference");
		}
		return dictionary;
	}

	public static bool IsSafeModelId(string? id)
	{
		bool flag = string.IsNullOrWhiteSpace(id) || id.Length > 240;
		if (!flag)
		{
			flag = ((id == "." || id == "..") ? true : false);
		}
		if (flag || id.EndsWith(' ') || id.EndsWith('.'))
		{
			return false;
		}
		if (id.Any((char character) => char.IsControl(character) || "<>:\"/\\|?*".Contains(character)))
		{
			return false;
		}
		string text = id.Split('.')[0].TrimEnd(' ').ToUpperInvariant();
		switch (text)
		{
		case "CON":
		case "PRN":
		case "AUX":
		case "NUL":
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		if (!flag)
		{
			if (text.Length == 4 && (text.StartsWith("COM", StringComparison.Ordinal) || text.StartsWith("LPT", StringComparison.Ordinal)))
			{
				char c = text[3];
				if (c >= '1')
				{
					return c > '9';
				}
				return true;
			}
			return true;
		}
		return false;
	}

	public override bool TryGetOto(string phoneme, out UOto oto)
	{
		var (text, key) = OpenSvPhones.DecodeAlias(phoneme, SingingLanguage);
		if (Languages.Contains(text) && OpenSvPhones.Get(text).ContainsKey(key))
		{
			oto = UOto.OfDummy(phoneme);
			return true;
		}
		oto = null;
		return false;
	}

	public override bool TryGetMappedOto(string phoneme, int tone, string color, out UOto oto)
	{
		return TryGetOto(phoneme, out oto);
	}

	public override Dictionary<string, UOto> GetSuggestions(string text, bool isAlias)
	{
		return OpenSvPhones.Get(SingingLanguage).Keys.Where((string p) => p.Contains(text, StringComparison.OrdinalIgnoreCase)).ToDictionary((string p) => p, (string p) => UOto.OfDummy(OpenSvPhones.Alias(SingingLanguage, p)));
	}

	public static IEnumerable<USinger> FindAll()
	{
		IEnumerable<string> enumerable = (from p in new string[2] { VoicesPath, LibraryVoicesPath }.Where((string p) => !string.IsNullOrWhiteSpace(p) && Directory.Exists(p)).Distinct(StringComparer.OrdinalIgnoreCase).SelectMany((string p) => Directory.EnumerateFiles(p, "*.nofs", SearchOption.AllDirectories))
			where Path.GetFileName(p).Equals("info.nofs", StringComparison.OrdinalIgnoreCase) || Path.GetFileName(p).StartsWith("info.", StringComparison.OrdinalIgnoreCase) || Path.GetFileName(p).Equals("voice.nofs", StringComparison.OrdinalIgnoreCase)
			select p).Distinct(StringComparer.OrdinalIgnoreCase);
		foreach (string item in enumerable)
		{
			OpenSvSinger openSvSinger = null;
			try
			{
				openSvSinger = new OpenSvSinger(item);
			}
			catch (Exception ex)
			{
				Log.Warning<string>(ex, "Unable to read OpenSV voice {Path}", item);
			}
			if (openSvSinger != null)
			{
				yield return openSvSinger;
			}
		}
	}

	public static IEnumerable<USinger> GroupForSelection(IEnumerable<USinger> singers, USinger? selected = null)
	{
		USinger[] source = singers.ToArray();
		return source.Where((USinger s) => !(s is OpenSvSinger)).Concat(from s in source.OfType<OpenSvSinger>()
			group s by (Name: s.Name, Author: s.Author) into g
			select g.FirstOrDefault((OpenSvSinger s) => s.Id == selected?.Id) ?? (from s in g
				orderby SfpkInstaller.VersionKey(s.Version) descending, File.GetLastWriteTimeUtc(s.ConfigurationPath) descending
				select s).First());
	}

	public static OpenSvSinger[] Versions(OpenSvSinger singer)
	{
		return (from s in (from s in SingletonBase<SingerManager>.Inst.Singers.Values.OfType<OpenSvSinger>().Append(singer)
				where s.Name == singer.Name && s.Author == singer.Author
				select s).DistinctBy((OpenSvSinger s) => s.Identity)
			orderby SfpkInstaller.VersionKey(s.Version) descending
			select s).DistinctBy((OpenSvSinger s) => s.Version).ToArray();
	}
}
