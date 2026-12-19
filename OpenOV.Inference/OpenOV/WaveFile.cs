using System;
using System.IO;

namespace OpenOV;

public static class WaveFile
{
	public static void Write(string path, ReadOnlySpan<float> samples, int sampleRate)
	{
		if (sampleRate <= 0 || sampleRate > 536870911)
		{
			throw new ArgumentOutOfRangeException("sampleRate");
		}
		ReadOnlySpan<float> readOnlySpan = samples;
		for (int i = 0; i < readOnlySpan.Length; i++)
		{
			if (!float.IsFinite(readOnlySpan[i]))
			{
				throw new ArgumentException("Audio contains nonfinite samples.", "samples");
			}
		}
		int num;
		int value;
		string fullPath;
		string text;
		checked
		{
			num = samples.Length * 4;
			value = num + 48;
			fullPath = Path.GetFullPath(path);
			text = fullPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
		}
		try
		{
			using (BinaryWriter binaryWriter = new BinaryWriter(File.Create(text)))
			{
				binaryWriter.Write("RIFF"u8);
				binaryWriter.Write(value);
				binaryWriter.Write("WAVEfmt "u8);
				binaryWriter.Write(16);
				binaryWriter.Write((short)3);
				binaryWriter.Write((short)1);
				binaryWriter.Write(sampleRate);
				binaryWriter.Write(sampleRate * 4);
				binaryWriter.Write((short)4);
				binaryWriter.Write((short)32);
				binaryWriter.Write("fact"u8);
				binaryWriter.Write(4);
				binaryWriter.Write(samples.Length);
				binaryWriter.Write("data"u8);
				binaryWriter.Write(num);
				ReadOnlySpan<float> readOnlySpan2 = samples;
				for (int i = 0; i < readOnlySpan2.Length; i++)
				{
					float value2 = readOnlySpan2[i];
					binaryWriter.Write(value2);
				}
			}
			File.Move(text, fullPath, overwrite: true);
		}
		finally
		{
			if (File.Exists(text))
			{
				File.Delete(text);
			}
		}
	}
}
