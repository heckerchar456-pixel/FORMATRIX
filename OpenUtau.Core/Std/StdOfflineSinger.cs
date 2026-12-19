using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using OpenUtau.Core.Ustx;
using Serilog;

namespace OpenUtau.Core;

public sealed class StdOfflineSinger : USinger
{
	public override string Id { get; }

	public override string Name { get; }

	public override string Location { get; }

	public override string BasePath => StdOfflinePackages.VoicesPath;

	public override USingerType SingerType => EngineSingerTypes.SynthVStd;

	public int? Language { get; }

	public override string DefaultPhonemizer => (Language switch
	{
		1 => typeof(StdJapanesePhonemizer), 
		2 => typeof(StdMandarinPhonemizer), 
		3 => typeof(StdCantonesePhonemizer), 
		_ => typeof(StdEnglishPhonemizer), 
	}).FullName;

	public override IList<USubbank> Subbanks { get; } = Array.Empty<USubbank>();

	public string BankPath => Path.Combine(Location, "voice.nofs");

	internal StdOfflineSinger(string directory, string? name = null)
	{
		Location = directory;
		string fileName = Path.GetFileName(directory);
		Id = "synthv-std:" + fileName;
		string text = name;
		if (text == null)
		{
			if (fileName.Length > 17)
			{
				if (fileName[fileName.Length - 17] == ' ')
				{
					string text2 = fileName;
					text = text2.Substring(0, text2.Length - 17);
					goto IL_0068;
				}
			}
			text = fileName;
		}
		goto IL_0068;
		IL_0068:
		Name = text;
		Language = StdPhonemizer.ReadLanguage(BankPath);
		found = (loaded = true);
	}

	public override bool TryGetOto(string phoneme, out UOto oto)
	{
		oto = UOto.OfDummy(phoneme);
		return true;
	}

	public static IEnumerable<StdOfflineSinger> FindAll()
	{
		string voicesPath = StdOfflinePackages.VoicesPath;
		if (!Directory.Exists(voicesPath))
		{
			yield break;
		}
		foreach (string item in Directory.EnumerateDirectories(voicesPath))
		{
			if (!File.Exists(Path.Combine(item, "voice.nofs")))
			{
				continue;
			}
			string text = null;
			string text2 = Path.Combine(item, "std-name.json");
			if (File.Exists(text2))
			{
				try
				{
					text = JsonSerializer.Deserialize<string>(File.ReadAllText(text2));
				}
				catch (Exception ex) when ((ex is IOException || ex is JsonException) ? true : false)
				{
					Log.Warning<string>(ex, "Unable to read STD voice name {Path}", text2);
				}
			}
			yield return new StdOfflineSinger(item, text);
		}
	}
}
