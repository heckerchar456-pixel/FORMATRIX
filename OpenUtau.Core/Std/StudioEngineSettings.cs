using System;
using System.IO;
using System.Text.Json;
using OpenUtau.Core.Ustx;
using OpenUtau.Core.Util;
using Serilog;

namespace OpenUtau.Core;

public sealed class StudioEngineSettings
{
	public string V6Directory { get; set; } = "";

	public string V7Directory { get; set; } = "";

	public VocaloidEngineChoice VocaloidClassicEngine { get; set; }

	public string OpenOvVoices { get; set; } = "";

	public string OpenSvVoices { get; set; } = "";

	public string OpenSvModels { get; set; } = "";

	public string OpenSvLibrary { get; set; } = "";

	public static string FilePath => Path.Combine(SingletonBase<PathManager>.Inst.DataPath, "studio-engines.json");

	public static StudioEngineSettings Current { get; private set; } = Load();

	public static string V6Path
	{
		get
		{
			if (!string.IsNullOrWhiteSpace(Current.V6Directory))
			{
				return Current.V6Directory;
			}
			return Path.Combine(SingletonBase<PathManager>.Inst.RootPath, "V6");
		}
	}

	public static string V7Path
	{
		get
		{
			if (!string.IsNullOrWhiteSpace(Current.V7Directory))
			{
				return Current.V7Directory;
			}
			return "C:\\Program Files\\VOCALOID7\\Editor";
		}
	}

	private static StudioEngineSettings Load()
	{
		try
		{
			return JsonSerializer.Deserialize<StudioEngineSettings>(File.ReadAllText(FilePath)) ?? new StudioEngineSettings();
		}
		catch (FileNotFoundException)
		{
			return new StudioEngineSettings();
		}
		catch (DirectoryNotFoundException)
		{
			return new StudioEngineSettings();
		}
		catch (Exception ex3) when ((ex3 is IOException || ex3 is UnauthorizedAccessException || ex3 is JsonException) ? true : false)
		{
			Log.Warning<string>(ex3, "Could not load Studio engine settings from {Path}", FilePath);
			return new StudioEngineSettings();
		}
	}

	public static void Save(StudioEngineSettings settings)
	{
		Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
		string text = FilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
		try
		{
			File.WriteAllText(text, JsonSerializer.Serialize(settings, new JsonSerializerOptions
			{
				WriteIndented = true
			}));
			File.Move(text, FilePath, overwrite: true);
			Current = settings;
		}
		finally
		{
			if (File.Exists(text))
			{
				try
				{
					File.Delete(text);
				}
				catch (IOException)
				{
				}
				catch (UnauthorizedAccessException)
				{
				}
			}
		}
	}
}
