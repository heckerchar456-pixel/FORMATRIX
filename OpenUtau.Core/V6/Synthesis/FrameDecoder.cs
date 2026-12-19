using System;
using System.Linq;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using FftFlat;

namespace OpenUtau.Core.V6.Synthesis;

internal sealed class FrameDecoder
{
	private const float Fs = 32000f;

	private const int Frame = 512;

	private const int Bins = 257;

	private readonly int widthA;

	private readonly int widthB;

	private readonly int harmonics;

	private readonly float alpha;

	private readonly float warpLow;

	private readonly float warpHigh;

	private readonly float[] edges16;

	private readonly float[] curveA;

	private readonly float[] curveB;

	private readonly float[] phase = new float[7];

	private readonly float[] decay = new float[7];

	private readonly float[] window512 = new float[512];

	private readonly bool scaleByPitch;

	private readonly RealFourierTransform fft = new RealFourierTransform(512);

	private readonly double[] buffer = new double[514];

	private readonly float[] harmDb = new float[257];

	private readonly float[] binWarp = new float[257];

	private readonly float[] frameWarp = new float[512];

	private readonly float peakLow;

	private readonly float peakHigh;

	private bool first = true;

	public FrameDecoder(int widthA, int widthB, int harmonics, float alpha, float low, float high, float[] edges16, bool hann, bool scaleByPitch)
	{
		//IL_002e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0038: Expected Obj, but got Unknown
		this.scaleByPitch = scaleByPitch;
		this.widthA = widthA;
		this.widthB = widthB;
		this.harmonics = harmonics;
		this.alpha = alpha;
		this.edges16 = edges16;
		warpLow = Warp(low);
		warpHigh = Warp(high);
		curveA = new float[widthA + 3];
		curveB = new float[widthB + 3];
		float num = 0f;
		float[] array = new float[320];
		for (int i = 0; i < 320; i++)
		{
			array[i] = (hann ? ((float)(0.5 - 0.5 * Math.Cos(Math.PI * 2.0 * (double)i / 320.0))) : 1f);
			num += array[i];
		}
		for (int j = 0; j < 320; j++)
		{
			window512[96 + j] = array[j] * 2f / num;
		}
		for (int k = 0; k < 257; k++)
		{
			binWarp[k] = Warp(AllpassHz((float)k * 32000f / 512f));
		}
		for (int l = 0; l < 512; l++)
		{
			frameWarp[l] = Warp((float)l * 32000f / 512f);
		}
		peakLow = Warp(1500f);
		peakHigh = Warp(4000f);
	}

	public float Warp(float f)
	{
		float num = f * ((float)Math.PI * 2f) / 32000f;
		float num2 = (float)Math.Sin(num);
		float num3 = (float)Math.Cos(num);
		float num4 = (float)Math.Atan(num2 * alpha / (1f - num3 * alpha));
		return (num4 + num4 + num) / (float)Math.PI;
	}

	private static float AllpassHz(float f)
	{
		float num = f * ((float)Math.PI * 2f) / 32000f;
		float num2 = (float)Math.Atan((float)Math.Sin(num) * 0f / (1f - (float)Math.Cos(num) * 0f));
		return (num2 + num2 + num) * 32000f / ((float)Math.PI * 2f);
	}

	private static float CatmullRom(float t, float p0, float p1, float p2, float p3)
	{
		return ((((p3 - p0) * 0.5f + (p1 - p2) * 1.5f) * t + (p0 - p1 * 2.5f + p2 + p2 - p3 * 0.5f)) * t + (p2 - p0) * 0.5f) * t + p1;
	}

	private int CurveIndex(float warped, int width, out float t)
	{
		float num = (Math.Clamp(warped, warpLow, warpHigh) - warpLow) * (float)(width - 1) / (warpHigh - warpLow);
		int num2 = (int)num;
		t = num - (float)num2;
		return num2;
	}

	private float CurveValue(float[] curve, float warped)
	{
		int width = curve.Length - 3;
		int num = CurveIndex(warped, width, out var t);
		return MathF.Min(CatmullRom(t, curve[num], curve[num + 1], curve[num + 2], curve[num + 3]), MathF.Max(curve[num + 1], curve[num + 2]) + 3.01f);
	}

	private static void Pad(float[] curve)
	{
		int num = curve.Length - 3;
		curve[0] = curve[1];
		curve[num + 1] = (curve[num + 2] = curve[num]);
	}

	private void SuppressPeaks(float[] a)
	{
		int num = a.Length - 3 - 1;
		float num2 = peakLow;
		float num3 = peakHigh;
		float num4 = warpHigh - warpLow;
		float[] array = new float[2] { -60f, -45f };
		foreach (float num5 in array)
		{
			float[] array2 = (float[])a.Clone();
			float[] array3 = new float[a.Length];
			for (int j = 1; j < num; j++)
			{
				float num6 = (float)j * num4 / (float)num + warpLow;
				float num7 = array2[j + 1];
				float num8 = ((num5 == -60f) ? array2[j] : array2[j - 1]);
				float num9 = ((num5 == -60f) ? array2[j + 2] : array2[j + 3]);
				if (!(num2 < num6) || !(num5 < num7) || !(num8 + 3f < num7) || !(num9 + 3f < num7))
				{
					continue;
				}
				float num10 = MathF.Max(num8, num9) + 3f;
				float num11 = MathF.Min(1f, (num7 - num10) / 3f) * MathF.Min(1f, (num7 - num5) / 12f);
				num11 = MathF.Min(1f, (num6 - num2) / (num3 - num2) * 4f * num11);
				if (num5 == -60f)
				{
					a[j + 1] -= (1f - array3[j]) * (num7 - num10) * num11;
					array3[j + 1] = 1f;
					continue;
				}
				for (int k = j; k < j + 3; k++)
				{
					a[k] -= (1f - array3[k]) * MathF.Max(0f, (array2[k] - num10) * num11);
				}
				array3[j] = (array3[j + 1] = (array3[j + 2] = 1f));
			}
		}
	}

	private void UpdateCurves(float[] head)
	{
		for (int i = 0; i < widthA; i++)
		{
			curveA[i + 1] = 1f / (NativeMath.Exp(head[i] * -2f) + 1f) * 160f - 140f;
		}
		SuppressPeaks(curveA);
		Pad(curveA);
		for (int j = 0; j < widthB; j++)
		{
			curveB[j + 1] = 1f / (NativeMath.Exp(head[widthA + j] * -2f) + 1f) * 240f - 120f;
		}
		Pad(curveB);
		int num = widthA + widthB;
		float[] array = new float[4];
		float[] array2 = new float[4];
		for (int k = 0; k < 4; k++)
		{
			array[k] = 1f / (NativeMath.Exp(0f - head[num + k]) + 1f) * ((float)Math.PI * 2f);
			array2[k] = (float)Math.PI / MathF.Max(MathF.Exp(head[num + 4 + k]) * 400f, 1E-06f);
		}
		int[] array3 = new int[7] { 0, 0, 1, 2, 3, 3, 3 };
		for (int l = 0; l < 7; l++)
		{
			phase[l] = array[array3[l]];
			decay[l] = array2[array3[l]];
		}
	}

	private float[] HarmonicAmplitudes(float f0)
	{
		float[] array = new float[harmonics];
		float num = (scaleByPitch ? MathF.Sqrt(f0 / 32000f) : 1f);
		float num2 = -300f;
		for (int i = 1; i < harmonics; i++)
		{
			float num3 = AllpassHz((float)i * f0);
			if (16000f < num3)
			{
				break;
			}
			float num4 = MathF.Pow(10f, CurveValue(curveA, Warp(num3)) * 0.05f) * num;
			if (num3 < 4000f)
			{
				num2 = MathF.Max(num2, num4);
			}
			array[i - 1] = ((num3 <= 10000f) ? num4 : MathF.Min(num4, num2));
		}
		return array;
	}

	private Complex[] Forward(ReadOnlySpan<float> x, int roll)
	{
		for (int i = 0; i < 512; i++)
		{
			buffer[i] = x[((i + roll) % 512 + 512) % 512];
		}
		return fft.Forward((Span<double>)buffer).Slice(0, 257).ToArray();
	}

	private float[] Inverse(Complex[] spectrum, int roll)
	{
		Span<Complex> span = MemoryMarshal.Cast<double, Complex>(buffer.AsSpan());
		spectrum.AsSpan(0, 257).CopyTo(span);
		span[0] = span[0].Real;
		span[256] = span[256].Real;
		Span<double> span2 = fft.Inverse(span);
		float[] array = new float[512];
		for (int i = 0; i < 512; i++)
		{
			array[((i + roll) % 512 + 512) % 512] = (float)span2[i];
		}
		return array;
	}

	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private float[] NoiseFrame(float[] noiseDb, Lanes32 noiseRng)
	{
		float num = float.MinValue;
		for (int i = 0; i < 112; i++)
		{
			num = MathF.Max(num, MathF.Max(harmDb[i], noiseDb[i]));
		}
		for (int j = 240; j < 257; j++)
		{
			float num2 = noiseDb[j];
			if (num2 > -32f || (num2 > -44f && num2 > num + 12f))
			{
				noiseDb = Enumerable.Repeat(-140f, 257).ToArray();
				break;
			}
		}
		float[] array = noiseRng.Draw(512);
		Complex[] array2 = Forward(array, 256);
		double num3 = 0.0;
		int num4 = 0;
		for (int k = 0; k < 257; k++)
		{
			float num5 = (float)k * 32000f / 512f;
			if (num5 >= 4000f && num5 < 10000f)
			{
				num3 += (double)MathF.Pow(10f, noiseDb[k] * 0.1f);
				num4++;
			}
		}
		float num6 = (float)Math.Log10(Math.Max((float)(num3 / (double)num4), 1.1754944E-38f)) * 10f + 12f;
		for (int l = 0; l < 257; l++)
		{
			float y = (((float)l * 32000f / 512f <= 12000f) ? 0f : num6);
			array2[l] *= (double)MathF.Pow(10f, MathF.Min(noiseDb[l], y) * 0.05f);
		}
		array2[0] = (array2[1] = 0);
		return Inverse(array2, 256);
	}

	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private float[] Envelope(float f0)
	{
		float[] array = new float[512];
		int width = curveA.Length - 3;
		for (int i = 0; i < 512; i++)
		{
			int num = CurveIndex(frameWarp[i], width, out var _);
			array[i] = MathF.Min(CurveValue(curveA, frameWarp[i]), MathF.Max(curveA[num + 1], curveA[num + 2]) + 3f);
		}
		double num2 = 512f * f0 / 32000f;
		int num3 = Math.Min((int)num2, 255);
		double num4 = ((num2 >= 256.0) ? ((double)harmDb[256]) : ((double)harmDb[num3] + (double)(harmDb[num3 + 1] - harmDb[num3]) * (num2 - (double)num3)));
		int num5 = (int)Math.Round(8.0);
		float[] array2 = new float[2 * num5 + 1];
		double num6 = 0.0;
		for (int j = -num5; j <= num5; j++)
		{
			array2[j + num5] = (float)(0.54 + 0.46 * Math.Cos(Math.PI * 2.0 * (double)j / (double)(2 * num5)));
			num6 += (double)array2[j + num5];
		}
		float[] array3 = new float[257];
		for (int k = 0; k < 257; k++)
		{
			double num7 = 0.0;
			for (int l = -num5; l <= num5; l++)
			{
				int num8 = Math.Abs(k + l);
				double num9 = (((double)num8 * 32000.0 / 512.0 < (double)f0) ? num4 : ((double)array[Math.Min(num8, 511)]));
				num7 += num9 * (double)array2[l + num5];
			}
			array3[k] = (float)(num7 / num6);
		}
		return array3;
	}

	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private float[] Phase(float[] env, float f0)
	{
		int num = Math.Clamp((int)(f0 * 512f / 32000f), 1, 256);
		float[] array = new float[257];
		for (int i = 0; i < 257; i++)
		{
			float num2 = (Math.Clamp(frameWarp[i], warpLow, warpHigh) - warpLow) * 3f / (warpHigh - warpLow);
			int num3 = (int)num2;
			float num4 = num2 - (float)num3;
			float num5 = (phase[num3 + 2] - phase[num3 + 1]) * num4 + phase[num3 + 1];
			float num6 = (decay[num3 + 2] - decay[num3 + 1]) * num4 + decay[num3 + 1];
			float num7;
			if (i >= num)
			{
				num7 = ((i < 246) ? (env[Math.Min(i + 1, 256)] - env[Math.Max(i - 1, 0)]) : (env[246] - env[244]));
			}
			else
			{
				num7 = env[num + 1] - env[num - 1];
			}
			array[i] = num7 * num6 * 32000f / 512f + num5;
		}
		return array;
	}

	public static float[] BandAnalysis(ReadOnlySpan<float> spectrum, float[] edges, int fft, bool addFloor, float floor = 1E-07f)
	{
		float[] array = new float[edges.Length - 2];
		for (int i = 0; i < array.Length; i++)
		{
			float num = edges[i];
			float num2 = edges[i + 1];
			float num3 = edges[i + 2];
			float num4 = (float)fft * num / 32000f;
			float num5 = (float)fft * num2 / 32000f;
			float num6 = (float)fft * num3 / 32000f;
			float num7 = 2f / (num3 - num);
			float num8 = 0f;
			for (int j = (int)MathF.Ceiling(num4); j <= (int)num6; j++)
			{
				float num9 = MathF.Min(((float)j - num4) / (num5 - num4), 1f - ((float)j - num5) / (num6 - num5));
				num8 += num9 * num7 * spectrum[j];
			}
			float num10 = (addFloor ? (floor + num8) : MathF.Max(floor, num8));
			array[i] = (float)Math.Log10(num10) * 20f;
		}
		return array;
	}

	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	public (float[] shaped, float[] noise, float[] feedback) Run(float[] head, float cents, HarmonicRing ring, int start, Lanes32 noiseRng)
	{
		float num = 440f * MathF.Pow(2f, cents / 1200f);
		UpdateCurves(head);
		float[] array = HarmonicAmplitudes(num);
		float[] array2 = new float[257];
		for (int i = 0; i < 257; i++)
		{
			float num2 = CurveValue(curveA, binWarp[i]);
			harmDb[i] = num2;
			array2[i] = num2 + MathF.Min(CurveValue(curveB, binWarp[i]), 140f);
		}
		float[] array3 = NoiseFrame(array2, noiseRng);
		int length = Math.Min(harmonics - 1, (int)(16000f / num));
		float[] array4 = new float[512];
		for (int j = 0; j < 512; j++)
		{
			array4[j] = NativeMath.Dot(ring.Row(start - 256 + j).Slice(0, length), array.AsSpan(0, length));
		}
		double num3 = 0.0;
		for (int k = 0; k < 512; k++)
		{
			num3 += (double)(array4[k] + array3[k]) * (double)(array4[k] + array3[k]);
		}
		double num4 = 10.0 * Math.Log10(Math.Max(num3 / 512.0, 1.1754944E-38));
		if (num4 > -6.02)
		{
			Array.Clear(array4);
			Array.Clear(array3);
		}
		else if (num4 > -12.04)
		{
			float num5 = MathF.Pow(10f, (float)((0.0 - (num4 + 12.04)) * 0.75 * 0.05));
			for (int l = 0; l < 512; l++)
			{
				array4[l] *= num5;
				array3[l] *= num5;
			}
		}
		float[] array5 = Phase(Envelope(num), num);
		Complex[] array6 = Forward(array4, 256);
		for (int m = 0; m < 257; m++)
		{
			array6[m] *= Complex.FromPolarCoordinates(1.0, array5[m]);
		}
		float[] array7 = Inverse(array6, 256);
		float[] array8 = noiseRng.Draw(512);
		float num6 = (first ? 0.0001f : 5E-05f);
		first = false;
		float[] array9 = new float[512];
		for (int n = 0; n < 512; n++)
		{
			array9[n] = (array3[n] + array7[n] + num6 * array8[n]) * window512[n];
		}
		float[] array10 = Forward(array9, 0).Select((Complex c) =>
		{
			Complex complex = c;
			double magnitude = complex.Magnitude;
			complex = c;
			return (float)Math.Sqrt(magnitude * complex.Magnitude + 1E-14);
		}).ToArray();
		return (shaped: array7, noise: array3, feedback: BandAnalysis(array10, edges16, 512, addFloor: true));
	}
}
