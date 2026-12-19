using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text.Json;
using FftFlat;

namespace OpenUtau.Core.V6.Synthesis;

public sealed class FrameSynth
{
	private const int Hop = 160;

	private const int Warmup = 77;

	private const int FeatureDelay = 2;

	private const int DecodeDelay = 6;

	private const int Mask = 1048575;

	private const string FrontendKey = "a4ba655a061e6151f80574e6088492a0";

	private const string AnalysisKey = "a6d8c9aaef6372d25b26a8d1924776aa";

	private const string RangeKey = "7a90c360132d8ebf6f4d4a6f7a002ba6";

	private const string Bands = "81580c0610f9cab4a99e1254028175e6";

	private const string LowKey = "597abe5c91fad4df0ac43693d3c1dffe";

	private const string HighKey = "11752ac1d5abcf1d58c585e0e02aee8c";

	private const string WarpKey = "de62ed5a302c6d0248b600effc6919eb";

	private const string WindowKey = "23d0c1bc1cc7a4017306e8ec01cc5286";

	private const string HannWindow = "b8421b2df71c2003122543a863983ff6";

	private readonly GatedStack controls;

	private readonly CausalStack bf8;

	private readonly ArInput ar;

	private readonly FrameDecoder decoder;

	private readonly float[] edges80;

	private readonly int speaker;

	private readonly Xorshift128 jitter = new Xorshift128();

	private readonly Lanes32 noiseRng = new Lanes32();

	private readonly HarmonicRing ring = new HarmonicRing();

	private readonly float[] window = new float[320];

	private readonly float[] analysisWindow = new float[1024];

	private readonly float[] harmOut = new float[1048576];

	private readonly float[] noiseOut = new float[1048576];

	private readonly (int start, float[] segment)?[][] ola = new (int, float[])?[3][]
	{
		new (int, float[])?[2],
		new (int, float[])?[2],
		new (int, float[])?[2]
	};

	private readonly RealFourierTransform analysisFft = new RealFourierTransform(1024);

	private readonly double[] analysisBuffer = new double[1026];

	private readonly double[] warpedBins = new double[513];

	private float warpedAlpha = float.NaN;

	public FrameSynth(JsonElement model, int speaker)
	{
		//IL_008e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0098: Expected Obj, but got Unknown
		this.speaker = speaker;
		controls = new GatedStack(model.GetProperty("ab464905e3eb532d4ba956c7464f5773"), 36, 128, 128);
		bf8 = new CausalStack(model.GetProperty("6b46ed7b862f0e89a13164f3f8658380"));
		JsonElement property = model.GetProperty("7a90c360132d8ebf6f4d4a6f7a002ba6");
		float[][] minima = property[0].EnumerateArray().Select(V6ModelFile.Floats).ToArray();
		float[][] maxima = property[1].EnumerateArray().Select(V6ModelFile.Floats).ToArray();
		JsonElement[] array = model.GetProperty("a6d8c9aaef6372d25b26a8d1924776aa").EnumerateArray().ToArray();
		JsonElement property2 = model.GetProperty("a4ba655a061e6151f80574e6088492a0");
		ar = new ArInput(maxima, minima, model.GetProperty("2e24c75e83acd7307571ebfcf965cb26").GetProperty("75ffe1f947489bf0c52a4fb6a0c27ee7").GetSingle());
		decoder = new FrameDecoder(property2.GetProperty("cc02b901802a2dab4ad6a87db7381441").GetInt32(), property2.GetProperty("cfbf47bb45b089531ff1876a3672d224").GetInt32(), property2.GetProperty("ccd641e3a663fb48b75f0a3b54bd3235").GetInt32(), property2.GetProperty("b378321d3911b8fa49ea0e7fb52b043c").GetSingle(), property2.GetProperty("01e3713136ef99dd5282f837d41d0d27").GetSingle(), property2.GetProperty("b76820dc488f421fd0cf6ae6a280ecc1").GetSingle(), Edges(array[0]), Hann(array[0]), property2.GetProperty("08626dfefe919f108fb4ba6002db1b23").GetBoolean());
		edges80 = Edges(array[1]);
		for (int i = 0; i < 320; i++)
		{
			window[i] = (float)(0.5 - 0.5 * Math.Cos(Math.PI * 2.0 * (double)i / 320.0));
		}
		float num = 0f;
		for (int j = 0; j < 1024; j++)
		{
			analysisWindow[j] = (float)(0.5 - 0.5 * Math.Cos(Math.PI * 2.0 * (double)j / 1024.0));
			num += analysisWindow[j];
		}
		for (int k = 0; k < 1024; k++)
		{
			analysisWindow[k] /= num * 0.5f;
		}
	}

	private static bool Hann(JsonElement config)
	{
		return config.GetProperty("23d0c1bc1cc7a4017306e8ec01cc5286").GetString() == "b8421b2df71c2003122543a863983ff6";
	}

	public static float[] Edges(JsonElement config)
	{
		bool flag = config.TryGetProperty("de62ed5a302c6d0248b600effc6919eb", out var value) && value.ValueKind == JsonValueKind.Number;
		return Edges(config.GetProperty("81580c0610f9cab4a99e1254028175e6").GetInt32(), config.GetProperty("597abe5c91fad4df0ac43693d3c1dffe").GetSingle(), config.GetProperty("11752ac1d5abcf1d58c585e0e02aee8c").GetSingle(), flag ? new float?(value.GetSingle()) : ((float?)null));
	}

	public static float[] Edges(int bands, float low, float high, float? warpAlpha)
	{
		bool allpass = warpAlpha.HasValue;
		float alpha = warpAlpha.GetValueOrDefault();
		float lo = Forward(low);
		float hi = Forward(high);
		return (from i in Enumerable.Range(0, bands + 2)
			select Inverse((float)i * (hi - lo) / (float)(bands + 1) + lo)).ToArray();
		float Forward(float f)
		{
			if (allpass)
			{
				float num = f * ((float)Math.PI * 2f) / 32000f;
				float num2 = MathF.Atan(MathF.Sin(num) * alpha / (1f - MathF.Cos(num) * alpha));
				return (num2 + num2 + num) / (float)Math.PI;
			}
			if (!(f < 1000f))
			{
				return MathF.Log(f / 1000f) / (MathF.Log(6.4f) / 27f) + 15.000001f;
			}
			return (f - 0f) / 66.666664f;
		}
		float Inverse(float m)
		{
			if (allpass)
			{
				float num = m * (float)Math.PI;
				float num2 = MathF.Atan(MathF.Sin(num) * (0f - alpha) / (1f - MathF.Cos(num) * (0f - alpha)));
				return (num2 + num2 + num) * 32000f * 0.5f / (float)Math.PI;
			}
			if (!(m < 15.000001f))
			{
				return MathF.Exp(MathF.Log(6.4f) / 27f * (m - 15.000001f)) * 1000f;
			}
			return m * 66.666664f + 0f;
		}
	}

	private static float PitchNorm(float cents)
	{
		return (float)((Math.Clamp(cents, -4800.0, 3600.0) - -4800.0) * 2.0 / 7800.0 - 1.0);
	}

	private static float PitchRingValue(V6Frame initial, IReadOnlyList<V6Frame> frames, int k)
	{
		int num = k * 160 - 320;
		if (num < 0)
		{
			return initial.F0;
		}
		int num2 = num / 160;
		int num3 = num % 160;
		V6Frame v6Frame = ((num2 == 0) ? initial : frames[num2 - 1]);
		return (frames[num2].F0 - v6Frame.F0) * ((float)num3 / 160f) + v6Frame.F0;
	}

	private static float Interpolate(V6Frame prev, V6Frame cur, int s)
	{
		return (cur.F0 - prev.F0) * ((float)s / 160f) + prev.F0;
	}

	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	public (float[] harmonic, float[] noise) Run(IReadOnlyList<V6Frame> frames)
	{
		int count = frames.Count;
		V6Frame v6Frame = frames[0] with
		{
			Control = 0f
		};
		float[] array = new float[(77 + count) * 36];
		for (int i = 0; i < 77; i++)
		{
			Array.Copy(v6Frame.Vec, 7, array, i * 36, 32);
		}
		List<float[]> list = new List<float[]>
		{
			new float[40],
			new float[40]
		};
		float[] array2 = new float[count];
		V6Frame v6Frame2 = v6Frame;
		for (int j = 0; j < count; j++)
		{
			list.Add(v6Frame2.Vec[7..]);
			float[] sourceArray = list[list.Count - 3];
			float num = PitchRingValue(v6Frame, frames, j);
			int num2 = (77 + j) * 36;
			Array.Copy(sourceArray, 0, array, num2, 32);
			array[num2 + 32] = PitchNorm(num);
			array[num2 + 33] = 1f;
			array[num2 + 35] = Math.Clamp(v6Frame2.Control, -1.5f, 1.5f);
			array2[j] = num;
			v6Frame2 = frames[j];
		}
		float[] array3 = controls.Run(array, 77 + count);
		float[] source = Enumerable.Repeat(-140f, 96).ToArray();
		for (int k = 0; k < 77; k++)
		{
			bf8.Step(ar.Run(source), array3.AsSpan(k * 128, 128), speaker);
		}
		float[] array4 = new float[count * 160];
		float[] array5 = new float[count * 160];
		v6Frame2 = v6Frame;
		for (int l = 0; l < count; l++)
		{
			V6Frame v6Frame3 = frames[l];
			int num3 = l * 160;
			for (int m = 0; m < 160; m++)
			{
				int num4 = num3 + m;
				float num5 = Interpolate(v6Frame2, v6Frame3, m);
				float num6 = Math.Clamp((float)jitter.Gauss(), -2f, 2f);
				float fHz = MathF.Pow(2f, (num6 + num5) / 1200f) * 440f;
				ring.Advance(num4, fHz);
				if (m == 0)
				{
					Frame(num4, array3.AsSpan((77 + l) * 128, 128), source, (l >= 6) ? array2[l - 6] : 0f, num4 - 1280, speaker);
					Analyse(num4, source, v6Frame3.Alpha);
				}
				array4[num4] = harmOut[(num4 - 160) & 0xFFFFF];
				array5[num4] = noiseOut[(num4 - 160) & 0xFFFFF];
			}
			Fade(array4.AsSpan(num3, 160), array5.AsSpan(num3, 160), v6Frame2.Vec);
			v6Frame2 = v6Frame3;
		}
		return (harmonic: array4, noise: array5);
	}

	private void Push(int which, int start, float[] segment)
	{
		ola[which][(start / 160) & 1] = (start, segment);
	}

	private float Pop(int which, int t)
	{
		float num = 0f;
		(int, float[])?[] array = ola[which];
		for (int i = 0; i < array.Length; i++)
		{
			(int, float[])? tuple = array[i];
			if (tuple.HasValue)
			{
				(int, float[]) valueOrDefault = tuple.GetValueOrDefault();
				if (t - valueOrDefault.Item1 >= 0 && t - valueOrDefault.Item1 < valueOrDefault.Item2.Length)
				{
					num += valueOrDefault.Item2[t - valueOrDefault.Item1];
				}
			}
		}
		return num;
	}

	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	public (float[] harmonic, float[] noise) RunChanger(float[] warmFeatures, IReadOnlyList<float[]> features, float[] cents, float[] control, float[] oscillatorHz)
	{
		int count = features.Count;
		float[] array = new float[(77 + count) * 36];
		for (int i = 0; i < 77; i++)
		{
			Array.Copy(warmFeatures, 0, array, i * 36, 32);
		}
		for (int j = 0; j < count; j++)
		{
			int num = (77 + j) * 36;
			Array.Copy(features[j], 0, array, num, 32);
			array[num + 32] = PitchNorm(cents[j]);
			array[num + 33] = 1f;
			array[num + 35] = Math.Clamp(control[j], -1.5f, 1.5f);
		}
		float[] array2 = controls.Run(array, 77 + count);
		float[] source = Enumerable.Repeat(-140f, 96).ToArray();
		for (int k = 0; k < 77; k++)
		{
			bf8.Step(ar.Run(source), array2.AsSpan(k * 128, 128), 1);
			noiseRng.Draw(512);
		}
		float[] array3 = new float[count * 160];
		float[] array4 = new float[count * 160];
		for (int l = 0; l < count; l++)
		{
			for (int m = 0; m < 160; m++)
			{
				int num2 = l * 160 + m;
				ring.Advance(num2 - 5472 + 160, oscillatorHz[num2]);
				if (m == 0)
				{
					Frame(num2, array2.AsSpan((77 + l) * 128, 128), source, (l >= 6) ? cents[l - 6] : (-1200f), num2 - 5472 - 960, (l != 0) ? speaker : 0);
					Analyse(num2, source, 0f);
				}
				array3[num2] = harmOut[(num2 - 160) & 0xFFFFF];
				array4[num2] = noiseOut[(num2 - 160) & 0xFFFFF];
			}
		}
		return (harmonic: array3, noise: array4);
	}

	private void Frame(int t, ReadOnlySpan<float> cond, float[] source, float cents, int start, int frameSpeaker)
	{
		float[] head = bf8.Step(ar.Run(source), cond, frameSpeaker);
		(float[] shaped, float[] noise, float[] feedback) tuple = decoder.Run(head, cents, ring, start, noiseRng);
		var (array, array2, _) = tuple;
		Array.Copy(tuple.feedback, source, 16);
		for (int i = 16; i < 96; i++)
		{
			source[i] = -140f;
		}
		float[] array3 = new float[320];
		float[] array4 = new float[320];
		float[] array5 = new float[320];
		for (int j = 0; j < 320; j++)
		{
			array3[j] = array[96 + j] * window[j];
			array4[j] = array2[96 + j] * window[j];
			array5[j] = window[j] * window[j];
		}
		Push(0, t, array3);
		Push(1, t, array4);
		Push(2, t, array5);
		for (int k = 0; k < 160; k++)
		{
			int num = t + k;
			harmOut[(num - 160) & 0xFFFFF] = Pop(0, num);
			noiseOut[(num - 160) & 0xFFFFF] = Pop(1, num) / MathF.Max(MathF.Sqrt(Pop(2, num)), 0.01f);
		}
	}

	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private void Analyse(int t, float[] source, float alpha)
	{
		for (int i = 0; i < 1024; i++)
		{
			int num = (i + t - 512 - 640) & 0xFFFFF;
			analysisBuffer[i] = (harmOut[num] + noiseOut[num]) * analysisWindow[i];
		}
		Span<Complex> span = analysisFft.Forward((Span<double>)analysisBuffer);
		double[] array = new double[513];
		for (int j = 0; j < 513; j++)
		{
			array[j] = 20.0 * Math.Log10(Math.Max(span[j].Magnitude, 1.1754944E-38));
		}
		if (alpha != warpedAlpha)
		{
			for (int k = 0; k < 513; k++)
			{
				double num2 = (double)(k * 2) * Math.PI / 1024.0;
				warpedBins[k] = (2.0 * Math.Atan(Math.Sin(num2) * (double)alpha / (1.0 - Math.Cos(num2) * (double)alpha)) + num2) / (Math.PI * 2.0) * 1024.0;
			}
			warpedAlpha = alpha;
		}
		float[] array2 = new float[513];
		for (int l = 0; l < 513; l++)
		{
			double num3 = warpedBins[l];
			int num4 = Math.Min((int)Math.Floor(num3), 511);
			array2[l] = (float)Math.Pow(10.0, ((array[num4 + 1] - array[num4]) * (num3 - (double)num4) + array[num4]) * 0.05);
		}
		Array.Copy(FrameDecoder.BandAnalysis(array2, edges80, 1024, addFloor: false), 0, source, 16, 80);
	}

	private static void Fade(Span<float> harm, Span<float> noise, float[] vec)
	{
		if (MathF.Round(vec[0]) != 0f || !(vec[5] > 0.2f))
		{
			return;
		}
		float num = vec[5] - 0.1f;
		float num2 = vec[6];
		Func<int, float> func;
		if (num2 >= 0.09f && num2 < 0.095f)
		{
			func = (int s) => 1f - (float)s * 0.5f / 160f;
		}
		else if (num2 >= 0.095f && num2 < 0.1f)
		{
			func = (int s) => 0.5f - (float)s * 0.5f / 160f;
		}
		else if (num2 >= 0.1f && num2 < num)
		{
			func = (int _) => 0f;
		}
		else
		{
			if (!(num2 >= num) || !(num2 < 0.11f) || num2 < 0.09f)
			{
				return;
			}
			func = (int s) => (float)s * 0.5f / 160f + 0.5f;
		}
		for (int num3 = 0; num3 < 160; num3++)
		{
			harm[num3] *= func(num3);
			noise[num3] *= func(num3);
		}
	}
}
