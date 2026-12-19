using System;
using System.Collections.Generic;
using System.Linq;
using OpenUtau.Core.Render;

namespace OpenUtau.Core;

internal static class StdOfflinePitch
{
	internal sealed record Controls(double[] Gender, double[] Tension, double[] Breathiness);

	internal sealed record Analysis(float[] Samples, double[] F0, double[] Spectrum, double[] Aperiodicity, int FftSize)
	{
		public long ByteSize => Samples.LongLength * 4 + (F0.LongLength + Spectrum.LongLength + Aperiodicity.LongLength) * 8;
	}

	private const int SampleRate = 44100;

	private const int Hop = 441;

	private const double FrameMs = 10.0;

	private const double LeadMs = 120.0;

	private const int Stride = 4;

	private const double Rate = 11025.0;

	internal static double[] Target(RenderPhrase phrase)
	{
		int num = (int)Math.Ceiling((phrase.durationMs + 120.0) / 10.0) + 1;
		double[] array = new double[num];
		for (int i = 0; i < num; i++)
		{
			double ms = phrase.positionMs + (double)i * 10.0 - 120.0;
			double num2 = Math.Clamp((phrase.timeAxis.MsPosToNonExactTickPos(ms) - (double)phrase.position + (double)phrase.leading) / 5.0, 0.0, phrase.pitches.Length - 1);
			int num3 = (int)num2;
			int num4 = Math.Min(num3 + 1, phrase.pitches.Length - 1);
			double num5 = (double)phrase.pitches[num3] + (num2 - (double)num3) * (double)(phrase.pitches[num4] - phrase.pitches[num3]);
			array[i] = 440.0 * Math.Pow(2.0, (num5 - 6900.0) / 1200.0);
		}
		for (int j = 1; j < phrase.notes.Length; j++)
		{
			RenderNote renderNote = phrase.notes[j];
			RenderNote renderNote2 = phrase.notes[j - 1];
			if (renderNote2.end == renderNote.position && renderNote.lyric.TrimStart().StartsWith('+'))
			{
				double boundary = (renderNote.positionMs - phrase.positionMs + 120.0) / 10.0;
				int radius = Math.Min(4, (int)(Math.Min(renderNote2.durationMs, renderNote.durationMs) / 20.0));
				SmoothStep(array, boundary, radius, renderNote2.adjustedTone, renderNote.adjustedTone);
				if (!StdOfflineRenderer.HasSyllable(renderNote))
				{
					SmoothHold(array, boundary, radius);
				}
			}
		}
		return array;
	}

	private static void SmoothHold(double[] target, double boundary, int radius)
	{
		int num = (int)Math.Round(boundary);
		if (radius < 2 || num < radius || num + radius >= target.Length)
		{
			return;
		}
		double[] array = target.AsSpan(num - radius, 2 * radius + 1).ToArray();
		for (int i = 1; i < array.Length - 1; i++)
		{
			double num2 = 1.0 - (double)Math.Abs(i - radius) / (double)radius;
			double num3 = 0.0;
			double num4 = 0.0;
			for (int j = Math.Max(0, i - 3); j <= Math.Min(array.Length - 1, i + 3); j++)
			{
				double num5 = 4 - Math.Abs(i - j);
				num3 += num5 * Math.Log(array[j] / array[i]);
				num4 += num5;
			}
			target[num - radius + i] *= Math.Exp(num2 * num3 / num4);
		}
	}

	internal static void SmoothStep(double[] target, double boundary, int radius, double before, double after)
	{
		if (radius < 2 || Math.Abs(after - before) < 0.5)
		{
			return;
		}
		int num = (int)Math.Round(boundary);
		int num2 = num - radius;
		int num3 = num + radius;
		if (num2 < 0 || num3 >= target.Length)
		{
			return;
		}
		for (int i = num2; i <= num3; i++)
		{
			double num4 = 69.0 + 12.0 * Math.Log2(target[i] / 440.0);
			if (Math.Abs((double)i - boundary) <= 1.0)
			{
				if (num4 < Math.Min(before, after) - 0.05 || num4 > Math.Max(before, after) + 0.05)
				{
					return;
				}
			}
			else if (Math.Abs(num4 - (((double)i < boundary) ? before : after)) > 0.05)
			{
				return;
			}
		}
		for (int j = num2 + 1; j < num3; j++)
		{
			double num5 = (double)(j - num2) / (double)(num3 - num2);
			double y = num5 * num5 * (3.0 - 2.0 * num5);
			target[j] = target[num2] * Math.Pow(target[num3] / target[num2], y);
		}
	}

	internal static Controls BuildControls(RenderPhrase phrase, int count)
	{
		return new Controls(Sample(phrase, count, "gen", phrase.gender), Sample(phrase, count, "ten", phrase.tension), Sample(phrase, count, "bre", phrase.breathiness));
	}

	private static double[] Sample(RenderPhrase phrase, int count, string key, float[]? curve)
	{
		double[] array = new double[count];
		int i = 0;
		for (int j = 0; j < count; j++)
		{
			double num;
			for (num = phrase.positionMs + (double)j * 10.0 - 120.0; i + 1 < phrase.notes.Length && phrase.notes[i + 1].positionMs <= num; i++)
			{
			}
			double num2 = (phrase.notes[i].expressions.TryGetValue(key, out var value) ? value : 0f);
			if (curve != null && curve.Length > 0)
			{
				int num3 = Math.Clamp((int)Math.Round((phrase.timeAxis.MsPosToNonExactTickPos(num) - (double)phrase.position + (double)phrase.leading) / 5.0), 0, curve.Length - 1);
				num2 += (double)curve[num3];
			}
			array[j] = Math.Clamp(0.5 + num2 * 0.005, 0.0, 1.0);
		}
		return array;
	}

	internal static Analysis AnalyzeSource(float[] samples)
	{
		double[] array = Worldline.F0(samples, 44100, 10.0, 1) ?? throw new InvalidOperationException("Could not analyze pitch for SynthV STD.");
		if (!array.Any((double value) => value > 0.0))
		{
			return new Analysis(samples, array, Array.Empty<double>(), Array.Empty<double>(), 0);
		}
		Worldline.AnalysisConfig config = Worldline.InitAnalysisConfig(44100, 441, 2048);
		Worldline.WorldAnalysisF0InFlat(ref config, samples, array, out double[] spectrum, out double[] aperiodicity);
		return new Analysis(samples, array, spectrum, aperiodicity, config.fft_size);
	}

	internal static Analysis BlendHolds(Analysis source, int[] holds, Controls controls)
	{
		if (holds.Length == 0 || source.Spectrum.Length == 0)
		{
			return source;
		}
		int num = source.FftSize / 2 + 1;
		double[] array = (double[])source.Spectrum.Clone();
		double[] array2 = (double[])source.Aperiodicity.Clone();
		for (int i = 0; i < holds.Length; i++)
		{
			int num2 = (holds[i] + 220) / 441;
			int j;
			for (j = 0; j < 6 && num2 > j && num2 + j + 1 < Math.Min(source.F0.Length, controls.Gender.Length) && source.F0[num2 - j - 1] > 0.0 && source.F0[num2 + j + 1] > 0.0; j++)
			{
			}
			if (j < 2 || source.F0[num2] <= 0.0)
			{
				continue;
			}
			int left = num2 - j;
			int right = num2 + j;
			int k;
			for (k = left + 1; k < right; k++)
			{
				double t = (double)(k - left) / (double)(right - left);
				t *= t * (3.0 - 2.0 * t);
				for (int l = 0; l < num; l++)
				{
					Cross(array, num, l);
					Cross(array2, num, l);
				}
				Cross(controls.Gender, 1, 0);
				Cross(controls.Tension, 1, 0);
				Cross(controls.Breathiness, 1, 0);
				void Cross(double[] data, int stride, int num4)
				{
					double num3 = data[left * stride + num4];
					double num5 = data[right * stride + num4];
					data[k * stride + num4] = num3 + t * (num5 - num3);
				}
			}
		}
		return source with
		{
			Spectrum = array,
			Aperiodicity = array2
		};
	}

	internal static float[] Apply(Analysis source, double[] target, Controls controls)
	{
		float[] samples = source.Samples;
		if (source.Spectrum.Length == 0)
		{
			return samples;
		}
		double[] f0 = source.F0;
		double[] array = new double[f0.Length];
		for (int i = 0; i < f0.Length; i++)
		{
			if (f0[i] > 0.0)
			{
				array[i] = target[Math.Min(i, target.Length - 1)];
			}
		}
		double[] voicing = Enumerable.Repeat(1.0, f0.Length).ToArray();
		double[] rendered = Worldline.WorldSynthesis(array, source.Spectrum, isMgc: false, source.FftSize / 2 + 1, source.Aperiodicity, isBap: false, source.FftSize, 10.0, 44100, Fit(controls.Gender), Fit(controls.Tension), Fit(controls.Breathiness), voicing);
		return BlendVoiced(samples, rendered, f0);
		double[] Fit(double[] values)
		{
			return (from val in Enumerable.Range(0, f0.Length)
				select values[Math.Min(val, values.Length - 1)]).ToArray();
		}
	}

	internal static float[] BlendVoiced(float[] samples, double[] rendered, double[] f0)
	{
		float[] array = (float[])samples.Clone();
		int num = Math.Min(samples.Length, rendered.Length);
		double[] array2 = new double[f0.Length];
		for (int i = 0; i < f0.Length; i++)
		{
			int num2 = Math.Max(0, i * 441 - 220);
			int num3 = Math.Min(num, num2 + 441);
			double num4 = 0.0;
			double num5 = 0.0;
			for (int j = num2; j < num3; j++)
			{
				num4 += (double)samples[j] * (double)samples[j];
				num5 += rendered[j] * rendered[j];
			}
			array2[i] = Math.Min(1.0, Math.Sqrt(1.12 * num4 / Math.Max(1E-12, num5)));
		}
		for (int k = 0; k < num; k++)
		{
			int num6 = Math.Min((k + 220) / 441, f0.Length - 1);
			if (!(f0[num6] <= 0.0))
			{
				int num7 = k - num6 * 441;
				double num8 = 1.0;
				if (num6 == 0 || f0[num6 - 1] <= 0.0)
				{
					num8 = Math.Min(num8, (double)(num7 + 220) / 220.0);
				}
				if (num6 == f0.Length - 1 || f0[num6 + 1] <= 0.0)
				{
					num8 = Math.Min(num8, (double)(221 - num7) / 220.0);
				}
				if (!(num8 <= 0.0))
				{
					num8 *= num8 * (3.0 - 2.0 * num8);
					int num9 = Math.Min(k / 441, f0.Length - 1);
					int num10 = Math.Min(num9 + 1, f0.Length - 1);
					double num11 = array2[num9] + (array2[num10] - array2[num9]) * (double)(k % 441) / 441.0;
					array[k] = (float)((double)samples[k] + num8 * (rendered[k] * num11 - (double)samples[k]));
				}
			}
		}
		return array;
	}

	public static RenderPitchResult Analyze(RenderPhrase phrase, float[] samples, double leadMs)
	{
		List<float> list = new List<float>();
		List<float> list2 = new List<float>();
		List<bool> list3 = new List<bool>();
		double[] array = Target(phrase);
		RenderNote[] notes = phrase.notes;
		foreach (RenderNote obj in notes)
		{
			double num = obj.positionMs - phrase.positionMs;
			double num2 = obj.endMs - phrase.positionMs;
			for (double num3 = num; num3 < num2; num3 += 5.0)
			{
				int center = (int)Math.Round((num3 + leadMs) * 44.1);
				int num4 = Math.Clamp((int)Math.Round((num3 + leadMs) / 10.0), 0, array.Length - 1);
				float? num5 = Measure(samples, center, (float)(69.0 + 12.0 * Math.Log2(array[num4] / 440.0)));
				list.Add((float)(phrase.timeAxis.MsPosToNonExactTickPos(phrase.positionMs + num3) - (double)phrase.position));
				list2.Add(num5.GetValueOrDefault());
				list3.Add(num5.HasValue);
			}
		}
		return new RenderPitchResult
		{
			ticks = list.ToArray(),
			tones = list2.ToArray(),
			voiced = list3.ToArray()
		};
	}

	internal static float? Measure(float[] samples, int center, float expectedTone)
	{
		double num = 440.0 * Math.Pow(2.0, (expectedTone - 69f) / 12f);
		bool flag = !double.IsFinite(num);
		if (!flag)
		{
			bool flag2 = ((num < 40.0 || num > 2000.0) ? true : false);
			flag = flag2;
		}
		if (flag)
		{
			return null;
		}
		int num2 = (int)Math.Round(11025.0 / num);
		int num3 = Math.Max(2, (int)Math.Floor((double)num2 / 1.24));
		int num4 = (int)Math.Ceiling((double)num2 * 1.24);
		int width = Math.Max(100, 2 * num2);
		int start = center - width * 4 / 2;
		if (start < 0 || start + (width + num4) * 4 >= samples.Length)
		{
			return null;
		}
		double energy = 0.0;
		for (int i = 0; i < width; i++)
		{
			energy += samples[start + i * 4] * samples[start + i * 4];
		}
		if (energy / (double)width < 1E-06)
		{
			return null;
		}
		int num5 = num3;
		double num6 = -1.0;
		for (int j = num3; j <= num4; j++)
		{
			double num7 = Correlation(j);
			if (num7 > num6)
			{
				num5 = j;
				num6 = num7;
			}
		}
		if (num6 < 0.75 || num5 == num3 || num5 == num4)
		{
			return null;
		}
		double num8 = Correlation(num5 - 1);
		double num9 = Correlation(num5 + 1);
		double num10 = num8 - 2.0 * num6 + num9;
		double num11 = ((num10 < -1E-09) ? Math.Clamp((num8 - num9) / (2.0 * num10), -0.5, 0.5) : 0.0);
		return (float)(69.0 + 12.0 * Math.Log2(11025.0 / ((double)num5 + num11) / 440.0));
		double Correlation(int lag)
		{
			double num12 = 0.0;
			double num13 = 0.0;
			for (int k = 0; k < width; k++)
			{
				int num14 = start + k * 4;
				double num15 = samples[num14 + lag * 4];
				num12 += (double)samples[num14] * num15;
				num13 += num15 * num15;
			}
			if (!(num13 < 1E-10))
			{
				return num12 / Math.Sqrt(energy * num13);
			}
			return 0.0;
		}
	}
}
