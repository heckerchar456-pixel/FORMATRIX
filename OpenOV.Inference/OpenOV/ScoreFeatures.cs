using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace OpenOV;

internal static class ScoreFeatures
{
	public const float Period = 0.005f;

	private const string PhonemeKey = "edc2ce94290a3b18bc7f745276643253";

	private const string FrontendKey = "a4ba655a061e6151f80574e6088492a0";

	private const string MinDuration = "f962293ecd429e2bdcc6b736d5fbe03f";

	private const string MaxDuration = "52deffcc05ab8eef20105c2860706a51";

	private const string NextKey = "3abe629e45940435ab13470c11104d50";

	private const string PrevKey = "36cdeb254eea602bbf99240c5287b151";

	private const string ClassesKey = "d809560074085c5b6f43bf86bd3bebd4";

	public static readonly HashSet<string> Nuclei = new HashSet<string>
	{
		"ih", "eh", "ae", "aa", "ah", "uh", "ax", "iy", "uw", "ao",
		"er", "ey", "ay", "oy", "ow", "aw", "a", "i", "u", "e",
		"o", "wo", "N", "i_n", "uei", "iE_n", "yE_r", "@N", "u@N", "@U",
		"ia", "i`", "@`", "i\\", "i@U", "aI", "uaI", "y_n", "7", "iN",
		"iE_r", "ua_n", "iUN", "AN", "ei", "AU", "uAN", "a_n", "iAN", "y{_n",
		"u@_n", "@_n", "uo", "UN", "iAU", "ua", "ia+1", "iE_r+1", "yE_r+1", "ua+1",
		"uo+1", "iAU+1", "i@U+1", "uaI+1", "uei+1", "iAN+1", "iUN+1", "iE_n+1", "y{_n+1", "u@N+1",
		"u@_n+1", "ua_n+1", "uAN+1", "y|CH", "a|CH", "i|CH", "u|CH", "o|CH", "SIL", "Sil",
		"BR", "Br"
	};

	private static readonly string[][] ClassLists = new string[13][]
	{
		new string[3] { "sil", "Sil", "SIL" },
		new string[3] { "br", "Br", "BR" },
		new string[76]
		{
			"a", "i", "u", "e", "o", "wo", "ey", "aw", "ay", "ow",
			"oy", "aa", "uh", "iy", "ih", "ah", "uw", "eh", "ae", "er",
			"ao", "i_n", "uei", "iE_n", "yE_r", "@N", "u@N", "@U", "ia", "i`",
			"@`", "i\\", "i@U", "aI", "uaI", "y_n", "7", "iN", "iE_r", "ua_n",
			"iUN", "AN", "ei", "AU", "uAN", "a_n", "iAN", "y{_n", "u@_n", "@_n",
			"uo", "UN", "iAU", "ua", "ia+1", "iE_r+1", "yE_r+1", "ua+1", "uo+1", "iAU+1",
			"i@U+1", "uaI+1", "uei+1", "iAN+1", "iUN+1", "iE_n+1", "y{_n+1", "u@N+1", "u@_n+1", "ua_n+1",
			"uAN+1", "y|CH", "a|CH", "i|CH", "u|CH", "o|CH"
		},
		new string[6] { "n", "N", "m", "ny", "my", "ng" },
		new string[7] { "g", "d", "b", "gy", "dy", "by", "dh" },
		new string[4] { "z", "zh", "v", "z`" },
		new string[2] { "j", "jh" },
		new string[19]
		{
			"y", "w", "ia+0", "iE_r+0", "yE_r+0", "ua+0", "uo+0", "iAU+0", "i@U+0", "uaI+0",
			"uei+0", "iAN+0", "iUN+0", "iE_n+0", "y{_n+0", "u@N+0", "u@_n+0", "ua_n+0", "uAN+0"
		},
		new string[3] { "r", "ry", "l" },
		new string[8] { "k", "t", "p", "ky", "ty", "py", "p_h", "k_h" },
		new string[9] { "s", "sh", "h", "C", "f", "hy", "hh", "th", "s\\" },
		new string[8] { "ch", "ts", "ts\\", "ts`", "t_h", "ts_h", "ts`_h", "ts\\_h" },
		new string[1] { "cl" }
	};

	private static readonly HashSet<string> StaticNames = new HashSet<string>
	{
		"4", "7", "@N", "@U", "@_n", "@`", "AN", "AU", "UN", "aI",
		"a_n", "a|CH", "ei", "i@U", "i@U+0", "i@U+1", "iAN", "iAN+0", "iAN+1", "iAU",
		"iAU+0", "iAU+1", "iE_n", "iE_n+0", "iE_n+1", "iE_r", "iE_r+0", "iE_r+1", "iN", "iUN",
		"iUN+0", "iUN+1", "i\\", "i_n", "i`", "ia", "ia+0", "ia+1", "i|CH", "k_h",
		"o|CH", "p_h", "s\\", "s`", "t_h", "ts\\", "ts\\_h", "ts_h", "ts`", "ts`_h",
		"u@N", "u@N+0", "u@N+1", "u@_n", "u@_n+0", "u@_n+1", "uAN", "uAN+0", "uAN+1", "ua",
		"ua+0", "ua+1", "uaI", "uaI+0", "uaI+1", "ua_n", "ua_n+0", "ua_n+1", "uei", "uei+0",
		"uei+1", "uo", "uo+0", "uo+1", "u|CH", "x", "yE_r", "yE_r+0", "yE_r+1", "y_n",
		"y{_n", "y{_n+0", "y{_n+1", "y|CH", "z`"
	};

	private static readonly Dictionary<string, string> Replacements = new Dictionary<string, string>
	{
		{ "i_n", "ih" },
		{ "uei", "ey" },
		{ "iE_n", "eh" },
		{ "yE_r", "eh" },
		{ "@N", "aa" },
		{ "u@N", "aa" },
		{ "@U", "aa" },
		{ "ia", "ih" },
		{ "i`", "iy" },
		{ "@`", "ae" },
		{ "i\\", "iy" },
		{ "i@U", "aa" },
		{ "aI", "ay" },
		{ "uaI", "ay" },
		{ "y_n", "iy" },
		{ "7", "uw" },
		{ "iN", "ih" },
		{ "iE_r", "eh" },
		{ "ua_n", "aa" },
		{ "iUN", "uw" },
		{ "AN", "aa" },
		{ "ei", "ey" },
		{ "AU", "aw" },
		{ "uAN", "aa" },
		{ "a_n", "aa" },
		{ "iAN", "aa" },
		{ "y{_n", "ii" },
		{ "u@_n", "ae" },
		{ "@_n", "ae" },
		{ "uo", "wo" },
		{ "UN", "M" },
		{ "iAU", "aa" },
		{ "ua", "aa" },
		{ "p_h", "p" },
		{ "ts\\", "ts" },
		{ "s\\", "sh" },
		{ "ts`", "ts" },
		{ "k_h", "k" },
		{ "z`", "z" },
		{ "t_h", "th" },
		{ "ts_h", "ts" },
		{ "x", "h" },
		{ "s`", "sh" },
		{ "ia+0", "y" },
		{ "ua+0", "w" },
		{ "uo+0", "w" },
		{ "ia+1", "ah" },
		{ "ua+1", "ah" },
		{ "uo+1", "aa" },
		{ "y|CH", "i" },
		{ "a|CH", "a" },
		{ "i|CH", "i" },
		{ "u|CH", "u" },
		{ "o|CH", "o" }
	};

	public const int RecordWidth = 11;

	public static int PhonemeClass(string name)
	{
		for (int i = 0; i < ClassLists.Length; i++)
		{
			if (Array.IndexOf(ClassLists[i], name) >= 0)
			{
				return i;
			}
		}
		return 13;
	}

	public static Dictionary<string, int> Table(JsonElement model)
	{
		return ModelFile.PhonemeTable(model.GetProperty("edc2ce94290a3b18bc7f745276643253"));
	}

	public static int PhonemeId(Dictionary<string, int> table, string name)
	{
		string text;
		if (StaticNames.Contains(name))
		{
			text = (table.ContainsKey(name) ? name : Replacements.GetValueOrDefault(name, name));
		}
		else
		{
			text = new string(name.Where((char c) => c < '\u0080' && char.IsLetter(c)).ToArray());
		}
		if ((text == "SIL" || text == "Sil") ? true : false)
		{
			return 0;
		}
		if ((text == "BR" || text == "Br") ? true : false)
		{
			return 1;
		}
		return table.GetValueOrDefault(text, 0);
	}

	public static List<TimedPhoneme> MergeDashes(IReadOnlyList<TimedPhoneme> phonemes)
	{
		List<TimedPhoneme> list = new List<TimedPhoneme>();
		foreach (TimedPhoneme phoneme in phonemes)
		{
			if (phoneme.Name == "-" && list.Count > 0)
			{
				list[list.Count - 1] = list[list.Count - 1] with
				{
					End = phoneme.End
				};
			}
			else
			{
				list.Add(phoneme);
			}
		}
		return list;
	}

	public static List<TimedPhoneme> BreathToSilence(IReadOnlyList<TimedPhoneme> phonemes)
	{
		List<TimedPhoneme> list = new List<TimedPhoneme>();
		foreach (TimedPhoneme phoneme in phonemes)
		{
			if (phoneme.Name != "br")
			{
				list.Add(phoneme);
				continue;
			}
			if (list.Count > 0)
			{
				if (list[list.Count - 1].Name == "sil")
				{
					list[list.Count - 1] = list[list.Count - 1] with
					{
						End = phoneme.End
					};
					continue;
				}
			}
			list.Add(phoneme with
			{
				Name = "sil"
			});
		}
		return list;
	}

	public static float[] FrameRecords(Dictionary<string, int> table, IReadOnlyList<TimedPhoneme> phonemes, bool notes)
	{
		int count = phonemes.Count;
		float[][] array = new float[count][];
		int num = 0;
		int num2 = PhonemeId(table, phonemes[0].Name);
		for (int i = 0; i < count; i++)
		{
			TimedPhoneme timedPhoneme = phonemes[i];
			bool flag = timedPhoneme.Name == "-";
			if (!flag)
			{
				num2 = PhonemeId(table, timedPhoneme.Name);
			}
			bool flag2 = notes && timedPhoneme.NoteStart;
			bool flag3 = notes && timedPhoneme.Nucleus;
			if (flag3)
			{
				num = 1;
			}
			else if (flag2)
			{
				num = 0;
			}
			else if ((uint)(num - 1) <= 1u)
			{
				num = 2;
			}
			float num3 = (float)(timedPhoneme.Start - (double)((float)(int)(timedPhoneme.Start / 0.004999999888241291) * 0.005f));
			array[i] = new float[11]
			{
				num2,
				flag2 ? 1 : 0,
				flag3 ? 1 : 0,
				Nuclei.Contains(timedPhoneme.Name) ? 1 : 0,
				flag ? 1 : 0,
				(float)timedPhoneme.Duration,
				num3,
				notes ? timedPhoneme.Pitch : 0f,
				num,
				0f,
				0f
			};
		}
		int num4 = (int)Math.Ceiling(phonemes[phonemes.Count - 1].End / 0.004999999888241291);
		float[] array2 = new float[11]
		{
			0f, 0f, 0f, 0f, 0f, 1f, 0f, 0f, 0f, 0f,
			0f
		};
		float[] output = new float[num4 * 3 * 11];
		int num5 = 0;
		for (int j = 0; j < count; j++)
		{
			int num6 = Math.Min((int)Math.Ceiling(phonemes[j].End / 0.004999999888241291), num4);
			for (int k = 0; k < num6 - num5; k++)
			{
				int num7 = num5 + k;
				Put(num7, 0, array[j]);
				output[num7 * 3 * 11 + 6] = (float)k * 0.005f + array[j][6];
				Put(num7, 1, (j < count - 1) ? array[j + 1] : array2);
				output[(num7 * 3 + 1) * 11 + 6] = 0f;
				Put(num7, 2, (j > 0) ? array[j - 1] : array2);
				output[(num7 * 3 + 2) * 11 + 6] = 0f;
			}
			num5 = Math.Max(num5, num6);
		}
		for (int l = 0; l < num4 - num5; l++)
		{
			Put(num5 + l, 0, array[count - 1]);
			output[(num5 + l) * 3 * 11 + 6] = (float)l * 0.005f + array[count - 1][6];
			Put(num5 + l, 1, array2);
		}
		for (int m = 0; m < count; m++)
		{
			if (array[m][8] != 1f)
			{
				continue;
			}
			float num8 = (float)phonemes[m].Duration;
			for (int n = m + 1; n < count && array[n][8] >= 2f; n++)
			{
				num8 += (float)phonemes[n].Duration;
			}
			float num9 = (float)phonemes[m].Start;
			if (!(num8 < 1E-05f))
			{
				int num10 = Math.Clamp((int)(num9 / 0.005f), 0, num4);
				int num11 = Math.Clamp((int)((num8 + num9) / 0.005f + 1f), 0, num4);
				for (int num12 = num10; num12 < num11; num12++)
				{
					output[num12 * 3 * 11 + 10] = (float)num12 * 0.005f - num9;
					output[num12 * 3 * 11 + 9] = num8;
				}
			}
		}
		return output;
		void Put(int f, int ctx, float[] values)
		{
			Array.Copy(values, 0, output, (f * 3 + ctx) * 11, 11);
		}
	}

	private static float DurationFeature(double duration, float lo, float hi, float cap = 0f)
	{
		float num = MathF.Log(lo);
		float num2 = MathF.Log(hi);
		float num3 = MathF.Max((float)duration, lo);
		float num4 = MathF.Log((cap > 0f) ? MathF.Min(num3, cap) : num3);
		return Math.Clamp((num4 - num + (num4 - num)) / (num2 - num) - 1f, -1f, 1f);
	}

	private static float[] PhonemeRows(JsonElement model, IReadOnlyList<TimedPhoneme> phonemes, out int width, float durationCap)
	{
		JsonElement property = model.GetProperty("a4ba655a061e6151f80574e6088492a0");
		Dictionary<string, int> dictionary = Table(model);
		float single = property.GetProperty("f962293ecd429e2bdcc6b736d5fbe03f").GetSingle();
		float single2 = property.GetProperty("52deffcc05ab8eef20105c2860706a51").GetSingle();
		int @int = property.GetProperty("36cdeb254eea602bbf99240c5287b151").GetInt32();
		int int2 = property.GetProperty("3abe629e45940435ab13470c11104d50").GetInt32();
		int int3 = property.GetProperty("d809560074085c5b6f43bf86bd3bebd4").GetInt32();
		int num = int3 + 4;
		int num2 = dictionary.Count + num;
		int count = phonemes.Count;
		int num3 = 1 + @int + int2;
		width = num2 * num3;
		float[] array = new float[count * width];
		for (int i = 0; i < count; i++)
		{
			List<int> list = new List<int> { i };
			for (int j = 0; j < @int; j++)
			{
				list.Add(i - @int + j);
			}
			for (int k = 0; k < int2; k++)
			{
				list.Add(i + 1 + k);
			}
			for (int l = 0; l < num3; l++)
			{
				TimedPhoneme timedPhoneme = phonemes[Math.Clamp(list[l], 0, count - 1)];
				int num4 = i * width + l * num2;
				array[num4] = DurationFeature(timedPhoneme.Duration, single, single2, durationCap);
				array[num4 + (timedPhoneme.Name.StartsWith('!') ? 1 : 2)] = 1f;
				array[num4 + num - int3 + timedPhoneme.Class] = 1f;
				array[num4 + num + PhonemeId(dictionary, timedPhoneme.Name)] = 1f;
			}
		}
		return array;
	}

	public static float[] FrameRows(JsonElement model, IReadOnlyList<TimedPhoneme> phonemes, out int frames, out int width, bool warpLong = false)
	{
		float[] sourceArray = PhonemeRows(model, phonemes, out var width2, warpLong ? 1f : 0f);
		frames = (int)(phonemes[phonemes.Count - 1].End / 0.004999999888241291);
		width = width2 + 4;
		float[] array = new float[frames * width];
		int value = phonemes.Count - 1;
		int num = 0;
		int[] array2 = new int[frames];
		float[] array3 = new float[frames];
		float[] array4 = new float[frames];
		Array.Fill(array2, value);
		Array.Fill(array4, 1f);
		for (int i = 0; i < phonemes.Count; i++)
		{
			TimedPhoneme timedPhoneme = phonemes[i];
			int num2 = Math.Min((int)Math.Ceiling(timedPhoneme.End / 0.004999999888241291), frames);
			for (int j = 0; j < num2 - num; j++)
			{
				array2[num + j] = i;
				array3[num + j] = (float)((double)((float)j * 0.005f) + ((double)num * 0.004999999888241291 - timedPhoneme.Start));
				array4[num + j] = (float)timedPhoneme.Duration;
			}
			num = Math.Max(num, num2);
		}
		for (int k = 0; k < frames; k++)
		{
			Array.Copy(sourceArray, array2[k] * width2, array, k * width, width2);
			float num3 = array3[k];
			float num4 = array4[k];
			if (warpLong && k < num && PhonemeClass(phonemes[array2[k]].Name) >= 2)
			{
				if (num4 > 0.4f && num3 > 0.09230769f)
				{
					num3 = ((num3 < num4 - 0.27692306f) ? (0.030769259f / (num4 - 0.27692306f - 0.09230769f) * (num3 - 0.09230769f) + 0.09230769f) : (0.4f - (num4 - num3)));
				}
				num4 = MathF.Min(num4, 0.4f);
			}
			float num5 = num3 / num4;
			int num6 = k * width + width2;
			array[num6] = num5;
			array[num6 + 1] = 1f - num5;
			array[num6 + 2] = 1f - MathF.Tanh(array3[k] * 10f);
			array[num6 + 3] = MathF.Tanh((array3[k] - array4[k]) * 10f) + 1f;
		}
		return array;
	}
}
