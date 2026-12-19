using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OpenUtau.Classic.Hifisampler;
using OpenUtau.Core.DiffSinger;

namespace OpenUtau.Core.V6;

public static class V6FeatureVocoder
{
	private sealed class Analysis
	{
		public readonly int SampleRate;

		private readonly int nfft;

		private readonly int hop;

		private readonly float[][] basis;

		private readonly (int start, int end)[] bands;

		private readonly double windowPower;

		private readonly double[] lobe;

		private int Bins => nfft / 2 + 1;

		private double BinHz => (double)SampleRate / (double)nfft;

		public Analysis(int sampleRate, int nfft, int hop, float[][] basis)
		{
			SampleRate = sampleRate;
			this.nfft = nfft;
			this.hop = hop;
			this.basis = basis;
			bands = basis.Select((float[] row) => (Array.FindIndex(row, (float w) => w != 0f), Array.FindLastIndex(row, (float w) => w != 0f) + 1)).ToArray();
			double[] array = (from n in Enumerable.Range(0, nfft)
				select 0.5 - 0.5 * Math.Cos(Math.PI * 2.0 * (double)n / (double)nfft)).ToArray();
			windowPower = array.Sum((double w) => w * w);
			lobe = new double[801];
			for (int num = 0; num < lobe.Length; num++)
			{
				double num2 = (double)(num - 400) / 100.0;
				double num3 = 0.0;
				double num4 = 0.0;
				for (int num5 = 0; num5 < nfft; num5++)
				{
					double num6 = Math.PI * -2.0 * num2 * (double)num5 / (double)nfft;
					num3 += array[num5] * Math.Cos(num6);
					num4 += array[num5] * Math.Sin(num6);
				}
				lobe[num] = num3 * num3 + num4 * num4;
			}
		}

		public double FrameTime(int m)
		{
			return ((double)(m * hop) + (double)hop / 2.0) / (double)SampleRate;
		}

		public float[] HarmonicPower(V6DecoderFrame frame)
		{
			float[] array = new float[Bins];
			double num = 440.0 * Math.Pow(2.0, (double)frame.Level / 1200.0);
			for (int i = 1; i <= frame.Harmonics.Length && (double)i * num < 15000.0; i++)
			{
				double num2 = frame.Harmonics[i - 1];
				if (num2 <= 0.0)
				{
					continue;
				}
				double num3 = (double)i * num / BinHz;
				for (int j = Math.Max(0, (int)num3 - 4); j <= Math.Min(Bins - 1, (int)num3 + 4 + 1); j++)
				{
					double num4 = ((double)j - num3 + 4.0) * 100.0;
					if (!(num4 < 0.0) && !(num4 > (double)(lobe.Length - 1)))
					{
						array[j] += (float)(num2 * num2 / 4.0 * lobe[(int)Math.Round(num4)]);
					}
				}
			}
			return array;
		}

		public float[] NoisePower(V6DecoderFrame frame)
		{
			float[] array = new float[Bins];
			double num = (double)frame.SampleRate / (2.0 * (double)(frame.Noise.Length - 1));
			for (int i = 0; i < Bins && (double)i * BinHz <= 15000.0; i++)
			{
				double num2 = (double)i * BinHz / num;
				int num3 = Math.Min((int)num2, frame.Noise.Length - 2);
				double num4 = (double)frame.Noise[num3] + (num2 - (double)num3) * (double)(frame.Noise[num3 + 1] - frame.Noise[num3]);
				array[i] = (float)(Math.Pow(10.0, num4 / 10.0) * windowPower * (double)SampleRate / (double)frame.SampleRate);
			}
			return array;
		}

		public float[]?[] Mel(int count, double[] times, float[][] power, bool requireCoverage = false)
		{
			int[] array = (from i in Enumerable.Range(0, times.Length)
				orderby times[i]
				select i).ToArray();
			double[] array2 = array.Select((int i) => times[i]).ToArray();
			double num = array2[0];
			double num2 = array2[^1];
			double num3 = (double)nfft / 2.0 / (double)SampleRate;
			float[][] array3 = new float[count][];
			double[] array4 = new double[Bins];
			double[] array5 = new double[Bins];
			for (int num4 = 0; num4 < count; num4++)
			{
				double num5 = FrameTime(num4);
				if (requireCoverage && (num5 - num3 < num || num5 + num3 > num2))
				{
					continue;
				}
				Array.Clear(array4);
				double num6 = 0.0;
				int num7 = Array.BinarySearch(array2, num5 - num3);
				for (num7 = ((num7 < 0) ? (~num7) : num7); num7 < array2.Length && array2[num7] < num5 + num3; num7++)
				{
					double num8 = 0.5 - 0.5 * Math.Cos(Math.PI * 2.0 * ((array2[num7] - num5) * (double)SampleRate + (double)nfft / 2.0) / (double)nfft);
					num8 *= num8;
					float[] array6 = power[array[num7]];
					for (int num9 = 0; num9 < Bins; num9++)
					{
						array4[num9] += num8 * (double)array6[num9];
					}
					num6 += num8;
				}
				for (int num10 = 0; num10 < Bins; num10++)
				{
					array5[num10] = ((num6 > 0.0) ? Math.Sqrt(array4[num10] / num6) : 0.0);
				}
				float[] array7 = new float[basis.Length];
				for (int num11 = 0; num11 < basis.Length; num11++)
				{
					double num12 = 0.0;
					for (int num13 = bands[num11].start; num13 < bands[num11].end; num13++)
					{
						num12 += (double)basis[num11][num13] * array5[num13];
					}
					array7[num11] = MathF.Log(Math.Max((float)num12, 1E-05f));
				}
				array3[num4] = array7;
			}
			return array3;
		}
	}

	public const double VoicedNoiseDb = -6.0;

	private const double FrameSeconds = 0.005;

	private const double GridOriginSeconds = -0.04;

	private const double MaxHz = 15000.0;

	private const float MelFloor = 1E-05f;

	private const int LobeBins = 4;

	private const int LobeSteps = 100;

	public static V6DecoderFrame[] Read(string path)
	{
		using BinaryReader binaryReader = new BinaryReader(File.OpenRead(path));
		if (!((ReadOnlySpan<byte>)binaryReader.ReadBytes(4).AsSpan()).SequenceEqual("V6F1"u8))
		{
			throw new InvalidDataException("Not a V6 decoder frame file.");
		}
		List<V6DecoderFrame> list = new List<V6DecoderFrame>();
		while (binaryReader.BaseStream.Position < binaryReader.BaseStream.Length)
		{
			int index = binaryReader.ReadInt32();
			float level = binaryReader.ReadSingle();
			float noiseDb = binaryReader.ReadSingle();
			float sampleRate = binaryReader.ReadSingle();
			float[] harmonics = ReadFloats(binaryReader);
			float[] noise = ReadFloats(binaryReader);
			list.Add(new V6DecoderFrame(index, level, noiseDb, sampleRate, harmonics, noise));
		}
		if (list.Count == 0)
		{
			throw new InvalidDataException("V6 decoder frame file is empty.");
		}
		return list.ToArray();
	}

	private static float[] ReadFloats(BinaryReader reader)
	{
		float[] array = new float[reader.ReadInt32()];
		for (int i = 0; i < array.Length; i++)
		{
			array[i] = reader.ReadSingle();
		}
		return array;
	}

	public static float[] Render(float[] audio, V6DecoderFrame[] frames)
	{
		HifiVocoder instance = HifiVocoder.Instance;
		DsVocoderConfig config = instance.Config;
		if (config.sample_rate != 44100 || config.win_size != config.fft_size || config.mel_base != "e" || config.mel_scale != "slaney")
		{
			throw new InvalidDataException("pc_nsf_hifigan_44.1k_hop512_128bin_2025.02 has an unexpected mel configuration.");
		}
		Analysis analysis = new Analysis(config.sample_rate, config.fft_size, config.hop_size, HifiMelBasis.Get(config.sample_rate, config.fft_size, config.num_mel_bins, config.mel_fmin, config.mel_fmax));
		float[][] array = new HifiMelSpectrogram(config.sample_rate, config.fft_size, config.win_size, config.hop_size, config.mel_fmin, config.mel_fmax, config.num_mel_bins).Compute(audio, 0.0);
		float[][] array2 = array;
		for (int i = 0; i < array2.Length; i++)
		{
			Log(array2[i]);
		}
		float[][] harmonic = frames.Select(analysis.HarmonicPower).ToArray();
		float[][] noise = frames.Select(analysis.NoisePower).ToArray();
		double[] times = new double[frames.Length];
		foreach (var item3 in Segments(frames))
		{
			int item = item3.start;
			int item2 = item3.end;
			float[][] power = (from num3 in Enumerable.Range(item, item2 - item)
				select Sum(harmonic[num3], noise[num3])).ToArray();
			double num = Align(analysis, audio, array, frames, item, item2, power);
			for (int num2 = item; num2 < item2; num2++)
			{
				times[num2] = num + (double)(frames[num2].Index - frames[item].Index) * 0.005;
			}
		}
		float[] voicedGain = frames.Select((V6DecoderFrame frame) => (float)Math.Pow(10.0, -6.0 * Voicing(frame) / 10.0)).ToArray();
		float[][] array3 = (from row in analysis.Mel(array.Length, times, (from num3 in Enumerable.Range(0, frames.Length)
				select Sum(harmonic[num3], noise[num3], voicedGain[num3])).ToArray())
			select (row)).ToArray();
		MatchV6Envelope(array3, array);
		int[] source = (from num3 in Enumerable.Range(0, frames.Length)
			orderby times[num3]
			select num3).ToArray();
		double[] f0Times = source.Select((int num3) => times[num3]).ToArray();
		double[] f0Values = source.Select((int num3) => 440.0 * Math.Pow(2.0, (double)frames[num3].Level / 1200.0)).ToArray();
		double[] f = (from m in Enumerable.Range(0, array3.Length)
			select Interpolate(f0Times, f0Values, analysis.FrameTime(m))).ToArray();
		float[] array4 = instance.Synthesize(array3, f);
		Array.Resize(ref array4, audio.Length);
		return array4;
	}

	private static double Voicing(V6DecoderFrame frame)
	{
		return Math.Clamp((0f - frame.NoiseDb - 10f) / 15f, 0f, 1f);
	}

	private static IEnumerable<(int start, int end)> Segments(V6DecoderFrame[] frames)
	{
		int item = 0;
		for (int i = 1; i <= frames.Length; i++)
		{
			if (i == frames.Length || frames[i].Index != frames[i - 1].Index + 1)
			{
				yield return (start: item, end: i);
				item = i;
			}
		}
	}

	private static double Align(Analysis analysis, float[] audio, float[][] audioMel, V6DecoderFrame[] frames, int start, int end, float[][] power)
	{
		int[] array = (from i in Enumerable.Range(start, end - start)
			select frames[i].Index - frames[start].Index).ToArray();
		double[] array2 = power.Select((float[] p) => Math.Log((double)p.Sum() + 1E-20)).ToArray();
		double[] source = array.Select((int step) => (double)step * 0.005).ToArray();
		int num = -array[^1];
		int num2 = (int)((double)audio.Length / (double)analysis.SampleRate / 0.005);
		double[] array3 = new double[audio.Length + 1];
		for (int num3 = 0; num3 < audio.Length; num3++)
		{
			array3[num3 + 1] = array3[num3] + (double)(audio[num3] * audio[num3]);
		}
		double[] array4 = new double[num2 + array[^1] - num + 1];
		for (int num4 = 0; num4 < array4.Length; num4++)
		{
			int num5 = (int)Math.Round((-0.04 + (double)(num4 + num) * 0.005) * (double)analysis.SampleRate);
			int num6 = Math.Clamp(num5 - 512, 0, audio.Length);
			int num7 = Math.Clamp(num5 + 512, 0, audio.Length);
			double num8 = ((num7 > num6) ? ((array3[num7] - array3[num6]) / (double)(num7 - num6)) : 0.0);
			array4[num4] = ((num8 > 1E-07) ? Math.Log(num8) : double.NaN);
		}
		int num9 = 0;
		double num10 = double.NegativeInfinity;
		List<double> list = new List<double>();
		List<double> list2 = new List<double>();
		for (int num11 = num; num11 <= num2; num11++)
		{
			list.Clear();
			list2.Clear();
			for (int num12 = 0; num12 < array.Length; num12++)
			{
				double num13 = array4[num11 + array[num12] - num];
				if (!double.IsNaN(num13))
				{
					list.Add(num13);
					list2.Add(array2[num12]);
				}
			}
			if (list.Count >= 10)
			{
				double num14 = Correlation(list, list2);
				if (num14 > num10)
				{
					num10 = num14;
					num9 = num11;
				}
			}
		}
		if (double.IsNegativeInfinity(num10))
		{
			return -0.04;
		}
		double result = -0.04 + (double)num9 * 0.005;
		double num15 = double.PositiveInfinity;
		for (int num16 = num9 - 2; num16 <= num9 + 2; num16++)
		{
			double origin = -0.04 + (double)num16 * 0.005;
			float[][] array5 = analysis.Mel(audioMel.Length, source.Select((double o) => origin + o).ToArray(), power, requireCoverage: true);
			double num17 = 0.0;
			int num18 = 0;
			for (int num19 = 0; num19 < array5.Length; num19++)
			{
				float[] array6 = array5[num19];
				if (array6 != null && !(audioMel[num19].Max() < -6f))
				{
					for (int num20 = 0; num20 < array6.Length; num20++)
					{
						num17 += (double)Math.Abs(array6[num20] - audioMel[num19][num20]);
					}
					num18++;
				}
			}
			if (num18 > 0 && num17 / (double)num18 < num15)
			{
				num15 = num17 / (double)num18;
				result = origin;
			}
		}
		return result;
	}

	private static void MatchV6Envelope(float[][] mel, float[][] audioMel)
	{
		float val = MathF.Log(1E-05f);
		for (int i = 0; i < mel.Length; i++)
		{
			double num = BroadbandLog(audioMel[i]) - BroadbandLog(mel[i]);
			if (num > 1.0)
			{
				audioMel[i].CopyTo(mel[i], 0);
			}
			else if (num < -0.3)
			{
				for (int j = 0; j < mel[i].Length; j++)
				{
					mel[i][j] = Math.Max(val, mel[i][j] + (float)num);
				}
			}
		}
	}

	private static double BroadbandLog(float[] mel)
	{
		double num = 0.0;
		for (int i = 8; i < 110; i++)
		{
			num += Math.Exp(mel[i]);
		}
		return Math.Log(num);
	}

	private static float[] Sum(float[] harmonic, float[] noise, float noiseGain = 1f)
	{
		float[] array = new float[harmonic.Length];
		for (int i = 0; i < array.Length; i++)
		{
			array[i] = harmonic[i] + noiseGain * noise[i];
		}
		return array;
	}

	private static void Log(float[] row)
	{
		for (int i = 0; i < row.Length; i++)
		{
			row[i] = MathF.Log(Math.Max(row[i], 1E-05f));
		}
	}

	private static double Correlation(List<double> a, List<double> b)
	{
		double num = a.Average();
		double num2 = b.Average();
		double num3 = 0.0;
		double num4 = 0.0;
		double num5 = 0.0;
		for (int i = 0; i < a.Count; i++)
		{
			num3 += (a[i] - num) * (b[i] - num2);
			num4 += (a[i] - num) * (a[i] - num);
			num5 += (b[i] - num2) * (b[i] - num2);
		}
		if (!(num4 > 0.0) || !(num5 > 0.0))
		{
			return double.NegativeInfinity;
		}
		return num3 / Math.Sqrt(num4 * num5);
	}

	private static double Interpolate(double[] x, double[] y, double t)
	{
		int num = Array.BinarySearch(x, t);
		if (num >= 0)
		{
			return y[num];
		}
		num = ~num;
		if (num == 0)
		{
			return y[0];
		}
		if (num == x.Length)
		{
			return y[^1];
		}
		double num2 = (t - x[num - 1]) / (x[num] - x[num - 1]);
		return y[num - 1] + num2 * (y[num] - y[num - 1]);
	}
}
