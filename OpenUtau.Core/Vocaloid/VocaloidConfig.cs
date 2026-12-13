using System;
using System.IO;
using OpenUtau.Core.Util;
using Serilog;

namespace OpenUtau.Core.Vocaloid;

[Serializable]
public class VocaloidConfig
{
	public static VocaloidConfig Inst { get; set; } = new VocaloidConfig();

	public VocaloidEngineMode Mode { get; set; }

	public string BridgePath { get; set; } = string.Empty;

	public string Vocaloid2EnginePath { get; set; } = string.Empty;

	public string Vocaloid3EnginePath { get; set; } = string.Empty;

	public string Vocaloid4EnginePath { get; set; } = string.Empty;

	public string Vocaloid5Vst3Path { get; set; } = string.Empty;

	public string WinePath { get; set; } = "wine";

	public string WinePrefix { get; set; } = string.Empty;

	public static string ConfigFilePath => Path.Combine(SingletonBase<PathManager>.Inst.DataPath, "vocaloid_config.json");

	public static void Load()
	{
		try
		{
			if (File.Exists(ConfigFilePath))
			{
				Inst = Json.Deserialize<VocaloidConfig>(File.ReadAllText(ConfigFilePath));
				return;
			}
			Inst = new VocaloidConfig();
			Save();
		}
		catch (Exception ex)
		{
			Log.Error(ex, "Failed to load vocaloid_config.json");
			Inst = new VocaloidConfig();
		}
	}

	public static void Save()
	{
		try
		{
			string contents = Json.Serialize(Inst);
			File.WriteAllText(ConfigFilePath, contents);
		}
		catch (Exception ex)
		{
			Log.Error(ex, "Failed to save vocaloid_config.json");
		}
	}
}
