using System;
using System.Collections.Generic;

namespace OpenUtau.Core.V6.Synthesis;

public static class FrameDriver
{
	public const int Hop = 160;

	public const int Latency = 9;

	private const float AirMax = 1.5873016f;

	private static float Lerp(float a, float b, float t)
	{
		if ((a <= 0f && b >= 0f) || (a >= 0f && b <= 0f))
		{
			return t * b + (1f - t) * a;
		}
		if (t == 1f)
		{
			return b;
		}
		float y = MathF.FusedMultiplyAdd(t, b - a, a);
		if (t > 1f != b > a)
		{
			return MathF.Min(b, y);
		}
		return MathF.Max(b, y);
	}

	public static float NoiseGain(float v)
	{
		float num;
		if (v <= 1f)
		{
			num = ((v <= 0f) ? (v * 24f) : (v * 12f));
		}
		else
		{
			num = 12f - (v - 1f) * 6f / (37f / 63f);
		}
		return MathF.Pow(10f, num * 0.05f);
	}

	public static float HarmonicGain(float v)
	{
		float num = 1.5079365f;
		if (v < num)
		{
			return MathF.Pow(10f, MathF.Min((v - 1f) * -12f / (num - 1f), 0f) * 0.05f);
		}
		return (1.5873016f - v) * MathF.Pow(10f, -0.6f) / (1.5873016f - num);
	}

	public static float DynamicsGain(int dynamics, float offsetDb = 0f)
	{
		float num = Math.Clamp(offsetDb, -24f, 24f);
		if (dynamics >= 64)
		{
			num = ((dynamics != 64) ? (((float)(dynamics - 64) / 63f * 7.6542f + num) / 20f) : (num / 20f));
		}
		else
		{
			num = (MathF.Log10((float)dynamics * (1f / 64f)) * 14.8f - 0.0778f + num) / 20f;
		}
		return MathF.Pow(10f, num);
	}

	public static float Bipolar(int value, int min, int max)
	{
		int num = Math.Clamp(value, min, max);
		if (num >= 1)
		{
			return (float)num / 63f;
		}
		return (float)num * (1f / 64f);
	}

	public static float Control(int expression, int k)
	{
		float num = (float)(expression - 50) / 50f;
		return Math.Clamp(num - (float)k / 3000f * num * num + (float)k / 3000f, -1f, 1f);
	}

	public static float[] Gate(IReadOnlyList<V6Phoneme> timed, int frames, bool breaths, int exhalation = 5)
	{
		float[] array = new float[frames];
		Array.Fill(array, 1f);
		for (int i = 0; i < timed.Count; i++)
		{
			if (!Silent(timed[i]))
			{
				continue;
			}
			int j;
			for (j = i; j + 1 < timed.Count && Silent(timed[j + 1]); j++)
			{
			}
			int num = (int)Math.Round(timed[i].Start * 200.0, MidpointRounding.AwayFromZero);
			int num2 = (int)Math.Round(timed[j].End * 200.0, MidpointRounding.AwayFromZero);
			bool flag = j < timed.Count - 1 && (!breaths || !(timed[j + 1].Name == "br"));
			if (num2 - num > 13)
			{
				for (int k = Math.Max(num, 0); k < num2 && k < frames; k++)
				{
					if (k < num + 8)
					{
						if (i == 0)
						{
							array[k] = 0f;
						}
						else if (k > num + 2)
						{
							array[k] = 1f - (float)(k - num - 2) / 6f;
						}
					}
					else if (!flag || k < num2 - 7)
					{
						array[k] = 0f;
					}
					else if (k < num2 - 3)
					{
						array[k] = (float)(k - (num2 - 7)) * 0.25f;
					}
				}
			}
			i = j;
		}
		if (breaths)
		{
			float num3 = (float)(exhalation - 5) * 4.8f;
			foreach (V6Phoneme item in timed)
			{
				if (!(item.Name != "br"))
				{
					int num4 = (int)Math.Round(item.Start * 200.0, MidpointRounding.AwayFromZero);
					int num5 = (int)Math.Round(item.End * 200.0, MidpointRounding.AwayFromZero);
					for (int l = Math.Max(num4, 0); l < num5 && l < frames; l++)
					{
						float num6 = ((l < num4 + 12) ? (l - num4) : ((l < num5 - 13) ? 12 : (num5 - l - 1)));
						array[l] = MathF.Pow(10f, num6 / 12f * num3 / 20f);
					}
				}
			}
		}
		return array;
		bool Silent(V6Phoneme p)
		{
			if (!(p.Name == "sil"))
			{
				if (!breaths)
				{
					return p.Name == "br";
				}
				return false;
			}
			return true;
		}
	}

	public static float[] BreathHarmonics(IReadOnlyList<V6Phoneme> timed, int frames)
	{
		float[] array = new float[frames];
		Array.Fill(array, 1f);
		foreach (V6Phoneme item in timed)
		{
			if (item.Name != "br")
			{
				continue;
			}
			int num = (int)Math.Round(item.Start * 200.0, MidpointRounding.AwayFromZero);
			int num2 = (int)Math.Round(item.End * 200.0, MidpointRounding.AwayFromZero);
			int num3 = Math.Clamp(num2 - num, 2, 12) / 2;
			for (int i = Math.Max(num, 0); i < num2 && i < frames; i++)
			{
				int num4;
				if (i >= num + num3)
				{
					num4 = ((i > num2 - num3) ? (num2 - i) : (-1));
				}
				else
				{
					num4 = i - num;
				}
				array[i] = ((num4 < 0) ? 0f : MathF.Pow(10f, (float)((double)num4 * -120.0 / (double)num3) * 0.05f));
			}
		}
		return array;
	}

	public static float[] Mix(float[] ch0, float[] ch1, int frames, Func<int, float> air, Func<int, float> dynamics, Func<int, float> gate, Func<int, float> harmonics)
	{
		float[] array = new float[frames * 160];
		int num = ch0.Length / 160;
		float num2 = 0f;
		float num3 = 0f;
		float num4 = 0f;
		float num5 = 0f;
		for (int i = 0; i < num; i++)
		{
			int arg = Math.Clamp(i - 9, 0, frames - 1);
			float v = air(arg);
			float num6 = HarmonicGain(v) * harmonics(arg);
			float num7 = NoiseGain(v);
			float num8 = dynamics(arg);
			float num9 = gate(arg);
			for (int j = 0; j < 160; j++)
			{
				int num10 = 160 * i - 1440 + j;
				if (num10 >= 0 && num10 < array.Length)
				{
					float t = (float)j / 160f;
					float num11 = ((num2 != num6) ? Lerp(num2, num6, t) : num6);
					float num12 = ((num3 != num7) ? Lerp(num3, num7, t) : num7);
					float num13 = num11 * ch0[i * 160 + j] + num12 * ch1[i * 160 + j];
					float num14 = ((num4 != num8) ? Lerp(num4, num8, t) : num8);
					if (num14 != 1f)
					{
						num13 *= num14;
					}
					float num15 = ((num5 != num9) ? Lerp(num5, num9, t) : num9);
					if (num15 != 1f)
					{
						num13 *= num15;
					}
					array[num10] = num13;
				}
			}
			num2 = num6;
			num3 = num7;
			num4 = num8;
			num5 = num9;
		}
		return array;
	}
}
