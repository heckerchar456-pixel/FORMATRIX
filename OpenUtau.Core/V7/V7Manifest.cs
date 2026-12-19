using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace OpenUtau.Core.V7;

public sealed class V7Manifest
{
	public string BankName { get; set; } = "";

	public string Version { get; set; } = "";

	public string DefaultStyleId { get; set; } = "";

	public List<V7VoiceType> VoiceTypes { get; set; } = new List<V7VoiceType>();

	public static V7Manifest? Load(string directory)
	{
		if (!Directory.Exists(directory))
		{
			return null;
		}
		foreach (string item in Directory.EnumerateFiles(directory, "*.vmanifest"))
		{
			try
			{
				V7Manifest v7Manifest = Parse(File.ReadAllText(item));
				if (v7Manifest != null && !string.IsNullOrEmpty(v7Manifest.BankName))
				{
					return v7Manifest;
				}
			}
			catch
			{
			}
		}
		return null;
	}

	public static V7Manifest? Parse(string text)
	{
		V7Manifest v7Manifest = new V7Manifest();
		V7VoiceType v7VoiceType = null;
		bool flag = false;
		using StringReader stringReader = new StringReader(text);
		string text2;
		while ((text2 = stringReader.ReadLine()) != null)
		{
			text2 = text2.Trim();
			switch (text2)
			{
			case "[[VoiceType]]":
				v7VoiceType = new V7VoiceType();
				v7Manifest.VoiceTypes.Add(v7VoiceType);
				continue;
			case "[[/VoiceType]]":
				v7VoiceType = null;
				continue;
			default:
			{
				int num = text2.IndexOf('=');
				if (num < 0 || text2.StartsWith('['))
				{
					continue;
				}
				string text3 = text2.Substring(0, num).Trim();
				string text4 = text2.Substring(num + 1).Trim();
				if (text4.StartsWith('"') && text4.EndsWith('"') && text4.Length >= 2)
				{
					text4 = text4.Substring(1, text4.Length - 2);
				}
				if (text3.Equals("Format", StringComparison.OrdinalIgnoreCase))
				{
					flag = text4.Equals("vocaloid/7/voice-bank-manifest.v1", StringComparison.OrdinalIgnoreCase);
				}
				else if (text3.Equals("BankName", StringComparison.OrdinalIgnoreCase))
				{
					v7Manifest.BankName = text4;
				}
				else if (text3.Equals("Version", StringComparison.OrdinalIgnoreCase))
				{
					v7Manifest.Version = text4;
				}
				else if (text3.Equals("DefaultStyleID", StringComparison.OrdinalIgnoreCase))
				{
					v7Manifest.DefaultStyleId = text4;
				}
				else if (v7VoiceType != null)
				{
					int result;
					int result2;
					float result3;
					int result4;
					int result5;
					int result6;
					float result7;
					if (text3.Equals("VoiceTypeName", StringComparison.OrdinalIgnoreCase))
					{
						v7VoiceType.Name = text4;
					}
					else if (text3.Equals("NModelName", StringComparison.OrdinalIgnoreCase))
					{
						v7VoiceType.TimbreModel = text4;
					}
					else if (text3.Equals("PModelName", StringComparison.OrdinalIgnoreCase))
					{
						v7VoiceType.PitchModel = text4;
					}
					else if (text3.Equals("TModelName", StringComparison.OrdinalIgnoreCase))
					{
						v7VoiceType.TimingModel = text4;
					}
					else if (text3.Equals("NIdx", StringComparison.OrdinalIgnoreCase) && int.TryParse(text4, out result))
					{
						v7VoiceType.TimbreRow = result;
					}
					else if (text3.Equals("PIdx", StringComparison.OrdinalIgnoreCase) && int.TryParse(text4, out result2))
					{
						v7VoiceType.PitchRow = result2;
					}
					else if (text3.Equals("ParamDyn", StringComparison.OrdinalIgnoreCase) && float.TryParse(text4, NumberStyles.Float, CultureInfo.InvariantCulture, out result3))
					{
						v7VoiceType.ParamDyn = result3;
					}
					else if (text3.Equals("ParamExp", StringComparison.OrdinalIgnoreCase) && int.TryParse(text4, out result4))
					{
						v7VoiceType.ParamExp = result4;
					}
					else if (text3.Equals("ParamAir", StringComparison.OrdinalIgnoreCase) && int.TryParse(text4, out result5))
					{
						v7VoiceType.ParamAir = result5;
					}
					else if (text3.Equals("ParamChar", StringComparison.OrdinalIgnoreCase) && int.TryParse(text4, out result6))
					{
						v7VoiceType.ParamChar = result6;
					}
					else if (text3.Equals("VibratoGain", StringComparison.OrdinalIgnoreCase) && float.TryParse(text4, NumberStyles.Float, CultureInfo.InvariantCulture, out result7))
					{
						v7VoiceType.VibratoGain = result7;
					}
				}
				continue;
			}
			case "[[/VoiceBank]]":
				break;
			}
			break;
		}
		if (!flag && string.IsNullOrEmpty(v7Manifest.BankName))
		{
			return null;
		}
		return v7Manifest;
	}
}
