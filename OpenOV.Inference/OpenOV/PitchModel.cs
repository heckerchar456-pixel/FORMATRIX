using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;

namespace OpenOV;

public sealed class PitchModel
{
	public sealed class Style
	{
		internal float[][] Presets = new float[3][];

		internal float[] Portamento = new float[8];

		internal Dictionary<string, float> Dips = new Dictionary<string, float>();

		internal Dictionary<string, float> Onsets = new Dictionary<string, float>();

		internal float[] Micro = new float[17];

		public string Name { get; init; } = string.Empty;
	}

	private sealed record Ph
	{
		public double Start { get; init; }

		public string Name { get; init; }

		public float Pitch { get; init; }

		public bool Onset { get; init; }

		public bool Nucleus { get; init; }

		public double End { get; set; }

		public Ph(double Start, double End, string Name, float Pitch, bool Onset, bool Nucleus)
		{
			this.Start = Start;
			this.Name = Name;
			this.Pitch = Pitch;
			this.Onset = Onset;
			this.Nucleus = Nucleus;
			this.End = End;
			base._002Ector();
		}

		[CompilerGenerated]
		public void Deconstruct(out double Start, out double End, out string Name, out float Pitch, out bool Onset, out bool Nucleus)
		{
			Start = this.Start;
			End = this.End;
			Name = this.Name;
			Pitch = this.Pitch;
			Onset = this.Onset;
			Nucleus = this.Nucleus;
		}
	}

	private sealed record Segment(float Start, float End, float Pitch, bool Rest);

	private sealed class XorShift
	{
		private uint x = 2714967881u;

		private uint y = 2238813396u;

		private uint z = 1250077441u;

		private uint w = 3820100336u;

		private uint Next()
		{
			uint num = x ^ (x << 11);
			uint num2 = y;
			uint num3 = z;
			uint num4 = w;
			x = num2;
			y = num3;
			z = num4;
			return w = w ^ (w >> 19) ^ num ^ (num >> 8);
		}

		public double Gaussian()
		{
			double num = 0.0;
			for (int i = 0; i < 12; i++)
			{
				num += (double)Next();
			}
			return (num - 25769803770.0) / 4294967295.0;
		}
	}

	public const double Period = 0.005;

	private const string Root = "54b41d56a2014ccfcc0c39ad7c738d62";

	private const string StyleList = "ef36833642dd7051a7f5e21b74cc9271";

	private const string NameKey = "d3642541ab3ccb2e31edb9857bec61a1";

	private const string Vibrato = "7e6cf3cf3f0962bcb04820bf880df7b4";

	private const string Long = "26fcf957c4f653e75e77c5e27faa11c1";

	private const string ShortEnd = "672b3b11a89f940782fcc99e8aa4043c";

	private const string Short = "7dac4698836691b249c2fa3324acd8eb";

	private const string Portamento = "0cdc7857a359ba7da6e402e1cd640b4d";

	private const string DipKey = "d7e027d3f628643939b23b7da2510824";

	private const string OnsetKey = "09dbe6e1089626462c272b0549e79ce3";

	private const string MicroKey = "b30857f49b3bb9606a78fcce7737394f";

	private const string GlobalMicro = "a8b2f4";

	private static readonly string[] PresetKeys = new string[5] { "8f7636221607a2b2b6fe2a80a7f2a5c2", "8bb77a8286aa724496f19db8175eae9c", "c68735e715630c305be3669c1ca591aa", "aa4ba89f40b8d224ee16fe26e17f63f1", "0deaf4b26fc15e04330bb33256cb777e" };

	private static readonly string[] PortamentoKeys = new string[8] { "0f09779497d014fff0cd7026b04e0005", "d49388ab9b817299d69ad0eed61b4e97", "e6bc9c1cdb3052338802c300b47f9969", "efc8f400538c9aa31332dcc0578d3e5d", "e2cbda0dbc44b55c8c1f54771a398ecb", "54e4e66055dd0bdcec4a803070ee98dd", "256975b36733b37db4a9bb96571b541a", "2551c860664b76a822d91ef3116eda15" };

	private static readonly float[] PortamentoDefaults = new float[8] { 0f, 0f, 0f, 0f, 120f, 60f, 0.18f, 4f };

	private static readonly string[] MicroKeys = new string[17]
	{
		"2764b6", "9d2e17", "e885e1", "9712bc", "03657d", "6e4e51", "e06540", "8ef212", "996ded", "2511d2",
		"b4c94f", "44e652", "abfb0f", "943182", "6e9b99", "bf15af", "d2ac9b"
	};

	private static readonly float[] MicroDefaults = new float[17]
	{
		0f, 0f, 4f, 3f, 5.5f, 3f, 0.2f, 0.4f, 0.5f, 6f,
		0.5f, 4.5f, 0.025f, 0f, 0f, 0.5f, 0f
	};

	private static readonly float[][] PresetDefaults = new float[3][]
	{
		new float[5] { 5f, 110f, 0.2f, 0.6f, 0.1f },
		new float[5] { 5.5f, 40f, 0.05f, 0.03f, 0.01f },
		new float[5] { 5.5f, 8f, 0.05f, 0.1f, 0.02f }
	};

	private static readonly HashSet<string> Vowels = new HashSet<string>("@N @U a a_n a|CH aa ae ah aI AN ao AU aw ay e eh ei er ey i i_n i@U+0 i@U+1 i\\ i` i|CH ia+0 ia+1 iAN+0 iAN+1 iAU+0 iAU+1 iE_n+0 iE_n+1 iE_r+0 iE_r+1 ih iN iUN+0 iUN+1 iy N o o|CH ow oy u u@_n+0 u@_n+1 u@N+0 u@N+1 u|CH ua_n+0 ua_n+1 ua+0 ua+1 uaI+0 uaI+1 - 7 @_n @` uei+0 uh UN uo+0 uo+1 uw wo y y_n y{_n+0 y|CH yE_r+0 yE_r+1".Split(' '));

	private static readonly float[] Hamming17 = Hamming(17);

	private static readonly float[] Hamming11 = Hamming(11);

	public IReadOnlyList<Style> Styles { get; }

	public PitchModel(ModelFile file)
	{
		JsonElement property = file.Root.GetProperty("54b41d56a2014ccfcc0c39ad7c738d62");
		JsonElement? global = (from p in property.EnumerateObject()
			where p.Name.StartsWith("a8b2f4")
			select p).Select((Func<JsonProperty, JsonElement?>)((JsonProperty p) => p.Value)).FirstOrDefault();
		Styles = (from s in property.GetProperty("ef36833642dd7051a7f5e21b74cc9271").EnumerateArray()
			select ReadStyle(s, global)).ToArray();
	}

	private static JsonElement? Prefixed(JsonElement node, string prefix)
	{
		return (from p in node.EnumerateObject()
			where p.Name.StartsWith(prefix)
			select p).Select((Func<JsonProperty, JsonElement?>)((JsonProperty p) => p.Value)).FirstOrDefault();
	}

	private static Style ReadStyle(JsonElement node, JsonElement? global)
	{
		Style style = new Style
		{
			Name = node.GetProperty("d3642541ab3ccb2e31edb9857bec61a1").GetString()
		};
		string[] array = new string[3] { "26fcf957c4f653e75e77c5e27faa11c1", "672b3b11a89f940782fcc99e8aa4043c", "7dac4698836691b249c2fa3324acd8eb" };
		node.TryGetProperty("7e6cf3cf3f0962bcb04820bf880df7b4", out var value);
		for (int i = 0; i < 3; i++)
		{
			float[] array2 = (float[])PresetDefaults[i].Clone();
			if (value.ValueKind == JsonValueKind.Object && value.TryGetProperty(array[i], out var value2))
			{
				for (int j = 0; j < 5; j++)
				{
					if (value2.TryGetProperty(PresetKeys[j], out var value3))
					{
						array2[j] = value3.GetSingle();
					}
				}
			}
			style.Presets[i] = array2;
		}
		node.TryGetProperty("0cdc7857a359ba7da6e402e1cd640b4d", out var value4);
		for (int k = 0; k < 8; k++)
		{
			style.Portamento[k] = ((value4.ValueKind == JsonValueKind.Object && value4.TryGetProperty(PortamentoKeys[k], out var value5)) ? value5.GetSingle() : PortamentoDefaults[k]);
		}
		if (node.TryGetProperty("d7e027d3f628643939b23b7da2510824", out var value6))
		{
			foreach (JsonProperty item in value6.EnumerateObject())
			{
				style.Dips[item.Name] = item.Value.GetSingle();
			}
		}
		if (node.TryGetProperty("09dbe6e1089626462c272b0549e79ce3", out var value7))
		{
			foreach (JsonProperty item2 in value7.EnumerateObject())
			{
				style.Onsets[item2.Name] = item2.Value.GetSingle();
			}
		}
		float[] array3 = (float[])MicroDefaults.Clone();
		float? num = null;
		if (global.HasValue)
		{
			JsonElement valueOrDefault = global.GetValueOrDefault();
			for (int l = 0; l < 17; l++)
			{
				JsonElement? jsonElement = Prefixed(valueOrDefault, MicroKeys[l]);
				if (jsonElement.HasValue)
				{
					JsonElement valueOrDefault2 = jsonElement.GetValueOrDefault();
					array3[l] = ((l == 1) ? ((float)((valueOrDefault2.GetString() == "lfo_ou") ? 1 : 0)) : valueOrDefault2.GetSingle());
				}
			}
			num = array3[0];
		}
		float num2 = 1f;
		if (node.TryGetProperty("b30857f49b3bb9606a78fcce7737394f", out var value8))
		{
			for (int m = 0; m < 17; m++)
			{
				if (m == 1)
				{
					continue;
				}
				JsonElement? jsonElement = Prefixed(value8, MicroKeys[m]);
				if (jsonElement.HasValue)
				{
					JsonElement valueOrDefault3 = jsonElement.GetValueOrDefault();
					if (m == 0)
					{
						num2 = valueOrDefault3.GetSingle();
					}
					else
					{
						array3[m] = valueOrDefault3.GetSingle();
					}
				}
			}
		}
		float num3;
		if (num.HasValue)
		{
			float valueOrDefault4 = num.GetValueOrDefault();
			num3 = valueOrDefault4 * num2;
		}
		else
		{
			num3 = num2;
		}
		array3[0] = num3;
		style.Micro = array3;
		return style;
	}

	public float[] F0(IReadOnlyList<TimedPhoneme> phonemes, Style style, float extraVibrato = 0f)
	{
		int num = (int)(phonemes[phonemes.Count - 1].End / 0.005);
		List<Ph> ph = Preprocess(phonemes);
		XorShift rng = new XorShift();
		List<Segment> segs = Segments(ph);
		(float[] cap, float[] rate, float[] depth) tuple = VibratoCurves(segs, style, num, rng);
		float[] item = tuple.cap;
		float[] item2 = tuple.rate;
		float[] item3 = tuple.depth;
		float[] array = Micro(style, num, rng);
		float[] array2 = Smooth(ph, PitchCurve(ph, num));
		float[] array3 = Smooth(ph, MapCurve(ph, num, style.Dips, 1f));
		float[] array4 = MapCurve(ph, num, style.Onsets, 2f);
		float[] array5 = Smooth(ph, PortamentoCurve(segs, style, num));
		item3 = Smooth(ph, item3);
		item = Smooth(ph, item);
		float num2 = style.Micro[16];
		float num3 = 0f;
		float[] array6 = new float[num];
		for (int i = 0; i < num; i++)
		{
			float num4 = ((num2 > 0f) ? MathF.Max(1f - item3[i] / num2, 0f) : 1f);
			float num5 = (float)Math.Sin(num3);
			array6[i] = array2[i] + array3[i] + array5[i] + num4 * array[i] + array4[i] + item3[i] * num5 + extraVibrato * num5;
			num3 = (float)((double)num3 + (double)item2[i] * 6.2831855 * 0.005);
			num3 = (float)((double)num3 % (Math.PI * 2.0));
		}
		return array6;
	}

	private static List<Ph> Preprocess(IReadOnlyList<TimedPhoneme> phonemes)
	{
		List<Ph> list = new List<Ph>();
		foreach (TimedPhoneme phoneme in phonemes)
		{
			if (phoneme.Name == "br" && list.Count > 0)
			{
				List<Ph> list2 = list;
				if (list2[list2.Count - 1].Name == "sil")
				{
					List<Ph> list3 = list;
					list3[list3.Count - 1].End = phoneme.End;
					continue;
				}
			}
			list.Add(new Ph(phoneme.Start, phoneme.End, (phoneme.Name == "br") ? "sil" : phoneme.Name, phoneme.Pitch, phoneme.NoteStart, phoneme.Nucleus));
		}
		list = list.Where((Ph p) => 0.0010000000474974513 <= p.End - p.Start).ToList();
		for (int num = 0; num < list.Count - 1; num++)
		{
			list[num].End = list[num + 1].Start;
		}
		return list;
	}

	private static float[] PitchCurve(List<Ph> ph, int n)
	{
		float[] array = new float[n];
		int num = 0;
		for (int i = 0; i < ph.Count; i++)
		{
			Ph ph2 = ph[i];
			if (ph2.Nucleus)
			{
				num = 1;
			}
			else if (!ph2.Onset)
			{
				if (num == 1)
				{
					num = 2;
				}
			}
			else
			{
				num = 0;
			}
			int val = (int)(ph2.Start / 0.005);
			int num2 = Math.Min((int)Math.Ceiling(ph2.End / 0.005), n);
			float num3 = ph2.Pitch;
			if (num == 0 && i >= 1)
			{
				int num4 = i - 1;
				float pitch;
				while (true)
				{
					pitch = ph[num4].Pitch;
					if (ph[num4].Nucleus || num4 == 0)
					{
						break;
					}
					num4--;
				}
				num3 = MathF.Min(num3, pitch);
			}
			for (int j = Math.Max(val, 0); j < num2; j++)
			{
				array[j] = num3;
			}
		}
		return array;
	}

	private static float[] MapCurve(List<Ph> ph, int n, Dictionary<string, float> table, float scale)
	{
		float[] array = new float[n];
		int num = 0;
		foreach (Ph item in ph)
		{
			bool flag = false;
			if (item.Nucleus)
			{
				num = 1;
			}
			else if (!item.Onset)
			{
				switch (num)
				{
				case 1:
					num = 2;
					break;
				case 0:
					flag = true;
					break;
				}
			}
			else
			{
				num = 0;
				flag = true;
			}
			if (flag && table.TryGetValue(item.Name, out var value))
			{
				int num2 = Math.Max((int)Math.Floor(item.Start / 0.005), 0);
				int num3 = Math.Min((int)Math.Ceiling(item.End / 0.005), n);
				for (int i = num2; i < num3; i++)
				{
					array[i] = value * scale;
				}
			}
		}
		return array;
	}

	private static bool IsRest(string name)
	{
		if ((name != null && name.Length == 0) || name == "sil" || name == "br")
		{
			return true;
		}
		return false;
	}

	private static List<Segment> Segments(List<Ph> ph)
	{
		List<Segment> list = new List<Segment>();
		Segment segment = new Segment((float)ph[0].Start, (float)ph[0].End, ph[0].Pitch, IsRest(ph[0].Name));
		bool flag = false;
		foreach (Ph item in ph.Skip(1))
		{
			if (item.Nucleus)
			{
				float end = (float)item.Start;
				list.Add(segment with
				{
					End = end
				});
				flag = true;
				segment = new Segment((float)item.Start, end, item.Pitch, IsRest(item.Name));
			}
		}
		if (!flag)
		{
			list.Add(segment);
		}
		return list;
	}

	private static int Round(double x)
	{
		return (int)((x >= 0.0) ? Math.Floor(x + 0.5) : (0.0 - Math.Floor(0.0 - x + 0.5)));
	}

	private static float[] Hamming(int n)
	{
		float[] array = new float[n];
		for (int i = 0; i < n; i++)
		{
			array[i] = (float)(0.54 - 0.46 * Math.Cos((double)i * 6.2831855 / (double)(n - 1)));
		}
		float num = 0f;
		float[] array2 = array;
		foreach (float num2 in array2)
		{
			num += num2;
		}
		for (int k = 0; k < n; k++)
		{
			array[k] /= num;
		}
		return array;
	}

	private static float[] ConvolveSame(float[] x, float[] w)
	{
		int num = x.Length;
		int num2 = w.Length;
		float[] array = new float[num];
		for (int i = 0; i < num2; i++)
		{
			for (int j = 0; j < num; j++)
			{
				array[j] += x[Math.Clamp(j + i - num2 / 2, 0, num - 1)] * w[i];
			}
		}
		return array;
	}

	private static float[] Smooth(List<Ph> ph, float[] curve)
	{
		curve = ConvolveSame(curve, Hamming17);
		int num = curve.Length;
		float[] array = new float[num];
		for (int i = 0; i < ph.Count - 1; i++)
		{
			if (Vowels.Contains(ph[i].Name) && Vowels.Contains(ph[i + 1].Name))
			{
				int num2 = (int)Math.Floor(ph[i + 1].Start / 0.005);
				if (num2 >= 0 && num2 < num)
				{
					array[num2] = 1f;
				}
			}
		}
		float[] array2 = new float[11];
		for (int j = 0; j < 11; j++)
		{
			array2[j] = (float)(0.5 - 0.5 * Math.Cos((double)j * 6.2831855 / 10.0));
		}
		array = ConvolveSame(array, array2);
		float[] array3 = ConvolveSame(curve, Hamming11);
		float[] array4 = new float[num];
		for (int k = 0; k < num; k++)
		{
			float num3 = MathF.Min(array[k], 1f);
			array4[k] = (1f - num3) * curve[k] + num3 * array3[k];
		}
		return array4;
	}

	private static float[] NoiseLerp(int n, int step, XorShift rng, float scale)
	{
		int num = n / step;
		float[] array = new float[num];
		for (int i = 0; i < num; i++)
		{
			array[i] = (float)rng.Gaussian();
		}
		float[] array2 = new float[n];
		for (int j = 0; j < num; j++)
		{
			float num2 = array[j];
			float num3 = ((j < num - 1) ? array[j + 1] : array[num - 1]);
			for (int k = 0; k < step && j * step + k < n; k++)
			{
				array2[j * step + k] = ((float)k / (float)step * (num3 - num2) + num2) * scale;
			}
		}
		return array2;
	}

	private static (float[] cap, float[] rate, float[] depth) VibratoCurves(List<Segment> segs, Style style, int n, XorShift rng)
	{
		float[] array = new float[n];
		float[] array2 = new float[n];
		float[] array3 = new float[n];
		List<(int, int)> list = new List<(int, int)>();
		float[] array4 = style.Presets[0];
		float num = array4[2] + array4[3];
		for (int i = 0; i < segs.Count; i++)
		{
			float start = segs[i].Start;
			float end = segs[i].End;
			float num2 = start;
			float[] array5;
			float y;
			int num3;
			if (end - num2 <= num)
			{
				array5 = ((i < segs.Count - 1 && segs[i + 1].Rest) ? style.Presets[1] : style.Presets[2]);
				y = 12f;
				num3 = Round((double)(array5[2] + num2) / 0.005);
			}
			else
			{
				array5 = array4;
				y = 8f;
				num3 = Round((double)(num2 + array5[2]) / 0.005);
			}
			int num4 = Round((double)end / 0.005);
			int num5 = Math.Min((int)((double)array5[3] / 0.005 + (double)(float)num3), num4);
			int num6 = Math.Max((int)((double)(float)num4 - (double)array5[4] / 0.005), num5);
			if (num3 >= num4)
			{
				continue;
			}
			int num7 = num4 - num3;
			float[] array6 = new float[num7];
			Array.Fill(array6, 1f);
			if (num3 < num5)
			{
				int num8 = Math.Min(num5 - num3, num7);
				for (int j = 0; j < num8; j++)
				{
					array6[j] *= (float)j / (float)num8;
				}
			}
			if (num4 - num6 > 0)
			{
				int num9 = num4 - ((num7 >= num4 - num6) ? num6 : num3);
				for (int k = 0; k < num9; k++)
				{
					array6[num6 - num3 + k] *= 1f - (float)k / (float)num9;
				}
			}
			float[] array7 = NoiseLerp(num7, 10, rng, 4f);
			for (int l = 0; l < num7; l++)
			{
				int num10 = num3 + l;
				if (num10 >= 0 && num10 < n)
				{
					array2[num10] = MathF.Min(array[num10] = (array6[l] * 0.1f * array7[l] + array6[l]) * array5[1], y);
					array3[num10] = array5[0];
				}
			}
			list.Add((num3, num4));
		}
		if (list.Count == 0)
		{
			Array.Fill(array3, style.Presets[2][0]);
		}
		else
		{
			for (int m = 0; m < Math.Min(list[0].Item1, n); m++)
			{
				array3[m] = ((list[0].Item1 > 0) ? list[0].Item1 : 0);
			}
			for (int num11 = 0; num11 < list.Count - 1; num11++)
			{
				int item = list[num11].Item2;
				int item2 = list[num11 + 1].Item1;
				int num12 = item2 - item;
				for (int num13 = 0; num13 < num12; num13++)
				{
					if (item + num13 >= 0 && item + num13 < n && item2 < n)
					{
						array3[item + num13] = (1f - (float)num13 / (float)num12) * array3[item + num13] + (float)num13 / (float)num12 * array3[item2];
					}
				}
			}
			for (int num14 = list[list.Count - 1].Item2; num14 < n; num14++)
			{
				array3[num14] = list[list.Count - 1].Item2;
			}
		}
		return (cap: array2, rate: array3, depth: array);
	}

	private static float[] PortamentoCurve(List<Segment> segs, Style style, int n)
	{
		float[] portamento = style.Portamento;
		float[] array = new float[n];
		for (int i = 0; i < segs.Count; i++)
		{
			Segment segment = segs[i];
			float num = segment.End - segment.Start;
			if (portamento[0] <= num && num != portamento[0])
			{
				bool num2 = i < 1 || segs[i - 1].Rest;
				float num3 = ((i < 1) ? segment.Pitch : segs[i - 1].Pitch);
				float num4 = (float)Math.Min((double)num * 0.5, 0.5) * 2f;
				float num5 = (num2 ? MathF.Min(num4 * portamento[7] * num4, 1f) : (num4 * num4));
				float num6;
				float num7;
				if (segment.Pitch < num3)
				{
					num6 = MathF.Max(portamento[6], num5 * portamento[1]) * 0.5f;
					num7 = num5 * portamento[5];
				}
				else
				{
					num6 = MathF.Max(portamento[6], num5 * portamento[1]);
					num7 = num5 * portamento[4];
				}
				int num8 = Math.Max(Round((double)segment.Start / 0.005), 0);
				int num9 = Math.Min(Round((double)(segment.Start + num6) / 0.005), n) - num8;
				for (int j = 0; j < num9; j++)
				{
					double num10 = (0.5 - Math.Cos((double)j * 6.2831855 / (double)num9) * 0.5) * (double)(1f - portamento[3]) + (double)portamento[3] - (double)portamento[3] * 2.0 * (double)j / (double)num9;
					array[num8 + j] -= num7 * portamento[2] * (float)num10;
				}
			}
		}
		return array;
	}

	private static float[] Micro(Style style, int n, XorShift rng)
	{
		float[] micro = style.Micro;
		float[] array = new float[n];
		float num = 2f * G();
		float num2 = 0f;
		float num3 = 0f;
		float num4 = 0f;
		float num5 = 0f;
		float num6 = 0f;
		for (int i = 0; i < n; i++)
		{
			float num7 = 0.005f / MathF.Max(0.001f, micro[8]);
			num2 = G() * (float)Math.Sqrt(num7 + num7) * micro[6] + (num2 - num7 * num2);
			num3 = G() * (float)Math.Sqrt(num7 + num7) * micro[7] + (num3 - num7 * num3);
			num += (num2 + 1f) * micro[4] * ((float)Math.PI * 2f) * 0.005f;
			if (num > (float)Math.PI * 2f)
			{
				num -= (float)Math.PI * 2f;
			}
			float num8 = (float)Math.Sin(num);
			float num9 = Math.Clamp(num3 + 1f, 0f, 2f);
			float num10 = 0.005f / MathF.Max(0.001f, micro[10]);
			num4 = G() * (float)Math.Sqrt(num10 + num10) * micro[9] + (num4 - num10 * num4);
			float num11 = 0.005f / MathF.Max(0.001f, micro[12]);
			num5 = G() * (float)Math.Sqrt(num11 + num11) + (num5 - num11 * num5);
			num6 += num11 * (num5 - num6);
			array[i] = (micro[11] * 1.4142135f * num6 + num8 * num9 * micro[5] + num4) * micro[0];
		}
		return array;
		float G()
		{
			return (float)rng.Gaussian();
		}
	}
}
