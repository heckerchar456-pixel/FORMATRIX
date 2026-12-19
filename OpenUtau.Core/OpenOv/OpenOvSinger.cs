using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OpenOV;
using OpenUtau.Core.Ustx;
using OpenUtau.Core.Util;
using Serilog;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace OpenUtau.Core.OpenOv;

public sealed class OpenOvSinger : USinger
{
	private readonly object modelLock = new object();

	private Voice? model;

	public static string VoicesPath
	{
		get
		{
			string openOvVoices = StudioEngineSettings.Current.OpenOvVoices;
			if (!string.IsNullOrWhiteSpace(openOvVoices))
			{
				return openOvVoices;
			}
			string text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "OpenOV", "voices");
			if (!Directory.Exists(text))
			{
				return Path.Combine(SingletonBase<PathManager>.Inst.SingersPath, "OpenOV");
			}
			return text;
		}
	}

	public override string Id { get; }

	public override string Name { get; }

	public override string BasePath { get; }

	public override string Location { get; }

	public override USingerType SingerType => EngineSingerTypes.OpenOv;

	public override string DefaultPhonemizer => typeof(OpenOvPhonemizer).FullName;

	public override IList<USubbank> Subbanks { get; } = Array.Empty<USubbank>();

	internal VoiceConfig Config { get; }

	internal OpenOvSinger(string root, string metadata)
	{
		//IL_006a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0079: Expected Obj, but got Unknown
		BasePath = root;
		Location = Path.GetDirectoryName(metadata);
		Id = "openov:" + Path.GetRelativePath(root, metadata).Replace('\\', '/');
		Name = Path.GetFileName(Location).Replace('_', ' ');
		Config = ((BuilderSkeleton<DeserializerBuilder>)new DeserializerBuilder()).WithNamingConvention(CamelCaseNamingConvention.Instance).Build().Deserialize<VoiceConfig>(File.ReadAllText(metadata));
		if (Config == null)
		{
			throw new InvalidDataException("omnivocal.yaml is empty.");
		}
		Config.Validate();
		string[] array = new string[3] { Config.Timbre, Config.Pitch, Config.Timing };
		foreach (string text in array)
		{
			string fullPath = Path.GetFullPath(text, Location);
			string relativePath = Path.GetRelativePath(Location, fullPath);
			if (Path.IsPathRooted(text) || relativePath == ".." || relativePath.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
			{
				throw new InvalidDataException("OpenOV model path is outside the voicebank: " + text);
			}
			if (!File.Exists(fullPath))
			{
				throw new FileNotFoundException("OpenOV model is missing.", fullPath);
			}
		}
		found = (loaded = true);
	}

	internal Voice GetModel()
	{
		//IL_0028: Unknown result type (might be due to invalid IL or missing references)
		//IL_002d: Unknown result type (might be due to invalid IL or missing references)
		//IL_002f: Expected Obj, but got Unknown
		//IL_0034: Expected Obj, but got Unknown
		lock (modelLock)
		{
			Voice obj = model;
			if (obj == null)
			{
				Voice val = new Voice(Location, Config);
				Voice val2 = val;
				model = val;
				obj = val2;
			}
			return obj;
		}
	}

	public override void FreeMemory()
	{
		lock (modelLock)
		{
			model = null;
		}
	}

	public override bool TryGetOto(string phoneme, out UOto oto)
	{
		oto = UOto.OfDummy(phoneme);
		return true;
	}

	public static IEnumerable<USinger> FindAll()
	{
		IEnumerable<string> enumerable = new string[2]
		{
			VoicesPath,
			Path.Combine(SingletonBase<PathManager>.Inst.SingersPath, "OpenOV")
		}.Where(Directory.Exists).Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase);
		foreach (string root in enumerable)
		{
			EnumerationOptions enumerationOptions = new EnumerationOptions
			{
				RecurseSubdirectories = true,
				IgnoreInaccessible = true
			};
			foreach (string item in Directory.EnumerateFiles(root, "omnivocal.yaml", enumerationOptions))
			{
				OpenOvSinger openOvSinger = null;
				try
				{
					openOvSinger = new OpenOvSinger(root, item);
				}
				catch (Exception ex)
				{
					Log.Warning<string>(ex, "Unable to read OpenOV voice {Path}", item);
				}
				if (openOvSinger != null)
				{
					yield return openOvSinger;
				}
			}
		}
	}
}
