using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using OpenUtau.Core.V6.Synthesis;

namespace OpenUtau.Core.V6;

public sealed class VtmgModel
{
	private const string WeightSection = "6957915c8dfb4d554a8df92ee40e523d";

	private const string ConsonantSection = "16560fbd272d1f5059d620dc7e15a5aa";

	private static readonly byte[] NamingSuffix = Convert.FromHexString("692333652e635a5425356b396a32642c325a72532f2b2f32");

	private static readonly (string Name, int[] Shape)[] Parameters = BuildParameters();

	private readonly Dictionary<string, float[]> weights = new Dictionary<string, float[]>();

	public int Conditions { get; }

	public IReadOnlyDictionary<string, float> ConsonantWeights { get; }

	public VtmgModel(byte[] container)
	{
		using JsonDocument jsonDocument = JsonDocument.Parse(V6ModelFile.DecodeSpan(V6ModelFile.Span(container)));
		JsonElement property = jsonDocument.RootElement.GetProperty("6957915c8dfb4d554a8df92ee40e523d");
		ConsonantWeights = jsonDocument.RootElement.GetProperty("16560fbd272d1f5059d620dc7e15a5aa").EnumerateObject().ToDictionary((JsonProperty p) => p.Name, (JsonProperty p) => p.Value.GetSingle());
		(string, int[])[] parameters = Parameters;
		for (int num = 0; num < parameters.Length; num++)
		{
			(string, int[]) tuple = parameters[num];
			string item = tuple.Item1;
			int[] item2 = tuple.Item2;
			string propertyName = NameKey(item);
			if (!property.TryGetProperty(propertyName, out var value) || value.ValueKind != JsonValueKind.String || !value.GetString().StartsWith("*F32", StringComparison.Ordinal))
			{
				throw new InvalidDataException("VTMG parameter " + item + " is missing.");
			}
			byte[] array = Convert.FromBase64String(value.GetString().Substring(4));
			int num2 = 1;
			int[] array2 = item2;
			foreach (int num4 in array2)
			{
				num2 *= num4;
			}
			if (item == "cond1.weight")
			{
				Conditions = array.Length / 4 / 64;
			}
			if (item.StartsWith("cond") && item.EndsWith(".weight"))
			{
				num2 = 64 * Conditions;
			}
			if (array.Length != num2 * 4)
			{
				throw new InvalidDataException("VTMG parameter " + item + " has an unexpected size.");
			}
			float[] array3 = new float[num2];
			Buffer.BlockCopy(array, 0, array3, 0, array.Length);
			weights[item] = array3;
		}
	}

	public static VtmgModel Load(string path)
	{
		return new VtmgModel(File.ReadAllBytes(path));
	}

	private static (string, int[])[] BuildParameters()
	{
		List<(string, int[])> list = new List<(string, int[])>();
		list.Add(("pre1.weight", new int[2] { 32, 82 }));
		list.Add(("pre1.bias", new int[1] { 32 }));
		list.Add(("pre2.weight", new int[2] { 32, 32 }));
		list.Add(("pre2.bias", new int[1] { 32 }));
		List<(string, int[])> list2 = list;
		for (int i = 1; i <= 3; i++)
		{
			list2.Add(($"conv{i}.weight", new int[3] { 64, 32, 3 }));
			list2.Add(($"conv{i}.bias", new int[1] { 64 }));
			list2.Add(($"cond{i}.weight", new int[2] { 64, 0 }));
			list2.Add(($"cond{i}.bias", new int[1] { 64 }));
		}
		list2.Add(("linear.weight", new int[2] { 3, 32 }));
		list2.Add(("linear.bias", new int[1] { 3 }));
		return list2.ToArray();
	}

	private static string NameKey(string name)
	{
		using MD5 mD = MD5.Create();
		return Convert.ToHexString(mD.ComputeHash(Encoding.UTF8.GetBytes(name).Concat(NamingSuffix).ToArray())).ToLowerInvariant();
	}

	public float[] Forward(float[] features, int frames, int condition)
	{
		if (features.Length != frames * 82)
		{
			throw new InvalidDataException("VTMG features must be 82 wide per frame.");
		}
		if (frames < 7)
		{
			throw new InvalidDataException("VTMG requires at least seven frames.");
		}
		if (condition < 0 || condition >= Conditions)
		{
			throw new InvalidDataException($"VTMG condition must be in [0, {Conditions}).");
		}
		float[] array = weights["pre1.weight"];
		float[] array2 = weights["pre1.bias"];
		float[] array3 = weights["pre2.weight"];
		float[] array4 = weights["pre2.bias"];
		float[] array5 = new float[frames * 32];
		for (int i = 0; i < frames; i++)
		{
			for (int j = 0; j < 32; j++)
			{
				float num = array2[j];
				for (int k = 0; k < 82; k++)
				{
					num += features[i * 82 + k] * array[j * 82 + k];
				}
				array5[i * 32 + j] = MathF.Tanh(num);
			}
		}
		float[] array6 = new float[frames * 32];
		for (int l = 0; l < frames; l++)
		{
			for (int m = 0; m < 32; m++)
			{
				float num2 = array4[m];
				for (int n = 0; n < 32; n++)
				{
					num2 += array5[l * 32 + n] * array3[m * 32 + n];
				}
				array6[l * 32 + m] = MathF.Tanh(num2);
			}
		}
		array5 = array6;
		int num3 = frames;
		for (int num4 = 1; num4 <= 3; num4++)
		{
			float[] array7 = weights[$"conv{num4}.weight"];
			float[] array8 = weights[$"conv{num4}.bias"];
			float[] array9 = weights[$"cond{num4}.weight"];
			float[] array10 = weights[$"cond{num4}.bias"];
			int num5 = num3 - 2;
			float[] array11 = new float[num5 * 64];
			for (int num6 = 0; num6 < num5; num6++)
			{
				for (int num7 = 0; num7 < 64; num7++)
				{
					float num8 = array8[num7] + array9[num7 * Conditions + condition] + array10[num7];
					for (int num9 = 0; num9 < 32; num9++)
					{
						for (int num10 = 0; num10 < 3; num10++)
						{
							num8 += array5[(num6 + num10) * 32 + num9] * array7[(num7 * 32 + num9) * 3 + num10];
						}
					}
					array11[num6 * 64 + num7] = num8;
				}
			}
			float[] array12 = new float[num5 * 32];
			for (int num11 = 0; num11 < num5; num11++)
			{
				for (int num12 = 0; num12 < 32; num12++)
				{
					array12[num11 * 32 + num12] = Sigmoid(array11[num11 * 64 + num12]) * MathF.Tanh(array11[num11 * 64 + 32 + num12]);
				}
			}
			array5 = array12;
			num3 = num5;
		}
		float[] array13 = weights["linear.weight"];
		float[] array14 = weights["linear.bias"];
		float[] array15 = new float[num3 * 3];
		for (int num13 = 0; num13 < num3; num13++)
		{
			for (int num14 = 0; num14 < 3; num14++)
			{
				float num15 = array14[num14];
				for (int num16 = 0; num16 < 32; num16++)
				{
					num15 += array5[num13 * 32 + num16] * array13[num14 * 32 + num16];
				}
				array15[num13 * 3 + num14] = num15;
			}
		}
		return array15;
	}

	private static float Sigmoid(float value)
	{
		return 1f / (1f + MathF.Exp(0f - value));
	}
}
