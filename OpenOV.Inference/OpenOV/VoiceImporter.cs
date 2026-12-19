using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace OpenOV;

public static class VoiceImporter
{
	public static IReadOnlyList<string> Import(string voicebanks, string destination, string? voiceName = null)
	{
		//IL_005b: Unknown result type (might be due to invalid IL or missing references)
		//IL_006a: Expected Obj, but got Unknown
		voicebanks = Path.GetFullPath(voicebanks);
		destination = Path.GetFullPath(destination);
		if (!Directory.Exists(Path.Combine(voicebanks, "definition")) || !Directory.Exists(Path.Combine(voicebanks, "model")))
		{
			throw new DirectoryNotFoundException("Expected an Omnivocal 0.1 voicebanks folder with definition/ and model/.");
		}
		ISerializer val = ((BuilderSkeleton<SerializerBuilder>)new SerializerBuilder()).WithNamingConvention(CamelCaseNamingConvention.Instance).Build();
		List<string> list = new List<string>();
		foreach (string item in Directory.EnumerateFiles(Path.Combine(voicebanks, "definition"), "*.vdef").Order())
		{
			using JsonDocument jsonDocument = ReadDefinition(item);
			JsonElement root = jsonDocument.RootElement;
			string text = root.GetProperty("name").GetString() ?? throw new InvalidDataException("Voice has no name.");
			if (voiceName != null && !text.Equals(voiceName, StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}
			string text2 = Model("timbre_model");
			string sourceFileName = Model("pitch_model");
			string sourceFileName2 = Model("timing_model");
			JsonElement value = root.GetProperty("singer_styles");
			List<VoiceStyle> styles = (from s in value.EnumerateArray()
				select new VoiceStyle
				{
					Name = s.GetProperty("name").GetString(),
					Timbre = s.GetProperty("timbre_group").GetInt32(),
					Pitch = s.GetProperty("pitch_group").GetInt32(),
					Timing = s.GetProperty("timing_group").GetInt32()
				}).ToList();
			if (root.TryGetProperty("extensions", out var value2) && value2.TryGetProperty("omnivocal_chorus_config", out var value3) && value3.TryGetProperty("singers", out value))
			{
				styles = (from p in ModelFile.Load(text2).Root.GetProperty("6dbe9f75292d82b3cc6c57bd65089b20").GetProperty("1a314735bf3ab7b6a72db7427319eb09").EnumerateObject()
					orderby p.Value.GetInt32()
					select new VoiceStyle
					{
						Name = p.Name,
						Timbre = p.Value.GetInt32(),
						Pitch = p.Value.GetInt32(),
						Timing = 1
					}).ToList();
			}
			VoiceConfig voiceConfig = new VoiceConfig
			{
				Timbre = "models/timbre.vtbr",
				Pitch = "models/style.vpit",
				Timing = "models/timing.vtmg",
				Styles = styles
			};
			voiceConfig.Validate();
			string text3 = new string(text.Select((char c) =>
			{
				bool flag = char.IsLetterOrDigit(c);
				if (!flag)
				{
					bool flag2 = ((c == '-' || c == '_') ? true : false);
					flag = flag2;
				}
				return (!flag) ? '_' : c;
			}).ToArray());
			if (text3.Length == 0)
			{
				throw new InvalidDataException("Voice has an empty package name.");
			}
			string text4 = Path.Combine(destination, "Omnivocal_" + text3);
			if (Directory.Exists(text4) || File.Exists(text4))
			{
				throw new IOException("Package already exists: " + text4);
			}
			Directory.CreateDirectory(destination);
			string text5 = Path.Combine(destination, ".openov-" + Guid.NewGuid().ToString("N"));
			try
			{
				Directory.CreateDirectory(Path.Combine(text5, "models"));
				File.Copy(text2, Path.Combine(text5, voiceConfig.Timbre));
				File.Copy(sourceFileName, Path.Combine(text5, voiceConfig.Pitch));
				File.Copy(sourceFileName2, Path.Combine(text5, voiceConfig.Timing));
				File.WriteAllText(Path.Combine(text5, "omnivocal.yaml"), val.Serialize((object)voiceConfig));
				Directory.Move(text5, text4);
				list.Add(text4);
			}
			finally
			{
				if (Directory.Exists(text5))
				{
					Directory.Delete(text5, recursive: true);
				}
			}
			string Model(string key)
			{
				string text6 = root.GetProperty(key).GetProperty("path").GetString();
				string fullPath = Path.GetFullPath(Path.Combine(voicebanks, "model"));
				string fullPath2 = Path.GetFullPath(Path.Combine(fullPath, text6));
				if (!fullPath2.StartsWith(fullPath + Path.DirectorySeparatorChar, StringComparison.Ordinal) || !File.Exists(fullPath2))
				{
					throw new InvalidDataException($"Missing or invalid {key} path '{text6}'.");
				}
				return fullPath2;
			}
		}
		if (list.Count == 0)
		{
			throw new InvalidDataException((voiceName == null) ? "No voice definitions found." : ("No voice named '" + voiceName + "'."));
		}
		return list;
	}

	private static JsonDocument ReadDefinition(string path)
	{
		byte[] array = File.ReadAllBytes(path);
		if (array.Length < 21 || !((ReadOnlySpan<byte>)array.AsSpan(0, 4)).SequenceEqual("VDEF"u8) || array[4] != 2)
		{
			throw new InvalidDataException("Unsupported VDEF header.");
		}
		long num = 17L + (long)BinaryPrimitives.ReadUInt32LittleEndian(array.AsSpan(13));
		if (num > array.Length - 4)
		{
			throw new InvalidDataException("Truncated VDEF name.");
		}
		long num2 = BinaryPrimitives.ReadUInt32LittleEndian(array.AsSpan((int)num));
		num += 4;
		if (num2 > array.Length - num)
		{
			throw new InvalidDataException("Truncated VDEF payload.");
		}
		byte[] array2 = new byte[checked((int)num2 + 16)];
		BinaryPrimitives.WriteUInt32LittleEndian(array2.AsSpan(12), 54321u);
		array.AsSpan((int)num, (int)num2).CopyTo(array2.AsSpan(16));
		return JsonDocument.Parse(ModelFile.DecodeSpan(array2));
	}
}
