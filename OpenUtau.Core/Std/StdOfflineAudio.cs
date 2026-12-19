using System;
using System.Collections.Generic;
using System.Linq;
using OpenUtau.Core.Render;

namespace OpenUtau.Core;

internal static class StdOfflineAudio
{
	internal readonly record struct TimingPoint(int Source, int Destination);

	private const int SampleRate = 44100;

	private const int Hop = 441;

	private static int Sample(double seconds)
	{
		return (int)Math.Round(seconds * 44100.0);
	}

	internal static TimingPoint[] Timing(RenderPhrase phrase, IReadOnlyList<StdCreatorImage.Note> notes, double leadMs)
	{
		if (!phrase.phones.Any((RenderPhone phone) => phone.positionEdited))
		{
			return Array.Empty<TimingPoint>();
		}
		SortedDictionary<int, int> sortedDictionary = new SortedDictionary<int, int> { [0] = 0 };
		foreach (StdCreatorImage.Note note in notes)
		{
			sortedDictionary[Sample(note.start)] = Sample(note.start);
			sortedDictionary[Sample(note.start + note.duration)] = Sample(note.start + note.duration);
		}
		RenderPhone[] phones = phrase.phones;
		foreach (RenderPhone renderPhone in phones)
		{
			int num2 = Sample((renderPhone.originalPositionMs - phrase.positionMs + leadMs) / 1000.0);
			if (num2 > 0)
			{
				if (renderPhone.positionEdited)
				{
					sortedDictionary[num2] = Sample((renderPhone.positionMs - phrase.positionMs + leadMs) / 1000.0);
				}
				else
				{
					sortedDictionary.TryAdd(num2, num2);
				}
			}
		}
		TimingPoint[] array = sortedDictionary.Select((KeyValuePair<int, int> p) => new TimingPoint(p.Key, p.Value)).ToArray();
		for (int num3 = 1; num3 + 1 < array.Length; num3++)
		{
			TimingPoint timingPoint = array[num3];
			int min = array[num3 - 1].Destination + 1;
			int max = array[num3 + 1].Source - 1;
			array[num3] = timingPoint with
			{
				Destination = Math.Clamp(timingPoint.Destination, min, max)
			};
		}
		array[array.Length - 1] = array[^1] with
		{
			Destination = array[^1].Source
		};
		if (!array.Any((TimingPoint point) => point.Source != point.Destination))
		{
			return Array.Empty<TimingPoint>();
		}
		return array;
	}

	internal static StdOfflinePitch.Analysis Warp(StdOfflinePitch.Analysis source, TimingPoint[] points)
	{
		if (points.Length == 0)
		{
			return source;
		}
		float[] array = new float[source.Samples.Length];
		int index = 0;
		for (int i = 0; i < array.Length; i++)
		{
			double num = Math.Clamp(SourcePosition(i, ref index), 0.0, array.Length - 1);
			int num2 = (int)num;
			int num3 = Math.Min(num2 + 1, array.Length - 1);
			array[i] = source.Samples[num2] + (float)(num - (double)num2) * (source.Samples[num3] - source.Samples[num2]);
		}
		if (source.Spectrum.Length == 0)
		{
			return source with
			{
				Samples = array
			};
		}
		double[] array2 = new double[source.F0.Length];
		double[] array3 = new double[source.Spectrum.Length];
		double[] array4 = new double[source.Aperiodicity.Length];
		int num4 = source.FftSize / 2 + 1;
		index = 0;
		for (int j = 0; j < array2.Length; j++)
		{
			int num5 = Math.Clamp((int)Math.Round(SourcePosition(j * 441, ref index) / 441.0), 0, array2.Length - 1);
			array2[j] = source.F0[num5];
			Array.Copy(source.Spectrum, num5 * num4, array3, j * num4, num4);
			Array.Copy(source.Aperiodicity, num5 * num4, array4, j * num4, num4);
		}
		return new StdOfflinePitch.Analysis(array, array2, array3, array4, source.FftSize);
		double SourcePosition(int destination, ref int reference)
		{
			while (reference + 1 < points.Length && destination > points[reference + 1].Destination)
			{
				reference++;
			}
			if (reference + 1 == points.Length)
			{
				return destination;
			}
			TimingPoint timingPoint = points[reference];
			TimingPoint timingPoint2 = points[reference + 1];
			double num6 = (double)(destination - timingPoint.Destination) / (double)(timingPoint2.Destination - timingPoint.Destination);
			return (double)timingPoint.Source + num6 * (double)(timingPoint2.Source - timingPoint.Source);
		}
	}

	internal static void SmoothHoldLevel(float[] audio, int center)
	{
		if (center < 3528 || center + 3528 > audio.Length)
		{
			return;
		}
		double num = Power(center - 3528, 1764);
		double num2 = Power(center + 1764, 1764);
		if (Math.Min(num, num2) < 1E-06)
		{
			return;
		}
		double num3 = 1.0;
		for (int i = -7; i <= 8; i++)
		{
			int num4 = center + i * 441;
			double val = Power(Math.Min(num4 - 441, audio.Length - 882), 882);
			double num5 = Math.Clamp(Math.Sqrt((num + (num2 - num) * (double)Smooth((float)(i + 8) / 16f)) / Math.Max(1E-12, val)), 0.6, 1.0);
			num5 = 1.0 + (num5 - 1.0) * (double)Smooth(1f - (float)Math.Abs(i) / 8f);
			for (int j = 0; j < 441; j++)
			{
				audio[num4 - 441 + j] *= (float)(num3 + (num5 - num3) * (double)j / 441.0);
			}
			num3 = num5;
		}
		double Power(int start, int count)
		{
			double num6 = 0.0;
			for (int k = start; k < start + count; k++)
			{
				num6 += (double)audio[k] * (double)audio[k];
			}
			return num6 / (double)count;
		}
	}

	internal static void ShapeOutput(float[] audio, IReadOnlyList<StdCreatorImage.Note> notes)
	{
		int num = 0;
		int num2 = 0;
		foreach (StdCreatorImage.Note note in notes)
		{
			int num3 = Math.Clamp(Sample(note.start), 0, audio.Length);
			int val = Math.Clamp(Sample(note.start + note.duration), num3, audio.Length);
			if (num3 > num)
			{
				FadeGap(num2, num3, num == 0);
			}
			num = Math.Max(num, val);
			num2 = num;
		}
		FadeGap(num2, audio.Length, beforeFirst: false, afterLast: true);
		float[] array = new float[(audio.Length + 220 - 1) / 220 + 1];
		for (int i = 0; i + 1 < array.Length; i++)
		{
			float num4 = 0f;
			for (int j = i * 220; j < Math.Min(audio.Length, (i + 1) * 220); j++)
			{
				num4 = Math.Max(num4, Math.Abs(audio[j]));
			}
			array[i] = ((num4 <= 0.42f) ? 1f : (Math.Min(0.9f, 0.42f + (num4 - 0.42f) / 3f) / num4));
		}
		array[^1] = 1f;
		float val2 = 1f;
		for (int k = 0; k + 1 < array.Length; k++)
		{
			float num5 = Math.Min(val2, array[k]);
			float num6 = Math.Min(array[k], array[k + 1]);
			for (int l = k * 220; l < Math.Min(audio.Length, (k + 1) * 220); l++)
			{
				audio[l] *= num5 + (num6 - num5) * (float)(l % 220) / 220f;
			}
			val2 = array[k];
		}
		void FadeGap(int from, int to, bool beforeFirst = false, bool afterLast = false)
		{
			int num7 = to - from;
			if (num7 > 0)
			{
				int num8 = ((!beforeFirst) ? Math.Min(Sample(0.025), num7 / 3) : 0);
				int num9 = ((!afterLast) ? Math.Min(Sample(0.042), num7 / 3) : 0);
				for (int m = 0; m < num8; m++)
				{
					audio[from + m] *= Smooth(1f - ((float)m + 1f) / (float)num8);
				}
				Array.Clear(audio, from + num8, num7 - num8 - num9);
				for (int n = 0; n < num9; n++)
				{
					audio[to - num9 + n] *= Smooth((float)n / (float)num9);
				}
			}
		}
	}

	private static float Smooth(float value)
	{
		return value * value * (3f - 2f * value);
	}
}
