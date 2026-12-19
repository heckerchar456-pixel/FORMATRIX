using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace OpenUtau.Core.V6.Synthesis;

public sealed class V6ModelFile
{
	public JsonElement Root { get; }

	public V6ModelFile(byte[] container)
	{
		Root = JsonDocument.Parse(DecodeSpan(Span(container))).RootElement;
	}

	public static byte[] Span(byte[] container)
	{
		return container[..(BitConverter.ToInt32(container, 4) + 8)];
	}

	public static V6ModelFile Load(string path)
	{
		return new V6ModelFile(File.ReadAllBytes(path));
	}

	public static byte[] DecodeSpan(byte[] data)
	{
		if (data.Length < 16)
		{
			throw new InvalidDataException("V6 model span is shorter than the 16-byte header.");
		}
		uint num = BitConverter.ToUInt32(data, 12);
		uint num2 = 88675123u;
		uint num3 = 362436069u;
		uint num4 = 521288629u;
		Span<byte> span = data.AsSpan(16);
		byte[] array = new byte[span.Length];
		int num5 = span.Length / 4;
		for (int i = 0; i < num5; i++)
		{
			uint num6 = num2;
			uint num7 = num3;
			uint num8 = num4;
			uint num9 = (num << 11) ^ num;
			num2 = num6 ^ num9 ^ (((num6 >> 11) ^ num9) >> 8);
			BitConverter.TryWriteBytes(value: BitConverter.ToUInt32(span.Slice(i * 4)) ^ num2, destination: array.AsSpan(i * 4));
			num = num7;
			num3 = num8;
			num4 = num6;
		}
		int num10 = span.Length - num5 * 4;
		if (num10 > 0)
		{
			uint num11 = 0u;
			for (int j = 0; j < num10; j++)
			{
				num11 |= (uint)(span[num5 * 4 + j] << 8 * j);
			}
			uint num12 = (num << 11) ^ num;
			uint num13 = (((num2 >> 11) ^ num12) >> 8) ^ num12 ^ num2 ^ num11;
			for (int k = 0; k < num10; k++)
			{
				array[num5 * 4 + k] = (byte)(num13 >> 8 * k);
			}
		}
		return array;
	}

	public static float[] Floats(JsonElement value)
	{
		string text = value.GetString() ?? throw new InvalidDataException("Expected a tensor string.");
		byte[] array = Convert.FromBase64String(text.Substring(4));
		string text2 = text.Substring(0, 4);
		if (!(text2 == "*F32"))
		{
			if (text2 == "*F16")
			{
				float[] array2 = new float[array.Length / 2];
				for (int i = 0; i < array2.Length; i++)
				{
					array2[i] = (float)BitConverter.ToHalf(array, i * 2);
				}
				return array2;
			}
			throw new InvalidDataException("Unsupported tensor type " + text.Substring(0, 4) + ".");
		}
		float[] array3 = new float[array.Length / 4];
		Buffer.BlockCopy(array, 0, array3, 0, array.Length);
		return array3;
	}

	public static int[] Ints(JsonElement value)
	{
		string? text = value.GetString() ?? throw new InvalidDataException("Expected a tensor string.");
		if (!text.StartsWith("*S32", StringComparison.Ordinal))
		{
			throw new InvalidDataException("Expected an S32 tensor.");
		}
		byte[] array = Convert.FromBase64String(text.Substring(4));
		int[] array2 = new int[array.Length / 4];
		Buffer.BlockCopy(array, 0, array2, 0, array.Length);
		return array2;
	}

	public static Dictionary<string, int> PhonemeTable(JsonElement value)
	{
		return value.EnumerateObject().ToDictionary((JsonProperty p) => p.Name, (JsonProperty p) => p.Value.GetInt32());
	}
}
