using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Serilog;

namespace OpenUtau.Core.Vocaloid;

public static class DdbExtractor
{
	public static List<DdbSampleEntry> ParseDdi(string ddiPath)
	{
		List<DdbSampleEntry> list = new List<DdbSampleEntry>();
		if (!File.Exists(ddiPath))
		{
			return list;
		}
		try
		{
			using FileStream fileStream = new FileStream(ddiPath, FileMode.Open, FileAccess.Read, FileShare.Read);
			using BinaryReader binaryReader = new BinaryReader(fileStream, Encoding.UTF8);
			long length = fileStream.Length;
			if (length < 16)
			{
				return list;
			}
			byte[] bytes = binaryReader.ReadBytes(4);
			Encoding.ASCII.GetString(bytes);
			int sampleRate = 44100;
			int channels = 1;
			int bitsPerSample = 16;
			fileStream.Seek(0L, SeekOrigin.Begin);
			byte[] array = binaryReader.ReadBytes((int)length);
			int num = 16;
			int num2 = 0;
			while (num + 32 <= array.Length)
			{
				int num3 = array[num];
				if (num3 > 0 && num3 < 32 && num + 1 + num3 + 20 <= array.Length)
				{
					string text = Encoding.ASCII.GetString(array, num + 1, num3).Trim(new char[2] { '\0', ' ' });
					if (IsValidPhonemeString(text))
					{
						int num4 = num + 1 + num3;
						long offset = BitConverter.ToUInt32(array, num4);
						long num5 = BitConverter.ToUInt32(array, num4 + 4);
						if (num5 > 0 && num5 < 50000000)
						{
							list.Add(new DdbSampleEntry
							{
								Phoneme = text,
								Offset = offset,
								Length = num5,
								SampleRate = sampleRate,
								Channels = channels,
								BitsPerSample = bitsPerSample,
								Preutterance = 35.0,
								Overlap = 15.0,
								Consonant = 60.0,
								Cutoff = 0.0
							});
							num = num4 + 12;
							num2++;
							continue;
						}
					}
				}
				num += 4;
			}
		}
		catch (Exception ex)
		{
			Log.Error(ex, "Error parsing DDI file " + ddiPath);
		}
		return list;
	}

	public static bool ExtractVoicebank(string ddbPath, string ddiPath, string outputDirectory, string voicebankName, Action<int, string>? progress = null)
	{
		try
		{
			if (!File.Exists(ddbPath))
			{
				Log.Error("DDB file not found: " + ddbPath);
				return false;
			}
			Directory.CreateDirectory(outputDirectory);
			List<DdbSampleEntry> list = ParseDdi(ddiPath);
			using FileStream fileStream = new FileStream(ddbPath, FileMode.Open, FileAccess.Read, FileShare.Read);
			StringBuilder stringBuilder = new StringBuilder();
			int count = list.Count;
			int num = 0;
			StringBuilder stringBuilder2;
			StringBuilder.AppendInterpolatedStringHandler handler;
			foreach (DdbSampleEntry item in list)
			{
				num++;
				progress?.Invoke((int)((double)num * 100.0 / (double)Math.Max(1, count)), "Extracting " + item.Phoneme + "...");
				if (item.Offset + item.Length <= fileStream.Length)
				{
					fileStream.Seek(item.Offset, SeekOrigin.Begin);
					byte[] array = new byte[item.Length];
					if (fileStream.Read(array, 0, (int)item.Length) > 0)
					{
						string value = SanitizeFilename(item.Phoneme);
						string text = $"{value}_{num:D4}.wav";
						WriteWavFile(Path.Combine(outputDirectory, text), array, item.SampleRate, item.Channels, item.BitsPerSample);
						stringBuilder2 = stringBuilder;
						StringBuilder stringBuilder3 = stringBuilder2;
						handler = new StringBuilder.AppendInterpolatedStringHandler(8, 6, stringBuilder2);
						handler.AppendFormatted(text);
						handler.AppendLiteral("=");
						handler.AppendFormatted(item.Phoneme);
						handler.AppendLiteral(",0,");
						handler.AppendFormatted(item.Consonant, "F1");
						handler.AppendLiteral(",-");
						handler.AppendFormatted(item.Cutoff, "F1");
						handler.AppendLiteral(",");
						handler.AppendFormatted(item.Preutterance, "F1");
						handler.AppendLiteral(",");
						handler.AppendFormatted(item.Overlap, "F1");
						stringBuilder3.AppendLine(ref handler);
					}
				}
			}
			File.WriteAllText(Path.Combine(outputDirectory, "oto.ini"), stringBuilder.ToString(), Encoding.GetEncoding("Shift_JIS"));
			StringBuilder stringBuilder4 = new StringBuilder();
			stringBuilder2 = stringBuilder4;
			StringBuilder stringBuilder5 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(5, 1, stringBuilder2);
			handler.AppendLiteral("name=");
			handler.AppendFormatted(voicebankName);
			stringBuilder5.AppendLine(ref handler);
			stringBuilder4.AppendLine("author=Yamaha / Crypton (Converted for OpenUtau)");
			stringBuilder4.AppendLine("image=icon.png");
			File.WriteAllText(Path.Combine(outputDirectory, "character.txt"), stringBuilder4.ToString(), Encoding.GetEncoding("Shift_JIS"));
			StringBuilder stringBuilder6 = new StringBuilder();
			stringBuilder2 = stringBuilder6;
			StringBuilder stringBuilder7 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(8, 1, stringBuilder2);
			handler.AppendLiteral("name: \"");
			handler.AppendFormatted(voicebankName);
			handler.AppendLiteral("\"");
			stringBuilder7.AppendLine(ref handler);
			stringBuilder6.AppendLine("singer_type: utau");
			stringBuilder6.AppendLine("default_phonemizer: OpenUtau.Plugin.Builtin.JapaneseVCVPhonemizer");
			File.WriteAllText(Path.Combine(outputDirectory, "character.yaml"), stringBuilder6.ToString(), Encoding.UTF8);
			progress?.Invoke(100, "Extraction complete!");
			return true;
		}
		catch (Exception ex)
		{
			Log.Error(ex, "Failed extracting voicebank " + voicebankName);
			return false;
		}
	}

	private static void WriteWavFile(string path, byte[] rawPcm, int sampleRate, int channels, int bitsPerSample)
	{
		using FileStream output = new FileStream(path, FileMode.Create, FileAccess.Write);
		using BinaryWriter binaryWriter = new BinaryWriter(output);
		int value = sampleRate * channels * (bitsPerSample / 8);
		short value2 = (short)(channels * (bitsPerSample / 8));
		binaryWriter.Write(Encoding.ASCII.GetBytes("RIFF"));
		binaryWriter.Write(36 + rawPcm.Length);
		binaryWriter.Write(Encoding.ASCII.GetBytes("WAVE"));
		binaryWriter.Write(Encoding.ASCII.GetBytes("fmt "));
		binaryWriter.Write(16);
		binaryWriter.Write((short)1);
		binaryWriter.Write((short)channels);
		binaryWriter.Write(sampleRate);
		binaryWriter.Write(value);
		binaryWriter.Write(value2);
		binaryWriter.Write((short)bitsPerSample);
		binaryWriter.Write(Encoding.ASCII.GetBytes("data"));
		binaryWriter.Write(rawPcm.Length);
		binaryWriter.Write(rawPcm);
	}

	private static bool IsValidPhonemeString(string str)
	{
		if (string.IsNullOrWhiteSpace(str))
		{
			return false;
		}
		foreach (char c in str)
		{
			if (c < ' ' || c > '~')
			{
				return false;
			}
		}
		return true;
	}

	private static string SanitizeFilename(string name)
	{
		StringBuilder stringBuilder = new StringBuilder();
		foreach (char c in name)
		{
			if (char.IsLetterOrDigit(c) || c == '_' || c == '-')
			{
				stringBuilder.Append(c);
			}
			else
			{
				stringBuilder.Append('_');
			}
		}
		if (stringBuilder.Length <= 0)
		{
			return "sample";
		}
		return stringBuilder.ToString();
	}
}
