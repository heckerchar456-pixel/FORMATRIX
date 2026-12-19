using System;
using System.Collections.Generic;
using System.Linq;

namespace OpenUtau.Core.V6.Synthesis;

internal static class VsmPitch
{
	public const float Gap = float.MinValue;

	private static readonly float Up = BitConverter.UInt32BitsToSingle(1066703763u);

	private static readonly float Down = BitConverter.UInt32BitsToSingle(1063026688u);

	private const double VsmRate = 172.265625;

	private const double Big = 10000000000.0;

	public static float[] Resample(float[] x, float ratio)
	{
		int num = x.Length;
		int num2 = (int)MathF.Floor((float)num / ratio + 0.5f);
		float[] array = new float[num2];
		for (int i = 0; i < num2; i++)
		{
			float num3 = (float)i * ratio;
			int num4 = (int)MathF.Floor(num3);
			if (num4 == 0 || num4 >= num - 3)
			{
				array[i] = x[Math.Min(num4, num - 1)];
				continue;
			}
			float num5 = x[num4];
			float num6 = x[num4 + 1];
			float num7 = x[num4 + 2];
			float num8 = x[num4 - 1];
			float num9 = num3 - (float)num4;
			if (num5 == float.MinValue)
			{
				if (num6 == float.MinValue || !(num9 > 0.5f))
				{
					array[i] = float.MinValue;
					continue;
				}
				num5 = num6;
			}
			else if (num6 == float.MinValue)
			{
				if (num9 > 0.5f)
				{
					array[i] = float.MinValue;
					continue;
				}
				num6 = num5;
			}
			if (num8 == float.MinValue)
			{
				num8 = num5;
			}
			if (num7 == float.MinValue)
			{
				num7 = num6;
			}
			float num10 = (num7 - num5) * 0.5f;
			float num11 = (num6 - num8) * 0.5f;
			array[i] = (num10 - (num6 + num6) + num11 + num5 + num5) * num9 * num9 * num9 + (num6 * 3f - num10 - (num11 + num11) - num5 * 3f) * num9 * num9 + num11 * num9 + num5;
		}
		return array;
	}

	public static float[] ConstrainedSpline(IReadOnlyList<(int x, float v)> points)
	{
		int n = points.Count;
		int[] x = points.Select(((int x, float v) p) => p.x).ToArray();
		double[] y = points.Select(((int x, float v) p) => Math.Clamp(((double)p.v + 6900.0) / 13200.0, 0.0, 1.0)).ToArray();
		List<float> output = new List<float>();
		if (n == 1)
		{
			Emit(y[0]);
			return output.ToArray();
		}
		if (n == 2)
		{
			int num = x[1] - x[0];
			for (int num2 = 0; num2 < num; num2++)
			{
				Emit((double)num2 * ((y[1] - y[0]) / (double)num) + y[0]);
			}
			Emit(y[1]);
			return output.ToArray();
		}
		for (int num3 = 1; num3 < n; num3++)
		{
			double num4 = Slope(num3 - 1);
			double num5 = Slope(num3);
			if (num3 == 1)
			{
				num4 = (y[1] - y[0]) * 1.5 / Dx(1, 0) - num5 * 0.5;
			}
			else if (num3 == n - 1)
			{
				num5 = (y[num3] - y[num3 - 1]) * 1.5 / Dx(num3, num3 - 1) - num4 * 0.5;
			}
			double num6 = Dx(num3, num3 - 1);
			double num7 = y[num3] - y[num3 - 1];
			double num8 = num7 * 6.0 / (num6 * num6) - 2.0 * (num4 + num4 + num5) / num6;
			double num9 = 2.0 * (num5 + num5 + num4) / num6 - num7 * 6.0 / (num6 * num6);
			double num10 = (num9 - num8) * (1.0 / 6.0) / num6;
			double num11 = x[num3 - 1];
			double num12 = x[num3];
			double num13 = (num8 * num12 - num11 * num9) * 0.5 / num6;
			double num14 = (num7 - (num12 * num12 - num11 * num11) * num13 - (num12 * num12 * num12 - num11 * num11 * num11) * num10) / num6;
			double num15 = y[num3 - 1] - num11 * num14 - num11 * num11 * num13 - num11 * num11 * num11 * num10;
			for (int num16 = 0; num16 < x[num3] - x[num3 - 1]; num16++)
			{
				double num17 = x[num3 - 1] + num16;
				Emit(num17 * num17 * num13 + num17 * num14 + num15 + num17 * num17 * num17 * num10);
			}
		}
		output.Add(points[points.Count - 1].v);
		return output.ToArray();
		double Dx(int a, int b)
		{
			if (x[a] == x[b])
			{
				return 10000000000.0;
			}
			return x[a] - x[b];
		}
		void Emit(double value)
		{
			output.Add(Math.Clamp((float)value * 13200f - 6900f, -6900f, 6300f));
		}
		double Slope(int j)
		{
			if (j == 0 || j == n - 1)
			{
				return 10000000000.0;
			}
			double num18 = y[j + 1] - y[j];
			double num19 = y[j] - y[j - 1];
			if (num18 == 0.0 || num19 == 0.0)
			{
				return 0.0;
			}
			double num20 = Dx(j + 1, j);
			double num21 = Dx(j, j - 1);
			if (num21 / num19 + num20 / num18 == 0.0 || num19 * num18 < 0.0)
			{
				return 0.0;
			}
			return 2.0 / (num21 / num19 + num20 / num18);
		}
	}

	private static List<(int, float)> KeyPoints(float[] curve)
	{
		int num = curve.Length;
		int num2 = num >> 2;
		SortedSet<int> sortedSet = new SortedSet<int>
		{
			0,
			num - 1
		};
		if (num2 == 0)
		{
			sortedSet.Add((int)((float)num * 0.5f + 0.5f));
		}
		else
		{
			float num3 = ((float)num - 1f) / (float)(2 * num2);
			for (int i = 1; i < 2 * num2; i++)
			{
				sortedSet.Add((int)((float)i * num3 + 0.5f));
			}
		}
		return sortedSet.Select((int num4) => (i: num4, curve[num4])).ToList();
	}

	public static float[] NotePitch(ReadOnlySpan<float> pitch, ReadOnlySpan<float> residual)
	{
		float[] array = new float[pitch.Length];
		for (int i = 0; i < array.Length; i++)
		{
			array[i] = pitch[i] - residual[i];
		}
		float[] array2 = ConstrainedSpline(KeyPoints(array));
		for (int j = 0; j < array.Length; j++)
		{
			array[j] = array2[j] - array[j] + array2[j];
		}
		return array;
	}

	public static List<(int lo, int hi)> NoteRanges(IReadOnlyList<V6Note> notes, IReadOnlyList<V6Phoneme> timed)
	{
		List<(int, int)> list = new List<(int, int)>();
		int i;
		for (i = 0; i < notes.Count; i++)
		{
			if (!notes[i].Rest)
			{
				List<V6Phoneme> list2 = timed.Where((V6Phoneme p) => p.Note == i).ToList();
				list.Add(((int)Math.Round(list2[0].Start * 172.265625, MidpointRounding.AwayFromZero), (int)Math.Round(list2[list2.Count - 1].End * 172.265625, MidpointRounding.AwayFromZero)));
			}
		}
		return list;
	}

	public static (int first, float[] cents) DirectPitch(V6PitchEdit edit)
	{
		SortedDictionary<long, double> sortedDictionary = new SortedDictionary<long, double>();
		for (int i = 0; i < edit.Ticks.Length; i++)
		{
			double num = (double)(Frame(Time(edit.Ticks[i])) * 256) / 44100.0;
			sortedDictionary[(long)Math.Floor((num - edit.OriginSeconds) / edit.TickSeconds + 0.5)] = edit.MidiCents[i];
		}
		long[] array = sortedDictionary.Keys.ToArray();
		double[] array2 = sortedDictionary.Values.ToArray();
		SortedDictionary<int, float> frames = new SortedDictionary<int, float>();
		double num2 = array2[0];
		Set(array[0], (float)num2);
		for (int j = 0; j + 1 < array.Length; j++)
		{
			for (long num3 = array[j] + 1; num3 <= array[j + 1]; num3++)
			{
				double num4 = array2[j] + (array2[j + 1] - array2[j]) * (double)(num3 - array[j]) / (double)(array[j + 1] - array[j]);
				if (!(Math.Abs(num4 - num2) < 1.0))
				{
					num2 = num4;
					Set(num3, (float)num4);
				}
			}
		}
		Set(array[^1] + 1, float.NaN);
		int num5 = frames.Keys.First();
		float[] array3 = new float[frames.Keys.Last() - num5 + 1];
		for (int k = 0; k < array3.Length; k++)
		{
			array3[k] = (frames.TryGetValue(num5 + k, out var value) ? value : array3[k - 1]);
		}
		return (first: num5, cents: array3);
		static int Frame(double time)
		{
			return (int)Math.Floor(Math.Round(time * 44100.0, MidpointRounding.AwayFromZero) / 256.0 + 0.5);
		}
		void Set(long tick, float cents)
		{
			frames[Frame(Time(tick))] = cents;
		}
		double Time(long tick)
		{
			return edit.OriginSeconds + (double)tick * edit.TickSeconds;
		}
	}

	public static float[] F0Curve(float[] pitch, float[] residual, IReadOnlyList<(int lo, int hi)> ranges, int frames, V6PitchEdit? edit = null)
	{
		float[] array = new float[frames];
		float[] array2 = new float[frames];
		Array.Fill(array, float.MinValue);
		Array.Fill(array2, float.MinValue);
		pitch.CopyTo(array, 0);
		residual.CopyTo(array2, 0);
		float[] array3 = Resample(array, Up);
		float[] array4 = Resample(array2, Up);
		float[] array5 = (float[])array3.Clone();
		foreach (var range in ranges)
		{
			int item = range.lo;
			int num = Math.Min(range.hi, array3.Length - 1);
			if (num - item + 1 > 1)
			{
				NotePitch(array3.AsSpan(item, num - item + 1), array4.AsSpan(item, num - item + 1)).CopyTo(array5, item);
			}
		}
		if (edit != null)
		{
			(int first, float[] cents) tuple = DirectPitch(edit);
			int item2 = tuple.first;
			float[] item3 = tuple.cents;
			for (int i = 0; i < item3.Length && item2 + i < array5.Length; i++)
			{
				if (!float.IsNaN(item3[i]))
				{
					array5[item2 + i] = item3[i] - 6900f;
				}
			}
		}
		float[] array6 = Resample(array5, Down);
		float[] array7 = new float[frames];
		Array.Fill(array7, float.MinValue);
		Array.Copy(array6, array7, Math.Min(frames, array6.Length));
		return array7;
	}
}
